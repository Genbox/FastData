using System.Runtime.CompilerServices;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Library.Ir.Optimization;

// Children are already interned, so keys compare them by identity rather than expanding a DAG.
internal sealed class IrExpressionComparer : IEqualityComparer<IrExpression>
{
    internal static IrExpressionComparer Instance { get; } = new IrExpressionComparer();

    public bool Equals(IrExpression? x, IrExpression? y)
    {
        if (ReferenceEquals(x, y))
            return true;

        if (x == null || y == null || x.Type != y.Type)
            return false;

        return (x, y) switch
        {
            (IrLiteral a, IrLiteral b) => a.Equals(b),
            (IrVariableExpression a, IrVariableExpression b) => a.VariableId == b.VariableId,
            (IrDataExpression a, IrDataExpression b) => a.DataId == b.DataId,
            (IrBinaryExpression a, IrBinaryExpression b) => a.Operation == b.Operation && ReferenceEquals(a.Left, b.Left) && ReferenceEquals(a.Right, b.Right),
            (IrLogicalExpression a, IrLogicalExpression b) => a.Operation == b.Operation && ReferenceEquals(a.Left, b.Left) && ReferenceEquals(a.Right, b.Right),
            (IrConversionExpression a, IrConversionExpression b) => a.Conversion == b.Conversion && ReferenceEquals(a.Operand, b.Operand),
            (IrIndexExpression a, IrIndexExpression b) => ReferenceEquals(a.Collection, b.Collection) && ReferenceEquals(a.Index, b.Index),
            (IrFieldExpression a, IrFieldExpression b) => a.FieldId == b.FieldId && ReferenceEquals(a.Receiver, b.Receiver),
            (IrFunctionCallExpression a, IrFunctionCallExpression b) => a.FunctionId == b.FunctionId && ArgumentsEqual(a.Arguments, b.Arguments),
            _ => false
        };
    }

    public int GetHashCode(IrExpression obj)
    {
        HashCode hash = new HashCode();
        hash.Add(obj.GetType());
        hash.Add(obj.Type);

        switch (obj)
        {
            case IrLiteral literal:
                hash.Add(literal);
                break;
            case IrVariableExpression variable:
                hash.Add(variable.VariableId);
                break;
            case IrDataExpression data:
                hash.Add(data.DataId);
                break;
            case IrBinaryExpression binary:
                hash.Add(binary.Operation);
                hash.Add(binary.Left);
                hash.Add(binary.Right);
                break;
            case IrLogicalExpression logical:
                hash.Add(logical.Operation);
                hash.Add(logical.Left);
                hash.Add(logical.Right);
                break;
            case IrConversionExpression conversion:
                hash.Add(conversion.Conversion);
                hash.Add(conversion.Operand);
                break;
            case IrIndexExpression index:
                hash.Add(index.Collection);
                hash.Add(index.Index);
                break;
            case IrFieldExpression field:
                hash.Add(field.FieldId);
                hash.Add(field.Receiver);
                break;
            case IrFunctionCallExpression call:
                hash.Add(call.FunctionId);

                foreach (IrExpression argument in call.Arguments)
                    hash.Add(argument);

                break;
            default:
                hash.Add(RuntimeHelpers.GetHashCode(obj));
                break;
        }

        return hash.ToHashCode();
    }

    private static bool ArgumentsEqual(IReadOnlyList<IrExpression> a, IReadOnlyList<IrExpression> b)
    {
        if (a.Count != b.Count)
            return false;

        for (int i = 0; i < a.Count; i++)
        {
            if (!ReferenceEquals(a[i], b[i]))
                return false;
        }

        return true;
    }
}