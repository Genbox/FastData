# Contributing

## Toolchain and Validation

Use the .NET SDK that `global.json` selects (10.0.400 or a later feature band) and PowerShell 7.6 or later (the module smoke test that `pack` runs loads .NET 10 assemblies). The projects use the [Genbox.Sdk](https://github.com/Genbox/Sdk) role SDKs, which `global.json` pins, and compile with the latest C# version of that SDK. `Build.cs` configures [Builder](https://github.com/Genbox/Sdk/blob/main/Docs/Builder.md), which builds, tests and packs the repository the same way as CI.

```powershell
dotnet Build.cs -- build
dotnet Build.cs -- test
dotnet Build.cs -- pack
```

Builder uses the Release configuration by default. Add `--configuration Debug` for a Debug build, and `--continuous-integration` to lock the restore and treat warnings as errors, as CI does. The language harness tests compile and run the generated code in Docker, so `test` and `pack` need a running Docker daemon. The analyzer UI tests read datasets from `TestData/`, which is stored in Git LFS. The IR fuzz tests in `FastData.Library.Ir.FuzzTests` run for a long time, so `test`, `pack` and CI leave them out. Run them with `dotnet Build.cs -- test --group fuzz`.

To run a single test project, class or test:

```powershell
dotnet test --project Src/FastData.Tests/FastData.Tests.csproj -c Debug
dotnet test --project Src/FastData.Tests/FastData.Tests.csproj -c Debug --filter-class "Genbox.FastData.Tests.<TestClass>"
dotnet test --project Src/FastData.Tests/FastData.Tests.csproj -c Debug --filter-method "Genbox.FastData.Tests.<TestClass>.<TestMethod>"
```

To skip the Docker-based native harness tests, append `-- --filter-not-trait "Requires=Docker"` to a harness test command.

## Project Configuration

Each project selects a Genbox.Sdk role, such as `Genbox.Sdk.Library` or `Genbox.Sdk.Test`, in its `Sdk` attribute. Repository-specific settings live in `Locals/` (`Directory.Build.props`, and `<Role>.props` per role) and analyzer severities in `Src/.editorconfig`. See [Configure a Genbox.Sdk project](https://github.com/Genbox/Sdk/blob/main/Docs/Project-Configuration.md).

Package versions are set on each `PackageReference`. After changing one, run `dotnet restore FastData.slnx --force-evaluate` and commit every changed `packages.lock.json`.

Name test projects `<BaseProject>.Tests`, benchmark projects `<BaseProject>.Benchmarks` and examples `<BaseProject>.Examples`: the Test, Benchmark and Example roles then reference `<BaseProject>`, and libraries expose their internals to the matching test and benchmark assemblies. Do not make production types or members public solely to access them from tests or benchmarks. Language harnesses use the `.TestHarness` suffix, which `Locals/Test.props` recognizes. The IR fuzz tests use the `.FuzzTests` suffix, so that the `*.Tests` wildcard in `Build.cs` leaves them out of the default tests.

Run benchmarks in Release:

```powershell
dotnet Build.cs -- benchmark --name FastData.Benchmarks
```

## Framework Boundary

Libraries, tools, tests, examples, and benchmarks target .NET 10. The public API of the libraries uses generic math (`INumber<T>`), so the packages target `net10.0` only. Only the Roslyn source-generator entry point and its attribute assembly target `netstandard2.0`; the entry point invokes a bundled .NET 10 worker. Do not add compatibility shims for older runtimes.

## Application Boundaries

Executable applications are the highest-level layer and own interactions with untrusted or external state. They are responsible for:

- Parsing, validating, and normalizing input.
- Loading and validating configuration before work starts.
- Upholding documented contracts and preconditions before calling libraries.
- Selecting policy and defaults, wiring dependencies, and managing resource lifetimes.
- Translating failures into the appropriate output, log entry, response, or exit code.

Libraries may assume that these documented contracts have already been established. Do not repeatedly revalidate the same preconditions throughout trusted library code. Keeping contract enforcement at the application boundary allows libraries to remain simple, non-defensive, and efficient, especially on hot paths.

### Documenting Contracts

Document parameter-specific requirements in `<param>` and cross-parameter or state requirements as a precondition list in `<remarks>`. State that violating a precondition is a caller error. Important assumptions may also use `Debug.Assert` to detect contract violations during development without adding checks to Release builds.

Contracts are part of observable API behavior. Tightening a precondition, weakening a guarantee, or changing accepted input is a breaking behavioral change even when the method signature is unchanged. Update contract documentation and its tests together. Do not promise a specific exception or result when callers violate documented preconditions unless that behavior is itself part of the contract.

```csharp
/// <summary>Parses a previously validated value.</summary>
/// <param name="value">A non-empty value in the supported format.</param>
/// <remarks>
/// Preconditions:
/// <list type="bullet">
/// <item><description>The executable has validated the input format.</description></item>
/// <item><description>The value satisfies the configured size limit.</description></item>
/// </list>
/// Violating these preconditions is a caller error.
/// </remarks>
public static Result Parse(string value)
{
    System.Diagnostics.Debug.Assert(value.Length > 0);
    // Hot-path implementation without repeated boundary validation.
}
```

Tests at the executable boundary should verify that invalid external input is rejected. Library tests should exercise behavior within the documented preconditions rather than requiring every library layer to revalidate boundary input.

## Tests

Tests must provide regression value. Cover core behavior, important edge cases, failure paths, and bugs that could realistically recur. Avoid tests that only confirm property assignment, trivial forwarding, or framework behavior.

Test names must identify the subject, the member under test, and the behavior being verified:

- Name test classes `<Subject>Tests`.
- Name test methods `<Method>_<Scenario>_<ExpectedBehavior>`.

```csharp
public sealed class ParserTests
{
    [Fact]
    public void Parse_ValidInput_ReturnsExpectedValue() {}
}
```