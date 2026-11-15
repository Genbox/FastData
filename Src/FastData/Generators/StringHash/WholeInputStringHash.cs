using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Internal.Analysis.Hashing;
using Genbox.FastData.Internal.Enums;
using Genbox.FastData.Internal.Misc;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generators.StringHash;

using static HashIr;
using static IrFactory;

/// <summary>Hashes every byte of the input in 8-byte words. It is the fallback for keys that no small set of fixed reads can tell apart.</summary>
/// <remarks>
/// Each word is folded in with <c>hash = (rotl(hash, 29) ^ word) * K</c>. A multiply only carries differences upward, so the rotate brings the upper bits back down for the next word, and the finalizer folds the upper half down on both sides of its multiply so the last word reaches the low
/// bits as well. Inputs of any length are valid, so there are no mandatory early exits.
/// </remarks>
internal sealed record WholeInputStringHash(bool IgnoreCase) : IStringHash
{
    private const ulong MixMultiplier = 0x9E3779B97F4A7C15;
    private const ulong FinalMultiplier = 0xFF51AFD7ED558CCD;
    private const int Rotation = 29;

    internal static ArraySegment Segment { get; } = new ArraySegment(0, -1, Alignment.Left);

    public string Name => "Whole input";

    public IEnumerable<IEarlyExit> GetMandatoryExits() => [];

    public HashProgram GetProgram() => IrHashBuilder.Build(Segment, Mix, Finish, IgnoreCase);

    private static IrExpression Mix(IrExpression hash, IrExpression read) => Multiply(Xor(RotateLeft(hash, Rotation), read), Constant(MixMultiplier));

    private static IrExpression Finish(IrExpression hash) => XorShift(Multiply(XorShift(hash, 32), Constant(FinalMultiplier)), 32);
}