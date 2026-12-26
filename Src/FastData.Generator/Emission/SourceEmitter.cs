using System.Runtime.CompilerServices;
using Genbox.FastData.Generator.Model;
using Genbox.FastData.Generator.Operations;
using Genbox.FastData.Generator.Prepared;
using Genbox.FastData.Library.Ir.Extensions;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using static Genbox.FastData.Generator.Emission.SourceWriter;

namespace Genbox.FastData.Generator.Emission;

/// <summary>Renders original IR using preparation metadata and manages source emission for a lookup and its companion programs.</summary>
public abstract class SourceEmitter(EmissionContext context, LiteralFormatter literals)
{
    public PreparedLookup Lookup => context.Lookup;

    private PreparedEmissionPlan Plan => context.Plan;
    protected CancellationToken CancellationToken => Lookup.CancellationToken;
    protected virtual string ApiKey => "key";

    /// <summary>Creates an independent renderer with its own emission plan; custom expressions receive their rendered operands.</summary>
    public SourceEmitter CreateCompanion(PreparedEmissionPlan plan, Func<IrExpression, string[], string> customExpression) => CreateEmitter(new EmissionContext(Lookup, plan, customExpression));

    protected abstract SourceEmitter CreateEmitter(EmissionContext context);

    public string Type(IrType type) => literals.Type(type);
    public string Literal(IrLiteral literal) => literals.Literal(literal);
    protected string? LiteralReference(IrLiteral literal) => Plan.Reference(literal);
    protected string Initializer(IrLiteral literal) => literals.Initializer(literal);

    // Explicit declarations with an extracted text value initialize from its backing declaration.
    protected string Initializer(PreparedData data) => data.Value is IrStringLiteral && LiteralReference(data.Value) is {} name && name != data.Name ? Literal(data.Value) : Initializer(data.Value);

    /// <summary>Renders data storage in dependency order at the requested indentation.</summary>
    public string DataDeclarations(int indent = 0) => JoinLines(RenderDataDeclarations(Plan.Data), indent);

    /// <summary>Renders storage declarations and initializer methods.</summary>
    protected virtual IEnumerable<string> RenderDataDeclarations(IReadOnlyList<PreparedData> data) => data.Select(Data);

    /// <summary>Renders prepared functions at the requested indentation.</summary>
    public string FunctionDeclarations(int indent = 0) => JoinLines(Plan.Functions.Select(RenderFunction), indent);

    /// <summary>Renders one prepared function. Backends may override this to add declarations around the definition.</summary>
    protected virtual string RenderFunction(PreparedFunction function)
    {
        IrFunction definition = function.Function;
        string parameters = string.Join(", ", definition.Parameters.Select((parameter, i) => Parameter(function.VariableNames[i], parameter.Type)));
        return Function(function.Name, definition.ReturnType, parameters, RenderBody(function));
    }

    /// <summary>Renders local declarations and statements in the scope of one function.</summary>
    protected virtual string RenderBody(PreparedFunction function)
    {
        IrFunction definition = function.Function;
        SourceWriter writer = new SourceWriter();

        for (int i = 0; i < definition.Locals.Count; i++)
        {
            string local = Local(function.VariableNames[definition.Parameters.Count + i], definition.Locals[i].Type);
            if (local.Length != 0)
                writer.Line(local);
        }

        WriteStatements(writer, definition.Body, function.VariableNames, BindStatementExpressions(function));
        return writer.ToString();
    }

    /// <summary>Renders a block in source order. Backends may override this to select native control-flow constructs.</summary>
    protected virtual void WriteStatements(SourceWriter writer, IrBlock block, IReadOnlyList<string> variables, Func<IrExpression, string> expression)
    {
        foreach (IrStatement statement in block.Statements)
            WriteStatement(writer, statement, variables, expression);
    }

    /// <summary>Renders an original IR statement without control-flow optimization.</summary>
    protected void WriteStatement(SourceWriter writer, IrStatement statement, IReadOnlyList<string> variables, Func<IrExpression, string> expression)
    {
        switch (statement)
        {
            case IrAssignmentStatement assignment:
                writer.Line($"{variables[assignment.VariableId.Value]} = {expression(assignment.Value)};");
                break;
            case IrReturnStatement result:
                writer.Line($"return {expression(result.Value)};");
                break;
            case IrContinueStatement:
                writer.Line("continue;");
                break;
            case IrBreakStatement:
                writer.Line("break;");
                break;
            case IrIfStatement conditional:
                writer.Line($"if ({expression(conditional.Condition)})");
                WriteBlock(writer, conditional.IfTrue, variables, expression);

                if (conditional.IfFalse is {} otherwise)
                {
                    writer.Line("else");
                    WriteBlock(writer, otherwise, variables, expression);
                }

                break;
            case IrLoopStatement loop:
                writer.Line($"while ({expression(loop.Condition)})");
                WriteBlock(writer, loop.Body, variables, expression);
                break;
            default:
                throw new NotSupportedException($"Statement '{statement.GetType().Name}' is not supported by emission.");
        }
    }

