using BenchmarkDotNet.Running;
using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generator.CSharp;
using Genbox.FastData.Library.Testing.Helpers;

namespace Genbox.FastData.Benchmarks;

internal static class Program
{
    public static void GenerateFiles(string directory)
    {
        // This code is used to generate the files in the Generated folder.

        Directory.CreateDirectory(directory);
        int[] sizes = [1, 5, 10, 50, 100, 500];
        StructureType[] structures = [StructureType.Array, StructureType.Conditional, StructureType.BinarySearch, StructureType.HashTable];

        foreach (StructureType type in structures)
        {
            foreach (int size in sizes)
                DoStructure(type, size, directory);
        }
    }

    private static void Main(string[] args)
    {
        if (args is ["--generate-lookups", string directory])
        {
            GenerateFiles(directory);
            return;
        }

        BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
    }

    private static void DoStructure(StructureType type, int size, string directory)
    {
        Random rng = new Random(42);
        string[] data = Enumerable.Range(0, size).Select(_ => TestHelper.GenerateRandomString(rng, rng.Next(5, 10))).ToArray();

        CSharpCodeGenerator generator = new CSharpCodeGenerator(new CSharpCodeGeneratorConfig($"{type}Structure_String_{size}"));

        StringDataConfig config = new StringDataConfig { StructureTypeOverride = type };

        StringGenerationResult result = FastDataGenerator.Generate(data, config, generator);
        File.WriteAllText(Path.Combine(directory, $"Gen-{type}Structure-{size}.cs"), result.Source);
    }
}