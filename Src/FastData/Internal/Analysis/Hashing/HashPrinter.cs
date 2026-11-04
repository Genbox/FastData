using System.Globalization;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Misc;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Internal.Analysis.Hashing;

internal static class HashPrinter
{
    internal static string Print(Mixer mixer) => Value(mixer(Variable(0), Variable(1)), null);
    internal static string Print(Avalanche avalanche) => Value(avalanche(Variable(0)), null);
    internal static string Print(HashProgram program) => Block(program.Function.Body, program.Function);
    private static IrVariableExpression Variable(int id) => new IrVariableExpression(new IrVariableId(id, IrType.U64));

    private static string Block(IrBlock block, IrFunction function) => string.Join("; ", block.Statements.Select(statement => statement switch
    {
        IrAssignmentStatement assignment => $"{function.GetVariable(assignment.VariableId).Name} = {Value(assignment.Value, function)}",
        IrReturnStatement result => $"return {Value(result.Value, function)}",
        IrLoopStatement loop => $"while ({Value(loop.Condition, function)}) {{ {Block(loop.Body, function)} }}",
        IrIfStatement branch => $"if ({Value(branch.Condition, function)}) {{ {Block(branch.IfTrue, function)} }}" + (branch.IfFalse == null ? "" : $" else {{ {Block(branch.IfFalse, function)} }}"),
        _ => throw new NotSupportedException(statement.GetType().Name)
    }));

    private static string Value(IrExpression expression, IrFunction? function) => expression switch
    {
        IrVariableExpression variable => function?.GetVariable(variable.VariableId).Name ?? (variable.VariableId.Value == 0 ? "hash" : "read"),
        IrU64Literal literal => literal.Value.ToString(CultureInfo.InvariantCulture),
        IrI32Literal literal => literal.Value.ToString(CultureInfo.InvariantCulture),
        IrU32Literal literal => literal.Value.ToString(CultureInfo.InvariantCulture),
        IrBinaryExpression binary => $"({Value(binary.Left, function)} {binary.Operation} {Value(binary.Right, function)})",
        IrConversionExpression conversion => $"({conversion.Type}){Value(conversion.Operand, function)}",
        IrFunctionCallExpression call => $"{HashRead.FromId(call.FunctionId).Name}({string.Join(", ", call.Arguments.Select(argument => Value(argument, function)))})",
        IrIndexExpression index => $"{Value(index.Collection, function)}[{Value(index.Index, function)}]",
        IrDataExpression data => $"data{data.DataId.Value}",
        _ => throw new NotSupportedException(expression.GetType().Name)
    };
}