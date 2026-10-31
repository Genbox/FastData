using System.Numerics;
using Genbox.FastData.Library.Analysis.Analysis.Enums;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;

namespace Genbox.FastData.Library.TestData;

public static class DataGenerator
{
    public const int SegmentSize = 256;

    // Other is the fallback classification when no statistical model fits strongly enough.
    public static readonly ModelType[] AllModelTypes =
    [
        ModelType.Linear,
        ModelType.PiecewiseLinear,
        ModelType.Exponential,
        ModelType.PowerLaw,
        ModelType.UniformRandom,
        ModelType.BitPattern,
        ModelType.DenseRanges,
        ModelType.PeriodicGaps
    ];

    public static ulong[] Generate(ModelType modelType, int count = SegmentSize) => modelType switch
    {
        ModelType.Linear => GenerateLinear(count),
        ModelType.PiecewiseLinear => GeneratePiecewiseLinear(count),
        ModelType.Exponential => GenerateExponential(count),
        ModelType.PowerLaw => GeneratePowerLaw(count),
        ModelType.UniformRandom => GenerateUniformRandomInteger(count),
        ModelType.BitPattern => GenerateBitPattern(count),
        ModelType.DenseRanges => GenerateDenseRanges(count),
        ModelType.PeriodicGaps => GeneratePeriodicGaps(count),
        _ => throw new ArgumentOutOfRangeException(nameof(modelType), modelType, "Unsupported statistical model type.")
    };

    public static CompositeModelDataSet GenerateSegments(ReadOnlySpan<ModelType> modelTypes, int segmentSize = SegmentSize, int segmentsPerModel = 1)
    {
        // Algorithm: append aligned model blocks while preserving global sorted uniqueness.
        int segmentCount = modelTypes.Length * segmentsPerModel;
        ulong[] values = new ulong[segmentCount * segmentSize];
        ModelType[] expectedSegmentTypes = new ModelType[segmentCount];
        int segmentIndex = 0;

        foreach (ModelType modelType in modelTypes)
        {
            ulong[] block = Generate(modelType, segmentSize);
            ulong boundaryGap = CalculateMeanGap(block);
            int alignment = GetRequiredAlignment(modelType);

            for (int i = 0; i < segmentsPerModel; i++)
            {
                int startIndex = segmentIndex * segmentSize;
                ulong firstValue = 0UL;

                if (startIndex > 0)
                {
                    ulong nextValue = values[startIndex - 1] + boundaryGap;
                    firstValue = AlignUp(nextValue, alignment);
                }

                ulong offset = firstValue - block[0];
                for (int valueIndex = 0; valueIndex < block.Length; valueIndex++)
                    values[startIndex + valueIndex] = block[valueIndex] + offset;
                expectedSegmentTypes[segmentIndex] = modelType;
                segmentIndex++;
            }
        }

        ModelType[] mergedModels = modelTypes.ToArray();
        return new CompositeModelDataSet(values, expectedSegmentTypes, mergedModels);
    }

    public static T[] GenerateLinear<T>(int count) where T : struct, IFloatingPointIeee754<T>
    {
        T[] values = new T[count];

        for (int i = 0; i < values.Length; i++)
            values[i] = T.CreateChecked((i * 1.5d) - 100.0d);

        return values;
    }

    public static double[] GenerateShiftedExponential(int count, double shift)
    {
        double[] values = new double[count];

        for (int i = 0; i < values.Length; i++)
        {
            double coordinate = i / (values.Length - 1.0d);
            values[i] = shift + Math.Exp(coordinate * 4.0d);
        }

        return values;
    }

    public static double[] GeneratePowerLaw(int count, double exponent)
    {
        double[] values = new double[count];

        for (int i = 0; i < values.Length; i++)
        {
            double coordinate = i / (values.Length - 1.0d);
            values[i] = Math.Pow(coordinate, exponent);
        }

        return values;
    }

    public static double[] GenerateUniformRandom(int count)
    {
        double[] values = new double[count];
        HashSet<ulong> uniqueSamples = new HashSet<ulong>();
        ulong state = 173UL;
        int index = 0;

        while (index < values.Length)
        {
            ulong sample = SplitMix64(ref state) >> 11;

            if (uniqueSamples.Add(sample))
                values[index++] = sample * (1.0d / (1UL << 53));
        }

        Array.Sort(values);
        return values;
    }

    private static ulong[] GenerateLinear(int count)
    {
        // Algorithm: emit a constant-stride arithmetic progression.
        ulong[] values = new ulong[count];

        for (int i = 0; i < values.Length; i++)
            values[i] = (ulong)i * 3UL;

        return values;
    }

