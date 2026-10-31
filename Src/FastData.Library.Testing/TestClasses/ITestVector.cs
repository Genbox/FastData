using Genbox.FastData.Enums;
using Xunit.Sdk;

namespace Genbox.FastData.Library.Testing.TestClasses;

internal interface ITestVector : IXunitSerializable
{
    StructureType StructureType { get; }
}