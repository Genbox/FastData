using Genbox.FastData.Enums;
using Genbox.FastData.Generator.Emission;
using Genbox.FastData.Generator.Operations;
using Genbox.FastData.Generator.Prepared;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using static Genbox.FastData.Generator.Emission.SourceWriter;

namespace Genbox.FastData.Generator.CPlusPlus.Internal;

internal sealed class CPlusPlusEmitter(CodeGeneratorConfig config, EmissionContext context) : SourceEmitter(context, new CPlusPlusLiterals(context.Lookup.Records, context.Lookup.Encoding, context.Plan.Reference, "::" + config.ClassName + "::"))
{
    // A template takes no braced list, and the second condition leaves every call that a u8 view accepts to the overload for it.
    private const string CharKeyTemplate = "template<class fdKey> requires (std::is_convertible_v<const fdKey&, std::string_view> && !std::is_convertible_v<const fdKey&, std::u8string_view>)";
    private readonly string _recordPrefix = "::" + config.ClassName + "::";

    private readonly CPlusPlusText _text = new CPlusPlusText(context.Lookup.Encoding);

    // Only generated lookups take plain keys. Custom lookups keep the stored text type because their keys may be null.
    private bool AcceptsCharKeys => !Lookup.KeysMayBeNull && Lookup.Lookup.KeyType == IrType.String && _text.KeyHelpers != null;

    // Both overloads turn their argument into this local, so neither passes a view by reference.
    protected override string ApiKey => AcceptsCharKeys ? "text" : "key";

    protected override SourceEmitter CreateEmitter(EmissionContext context) => new CPlusPlusEmitter(config, context);

    protected override string EmitSource() => $$"""
                                                // Generated from the FastData portable IR.
                                                // Structure: {{Lookup.StructureName}}
                                                #pragma once

                                                #include <algorithm>
                                                #include <array>
                                                #include <compare>
                                                #include <bit>
                                                #include <cstdint>
                                                #include <optional>
                                                #include <span>
                                                #include <string_view>
                                                #include <type_traits>

                                                class {{config.ClassName}}
                                                {
                                                    public:
                                                {{JoinLines(Lookup.Records.Select(record => $"struct {record.Name};"), 1)}}
                                                {{JoinLines(Lookup.Records.Select(Record), 1)}}
                                                    private:
                                                {{DataDeclarations(1)}}
                                                {{Functions()}}
                                                    public:
                                                {{Indent(PublicApi())}}
                                                };
                                                {{JoinLines(Lookup.Records.Select(RecordEquality))}}
                                                """;

    private string Functions() => AcceptsCharKeys ? JoinLines([_text.KeyHelpers!, FunctionDeclarations()], 1) : FunctionDeclarations(1);

    private string Record(PreparedRecord record) => $$"""
                                                      struct {{record.Name}}
                                                      {
                                                      {{JoinLines(record.Record.Fields.Select((field, i) => $"{Type(field.Type)} {record.FieldNames[i]};"), 1)}}
                                                          friend bool operator==(const ::{{config.ClassName}}::{{record.Name}}& left, const ::{{config.ClassName}}::{{record.Name}}& right);
                                                      };
                                                      """;

    private string RecordEquality(PreparedRecord record)
    {
        string name = "::" + config.ClassName + "::" + record.Name;
        string body = record.Record.Fields.Count == 0 ? "true" : string.Join(" && ", record.Record.Fields.Select((field, i) => Equal(field.Type, "left." + record.FieldNames[i], "right." + record.FieldNames[i], 0)));
        return $"inline bool operator==(const {name}& left, const {name}& right) {{ return {body}; }}";
    }

    private string Equal(IrType type, string left, string right, int depth)
    {
        if (type.Kind == IrTypeKind.Record)
            return $"((!{left} || !{right}) ? {left} == {right} : *{left} == *{right})";

        if (type.Kind == IrTypeKind.Array || (type == IrType.String && Lookup.Encoding == GeneratorEncoding.AsciiBytes))
        {
            string a = "a" + depth;
            string b = "b" + depth;
            string element = type.Kind == IrTypeKind.Array ? Equal(type.ElementType!, a, b, depth + 1) : $"{a} == {b}";
            return $"((!{left} || !{right}) ? bool({left}) == bool({right}) : std::equal(({left})->begin(), ({left})->end(), ({right})->begin(), ({right})->end(), [](const auto& {a}, const auto& {b}) {{ return {element}; }}))";
        }

        return $"({left} == {right})";
    }

