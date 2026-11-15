using Genbox.FastData.Generator.Building;
using Genbox.FastData.Generator.Helpers;
using Genbox.FastData.Generator.Operations;
using Genbox.FastData.Generators;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Interop;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Generator.Lowering;

/// <summary>Rebinds standalone hash IR to the lookup program's symbols and encoded-text input.</summary>
internal sealed class HashProgramImporter(FastDataProgramBuilder builder)
{
    private IrDataId[] _data = [];
    private IrVariableId[] _variables = [];

    internal IrFunctionId Import(HashProgram program, bool reduceIntegers)
    {
        IrFunction source = program.Function;
        IrFunctionBuilder function = builder.Program.Function("Hash", source.ReturnType);
        _variables = new IrVariableId[source.VariableCount];

        for (int i = 0; i < source.Parameters.Count; i++)
        {
            IrVariable parameter = source.Parameters[i];
            _variables[i] = function.Parameter(parameter.Name, parameter.Type == IrType.ArrayOf(IrType.U8) ? IrType.String : parameter.Type);
        }

        for (int i = 0; i < source.Locals.Count; i++)
            _variables[source.Parameters.Count + i] = function.Local(source.Locals[i].Name, source.Locals[i].Type);

        _data = new IrDataId[program.Data.Count];

        for (int i = 0; i < _data.Length; i++)
        {
            IrData data = program.Data[i];
            IrLiteral value = data.Value;

            if (reduceIntegers && value is IrPackedArrayLiteral<int> integers)
            {
                Array reduced = CapturedArrayStorage.Reduce(integers.AsSpan().ToArray());
                value = IrClrConverter.FromValue(reduced, IrClrConverter.FromClrType(reduced.GetType()), builder.Program.Text.Encoding);
            }

            _data[i] = builder.Program.AddData(data.Name, value);
        }

        function.Define(Block(source.Body));
        return function.Id;
    }

    private IrBlock Block(IrBlock body) => new IrBlock(body.Statements.Select(Statement).ToArray());

    private IrStatement Statement(IrStatement statement) => statement switch
    {
        IrAssignmentStatement assignment => Assign(_variables[assignment.VariableId.Value], Value(assignment.Value)),
        IrReturnStatement result => Return(Value(result.Value)),
        IrIfStatement branch => new IrIfStatement(Value(branch.Condition), Block(branch.IfTrue), branch.IfFalse == null ? null : Block(branch.IfFalse)),
        IrLoopStatement loop => new IrLoopStatement(Value(loop.Condition), Block(loop.Body)),
        IrBreakStatement or IrContinueStatement => statement,
        _ => throw new NotSupportedException($"Unsupported hash statement {statement.GetType().Name}.")
    };

    private IrExpression Value(IrExpression expression) => expression switch
    {
        IrLiteral literal => literal,
        IrVariableExpression variable => Read(_variables[variable.VariableId.Value]),
        IrDataExpression data => Read(_data[data.DataId.Value]),
        IrBinaryExpression binary => BinaryValue(binary),
        IrLogicalExpression logical => new IrLogicalExpression(logical.Operation, Value(logical.Left), Value(logical.Right)),
        IrConversionExpression conversion => Convert(conversion.Type, Value(conversion.Operand)),
        IrIndexExpression index => IndexValue(index),
        IrFunctionCallExpression call => builder.Builtins.Call(HashRead.FromId(call.FunctionId).Function switch
        {
            GeneratorFunction.ReadU8 => IrBuiltinOperation.ReadU8,
            GeneratorFunction.ReadU16 => IrBuiltinOperation.ReadU16LittleEndian,
            GeneratorFunction.ReadU32 => IrBuiltinOperation.ReadU32LittleEndian,
            GeneratorFunction.ReadU64 => IrBuiltinOperation.ReadU64LittleEndian,
            _ => throw new NotSupportedException("Unknown hash read.")
        }, call.Arguments.Select(Value).ToArray()),
        _ => throw new NotSupportedException($"Unsupported hash expression {expression.GetType().Name}.")
    };

    private IrExpression BinaryValue(IrBinaryExpression binary)
    {
        IrExpression left = Value(binary.Left);
        IrExpression right = Value(binary.Right);

        // Retain the established wrapping offset arithmetic in generated lookups.
        if (left.Type.IsSignedIntegral && binary.Operation is BinaryOperation.Add or BinaryOperation.Subtract or BinaryOperation.Multiply)
        {
            IrType unsigned = IrType.UnsignedOf(left.Type);
            return Convert(left.Type, Binary(binary.Operation, Convert(unsigned, left), Convert(unsigned, right)));
        }

        return Binary(binary.Operation, left, right);
    }

    private IrExpression IndexValue(IrIndexExpression index)
    {
        IrExpression collection = Value(index.Collection);
        IrExpression position = Value(index.Index);
        return collection.Type == IrType.String
            ? Convert(IrType.U8, builder.Builtins.Call(IrBuiltinOperation.ReadU8, collection, position))
            : Convert(index.Type, Index(collection, position));
    }
}