using System.Globalization;
using System.Numerics;

namespace Genbox.FastData.Library.Import.Benchmarks.Code;

internal static class IntegerBenchmarkData
{
    internal static string[] CreateValues<T>(int count) where T : IBinaryInteger<T>, IMinMaxValue<T>
    {
        BigInteger minimum = BigInteger.CreateChecked(T.MinValue);
        BigInteger maximum = BigInteger.CreateChecked(T.MaxValue);
        BigInteger range = (maximum - minimum) + BigInteger.One;
        Random random = new Random(5071);
        Span<byte> bytes = stackalloc byte[8];
        string[] values = new string[count];

        for (int i = 0; i < values.Length; i++)
        {
            random.NextBytes(bytes);
            BigInteger value = i switch
            {
                0 => minimum,
                1 => maximum,
                2 => BigInteger.Zero,
                _ => minimum + (new BigInteger(bytes, true) % range)
            };

            if (i > 2 && i % 4 == 0)
                value %= 10;

            string sign = i % 5 == 0 ? "+" : string.Empty;
            if (value.Sign < 0)
                sign = "-";

            string zeroes = i % 8 == 3 ? new string('0', 1 + (i % 5)) : string.Empty;
            values[i] = sign + zeroes + BigInteger.Abs(value).ToString(CultureInfo.InvariantCulture);
        }

        return values;
    }
}