    protected override string Data(PreparedData data)
    {
        (string storage, string initializer) = data.Value switch
        {
            IrArrayLiteralBase array => ($$"""
                                           inline static const std::array<{{Type(array.ElementType)}}, {{array.Count}}> {{data.Name}}Storage =
                                           {
                                           {{(array.ElementType == IrType.String ? TextElements(array) : Elements(array))}}
                                           };
                                           """, $"std::span{{{data.Name}Storage}}"),
            IrRecordLiteral record => ($"inline static const {_recordPrefix + Lookup.Records[record.RecordId.Value].Name} {data.Name}Storage = {Initializer(record)};", $"&{data.Name}Storage"),
            _ => ("", Initializer(data))
        };

        string declaration = $"inline static {Type(data.Type)} const {data.Name} = {initializer};";

        // Backing storage stays private; only the named value can be exported.
        if (data.Exported)
        {
            declaration = $"""
                           public:
                           {declaration}
                           private:
                           """;
        }

        return storage.Length == 0
            ? declaration
            : $"""
               {storage}
               {declaration}
               """;
    }

    // Array elements convert to the optional element type implicitly, and spelling the wrapper out doubles the time compilers need for large tables.
    private string TextElements(IrArrayLiteralBase array) => FormatElements(Enumerable.Range(0, array.Count).Select(i =>
    {
        CancellationToken.ThrowIfCancellationRequested();
        IrLiteral element = array.ElementAt(i);
        return element is IrStringLiteral literal && LiteralReference(literal) is null ? _text.View(literal.Value) : Literal(element);
    }), array.Count, 8);

    // Frontend lookups never receive null text, so their functions take plain views; only stored elements are optional.
    protected override string Parameter(string name, IrType type) => type == IrType.String && !Lookup.KeysMayBeNull ? $"{_text.KeyType} {name}" : base.Parameter(name, type);

    protected override string FunctionCall(PreparedFunction function, IrFunctionCallExpression call, Func<IrExpression, string> render) => base.FunctionCall(function, call, Lookup.KeysMayBeNull ? render : argument => argument.Type == IrType.String ? View(function, argument, render) : render(argument));

    private string View(PreparedFunction function, IrExpression text, Func<IrExpression, string> render) => text switch
    {
        IrVariableExpression variable when variable.VariableId.Value < function.Function.Parameters.Count => render(variable),
        IrStringLiteral literal when LiteralReference(literal) is null => _text.KeyLiteral(literal.Value),
        _ => _text.KeyView($"*({render(text)})")
    };

    protected override string Local(string name, IrType type) => $"{Type(type)} {name}{{}};";

    protected override string Function(string name, IrType returnType, string parameters, string body) => $$"""
                                                                                                            static {{Type(returnType)}} {{name}}({{parameters}})
                                                                                                            {
                                                                                                            {{Indent(body)}}
                                                                                                            }
                                                                                                            """;

    protected override string PublicKeyType(IrType type) => type == IrType.String ? _text.Type : Type(type);

    protected override string Contains(RenderedLookupApi api) => AcceptsCharKeys
        ? $$"""
            {{CharKeyTemplate}}
            static bool Contains(const fdKey& key)
            {
                std::string_view text = key;
                return {{api.Contains}};
            }
            static bool Contains({{api.KeyType}} key)
            {
                std::string_view text = fdChars(key);
                return {{api.Contains}};
            }
            """
        : $"static bool Contains({api.KeyType} key) {{ return {api.Contains}; }}";

    protected override string TryLookup(RenderedLookupApi api, RenderedLookupValue value)
    {
        return AcceptsCharKeys
            ? JoinLines([CharKeyTemplate, Method("const fdKey&", "std::string_view text = key;"), Method(api.KeyType, "std::string_view text = fdChars(key);")])
            : Method(api.KeyType);

        string Method(string keyType, string? conversion = null) => $$"""
                                                                      static bool TryLookup({{keyType}} key, {{value.Type}}& value)
                                                                      {
                                                                      {{Indent((conversion == null ? "" : conversion + "\n") + $"auto slot = {api.Find};")}}
                                                                          if ({{api.Found}})
                                                                          {
                                                                              value = {{value.Expression}};
                                                                              return true;
                                                                          }
                                                                          value = {};
                                                                          return false;
                                                                      }
                                                                      """;
    }

    protected override string Slice(bool keys, RenderedLookupValue slice) => $"static auto {(keys ? "KeySpan" : "ValueSpan")}() {{ return *({slice.Expression}); }}";

