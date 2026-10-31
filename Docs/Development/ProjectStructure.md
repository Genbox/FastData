# Project Structure

This repository keeps production code under `Src/`, documentation under `Docs/`, build scripts under `Scripts/`, and local machine overrides under `Locals/`.

## Projects

* `Src/FastData`: Core generation API, structure selection, early exits, and structure contexts.
* `Src/FastData.Library.Analysis`: Strict text-file transcoding, line loading and type classification, dataset preparation, integer/floating-point segment analysis, whole-set string analysis, and integer merged-region analysis.
* `Src/FastData.Library.Import`: Strict text-file transcoding, line loading, value parsing, and storage-type classification shared by the Analyzer and its UI; see [Import](../Architecture/Import.md).
* `Src/FastData.Library.Import.Tests`: Functional coverage for classification, line loading, value parsing, transcoding, and file imports.
* `Src/FastData.Library.Import.Benchmarks`: BenchmarkDotNet coverage for type classification, line loading, value parsing, and Unicode transcoding.
* `Src/FastData.Cli`: Command-line frontend for file-based generation.
* `Src/FastData.Frontend`: Shared array dispatch and analysis presets for frontends. The CLI and PowerShell module use `FrontendGenerator` for membership and keyed generation from runtime-typed arrays.
* `Src/FastData.Frontend.Tests`: Coverage for frontend dispatch and analysis presets.
* `Src/FastData.Library.Analysis.UI`: Avalonia desktop application with feature-local projectors and view models for inspecting integer, floating-point, and string datasets.
* `Src/FastData.Library.TestData`: Deterministic statistical-model datasets shared by analyzer tests and benchmarks.
* `Src/FastData.Library.Benchmarking`: In-process C# compilation and membership measurement, scheduled through a single-consumer queue.
* `Src/FastData.Library.Ir`: Typed portable intermediate representation, validation, and interpreter.
* `Src/FastData.Generator`: Structure-context lowering, backend preparation, and shared IR source emission.
* `Src/FastData.Generator.CSharp`, `Src/FastData.Generator.CPlusPlus`, and `Src/FastData.Generator.Rust`: IR-based language backends.
* `Src/FastData.Generator.Harness`: Shared feature programs, native case catalog, Docker execution, snapshot tests, and benchmark controller.
* `Src/FastData.Generator.*.TestHarness`: One xUnit project per language, with a shared entry point for tests and benchmarks.
* `Src/FastData.SourceGenerator`: .NET Standard 2.0 Roslyn incremental frontend that reads attributes and invokes its embedded .NET 10 worker.
* `Src/FastData.SourceGenerator.Worker`: .NET 10 generation executable; typed keys, values, and configuration cross a binary protocol, with generated source returned on stdout.
* `Src/FastData.SourceGenerator.Attributes`: Assembly-level attribute API consumed by the source generator.
* `Src/*Tests`: xUnit tests, snapshot outputs, and source generator verification.
* `Src/*Benchmarks`: BenchmarkDotNet projects, including focused data-analysis and generator benchmarks.

## Search visualizer

`Src/FastData.Visualizer` hosts an interactive browser visualization of linear, binary, interpolation, 16-ary, and Eytzinger searches. Run `dotnet run --project Src/FastData.Visualizer/FastData.Visualizer.csproj` and open the displayed local URL. Select an algorithm, dataset, and target, then step through the search or play the animation. Array and tree views support zooming and panning; preferences are saved in the browser. The page loads p5.js from jsDelivr.

## Documentation

* `Docs/Index.md`: High-level overview of FastData and the generation pipeline.
* `Docs/Architecture/`: Architecture docs, data-structure docs, and early-exit docs.
* `Docs/Architecture/Import.md`: File encodings, line loading, value parsing, classification, and import benchmarks.
* `Docs/Architecture/ExpressionCompilation.md`: Expression lowering and target-language rendering contracts.
* `Docs/Development/`: Development-oriented documentation for contributors.
* `Docs/Diagrams/`: Architecture and structure diagrams.
* `Docs/Misc/Optimizations.md`: Optimization notes and links to detailed optimization docs.

## Supporting Folders

* `Imports/`: Shared project imports used by repository projects.
* `Locals/`: Machine-local MSBuild overrides. Do not commit secrets or environment-specific values.
* `.github/`: Issue templates and CI workflows.