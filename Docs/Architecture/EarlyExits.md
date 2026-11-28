# Early Exits

Early exits are small generated checks that run before a lookup structure. Their job is to reject keys that cannot be present without paying the cost of hashing, searching, decoding a compressed structure, or scanning arrays.

An early exit is not the source of truth. It can only reject impossible keys. If a key passes every early exit, the generated code still performs the normal structure lookup.

## Main Types

`IEarlyExit` is the core contract:

```csharp
public interface IEarlyExit
{
    ulong KeyspaceSize { get; }
    bool RequiresHash => false;
    IrExpression GetCondition(IEarlyExitIrContext context);
    bool IsWorseThan(IEarlyExit other);
}
```

`KeyspaceSize` estimates how much of the measured keyspace the check rejects. `GetCondition()` constructs the IR predicate that means "reject this key". `IsWorseThan()` tells the optimizer when another early exit makes this one redundant.

Set `RequiresHash` when an exit reads `IEarlyExitIrContext.Hash`. Automatic plans run those exits after key-only checks. Explicit `EarlyExitPlan` instances follow the caller's order.

`IEarlyExit.GetExpression`, `AnnotatedExpr`, and `IExprTransform` have been removed. `GeneratorConfigBase.EarlyExits` now exposes an `EarlyExitPlan`. Custom exits construct their predicates through `GetCondition`; helper declarations follow from the resulting IR. `EarlyExitInfo.OperationCount` replaces `ExpressionOperationCount` and counts IR predicate operations, excluding cached reads and helper bodies; these estimates can differ from the former expression-tree counts.

## Configuration

`EarlyExitConfig` controls whether early exits are generated and how aggressively candidates are kept.

The default configuration uses:

- `MinItemCount = 3`
- `MaxCandidates = 4`
- `Optimize = true`
- `MinRejectionRatio = 0.05f`
- generated early exits disabled for `RangeStructure` and `SingleValueStructure`
- density limits of `0.25` for value bitmasks, `0.50` for low-byte bitmaps, and `0.45` for length and unit-at bitmaps

There are two different kinds of early exits:

- Analysis-generated exits are optional candidates produced from observed key properties and filtered by `EarlyExitConfig`.
- Mandatory exits are required by a selected structure or hash implementation for correctness or safe indexing.

`EarlyExitConfig.Disabled` only disables generated candidates. Mandatory exits can still be added by structures because the structure may rely on them.

Analysis-generated early exit candidates are filtered by a rejection ratio threshold. The default is `EarlyExitConfig.MinRejectionRatio = 0.05`, meaning a candidate must reject at least 5% of the measured keyspace to be kept. Numeric candidates are measured against the analyzed numeric range. String candidates are measured against the observed length span, first-unit span, or last-unit span, depending on the exit.

Only the best candidates are kept. The default is `EarlyExitConfig.MaxCandidates = 4`, sorted by rejection ratio divided by estimated cost. Candidates can also be disabled globally, per structure, per early-exit type, or by type-specific density limits. Both numeric and string candidate analysis are skipped when the item count is less than or equal to `EarlyExitConfig.MinItemCount`.

`HashOutOfRangeEarlyExit` rejects hashes outside the observed interval before table access and scores rejection over the unsigned 64-bit domain. For identity hashes that preserve the key interval, FastData considers key bounds directly. Key-only checks run first, and the lookup reuses the computed hash.

FastData deduplicates exits and drops weaker bounds when optimization is enabled. A stronger minimum-length check replaces a weaker one in place to guard dependent reads.

## Numeric Flow

Numeric generation starts in `FastDataGenerator` after input validation, deduplication, numeric analysis, and structure selection.

1. Numeric key analysis produces `NumericKeyProperties`, including observed min/max values, data ranges, density, range size, and bit masks.
2. A numeric structure is selected or created from the user override.
3. `NumericEarlyExits<TKey>.GetExits()` produces analysis-generated candidates.
4. `StructureInfo.MandatoryExits` carries the structure-required checks. Floating-point guards are ordinary mandatory exits: the Bloom filter declares `NaNEarlyExit` because it has no key comparison that would reject NaN, and PGM declares `NaNOrOutOfRangeEarlyExit<TKey>` (or the value bounds for integral keys) because segment prediction is only defined inside the stored range. Other structures reject NaN through their own comparisons. Value bounds that a `NaNOrOutOfRangeEarlyExit` already covers are removed by optimization.
5. `EarlyExitPipeline.CombineAndDedup()` merges exits and removes duplicates.
6. If `EarlyExitConfig.Optimize` is true, `EarlyExitPipeline.Optimize()` reduces and merges exits.
7. The automatic plan places hash-dependent exits after key-only exits.
8. `NumericGeneratorConfig` carries the plan to the language generator.
9. `EarlyExitLowerer` constructs the predicates in IR, applying `EarlyExitOptimizer` when optimization is enabled.