    protected override string Enumeration(RenderedEnumeration enumeration) => $$"""
                                                                                struct {{enumeration.Name + "Range"}}
                                                                                {
                                                                                    struct Iterator
                                                                                    {
                                                                                        using value_type = {{enumeration.Type}};
                                                                                        using difference_type = std::int64_t;
                                                                                        std::int64_t position = {{enumeration.InitialPosition}};
                                                                                        auto operator*() const { return {{enumeration.Current}}; }
                                                                                        Iterator& operator++() { position = {{enumeration.Advance}}; return *this; }
                                                                                        Iterator operator++(int) { Iterator previous = *this; ++*this; return previous; }
                                                                                        bool operator==(const Iterator&) const = default;
                                                                                    };
                                                                                    Iterator begin() const { return { {{enumeration.Start}} }; }
                                                                                    Iterator end() const { return {}; }
                                                                                };
                                                                                static {{enumeration.Name + "Range"}} {{enumeration.Name}}() { return {}; }
                                                                                """;

    protected override void WriteStatements(SourceWriter writer, IrBlock block, IReadOnlyList<string> variables, Func<IrExpression, string> expression)
    {
        SwitchDetectionVisitor dispatch = new SwitchDetectionVisitor(variables);

        for (int i = 0; i < block.Statements.Count; i++)
        {
            dispatch.Visit(block, i);

            if (dispatch.VariableName is not {} name || dispatch.Type == IrType.String)
            {
                WriteStatement(writer, block.Statements[i], variables, expression);
                continue;
            }

            writer.Line($"switch ({name})");
            writer.Open();
            foreach ((IrLiteral label, IrExpression result) in dispatch.Cases)
                writer.Line($"case {expression(label)}: return {expression(result)};");

            writer.Close();
            i += dispatch.Cases.Count - 1;
        }
    }

    protected override string IndexAccess(string collection, string index) => $"(*({collection}))[{index}]";
    protected override string FieldAccess(string receiver, IrFieldId field) => $"({receiver})->{Lookup.FieldName(field)}";
    protected override string NullCheck(string operand, bool isNull) => $"({(isNull ? "!" : "")}static_cast<bool>({operand}))";

    protected override string Builtin(IrBuiltinOperation operation, string[] arguments) => operation switch
    {
        IrBuiltinOperation.TrailingZeroCount => $"static_cast<std::int32_t>(std::countr_zero<std::uint64_t>({arguments[0]}))",
        _ => _text.Call(operation, arguments, Lookup.KeysMayBeNull)
    };

    protected override string FormatExpression(IrExpression expression, Func<IrExpression, string> render) => expression switch
    {
        IrConversionExpression { Conversion: ConversionKind.BitCast } cast => $"std::bit_cast<{Type(cast.Type)}>({render(cast.Operand)})",
        IrConversionExpression conversion => $"static_cast<{Type(conversion.Type)}>({render(conversion.Operand)})",
        IrBinaryExpression binary when binary.Left.Type != IrType.String => Arithmetic(binary, render),
        IrBinaryExpression comparison => _text.Comparison(comparison.Operation, KeyOperand(comparison.Left, comparison.Right, render), KeyOperand(comparison.Right, comparison.Left, render)),
        _ => throw new NotSupportedException($"Unsupported expression '{expression.GetType().Name}'.")
    };

    // Stored text converts only when it meets a key; two stored views already share a type.
    private string KeyOperand(IrExpression text, IrExpression other, Func<IrExpression, string> render) => text switch
    {
        _ when Lookup.KeysMayBeNull || text is IrVariableExpression || other is not IrVariableExpression => render(text),
        IrStringLiteral literal when LiteralReference(literal) is null => _text.KeyLiteral(literal.Value),
        _ => _text.KeyView(render(text))
    };

    private string Arithmetic(IrBinaryExpression arithmetic, Func<IrExpression, string> render)
    {
        IrType type = arithmetic.Left.Type;
        string left = render(arithmetic.Left);
        string right = render(arithmetic.Right);

        // uint16_t multiplication promotes to signed int and can overflow before narrowing.
        if (type == IrType.U16 && arithmetic.Operation == BinaryOperation.Multiply)
        {
            left = $"static_cast<std::uint64_t>({left})";
            right = $"static_cast<std::uint64_t>({right})";
        }

        string expression = $"({left} {CStyleOperators.Symbol(arithmetic.Operation)} {right})";
        return type is { IsIntegral: true, BitWidth: < 32 }
            ? $"static_cast<{Type(type)}>({expression})"
            : expression;
    }
}