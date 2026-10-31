using System.Runtime.CompilerServices;
using DiffEngine;
using Genbox.FastData.Generator.Harness.Testing;
using Xunit.MicrosoftTestingPlatform;
using Xunit.Runner.InProc.SystemConsole;

[assembly: AssemblyFixture(typeof(NativeHarnessFixture))]

namespace Genbox.FastData.Generator.Harness.Entry;

/// <summary>The entry point every language harness links: no command runs the xUnit tests, and <c>benchmark</c> runs the benchmarks.</summary>
internal static class Program
{
    [ModuleInitializer]
    internal static void Initialize()
    {
        DiffRunner.Disabled = true;
        VerifierSettings.UseTextDiffFormat(TextDiffFormat.Compact);
    }

    public static async Task<int> Main(string[] args)
    {
        if (args is ["benchmark", ..])
            return await HarnessEntryPoint.BenchmarkAsync(typeof(Program).Assembly, args[1..]);

        // The remaining dispatch mirrors the entry point xUnit generates.
        if (args.Any(static arg => arg is "-automated" or "@@"))
            return await ConsoleRunner.Run(args);

        return await TestPlatformTestFramework.RunAsync(args, SelfRegisteredExtensions.AddSelfRegisteredExtensions);
    }
}