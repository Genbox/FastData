using Genbox.FastData.Generators.StringHash.Framework;

namespace Genbox.FastData.Internal;

internal sealed class NumericHashAnalysis<TKey>(NumericHashFunc<TKey> function, NumericHashInfo? info, string name, ulong[] hashCodes) : HashAnalysis(hashCodes)
{
    internal NumericHashFunc<TKey> Function { get; } = function;
    internal NumericHashInfo? Info { get; } = info;
    internal string Name { get; } = name;
}