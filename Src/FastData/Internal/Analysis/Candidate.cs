using System.Runtime.InteropServices;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Abstracts;

namespace Genbox.FastData.Internal.Analysis;

internal sealed class Candidate(IStringHash stringHash, double fitness, int collisions, HashProgram? program = null, StringHashFunc? function = null, object? compiledScoreOwner = null)
{
    private readonly object? _compiledScoreOwner = compiledScoreOwner;
    private HashProgram? _program = program;
    private StringHashFunc? _function = function;

    internal double Fitness { get; } = fitness;
    internal int Collisions { get; } = collisions;
    internal IStringHash StringHash { get; } = stringHash;
    internal double Time { get; set; }
    internal double Cost { get; set; }
    internal HashProgram Program => _program ??= StringHash.GetProgram();
    internal StringHashFunc GetHashFunc() => _function ??= Program.Compile();
    internal bool HasCompiledScoreFrom(object owner) => ReferenceEquals(_compiledScoreOwner, owner);

    /// <summary>Keeps a score tied to the original hash and simulator while allowing the code to be rebuilt lazily.</summary>
    [StructLayout(LayoutKind.Auto)]
    internal readonly struct Score(Candidate candidate)
    {
        private readonly IStringHash _stringHash = candidate.StringHash;
        private readonly object? _compiledScoreOwner = candidate._compiledScoreOwner;

        internal double Fitness { get; } = candidate.Fitness;
        internal int Collisions { get; } = candidate.Collisions;

        internal Candidate CreateCandidate() => new Candidate(_stringHash, Fitness, Collisions, compiledScoreOwner: _compiledScoreOwner);
    }
}