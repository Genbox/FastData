using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;
using Genbox.FastData.SourceGenerator.Attributes;
using JetBrains.Annotations;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Genbox.FastData.SourceGenerator;

[Generator]
[SuppressMessage("ReSharper", "ReplaceWithStringIsNullOrEmpty")]
internal class FastDataSourceGenerator : IIncrementalGenerator
{
    private static readonly string FastDataAttr = typeof(FastDataAttribute<>).FullName!;
    private static readonly string FastDataKeyValueAttr = typeof(FastDataKeyValueAttribute<,>).FullName!;

    private static readonly SymbolDisplayFormat Format = new SymbolDisplayFormat(SymbolDisplayGlobalNamespaceStyle.Omitted,
        SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
        miscellaneousOptions:
        SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers |
        SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

    private static readonly DiagnosticDescriptor GenerationError = new DiagnosticDescriptor("FD001", "Exception while generating code", "{0}", "FastData", DiagnosticSeverity.Error, true);
    private static readonly DiagnosticDescriptor ConfigurationError = new DiagnosticDescriptor("FD002", "Invalid FastData attribute", "{0}", "FastData", DiagnosticSeverity.Error, true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<object> specs = context.CompilationProvider.SelectMany((compilation, token) =>
        {
            try
            {
                return Transform(compilation, token).ToArray();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return [ex];
            }
        });

        context.RegisterSourceOutput(specs, static (spc, item) => EmitItem(spc, item));
    }

    private static void EmitItem(SourceProductionContext spc, object item)
    {
        if (spc.CancellationToken.IsCancellationRequested)
            return;

        if (item is Diagnostic diagnostic)
        {
            spc.ReportDiagnostic(diagnostic);
            return;
        }

        try
        {
            if (item is Exception ex)
                ExceptionDispatchInfo.Capture(ex).Throw();

            if (item is not CombinedConfig combinedCfg)
                throw new InvalidOperationException("Unknown object type: " + item.GetType().Name);

            string source = WorkerClient.Generate(combinedCfg.Request, spc.CancellationToken);
            spc.AddSource(combinedCfg.Request.ClassName + ".g.cs", SourceText.From(source, Encoding.UTF8));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            spc.ReportDiagnostic(Diagnostic.Create(GenerationError, null, ex.ToString()));
        }
    }

    private static IEnumerable<object> Transform(Compilation c, CancellationToken token)
    {
        if (token.IsCancellationRequested)
            yield break;

        ISymbol? fdAttr = c.GetTypeByMetadataName(FastDataAttr);
        ISymbol? fdKvAttr = c.GetTypeByMetadataName(FastDataKeyValueAttr);

        if (fdAttr == null && fdKvAttr == null)
            yield break;

        ImmutableArray<AttributeData> ads = c.Assembly.GetAttributes();

        HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);

        foreach (AttributeData ad in ads)
        {
            if (ad.AttributeClass == null)
                continue;

            //If it is not one of our attributes, skip it.
            if (!AreEqualSymbols(ad.AttributeClass, fdAttr) && !AreEqualSymbols(ad.AttributeClass, fdKvAttr))
                continue;

            Location? location = null;
            object item;

            try
            {
                location = ad.ApplicationSyntaxReference?.GetSyntax(token).GetLocation();
                item = TransformAttribute(ad, names, location);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                item = Diagnostic.Create(GenerationError, location, ex.ToString());
            }

            yield return item;
        }
    }

    private static object TransformAttribute(AttributeData ad, HashSet<string> names, Location? location)
    {
        if (ad.ConstructorArguments.Length is not (2 or 3))
            return CreateConfigurationDiagnostic(location, "Expected 2 or 3 constructor arguments");

        string? nameValue = (string?)ad.ConstructorArguments[0].Value;

        if (string.IsNullOrEmpty(nameValue))
            return CreateConfigurationDiagnostic(location, "Name is null or empty");

        string name = nameValue!;

        if (!names.Add(name))
            return CreateConfigurationDiagnostic(location, $"The name '{name}' is duplicated elsewhere");

        ImmutableArray<TypedConstant> keys = ad.ConstructorArguments[1].Values;

        if (keys.Length == 0)
            return CreateConfigurationDiagnostic(location, $"There are no keys in '{name}'");

