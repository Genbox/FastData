using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.StringHash.Framework;

namespace Genbox.FastData.Internal.Abstracts;

internal interface IStringHash
{
    string Name { get; }
    IEnumerable<IEarlyExit> GetMandatoryExits();
    HashProgram GetProgram();
}