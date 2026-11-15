using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Generators.StringHash.Framework;

/// <summary>Compiles the integral hash subset of IR without constructing expression trees.</summary>
internal sealed class HashCompiler
{
    private readonly IrFunction _function;
    private readonly ILGenerator _il;
    private readonly LocalBuilder[] _locals;
    private readonly Stack<(Label Test, Label Done)> _loops = new Stack<(Label Test, Label Done)>();

    private HashCompiler(ILGenerator il, IrFunction function)
    {
        _il = il;
        _function = function;
        _locals = function.Locals.Select(local => il.DeclareLocal(ClrType(local.Type))).ToArray();
    }

    internal static T Compile<T>(HashProgram program) where T : Delegate
    {
        IrFunction function = program.Function;
        Type[] parameters = new Type[function.Parameters.Count + 1];
        parameters[0] = typeof(object[]);

        for (int i = 0; i < function.Parameters.Count; i++)
            parameters[i + 1] = ClrType(function.Parameters[i].Type);

        DynamicMethod method = new DynamicMethod("FastDataHash", ClrType(function.ReturnType), parameters, true);
        new HashCompiler(method.GetILGenerator(), function).Block(function.Body);
        object[] data = program.Data.Select(item => item.Value switch
        {
            IrPackedArrayLiteral<int> values => (object)values.Values,
            _ => throw new NotSupportedException("Unsupported hash data.")
        }).ToArray();

        return (T)method.CreateDelegate(typeof(T), data);
    }

    private static Type ClrType(IrType type)
    {
        if (type == IrType.ArrayOf(IrType.U8))
            return typeof(byte[]);

        if (type == IrType.ArrayOf(IrType.I32))
            return typeof(int[]);

        if (type == IrType.U64)
            return typeof(ulong);

        if (type == IrType.U32)
            return typeof(uint);

        if (type == IrType.U16)
            return typeof(ushort);

        if (type == IrType.U8)
            return typeof(byte);

        if (type == IrType.I32)
            return typeof(int);

        if (type == IrType.Bool)
            return typeof(bool);

        throw new NotSupportedException($"Unsupported hash type: {type}.");
    }

    private void Block(IrBlock block)
    {
        foreach (IrStatement statement in block.Statements)
        {
            switch (statement)
            {
                case IrAssignmentStatement assignment:
                    Value(assignment.Value);
                    Store(assignment.VariableId);
                    break;
                case IrReturnStatement result:
                    Value(result.Value);
                    _il.Emit(OpCodes.Ret);
                    break;
                case IrIfStatement branch:
                    Label otherwise = _il.DefineLabel();
                    Label done = _il.DefineLabel();
                    Value(branch.Condition);
                    _il.Emit(OpCodes.Brfalse, otherwise);
                    Block(branch.IfTrue);
                    _il.Emit(OpCodes.Br, done);
                    _il.MarkLabel(otherwise);
                    if (branch.IfFalse != null)
                        Block(branch.IfFalse);

                    _il.MarkLabel(done);
                    break;
                case IrLoopStatement loop:
                    Label test = _il.DefineLabel();
                    Label body = _il.DefineLabel();
                    Label loopDone = _il.DefineLabel();
                    _loops.Push((test, loopDone));
                    _il.Emit(OpCodes.Br, test);
                    _il.MarkLabel(body);
                    Block(loop.Body);
                    _il.MarkLabel(test);
                    Value(loop.Condition);
                    _il.Emit(OpCodes.Brtrue, body);
                    _il.MarkLabel(loopDone);
                    _loops.Pop();
                    break;
                case IrBreakStatement:
                    _il.Emit(OpCodes.Br, _loops.Peek().Done);
                    break;
                case IrContinueStatement:
                    _il.Emit(OpCodes.Br, _loops.Peek().Test);
                    break;
                default:
                    throw new NotSupportedException($"Unsupported hash statement: {statement.GetType().Name}.");
            }
        }
    }

    private void Load(IrVariableId id)
    {
        if (id.Value < _function.Parameters.Count)
            _il.Emit(OpCodes.Ldarg, (short)(id.Value + 1));
        else
            _il.Emit(OpCodes.Ldloc, _locals[id.Value - _function.Parameters.Count]);
    }

    private void Store(IrVariableId id)
    {
        if (id.Value < _function.Parameters.Count)
            _il.Emit(OpCodes.Starg, (short)(id.Value + 1));
        else
            _il.Emit(OpCodes.Stloc, _locals[id.Value - _function.Parameters.Count]);
    }

    private void Value(IrExpression expression)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();

