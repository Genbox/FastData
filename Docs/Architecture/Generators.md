# Generators

Language generators are the boundary between the language-neutral FastData core and target-language source code. The core pipeline selects a structure, prepares a context, builds a generator config, and then hands both to an `ICodeGenerator` implementation.

## Template Generation

Language generators derive from `TemplatedCodeGenerator`. The base class creates a common variable set for templates:

* `Model`: Key/value type metadata.
* `Context`: The raw structure context.
* `TypeMap`: Target-language type and literal formatting.
* `GeneratorConfig`: Numeric or string generator configuration.
* `Data`: Template-friendly DTO derived from the context.

Each language generator adds its own config object and renders `Templates/<Language>/<StructureName>.tt`. Shared includes in each language folder define headers, helper functions, metadata constants, and footers.

The template layer is responsible for target-language details:

* type names and literals through `TypeMap`.
* public API shape and configured class/module options.
* helper function emission.
* early-exit expression rendering.
* final equality checks and miss handling.
* target-language restrictions, such as unsupported branch styles.

Structure contexts are deliberately small and serializable into template-friendly DTOs. `TemplatedCodeGenerator` converts many raw contexts into `TemplateData` objects so templates do not need to understand spans, generics, or internal analysis types.

Generator authors should keep target-specific decisions in the generator package and keep the core pipeline language-neutral. See [CreatingGenerators.md](../Development/CreatingGenerators.md) for generator authoring rules.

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