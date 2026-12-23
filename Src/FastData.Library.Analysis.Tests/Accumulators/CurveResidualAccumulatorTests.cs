using Genbox.FastData.Library.Analysis.Accumulators;
using Genbox.FastData.Library.Analysis.Modeling;
using Genbox.FastData.Library.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Tests.Accumulators;

public class CurveResidualAccumulatorTests
{
    [Fact]
    public void Complete_AlternatingResiduals_MeasuresMagnitudeAndDirectionalDrift()
    {
        CurveResidualAccumulator accumulator = new CurveResidualAccumulator();
        accumulator.Update(0.1d, 0.2d);
        accumulator.Update(0.4d, 0.5d);
        accumulator.Update(0.6d, 0.5d);
        accumulator.Update(0.9d, 0.8d);

        CurveResidualStats stats = accumulator.Complete();

        Assert.Equal(4, stats.SampleCount);
        Assert.Equal(0.1d, stats.RootMeanSquareError, 12);
        Assert.Equal(0.1d, stats.MaximumAbsoluteError, 12);
        Assert.Equal(0.05d, stats.MaximumCumulativeResidual, 12);
    }

    [Theory]
    [InlineData(9.0d, 0.25d)]
    [InlineData(1.0d / 9.0d, 0.75d)]
    public void Predict_ExponentialCurveMidpoint_ReturnsNormalizedGrowth(double growth, double midpoint)
    {
        ExponentialCurve curve = new ExponentialCurve(Math.Log(growth));

        Assert.Equal(midpoint, curve.Predict(0.5d), 12);
    }
}