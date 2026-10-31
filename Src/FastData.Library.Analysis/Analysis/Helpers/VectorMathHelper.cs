using System.Numerics;

namespace Genbox.FastData.Library.Analysis.Analysis.Helpers;

/// <summary>Element-wise transcendental functions over spans using the vectorized <see cref="Vector" /> implementations.</summary>
/// <remarks>
/// Every element, including a partial final vector, goes through the same vector code path, so a result never depends on an
/// element's position. The vector implementations can differ from <see cref="Math" /> in the last bits.
/// </remarks>
internal static class VectorMathHelper
{
    /// <summary>Replaces each value with its natural logarithm.</summary>
    public static void LogInPlace(Span<double> values) => Apply<LogOperation>(values, 1.0d);

    /// <summary>Replaces each value with e raised to it.</summary>
    public static void ExpInPlace(Span<double> values) => Apply<ExpOperation>(values, 0.0d);

    private static void Apply<TOperation>(Span<double> values, double padding) where TOperation : struct, IVectorOperation
    {
        int width = Vector<double>.Count;
        int fullLength = values.Length - (values.Length % width);

        for (int i = 0; i < fullLength; i += width)
        {
            Span<double> slice = values.Slice(i, width);
            TOperation.Invoke(new Vector<double>(slice)).CopyTo(slice);
        }

        if (fullLength == values.Length)
            return;

        // Pad the partial final vector with a value the operation accepts, then copy back only the real elements.
        Span<double> tail = stackalloc double[width];
        tail.Fill(padding);
        values[fullLength..].CopyTo(tail);
        TOperation.Invoke(new Vector<double>(tail)).CopyTo(tail);
        tail[..(values.Length - fullLength)].CopyTo(values[fullLength..]);
    }

    private interface IVectorOperation
    {
        static abstract Vector<double> Invoke(Vector<double> value);
    }

    private readonly struct LogOperation : IVectorOperation
    {
        public static Vector<double> Invoke(Vector<double> value) => Vector.Log(value);
    }

    private readonly struct ExpOperation : IVectorOperation
    {
        public static Vector<double> Invoke(Vector<double> value) => Vector.Exp(value);
    }
}