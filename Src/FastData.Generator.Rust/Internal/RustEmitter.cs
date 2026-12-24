using Genbox.FastData.Generator.Emission;
using Genbox.FastData.Generator.Operations;
using Genbox.FastData.Generator.Prepared;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using static Genbox.FastData.Generator.Emission.SourceWriter;

namespace Genbox.FastData.Generator.Rust.Internal;

internal sealed class RustEmitter(CodeGeneratorConfig config, EmissionContext context, IReadOnlyDictionary<string, IrLiteral> statics) : SourceEmitter(context, new RustLiterals(context.Lookup.Records, context.Lookup.Encoding, config.ClassName + "_", literal => context.Plan.Reference(literal) is {} name ? Reference(name, config, statics) : null))
{
    private readonly RustText _text = new RustText(context.Lookup.Encoding);
    private readonly RustTypes _types = new RustTypes(context.Lookup.Records, context.Lookup.Encoding, config.ClassName + "_");

    protected override string ApiKey => Lookup.Lookup.KeyType == IrType.String ? "Some(key)" : "key";
    private string KeyLifetime => Lookup.Lookup.KeyType.Kind is IrTypeKind.Array or IrTypeKind.Record ? "<'a>" : "";
    private bool FlatValues => Lookup.Lookup.ValueType is {} value && ReferenceValue(value) && !Lookup.ValuesMayBeNull;

    public override string MemberReference(string name) => Reference(name, config, statics);

    private bool PlainArray(string name) => (Lookup.KeyStorage is {} keys && Lookup.DataName(keys) == name && ReferenceValue(keys.Type.ElementType!))
                                            || (FlatValues && Lookup.ValueStorage is {} values && Lookup.DataName(values) == name);

    // Companions are rendered inside an impl, which cannot hold statics.
    protected override SourceEmitter CreateEmitter(EmissionContext context) => new RustEmitter(config, context, new Dictionary<string, IrLiteral>(StringComparer.Ordinal));

    protected override string EmitSource() => $$"""
                                                // Generated from the FastData portable IR.
                                                // Structure: {{Lookup.StructureName}}

                                                {{JoinLines(Lookup.Records.Select(Record).Concat(Statics()))}}

                                                pub struct {{config.ClassName}};

                                                #[allow(non_snake_case, non_upper_case_globals, unused_mut, unused_assignments, unused_parens, dead_code)]
                                                impl {{config.ClassName}}
                                                {
                                                {{DataDeclarations(1)}}
                                                {{Indent(PublicApi())}}
                                                {{FunctionDeclarations(1)}}
                                                }
                                                """;

    private string Record(PreparedRecord record, int index) => $$"""
                                                                 #[derive(Clone, Copy, PartialEq)]
                                                                 #[allow(non_camel_case_types, non_snake_case, dead_code)]
                                                                 pub struct {{_types.RecordName(index)}}<'a>
                                                                 {
                                                                 {{JoinLines(record.Record.Fields.Select((field, i) => $"pub {record.FieldNames[i]}: {_types.Type(field.Type, "'a")},"), 1)}}
                                                                     #[doc(hidden)]
                                                                     pub marker: core::marker::PhantomData<&'a ()>,
                                                                 }
                                                                 """;

    protected override IEnumerable<string> RenderDataDeclarations(IReadOnlyList<PreparedData> data) => data.Where(x => !statics.ContainsKey(x.Name)).Select(Data);

    // An associated const is copied into every crate and codegen unit that uses the lookup. A static is stored once.
    private IEnumerable<string> Statics() => Lookup.EmissionPlan.Data.Where(data => statics.ContainsKey(data.Name)).Select(Static);

    private string Static(PreparedData data)
    {
        (string type, string value) = data.Value switch
        {
            IrArrayLiteralBase array => StaticArray(array, PlainArray(data.Name)),
            IrRecordLiteral record => (_types.RecordName(record.RecordId.Value) + "<'static>", Unwrap(Initializer(data)).Substring(1)),
            _ => (_types.ReferenceType(data.Type), Unwrap(Initializer(data)))
        };

        return $"""
                #[allow(non_upper_case_globals, dead_code)]
                static {config.ClassName}_{data.Name}: {type} = {value};
                """;
    }

    private (string Type, string Value) StaticArray(IrArrayLiteralBase array, bool plain)
    {
        int perRow = array.ElementType.Kind == IrTypeKind.Record ? 1 : 8;
        string elements = plain ? FormatElements(PlainElements(array), array.Count, perRow) : Elements(array);
        string type = plain ? _types.ReferenceType(array.ElementType) : Type(array.ElementType);
        return ($"[{type}; {InvariantNumber(array.Count)}]", array.Count <= perRow ? $"[{elements.Trim()}]" : $"[\n{elements}\n]");
    }

