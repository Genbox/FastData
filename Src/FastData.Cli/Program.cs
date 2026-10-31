using System.CommandLine;
using System.CommandLine.Help;
using System.CommandLine.Invocation;
using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Frontend;
using Genbox.FastData.Generator.CPlusPlus;
using Genbox.FastData.Generator.CSharp;
using Genbox.FastData.Generator.CSharp.Enums;
using Genbox.FastData.Generator.Rust;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Library.Import;
using Genbox.FastData.Library.Import.Enums;
using Spectre.Console;

namespace Genbox.FastData.Cli;

internal static class Program
{
    private static readonly FileImportService _importer = new FileImportService();

    internal static async Task<int> Main(string[] args)
    {
        // Common options
        Option<FileInfo?> outputFileOpt = new Option<FileInfo?>("--output-file", "-o") { Description = "The file to write the generated code to.", Recursive = true };
        Option<StorageType> keyTypeOpt = new Option<StorageType>("--key-type", "-k") { Description = "The type of data in the input file.", DefaultValueFactory = _ => StorageType.String, HelpName = "byte|char|double|int16|int32|int64|sbyte|single|string|uint16|uint32|uint64", Recursive = true };
        Option<StructureType> structureTypeOpt = new Option<StructureType>("--structure-type", "-s") { Description = "The type of data structure to produce.", DefaultValueFactory = _ => StructureType.Auto, Recursive = true };
        Option<bool> ignoreCaseOpt = new Option<bool>("--ignore-case", "-ic") { Description = "Use case-insensitive lookups for ASCII string keys.", Recursive = true };
        Option<FileInfo?> valuesFileOpt = new Option<FileInfo?>("--values-file", "-v") { Description = "The file to read values from. The number of values must match the number of keys.", Recursive = true };
        Option<StorageType> valueTypeOpt = new Option<StorageType>("--value-type") { Description = "The type of data in the values file.", DefaultValueFactory = _ => StorageType.String, HelpName = "byte|char|double|int16|int32|int64|sbyte|single|string|uint16|uint32|uint64", Recursive = true };
        Option<StructureCapability> requiredFunctionsOpt = new Option<StructureCapability>("--required-functions") { Description = "Capabilities required from the generated data structure.", DefaultValueFactory = _ => StructureCapability.None, HelpName = "membership|keyvaluelookup|enumeration|directaccess", Recursive = true };
        Option<AnalysisLevel> analysisLevelOpt = new Option<AnalysisLevel>("--analysis-level") { Description = "The amount of string-hash analysis to perform.", DefaultValueFactory = _ => AnalysisLevel.Disabled, HelpName = "disabled|fast|balanced|aggressive", Recursive = true };
        Option<bool> allowApproximateOpt = new Option<bool>("--allow-approximate") { Description = "Allow approximate membership lookups, such as Bloom filters, that may return false positives.", Recursive = true };
        Argument<FileInfo> keysFileArg = new Argument<FileInfo>("keys-file") { Description = "The file to read keys from" };
        Option<string> classNameOpt = new Option<string>("--class-name", "-cn") { Description = "The class name.", DefaultValueFactory = _ => "FastData" };

        // C#-only options
        Option<string?> namespaceOpt = new Option<string?>("--namespace", "-ns") { Description = "The namespace the generated class resides in." };
        Option<ClassVisibility> classVisibilityOpt = new Option<ClassVisibility>("--class-visibility", "-cv") { Description = "The visibility of the generated class.", DefaultValueFactory = _ => ClassVisibility.Internal, HelpName = "public|internal" };
        Option<ClassType> classTypeOpt = new Option<ClassType>("--class-type", "-ct") { Description = "The type of the generated class.", DefaultValueFactory = _ => ClassType.Static, HelpName = "instance|static|struct" };

        // Helper to read common options from a ParseResult
        CommonOptions ReadCommon(ParseResult pr) => new CommonOptions(pr.GetValue(keysFileArg) ?? throw new InvalidOperationException("The keys file is required."),
            pr.GetValue(outputFileOpt),
            pr.GetValue(valuesFileOpt),
            pr.GetValue(keyTypeOpt),
            pr.GetValue(valueTypeOpt),
            pr.GetValue(structureTypeOpt),
            pr.GetValue(requiredFunctionsOpt),
            pr.GetValue(ignoreCaseOpt),
            pr.GetValue(allowApproximateOpt),
            pr.GetValue(analysisLevelOpt));

        // Commands
        Command csharpCmd = new Command("csharp", "Generate a C# data structure") { namespaceOpt, classVisibilityOpt, classTypeOpt, classNameOpt, keysFileArg };
        Command cppCmd = new Command("cpp", "Generate a C++ data structure") { classNameOpt, keysFileArg };
        Command rustCmd = new Command("rust", "Generate a Rust data structure") { classNameOpt, keysFileArg };

        RootCommand rootCmd = new RootCommand("FastData") { csharpCmd, cppCmd, rustCmd };
        rootCmd.Options.Add(outputFileOpt);
        rootCmd.Options.Add(keyTypeOpt);
        rootCmd.Options.Add(structureTypeOpt);
        rootCmd.Options.Add(requiredFunctionsOpt);
        rootCmd.Options.Add(ignoreCaseOpt);
        rootCmd.Options.Add(valuesFileOpt);
        rootCmd.Options.Add(valueTypeOpt);
        rootCmd.Options.Add(analysisLevelOpt);
        rootCmd.Options.Add(allowApproximateOpt);

        HelpOption helpOption = rootCmd.Options.OfType<HelpOption>().First();
        helpOption.Action = new CustomHelpAction(rootCmd);

        csharpCmd.SetAction(async (pr, token) =>
        {
            CSharpCodeGeneratorConfig genCfg = new CSharpCodeGeneratorConfig(GetClassName(pr))
            {
                Namespace = pr.GetValue(namespaceOpt),
                ClassVisibility = pr.GetValue(classVisibilityOpt),
                ClassType = pr.GetValue(classTypeOpt)
            };
            await RunAsync(ReadCommon(pr), new CSharpCodeGenerator(genCfg), token);
        });

        cppCmd.SetAction(async (pr, token) =>
        {
            await RunAsync(ReadCommon(pr), new CPlusPlusCodeGenerator(new CPlusPlusCodeGeneratorConfig(GetClassName(pr))), token);
        });

        rustCmd.SetAction(async (pr, token) =>
        {
            await RunAsync(ReadCommon(pr), new RustCodeGenerator(new RustCodeGeneratorConfig(GetClassName(pr))), token);
        });

        string GetClassName(ParseResult pr) => pr.GetValue(classNameOpt) ?? throw new InvalidOperationException("The class name is required.");

        try
        {
            ParseResult parseResult = rootCmd.Parse(args, new ParserConfiguration());
            InvocationConfiguration invocationConfig = new InvocationConfiguration { EnableDefaultExceptionHandler = false };
            return await parseResult.InvokeAsync(invocationConfig, CancellationToken.None);
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("An error happened: " + e.Message);
            return -1;
        }
    }

