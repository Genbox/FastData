using Genbox.FastData.Analyzer.UI.Analysis;

namespace Genbox.FastData.Analyzer.UI.Tests.Analysis;

public class AnalysisSamplerTests
{
    [Fact]
    public void CreateSample_IntegerValues_ReturnsEvenlySpacedValues()
    {
        long[] values = Enumerable.Range(0, 100).Select(static value => (long)value).ToArray();

        long[] sample = AnalysisSampler.CreateSample(values, 10, TestContext.Current.CancellationToken);

        Assert.Equal([0, 10, 20, 30, 40, 50, 60, 70, 80, 90], sample);
    }
}