    private static ulong[] GeneratePiecewiseLinear(int count)
    {
        // Algorithm: concatenate two constant-gap progressions with distinct strides.
        ulong[] values = new ulong[count];
        ulong value = 0UL;

        for (int i = 1; i < values.Length; i++)
        {
            ulong gap = i < values.Length / 2 ? 3UL : 11UL;
            value += gap;
            values[i] = value;
        }

        return values;
    }

    private static ulong[] GenerateExponential(int count)
    {
        // Algorithm: sample an exponential curve and repair rounding collisions monotonically.
        const double Growth = 7.0d;
        const double Scale = 1024.0d;

        ulong[] values = new ulong[count];
        ulong previous = 0UL;

        for (int i = 0; i < values.Length; i++)
        {
            double x = i / (double)(values.Length - 1);
            ulong value = (ulong)Math.Round(Scale * (Math.Exp(Growth * x) - 1.0d));

            if (i > 0 && value <= previous)
                value = previous + 1UL;

            values[i] = value;
            previous = value;
        }

        return values;
    }

    private static ulong[] GeneratePowerLaw(int count)
    {
        // Algorithm: sample a shifted quadratic power law exactly in integer arithmetic.
        ulong[] values = new ulong[count];

        for (int i = 0; i < values.Length; i++)
        {
            ulong index = (ulong)i + 1UL;
            values[i] = (index * index) - 1UL;
        }

        return values;
    }

    private static ulong[] GenerateUniformRandomInteger(int count) => GenerateUniqueRandom(count, 0x6A09E667F3BCC909UL, (1UL << 40) - 1UL, 0);

    private static ulong[] GenerateBitPattern(int count) => GenerateUniqueRandom(count, 0xBB67AE8584CAA73BUL, (1UL << 36) - 1UL, 4);

    private static ulong[] GenerateDenseRanges(int count)
    {
        // Algorithm: emit dense consecutive runs separated by sparse jumps.
        const int ClusterSize = 32;
        const ulong ClusterSpacing = 1024UL;

        ulong[] values = new ulong[count];

        for (int i = 0; i < values.Length; i++)
        {
            int cluster = i / ClusterSize;
            int offsetInCluster = i % ClusterSize;
            values[i] = ((ulong)cluster * ClusterSpacing) + (ulong)offsetInCluster;
        }

        return values;
    }

    private static ulong[] GeneratePeriodicGaps(int count)
    {
        // Algorithm: accumulate a fixed four-gap cycle.
        ReadOnlySpan<ulong> cycle = [3UL, 11UL, 5UL, 17UL];
        ulong[] values = new ulong[count];
        ulong value = 0UL;

        for (int i = 1; i < values.Length; i++)
        {
            value += cycle[(i - 1) % cycle.Length];
            values[i] = value;
        }

        return values;
    }

    private static ulong[] GenerateUniqueRandom(int count, ulong seed, ulong valueMask, int shift)
    {
        // Algorithm: generate deterministic unique SplitMix64 values, sort them, and normalize to zero.
        HashSet<ulong> unique = new HashSet<ulong>();
        ulong state = seed;

        while (unique.Count < count)
            unique.Add((SplitMix64(ref state) & valueMask) << shift);

        ulong[] values = new ulong[count];
        unique.CopyTo(values);
        Array.Sort(values);
        NormalizeToZero(values);
        return values;
    }

    private static void NormalizeToZero(ulong[] values)
    {
        ulong min = values[0];

        for (int i = 0; i < values.Length; i++)
            values[i] -= min;
    }

    // Algorithm: estimate an integer boundary gap from the block's endpoint range.
    private static ulong CalculateMeanGap(ulong[] values) => Math.Max(1UL, (values[^1] - values[0]) / (ulong)(values.Length - 1));

    // Algorithm: preserve low-bit structure by aligning bit-pattern block boundaries.
    private static int GetRequiredAlignment(ModelType modelType) => modelType == ModelType.BitPattern ? 16 : 1;

    private static ulong AlignUp(ulong value, int alignment)
    {
        // Algorithm: round up with a power-of-two mask.
        if (alignment <= 1)
            return value;

        ulong mask = (ulong)alignment - 1UL;
        return (value + mask) & ~mask;
    }

    private static ulong SplitMix64(ref ulong state)
    {
        // Algorithm: advance and avalanche a SplitMix64 state using its standard two multiply-xorshift rounds.
        unchecked
        {
            state += 0x9E3779B97F4A7C15UL;
            return MathHelper.MixSplitMix64(state);
        }
    }
}