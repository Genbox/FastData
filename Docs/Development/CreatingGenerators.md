# Creating Generators

All language generation uses the portable IR. Core analysis and context generators own structure selection, hash strategy, early exits, storage decisions, and capability facts. Renderers consume those facts and select target syntax.

## Pipeline

1. `FastDataGenerator` selects and constructs a structure context and its `GeneratorConfigBase` metadata.
2. `ContextLowerer` in `FastData.Generator` converts the context into a typed `FastDataProgram` with lookup, values, enumeration, and direct-storage contracts.
3. Hash functions and early exits are built directly as portable IR and imported into the lookup program, sharing their semantics across backends.
4. Preparation names records/data/functions, selects builtin implementations, and preserves source facts such as value nullability and public model fields.
5. A backend derived from `CodeGenerator` creates a `SourceEmitter`. The emitter renders prepared declarations and public APIs without selecting a different lookup algorithm or inventing capabilities.

Each language has a generator that takes a `CodeGeneratorConfig`, or a config derived from it that adds options for the language.

For cancellable generation, set `CancellationToken` on a new generator instance.

Custom CLR values are captured from public readable properties into named IR records, including nested records and null references. Internal entry records are marked separately for inline value storage. Value nullability comes from core source-value metadata, excluding padded storage slots.

## Names

The caller chooses names that are valid in the target language. Generators do not check class, package, namespace, model, or field names against the reserved words, keywords, or built-in names of the target language, such as `undefined` in JavaScript, and do not reject, rename, or escape a name because of them. Do not add lists of such names to a generator.

A generator may change the casing of a name to follow the conventions of the language, as Java and Go do, and the caller accounts for the result: a Java record component named `Default` becomes `default`. Otherwise it may rename only to keep names in its own output apart, such as two models with the same name, or a model named like a generated helper or constant.

## Requirements

Generator libraries target .NET 10. The Roslyn entry point and its attribute assembly retain .NET Standard 2.0 for compiler-host compatibility; generation runs in a bundled .NET 10 worker. The build machine must have the .NET 10 runtime available through `DOTNET_HOST_PATH` or `dotnet` on PATH. The worker is embedded in the analyzer package, extracted once into a content-addressed temporary directory, and reused by later requests. Cancellation stops the worker. PowerShell requires version 7.6 or newer.

## Verification

Each language has an xUnit harness project, `Src/FastData.Generator.<Language>.TestHarness`, whose tests derive from `HarnessTests<TBackend>` in `Src/FastData.Generator.Harness`. A new backend needs a `HarnessBackend` with a public parameterless constructor and a one-line test class:

```csharp
public sealed class MyHarnessTests(NativeHarnessFixture fixture) : HarnessTests<MyHarnessBackend>(fixture);
```

Create it with the `Genbox.Sdk.Test` SDK and give it the `.TestHarness` suffix: `Src/Directory.Build.props` then enables Verify, references the shared base, and links the shared entry point in `Src/FastData.Generator.Harness/Entry/Program.cs`.

```powershell
dotnet Build.cs -- test --configuration Debug
dotnet test --project Src/FastData.Generator.<Language>.TestHarness -c Debug -- --filter-not-trait "Requires=Docker"
```

Every harness inherits these tests:

* **Feature program snapshots.** Hand-written IR programs in `Features/FeaturePrograms.cs` exercise literals, arithmetic, comparisons, logic, conversions, control flow, data, calls, and builtins. Each backend's output is snapshotted with Verify under `Verify/<Backend>/Feature_*.verified.txt` in its harness project. The programs are built with the backend's own encoding and native builtins, so a snapshot also shows which builtins fall back to IR.
* **Lookup snapshots.** A few small lookups generated through the full pipeline snapshot each emitter's public API (`Lookup_*.verified.txt`). A harness can also snapshot the options of its own generator (`Config_*.verified.txt`).
* **Coverage.** `FindMissing_AllFeaturePrograms_ReturnsNoMissingConstructs` fails when an IR node, operation, conversion, type, character kind, or builtin is not used by any feature program, so adding one to the IR requires extending the programs.
* **Native tests.** Every shared vector, early-exit dataset, feature case, and feature program is compiled and run in the backend's pinned Docker image, checking membership, values, enumeration, and slices whenever core promises them. These tests carry the `Requires=Docker` trait and fail rather than skip when Docker is unavailable. Feature programs are self-checking: the generated program compares each function's results with the IR interpreter's.

To approve snapshot changes, review the `.received.txt` files and rename them to `.verified.txt`.

### Benchmarks

```powershell
dotnet run -c Release --project Src/FastData.Generator.<Language>.TestHarness -- benchmark --dry-run
dotnet run -c Release --project Src/FastData.Generator.<Language>.TestHarness -- benchmark --filter '*HashTable*'
dotnet run -c Release --project Src/FastData.Generator.<Language>.TestHarness -- benchmark --plot --filter '*HashTable*'
```

Each harness benchmarks its own backends. Histories go to the shared `BenchmarkResults` directory, so `--plot` from any harness shows every language's series. The diagnostic options (`--emit-only`, `--list`, `--invocations`, `--samples`, `--warmups`, `--size`, `--key-length-size`, `--output`) select the fixed-sample runner instead of the adaptive controller.

For analyzer-specific hash coverage, `StringAnalyzerConfig.IncludeDefaultHash = false` excludes the default hash from candidate selection. The native feature cases assert the chosen core hash name so brute-force, genetic, and gperf coverage cannot silently fall back to another implementation.

Floating-point value checks compare independently captured integer bits, including NaN payloads and the sign of zero. The native catalog also exercises default and xxHash64 full-tail string hash loops around read and lane boundaries, with and without ASCII case folding.