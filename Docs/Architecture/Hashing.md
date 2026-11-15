# Hashing

FastData uses hashing in two places:

* numeric keys use a mostly direct numeric hash path.
* string keys can use a generated hash function selected from several candidates.

This document focuses on the string hash generation framework. The central implementation is in `Src/FastData/Internal/HashBenchmark.cs`, `Src/FastData/Internal/Analysis/Analyzers`, `Src/FastData/Generators/StringHash`, and `Src/FastData/Internal/Analysis/Hashing/IrHashBuilder.cs`.

## Pipeline

String hash generation runs only when a selected string structure needs hash data, such as `BloomFilter`, `ConstMap`, `HashTable`, `HashTableCompact`, `HashTablePerfect`, or `Hyble`.

The flow is:

1. `KeyAnalyzer.GetStringProperties()` analyzes encoded string data and records length ranges, minimum and maximum encoded byte lengths, ASCII status, character classes, first and last character maps, and byte-level delta maps.
2. `FastDataGenerator` calls `EnsureHashData()` lazily during string structure selection or structure creation.
3. If `StringDataConfig.StringAnalyzerConfig` is enabled, `HashBenchmark.GetBestHash()` gathers candidates from the configured analyzers plus the default hash.
4. If string analysis is disabled, `DefaultStringHash` is used directly.
5. The selected `IStringHash.GetProgram()` produces a `HashProgram` containing a typed IR function and immutable data.
6. `HashCompiler` emits IL directly from that IR to compute `HashData` for the input keys. Hash construction and compilation do not use `System.Linq.Expressions`.
7. `StringHashInfo.Program` carries the same IR into `HashProgramImporter`, which rebinds variables, data, and byte-read operations into the lookup program.

This matching is important: the core pipeline hashes the input keys at generation time, and the generated lookup code hashes user input at runtime. Both sides must use the same hash operations and encoding semantics.

## Shared Contracts

`IStringHash` is the common contract for generated string hashes. It provides:

* `GetProgram()`: the hash IR over encoded `byte[] data` and byte-count `int length`.
* `HashProgram.Data`: immutable IR data declarations, used by `GPerfStringHash` for association values.
* `GetMandatoryExits()`: required early exits that must run before the lookup, such as minimum length or ASCII-only checks.

`StringHashFunc` is `ulong StringHashFunc(byte[] value, int length)`. All string hash candidates operate on encoded bytes rather than `string` characters. The generator encoding (`AsciiBytes`, `Utf8Bytes`, or `Utf16CodeUnits`) decides how source strings are converted before analysis, simulation, and generated lookup.

## Candidate Evaluation

`HashBenchmark.GetBestHash()` always includes `DefaultStringHash` when `includeDefault` is true. It then runs each configured analyzer whose `IsAppropriate()` returns true:

* `PositionLengthAnalyzer`
* `BruteForceAnalyzer`
* `GeneticAnalyzer`
* `GPerfAnalyzer`
* `ProjectionAnalyzer` (disabled by default; enabled by setting `StringAnalyzerConfig.ProjectionAnalyzerConfig`)

Each analyzer returns one or more `Candidate` objects. A candidate contains the `IStringHash`, a fitness score, a collision count, and optionally a benchmark time.

`Simulator` evaluates a candidate by inserting every encoded key into a bucket array without doing equality checks. Brute-force scoring uses a shared segment evaluator with lazily compiled mixer and avalanche operators, reused across segment combinations. It still builds each candidate IR function for the same fitness calculation, but compiles complete hashes only for shortlisted speed measurements and final generation. For other analyzers, the simulator continues compiling candidate IR functions as before. The brute-force candidate order, stopping conditions and full `MaxAttempts` budget are unchanged. A second item landing in an occupied bucket counts as a collision. Fitness starts as `(capacity - collisions) / capacity`, where capacity is the simulated bucket count. Brute-force and genetic candidates also add an extra fitness term from `FitnessHelper` that favors shorter byte segments and smaller expressions.

Selection uses collision quality to reject poor candidates before comparing hash-evaluation speed:

1. find the fewest simulated bucket collisions among all returned candidates.
2. benchmark only candidates within `CollisionTolerancePercent` of that minimum (default 5%), rounding the allowed increase down to a whole collision. At the default, a minimum of 100 admits up to 105; a minimum of 1,800 admits up to 1,890.
3. if exactly one candidate qualifies, select it without compiling or timing it for comparison. Otherwise, choose the fastest qualifying candidate by repeatedly hashing the encoded key at the middle dataset index, using fitness to break equal-time ties.
4. if timing is disabled, choose the highest-fitness candidate with the fewest collisions.

If the minimum is zero, only collision-free candidates qualify. Otherwise, the tolerance permits small quality differences in exchange for speed while excluding substantially worse distributions. Rejected candidates are not compiled for timing. Each candidate retains its expression and lazily cached compiled delegate for reuse across simulation, timing and final hash-code generation. Genetic simulation caching keeps only fitness and collision counts for each evaluated genotype. Finalists build and cache their expression and compiled delegate lazily when needed. The mutable shared brute-force scoring evaluator is never cached as a candidate delegate. Compilation caches live with the analysis/search results, rather than in a global cache. Candidate timing measures one hash function on one representative input; it is not the Analyzer's generated lookup benchmark. The analyzer search budgets and stopping conditions are unchanged.

### Cost-model selection

Setting `StringAnalyzerConfig.Selection` to `StringHashSelection.CostModel` replaces the timing step with a static estimate. Selection is deterministic for the same candidates in the same order. For repeatable generation, also fix `GeneticAnalyzerConfig.RandomSeed` to a nonzero value or disable the genetic analyzer; its default seed produces a new search on each run. `BenchmarkIterations` is ignored in this mode. The default, `StringHashSelection.Benchmark`, is the selection described above.

`HashBenchmark.GetBestCandidateByCost()` works in three steps:

1. use the lower collision count of the base table and any eligible rounded table. Without `StructureSettings`, use the simulated count.
2. keep the candidates within `CollisionTolerancePercent` of the fewest collisions, exactly as the benchmark selection does.
3. rank by estimated cost weighted by encoded key length. Break ties by fewer collisions, then candidate order.

`HashCost` weights reads, simple operations, and branches at 1, lookups at 2, multiplies at 3, and division or modulo at 20. Conversions, literals, and variable reads are free. Length facts resolve checks and counted loops. Unknown loops use the largest constant step, and unknown branches use the costlier path.

After selection, `HashData.Create()` computes final hash codes and the final table size using `HashTableCapacityFactor`, optional bucket-size optimization, and optional power-of-two modulo rounding. `HashData.HashCodesPerfect` means there are no collisions after applying the final table modulo, which allows `StringStructures` to choose `HashTablePerfect`.

## Default Hash

`DefaultStringHash` is the safe baseline and fallback. It hashes the whole encoded input one unit at a time with a DJB2-like mixer:

* initial seed: `352654597`
* mixer: `(((hash << 5) | (hash >> 27)) + hash) ^ read`
* avalanche: `352654597 + (hash * 1566083941)`

It is available for ASCII bytes, UTF-8 bytes, and UTF-16 code units. When `IgnoreCase` is enabled it applies the same byte-level case folding in the IR builder as the other hash strategies.

The default hash has no additional data and no mandatory early exits.

## Position/Length Analyzer

`PositionLengthAnalyzer` emits a small fixed set of simple hashes based on the first encoded unit, the last encoded unit, and the encoded input length. It is intended as a cheap candidate source for common keyword sets where edge characters and length distinguish many keys.

By default it returns these permutations:

* length only.
* first character.
* first character plus length.
* last character.
* last character plus length.
* first and last character.
* first and last character plus length.

The analyzer prunes candidates that cannot distinguish the analyzed keys. Length variants are emitted only when encoded lengths vary. First-character variants are emitted only when first characters vary, and last-character variants are emitted only when last characters vary. When every key is exactly one encoded unit long, last-character candidates are skipped because the first and last positions are equivalent.