Numeric candidates come from `NumericEarlyExits<TKey>.ProduceCandidates()`. Candidates are filtered by rejection ratio, scored by rejection ratio divided by estimated cost, then capped by `MaxCandidates`.

### Numeric Early Exit Types

#### Value Less Than

`ValueLessThanEarlyExit<TKey>` rejects keys that are smaller than the minimum observed value. Input `4 9 42 99 123` can yield:

```csharp
if (value < 4)
    return false;
```

#### Value Greater Than

`ValueGreaterThanEarlyExit<TKey>` rejects keys that are larger than the maximum observed value. Input `4 9 42 99 123` can yield:

```csharp
if (value > 123)
    return false;
```

#### Value Out Of Range

`ValueOutOfRangeEarlyExit<TKey>` is produced by the optimization pipeline when matching less-than and greater-than bounds can be merged. It rejects keys outside the inclusive observed range. For integral keys this can compile to an unsigned subtraction check equivalent to:

```csharp
if ((uint)(value - min) > (uint)(max - min))
    return false;
```

#### Value In Range

`ValueInRangeEarlyExit<TKey>` rejects gaps between observed ranges by checking if the input is strictly inside a missing interval. Input `10 12 20` can yield:

```csharp
if ((uint)(value - 13) <= (uint)(19 - 13))
    return false;
```

#### Value Bitset

`ValueBitSetEarlyExit<TKey>` packs multiple nearby missing numeric values into one 64-bit bitmap check. The analyzer first finds gaps between consecutive observed ranges. When two or more gap regions fit within a 64-value window, FastData can emit one packed candidate that checks both the bitmap window and the missing-value bits.

For example, observed values `10 12 14 16` have missing values `11`, `13`, and `15`. These gaps fit in the window `[11, 15]`, so they can be represented as one packed check equivalent to:

```csharp
uint diff = (uint)(value - 11);
if (diff <= 4 && ((0b10101UL & (1UL << (int)diff)) != 0))
    return false;
```

The packed bitset is only produced for integral keys. It is considered alongside the individual gap exits and the normal candidate filtering, rejection ratio, and max-candidate selection still apply.

#### Value Bitmask

`ValueBitMaskEarlyExit` builds a mask from bits that are never set by any observed integral key and rejects any key that sets one of them. This is only emitted when the mask is useful and passes the density limit. Input `2 4 6 8` can yield:

```csharp
if ((value & 1) != 0)
    return false;
```

#### Value Low-Byte Bitmap

`ValueLowByteBitmapEarlyExit` records the observed low bytes of integral keys in four 64-bit words. It rejects a key when its low byte is absent, but still lets non-members through when they share a low byte with an observed key. It is not generated for `BitSet`, and the default density limit requires at most half of the 256 low-byte values to be present.

With optimization enabled, shared IR uses four static bitmap words when the index is in range. The top two bits select the word and the low six select the bit.

`ValueNotEqualEarlyExit<TKey>` is implemented as an early-exit type, but it is not currently produced by the numeric early-exit analyzer.

## String Flow

String generation has extra steps because string early exits often use helper functions such as `Length`, `UnitAt`, and `EqualsAt`.

The flow is:

1. String key analysis produces `StringKeyProperties`, including length ranges, character classes, ASCII status, first-unit maps, and last-unit maps.
2. The string structure is selected or created from the user override.
3. `StringEarlyExits.GetExits()` produces analysis-generated candidates.
4. Hash implementations and structures can add mandatory exits.
5. `EarlyExitPipeline.CombineAndDedup()` merges exits and removes duplicates.
6. If `EarlyExitConfig.Optimize` is true, `EarlyExitPipeline.Optimize()` reduces and merges exits.
7. The automatic plan places hash-dependent exits after key-only exits.
8. The lowering context creates a shared length local only when a predicate requests length. Hash programs obtain their own length argument; no unused early-exit local is emitted for them.
9. `EarlyExitLowerer` constructs target-aware IR and caches length and unit reads just before their first use, preserving safety-guard ordering. The test harness uses the same read caching as production.
10. When optimization is enabled, `EarlyExitOptimizer` simplifies the IR predicates.
11. The language generator emits the checks into the shared lookup search function.

String candidates come from `StringEarlyExits.ProduceCandidates()`.

### String Helper Contract

Generated string early exits are expressed through a small cross-language helper API:

- `UnitAt(value, offset)`
- `UnitAtAsciiLower(value, offset)`
- `Length(value)`
- `EqualsAt(value, offset, fragment)`
- `EqualsAtAsciiLower(value, offset, fragment)`

`Unit` means the selected addressable string unit for the generated target. For byte-oriented targets it is a byte. For UTF-16 code-unit targets it is a UTF-16 code unit.

