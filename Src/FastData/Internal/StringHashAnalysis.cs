using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.StringHash.Framework;

namespace Genbox.FastData.Internal;

internal sealed class StringHashAnalysis(StringHashFunc function, StringHashInfo info, IEarlyExit[] mandatoryExits, string implementationName, ulong[] hashCodes) : HashAnalysis(hashCodes)
{
    internal StringHashFunc Function { get; } = function;
    internal StringHashInfo Info { get; } = info;
    internal IEarlyExit[] MandatoryExits { get; } = mandatoryExits;
    internal string ImplementationName { get; } = implementationName;
}