`PositionLengthAnalyzerConfig.IncludeLength` disables length-contribution variants when set to `false`. `PositionLengthAnalyzerConfig.IncludeLastChar` disables last-character variants when set to `false`. Disabling both leaves only useful first-character candidates, which avoids the extra length and tail-position work that can be expensive in generated C-like languages.

Set `StringAnalyzerConfig.PositionLengthAnalyzerConfig` to `null` to disable this analyzer entirely.

## Brute-Force Analyzer

`BruteForceAnalyzer` tries a bounded Cartesian product of:

* fixed string byte segments from `BruteForceGenerator(8)`.
* mixer operations such as identity, add, subtract, xor, multiply, rotates, xor-shift, and square.
* avalanche operations such as identity, multiply by Murmur-derived seeds, and xor-right-shift.

The brute-force segment generator emits left-aligned and right-aligned fixed segments whose offset and length fit inside the shortest encoded key, capped at 8 bytes. This makes the search deterministic and bounded.

The analyzer reuses a `BruteForceStringHash` object while iterating. For each combination it runs the simulator and pushes the best candidates into a fixed-size `MinHeap`. It stops when it reaches maximum fitness or `BruteForceAnalyzerConfig.MaxAttempts`. `MaxReturned` controls how many top candidates are returned to the benchmark selector.

This analyzer is useful when a small byte slice and a simple mixer can already distinguish the dataset.

## Genetic Analyzer

`GeneticAnalyzer` searches the same broad design space without exhaustively enumerating it. It uses a generic genetic engine with genes for:

* selected byte segment.
* mixer random seed.
* mixer iteration count.
* avalanche random seed.
* avalanche iteration count.

Segments come from `SegmentManager`, which combines `BruteForceGenerator`, `EdgeGramGenerator`, `DeltaGenerator`, and `OffsetGenerator`, then removes duplicates. This gives the genetic search fixed edge segments, high-delta byte regions, and full-tail segments.

The generated hash is `GeneticStringHash`. Its mixer and avalanche are built from deterministic `Random` instances seeded by the genes. The available operations include add, subtract, multiply, xor, Murmur-derived multiply constants, rotates, xor-shifts, and square mixing.

The engine currently uses tournament selection, one-point crossover, uniform mutation, elite reinsertion, and max-generation termination. The public knobs are `PopulationSize`, `MaxGenerations`, `ShuffleParents`, and `RandomSeed`.

This analyzer is useful when the best segment and operation mix is not obvious from local exhaustive search.

## GPerf Analyzer

`GPerfAnalyzer` implements the core of GNU gperf-style perfect hashing. It is based on Cichelli-style associated values and searches for projections that are injective for the keyword set:

1. selected byte positions produce distinct tuples.
2. alpha increments turn those tuples into distinct multisets.
3. association values turn the multisets into distinct hash values.

The generated hash is `GPerfStringHash`. It starts from the input length unless `NoLength` is set, then adds `AssociationValues[...]` entries for selected positions. Positions are sorted in gperf order and may include `$`, represented internally as `-1`, for the last byte.

The analyzer supports gperf-like configuration:

* `MaxPositions`: maximum automatic fixed position to consider.
* `KeyPositions`: explicit positions such as `1,4,$`, ranges such as `1-8`, or `*` for all supported dataset positions.
* `SevenBit`: require 7-bit bytes.
* `NoLength`: omit the length contribution.
* `InitialAssociationValue`, `Jump`, `MultipleIterations`, `Random`, `RandomSeed`, and `SizeMultiple`: control association table search.

FastData validates these options more strictly than the gperf CLI. Invalid negative values, unsupported positions, and duplicate key-position selections throw instead of being silently clamped or ignored.

`GPerfAnalyzer.IsAppropriate()` requires a known generator encoding. It also requires ASCII data for ASCII-byte generation and for case-insensitive gperf hashing. It returns no candidates for empty encoded strings or for `SevenBit` data that contains bytes above `0x7f`.

`GPerfStringHash` can add mandatory early exits. It adds a minimum-length early exit when the generated hash assumes at least one byte, and it adds an ASCII-only early exit for ASCII-byte or seven-bit hashes. Its association table is declared directly as immutable IR data and emitted alongside the hash function.