    private void WriteBlock(SourceWriter writer, IrBlock block, IReadOnlyList<string> variables, Func<IrExpression, string> expression)
    {
        writer.Open();
        WriteStatements(writer, block, variables, expression);
        writer.Close();
    }

    /// <summary>Formats packed initializer elements in indented rows.</summary>
    protected string Elements(IrArrayLiteralBase array) => FormatElements(literals.Elements(array), array.Count, array.ElementType.Kind == IrTypeKind.Record ? 1 : 8, CancellationToken);

    /// <summary>Renders the available public members in lookup API order.</summary>
    protected string PublicApi()
    {
        LookupContract contract = Lookup.Lookup.Contract;
        string find = $"{MemberReference(Lookup.FunctionName(contract.FindFunctionId))}({ApiKey})";
        string zero = Literal(I32(0));
        RenderedLookupApi api = new RenderedLookupApi(PublicKeyType(Lookup.Lookup.KeyType), $"{find} >= {zero}", find, $"slot >= {zero}");
        SourceWriter writer = new SourceWriter();
        writer.Line(Contains(api));
        if (contract.Values is {} value)
            writer.Line(TryLookup(api, RenderValue(value)));

        if (Lookup.KeyStorage is {} keys)
            writer.Line(Slice(true, RenderSlice(keys)));

        if (Lookup.ValueStorage is {} values)
            writer.Line(Slice(false, RenderSlice(values)));

        if (contract.Enumeration is {} enumeration)
        {
            writer.Line(RenderEnumeration("Keys", enumeration.NextFunctionId, enumeration.KeyFunctionId));
            if (enumeration.ValueFunctionId is {} element)
                writer.Line(RenderEnumeration("Values", enumeration.NextFunctionId, element));
        }

        return writer.ToString();

        string RenderEnumeration(string name, IrFunctionId nextId, IrFunctionId elementId)
        {
            string initial = Literal(I64(-1));
            string next = MemberReference(Lookup.FunctionName(nextId));
            string element = MemberReference(Lookup.FunctionName(elementId));
            return Enumeration(new RenderedEnumeration(name, Type(elementId.ReturnType), initial,
                $"{next}({initial})", $"{next}(position)", $"position >= {Literal(I64(0))}", $"{element}(position)"));
        }

        RenderedLookupValue RenderValue(LookupValues val)
        {
            string expression = IndexAccess(MemberReference(Lookup.DataName(val.DataId)), "slot");

            if (val.FieldId is {} field)
                expression = FieldAccess(expression, field);

            return new RenderedLookupValue(Type(val.Type), expression);
        }

        RenderedLookupValue RenderSlice(IrDataId storage) => new RenderedLookupValue(Type(storage.Type.ElementType!), MemberReference(Lookup.DataName(storage)));
    }

    protected virtual string PublicKeyType(IrType type) => Type(type);
    protected abstract string Contains(RenderedLookupApi api);
    protected abstract string TryLookup(RenderedLookupApi api, RenderedLookupValue value);
    protected abstract string Slice(bool keys, RenderedLookupValue slice);
    protected abstract string Enumeration(RenderedEnumeration enumeration);

    /// <summary>Renders the lookup source.</summary>
    public string Emit()
    {
        CancellationToken.ThrowIfCancellationRequested();
        string source = EmitSource();
        CancellationToken.ThrowIfCancellationRequested();
        return JoinLines([source]);
    }

    /// <summary>Binds a renderer once for a scope, including all recursive operands.</summary>
    /// <param name="function">The function whose expressions are rendered.</param>
    /// <param name="variables">Names for the function's variables; defaults to its prepared names. Backends that inline calls pass the caller's argument names.</param>
    protected Func<IrExpression, string> BindExpressions(PreparedFunction function, IReadOnlyList<string>? variables = null)
    {
        IReadOnlyList<string> names = variables ?? function.VariableNames;
        Func<IrExpression, string>? renderChildren = null;
        string Render(IrExpression expression) => RenderExpression(function, expression, names, renderChildren ??= Render);
        return Render;
    }

