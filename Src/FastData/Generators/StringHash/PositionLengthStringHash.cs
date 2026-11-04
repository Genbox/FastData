using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.EarlyExits.Exits;
using Genbox.FastData.Generators.Helpers;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Internal.Analysis.Hashing;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generators.StringHash;

using static HashIr;
using static IrFactory;

internal sealed record PositionLengthStringHash : IStringHash
{
    private readonly bool _ignoreCase;
    private readonly int _minUnitLength;
    private readonly int _readSize;

    internal PositionLengthStringHash(int[] positions, bool includeLength, int minUnitLength, int readSize, bool ignoreCase)
    {
        Positions = positions;
        IncludeLength = includeLength;
        _minUnitLength = minUnitLength;
        _readSize = readSize;
        _ignoreCase = ignoreCase;
    }

    internal int[] Positions { get; }
    internal bool IncludeLength { get; }
    public string Name => "Position/length";

    public IEnumerable<IEarlyExit> GetMandatoryExits() => _minUnitLength > 0 ? [new LengthLessThanEarlyExit(_minUnitLength)] : [];

    public HashProgram GetProgram()
    {
        HashBuildContext context = HashBuildContext.ForStringHash();
        IrVariableExpression value = context.Parameter(0);
        IrVariableExpression length = context.Parameter(1);
        IrVariableExpression hash = context.Variable(IrType.U64, "hash");

        List<IrStatement> statements =
        [
            Assign(hash, IncludeLength ? Convert(length, IrType.U64) : Constant(0UL))
        ];

        foreach (int pos in Positions)
        {
            IrStatement add = AddAssign(hash, ReadPosition(value, length, pos));
            if (pos == -1 || pos + _readSize <= _minUnitLength)
                statements.Add(add);
            else
                statements.Add(IfThen(GreaterOrEqual(length, Constant(pos + _readSize)), add));
        }

        return context.Finish(statements, hash);
    }

    internal static PositionLengthStringHash CreateFirstLastLength(GeneratorEncoding encoding, bool ignoreCase = false)
    {
        int unitSize = StringHelper.GetSize(encoding);
        return new PositionLengthStringHash([0, -1], true, 1, unitSize, ignoreCase);
    }

    private IrExpression ReadPosition(IrExpression value, IrExpression length, int pos)
    {
        IrExpression offset = pos == -1 ? Subtract(length, Constant(_readSize)) : Constant(pos);
        IrExpression read = IrHashBuilder.GetReadFunc(value, offset, _readSize, _ignoreCase);
        return Convert(read, IrType.U64);
    }

    public override string ToString() => $"{nameof(Positions)} = {string.Join(", ", Positions)}\n{nameof(IncludeLength)} = {IncludeLength}\n{nameof(_ignoreCase)} = {_ignoreCase}\n";
}