## Projection Analyzer

`ProjectionAnalyzer` splits the search into two independent problems, so it never enumerates the product of read positions and mixers. It is disabled by default and runs beside the other analyzers when `StringAnalyzerConfig.ProjectionAnalyzerConfig` is set.

**Which bytes to read.** Every candidate read is extracted once into a column holding one value per key. The candidates are the widest read (8, 4, 2 or 1 bytes, never narrower than the encoding unit) that fits inside the shortest key, at offsets from the start of the key and, when key lengths vary, from its end. The key length is a column of its own. The analyzer then repeatedly adds the column that splits the still-ambiguous keys the most, until every key is distinct, no column helps, or `MaxReads` is reached. Columns that later picks made redundant are dropped. No hash is evaluated in this step.

**How to mix them.** The selected values are folded into one 64-bit value with the first combine that keeps distinct tuples distinct: `rotl(hash, r) ^ value` for a fixed list of rotations (`r = 0` is a plain xor), then `(hash * K) ^ value`. The result goes through a ladder of finalizers, cheapest first:

* none.
* `hash ^ (hash >> s)`.
* `hash *= K; hash ^= hash >> 32`.
* `hash ^= hash >> 32; hash *= K; hash ^= hash >> 32`.
* the 64-bit Murmur3 finalizer.

Each rung with a constant tries its values in a fixed order (up to `MaxMultipliers` multipliers from a SplitMix64 sequence), and a rung becomes a candidate only when it has fewer simulated collisions than every cheaper rung. The ladder stops at zero collisions. All of this runs over the columns as plain array loops; nothing is compiled during the search.

A table that cannot be perfect is often served just as well by fewer reads, so each shorter prefix of the pick order is mixed and returned as well. The selector decides between them.

The generated hash is `ProjectionStringHash`. Its reads are unconditional, so it adds a minimum-length mandatory early exit that covers the furthest byte it reads. The static `ReadValue`, `Combine` and `Finish` functions on that class define the semantics the search uses, and `GetProgram()` emits the same operations as IR. For every returned candidate the analyzer compiles the IR, hashes all keys and throws if any hash code differs from what the search computed.

**Whole-input fallback.** When the selected reads leave some keys looking identical and `IncludeWholeInput` is set (the default), the analyzer adds a hash in which every byte takes part. It has two forms:

* covering reads. Blocks of the widest read size are placed from the start of the key up to the shortest length, and from the end to cover what longer keys add. The length is included whenever it varies, regardless of `IncludeLength`, because overlapping blocks alone cannot tell `aaaa` from `aaaaa`. The reads and the length together determine the key, so this is a `ProjectionStringHash` with no loop and no branch, mixed through the same combine and finalizer search. It is used when the longest key is at most twice the block-aligned length of the shortest and no more than 8 reads are needed.
* `WholeInputStringHash`, used otherwise. It runs the full-tail loop of `IrHashBuilder.Build()` with `hash = (rotl(hash, 29) ^ word) * K` per 8-byte word and `hash ^= hash >> 32; hash *= K; hash ^= hash >> 32` as the finalizer. It accepts inputs of any length, has no mandatory early exits and is reported as `Whole input`.

The fallback candidates are returned next to the best-effort ones, and the selector chooses between them.

Limits:

* fixed reads are confined to the shortest key, so a dataset with one very short key leaves little to read and goes straight to the looped fallback. There are no guarded reads beyond the minimum length.
* simulated collisions use the same bucket count as the other analyzers, not the final table size.

## IR Hash Builder

`IrHashBuilder` constructs typed FastData IR from hash specifications. There are two paths:

* `BuildOneByOne()` emits the simple serial loop used by `DefaultStringHash`.
* `Build()` emits segment-based hashes used by brute-force and genetic hashes.

For fixed-size segments, `Build()` emits straight-line reads in 8, 4, 2, and 1 byte chunks. Left-aligned segments read from a constant offset. Right-aligned segments compute the offset from `length`.

A segment length of `-1` means a full-tail segment: read from the segment offset through the end of the encoded input. `OffsetGenerator` emits these segments for the genetic analyzer.

