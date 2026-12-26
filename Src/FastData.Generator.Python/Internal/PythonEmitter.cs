using Genbox.FastData.Generator.Emission;
using Genbox.FastData.Generator.Operations;
using Genbox.FastData.Generator.Prepared;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using static Genbox.FastData.Generator.Emission.SourceWriter;

namespace Genbox.FastData.Generator.Python.Internal;

/// <summary>Renders module-level storage and functions, prefixed by the class name so several tables can share a module, and a class exposing the public API.</summary>
internal sealed class PythonEmitter(CodeGeneratorConfig config, PythonVariant variant, EmissionContext context) : SourceEmitter(context, new PythonLiterals(context.Lookup.Encoding, literal => context.Plan.Reference(literal) is {} name ? Member(config, name) : null))
{
    private readonly PythonText _text = new PythonText(context.Lookup.Encoding);

    // Python floats are doubles, so float32 keys are rounded at the API boundary.
    protected override string ApiKey => Lookup.Lookup.KeyType == IrType.F32 ? "_fd_round32(key)" : "key";

    public override string MemberReference(string name) => Member(config, name);

    // Companion programs, such as test drivers, share the lookup's module.
    protected override SourceEmitter CreateEmitter(EmissionContext context) => new PythonEmitter(config, variant, context);

    protected override string EmitSource()
    {
        SourceWriter exports = new SourceWriter();

        foreach (PreparedData data in Lookup.EmissionPlan.Data)
        {
            if (data.Exported)
                exports.Line($"{data.Name} = {MemberReference(data.Name)}");
        }

        // Cython reads directives from the leading comments. Without type inference, untyped locals stay Python integers.
        string directives = variant == PythonVariant.Cython ? "# cython: language_level=3, infer_types=False\n" : "";
        return $"""
                {directives}# Generated from the FastData portable IR.
                # Structure: {Lookup.StructureName}

                {PythonRuntime.Helpers}

                {DataDeclarations()}

                {FunctionDeclarations()}

                class {config.ClassName}:
                {Indent(exports.ToString())}
                {Indent(PublicApi())}
                """;
    }

    protected override string Data(PreparedData data)
    {
        string name = MemberReference(data.Name);
        return data.Value is IrArrayLiteralBase { Count: > 8 } array ? $"{name} = (\n{Elements(array)}\n)" : $"{name} = {Initializer(data)}";
    }

    protected override string Parameter(string name, IrType type) => name;

    protected override string Function(string name, IrType returnType, string parameters, string body) => $"def {MemberReference(name)}({parameters}):\n{Indent(body)}";

    protected override string RenderBody(PreparedFunction function)
    {
        // CPython accepts 200 nested parentheses. Allow up to four pairs per IR operation, plus the enclosing statement.
        const int depthLimit = 40;
        int depth = 0;
        List<IrExpression> deferred = [];
        Func<IrExpression, string>? renderChildren = null;

        string Render(IrExpression expression)
        {
            if (depth == depthLimit && expression is not (IrLiteral or IrVariableExpression or IrDataExpression))
            {
                deferred.Add(expression);
                return $"fdExpr{InvariantNumber(deferred.Count)}()";
            }

            depth++;
            string value = RenderExpression(function, expression, function.VariableNames, renderChildren ??= Render);
            depth--;
            return value;
        }

        // The parentheses of an aggregate are part of its tuple.
        string Statement(IrExpression expression) => expression is IrRecordLiteral or IrArrayLiteralBase ? Render(expression) : CStyleOperators.Unwrap(Render(expression));

        SourceWriter body = new SourceWriter();
        WriteStatements(body, function.Function.Body, function.VariableNames, Statement);
        if (deferred.Count == 0)
            return body.ToString();

        // Call helpers at the original evaluation sites so lazy operands and loop conditions read the current locals.
        // Rendering a helper can enqueue more work, keeping the renderer's own stack bounded as well.
        SourceWriter helpers = new SourceWriter();
        for (int i = 0; i < deferred.Count; i++)
            helpers.Line($"def fdExpr{InvariantNumber(i + 1)}():\n    return {Statement(deferred[i])}");

        return $"{helpers}\n{body}";
    }

    protected override void WriteStatements(SourceWriter writer, IrBlock block, IReadOnlyList<string> variables, Func<IrExpression, string> expression)
    {
        if (block.Statements.Count == 0)
            writer.Line("pass");

        foreach (IrStatement statement in block.Statements)
            WriteStatement(writer, statement, variables, expression);
    }

    private void WriteStatement(SourceWriter writer, IrStatement statement, IReadOnlyList<string> variables, Func<IrExpression, string> expression, string keyword = "if")
    {
        switch (statement)
        {
            case IrAssignmentStatement assignment:
                writer.Line($"{variables[assignment.VariableId.Value]} = {expression(assignment.Value)}");
                break;
            case IrReturnStatement result:
                writer.Line($"return {expression(result.Value)}");
                break;
            case IrContinueStatement:
                writer.Line("continue");
                break;
            case IrBreakStatement:
                writer.Line("break");
                break;
            case IrIfStatement conditional:
                writer.Line($"{keyword} {expression(conditional.Condition)}:");
                WriteBlock(writer, conditional.IfTrue, variables, expression);

                // Else-if chains stay flat: CPython limits nesting to 100 indentation levels.
                if (conditional.IfFalse is { Statements: [IrIfStatement chained] })
                    WriteStatement(writer, chained, variables, expression, "elif");
                else if (conditional.IfFalse is {} otherwise)
                {
                    writer.Line("else:");
                    WriteBlock(writer, otherwise, variables, expression);
                }

                break;
            case IrLoopStatement loop:
                writer.Line($"while {expression(loop.Condition)}:");
                WriteBlock(writer, loop.Body, variables, expression);
                break;
            default:
                throw new NotSupportedException($"Statement '{statement.GetType().Name}' is not supported by Python emission.");
        }
    }

