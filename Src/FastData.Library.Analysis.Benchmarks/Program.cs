using BenchmarkDotNet.Running;

namespace Genbox.FastData.Library.Analysis.Benchmarks;

internal static class Program
{
    private static void Main(string[] args) => BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
}