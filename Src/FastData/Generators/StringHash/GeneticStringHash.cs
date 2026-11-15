using System.Diagnostics.CodeAnalysis;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.EarlyExits.Exits;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Internal.Analysis.Hashing;
using Genbox.FastData.Internal.Misc;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using static Genbox.FastData.Internal.Analysis.Hashing.HashPrinter;

namespace Genbox.FastData.Generators.StringHash;

using static HashIr;
using static IrFactory;

[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Seeded pseudorandomness deterministically synthesizes hash IRs and is not used for security.")]
[SuppressMessage("Security", "S2245:Using pseudorandom number generators is security-sensitive", Justification = "Seeded pseudorandomness deterministically synthesizes hash IRs and is not used for security.")]
internal sealed record GeneticStringHash : IStringHash
{
    // A good seed has the following properties:
    // - Odd: Avoids getting the mixer stuck in a loop of 0.
    // - Large: Means we push a lot of the lower bits into higher bits. Gives better avalanche.
    // - Low bias: No correlation between input bits and output bits
    private static readonly ulong[] Seeds =
    [
        0xFF51AFD7ED558CCD, 0xC4CEB9FE1A85EC53 //Murmur
    ];

    internal GeneticStringHash(ArraySegment segment, int mixerSeed, int mixerIterations, int avalancheSeed, int avalancheIterations, bool ignoreCase = false, int unitSize = 1)
    {
        Segment = segment;
        MixerSeed = mixerSeed;
        MixerIterations = mixerIterations;
        AvalancheSeed = avalancheSeed;
        AvalancheIterations = avalancheIterations;
        IgnoreCase = ignoreCase;
        UnitSize = unitSize;
    }

    internal ArraySegment Segment { get; }
    internal int MixerSeed { get; }
    internal int MixerIterations { get; }
    internal int AvalancheSeed { get; }
    internal int AvalancheIterations { get; }
    internal bool IgnoreCase { get; }
    internal int UnitSize { get; }
    public string Name => "Genetic";
    public IEnumerable<IEarlyExit> GetMandatoryExits() => Segment.Length == -1 && Segment.Offset == 0 ? [] : [new LengthLessThanEarlyExit(Segment.GetRequiredLength(UnitSize))];

    public HashProgram GetProgram() => IrHashBuilder.Build(Segment, GetMixer(), GetAvalanche(), IgnoreCase);

    private Mixer GetMixer() => (hash, read) =>
    {
        Random rng = new Random(MixerSeed);

        IrBinaryExpression op = GetOp(rng, hash, read);
        return CreateMixer(MixerIterations, rng, op);
    };

    private Avalanche GetAvalanche() => hash => CreateMixer(AvalancheIterations, new Random(AvalancheSeed), hash);

    private static IrExpression CreateMixer(int iterations, Random rng, IrExpression value)
    {
        for (int i = 0; i < iterations; i++)
            value = GetMix(rng, value);

        return value;
    }

    private static IrBinaryExpression GetMix(Random rng, IrExpression hash) => rng.Next(1, 7) switch
    {
        1 => Add(hash, Constant(Seeds[rng.Next(0, Seeds.Length)])),
        2 => Multiply(hash, Constant(Seeds[rng.Next(0, Seeds.Length)])),
        3 => RotateLeft(hash, rng.Next(1, 64)),
        4 => RotateRight(hash, rng.Next(1, 64)),
        5 => XorShift(hash, rng.Next(1, 64)),
        6 => MixSquare(hash),
        _ => throw new InvalidOperationException("Value out of range")
    };

    private static IrBinaryExpression GetOp(Random rng, IrExpression hash, IrExpression read) => rng.Next(1, 5) switch
    {
        1 => Add(hash, read),
        2 => Subtract(hash, read),
        3 => Multiply(hash, read),
        4 => Xor(hash, read),
        _ => throw new InvalidOperationException("Value out of range")
    };

    public override string ToString() => $"""
                                          {nameof(Segment)} = {Segment.ToString()}
                                          {nameof(MixerSeed)} = {MixerSeed}
                                          {nameof(MixerIterations)} = {MixerIterations}
                                          {nameof(AvalancheSeed)} = {AvalancheSeed}
                                          {nameof(AvalancheIterations)} = {AvalancheIterations}
                                          Mixer = {Print(GetMixer())}
                                          Avalanche = {Print(GetAvalanche())}
                                          """;
}