    private void WriteBlock(SourceWriter writer, IrBlock block, IReadOnlyList<string> variables, Func<IrExpression, string> expression)
    {
        writer.Indent();
        WriteStatements(writer, block, variables, expression);
        writer.Unindent();
    }

    protected override string Contains(RenderedLookupApi api) => LookupMethod("contains", "False", $"return {api.Contains}");

    // A separate presence flag distinguishes a stored None from a missing key.
    protected override string TryLookup(RenderedLookupApi api, RenderedLookupValue value) => LookupMethod("try_lookup", "(False, None)", $"""
                                                                                                                                          slot = {api.Find}
                                                                                                                                          return (True, {value.Expression}) if {api.Found} else (False, None)
                                                                                                                                          """);

    private string LookupMethod(string name, string miss, string body)
    {
        // IR arithmetic can discard high bits. Reject Python integers outside the key type before executing Find.
        IrType type = Lookup.Lookup.KeyType;

        if (type.IsIntegral || type.CharacterKind != null)
        {
            int bits = type.CharacterKind switch
            {
                IrCharacterKind.Ascii => 7,
                IrCharacterKind.Utf16CodeUnit => 16,
                _ => type.IsSignedIntegral ? type.BitWidth - 1 : type.BitWidth
            };

            Int128 limit = Int128.One << bits;
            Int128 minimum = type.IsSignedIntegral ? -limit : 0;
            body = $"if not {InvariantNumber(minimum)} <= key < {InvariantNumber(limit)}:\n    return {miss}\n{body}";
        }

        if (type == IrType.String)
            body = $"{PythonText.Normalize(Lookup.Encoding, miss)}\n{body}";

        return $"@_fd_staticmethod\ndef {name}(key):\n{Indent(body)}";
    }

    protected override string Slice(bool keys, RenderedLookupValue slice) => $"""
                                                                              @_fd_staticmethod
                                                                              def {(keys ? "key_slice" : "value_slice")}():
                                                                                  return {slice.Expression}
                                                                              """;

    protected override string Enumeration(RenderedEnumeration enumeration) => $"""
                                                                               @_fd_staticmethod
                                                                               def {enumeration.Name.ToLowerInvariant()}():
                                                                                   position = {enumeration.InitialPosition}
                                                                                   while True:
                                                                                       position = {enumeration.Advance}
                                                                                       if not {enumeration.HasCurrent}:
                                                                                           return
                                                                                       yield {enumeration.Current}
                                                                               """;

    protected override string IndexAccess(string collection, string index) => $"{collection}[{index}]";
    protected override string FieldAccess(string receiver, IrFieldId field) => $"{receiver}[{InvariantNumber(field.Value)}]";
    protected override string NullCheck(string operand, bool isNull) => $"({operand} is {(isNull ? "" : "not ")}None)";
    protected override string Logical(LogicalOperation operation, string left, string right) => $"({left} {(operation == LogicalOperation.AndAlso ? "and" : "or")} {right})";
    protected override string Builtin(IrBuiltinOperation operation, string[] arguments) => _text.Call(operation, arguments);

    protected override string FormatExpression(IrExpression expression, Func<IrExpression, string> render) => expression switch
    {
        IrConversionExpression { Conversion: ConversionKind.BitCast } cast => BitCast(cast, render),
        IrConversionExpression conversion => Convert(conversion.Operand, conversion.Type, render),
        IrBinaryExpression binary => Binary(binary, render),
        _ => throw new NotSupportedException($"Unsupported expression '{expression.GetType().Name}'.")
    };

    private static string Member(CodeGeneratorConfig config, string name) => $"_fd_{config.ClassName}_{name}";

    private static string Binary(IrBinaryExpression binary, Func<IrExpression, string> render, bool wrap = true)
    {
        string symbol = binary.Operation == BinaryOperation.Divide ? "//" : CStyleOperators.Symbol(binary.Operation);
        string value = $"({render(binary.Left)} {symbol} {render(binary.Right)})";
        return wrap && PythonIntegers.Wraps(binary) ? PythonIntegers.Truncate(value, binary.Type) : value;
    }

    private static string Convert(IrExpression operand, IrType target, Func<IrExpression, string> render)
    {
        if (operand.Type.CharacterKind != null || target.CharacterKind != null || PythonIntegers.Preserves(operand.Type, target))
            return render(operand);

        // The conversion keeps at most the operand's width, so wrapping arithmetic needs only this one mask.
        return PythonIntegers.Truncate(operand is IrBinaryExpression binary && PythonIntegers.Wraps(binary) ? Binary(binary, render, false) : render(operand), target);
    }

    private static string BitCast(IrConversionExpression cast, Func<IrExpression, string> render)
    {
        string width = InvariantNumber(cast.Type.BitWidth);
        if (cast.Type.IsFloatingPoint)
            return $"_fd_f{width}({Convert(cast.Operand, cast.Type.BitWidth == 32 ? IrType.U32 : IrType.U64, render)})";

        string bits = $"_fd_bits{width}({render(cast.Operand)})";
        return cast.Type.IsSignedIntegral ? PythonIntegers.Truncate(bits, cast.Type) : bits;
    }
}