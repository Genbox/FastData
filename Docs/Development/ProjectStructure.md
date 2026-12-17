# Project Structure

This repository keeps production code under `Src/`, documentation under `Docs/`, scripts under `Scripts/`, repository MSBuild settings under `Locals/`, and the PowerShell module under `Misc/PowerShell/`. `Build.cs` configures the build, tests and packages.

## Projects

* `Src/FastData`: Core generation API, structure selection and construction, hash discovery, and early exits.
* `Src/FastData.Library.Analysis`: In-memory dataset preparation, integer/floating-point segment analysis, whole-set string analysis, and integer merged-region analysis. It has no dependency on Import; see [Analysis](../Architecture/Analysis.md).
* `Src/FastData.Library.TestData`: Deterministic statistical-model datasets shared by the Analysis tests and benchmarks.
* `Src/FastData.Library.Import`: Strict text-file transcoding, line loading, value parsing, and storage-type classification used by the CLI and the Analyzer UI; see [Import](../Architecture/Import.md).
* `Src/FastData.Library.Import.Tests`: Functional coverage for classification, line loading, value parsing, transcoding, and file imports.
* `Src/FastData.Library.Import.Benchmarks`: BenchmarkDotNet coverage for type classification, line loading, value parsing, and Unicode transcoding.
* `Src/FastData.Cli`: Command-line frontend for file-based generation.
* `Src/FastData.Frontend`: Logic shared by the CLI, source generator, and PowerShell module: `AnalysisLevel` and its analysis presets, and `FrontendGenerator`, which generates from arrays whose element types are only known at runtime. It dispatches without reflection over a closed set: keys can be any integer type, `char`, `float`, `double`, or `string`; values can also be `bool`. Enums and other types are rejected.
* `Src/FastData.Frontend.Tests`: Coverage for the frontend dispatch and analysis presets.
* `Src/FastData.Analyzer.UI`: Avalonia desktop app that imports a data file, shows its analysis, and plans, generates, and benchmarks candidate structures.
* `Src/FastData.Analyzer.UI.Tests`: View-model, projection, benchmarking, and headless shell coverage for the Analyzer UI.
* `Src/FastData.Library.Benchmarking`: In-process C# compilation and membership measurement, scheduled through a single-consumer queue.
* `Src/FastData.Library.Ir`: Typed portable intermediate representation, validation, generic optimization, and interpreter.
* `Src/FastData.Library.Ir.Tests`: IR tests, Z3-based optimization verification, and the shared IR test programs in `Fixtures/IrTestPrograms.cs`, which `FastData.Generator.Tests` also compiles.
* `Src/FastData.Library.Ir.FuzzTests`: The long-running optimizer and verifier fuzz tests (`IrOptimizerFuzzTests` and `IrSmtVerifierFuzzTests`) and their program generators. They also compile the shared verifier helpers of `FastData.Library.Ir.Tests`, and run only in the `fuzz` test group.
* `Src/FastData.Library.Testing`: Test vectors, test data, and Roslyn compilation helpers shared by the core, generator, and source generator tests and benchmarks.
* `Src/FastData.Library.Encoding`: Independent integer codecs and ZigZag transforms. Encoding tests and benchmarks consume this library directly.
* `Src/FastData.Generator.Abstractions`: Generator interfaces, configurations, contexts, hash and early-exit IR contracts, and shared numeric representation helpers. It references `FastData.Library.Ir` for direct generation; both the core and IR generators consume it. `PgmSegment` lives alongside the context entry models in `Generators.Contexts.Misc`.
* `Src/FastData.Generator`: Structure-context and built-in early-exit lowering, integer storage selection, backend preparation, and shared IR source emission.
* `Src/FastData.Generator.CSharp`, `Src/FastData.Generator.CPlusPlus`, `Src/FastData.Generator.Rust`, and `Src/FastData.Generator.Python`: The only language backends, targeting .NET 10 C#, C++20, Rust 2021, and Python 3.10 (optionally compiled with Cython) respectively.
* `Src/FastData.Generator.Harness`: Shared harness base: IR feature programs, the native case catalog, Docker management, the abstract snapshot and native tests, and the benchmark controller.
* `Src/FastData.Generator.*.TestHarness`: One xUnit project per language. Each links `Src/FastData.Generator.Harness/Entry/Program.cs` (see `Locals/Test.props`), so it runs its tests under `dotnet test` and its benchmarks with `dotnet run -- benchmark`.
* `Src/FastData.SourceGenerator`: .NET Standard 2.0 Roslyn incremental frontend; reads attributes and invokes the embedded worker.
* `Src/FastData.SourceGenerator.Worker`: .NET 10 generation executable. A binary request preserves typed keys, values, and configuration; generated source is returned on stdout and errors on stderr.
* `Src/FastData.SourceGenerator.Attributes`: Assembly-level attribute API consumed by the source generator. Its enums are linked from `FastData.Generator.Abstractions`, `FastData.Frontend`, and `FastData.Generator.CSharp`; the `SourceGen` symbol moves them into the attributes namespace.
* `Src/FastData.Examples`: Console sample that generates a C# lookup at runtime with `FastDataGenerator` and prints the source.
* `Src/FastData.SourceGenerator.Examples`: Console sample that declares a lookup with the `FastData<T>` assembly attribute and queries the generated class.
* `Src/FastData.Visualizer`: ASP.NET Core static site that animates search algorithms (linear, binary, Eytzinger, interpolation, and 16-ary search) from `wwwroot/`.
* `Src/*Tests`: xUnit tests, snapshot outputs, and source generator verification.
* `Src/*Benchmarks`: BenchmarkDotNet projects, including focused data-analysis and generator benchmarks.

The IR generator references `FastData.Generator.Abstractions` and `FastData.Library.Ir`, and has no dependency on the core construction engine. Applications that construct lookups reference `FastData` as well as their chosen backend. Numeric hash selection and instruction-count metadata are computed in the core before creating the generator configuration.

## Documentation

* `Docs/Index.md`: High-level overview of FastData and the generation pipeline.
* `Docs/Architecture/`: Architecture docs, data-structure docs, and early-exit docs.
* `Docs/Architecture/Import.md`: File encodings, line loading, value parsing, classification, and import benchmarks.
* `Docs/Architecture/ExpressionCompilation.md`: Hash and early-exit IR construction and target-language rendering contracts.
* `Docs/Development/`: Development-oriented documentation for contributors.
* `Docs/Diagrams/`: Architecture and structure diagrams.
* `Docs/Misc/Optimizations.md`: Optimization notes and links to detailed optimization docs.

## Supporting Folders

* `Locals/`: Repository settings that the Genbox.Sdk roles import: NuGet auditing, the library annotations, and the language harness setup in `Test.props`. `Directory.Build.props` also turns on ConfigureAwait.Fody for every project whose name does not end in `Tests`; `FastData.Analyzer.UI` opts out because UI code must resume on the UI thread. Do not commit secrets or environment-specific values.
* `Misc/PowerShell/`: The `Genbox.FastData` PowerShell module (`Genbox.FastData/`) and the smoke test that Builder runs when it packs the module.
* `Scripts/`: `GenerateAnalyzerTestData.ps1`, which regenerates the analyzer datasets in `TestData/`.
* `TestData/`: Sample datasets, stored in Git LFS. The analyzer UI tests read some of them.
* `.github/`: The CI, CodeQL and NuGet release workflows.