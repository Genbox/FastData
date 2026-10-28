using System.Linq.Expressions;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Abstracts;

namespace Genbox.FastData.Internal.Analysis;

internal sealed class Candidate(IStringHash stringHash, double fitness, int collisions, Expression<StringHashFunc>? expression = null, StringHashFunc? function = null)
{
    internal double Fitness { get; } = fitness;
    internal int Collisions { get; } = collisions;
    internal IStringHash StringHash { get; } = stringHash;
    internal double Time { get; set; }
    internal Expression<StringHashFunc> Expression => expression ??= StringHash.GetExpression();
    internal StringHashFunc GetHashFunc() => function ??= Expression.Compile();
}