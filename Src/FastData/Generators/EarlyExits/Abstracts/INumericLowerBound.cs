using Genbox.FastData.Generators.Abstracts;

namespace Genbox.FastData.Generators.EarlyExits.Abstracts;

internal interface INumericLowerBound
{
    IEarlyExit? Merge(IEarlyExit upper);
}