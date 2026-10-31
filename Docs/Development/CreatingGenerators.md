# Creating Generators

All language generation uses the portable IR. Core analysis and context generators own structure selection, hash strategy, early exits, storage decisions, and capability facts. Renderers consume those facts and select target syntax.

## Pipeline

1. `FastDataGenerator` selects and constructs a structure context and its `GeneratorConfigBase` metadata.
2. `ContextLowerer` in `FastData.Generator` converts the context into a typed `FastDataProgram` with lookup, values, enumeration, and direct-storage contracts.
3. `ExpressionProgramLowerer` validates structured expression-tree control flow. `ExpressionTranslator` translates it to portable IR, sharing hash and early-exit semantics across backends.
4. Preparation names records/data/functions, selects builtin implementations, and preserves source facts such as value nullability and public model fields.
5. A backend derived from `CodeGenerator` creates a `SourceEmitter`. The emitter renders prepared declarations and public APIs without selecting a different lookup algorithm or inventing capabilities.

Use `CSharpCodeGenerator`, `CPlusPlusCodeGenerator`, or `RustCodeGenerator`. C# accepts `CSharpCodeGeneratorConfig`, including namespace, public/internal visibility, static/instance/struct shape, and conditional branch policy. C++ and Rust accept `CodeGeneratorConfig`.

Custom CLR values are captured from public readable properties into named IR records, including nested records and null references. Internal entry records are marked separately for inline value storage; the C# backend emits them as structs. Value nullability comes from core source-value metadata, excluding padded storage slots.

## Target requirements

Generated C# requires .NET 10 and a current C# compiler. Generator libraries also target .NET 10. The Roslyn entry point and its attribute assembly retain .NET Standard 2.0 for compiler-host compatibility; generation runs in a bundled .NET 10 worker. The build machine must have the .NET 10 runtime available through `DOTNET_HOST_PATH` or `dotnet` on PATH. The worker is embedded in the analyzer package, extracted into a temporary directory for each request, and removed after completion. Cancellation stops the worker. PowerShell requires version 7.6 or newer. C++ output requires C++20. Rust output targets edition 2021 and uses the standard library.

For Rust, `ITEM_COUNT` is `usize`; public metadata constants use upper snake case. Keys are exposed as plain references through iterators and slices. Non-null reference values use `Option<&T>` for lookup success; datasets containing null values retain an inner `Option` to distinguish a found null from a missing key. Model types and fields are public.

## Verification

Run the generator unit tests and the shared native correctness runner:

```powershell
dotnet test --project Src/FastData.Generator.Tests/FastData.Generator.Tests.csproj -c Debug
dotnet run --project Src/FastData.Ir.TestHarness.Runner/FastData.Ir.TestHarness.Runner.csproj -c Debug
```

The native runner uses the language backends in `FastData.Generator.<Language>.TestHarness` and shared support in `FastData.Generator.Harness`. It compiles and executes generated output in pinned Docker images, checking the shared lookup vectors and exposed capabilities. `FastData.Ir.BenchmarkHarness.Runner` reuses those backends for benchmarks.

CLI and source generator tests retain Verify snapshots of public output. Review generated `.received.txt` files before updating their `.verified.txt` counterparts.