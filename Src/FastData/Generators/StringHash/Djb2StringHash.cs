using Genbox.FastData.Internal.Analysis.Expressions;
using System.Linq.Expressions;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Library.Expressions;
using Genbox.FastData.Internal.Misc;

namespace Genbox.FastData.Generators.StringHash;

/// <summary>Hashes encoding units with DJB2-XOR and a 64-bit avalanche finalizer.</summary>
internal sealed record Djb2StringHash(GeneratorEncoding Encoding, bool IgnoreCase) : IStringHash
{
    public string Name => "DJB2-XOR with avalanche";
    public AdditionalData[]? AdditionalData => null;
    public IEnumerable<IEarlyExit> GetMandatoryExits() => [];

    public Expression<StringHashFunc> GetExpression()
    {
        Expression<StringHashFunc> loop = ExpressionHashBuilder.BuildOneByOne(5381UL, Mixer, static hash => hash, Encoding, IgnoreCase);
        BlockExpression body = (BlockExpression)loop.Body;
        Expression hash = ((BinaryExpression)body.Expressions[body.Expressions.Count - 1]).Left;
        BlockExpression finalizer = (BlockExpression)AvalancheNumericHash.Finalize(hash);
        return Lambda<StringHashFunc>(Block(body.Variables.Concat(finalizer.Variables), body.Expressions.Take(body.Expressions.Count - 1).Concat(finalizer.Expressions)), loop.Parameters);
    }

    private static BinaryExpression Mixer(Expression hash, Expression read) => ExclusiveOr(Multiply(hash, Constant(33UL)), read);
}