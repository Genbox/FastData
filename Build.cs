#!/usr/bin/env dotnet
// The Builder actions of this repository. Run "dotnet Build.cs -- --help" for the actions and options.
// global.json pins Genbox.Sdk.Build, the SDK that references Builder.
#:sdk Genbox.Sdk.Build

// The tool and the source generator ship no XML documentation and no symbol package.
IReadOnlyList<string> applicationRules = [.. PackagePolicy.DefaultValidationRules.Where(static rule => rule != "XmlDocumentationMustBePresent")];

return BuilderHost.Run(args, new BuildSettings
{
    PackagePolicy = new PackagePolicy
    {
        RequireSymbols = true,
        ValidationRules = [.. PackagePolicy.DefaultValidationRules, "Symbols"],
        Packages =
        [
            new Package("Genbox.FastData"),
            new Package("Genbox.FastData.Generator.Abstractions"),
            new Package("Genbox.FastData.Generator"),
            new Package("Genbox.FastData.Generator.CSharp"),
            new Package("Genbox.FastData.Generator.CPlusPlus"),
            new Package("Genbox.FastData.Generator.Rust"),
            new Package("Genbox.FastData.Generator.Python"),
            new Package("Genbox.FastData.Library.Ir"),
            new Package("Genbox.FastData.Library.Encoding"),
            new Package("Genbox.FastData.SourceGenerator") { RequireSymbols = false, ValidationRules = applicationRules },
            new Package("Genbox.FastData.Cli") { RequireSymbols = false, ValidationRules = applicationRules }
        ]
    },
    Actions =
    [
        new Test("Src/*.Tests/*.Tests.csproj"),
        // The IR fuzz tests run for a long time. Run them with "dotnet Build.cs -- test --group fuzz".
        new Test("Src/FastData.Library.Ir.FuzzTests/FastData.Library.Ir.FuzzTests.csproj") { Group = "fuzz" },
        // The native harness tests compile and run the generated code in Docker.
        new Test("Src/*.TestHarness/*.TestHarness.csproj"),
        new Pack("Src/FastData/FastData.csproj"),
        new Pack("Src/FastData.Generator.Abstractions/FastData.Generator.Abstractions.csproj"),
        new Pack("Src/FastData.Generator/FastData.Generator.csproj"),
        new Pack("Src/FastData.Generator.CSharp/FastData.Generator.CSharp.csproj"),
        new Pack("Src/FastData.Generator.CPlusPlus/FastData.Generator.CPlusPlus.csproj"),
        new Pack("Src/FastData.Generator.Rust/FastData.Generator.Rust.csproj"),
        new Pack("Src/FastData.Generator.Python/FastData.Generator.Python.csproj"),
        new Pack("Src/FastData.Library.Ir/FastData.Library.Ir.csproj"),
        new Pack("Src/FastData.Library.Encoding/FastData.Library.Encoding.csproj"),
        new Pack("Src/FastData.SourceGenerator/FastData.SourceGenerator.csproj"),
        new Pack("Src/FastData.Cli/FastData.Cli.csproj"),
        new PowerShellModule("Misc/PowerShell/Genbox.FastData/Genbox.FastData.psd1")
        {
            Framework = "net10.0",
            Projects =
            [
                "Src/FastData/FastData.csproj",
                "Src/FastData.Frontend/FastData.Frontend.csproj",
                "Src/FastData.Library.Ir/FastData.Library.Ir.csproj",
                "Src/FastData.Generator/FastData.Generator.csproj",
                "Src/FastData.Generator.CSharp/FastData.Generator.CSharp.csproj",
                "Src/FastData.Generator.CPlusPlus/FastData.Generator.CPlusPlus.csproj",
                "Src/FastData.Generator.Rust/FastData.Generator.Rust.csproj"
            ],
            SmokeTest = "Misc/PowerShell/Test-Module.ps1"
        },
        new Benchmark("Src/FastData.Benchmarks/FastData.Benchmarks.csproj"),
        new Benchmark("Src/FastData.Library.Analysis.Benchmarks/FastData.Library.Analysis.Benchmarks.csproj"),
        new Benchmark("Src/FastData.Library.Import.Benchmarks/FastData.Library.Import.Benchmarks.csproj"),
        new Build("FastData.slnx")
    ]
});
