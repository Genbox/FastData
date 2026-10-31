using Genbox.FastData.Library.Testing.Helpers;
using Genbox.FastData.Library.Testing.TestClasses;

namespace Genbox.FastData.TestHarness.Runner.Code.Theory;

public sealed class KeyValueVectors : TheoryData<object>
{
    public KeyValueVectors()
    {
        foreach (ITestVector vector in TestVectorHelper.GetKeyValueTestVectors())
            Add(vector);
    }
}