Offsets are compile-time constants in generated code. `offset >= 0` indexes from the start, and `offset < 0` indexes from the end, with `-1` meaning the last unit. Helper implementations may keep this as a branch in source code because optimized builds should inline the helper and remove the branch for constant offsets.

`AsciiLower` means ASCII-only normalization of `A-Z` to `a-z`. It is not Unicode case folding and it is not culture-sensitive. Implementations should use branch-light ASCII lowering, such as `candidate = unit | 0x20` followed by an unsigned ASCII range check.

FastData rejects case-insensitive generation for non-ASCII key sets. It emits ordinal checks and hashes when the ASCII keys contain no letters. Case-sensitive non-ASCII generation remains supported, but current character-position candidates are produced only for ASCII data; length exits can still apply.

`EqualsAt` and `EqualsAtAsciiLower` are fixed-position region comparisons used for prefix, suffix, or fragment checks.

### String Early Exit Types

#### Length Less Than

`LengthLessThanEarlyExit` rejects strings shorter than the minimum observed length. Input `horse pig cow sheep` can yield:

```csharp
if (Length(value) < 3)
    return false;
```

#### Length Greater Than

`LengthGreaterThanEarlyExit` rejects strings longer than the maximum observed length. Input `horse pig cow sheep` can yield:

```csharp
if (Length(value) > 5)
    return false;
```

#### Length Not Equal

`LengthNotEqualEarlyExit` is used when all lengths are identical. Input `cow pig cat` can yield:

```csharp
if (Length(value) != 3)
    return false;
```

#### Length Out Of Range

`LengthOutOfRangeEarlyExit` is produced by the optimization pipeline when matching length lower and upper bounds can be merged. It rejects lengths outside the inclusive observed range with an unsigned subtraction check.

#### Length In Range

`LengthInRangeEarlyExit` rejects gaps between observed length ranges by checking for missing length intervals. Input lengths `3 4 7` can yield:

```csharp
if ((uint)(Length(value) - 5) <= 1)
    return false;
```

#### Length Bitmap

`LengthBitmapEarlyExit` records observed lengths modulo 64. A span of at most 64 has no aliases. Wider spans can pass aliases to exact lookup, and the density limit accounts for shared bits. Shared IR rotates the mask to index it directly by length. This mask covers `stable softice sophisticated santa`.

```csharp
if ((8416UL & (1UL << (Length(value) & 63))) == 0)
    return false;
```

#### Unit At Offset Less Than

`UnitAtLessThanEarlyExit` rejects strings whose selected unit is below the minimum observed unit at that offset. Offset `0` is the first unit. Offset `-1` is the last unit. Input `cat dog emu` can yield:

```csharp
if (UnitAt(value, 0) < 'c')
    return false;
```

#### Unit At Offset Greater Than

`UnitAtGreaterThanEarlyExit` rejects strings whose selected unit is above the maximum observed unit at that offset. Input `cat dog emu` can yield:

```csharp
if (UnitAt(value, 0) > 'e')
    return false;
```

#### Unit At Offset Not Equal

`UnitAtNotEqualEarlyExit` is used when all strings share the same selected unit. Input `apple axe ant` can yield:

```csharp
if (UnitAt(value, 0) != 'a')
    return false;
```

When ignore-case is enabled this uses `UnitAtAsciiLower`.

#### Unit At Offset Out Of Range

`UnitAtOutOfRangeEarlyExit` is produced by the optimization pipeline when matching unit lower and upper bounds with the same offset can be merged. It rejects selected units outside the inclusive observed range.

#### Unit At Offset In Range

`UnitAtInRangeEarlyExit` rejects missing interior ranges in observed ASCII units at the selected offset.

#### Unit At Offset Bitmap

`UnitAtBitmapEarlyExit` builds a bitmap of observed selected units and rejects missing ASCII units. This is only emitted when the observed unit density passes the density limit. Input `alpha zulu` yields a bitmap test for `UnitAt(value, 0)`. When ignore-case is enabled this uses `UnitAtAsciiLower`.

The shared optimizer selects bitmap words with XOR when both words contain accepted units.

#### Equals At Offset

`EqualsAtEarlyExit` rejects strings that do not contain an observed fragment at a fixed offset. Offset `0` acts as a prefix check. Any negative offset means that the fragment must end with the string; target renderers derive the start from the fragment's own length so UTF-16 code units and UTF-8 bytes cannot disagree. Input `preOne preTwo preSix` can yield:

```csharp
if (!EqualsAt(value, 0, "pre"))
    return false;
```

Shared IR uses guarded reads for case-sensitive prefixes of one to three ASCII bytes in UTF-8. It uses little-endian U16 reads when the length permits and binds a portable fallback as needed. Earlier guards can prove the new length check redundant.

