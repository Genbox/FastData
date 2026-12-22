using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Library.Ir.Optimization;

using static IrFactory;

internal static class IrPackedStringScan
{
    internal static IrBlock Rewrite(IrBlock body, IrOptimizationContext context, IrBlockSummaries blocks, Bindings builtins, IrExpressionReducer reducer, Func<IrType, IrVariableExpression> temporary)
    {
        if (context.Encoding != IrTextEncoding.Utf16 || body.Statements is not
            [
                IrAssignmentStatement { Value: IrFunctionCallExpression { Arguments: [IrVariableExpression text] } lengthCall } length,
                ..,
                IrLoopStatement
                {
                    Condition: IrBinaryExpression { Operation: BinaryOperation.LessThan, Left: IrVariableExpression current, Right: IrI32Literal count },
                    Body.Statements:
                    [
                        IrIfStatement
                        {
                            Condition: IrBinaryExpression
                            {
                                Operation: BinaryOperation.Equal,
                                Left: IrIndexExpression { Collection: IrDataExpression data, Index: IrVariableExpression position },
                                Right: IrVariableExpression query
                            },
                            IfTrue.Statements: [IrReturnStatement { Value: IrVariableExpression found }],
                            IfFalse: null
                        } probe,
                        IrAssignmentStatement step
                    ]
                } loop,
                IrReturnStatement { Value: IrI32Literal { Value: -1 } }
            ] || lengthCall.FunctionId != builtins.Length || data.DataId != builtins.Keys || query.VariableId != text.VariableId || current.VariableId != position.VariableId || current.VariableId != found.VariableId || context.GetDataValue(data.DataId) is not IrArrayLiteralBase { Count: >= 2 and <= 64 } keys || count.Value != keys.Count)
            return body;

        // Only leading rejections dominate the new read. The source text must retain its measured value.
        List<IrIfStatement> guards = new List<IrIfStatement>();
        int start = 1;

        while (start < body.Statements.Count - 2 && body.Statements[start] is IrIfStatement
               {
                   IfFalse: null, IfTrue.Statements: [IrReturnStatement { Value: IrI32Literal { Value: -1 } }]
               } guard)
        {
            guards.Add(guard);
            start++;
        }

        IrValueRange allowed = IrRangePropagation.AfterRejections(Read(length.VariableId), guards, reducer);
        if (!allowed.IsConstant || allowed.Min < 1 || allowed.Min > 4)
            return body;

        if (blocks.Get(body).Writes.Contains(text.VariableId.Value))
            return body;

        int width = (int)allowed.Min;
        IrFunctionId? read = width switch
        {
            1 => builtins.ReadU16,
            2 => builtins.ReadU32,
            4 => builtins.ReadU64,
            _ => null
        };

        if (read is not {} readWord || Pack(keys, width) is not {} words)
            return body;

        IrVariableExpression packed = temporary(readWord.ReturnType);
        IrArrayLiteralBase table = width switch
        {
            1 => new IrPackedArrayLiteral<ushort>(Array.ConvertAll(words, static word => (ushort)word)),
            2 => new IrPackedArrayLiteral<uint>(Array.ConvertAll(words, static word => (uint)word)),
            _ => new IrPackedArrayLiteral<ulong>(words)
        };

        IrExpression stored = Index(table, current);
        if (stored.Type != packed.Type)
            stored = Convert(packed.Type, stored);

        IrIfStatement packedProbe = new IrIfStatement(Equal(stored, packed), probe.IfTrue);
        IrStatement[] statements = new IrStatement[body.Statements.Count + 1];
        for (int i = 0; i < start; i++)
            statements[i] = body.Statements[i];

        statements[start] = Assign(packed.VariableId, Call(readWord, text, I32(0)));
        for (int i = start; i < body.Statements.Count - 2; i++)
            statements[i + 1] = body.Statements[i];

        statements[^2] = new IrLoopStatement(loop.Condition, Block(packedProbe, step));
        statements[^1] = body.Statements[^1];
        return new IrBlock(statements);
    }

    private static ulong[]? Pack(IrArrayLiteralBase keys, int width)
    {
        ulong[] words = new ulong[keys.Count];

        for (int i = 0; i < words.Length; i++)
        {
            if (keys.ElementAt(i) is not IrStringLiteral text || text.Value.Length != width)
                return null;

            for (int unit = 0; unit < width; unit++)
                words[i] |= (ulong)text.Value[unit] << (16 * unit);
        }

        return words;
    }

    internal readonly record struct Bindings(IrFunctionId Find, IrDataId Keys, IrFunctionId Length, IrFunctionId ReadU16, IrFunctionId ReadU32, IrFunctionId ReadU64);
}