    private static async Task RunAsync(CommonOptions opts, ICodeGenerator generator, CancellationToken token)
    {
        bool hasValues = opts.ValuesFile != null;
        ValidateOptions(opts.KeyType, hasValues, opts.StructureType, opts.RequiredCapability, opts.IgnoreCase, opts.AnalysisLevel, opts.AllowApproximation);

        StringDataConfig stringConfig = new StringDataConfig
        {
            IgnoreCase = opts.IgnoreCase,
            AllowApproximation = opts.AllowApproximation,
            RequiredCapability = opts.RequiredCapability,
            StructureTypeOverride = opts.StructureType,
            StringAnalyzerConfig = AnalysisPresets.Create(opts.AnalysisLevel)
        };
        NumericDataConfig numericConfig = new NumericDataConfig
        {
            AllowApproximation = opts.AllowApproximation,
            RequiredCapability = opts.RequiredCapability,
            StructureTypeOverride = opts.StructureType
        };

        Array keys = await ParseFileAsync(opts.InputFile.FullName, opts.KeyType, token);
        Array? values = opts.ValuesFile == null ? null : await ParseFileAsync(opts.ValuesFile.FullName, opts.ValueType, token);
        DataConfig config = opts.KeyType == StorageType.String ? stringConfig : numericConfig;
        string source = FrontendGenerator.Generate(keys, values, config, generator);

        if (opts.OutputFile == null)
            Console.WriteLine(source);
        else
            await File.WriteAllTextAsync(opts.OutputFile.FullName, source, token);
    }

