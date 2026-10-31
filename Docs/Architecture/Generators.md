# Generators

Language generators are the boundary between the language-neutral FastData core and target-language source code. The core pipeline selects a structure, prepares a context, builds a generator config, and then hands both to an `ICodeGenerator` implementation.

## Numeric preparation

Numeric generation and analysis require `unmanaged`, `INumber<TKey>`, and `IMinMaxValue<TKey>` key types. Supported primitive types remain unchanged. String overloads are separate. Numeric test and benchmark data call the core APIs directly with the same constraints.

Deduplication shares generic fixed-domain maps, bounded range maps, bitsets, and vectorized min/max scans. Range checks use unsigned distances before adding one, and offsets preserve signed and unsigned extremes. The `char` min/max scan uses a `ushort` SIMD view. Floating-point keys use sorted compaction; prediction coordinates retain their IEEE representation and canonicalize zero where required.

Numeric properties, early exits, and identity hashing use static numeric operations instead of boxed converters. Bulk hashing uses a static hash policy for identity or avalanche hashing. Typed preparation supplies key-storage estimates and hash-storage requirements to shared structures; string key-length structures operate directly on strings.

PGM construction uses generic numeric operations for key conversion, comparisons, sentinel values, and segment evaluation. Its piecewise-linear model uses `Int128` coordinates and arithmetic; floating-point keys are mapped to ordered unsigned coordinates before construction. Recursive levels retain the same error bounds and lookup rounding margins.

Hash candidate scoring retains each concrete evaluator through the key loop. Built-in mixer and avalanche expressions use specialized implementations, with compiled delegates retained for custom expressions. Segment modes are selected per candidate, and byte reads use eight-byte chunks with explicit four-, two-, and one-byte tails. Bucket indexing uses masking for power-of-two sizes and remainder otherwise; table construction keeps membership and value-storage decisions outside its scatter loops.

The `BruteForcePolicyBenchmarks`, `BruteForceEnumerationBenchmarks`, and `BucketPolicyBenchmarks` classes measure evaluator throughput, candidate enumeration, and bucket/table construction. Run them through `FastData.Benchmarks` using the corresponding `--filter`.

## IR generation

The context and core configuration are lowered into a portable `FastDataProgram`. Its contract describes membership, values, enumeration, direct storage, and exported constants. Preparation resolves builtin implementations and gives records, fields, data, and functions stable target names. C#, C++20, and Rust emitters render that prepared contract.

Core owns structure selection, hashes, early exits, storage facts, and source-value nullability. Public CLR properties become named IR model records. Internal storage records are separate from user models, allowing C# to emit hash entries as inline structs. Renderers own syntax, configured public API shape, literals, and target-specific operations.

There are no template-based language backends. See [CreatingGenerators.md](../Development/CreatingGenerators.md) for backend authoring.

## Configuration

Generation, analyzer and language-generator configurations are immutable records. Use initializers for new configurations and `with` expressions to derive configurations from existing ones. `StructureType.Auto` selects a structure automatically. Advanced settings are typed properties, for example `new StructureSettings { HashTableCapacityFactor = 2f }`. Nested analyzer configurations share immutable defaults.

## Reusable generation analysis

`FastDataGenerator.Analyze(keys, config)` returns a `GenerationInfo<TKey>` with the selected structure, unique keys, early exits, hash metadata, capabilities, dimensions and memory estimates. FastData copies the keys and retains the immutable configuration. String analysis takes an encoding, which must match the generator used later.

```csharp
GenerationInfo<int> info = FastDataGenerator.Analyze(keys, new NumericDataConfig());
GenerationInfo<int> hashTable = FastDataGenerator.Analyze(info, StructureType.HashTable);
GenerationResult result = FastDataGenerator.Generate(hashTable, generator);
```

Candidates share typed numeric or string analysis retained by `GenerationInfo`. Structure-to-hash maps reference one shared default hash analysis for compatible structures, with separate Bloom and string ConstMap instances. Each hash analysis retains its function, expression metadata and computed hash codes; table sizing is cached separately. Generation consumes the prepared configuration and constructs the selected tables once; subsequent generation calls reuse them. Public metadata and key views are read-only. Analysis and construction failures propagate to the caller, preserving the selected structure rather than silently changing the reported decisions.

`MemoryUsage` describes logical generated data, with separate key, structure and hash auxiliary components. Unknown components have null byte counts. Estimates precede target-specific layout and type reduction; string key estimates use eight-byte references and UTF-16 payloads. Runtime headers, alignment, generated code and the retained analysis cache are outside this estimate. The reusable analysis API currently describes membership lookups; keyed generation continues through `GenerateKeyed`.

Each structure declares its capabilities in `GetInfo(keys)`, which returns a `StructureInfo` containing mandatory exits, dimensions and memory estimates. The result includes validation `Errors`; `IsSuccess` is true when that list is empty. Automatic selection skips unsuccessful candidates, while explicit selection reports their errors. Generation calls `Create(keys, values)` only after successful validation which returns null if the construction search fails. Immediate automatic selection retries another structure; explicit selection and deferred generation report the construction failure.