Input `OneSuf TwoSuf SixSuf` can yield:

```csharp
if (!EqualsAt(value, -3, "Suf"))
    return false;
```

When ignore-case is enabled this uses `EqualsAtAsciiLower`.

## UnitAt Safety Guard

Fixed-position `UnitAt` and `EqualsAt` exits read string units. They are only safe when an earlier length check has rejected inputs that are too short for the requested offset or fragment.

`StringEarlyExits.EnsureUnitAtLengthGuard()` enforces this rule. If any selected exit needs a minimum input length, the function ensures a sufficient rejecting length guard is placed before the fixed-position exits. If it cannot add such a guard, it removes the unsafe exits.

Later stages preserve the order of key-only checks.

## Combining And Deduplication

`EarlyExitPipeline.CombineAndDedup()` appends mandatory exits before analysis exits and keeps the first of any duplicates. The planner preserves relative order within each group so safety guards precede dependent reads.

## Pipeline Optimization

`EarlyExitPipeline.Optimize()` has two phases.

The reduction phase removes an exit when `current.IsWorseThan(other)` says another exit is strictly stronger. For example, `Length(key) < 3` is weaker than `Length(key) < 5` because every string rejected by the first check is also rejected by the second.

The merge phase combines complementary lower and upper bounds into one out-of-range check:

- `ValueLessThanEarlyExit<TKey>` plus `ValueGreaterThanEarlyExit<TKey>` becomes `ValueOutOfRangeEarlyExit<TKey>`.
- `LengthLessThanEarlyExit` plus `LengthGreaterThanEarlyExit` becomes `LengthOutOfRangeEarlyExit`.
- Matching `UnitAtLessThanEarlyExit` and `UnitAtGreaterThanEarlyExit` offsets become `UnitAtOutOfRangeEarlyExit`.

The range-based exits use unsigned subtraction for integral values and string lengths. For example, an out-of-range check can become the equivalent of `(uint)(key - min) > (uint)(max - min)`, which rejects values outside `[min, max]` with one comparison. An in-range gap check uses the inverse form, such as `(uint)(key - (min + 1)) <= (uint)(max - min - 2)`.

This subtraction form is intentional: it packs the lower-bound and upper-bound tests into one comparison for integral ranges, which is cheaper than emitting `key < min || key > max` when unsigned arithmetic is available.

When two list entries are merged, the later index must be removed first. Removing the earlier index first shifts the later index and can remove the wrong item or throw.

## Predicate Optimization

`EarlyExitOptimizer` simplifies built-in IR predicates after construction. It reduces boolean constants, redundant conversions, integral arithmetic and bitwise identities, and comparisons with type bounds. Integral wrapping and floating-point NaN behavior are preserved.

## IR lowering

`EarlyExitLowerer` returns `-1` for rejected keys. Hash checks and lookup share one computed hash. Optimization can fuse adjacent rejections while preserving short-circuit read order.

The public APIs consume that same search result. `Contains` returns whether the slot is nonnegative. `TryLookup` reads the value only for a found slot and otherwise reports a miss (resetting its output value in C#). The IR renderers do not build independent method headers or repeat early-exit decisions.

## Helper Function Emission

String exits construct typed text operations through `IEarlyExitIrContext` without separate helper flags. Length and unit reads use the target encoding; suffix checks derive their position from the encoded fragment. Backend preparation resolves native implementations or shared IR fallbacks from the IR declarations, and emission includes the required helpers. Generator configurations no longer carry a duplicate helper-function mask.

Ignore-case lookup helpers, such as case-insensitive compare and equality in C++ and Rust, are emitted when the string generator config has `IgnoreCase = true`.

## End-To-End Example

Given numeric keys `[10, 11, 12, 20]`, numeric analysis sees the observed range `[10, 20]` and the gap `(12, 20)`. Candidate generation can produce:

- `ValueLessThanEarlyExit<int>(10)`
- `ValueGreaterThanEarlyExit<int>(20)`
- `ValueInRangeEarlyExit<int>(12, 20)`

After combination and optimization, the lower and upper bounds can merge into `ValueOutOfRangeEarlyExit<int>(10, 20)`. The generated method header rejects keys outside `[10, 20]` before running the selected structure lookup, and can also reject keys strictly between `12` and `20` if the gap exit survives scoring.

Given string keys `["cat", "dog", "emu"]`, string analysis sees length `3`, first units from `c` to `e`, and last units from `g` to `t`. Candidate generation can produce:

- `LengthNotEqualEarlyExit(3)`
- `UnitAtLessThanEarlyExit('c', 0)`
- `UnitAtGreaterThanEarlyExit('e', 0)`

If the unit checks survive scoring, the length guard is kept before them. During IR lowering, those conditions become early returns of the missing-slot marker before the main lookup structure runs.