using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Internal.Analysis.Hashing;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generators.StringHash;

using static HashIr;
using static IrFactory;

/// <summary>Hashes the encoded string using xxHash64.</summary>
internal sealed record XxHash64StringHash : IStringHash
{
    private const ulong Prime1 = 0x9E3779B185EBCA87UL;
    private const ulong Prime2 = 0xC2B2AE3D27D4EB4FUL;
    private const ulong Prime3 = 0x165667B19E3779F9UL;
    private const ulong Prime4 = 0x85EBCA77C2B2AE63UL;
    private const ulong Prime5 = 0x27D4EB2F165667C5UL;

    private readonly bool _ignoreCase;

    private XxHash64StringHash(bool ignoreCase = false)
    {
        _ignoreCase = ignoreCase;
    }

    internal static XxHash64StringHash Instance { get; } = new XxHash64StringHash();
    public string Name => "xxHash64";
    public IEnumerable<IEarlyExit> GetMandatoryExits() => [];

    public HashProgram GetProgram()
    {
        HashBuildContext context = HashBuildContext.ForStringHash();
        IrVariableExpression input = context.Parameter(0);
        IrVariableExpression length = context.Parameter(1);
        IrVariableExpression offset = context.Variable(IrType.I32, "offset");
        IrVariableExpression remaining = context.Variable(IrType.I32, "remaining");
        IrVariableExpression hash = context.Variable(IrType.U64, "hash");
        IrVariableExpression round = context.Variable(IrType.U64, "round");
        IrVariableExpression v1 = context.Variable(IrType.U64, "v1");
        IrVariableExpression v2 = context.Variable(IrType.U64, "v2");
        IrVariableExpression v3 = context.Variable(IrType.U64, "v3");
        IrVariableExpression v4 = context.Variable(IrType.U64, "v4");

        List<IrStatement> largeInputExpressions = new List<IrStatement>();
        largeInputExpressions.Add(Assign(v1, Constant(unchecked(Prime1 + Prime2))));
        largeInputExpressions.Add(Assign(v2, Constant(Prime2)));
        largeInputExpressions.Add(Assign(v3, Constant(0UL)));
        largeInputExpressions.Add(Assign(v4, Constant(unchecked(0UL - Prime1))));
        largeInputExpressions.Add(BuildStripeLoop(input, offset, remaining, v1, v2, v3, v4));
        largeInputExpressions.Add(Assign(hash, Add(Add(RotateLeft(v1, 1), RotateLeft(v2, 7)), Add(RotateLeft(v3, 12), RotateLeft(v4, 18)))));
        largeInputExpressions.AddRange(BuildMergeRound(hash, v1, round));
        largeInputExpressions.AddRange(BuildMergeRound(hash, v2, round));
        largeInputExpressions.AddRange(BuildMergeRound(hash, v3, round));
        largeInputExpressions.AddRange(BuildMergeRound(hash, v4, round));
        IrBlock largeInput = new IrBlock(largeInputExpressions);

        List<IrStatement> expressions =
        [
            Assign(offset, Constant(0)),
            Assign(remaining, length),
            IfThenElse(GreaterOrEqual(remaining, Constant(32)), largeInput, Assign(hash, Constant(Prime5))),
            AddAssign(hash, Convert(length, IrType.U64)),
            BuildEightByteLoop(input, offset, remaining, hash, round),
            new IrIfStatement(GreaterOrEqual(remaining, Constant(4)), Block(Assign(hash, Xor(hash, Multiply(IrHashBuilder.GetReadFunc(input, offset, 4, _ignoreCase), Constant(Prime1)))),
                Assign(hash, Add(Multiply(RotateLeft(hash, 23), Constant(Prime2)), Constant(Prime3))),
                AddAssign(offset, Constant(4)),
                SubtractAssign(remaining, Constant(4)))),
            BuildByteLoop(input, offset, remaining, hash),
            Assign(hash, Xor(hash, ShiftRight(hash, Constant(33)))),
            Assign(hash, Multiply(hash, Constant(Prime2))),
            Assign(hash, Xor(hash, ShiftRight(hash, Constant(29)))),
            Assign(hash, Multiply(hash, Constant(Prime3))),
            Assign(hash, Xor(hash, ShiftRight(hash, Constant(32))))
        ];

        return context.Finish(expressions, hash);
    }

