using System.Globalization;
using System.Numerics;

namespace Genbox.FastData.Library.Import.Benchmarks.Code;

internal static class FloatingPointBenchmarkData
{
    internal static string[] CreateValues<T>(int count) where T : IFloatingPointIeee754<T>
    {
        Random random = new Random(5071);
        string[] values = new string[count];
        int exponentRange = typeof(T) == typeof(float) ? 30 : 290;

        for (int i = 0; i < count; i++)
        {
            double magnitude = ((random.NextDouble() * 9) + 1) * Math.Pow(10, random.Next(-exponentRange, exponentRange + 1));
            T value = T.CreateChecked(i % 2 == 0 ? magnitude : -magnitude);
            string token = value.ToString(i % 4 == 0 ? "E" : "R", CultureInfo.InvariantCulture);

            if (i % 5 == 0 && token[0] != '-')
                token = "+" + token;

            values[i] = token;
        }

        values[0] = "0.0";
        values[1] = "-0.0";
        values[2] = "+00012.50";
        values[3] = "-0.125";
        return values;
    }
}