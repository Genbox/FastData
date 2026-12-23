using Genbox.FastData.Library.Analysis.Data;

namespace Genbox.FastData.Library.Analysis.Tests;

public class DatasetPreparerTests
{
    [Theory]
    [InlineData(new[] { 10, 0, 2 }, new[] { 0, 2, 10 }, new[] { 0, 2, 10 }, true)]
    [InlineData(new[] { 10, 0, 10, 2, 10 }, new[] { 0, 2, 10, 10, 10 }, new[] { 0, 2, 10 }, false)]
    public void Prepare_UnsortedValues_SortsAndReturnsUniqueValues(int[] values, int[] expectedSorted, int[] expectedUnique, bool expectedToReuseInput)
    {
        PreparedDataset<int> dataset = DatasetPreparer.Prepare(values, token: TestContext.Current.CancellationToken);

        Assert.Equal(expectedSorted, values);
        Assert.Equal(expectedToReuseInput, ReferenceEquals(values, dataset.UniqueValues));
        Assert.Equal(expectedUnique, dataset.UniqueValues);
        Assert.Equal(values.Length, dataset.InputCount);
        Assert.Equal(expectedUnique.Length, dataset.UniqueCount);
        Assert.Equal(values.Length - expectedUnique.Length, dataset.DuplicateCount);
    }

    [Fact]
    public void Prepare_CustomComparer_DeduplicatesWithComparer()
    {
        string[] values = ["b", "A", "a"];

        PreparedDataset<string> dataset = DatasetPreparer.Prepare(values, StringComparer.OrdinalIgnoreCase, TestContext.Current.CancellationToken);

        Assert.Equal(["A", "b"], dataset.UniqueValues);
        Assert.Equal(3, dataset.InputCount);
        Assert.Equal(2, dataset.UniqueCount);
        Assert.Equal(1, dataset.DuplicateCount);
    }
}