    internal static XxHash64StringHash GetInstance(GeneratorEncoding encoding, bool ignoreCase = false)
    {
        if (encoding is not (GeneratorEncoding.AsciiBytes or GeneratorEncoding.Utf8Bytes or GeneratorEncoding.Utf16CodeUnits))
            throw new InvalidOperationException($"Unsupported length semantics: {encoding}");

        return ignoreCase ? new XxHash64StringHash(true) : Instance;
    }

    private IrLoopStatement BuildStripeLoop(IrExpression input, IrVariableExpression offset, IrVariableExpression remaining, IrVariableExpression v1, IrVariableExpression v2, IrVariableExpression v3, IrVariableExpression v4)
    {
        List<IrStatement> stripeExpressions = new List<IrStatement>();
        stripeExpressions.AddRange(BuildRound(v1, IrHashBuilder.GetReadFunc(input, offset, 8, _ignoreCase), v1));
        stripeExpressions.AddRange(BuildRound(v2, IrHashBuilder.GetReadFunc(input, Add(offset, Constant(8)), 8, _ignoreCase), v2));
        stripeExpressions.AddRange(BuildRound(v3, IrHashBuilder.GetReadFunc(input, Add(offset, Constant(16)), 8, _ignoreCase), v3));
        stripeExpressions.AddRange(BuildRound(v4, IrHashBuilder.GetReadFunc(input, Add(offset, Constant(24)), 8, _ignoreCase), v4));
        stripeExpressions.Add(AddAssign(offset, Constant(32)));
        stripeExpressions.Add(SubtractAssign(remaining, Constant(32)));

        return new IrLoopStatement(GreaterOrEqual(remaining, Constant(32)), new IrBlock(stripeExpressions));
    }

    private IrLoopStatement BuildEightByteLoop(IrExpression input, IrVariableExpression offset, IrVariableExpression remaining, IrVariableExpression hash, IrVariableExpression round)
    {
        List<IrStatement> roundExpressions = new List<IrStatement>();
        roundExpressions.AddRange(BuildRound(Constant(0UL), IrHashBuilder.GetReadFunc(input, offset, 8, _ignoreCase), round));
        roundExpressions.Add(Assign(hash, Xor(hash, round)));
        roundExpressions.Add(Assign(hash, Add(Multiply(RotateLeft(hash, 27), Constant(Prime1)), Constant(Prime4))));
        roundExpressions.Add(AddAssign(offset, Constant(8)));
        roundExpressions.Add(SubtractAssign(remaining, Constant(8)));

        return new IrLoopStatement(GreaterOrEqual(remaining, Constant(8)), new IrBlock(roundExpressions));
    }

    private IrLoopStatement BuildByteLoop(IrExpression input, IrVariableExpression offset, IrVariableExpression remaining, IrVariableExpression hash) => new IrLoopStatement(Greater(remaining, Constant(0)),
        Block(Assign(hash, Xor(hash, Multiply(IrHashBuilder.GetReadFunc(input, offset, 1, _ignoreCase), Constant(Prime5)))),
            Assign(hash, Multiply(RotateLeft(hash, 11), Constant(Prime1))),
            AddAssign(offset, Constant(1)),
            SubtractAssign(remaining, Constant(1))));

    private static IrStatement[] BuildRound(IrExpression accumulator, IrExpression input, IrVariableExpression result) =>
    [
        Assign(result, Add(accumulator, Multiply(input, Constant(Prime2)))),
        Assign(result, RotateLeft(result, 31)),
        Assign(result, Multiply(result, Constant(Prime1)))
    ];

    private static IrStatement[] BuildMergeRound(IrVariableExpression hash, IrExpression value, IrVariableExpression round)
    {
        IrStatement[] round1 = BuildRound(Constant(0UL), value, round);
        IrStatement[] result = new IrStatement[round1.Length + 2];
        Array.Copy(round1, result, round1.Length);
        result[round1.Length] = Assign(hash, Xor(hash, round));
        result[round1.Length + 1] = Assign(hash, Add(Multiply(hash, Constant(Prime1)), Constant(Prime4)));
        return result;
    }
}