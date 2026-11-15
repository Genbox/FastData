using System.Globalization;
using System.Text;
using System.Text.Json;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Library.Ir.Tests;

internal static class IrOptimizerSnapshotFormatter
{
    internal static string Format(IrExpression expression) => new Writer().Value(expression);
    internal static string Format(IrFunction function) => new Writer(function: function).Function();

    internal static string Format(IrProgram program)
    {
        List<string> declarations = new List<string>();

        for (int i = 0; i < program.Data.Count; i++)
        {
            IrData data = program.Data[i];
            declarations.Add($"data {data.Name}#{i}: {data.Type} = {new Writer(program).Value(data.Value)};");
        }

        for (int i = 0; i < program.Callables.Count; i++)
        {
            declarations.Add(program.Callables[i] switch
            {
                IrExternalFunction external => $"extern #{i} {external.Symbol}({string.Join(", ", external.Signature.Parameters)}) -> {external.Signature.ReturnType};",
                IrFunction function => $"#{i} {new Writer(program, function).Function()}",
                _ => throw new InvalidOperationException("Unsupported callable.")
            });
        }

        return string.Join("\n\n", declarations);
    }

    private sealed class Writer(IrProgram? program = null, IrFunction? function = null)
    {
        internal string Value(IrExpression expression) => expression switch
        {
            IrBoolLiteral literal => literal.Value ? "true" : "false",
            IrNullLiteral literal => $"null:{literal.Type}",
            IrStringLiteral literal => $"{JsonSerializer.Serialize(literal.Value)}:String",
            IrCharLiteral literal => $"U+{literal.Value:X4}:{literal.Type}",
            IrF32Literal literal => $"{literal.Value.ToString("R", CultureInfo.InvariantCulture)}:F32 [0x{literal.Bits:X8}]",
            IrF64Literal literal => $"{literal.Value.ToString("R", CultureInfo.InvariantCulture)}:F64 [0x{literal.Bits:X16}]",
            IrArrayLiteralBase array => $"[{string.Join(", ", Enumerable.Range(0, array.Count).Select(i => Value(array.ElementAt(i))))}]:{array.Type}",
            IrRecordLiteral record => $"{record.Type} {{ {string.Join(", ", record.Fields.Select((value, i) => $"field{i} = {Value(value)}"))} }}",
            IrLiteral literal => $"{Integer(literal)}:{literal.Type}",
            IrVariableExpression variable => function == null ? $"v{variable.VariableId.Value}:{variable.Type}" : Variable(variable.VariableId),
            IrDataExpression data => program == null ? $"data#{data.DataId.Value}:{data.Type}" : $"{program.Resolve(data.DataId).Name}#{data.DataId.Value}",
            IrBinaryExpression binary => $"({Value(binary.Left)} {Symbol(binary.Operation)} {Value(binary.Right)})",
            IrLogicalExpression logical => $"({Value(logical.Left)} {(logical.Operation == LogicalOperation.AndAlso ? "&&" : "||")} {Value(logical.Right)})",
            IrConversionExpression conversion => $"{conversion.Conversion}<{conversion.Type}>({Value(conversion.Operand)})",
            IrFunctionCallExpression call => $"{Callable(call.FunctionId)}({string.Join(", ", call.Arguments.Select(Value))}):{call.Type}",
            IrIndexExpression index => $"{Value(index.Collection)}[{Value(index.Index)}]",
            IrFieldExpression field => $"{Value(field.Receiver)}.{(program == null ? "field" + field.FieldId.Value : program.Resolve(field.FieldId).Name)}",
            IrExtensionExpression extension => $"{extension.GetType().Name}({string.Join(", ", extension.Children.Select(Value))}):{extension.Type}",
            _ => throw new InvalidOperationException("Unsupported expression: " + expression.GetType().Name)
        };

        internal string Function()
        {
            IrFunction source = function!;
            StringBuilder text = new StringBuilder();
            text.Append(CultureInfo.InvariantCulture, $"fn {source.Name}({string.Join(", ", source.Parameters.Select((parameter, i) => $"{parameter.Name}#{i}: {parameter.Type}"))}) -> {source.ReturnType} {{\n");

            for (int i = 0; i < source.Locals.Count; i++)
            {
                IrVariable local = source.Locals[i];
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
            foreach (IrStatement statement in block.Statements)
            {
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

        private static void Line(StringBuilder text, int indent, string line) => text.Append(' ', indent * 4).Append(line).Append('\n');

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