    /// <summary>Binds a renderer for whole expressions in statements, which need no parentheses around them.</summary>
    protected Func<IrExpression, string> BindStatementExpressions(PreparedFunction function, IReadOnlyList<string>? variables = null)
    {
        Func<IrExpression, string> render = BindExpressions(function, variables);
        return expression => CStyleOperators.Unwrap(render(expression));
    }

    /// <summary>Renders one node, delegating child expressions to the backend's scoped renderer.</summary>
    protected string RenderExpression(PreparedFunction function, IrExpression expression, IReadOnlyList<string> variables, Func<IrExpression, string> render)
    {
        CancellationToken.ThrowIfCancellationRequested();
        RuntimeHelpers.EnsureSufficientExecutionStack();

        return expression switch
        {
            IrLiteral literal => Literal(literal),
            IrVariableExpression variable => variables[variable.VariableId.Value],
            IrDataExpression data => DataReference(data.DataId),
            IrFieldExpression field => RenderField(field, render),
            IrIndexExpression index => RenderIndex(index, render),
            IrLogicalExpression logical => Logical(logical.Operation, render(logical.Left), render(logical.Right)),
            IrBinaryExpression { Operation: BinaryOperation.Equal or BinaryOperation.NotEqual } binary when binary.Left is IrNullLiteral || binary.Right is IrNullLiteral => NullCheck(render(binary.Left is IrNullLiteral ? binary.Right : binary.Left), binary.Operation == BinaryOperation.Equal),
            IrBinaryExpression binary when binary.Operation.IsComparison() && binary.Left.Type != IrType.String => RenderComparison(binary, render),
            IrFunctionCallExpression call => FunctionCall(function, call, render),
            IrExtensionExpression extension => context.CustomExpression?.Invoke(expression, Arguments(extension.Children, render)) ?? throw new NotSupportedException($"Unsupported expression '{expression.GetType().Name}'."),
            _ => FormatExpression(expression, render)
        };
    }

    /// <summary>Renders a call, allowing backends to inline small functions with scope-aware parameter substitution.</summary>
    protected virtual string FunctionCall(PreparedFunction function, IrFunctionCallExpression call, Func<IrExpression, string> render)
    {
        PreparedCall target = function.Calls[call.FunctionId.Value];
        string[] arguments = Arguments(call.Arguments, render);
        return target.Operation == IrBuiltinOperation.None ? $"{MemberReference(target.Name)}({string.Join(", ", arguments)})" : Builtin(target.Operation, arguments);
    }

    /// <summary>Renders a read of named data storage.</summary>
    protected virtual string DataReference(IrDataId data) => MemberReference(Lookup.DataName(data));

    /// <summary>Renders an element read; backends may inspect the collection to select specialized storage.</summary>
    protected virtual string RenderIndex(IrIndexExpression index, Func<IrExpression, string> render) => IndexAccess(render(index.Collection), render(index.Index));

    /// <summary>Renders a record field read; backends may inspect the receiver to select specialized storage.</summary>
    protected virtual string RenderField(IrFieldExpression field, Func<IrExpression, string> render) => FieldAccess(render(field.Receiver), field.FieldId);

    /// <summary>Renders a non-string comparison.</summary>
    protected virtual string RenderComparison(IrBinaryExpression binary, Func<IrExpression, string> render) => $"({render(binary.Left)} {CStyleOperators.Symbol(binary.Operation)} {render(binary.Right)})";

    /// <summary>Qualifies a member name for the current emitted scope.</summary>
    public virtual string MemberReference(string name) => name;

    protected virtual string Logical(LogicalOperation operation, string left, string right) => $"({left} {CStyleOperators.Symbol(operation)} {right})";

    protected abstract string FormatExpression(IrExpression expression, Func<IrExpression, string> render);
    protected abstract string IndexAccess(string collection, string index);
    protected abstract string FieldAccess(string receiver, IrFieldId field);
    protected abstract string NullCheck(string operand, bool isNull);
    protected abstract string Builtin(IrBuiltinOperation operation, string[] arguments);
    protected abstract string Data(PreparedData data);
    protected abstract string EmitSource();
    protected virtual string Parameter(string name, IrType type) => $"{Type(type)} {name}";

    /// <summary>Declares a local before a function body; languages without declarations keep the empty default.</summary>
    protected virtual string Local(string name, IrType type) => "";

    protected abstract string Function(string name, IrType returnType, string parameters, string body);

    private static string[] Arguments(IReadOnlyList<IrExpression> arguments, Func<IrExpression, string> render)
    {
        string[] result = new string[arguments.Count];

        for (int i = 0; i < result.Length; i++)
            result[i] = render(arguments[i]);

        return result;
    }
}