        ITypeSymbol genericArg0 = ad.AttributeClass!.TypeArguments[0];

        if (!Enum.TryParse<SupportedKeyType>(genericArg0.Name, true, out _))
            return CreateConfigurationDiagnostic(location, $"FastData does not support '{genericArg0.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)}' as generic argument for '{name}'");

        Type? runtimeKeyType = ToRuntimeType(genericArg0);
        if (runtimeKeyType == null)
            return CreateConfigurationDiagnostic(location, $"Unable to map '{genericArg0.Name}' to a runtime type.");

        HashSet<object> uniqueKeys = new HashSet<object>();

        foreach (TypedConstant value in keys)
        {
            if (value.Value == null)
                return CreateConfigurationDiagnostic(location, "Null value in dataset");

            if (value.Value is string { Length: 0 })
                return CreateConfigurationDiagnostic(location, "Empty string values are not supported");

            if (!uniqueKeys.Add(value.Value))
                return CreateConfigurationDiagnostic(location, $"Duplicate value: {value.Value}");
        }

        // Copy out the values to avoid retaining Roslyn symbols in later incremental stages.
        Array keysArr = Array.CreateInstance(runtimeKeyType, keys.Length);
        for (int i = 0; i < keys.Length; i++)
            keysArr.SetValue(keys[i].Value, i);

        Array? valueArr = null;

        if (ad.ConstructorArguments.Length == 3)
        {
            ImmutableArray<TypedConstant> values = ad.ConstructorArguments[2].Values;
            ITypeSymbol genericArg1 = ad.AttributeClass.TypeArguments[1];
            Type? runtimeValueType = ToRuntimeType(genericArg1);

            if (runtimeValueType == null)
                return CreateConfigurationDiagnostic(location, $"FastData does not support '{genericArg1.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)}' as value type for '{name}'. Supported value types are bool, char, the integer types, float, double, and string.");

            if (values.Length != keys.Length)
                return CreateConfigurationDiagnostic(location, $"The number of values does not match the number of keys for '{name}'.");

            valueArr = Array.CreateInstance(runtimeValueType, values.Length);

            for (int i = 0; i < valueArr.Length; i++)
            {
                if (values[i].Value == null)
                    return CreateConfigurationDiagnostic(location, "Null value in dataset");

                valueArr.SetValue(values[i].Value, i);
            }
        }

        object? structureArg = ad.NamedArguments.FirstOrDefault(x => x.Key == nameof(FastDataAttribute<int>.StructureType)).Value.Value;
        object? capabilityArg = ad.NamedArguments.FirstOrDefault(x => x.Key == nameof(FastDataAttribute<int>.RequiredCapability)).Value.Value;
        bool ignoreCase = ad.NamedArguments.FirstOrDefault(x => x.Key == nameof(FastDataAttribute<int>.IgnoreCase)).Value.Value is true;
        object? levelArg = ad.NamedArguments.FirstOrDefault(x => x.Key == nameof(FastDataAttribute<int>.AnalysisLevel)).Value.Value;

        int structure = structureArg == null ? 0 : Convert.ToInt32(structureArg, CultureInfo.InvariantCulture);

        if (structure == (int)StructureType.BloomFilter)
            return CreateConfigurationDiagnostic(location, "FastData attributes generate exact lookups and do not enable approximation. BloomFilter requires AllowApproximation in the runtime generation API.");

        if (runtimeKeyType != typeof(string))
        {
            if (ignoreCase)
                return CreateConfigurationDiagnostic(location, "IgnoreCase is only supported for string keys.");

            if (levelArg != null)
                return CreateConfigurationDiagnostic(location, "AnalysisLevel is only supported for string keys.");
        }

