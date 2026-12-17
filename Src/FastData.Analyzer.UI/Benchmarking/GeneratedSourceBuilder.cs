using Genbox.FastData.Enums;
using Genbox.FastData.Generator;
using Genbox.FastData.Generator.CPlusPlus;
using Genbox.FastData.Generator.CSharp;
using Genbox.FastData.Generator.Rust;
using Genbox.FastData.Generators.Abstracts;

namespace Genbox.FastData.Analyzer.UI.Benchmarking;

/// <summary>Generates the source a user would get from FastData for one structure, in C#, C++ or Rust.</summary>
internal static class GeneratedSourceBuilder
{
    internal const string GeneratedNamespace = "Genbox.FastData.Analyzer.UI.Generated";
    internal const string LookupTypeName = GeneratedNamespace + "." + ClassName;
    internal const string ClassName = "FastDataLookup";

    internal static GeneratedFastDataSource Build(BenchmarkDataset dataset, StructureType structure, GeneratedLanguage language, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        ICodeGenerator generator = CreateGenerator(language, token);
        GenerationResult generated;

        try
        {
            GenerationInfo info = dataset.Analyze(structure, generator.Encoding, token);
            token.ThrowIfCancellationRequested();
            generated = FastDataGenerator.Generate(info, generator, token);
        }
        catch (InvalidOperationException exception)
        {
            return new GeneratedFastDataSource(string.Empty, BenchmarkPlanResult.Inapplicable(structure, exception.Message));
        }

        token.ThrowIfCancellationRequested();
        return new GeneratedFastDataSource(generated.Source, BenchmarkPlanResult.Create(structure, generated.Info));
    }

    private static ICodeGenerator CreateGenerator(GeneratedLanguage language, CancellationToken token) => language switch
    {
        GeneratedLanguage.CSharp => new CSharpCodeGenerator(new CSharpCodeGeneratorConfig(ClassName) { Namespace = GeneratedNamespace, ClassVisibility = ClassVisibility.Public, ClassType = ClassType.Static }) { CancellationToken = token },
        GeneratedLanguage.CPlusPlus => new CPlusPlusCodeGenerator(new CodeGeneratorConfig(ClassName)) { CancellationToken = token },
        GeneratedLanguage.Rust => new RustCodeGenerator(new CodeGeneratorConfig(ClassName)) { CancellationToken = token },
        _ => throw new ArgumentOutOfRangeException(nameof(language), language, "Unsupported generated language.")
    };
}