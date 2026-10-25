using System.Runtime.InteropServices;
using Genbox.FastData.Analyzer.Analysis.Modeling;

namespace Genbox.FastData.Analyzer.Analysis.Accumulators;

/// <summary>Measures the in-sample mean and maximum absolute index errors of a <see cref="LinearRankModel" /> in one pass.</summary>
[StructLayout(LayoutKind.Auto)]
internal struct RankPredictionAccumulator(int count, double slope, double intercept)
{
    private readonly LinearRankModel _model = new LinearRankModel(count, slope, intercept, 0.0d, 0);
    private long _totalError;
    private int _maxError;

    public void Update(double coordinate, int index)
    {
        int error = Math.Abs(_model.PredictIndex(coordinate) - index);
        _totalError += error;
        _maxError = Math.Max(_maxError, error);
    }

    public readonly LinearRankModel Complete() => _model with
    {
        MeanAbsoluteError = _totalError / (double)_model.ValueCount,
        MaximumAbsoluteError = _maxError
    };
}