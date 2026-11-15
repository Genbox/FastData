using Genbox.FastData.Generator.Emission;
using Genbox.FastData.Generator.Harness;
using Genbox.FastData.Generator.Harness.Programs;
using Genbox.FastData.Generator.Model;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Enums;
using static Genbox.FastData.Generator.Emission.SourceWriter;

namespace Genbox.FastData.Generator.Rust.TestHarness;

/// <summary>Provides the Rust toolchain and runtime operations for generated IR harnesses.</summary>
public sealed class RustHarnessBackend : HarnessBackend
{
    public override string Name => "Rust";
    public override string Image => "rust:1.96.0-bookworm@sha256:19817ead3289c8c631c73df281e18b59b172f6a31f4f563290f69cddd06c30e9";
    public override string Extension => ".rs";
    public override CodeGenerator Generator() => new RustCodeGenerator(new CodeGeneratorConfig("LookupTable"));

    // Tests keep overflow checks on so unintended wrapping panics; benchmarks build like release code.
    public override string BuildCommand(string id, bool benchmark) => $"rustc --edition=2021 -A warnings -C opt-level={(benchmark ? 3 : 0)} -C overflow-checks={(benchmark ? "no" : "yes")} {id}.rs -o {id}";

    public override string RunCommand(string id, string arguments) => $"./{id} {arguments}";

    // Stored text is optional; public keys take the underlying encoded reference.
    private static string Key(IrType keyType, string expression) => keyType == IrType.String ? $"({expression}).unwrap()" : expression;

    protected override string Wrap(string members, bool benchmark) => $$"""
                                                                        struct Harness;
                                                                        impl Harness
                                                                        {
                                                                        {{Indent(members)}}
                                                                        }
                                                                        fn main()
                                                                        {
                                                                            {{(benchmark ? """
                                                                                           let args: Vec<String> = std::env::args().collect();
                                                                                           std::process::exit(Harness::Run(args[1].parse().unwrap(), args[2].parse().unwrap(), args[3].parse().unwrap()));
                                                                                           """ : "std::process::exit(Harness::Run());")}}
                                                                        }
                                                                        """;

    /// <inheritdoc />
    public override string Compose(string lookup, string harness) => JoinLines(["mod generated {", Indent(lookup), "}", "use generated::*;", harness]);

    protected override string Operation(SourceEmitter emitter, HarnessOperation operation, ReadOnlySpan<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(emitter);
        return operation switch
        {
            HarnessOperation.Contains => $"LookupTable::contains({Key(emitter.Lookup.Lookup.KeyType, arguments[0])})",
            HarnessOperation.LookupBitsMatches => $"LookupTable::try_lookup({Key(emitter.Lookup.Lookup.KeyType, arguments[0])}).is_some_and(|value| value.to_bits() == {arguments[1]})",
            HarnessOperation.LookupMatches when emitter.Lookup.Lookup.ValueType?.IsFloatingPoint == true => $"LookupTable::try_lookup({Key(emitter.Lookup.Lookup.KeyType, arguments[0])}).is_some_and(|value| {ValueEquals(emitter, emitter.Lookup.Lookup.ValueType, "value", arguments[1])})",
            HarnessOperation.LookupMatches => $"(LookupTable::try_lookup({Key(emitter.Lookup.Lookup.KeyType, arguments[0])}) == {(FlatValues(emitter) ? arguments[1] : "Some(" + arguments[1] + ")")} )",
            HarnessOperation.LookupMiss => $"LookupTable::try_lookup({Key(emitter.Lookup.Lookup.KeyType, arguments[0])}).is_none()",
            HarnessOperation.KeyCount => "(Self::actual_keys().len() as i32)",
            HarnessOperation.KeyAt => $"Self::actual_keys()[{arguments[0]} as usize]",
            HarnessOperation.ValueCount => "(Self::actual_values().len() as i32)",
            HarnessOperation.ValueAt => $"Self::actual_values()[{arguments[0]} as usize]",
            HarnessOperation.KeySpanCount => "(LookupTable::key_slice().len() as i32)",
            HarnessOperation.KeySpanAt => ReferenceValue(emitter.Lookup.Lookup.KeyType) ? $"Some(LookupTable::key_slice()[{arguments[0]} as usize])" : $"LookupTable::key_slice()[{arguments[0]} as usize]",
            HarnessOperation.ValueSpanCount => "(LookupTable::value_slice().len() as i32)",
            HarnessOperation.ValueSpanAt => FlatValues(emitter) ? $"Some(LookupTable::value_slice()[{arguments[0]} as usize])" : $"LookupTable::value_slice()[{arguments[0]} as usize]",
            HarnessOperation.Clock => "Self::clock()",
            HarnessOperation.Elapsed => $"((Self::clock() - {arguments[0]}) as f64)",
            HarnessOperation.Opaque => $"std::hint::black_box({arguments[0]})",
            HarnessOperation.Consume => $"{{ std::hint::black_box({arguments[0]}); 0i64 }}",
            HarnessOperation.Report => $"Self::report({string.Join(", ", arguments)})",
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
    }

    protected override string ValueEquals(SourceEmitter emitter, IrType type, string left, string right)
    {
        ArgumentNullException.ThrowIfNull(type);
        return type.IsFloatingPoint ? $"(({left}).to_bits() == ({right}).to_bits())" : base.ValueEquals(emitter, type, left, right);
    }

    protected override string ApiAdapters(SourceEmitter emitter)
    {
        ArgumentNullException.ThrowIfNull(emitter);
        FastDataProgram lookup = emitter.Lookup.Lookup;
        SourceWriter writer = new SourceWriter();

        string keyType = emitter.Type(lookup.KeyType);
        if (lookup.Contract.Enumeration == null)
            return writer.ToString();

        writer.Line(Snapshot("keys", keyType, ReferenceValue(lookup.KeyType)));

        if (lookup.ValueType is {} valueType)
            writer.Line(Snapshot("values", emitter.Type(valueType), FlatValues(emitter)));

        return writer.ToString();
    }

    private static bool ReferenceValue(IrType type) => type.Kind is IrTypeKind.String or IrTypeKind.Record or IrTypeKind.Array;
    private static bool FlatValues(SourceEmitter emitter) => emitter.Lookup.Lookup.ValueType is {} type && ReferenceValue(type) && !emitter.Lookup.ValuesMayBeNull;

    // Collects an enumeration once so the checks can index it.
    private static string Snapshot(string name, string type, bool flat) => $$"""
                                                                             fn actual_{{name}}() -> &'static Vec<{{type}}>
                                                                             {
                                                                                 static DATA: std::sync::OnceLock<Vec<{{type}}>> = std::sync::OnceLock::new();
                                                                                 DATA.get_or_init(|| LookupTable::{{name}}(){{(flat ? ".map(Some)" : "")}}.collect())
                                                                             }
                                                                             """;

    protected override string Runtime() => """
                                           fn clock() -> i64
                                           {
                                               static START: std::sync::OnceLock<std::time::Instant> = std::sync::OnceLock::new();
                                               START.get_or_init(std::time::Instant::now).elapsed().as_nanos() as i64
                                           }

                                           fn report(overhead: f64, elapsed: f64, found: i64) -> i64
                                           {
                                               println!("overhead {}\nsample {} {}", overhead, elapsed, found);
                                               0
                                           }
                                           """;
}