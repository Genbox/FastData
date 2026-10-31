using System.Text;
using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Frontend;
using Genbox.FastData.Generator.CSharp;
using Genbox.FastData.Generator.CSharp.Enums;
using Genbox.FastData.SourceGenerator;

try
{
    GenerationRequest request = GenerationRequest.Read(Console.OpenStandardInput());
    DataConfig config = request.Keys is string[]
        ? new StringDataConfig
        {
            StructureTypeOverride = (StructureType)request.StructureType,
            RequiredCapability = (StructureCapability)request.RequiredCapability,
            IgnoreCase = request.IgnoreCase,
            StringAnalyzerConfig = AnalysisPresets.Create((AnalysisLevel)request.AnalysisLevel, true)
        }
        : new NumericDataConfig
        {
            StructureTypeOverride = (StructureType)request.StructureType,
            RequiredCapability = (StructureCapability)request.RequiredCapability
        };
    CSharpCodeGeneratorConfig generatorConfig = new CSharpCodeGeneratorConfig(request.ClassName)
    {
        Namespace = request.Namespace,
        ClassVisibility = (ClassVisibility)request.ClassVisibility,
        ClassType = (ClassType)request.ClassType
    };
    string source = FrontendGenerator.Generate(request.Keys, request.Values, config, new CSharpCodeGenerator(generatorConfig));
    Console.OutputEncoding = new UTF8Encoding(false);
    Console.Out.Write(source);
    return 0;
}
catch (Exception exception)
{
    Console.Error.WriteLine(exception);
    return 1;
}