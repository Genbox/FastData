using Genbox.FastData.Generator.Emission;
using Genbox.FastData.Generator.Harness;
using Genbox.FastData.Generator.Harness.Programs;
using Genbox.FastData.Generator.Model;
using Genbox.FastData.Library.Ir.Model;

namespace Genbox.FastData.Generator.Python.TestHarness;

/// <summary>Provides the CPython runtime and harness operations for generated IR harnesses.</summary>
public sealed class PythonHarnessBackend : HarnessBackend
{
    public override string Name => "Python";
    public override string Image => "python:3.13.9-slim-bookworm@sha256:b685a4fa58bb19d1814d78a1ec0f0208f351452724f78b20212c984d6e124a34";
    public override string Extension => ".py";
    public override CodeGenerator Generator() => new PythonCodeGenerator(new CodeGeneratorConfig("LookupTable"));
    public override string BuildCommand(string id, bool benchmark) => $"python -m py_compile {id}.py";
    public override string RunCommand(string id, string arguments) => $"python {id}.py {arguments}";

    // The harness program shares the lookup's member prefix.
    protected override string Wrap(string members, bool benchmark) => $"""
                                                                       import sys

                                                                       {members}

                                                                       if __name__ == '__main__':
                                                                           raise SystemExit(_fd_LookupTable_Run({(benchmark ? "*map(int, sys.argv[1:])" : "")}))
                                                                       """;

    protected override string Operation(SourceEmitter emitter, HarnessOperation operation, ReadOnlySpan<string> arguments) => operation switch
    {
        HarnessOperation.Contains => $"LookupTable.contains({arguments[0]})",
        HarnessOperation.LookupMatches => $"matches({arguments[0]}, {arguments[1]})",
        HarnessOperation.LookupBitsMatches => $"matches_bits({arguments[0]}, {arguments[1]})",
        HarnessOperation.LookupMiss => $"(not LookupTable.try_lookup({arguments[0]})[0])",
        HarnessOperation.KeyCount => "len(actual_keys)",
        HarnessOperation.KeyAt => $"actual_keys[{arguments[0]}]",
        HarnessOperation.ValueCount => "len(actual_values)",
        HarnessOperation.ValueAt => $"actual_values[{arguments[0]}]",
        HarnessOperation.KeySpanCount => "len(LookupTable.key_slice())",
        HarnessOperation.KeySpanAt => $"LookupTable.key_slice()[{arguments[0]}]",
        HarnessOperation.ValueSpanCount => "len(LookupTable.value_slice())",
        HarnessOperation.ValueSpanAt => $"LookupTable.value_slice()[{arguments[0]}]",
        HarnessOperation.Clock => "clock()",
        HarnessOperation.Elapsed => $"float(clock() - {arguments[0]})",
        HarnessOperation.Opaque => arguments[0],
        HarnessOperation.Consume => $"({arguments[0]}, 0)[1]",
        HarnessOperation.Report => $"report({string.Join(", ", arguments)})",
        _ => throw new ArgumentOutOfRangeException(nameof(operation))
    };

    protected override string ValueEquals(SourceEmitter emitter, IrType type, string left, string right)
    {
        ArgumentNullException.ThrowIfNull(type);
        return type.IsFloatingPoint ? $"({Bits(type, left)} == {Bits(type, right)})" : base.ValueEquals(emitter, type, left, right);
    }

    protected override string ApiAdapters(SourceEmitter emitter)
    {
        ArgumentNullException.ThrowIfNull(emitter);
        FastDataProgram lookup = emitter.Lookup.Lookup;
        SourceWriter writer = new SourceWriter();

        if (lookup.ValueType is {} valueType)
        {
            writer.Line($"""
                         def matches(key, expected):
                             found, value = LookupTable.try_lookup(key)
                             return found and {ValueEquals(emitter, valueType, "value", "expected")}
                         """);

            if (valueType.IsFloatingPoint)
            {
                writer.Line($"""
                             def matches_bits(key, expected):
                                 found, value = LookupTable.try_lookup(key)
                                 return found and {Bits(valueType, "value")} == expected
                             """);
            }
        }

        // Collects each enumeration once so the checks can index it.
        if (lookup.Contract.Enumeration != null)
        {
            writer.Line("actual_keys = tuple(LookupTable.keys())");

            if (lookup.ValueType != null)
                writer.Line("actual_values = tuple(LookupTable.values())");

            // Expected keys are bytes, so the str form is checked here.
            if (lookup.KeyType == IrType.String && !emitter.Lookup.KeysMayBeNull)
                writer.Line("assert all(LookupTable.contains(key.decode()) for key in actual_keys)");
        }

        return writer.ToString();
    }

    protected override string Runtime() => """
                                           from time import perf_counter_ns as clock

                                           def report(overhead, elapsed, found):
                                               print('overhead', overhead)
                                               print('sample', elapsed, found)
                                               return 0
                                           """;

    private static string Bits(IrType type, string value) => $"_fd_bits{LiteralFormatter.InvariantNumber(type.BitWidth)}({value})";
}