# Creating Generators

All language generation uses the portable IR. Core analysis and context generators own structure selection, hash strategy, early exits, storage decisions, and capability facts. Renderers consume those facts and select target syntax.

## Pipeline

1. `FastDataGenerator` selects and constructs a structure context and its `GeneratorConfigBase` metadata.
2. `ContextLowerer` in `FastData.Generator` converts the context into a typed `FastDataProgram` with lookup, values, enumeration, and direct-storage contracts.
3. Hash functions and early exits are built directly as portable IR and imported into the lookup program, sharing their semantics across backends.
4. Preparation names records/data/functions, selects builtin implementations, and preserves source facts such as value nullability and public model fields.
5. A backend derived from `CodeGenerator` creates an `SourceEmitter`. The emitter renders prepared declarations and public APIs without selecting a different lookup algorithm or inventing capabilities.

Use `CSharpCodeGenerator`, `CPlusPlusCodeGenerator`, `RustCodeGenerator`, or `PythonCodeGenerator`. C# accepts `CSharpCodeGeneratorConfig`, including namespace, public/internal visibility, and static/instance/struct shape. C++, Rust, and Python accept `CodeGeneratorConfig`; Python also takes a `PythonVariant`. The CLI, source generator, and PowerShell module do not expose Python yet.

**Migrating C# generators from 0.2.0** — Remove assignments to `CSharpCodeGeneratorConfig.ConditionalBranchType` and references to `BranchType`. The C# emitter now chooses between `switch` and `if` based on the comparisons and string encoding. There is no longer an option to force `if` statements.

Custom CLR values are captured from public readable properties into named IR records, including nested records and null references. Internal entry records are marked separately for inline value storage; the C# backend emits them as structs. Value nullability comes from core source-value metadata, excluding padded storage slots.

## Target requirements

Generated C# requires .NET 10 and a current C# compiler. Generator libraries also target .NET 10. The Roslyn entry point and its attribute assembly retain .NET Standard 2.0 for compiler-host compatibility; generation runs in a bundled .NET 10 worker. The build machine must have the .NET 10 runtime available through `DOTNET_HOST_PATH` or `dotnet` on PATH. The worker is embedded in the analyzer package, extracted once into a content-addressed temporary directory, and reused by later requests. Cancellation stops the worker. PowerShell requires version 7.6 or newer. C++ output requires C++20. Rust output targets edition 2021 and uses the standard library.

For Rust, `ITEM_COUNT` is `usize`; public metadata constants use upper snake case. Keys are exposed as plain references through iterators and slices. Non-null reference values use `Option<&T>` for lookup success; datasets containing null values retain an inner `Option` to distinguish a found null from a missing key. Model types and fields are public.

Python output requires Python 3.10 or newer and only the standard library. A module defines one class per table with static `contains`, `try_lookup`, `keys`, `values`, and the available slices; `try_lookup` returns `(True, value)` or `(False, None)`, so a stored `None` stays distinct from a missing key. Byte encodings store text as `bytes`, and UTF-16 as tuples of code units; keys must be passed in the same form. Integers keep fixed-width semantics through explicit masks. Single-precision keys are rounded to 32 bits, and single-precision NaN payloads survive through a `float` subclass carrying the bits. Private module members are prefixed with `_fd_` and the class name, so several tables can share one module.

`PythonVariant.Cython` emits the same source with a Cython directive header, so `cythonize -i lookup.py` compiles it unchanged.

## Verification

Each language has an xUnit harness project, `Src/FastData.Generator.<Language>.TestHarness`, whose tests derive from `HarnessTests<TBackend>` in `Src/FastData.Generator.Harness`. A new backend needs a `HarnessBackend` with a public parameterless constructor and a one-line test class:

```csharp
public sealed class RustHarnessTests(NativeHarnessFixture fixture) : HarnessTests<RustHarnessBackend>(fixture);
```

Give the project the `.TestHarness` suffix: `Imports/TestHarness.props` then makes it an xUnit project, references the shared base, and links the shared entry point in `Misc/TestHarness/Program.cs`.

```powershell
dotnet test --solution FastData.slnx -c Debug
dotnet test --project Src/FastData.Generator.Rust.TestHarness -c Debug -- --filter-not-trait "Requires=Docker"
```

Every harness inherits these tests:

* **Feature program snapshots.** Hand-written IR programs in `Features/FeaturePrograms.cs` exercise literals, arithmetic, comparisons, logic, conversions, control flow, data, calls, and builtins. Each backend's output is snapshotted with Verify under `Verify/<Backend>/Feature_*.verified.txt` in its harness project. The programs are built with the backend's own encoding and native builtins, so a snapshot also shows which builtins fall back to IR.
* **Lookup snapshots.** A few small lookups generated through the full pipeline snapshot each emitter's public API (`Lookup_*.verified.txt`). The C# harness also snapshots its declaration options, and the Python harness its Cython variant and text encodings (`Config_*.verified.txt`).
* **Coverage.** `FeatureProgramsCoverEveryIrConstruct` fails when an IR node, operation, conversion, type, character kind, or builtin is not used by any feature program, so adding one to the IR requires extending the programs.
* **Native tests.** Every shared vector, early-exit dataset, feature case, and feature program is compiled and run in the backend's pinned Docker image, checking membership, values, enumeration, and slices whenever core promises them. These tests carry the `Requires=Docker` trait and fail rather than skip when Docker is unavailable. Feature programs are self-checking: the generated program compares each function's results with the IR interpreter's.

To approve snapshot changes, review the `.received.txt` files and rename them to `.verified.txt`.

### Benchmarks

```powershell
dotnet run -c Release --project Src/FastData.Generator.Rust.TestHarness -- benchmark --dry-run
dotnet run -c Release --project Src/FastData.Generator.CSharp.TestHarness -- benchmark --filter '*HashTable*'
dotnet run -c Release --project Src/FastData.Generator.CSharp.TestHarness -- benchmark --plot --filter '*HashTable*'
```

Each harness benchmarks its own backends. Histories go to the shared `BenchmarkResults` directory, so `--plot` from any harness shows every language's series. The diagnostic options (`--emit-only`, `--list`, `--invocations`, `--samples`, `--warmups`, `--size`, `--key-length-size`, `--output`) select the fixed-sample runner instead of the adaptive controller.

For analyzer-specific hash coverage, `StringAnalyzerConfig.IncludeDefaultHash = false` excludes the default hash from candidate selection. The native feature cases assert the chosen core hash name so brute-force, genetic, and gperf coverage cannot silently fall back to another implementation.

The C# native gate compiles and executes generated programs against the .NET 10 reference assemblies and runtime in the pinned SDK image.

Floating-point value checks compare independently captured integer bits, including NaN payloads and the sign of zero. The native catalog also exercises default and xxHash64 full-tail string hash loops around read and lane boundaries, with and without ASCII case folding.