using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Internal.Analysis.Hashing;

internal static class HashIr
{
    internal static IrI32Literal Constant(int value) => IrFactory.I32(value);

    internal static IrU64Literal Constant(ulong value) => IrFactory.U64(value);

    // Raw construction retains explicit conversions; optimization removes identities before scoring.
    internal static IrExpression Convert(IrExpression value, IrType type) => new IrConversionExpression(type, ConversionKind.Numeric, value);
    internal static IrAssignmentStatement Assign(IrVariableExpression target, IrExpression value) => IrFactory.Assign(target.VariableId, value);

    internal static IrBinaryExpression RotateLeft(IrExpression value, int count) => IrFactory.Or(IrFactory.ShiftLeft(value, Constant(count)), IrFactory.ShiftRight(value, Constant(64 - count)));
    internal static IrBinaryExpression RotateRight(IrExpression value, int count) => IrFactory.Or(IrFactory.ShiftRight(value, Constant(count)), IrFactory.ShiftLeft(value, Constant(64 - count)));
    internal static IrBinaryExpression XorShift(IrExpression value, int count) => IrFactory.Xor(value, IrFactory.ShiftRight(value, Constant(count)));
    internal static IrBinaryExpression MixSquare(IrExpression value) => IrFactory.Add(IrFactory.Or(Constant(1UL), value), IrFactory.Multiply(value, value));

    internal static IrAssignmentStatement AddAssign(IrVariableExpression variable, IrExpression value) => Assign(variable, IrFactory.Add(variable, value));
    internal static IrAssignmentStatement SubtractAssign(IrVariableExpression variable, IrExpression value) => Assign(variable, IrFactory.Subtract(variable, value));
    internal static IrIfStatement IfThen(IrExpression test, IrStatement body) => new IrIfStatement(test, IrFactory.Block(body));
    internal static IrIfStatement IfThenElse(IrExpression test, IrBlock yes, IrStatement no) => new IrIfStatement(test, yes, IrFactory.Block(no));
}