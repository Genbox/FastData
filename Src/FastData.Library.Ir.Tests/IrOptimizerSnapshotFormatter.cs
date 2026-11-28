using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Library.Ir.Tests;

internal static class IrOptimizerSnapshotFormatter
{
    internal static string Format(IrExpression expression) => Limited(() => new Writer().Value(expression));
    internal static string Format(IrFunction function) => Limited(() => new Writer(function: function).Function());

    internal static string Format(IrProgram program) => Limited(() => Program(program));

    private static string Program(IrProgram program)
    {
        Budget budget = new Budget();
        List<string> declarations = new List<string>();
        int length = 0;

        for (int i = 0; i < program.Records.Count; i++)
        {
            budget.Step();
            IrRecord record = program.Records[i];
            Add($"record #{i} {record.Name} {{ {string.Join(", ", record.Fields.Select(field => field.Type + " " + field.Name))} }};");
        }

        for (int i = 0; i < program.Data.Count; i++)
        {
            IrData data = program.Data[i];
            budget.Step();
            Add($"data {data.Name}#{i}: {data.Type} = {new Writer(program, budget: budget).Value(data.Value)};");
        }

        for (int i = 0; i < program.Callables.Count; i++)
        {
            budget.Step();
            Add(program.Callables[i] switch
            {
                IrExternalFunction external => $"extern #{i} {external.Symbol}({string.Join(", ", external.Signature.Parameters)}) -> {external.Signature.ReturnType};",
                IrFunction function => $"#{i} {new Writer(program, function, budget).Function()}",
                _ => throw new InvalidOperationException("Unsupported callable.")
            });
        }

        return string.Join("\n\n", declarations);

        void Add(string declaration)
        {
            length += declaration.Length + 2;
            Budget.CheckLength(length);
            declarations.Add(declaration);
        }
    }

    internal static string Format(IrFunction function, IrProgram? program)
        => program == null ? Format(function) : Format(program) + "\nCompared function:\n" + Format(function);

    private static string Quote(string value)
    {
        if (!value.Any(char.IsSurrogate))
            return JsonSerializer.Serialize(value);

        StringBuilder result = new StringBuilder("\"");
        foreach (char unit in value)
        {
            if (char.IsSurrogate(unit))
                result.Append("\\u").Append(((int)unit).ToString("X4", CultureInfo.InvariantCulture));
            else
            {
                string encoded = JsonSerializer.Serialize(unit.ToString());
                result.Append(encoded, 1, encoded.Length - 2);
            }
        }
        return result.Append('"').ToString();
    }

    private static string Limited(Func<string> format)
    {
        try { return format(); }
        catch (Exception exception) when (exception is SnapshotLimitException or InsufficientExecutionStackException)
        {
            return "<IR snapshot omitted: diagnostic traversal/size limit exceeded; verification input is unchanged>";
        }
    }

