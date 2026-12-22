#!/usr/bin/env dotnet
// The Builder actions of this repository. Run "dotnet Build.cs -- --help" for the actions and options.
// global.json pins Genbox.Sdk.Build, the SDK that references Builder.
#:sdk Genbox.Sdk.Build

return BuilderHost.Run(args,
[
    new Solution("FastData.slnx",
        Package.Library("Genbox.FastData"),
        Package.Library("Genbox.FastData.Generator.Abstractions"),
        Package.Library("Genbox.FastData.Generator"),
        Package.Library("Genbox.FastData.Generator.CSharp"),
        Package.Library("Genbox.FastData.Generator.CPlusPlus"),
        Package.Library("Genbox.FastData.Generator.Rust"),
        Package.Library("Genbox.FastData.Generator.Python"),
        Package.Library("Genbox.FastData.Library.Ir"),
        Package.Library("Genbox.FastData.Library.Encoding"),
        Package.SourceGenerator("Genbox.FastData.SourceGenerator"),
        Package.Tool("Genbox.FastData.Cli")),
    new Test("*.Tests"),
    // The IR fuzz tests run for a long time. Run them with "dotnet Build.cs -- test --group fuzz".
    new Test("FastData.Library.Ir.FuzzTests") { Group = "fuzz" },
    // The native harness tests compile and run the generated code in Docker.
    new Test("*.TestHarness"),
    new PowerShellModule("Misc/PowerShell/Genbox.FastData/Genbox.FastData.psd1")
    {
        Projects =
        [
            "FastData.Frontend",
            "FastData.Generator.CSharp",
            "FastData.Generator.CPlusPlus",
            "FastData.Generator.Rust"
        ],
        SmokeTest = "Misc/PowerShell/Test-Module.ps1"
    },
    new Benchmark("FastData.Benchmarks"),
    new Benchmark("FastData.Library.Analysis.Benchmarks"),
    new Benchmark("FastData.Library.Import.Benchmarks")
]);