    private IEnumerable<string> PlainElements(IrArrayLiteralBase array)
    {
        for (int i = 0; i < array.Count; i++)
        {
            CancellationToken.ThrowIfCancellationRequested();
            yield return Unwrap(Literal(array.ElementAt(i)));
        }
    }

    protected override string Data(PreparedData data)
    {
        if (data.Exported && data.Name == "ItemCount")
            return $"pub const ITEM_COUNT: usize = ({Initializer(data.Value)}) as usize;";

        string visibility = data.Exported ? "pub " : "";
        string declaration = $"{visibility}const {ExportName(data.Name)}: {Type(data.Type)}";

        if (data.Value is IrArrayLiteralBase { Count: > 8 } array)
        {
            return $"""
                    {declaration} = Some(&[
                    {Elements(array)}
                    ]);
                    """;
        }

        return $"{declaration} = {Initializer(data)};";
    }

    protected override string Parameter(string name, IrType type) => $"mut {name}: {_types.Type(type, "'a")}";

    protected override string Local(string name, IrType type) => $"let mut {name}: {_types.Type(type, "'a")} = Default::default();";

    protected override string Function(string name, IrType returnType, string parameters, string body) => $$"""
                                                                                                            {{(IsSearch(name) ? "" : "#[inline(always)]\n")}}fn {{name}}<'a>({{parameters}}) -> {{_types.Type(returnType, "'a")}}
                                                                                                            {
                                                                                                            {{Indent(body)}}
                                                                                                            }
                                                                                                            """;

    // Only the helpers are forced inline. The compiler decides for the search and its callers.
    private bool IsSearch(string function) => function == Lookup.FunctionName(Lookup.Lookup.Contract.FindFunctionId);

    protected override void WriteStatements(SourceWriter writer, IrBlock block, IReadOnlyList<string> variables, Func<IrExpression, string> expression)
    {
        SwitchDetectionVisitor dispatch = new SwitchDetectionVisitor(variables);

        for (int i = 0; i < block.Statements.Count; i++)
        {
            dispatch.Visit(block, i);

            if (dispatch.VariableName is {} name)
            {
                writer.Line($"match {name}");
                writer.Open();

                // A pattern cannot name a static, so long text is written out.
                foreach ((IrLiteral label, IrExpression result) in dispatch.Cases)
                    writer.Line($"{Initializer(label)} => return {expression(result)},");

                writer.Line("_ => {},");
                writer.Close();
                i += dispatch.Cases.Count - 1;
            }
            else if (block.Statements[i] is IrLoopStatement { Condition: IrBoolLiteral { Value: true } } loop)
            {
                writer.Line("loop");
                writer.Open();
                WriteStatements(writer, loop.Body, variables, expression);
                writer.Close();
            }
            else
                WriteStatement(writer, block.Statements[i], variables, expression);
        }
    }

    protected override string PublicKeyType(IrType type) => type == IrType.String ? "&" + _text.Type : _types.Type(type, "'a");

    protected override string Contains(RenderedLookupApi api) => $$"""
                                                                   pub fn contains{{KeyLifetime}}(key: {{api.KeyType}}) -> bool { {{api.Contains}} }
                                                                   """;

    protected override string TryLookup(RenderedLookupApi api, RenderedLookupValue value)
    {
        string type = FlatValues ? _types.ReferenceType(Lookup.Lookup.ValueType!) : value.Type;
        bool plain = Lookup.Lookup.Contract.Values is { FieldId: null } storage && PlainArray(Lookup.DataName(storage.DataId));
        string expression = FlatValues && !plain ? $"({value.Expression}).unwrap()" : value.Expression;
        return $$"""
                 pub fn try_lookup{{KeyLifetime}}(key: {{api.KeyType}}) -> Option<{{type}}>
                 {
                     let slot = {{api.Find}};
                     if {{api.Found}} { Some({{expression}}) } else { None }
                 }
                 """;
    }

    protected override string Slice(bool keys, RenderedLookupValue slice)
    {
        IrDataId id = (keys ? Lookup.KeyStorage : Lookup.ValueStorage)!.Value;
        string type = PlainArray(Lookup.DataName(id)) ? _types.ReferenceType(id.Type.ElementType!) : slice.Type;
        return $"pub fn {(keys ? "key_slice" : "value_slice")}() -> &'static [{type}] {{ {Unwrap(slice.Expression)} }}";
    }