    // Diagnostic limits never restrict symbolic inputs or solver obligations.
    private sealed class Budget
    {
        private int _steps;
        internal void Step()
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (++_steps > 4096)
                throw new SnapshotLimitException();
        }
        internal static void CheckLength(int length)
        {
            if (length > 65_536)
                throw new SnapshotLimitException();
        }
    }

    [SuppressMessage("Major Code Smell", "S3871", Justification = "Only the snapshot formatter catches this signal to truncate a diagnostic.")]
    private sealed class SnapshotLimitException : Exception;

    private sealed class Writer(IrProgram? program = null, IrFunction? function = null, Budget? budget = null)
    {
        private readonly Budget _budget = budget ?? new Budget();

        internal string Value(IrExpression expression)
        {
            _budget.Step();
            if (expression is IrStringLiteral text)
                Budget.CheckLength(text.Value.Length * 6L > 65_536 ? 65_537 : text.Value.Length * 6);

            string result = ValueCore(expression);
            Budget.CheckLength(result.Length);
            return result;
        }

        private string ValueCore(IrExpression expression) => expression switch
        {
            IrBoolLiteral literal => literal.Value ? "true" : "false",
            IrNullLiteral literal => $"null:{literal.Type}",
            IrStringLiteral literal => $"{Quote(literal.Value)}:String",
            IrCharLiteral literal => $"U+{literal.Value:X4}:{literal.Type}",
            IrF32Literal literal => $"{literal.Value.ToString("R", CultureInfo.InvariantCulture)}:F32 [0x{literal.Bits:X8}]",
            IrF64Literal literal => $"{literal.Value.ToString("R", CultureInfo.InvariantCulture)}:F64 [0x{literal.Bits:X16}]",
            IrArrayLiteralBase array => $"[{Join(Enumerable.Range(0, array.Count).Select(i => Value(array.ElementAt(i))))}]:{array.Type}",
            IrRecordLiteral record => $"{record.Type} {{ {Join(record.Fields.Select((value, i) => $"field{i} = {Value(value)}"))} }}",
            IrLiteral literal => $"{Integer(literal)}:{literal.Type}",
            IrVariableExpression variable => function == null ? $"v{variable.VariableId.Value}:{variable.Type}" : Variable(variable.VariableId),
            IrDataExpression data => program == null ? $"data#{data.DataId.Value}:{data.Type}" : $"{program.Resolve(data.DataId).Name}#{data.DataId.Value}",
            IrBinaryExpression binary => $"({Value(binary.Left)} {Symbol(binary.Operation)} {Value(binary.Right)})",
            IrLogicalExpression logical => $"({Value(logical.Left)} {(logical.Operation == LogicalOperation.AndAlso ? "&&" : "||")} {Value(logical.Right)})",
            IrConversionExpression conversion => $"{conversion.Conversion}<{conversion.Type}>({Value(conversion.Operand)})",
            IrFunctionCallExpression call => $"{Callable(call.FunctionId)}({Join(call.Arguments.Select(Value))}):{call.Type}",
            IrIndexExpression index => $"{Value(index.Collection)}[{Value(index.Index)}]",
            IrFieldExpression field => $"{Value(field.Receiver)}.{(program == null ? "field" + field.FieldId.Value : program.Resolve(field.FieldId).Name)}",
            IrExtensionExpression extension => $"{extension.GetType().Name}({Join(extension.Children.Select(Value))}):{extension.Type}",
            _ => throw new InvalidOperationException("Unsupported expression: " + expression.GetType().Name)
        };

        internal string Function()
        {
            _budget.Step();
            IrFunction source = function!;
            StringBuilder text = new StringBuilder();
            Budget.CheckLength(source.Name.Length);
            text.Append(CultureInfo.InvariantCulture, $"fn {source.Name}({Join(source.Parameters.Select((parameter, i) => Parameter(parameter, i)))}) -> {source.ReturnType} {{\n");
            Budget.CheckLength(text.Length);

            for (int i = 0; i < source.Locals.Count; i++)
            {
                IrVariable local = source.Locals[i];
                Budget.CheckLength(local.Name.Length);
                Line(text, 1, $"var {local.Name}#{source.Parameters.Count + i}: {local.Type};");
            }

            Statements(text, source.Body, 1);
            text.Append('}');
            return text.ToString();
        }

        private string Variable(IrVariableId id) => $"{function!.GetVariable(id).Name}#{id.Value}";

        private string Callable(IrFunctionId id) => program?.ResolveCallable(id) switch
        {
            IrFunction defined => $"{defined.Name}#{id.Value}",
            IrExternalFunction external => $"{external.Symbol}#{id.Value}",
            _ => $"call#{id.Value}"
        };

        private void Statements(StringBuilder text, IrBlock block, int indent)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            foreach (IrStatement statement in block.Statements)
            {
                _budget.Step();
                switch (statement)
                {
                    case IrAssignmentStatement assignment:
                        Line(text, indent, $"{Variable(assignment.VariableId)} = {Value(assignment.Value)};");
                        break;
                    case IrReturnStatement result:
                        Line(text, indent, $"return {Value(result.Value)};");
                        break;
                    case IrBreakStatement:
                        Line(text, indent, "break;");
                        break;
                    case IrContinueStatement:
                        Line(text, indent, "continue;");
                        break;
                    case IrIfStatement branch:
                        Line(text, indent, $"if ({Value(branch.Condition)}) {{");
                        Statements(text, branch.IfTrue, indent + 1);

                        if (branch.IfFalse != null)
                        {
                            Line(text, indent, "} else {");
                            Statements(text, branch.IfFalse, indent + 1);
                        }

                        Line(text, indent, "}");
                        break;
                    case IrLoopStatement loop:
                        Line(text, indent, $"while ({Value(loop.Condition)}) {{");
                        Statements(text, loop.Body, indent + 1);
                        Line(text, indent, "}");
                        break;
                    default:
                        throw new InvalidOperationException("Unsupported statement: " + statement.GetType().Name);
                }
            }
        }

        private string Parameter(IrVariable parameter, int index)
        {
            _budget.Step();
            Budget.CheckLength(parameter.Name.Length);
            return $"{parameter.Name}#{index}: {parameter.Type}";
        }

        private static string Join(IEnumerable<string> values)
        {
            StringBuilder text = new StringBuilder();
            foreach (string value in values)
            {
                int separator = text.Length == 0 ? 0 : 2;
                Budget.CheckLength(text.Length + separator + value.Length);
                if (separator != 0)
                    text.Append(", ");

                text.Append(value);
            }
            return text.ToString();
        }

        private void Line(StringBuilder text, int indent, string line)
        {
            _budget.Step();
            Budget.CheckLength(text.Length + (indent * 4) + line.Length + 1);
            text.Append(' ', indent * 4).Append(line).Append('\n');
        }

        private static string Integer(IrLiteral literal) => literal switch
        {
            IrI8Literal value => value.Value.ToString(CultureInfo.InvariantCulture),
            IrU8Literal value => value.Value.ToString(CultureInfo.InvariantCulture),
            IrI16Literal value => value.Value.ToString(CultureInfo.InvariantCulture),
            IrU16Literal value => value.Value.ToString(CultureInfo.InvariantCulture),
            IrI32Literal value => value.Value.ToString(CultureInfo.InvariantCulture),
            IrU32Literal value => value.Value.ToString(CultureInfo.InvariantCulture),
            IrI64Literal value => value.Value.ToString(CultureInfo.InvariantCulture),
            IrU64Literal value => value.Value.ToString(CultureInfo.InvariantCulture),
            _ => throw new InvalidOperationException("Unsupported literal: " + literal.GetType().Name)
        };

        private static string Symbol(BinaryOperation operation) => operation switch
        {
            BinaryOperation.Add => "+", BinaryOperation.Subtract => "-", BinaryOperation.Multiply => "*",
            BinaryOperation.Divide => "/", BinaryOperation.Modulo => "%", BinaryOperation.And => "&",
            BinaryOperation.Or => "|", BinaryOperation.ExclusiveOr => "^", BinaryOperation.ShiftLeft => "<<",
            BinaryOperation.ShiftRight => ">>", BinaryOperation.Equal => "==", BinaryOperation.NotEqual => "!=",
            BinaryOperation.LessThan => "<", BinaryOperation.LessThanOrEqual => "<=",
            BinaryOperation.GreaterThan => ">", BinaryOperation.GreaterThanOrEqual => ">=",
            _ => throw new InvalidOperationException("Unsupported operation: " + operation)
        };
    }
}