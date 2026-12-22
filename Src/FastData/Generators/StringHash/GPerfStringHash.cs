using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.EarlyExits.Exits;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Internal.Analysis.Hashing;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generators.StringHash;

using static HashIr;
using static IrFactory;

internal sealed record GPerfStringHash : IStringHash
{
    private readonly IrPackedArrayLiteral<int> _associationData;
    private readonly IEarlyExit[] _mandatoryExits;

    internal GPerfStringHash(int[] associationValues, int[] alphaIncrements, int[] positions, int minLen, bool hashIncludesLength, GeneratorEncoding encoding = GeneratorEncoding.Utf8Bytes, bool sevenBit = false, int mandatoryMinLength = -1)
    {
        AssociationValues = (int[])associationValues.Clone();
        _associationData = new IrPackedArrayLiteral<int>(AssociationValues);
        AlphaIncrements = alphaIncrements;
        Positions = positions;
        MinLen = minLen;
        HashIncludesLength = hashIncludesLength;
        _mandatoryExits = CreateMandatoryExits(encoding, sevenBit, mandatoryMinLength >= 0 ? mandatoryMinLength : minLen);
    }

    public int[] AssociationValues { get; }
    internal int[] AlphaIncrements { get; }
    internal int[] Positions { get; }
    internal int MinLen { get; }
    internal bool HashIncludesLength { get; }
    public string Name => "Gperf";

    public IEnumerable<IEarlyExit> GetMandatoryExits() => _mandatoryExits;

    public HashProgram GetProgram()
    {
        HashBuildContext context = HashBuildContext.ForStringHash();
        IrVariableExpression value = context.Parameter(0);
        IrVariableExpression length = context.Parameter(1);
        IrVariableExpression hash = context.Variable(IrType.U64, "hash");

        List<IrStatement> statements =
        [
            // hash = length or 0UL, matching gperf's optional length contribution.
            Assign(hash, HashIncludesLength ? Convert(length, IrType.U64) : Constant(0UL))
        ];

        IrExpression? asso = Positions.Length == 0 ? null : context.Data(nameof(AssociationValues), _associationData);

        // Positions are selected by the analyzer and sorted in gperf order. A selected position contributes only when it exists
        // for the current logical length.
        foreach (int pos in Positions)
        {
            IrStatement add = AddAssign(hash, GetPosition(asso!, value, length, pos));

            // Mirror gperf's fast path: the caller only hashes strings with length >= MinLen, so the last character and any
            // fixed position below MinLen are always valid and do not need a branch.
            if (pos == -1 || pos < MinLen)
                statements.Add(add);
            else
                statements.Add(IfThen(GreaterOrEqual(length, Constant(pos + 1)), add));
        }

        // Keep the block's result type as ulong even when the last emitted statement is a guarded IfThen.

        return context.Finish(statements, hash);
    }

    private IrExpression GetPosition(IrExpression asso, IrExpression value, IrExpression length, int pos)
    {
        IrExpression idx;

        if (pos == -1)
            idx = Index(value, Subtract(length, Constant(1)));
        else
        {
            // Fixed position and optional increment
            idx = Index(value, Constant(pos));

            int inc = AlphaIncrements[pos];

            if (inc != 0)
                idx = Add(Convert(idx, IrType.I32), Constant(inc));
        }

        return Convert(Index(asso, Convert(idx, IrType.I32)), IrType.U64);
    }

    public override string ToString() => $"""
                                          Asso = {string.Join(", ", AssociationValues.Where(x => x != AssociationValues[0]))}
                                          Alpha = {string.Join(", ", AlphaIncrements)}
                                          {nameof(Positions)} = {string.Join(", ", Positions)}
                                          {nameof(MinLen)} = {MinLen}
                                          {nameof(HashIncludesLength)} = {HashIncludesLength}
                                          """;

    private static IEarlyExit[] CreateMandatoryExits(GeneratorEncoding encoding, bool sevenBit, int mandatoryMinLength)
    {
        List<IEarlyExit> exits = new List<IEarlyExit>(2);

        if (mandatoryMinLength > 0)
            exits.Add(new LengthLessThanEarlyExit(mandatoryMinLength));

        if (encoding == GeneratorEncoding.AsciiBytes || sevenBit)
            exits.Add(new IsAsciiOnlyEarlyExit());

        return exits.ToArray();
    }
}