        object? visibilityArg = ad.NamedArguments.FirstOrDefault(x => x.Key == nameof(FastDataAttribute<int>.ClassVisibility)).Value.Value;
        object? classTypeArg = ad.NamedArguments.FirstOrDefault(x => x.Key == nameof(FastDataAttribute<int>.ClassType)).Value.Value;
        GenerationRequest request = new GenerationRequest
        {
            Keys = keysArr,
            Values = valueArr,
            ClassName = name,
            Namespace = (string?)ad.NamedArguments.FirstOrDefault(x => x.Key == nameof(FastDataAttribute<int>.Namespace)).Value.Value,
            StructureType = structure,
            RequiredCapability = capabilityArg == null ? 0 : Convert.ToInt32(capabilityArg, CultureInfo.InvariantCulture),
            IgnoreCase = ignoreCase,
            AnalysisLevel = levelArg == null ? (int)AnalysisLevel.Balanced : Convert.ToInt32(levelArg, CultureInfo.InvariantCulture),
            ClassVisibility = visibilityArg == null ? (int)ClassVisibility.Internal : Convert.ToInt32(visibilityArg, CultureInfo.InvariantCulture),
            ClassType = classTypeArg == null ? (int)ClassType.Static : Convert.ToInt32(classTypeArg, CultureInfo.InvariantCulture)
        };

        return new CombinedConfig(request, GetIncrementalKey(ad));
    }

    /// <summary>Maps supported attribute key and value types to their runtime types.</summary>
    public static Type? ToRuntimeType(ITypeSymbol symbol) => symbol.SpecialType switch
    {
        SpecialType.System_Boolean => typeof(bool),
        SpecialType.System_Char => typeof(char),
        SpecialType.System_SByte => typeof(sbyte),
        SpecialType.System_Byte => typeof(byte),
        SpecialType.System_Int16 => typeof(short),
        SpecialType.System_UInt16 => typeof(ushort),
        SpecialType.System_Int32 => typeof(int),
        SpecialType.System_UInt32 => typeof(uint),
        SpecialType.System_Int64 => typeof(long),
        SpecialType.System_UInt64 => typeof(ulong),
        SpecialType.System_Single => typeof(float),
        SpecialType.System_Double => typeof(double),
        SpecialType.System_String => typeof(string),
        _ => null
    };

    private static Diagnostic CreateConfigurationDiagnostic(Location? location, string message) => Diagnostic.Create(ConfigurationError, location, message);

    private static string GetIncrementalKey(AttributeData attribute)
    {
        StringBuilder builder = new StringBuilder();
        builder.Append(attribute.AttributeClass?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));

        foreach (TypedConstant argument in attribute.ConstructorArguments)
            AppendTypedConstant(builder, argument);

        foreach (KeyValuePair<string, TypedConstant> argument in attribute.NamedArguments.OrderBy(static x => x.Key, StringComparer.Ordinal))
        {
            builder.Append('|').Append(argument.Key);
            AppendTypedConstant(builder, argument.Value);
        }

        byte[] payload = Encoding.UTF8.GetBytes(builder.ToString());

        using SHA256 sha256 = SHA256.Create();
        return Convert.ToBase64String(sha256.ComputeHash(payload));
    }

    private static void AppendTypedConstant(StringBuilder builder, TypedConstant constant)
    {
        builder.Append('|').Append(constant.Type?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));

        if (constant.Kind == TypedConstantKind.Array)
        {
            builder.Append('[').Append(constant.Values.Length);
            foreach (TypedConstant item in constant.Values)
                AppendTypedConstant(builder, item);

            builder.Append(']');
            return;
        }

        string value = Convert.ToString(constant.Value, CultureInfo.InvariantCulture) ?? "<null>";
        builder.Append(':').Append(value.Length).Append(':').Append(value);
    }

    private static bool AreEqualSymbols(ISymbol a, ISymbol? b)
    {
        if (b == null)
            return false;

        ImmutableArray<SymbolDisplayPart> aParts = a.ToDisplayParts(Format);
        ImmutableArray<SymbolDisplayPart> bParts = b.ToDisplayParts(Format);

        if (aParts.Length != bParts.Length)
            return false;

        for (int i = 0; i < aParts.Length; i++)
        {
            SymbolDisplayPart aPart = aParts[i];
            SymbolDisplayPart bPart = bParts[i];

            if (aPart.Kind != bPart.Kind)
                return false;

            if (aPart.Symbol?.Name != bPart.Symbol?.Name)
                return false;
        }

        return true;
    }

    [UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
    private enum SupportedKeyType : byte
    {
        Char,
        SByte,
        Byte,
        Int16,
        UInt16,
        Int32,
        UInt32,
        Int64,
        UInt64,
        Single,
        Double,
        String
    }
}