        switch (expression)
        {
            case IrVariableExpression variable:
                Load(variable.VariableId);
                break;
            case IrU64Literal literal:
                _il.Emit(OpCodes.Ldc_I8, unchecked((long)literal.Value));
                break;
            case IrI32Literal literal:
                _il.Emit(OpCodes.Ldc_I4, literal.Value);
                break;
            case IrU32Literal literal:
                _il.Emit(OpCodes.Ldc_I4, unchecked((int)literal.Value));
                break;
            case IrBoolLiteral literal:
                _il.Emit(literal.Value ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0);
                break;
            case IrDataExpression data:
                _il.Emit(OpCodes.Ldarg_0);
                _il.Emit(OpCodes.Ldc_I4, data.DataId.Value);
                _il.Emit(OpCodes.Ldelem_Ref);
                _il.Emit(OpCodes.Castclass, ClrType(data.Type));
                break;
            case IrIndexExpression index:
                Value(index.Collection);
                Value(index.Index);
                _il.Emit(index.Type == IrType.U8 ? OpCodes.Ldelem_U1 : OpCodes.Ldelem_I4);
                break;
            case IrConversionExpression conversion:
                Value(conversion.Operand);
                if (conversion.Type == conversion.Operand.Type)
                    break;

                if (conversion.Type == IrType.U64)
                    _il.Emit(conversion.Operand.Type.IsUnsignedIntegral ? OpCodes.Conv_U8 : OpCodes.Conv_I8);
                else if (conversion.Type == IrType.I32)
                    _il.Emit(OpCodes.Conv_I4);
                else if (conversion.Type == IrType.U32)
                    _il.Emit(OpCodes.Conv_U4);
                else if (conversion.Type == IrType.U16)
                    _il.Emit(OpCodes.Conv_U2);
                else if (conversion.Type == IrType.U8)
                    _il.Emit(OpCodes.Conv_U1);
                else
                    throw new NotSupportedException("Unsupported hash conversion.");

                break;
            case IrFunctionCallExpression call:
                foreach (IrExpression argument in call.Arguments)
                    Value(argument);

                _il.Emit(OpCodes.Call, HashRead.FromId(call.FunctionId).Method);
                break;
            case IrLogicalExpression logical:
                Label logicalDone = _il.DefineLabel();
                Value(logical.Left);
                _il.Emit(OpCodes.Dup);
                _il.Emit(logical.Operation == LogicalOperation.AndAlso ? OpCodes.Brfalse : OpCodes.Brtrue, logicalDone);
                _il.Emit(OpCodes.Pop);
                Value(logical.Right);
                _il.MarkLabel(logicalDone);
                break;
            case IrBinaryExpression binary:
                Value(binary.Left);
                Value(binary.Right);
                bool unsigned = binary.Left.Type.IsUnsignedIntegral;
                _il.Emit(binary.Operation switch
                {
                    BinaryOperation.Add => OpCodes.Add,
                    BinaryOperation.Subtract => OpCodes.Sub,
                    BinaryOperation.Multiply => OpCodes.Mul,
                    BinaryOperation.And => OpCodes.And,
                    BinaryOperation.Or => OpCodes.Or,
                    BinaryOperation.ExclusiveOr => OpCodes.Xor,
                    BinaryOperation.ShiftLeft => OpCodes.Shl,
                    BinaryOperation.ShiftRight => unsigned ? OpCodes.Shr_Un : OpCodes.Shr,
                    BinaryOperation.Equal or BinaryOperation.NotEqual => OpCodes.Ceq,
                    BinaryOperation.LessThan or BinaryOperation.GreaterThanOrEqual => unsigned ? OpCodes.Clt_Un : OpCodes.Clt,
                    BinaryOperation.GreaterThan or BinaryOperation.LessThanOrEqual => unsigned ? OpCodes.Cgt_Un : OpCodes.Cgt,
                    _ => throw new NotSupportedException($"Unsupported hash operation: {binary.Operation}.")
                });

                // IL computes narrow integers as int32, so truncate to the IR result type.
                if (binary.Operation is BinaryOperation.Add or BinaryOperation.Subtract or BinaryOperation.Multiply or BinaryOperation.ShiftLeft)
                {
                    if (binary.Type == IrType.U8)
                        _il.Emit(OpCodes.Conv_U1);
                    else if (binary.Type == IrType.U16)
                        _il.Emit(OpCodes.Conv_U2);
                }

                if (binary.Operation is BinaryOperation.NotEqual or BinaryOperation.GreaterThanOrEqual or BinaryOperation.LessThanOrEqual)
                {
                    _il.Emit(OpCodes.Ldc_I4_0);
                    _il.Emit(OpCodes.Ceq);
                }

                break;
            default:
                throw new NotSupportedException($"Unsupported hash value: {expression.GetType().Name}.");
        }
    }
}