    protected override string Enumeration(RenderedEnumeration enumeration)
    {
        IrType type = enumeration.Name == "Keys" ? Lookup.Lookup.KeyType : Lookup.Lookup.ValueType!;
        bool flat = ReferenceValue(type) && (enumeration.Name == "Keys" || FlatValues);
        string outputType = flat ? _types.ReferenceType(type) : enumeration.Type;
        string current = flat ? $"({enumeration.Current}).unwrap()" : enumeration.Current;
        return $$"""
                 pub fn {{enumeration.Name.ToLowerInvariant()}}() -> impl Iterator<Item = {{outputType}}>
                 {
                     let mut position = {{enumeration.InitialPosition}};
                     core::iter::from_fn(move || {
                         position = {{enumeration.Advance}};
                         if {{enumeration.HasCurrent}} { Some({{current}}) } else { None }
                     }).fuse()
                 }
                 """;
    }

    protected override string RenderIndex(IrIndexExpression index, Func<IrExpression, string> render)
    {
        string expression = base.RenderIndex(index, render);
        return index.Collection is IrDataExpression data && PlainArray(Lookup.DataName(data.DataId)) ? $"Some({expression})" : expression;
    }

    // A static holds the array itself, so only other storage needs unwrapping.
    protected override string IndexAccess(string collection, string index) => $"{(collection.StartsWith($"Some(&{config.ClassName}_", StringComparison.Ordinal) ? Unwrap(collection).Substring(1) : $"({collection}).unwrap()")}[({index}) as usize]";
    protected override string FieldAccess(string receiver, IrFieldId field) => $"({receiver}).unwrap().{Lookup.FieldName(field)}";
    protected override string NullCheck(string operand, bool isNull) => $"({operand}).{(isNull ? "is_none" : "is_some")}()";
    protected override string Builtin(IrBuiltinOperation operation, string[] arguments) => RustRuntime.Call(operation, arguments, _text);

    protected override string FormatExpression(IrExpression expression, Func<IrExpression, string> render) => expression switch
    {
        IrConversionExpression { Conversion: ConversionKind.BitCast } cast => RustRuntime.BitCast(cast.Operand.Type, cast.Type, render(cast.Operand)),
        IrConversionExpression conversion => $"({render(conversion.Operand)} as {Type(conversion.Type)})",
        IrBinaryExpression binary when binary.Left.Type != IrType.String => Arithmetic(binary, render),
        IrBinaryExpression comparison => $"({render(comparison.Left)} {CStyleOperators.Symbol(comparison.Operation)} {render(comparison.Right)})",
        _ => throw new NotSupportedException($"Unsupported expression '{expression.GetType().Name}'.")
    };

    private static bool ReferenceValue(IrType type) => type.Kind is IrTypeKind.String or IrTypeKind.Array or IrTypeKind.Record;

    // Turns Some(x) into x.
    private static string Unwrap(string optional) => optional.Substring(5, optional.Length - 6);

    private static string Reference(string name, CodeGeneratorConfig config, IReadOnlyDictionary<string, IrLiteral> statics)
    {
        if (!statics.TryGetValue(name, out IrLiteral? value))
            return "Self::" + ExportName(name);

        // Text is stored as a reference already.
        return value is IrStringLiteral ? $"Some({config.ClassName}_{name})" : $"Some(&{config.ClassName}_{name})";
    }

    private static string ExportName(string name) => name switch
    {
        "ItemCount" => "ITEM_COUNT", "MinKey" => "MIN_KEY", "MaxKey" => "MAX_KEY",
        "MinKeyLength" => "MIN_KEY_LENGTH", "MaxKeyLength" => "MAX_KEY_LENGTH",
        "HasNumber" => "HAS_NUMBER", "HasUppercase" => "HAS_UPPERCASE", "HasLowercase" => "HAS_LOWERCASE",
        "HasSymbol" => "HAS_SYMBOL", "HasWhitespace" => "HAS_WHITESPACE", _ => name
    };

    private static string Arithmetic(IrBinaryExpression arithmetic, Func<IrExpression, string> render)
    {
        if (arithmetic.Left.Type.IsUnsignedIntegral && arithmetic.Operation is BinaryOperation.Add or BinaryOperation.Subtract or BinaryOperation.Multiply)
            return $"({render(arithmetic.Left)}).{WrappingMethod(arithmetic.Operation)}({render(arithmetic.Right)})";

        return $"({render(arithmetic.Left)} {CStyleOperators.Symbol(arithmetic.Operation)} {render(arithmetic.Right)})";
    }

    private static string WrappingMethod(BinaryOperation operation) => operation switch
    {
        BinaryOperation.Add => "wrapping_add",
        BinaryOperation.Subtract => "wrapping_sub",
        BinaryOperation.Multiply => "wrapping_mul",
        _ => throw new NotSupportedException($"Unsupported wrapping operation '{operation}'.")
    };
}