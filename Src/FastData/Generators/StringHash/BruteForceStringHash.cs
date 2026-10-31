using Genbox.FastData.Internal.Analysis.Expressions;
using System.Linq.Expressions;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.EarlyExits.Exits;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Library.Expressions;
using Genbox.FastData.Internal.Misc;
using static Genbox.FastData.Generators.Helpers.ExpressionHelper;

namespace Genbox.FastData.Generators.StringHash;

internal sealed record BruteForceStringHash : IStringHash
{
    // The reuse path assigns the delegates before invoking GetExpression or ToString.
    internal BruteForceStringHash() {}

    internal BruteForceStringHash(ArraySegment segment, Mixer mixer, Avalanche avalanche, int unitSize = 1)
    {
        Segment = segment;
        Mixer = mixer;
        Avalanche = avalanche;
        UnitSize = unitSize;
    }

    internal ArraySegment Segment { get; set; }
    internal Mixer Mixer { get; set; } = null!;
    internal Avalanche Avalanche { get; set; } = null!;
    internal bool IgnoreCase { get; set; }
    internal int UnitSize { get; set; } = 1;
    public string Name => "Brute force";
    public AdditionalData[]? AdditionalData => null;
    public IEnumerable<IEarlyExit> GetMandatoryExits() => Segment.Length == -1 && Segment.Offset == 0 ? [] : [new LengthLessThanEarlyExit(Segment.GetRequiredLength(UnitSize))];

    public Expression<StringHashFunc> GetExpression() => ExpressionHashBuilder.Build([Segment], Mixer, Avalanche, IgnoreCase);

    public override string ToString() =>
        $"""
         {nameof(Segment)} = {Segment.ToString()}
         {nameof(Mixer)} = {Print(Mixer)}
         {nameof(Avalanche)} = {Print(Avalanche)}
         """;
}