Full-tail hashing uses an advanced loop for large inputs. When at least 32 bytes remain, the builder creates four independent 64-bit lanes (`v1` through `v4`). Each loop iteration performs four independent 8-byte reads and mixer updates, then merges the lanes into the main hash. This exposes instruction-level parallelism to the JIT or target compiler because the four lane updates do not depend on each other. After the 32-byte loop, the builder handles remaining 8, 4, 2, and 1 byte tails normally.

Case-insensitive hashes apply ASCII byte folding by OR-ing each read chunk with `0x20` masks. This is intentionally byte-level and must match between generation-time hashing and runtime hashing.

## Code Generation Boundary

`FastDataGenerator` stores the selected `HashProgram` in `StringHashInfo`. `HashProgramImporter` maps its function-local variable IDs and data IDs to the destination program. Byte-array inputs become encoded text, and hash read calls become the existing lookup byte-read builtins. Integer data reduction and the wrapping form of generated offset arithmetic are preserved. Backend preparation resolves names and builtin implementations; the language emitters render the prepared function and storage.

Hash structures call this generated `Hash()` method and then apply the structure-specific modulo or multiplier logic. Equality checks remain separate from hashing, so non-perfect hash tables can still resolve collisions by comparing stored keys.

## Configuration

`StringAnalyzerConfig` enables the position/length, brute-force, genetic and gperf analyzers by default and controls final selection:

* `CollisionTolerancePercent`: maximum percentage increase over the minimum collision count allowed during speed selection. Defaults to `5`; set it to `0` for strict collision priority, or e.g. `10` to allow up to 10% more collisions. Collision-free candidates remain protected for any tolerance.
* `BenchmarkIterations`: number of repeated hash calls used for timing candidates within the configured collision tolerance. Setting it to zero disables timing and selects the highest-fitness candidate among those with the fewest collisions.
* `Selection`: `Benchmark` (default) or `CostModel`. See [Cost-model selection](#cost-model-selection).
* `ProjectionAnalyzerConfig`: `null` by default. Its options are `MaxReads` (default 3, the length does not count), `MaxPositions` (default 32 read positions per end), `IncludeLength` (default true), `IncludeWholeInput` (default true) and `MaxMultipliers` (default 256).
* analyzer-specific config objects can be set to `null` to disable individual analyzers.

The CLI maps analysis levels to this config:

* `Disabled`: no analyzer config; use `DefaultStringHash` directly.
* `Fast`: reduced brute-force attempts, smaller genetic population and generation count, and lower gperf `MaxPositions`.
* `Balanced`: default `StringAnalyzerConfig`.
* `Aggressive`: full brute-force attempts, larger genetic search, and full gperf position range.

## Practical Implications

The framework is optimized for generated lookup code rather than general-purpose hashing:

* it only needs to perform well for the known input set and expected misses.
* perfect modulo distribution is more valuable than general avalanche quality when `HashTablePerfect` is possible.
* position/length hashes are fast to evaluate, prune low-value permutations, and can be restricted to first-character-only when length or last-character access is expensive in the target language.
* short segments can beat whole-string hashes when they are distinctive enough.
* gperf can produce very compact and fast hashes, but only when its position and association search succeeds.
* the default hash keeps generation reliable when analysis is disabled or analyzers fail to improve on the baseline.

## Execution and search costs

The hash IL compiler supports the integral operations, variables, assignments, branches, loops, returns, immutable association tables, and little-endian byte reads used by the built-in strategies. It compiles to the same `StringHashFunc` delegate used for scoring and timing. Brute-force scoring retains specialized delegates for recognized mixers and finalizers, with direct IL compilation as the fallback.

`HashBuildContext` records the established static instruction and search-node costs while constructing IR. Compound assignments still count once, loop bodies are counted once, and flattened construction blocks retain their original search cost. These costs are intentionally stable across representation changes so deterministic candidate ranking is preserved.

`NumericHashInfo.Program` uses the same IR and compiler for the 64-bit avalanche. The existing specialized numeric preparation path remains unchanged.