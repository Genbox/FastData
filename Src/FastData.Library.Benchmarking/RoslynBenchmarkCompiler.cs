using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.CodeAnalysis.Text;

namespace Genbox.FastData.Library.Benchmarking;

internal static class RoslynBenchmarkCompiler
{
    private const string RunnerTypeName = "Genbox.FastData.Library.Benchmarking.Generated.BenchmarkLoop";

    // Generated sources select APIs with the standard target-framework symbols.
    private static readonly string[] Net10PreprocessorSymbols =
    [
        "NET",
        "NET10_0",
        "NET10_0_OR_GREATER",
        "NET9_0_OR_GREATER",
        "NET8_0_OR_GREATER",
        "NET7_0_OR_GREATER",
        "NET6_0_OR_GREATER",
        "NET5_0_OR_GREATER",
        "NETCOREAPP",
        "NETCOREAPP1_0_OR_GREATER",
        "NETCOREAPP1_1_OR_GREATER",
        "NETCOREAPP2_0_OR_GREATER",
        "NETCOREAPP2_1_OR_GREATER",
        "NETCOREAPP2_2_OR_GREATER",
        "NETCOREAPP3_0_OR_GREATER",
        "NETCOREAPP3_1_OR_GREATER"
    ];

    private static readonly PortableExecutableReference[] References = CreateReferences();

    internal static CompiledBenchmark<T> Compile<T>(string generatedSource, string lookupTypeName, CancellationToken token, BenchmarkHashTarget? hashTarget = null)
    {
        string wrapperSource = CreateWrapperSource(typeof(T), lookupTypeName, hashTarget);
        CSharpParseOptions parseOptions = new CSharpParseOptions(LanguageVersion.Latest, DocumentationMode.None, SourceCodeKind.Regular, Net10PreprocessorSymbols);

        SyntaxTree[] syntaxTrees =
        [
            CSharpSyntaxTree.ParseText(SourceText.From(generatedSource, Encoding.UTF8), parseOptions, cancellationToken: token),
            CSharpSyntaxTree.ParseText(SourceText.From(wrapperSource, Encoding.UTF8), parseOptions, cancellationToken: token)
        ];

        CSharpCompilationOptions compilationOptions = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
            optimizationLevel: OptimizationLevel.Release,
            checkOverflow: false,
            allowUnsafe: true,
            nullableContextOptions: NullableContextOptions.Enable);

        string assemblyName = "FastDataAnalyzerBenchmark_" + Guid.NewGuid().ToString("N");
        CSharpCompilation compilation = CSharpCompilation.Create(assemblyName, syntaxTrees, References, compilationOptions);

        using MemoryStream assemblyStream = new MemoryStream();
        EmitResult result = compilation.Emit(assemblyStream, cancellationToken: token);

        if (!result.Success)
        {
            string diagnostics = string.Join('\n', result.Diagnostics
                                                         .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error || diagnostic.IsWarningAsError)
                                                         .Select(static diagnostic => diagnostic.ToString()));

            throw new InvalidOperationException($"""
                                                 The generated benchmark source failed to compile:
                                                 {diagnostics}
                                                 """);
        }

        token.ThrowIfCancellationRequested();
        assemblyStream.Position = 0;
        AssemblyLoadContext loadContext = new AssemblyLoadContext(assemblyName, true);

        try
        {
            Assembly assembly = loadContext.LoadFromStream(assemblyStream);
            Type runnerType = assembly.GetType(RunnerTypeName, true)!;
            Type lookupType = assembly.GetType(lookupTypeName, true)!;
            Func<T, bool> contains = GetMethod(lookupType, "Contains", typeof(T)).CreateDelegate<Func<T, bool>>();
            BenchmarkLoop<T>? hash = hashTarget != null ? CreateLoop<T>(runnerType, "RunHash") : null;

            return new CompiledBenchmark<T>(loadContext, contains, CreateLoop<T>(runnerType, "Run"), CreateLoop<T>(runnerType, "Baseline"), hash);
        }
        catch
        {
            loadContext.Unload();
            throw;
        }
    }

    private static MethodInfo GetMethod(Type type, string methodName, params Type[] parameters)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
        MethodInfo? method = parameters.Length == 0 ? type.GetMethod(methodName, flags) : type.GetMethod(methodName, flags, parameters);
        return method ?? throw new MissingMethodException(type.FullName, methodName);
    }

    private static PortableExecutableReference[] CreateReferences()
    {
        string? trusted = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string;

        if (string.IsNullOrWhiteSpace(trusted))
            throw new InvalidOperationException("The runtime did not provide trusted platform assemblies for Roslyn compilation.");

        return trusted.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
                      .Select(static path => MetadataReference.CreateFromFile(path))
                      .ToArray();
    }

    private static string CreateWrapperSource(Type dataType, string lookupTypeName, BenchmarkHashTarget? hashTarget)
    {
        string typeName = "global::" + dataType.FullName;
        string lookup = "global::" + lookupTypeName;
        string baselineValue = Type.GetTypeCode(dataType) switch
        {
            TypeCode.Single => "BitConverter.SingleToInt32Bits(queries[i])",
            TypeCode.Double => "BitConverter.DoubleToInt64Bits(queries[i])",
            TypeCode.String => "queries[i].Length",
            _ => "(long)queries[i]"
        };

        string lengthArgument = dataType == typeof(string) ? $", queries[i].Length * {hashTarget?.LengthMultiplier}" : string.Empty;
        string hashParameters = dataType == typeof(string) ? $"{typeName} key, int length" : $"{typeName} key";
        string hashAccessor = hashTarget == null
            ? string.Empty
            : $"""
               [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = {SymbolDisplay.FormatLiteral(hashTarget.MethodName, true)})]
               private static extern ulong Hash([UnsafeAccessorType({SymbolDisplay.FormatLiteral(lookupTypeName, true)})] object? owner, {hashParameters});
               """;

        string hashLoop = hashTarget == null ? string.Empty : CreateLoop("RunHash", typeName, $"sum += (long)Hash(null, queries[i]{lengthArgument});");

        return $$"""
                 using System;
                 using System.Runtime.CompilerServices;
                 using System.Threading;

                 namespace Genbox.FastData.Library.Benchmarking.Generated;

                 public static class BenchmarkLoop
                 {
                     {{hashAccessor}}

                     {{hashLoop}}

                     {{CreateLoop("Run", typeName, $"if ({lookup}.Contains(queries[i])) sum++;")}}

                     {{CreateLoop("Baseline", typeName, $"sum += {baselineValue};")}}
                 }
                 """;
    }

    private static BenchmarkLoop<T> CreateLoop<T>(Type runnerType, string methodName) => GetMethod(runnerType, methodName).CreateDelegate<BenchmarkLoop<T>>();

    // Returning the sum keeps the measured work observable, so the JIT cannot discard it.
    private static string CreateLoop(string methodName, string typeName, string statement) => $$"""
                                                                                                [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
                                                                                                public static long {{methodName}}({{typeName}}[] queries, int repetitions, CancellationToken token)
                                                                                                {
                                                                                                    long sum = 0;
                                                                                                    for (int repetition = 0; repetition < repetitions; repetition++)
                                                                                                    {
                                                                                                        for (int i = 0; i < queries.Length; i++)
                                                                                                        {
                                                                                                            if ((i & 255) == 0) token.ThrowIfCancellationRequested();
                                                                                                            {{statement}}
                                                                                                        }
                                                                                                    }
                                                                                                    return sum;
                                                                                                }
                                                                                                """;
}