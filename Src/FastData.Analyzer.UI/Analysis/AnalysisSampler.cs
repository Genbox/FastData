using Genbox.FastData.Library.Analysis.Helpers;
using Genbox.FastData.Library.Benchmarking;

namespace Genbox.FastData.Analyzer.UI.Analysis;

/// <summary>Selects an evenly spaced sample when the input is large enough and the sample can be analyzed.</summary>
internal static class AnalysisSampler
{
    internal const int DefaultThreshold = 2_000_000;
    internal const int DefaultSampleSize = 250_000;

    internal static Task<Array?> CreateSampleAsync(Array values, int threshold, int sampleSize, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (values.Length <= threshold || sampleSize >= values.Length)
            return Task.FromResult<Array?>(null);

        return Task.Run(() => ArrayDispatch.Invoke(values, new AnalyzableSample(sampleSize, token)), token);
    }

    internal static T[] CreateSample<T>(T[] values, int size, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        token.ThrowIfCancellationRequested();

        if (size >= values.Length)
            return values;

        T[] sample = new T[size];
        double stride = (double)values.Length / size;

        for (int i = 0; i < size; i++)
        {
            CancellationHelper.ThrowIfCancellationRequested(i, token);
            sample[i] = values[(int)(i * stride)];
        }

        return sample;
    }

    private sealed class AnalyzableSample(int size, CancellationToken token) : IArrayFunc<Array?>
    {
        public Array? Invoke<T>(T[] values) where T : notnull => CreateAnalyzableSample(values, size, token);

        private static T[]? CreateAnalyzableSample<T>(T[] values, int size, CancellationToken token)
        {
            T[] sample = CreateSample(values, size, token);
            EqualityComparer<T> comparer = EqualityComparer<T>.Default;

            for (int i = 1; i < sample.Length; i++)
            {
                CancellationHelper.ThrowIfCancellationRequested(i, token);
                if (!comparer.Equals(sample[0], sample[i]))
                    return sample;
            }

            // Periodic input can produce a constant sample even when the full dataset has distinct values.
            return null;
        }
    }
}