using Genbox.FastData.Internal.Misc;
using Genbox.FastGenetics.Abstracts;
using Genbox.FastGenetics.Engine.Abstracts;

namespace Genbox.FastData.Internal.Analysis.Analyzers;

internal sealed class ArraySegmentGene(string name, ArraySegment[] segments) : Gene<ArraySegment>(name, segments[0])
{
    public override void Mutate(IRandom rng) => Value = segments[rng.Next(segments.Length)];

    public override IGene Clone()
    {
        ArraySegmentGene seg = new ArraySegmentGene(Name, segments); //This sets Value, but we don't want that.
        seg.Value = Value; //We override value with the correct value here
        return seg;
    }
}