    private static void ValidateOptions(StorageType keyType, bool hasValues, StructureType structureType, StructureCapability requiredCapability, bool ignoreCase, AnalysisLevel analysisLevel, bool allowApproximate)
    {
        if (ignoreCase && keyType != StorageType.String)
            throw new InvalidOperationException("IgnoreCase is only supported for string keys.");

        if (analysisLevel != AnalysisLevel.Disabled && keyType != StorageType.String)
            throw new InvalidOperationException("AnalysisLevel is only supported for string keys.");

        if (allowApproximate && hasValues)
            throw new InvalidOperationException("Approximate matching is only supported for membership lookups.");

        if (!hasValues && requiredCapability.HasFlag(StructureCapability.KeyValueLookup))
            throw new InvalidOperationException("KeyValueLookup requires --values-file.");

        if (structureType == StructureType.BloomFilter && !allowApproximate)
            throw new InvalidOperationException("BloomFilter is approximate and requires --allow-approximate.");

        if (keyType == StorageType.String)
        {
            if (!IsStringStructureSupported(structureType))
                throw new InvalidOperationException($"Structure '{structureType}' is not supported for string keys.");
        }
        else if (!IsNumericStructureSupported(structureType))
            throw new InvalidOperationException($"Structure '{structureType}' is not supported for numeric keys.");

        if (hasValues && !IsValueStructureSupported(structureType))
            throw new InvalidOperationException($"Structure '{structureType}' does not support key/value lookups.");
    }

    private static bool IsStringStructureSupported(StructureType structureType) => structureType is
        StructureType.Auto or StructureType.Array or StructureType.BinarySearch or
        StructureType.BloomFilter or StructureType.Conditional or StructureType.ConstMap or StructureType.HashTableCompact or
        StructureType.HashTablePerfect or StructureType.HashTable or StructureType.Hyble or
        StructureType.KeyLength or StructureType.SingleValue;

    private static bool IsNumericStructureSupported(StructureType structureType) => structureType is not (StructureType.KeyLength or StructureType.None);

    private static bool IsValueStructureSupported(StructureType structureType) => structureType is
        StructureType.Auto or StructureType.Array or StructureType.BinarySearch or
        StructureType.BinarySearchInterpolation or StructureType.BitSet or StructureType.Conditional or
        StructureType.ConstMap or StructureType.HashTableCompact or StructureType.HashTablePerfect or StructureType.HashTable or
        StructureType.Hyble or StructureType.KeyLength or StructureType.Pgm or StructureType.SingleValue;

    private static async Task<Array> ParseFileAsync(string filePath, StorageType keyType, CancellationToken token) => keyType switch
    {
        StorageType.String => await _importer.ReadValuesAsync<string>(filePath, token),
        StorageType.SByte => await _importer.ReadValuesAsync<sbyte>(filePath, token),
        StorageType.Byte => await _importer.ReadValuesAsync<byte>(filePath, token),
        StorageType.Int16 => await _importer.ReadValuesAsync<short>(filePath, token),
        StorageType.UInt16 => await _importer.ReadValuesAsync<ushort>(filePath, token),
        StorageType.Int32 => await _importer.ReadValuesAsync<int>(filePath, token),
        StorageType.UInt32 => await _importer.ReadValuesAsync<uint>(filePath, token),
        StorageType.Int64 => await _importer.ReadValuesAsync<long>(filePath, token),
        StorageType.UInt64 => await _importer.ReadValuesAsync<ulong>(filePath, token),
        StorageType.Single => await _importer.ReadValuesAsync<float>(filePath, token),
        StorageType.Double => await _importer.ReadValuesAsync<double>(filePath, token),
        StorageType.Char => await _importer.ReadValuesAsync<char>(filePath, token),
        _ => throw new ArgumentOutOfRangeException(nameof(keyType), keyType, null)
    };

    private readonly record struct CommonOptions(
        FileInfo InputFile,
        FileInfo? OutputFile,
        FileInfo? ValuesFile,
        StorageType KeyType,
        StorageType ValueType,
        StructureType StructureType,
        StructureCapability RequiredCapability,
        bool IgnoreCase,
        bool AllowApproximation,
        AnalysisLevel AnalysisLevel);

    private sealed class CustomHelpAction(RootCommand rootCmd) : SynchronousCommandLineAction
    {
        private readonly RootCommand _rootCmd = rootCmd;

        public override int Invoke(ParseResult parseResult)
        {
            AnsiConsole.Write(new FigletText(_rootCmd.Description!).Color(Color.Red1));
            return new HelpAction().Invoke(parseResult);
        }
    }
}