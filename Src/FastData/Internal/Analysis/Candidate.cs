using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Abstracts;

namespace Genbox.FastData.Internal.Analysis;

internal sealed class Candidate(IStringHash stringHash, double fitness, int collisions, HashProgram? program = null, StringHashFunc? function = null)
{
    internal double Fitness { get; } = fitness;
    internal int Collisions { get; } = collisions;
    internal IStringHash StringHash { get; } = stringHash;
    internal double Time { get; set; }
    internal double Cost { get; set; }
    internal HashProgram Program => program ??= StringHash.GetProgram();
    internal StringHashFunc GetHashFunc() => function ??= Program.Compile();
}