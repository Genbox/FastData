using Genbox.FastData.Generator.Emission;
using Genbox.FastData.Generator.Harness;
using Genbox.FastData.Generator.Harness.Programs;
using Genbox.FastData.Generator.Model;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Enums;
using static Genbox.FastData.Generator.Emission.SourceWriter;

namespace Genbox.FastData.Generator.CSharp.TestHarness;

/// <summary>Provides the CSharp toolchain and runtime operations for generated IR harnesses.</summary>
public sealed class CSharpHarnessBackend : HarnessBackend
{
    // Versions installed in the pinned SDK image. Compiling with csc directly avoids a project restore per case.
    private const string RuntimeVersion = "10.0.9";
    private const string SdkVersion = "10.0.301";

    public override string Name => "CSharp";
    public override string Image => "mcr.microsoft.com/dotnet/sdk:10@sha256:548d93f8a18a1acbe6cc127bc4f47281430d34a9e35c18afa80a8d6741c2adc3";
    public override string Extension => ".cs";
    public override CodeGenerator Generator() => new CSharpCodeGenerator(new CSharpCodeGeneratorConfig("LookupTable"));

    public override string BuildCommand(string id, bool benchmark) => $"""
                                                                       find /usr/share/dotnet/packs/Microsoft.NETCore.App.Ref/{RuntimeVersion}/ref/net10.0 -name '*.dll' -printf '-r:%p\n' > {id}.rsp
                                                                       dotnet /usr/share/dotnet/sdk/{SdkVersion}/Roslyn/bincore/csc.dll \
                                                                           -nologo -noconfig -nostdlib+ -nullable:enable -warnaserror:nullable -langversion:latest \
                                                                           -optimize{(benchmark ? "+" : "-")} -target:exe -out:{id}.dll @{id}.rsp {id}.cs
                                                                       """;

    // The compiler's own runtime config is reused, so no per-case runtimeconfig.json is needed.
    public override string RunCommand(string id, string arguments) => $"""
                                                                       DOTNET_TieredCompilation=0 DOTNET_ReadyToRun=0 \
                                                                           dotnet exec --runtimeconfig /usr/share/dotnet/sdk/{SdkVersion}/Roslyn/bincore/csc.runtimeconfig.json \
                                                                           {id}.dll {arguments}
                                                                       """;

    protected override string Wrap(string members, bool benchmark) => $$"""
                                                                        internal static class Harness
                                                                        {
                                                                        private static bool StructuralEquals<T>(T[]? left, T[]? right, System.Func<T, T, bool> equal)
                                                                        {
                                                                            if (System.Object.ReferenceEquals(left, right)) return true;
                                                                            if (left is null || right is null || left.Length != right.Length) return false;
                                                                            for (int i = 0; i < left.Length; i++) if (!equal(left[i], right[i])) return false;
                                                                            return true;
                                                                        }
                                                                        {{Indent(members)}}
                                                                            public static int Main(string[] args) => {{(benchmark ? "Run(long.Parse(args[0]), long.Parse(args[1]), long.Parse(args[2]))" : "Run()")}};
                                                                        }
                                                                        """;

