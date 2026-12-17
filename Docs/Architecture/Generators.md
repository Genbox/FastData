# Generators

Language generators are the boundary between the language-neutral FastData core and target-language source code. The core pipeline selects a structure, prepares a context, builds a generator config, and then hands both to an `ICodeGenerator` implementation.

## Numeric preparation

Numeric generation and analysis require `unmanaged`, `INumber<TKey>`, and `IMinMaxValue<TKey>` key types. Supported primitive types remain unchanged. String overloads are separate. Numeric test and harness classes call the core APIs directly and do not depend on the frontend.

Deduplication shares generic fixed-domain maps, bounded range maps, bitsets, and vectorized min/max scans. The one-byte map still avoids a range scan. Range checks use unsigned distances before adding one, and bounded map offsets use unchecked arithmetic to handle signed and unsigned extremes. The `char` min/max scan uses a `ushort` SIMD view. Floating-point keys use sorted compaction; bit coordinates retain their IEEE representation and canonicalize zero where required.

Numeric property analysis, early exits, identity hashing, and PGM arithmetic use static numeric members instead of boxed converters. Bulk numeric hashing specializes its loop with a static hash policy, including the avalanche finalizer, without per-key delegates. PGM uses a generic model with Int128 arithmetic after floating keys have been converted to ordered integer coordinates. Type-specific code remains where representation matters, such as floating-point bit patterns and next-representable values. Typed preparation supplies key-storage estimates and hash-storage requirements to shared structures; those structures do not rediscover them from the key type. String-only key-length structures use string keys directly. PGM segmentation uses generic struct readers and sinks instead of per-key callbacks. String analysis specializes encoding and case handling before entering its loops, and numeric hashing selects zero normalization once per batch. Brute-force hash evaluation specializes recognized built-in mixer and avalanche expressions, preserving compiled delegates as a fallback for custom expressions.

Batch scoring retains the concrete evaluator through the key loop. Full-tail, fixed-left, and fixed-right segment modes are selected per candidate; byte reads use 8-byte chunks followed by explicit 4/2/1-byte tails. Bucket layout and table construction select masking for power-of-two sizes and remainder otherwise. Compact, perfect-hash, and key-length construction specialize membership versus key/value storage before their scatter loops.

## IR generation

The context and core configuration are lowered into a portable `FastDataProgram`. Its contract describes membership, values, enumeration, direct storage, and exported constants. Preparation resolves builtin implementations and gives records, fields, data, and functions stable target names. C#, C++20, Rust, and Python emitters render that prepared contract. Function parameters use `fdArg0` and locals use `fdVar0`, each numbered from zero.

Storage preparation visits shared expressions once and names text longer than 4,096 UTF-16 units. Private backing keeps embedded copies independent.

Core owns structure selection, hashes, early exits, storage facts, and source-value nullability. Public CLR properties become named IR model records. Internal storage records are separate from user models, allowing C# to emit hash entries as inline structs. Renderers own syntax, configured public API shape, literals, and target-specific operations. Frontend C# string-key lookups return a miss for a null query and expose non-null keys through enumeration and direct access. A custom IR lookup defines its own null-key behavior.

There are no template-based language backends. See [CreatingGenerators.md](../Development/CreatingGenerators.md) for backend authoring and [Contributing.md](../Development/Contributing.md) for build and harness test commands.

## Configuration

Generation, analyzer and language-generator configurations are immutable records. Use initializers for new configurations and `with` expressions to derive configurations from existing ones. `StructureType.Auto` selects a structure automatically. Advanced settings are typed properties, for example `new StructureSettings { HashTableCapacityFactor = 2f }`. Nested analyzer configurations share immutable defaults.

Source-generator incremental keys hash the serialized worker request, including the exact UTF-16 code units of attribute strings and characters. A semantic edit to those constants invalidates the cached generated source. FastData attributes request exact lookups and report a configuration diagnostic for a forced Bloom filter; approximate membership requires `DataConfig.AllowApproximation` in the runtime generation API.

## Reusable generation analysis

`FastDataGenerator.Analyze(keys, config)` returns a `GenerationInfo<TKey>` with the selected structure, unique keys, early exits, hash metadata, capabilities, dimensions and memory estimates. FastData copies the keys and retains the immutable configuration. String analysis takes an encoding, which must match the generator used later.

```csharp
GenerationInfo<int> info = FastDataGenerator.Analyze(keys, new NumericDataConfig());
GenerationInfo<int> hashTable = FastDataGenerator.Analyze(info, StructureType.HashTable);
GenerationResult result = FastDataGenerator.Generate(hashTable, generator);
```

The overloads that take a `CancellationToken` cancel one analysis request. Pass a fresh token when analyzing another structure. A canceled search leaves completed analysis available for reuse and can be retried.

Candidates share typed numeric or string analysis retained by `GenerationInfo`. Structure-to-hash maps reference one shared default hash analysis for compatible structures, with separate Bloom and string ConstMap instances. Each hash analysis retains its function, expression metadata and computed hash codes; table sizing is cached separately. Generation consumes the prepared configuration and constructs the selected tables once; subsequent generation calls reuse them. Public metadata and key views are read-only. Analysis and construction failures propagate to the caller, preserving the selected structure rather than silently changing the reported decisions.

`MemoryUsage` describes logical generated data, with separate key, structure and hash auxiliary components. Unknown components have null byte counts. Estimates precede target-specific layout and type reduction; string key estimates use eight-byte references and UTF-16 payloads. Runtime headers, alignment, generated code and the retained analysis cache are outside this estimate. The reusable analysis API currently describes membership lookups; keyed generation continues through `GenerateKeyed`.

Each structure declares its capabilities in `GetInfo(keys)`, which returns a `StructureInfo` containing mandatory exits, dimensions and memory estimates. The result includes validation `Errors`; `IsSuccess` is true when that list is empty. Automatic selection skips unsuccessful candidates, while explicit selection reports their errors. Generation calls `Create(keys, values)` only after successful validation which returns null if the construction search fails. Immediate automatic selection retries another structure; explicit selection and deferred generation report the construction failure.