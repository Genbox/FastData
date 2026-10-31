using Genbox.FastData.Generators.StringHash.Framework;

namespace Genbox.FastData.Internal;

internal sealed class NumericHashAnalysis(NumericHashInfo? info, string name, ulong[] hashCodes) : HashAnalysis(hashCodes)
{
    internal NumericHashInfo? Info { get; } = info;
    internal string Name { get; } = name;
}