    protected override string Operation(SourceEmitter emitter, HarnessOperation operation, ReadOnlySpan<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(emitter);
        return operation switch
        {
            HarnessOperation.Contains => $"LookupTable.Contains({arguments[0]})",
            HarnessOperation.LookupMatches => $"Matches({arguments[0]}, {arguments[1]})",
            HarnessOperation.LookupBitsMatches => $"MatchesBits({arguments[0]}, {arguments[1]})",
            HarnessOperation.LookupMiss => $"!LookupTable.TryLookup({arguments[0]}, out _)",
            HarnessOperation.KeyCount => "actualKeys.Length",
            HarnessOperation.KeyAt => $"actualKeys[{arguments[0]}]",
            HarnessOperation.ValueCount => "actualValues.Length",
            HarnessOperation.ValueAt => $"actualValues[{arguments[0]}]",
            HarnessOperation.KeySpanCount => "LookupTable.KeySpan.Length",
            HarnessOperation.KeySpanAt => $"LookupTable.KeySpan[{arguments[0]}]",
            HarnessOperation.ValueSpanCount => "LookupTable.ValueSpan.Length",
            HarnessOperation.ValueSpanAt => $"LookupTable.ValueSpan[{arguments[0]}]",
            HarnessOperation.Clock => "System.Diagnostics.Stopwatch.GetTimestamp()",
            HarnessOperation.Elapsed => $"((System.Diagnostics.Stopwatch.GetTimestamp() - {arguments[0]}) * (1000000000.0 / System.Diagnostics.Stopwatch.Frequency))",
            HarnessOperation.Opaque => $"Opaque({arguments[0]})",
            HarnessOperation.Consume => $"Consume({arguments[0]})",
            HarnessOperation.Report => $"Report({string.Join(", ", arguments)})",
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
    }

    protected override string ValueEquals(SourceEmitter emitter, IrType type, string left, string right) => ContentEquals(emitter, type, left, right, 0);

    private string ContentEquals(SourceEmitter emitter, IrType type, string left, string right, int depth)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (type.IsFloatingPoint)
            return $"({FloatingBits(type, left)} == {FloatingBits(type, right)})";

        if (type.Kind == IrTypeKind.Array || (type == IrType.String && emitter.Type(type).StartsWith("byte[]", StringComparison.Ordinal)))
        {
            string a = "a" + depth;
            string b = "b" + depth;
            string element = type.Kind == IrTypeKind.Array ? ContentEquals(emitter, type.ElementType!, a, b, depth + 1) : $"{a} == {b}";
            return $"StructuralEquals({left}, {right}, ({a}, {b}) => {element})";
        }

        return type.Kind == IrTypeKind.Record ? $"object.Equals({left}, {right})" : base.ValueEquals(emitter, type, left, right);
    }

    private static string FloatingBits(IrType type, string value) => $"System.BitConverter.{(type == IrType.F32 ? "ToUInt32" : "ToUInt64")}(System.BitConverter.GetBytes({value}), 0)";

    protected override string ApiAdapters(SourceEmitter emitter)
    {
        ArgumentNullException.ThrowIfNull(emitter);
        FastDataProgram lookup = emitter.Lookup.Lookup;
        SourceWriter writer = new SourceWriter();
        string keyType = emitter.Type(lookup.KeyType);
        bool keyed = lookup.Contract.Values != null;

        if (keyed)
        {
            string valueType = emitter.Type(lookup.ValueType!);
            string equals = ValueEquals(emitter, lookup.ValueType!, "value", "expected");

            writer.Line($"""
                         private static bool Matches({keyType} key, {valueType} expected) =>
                             LookupTable.TryLookup(key, out {valueType} value) && {equals};
                         """);

            if (lookup.ValueType!.IsFloatingPoint)
                writer.Line($"private static bool MatchesBits({keyType} key, {(lookup.ValueType == IrType.F32 ? "uint" : "ulong")} expected) => LookupTable.TryLookup(key, out {valueType} value) && {FloatingBits(lookup.ValueType, "value")} == expected;");
        }

        if (lookup.Contract.Enumeration == null)
            return writer.ToString();

        // Enumerations are snapshotted once so the checks can index them.
        writer.Line($"private static readonly {keyType}[] actualKeys = System.Linq.Enumerable.ToArray(LookupTable.Keys);");

        if (keyed)
            writer.Line($"private static readonly {emitter.Type(lookup.ValueType!)}[] actualValues = System.Linq.Enumerable.ToArray(LookupTable.Values);");

        return writer.ToString();
    }

    protected override string Runtime() => """
                                           [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining | System.Runtime.CompilerServices.MethodImplOptions.NoOptimization)]
                                           private static T Opaque<T>(T value) => value;

                                           private static long Consume<T>(T value)
                                           {
                                               System.GC.KeepAlive(value);
                                               return 0L;
                                           }

                                           private static long Report(double overhead, double elapsed, long found)
                                           {
                                               System.Console.WriteLine("overhead " + overhead.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                                               System.Console.WriteLine("sample " + elapsed.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + " " + found.ToString(System.Globalization.CultureInfo.InvariantCulture));
                                               return 0L;
                                           }
                                           """;
}