using Genbox.FastData.Library.Testing.Helpers;
using Genbox.FastData.Library.Testing.TestClasses;

namespace Genbox.FastData.TestHarness.Runner.Code.Theory;

public sealed class ValueVectors : TheoryData<object>
{
    public ValueVectors()
    {
        foreach (ITestVector vector in TestVectorHelper.GetValueTestVectors())
            Add(vector);
    }
}