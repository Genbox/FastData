using System.Globalization;
using System.Numerics;
using Genbox.FastData.Library.Import.Enums;

namespace Genbox.FastData.Analyzer.UI.Analysis;

/// <summary>Culture-invariant formatting shared by every Analyzer view.</summary>
internal static class AnalyzerNumberFormat
{
    private static readonly string[] _byteUnits = ["B", "KiB", "MiB", "GiB", "TiB"];
    private static readonly (double Unit, string Suffix)[] _compactUnits = [(1e6, "M"), (1e9, "B"), (1e12, "T")];
    private static readonly (double Nanoseconds, string Suffix)[] _durationUnits = [(1e9, "s"), (1e6, "ms"), (1e3, "µs"), (1, "ns")];

    public static string ToInvariant<T>(this T value, string format) where T : IFormattable => value.ToString(format, CultureInfo.InvariantCulture);

    /// <summary>Formats values of one million or more with a short suffix (9.87M, 1.2B); returns null for smaller values, which are shown in full.</summary>
    public static string? FormatCompact(double value)
    {
        double magnitude = Math.Abs(value);

        if (!double.IsFinite(value) || magnitude < _compactUnits[0].Unit)
            return null;

        foreach ((double unit, string suffix) in _compactUnits)
        {
            double scaled = magnitude / unit;
            string format = scaled switch
            {
                >= 100.0d => "0",
                >= 10.0d => "0.#",
                _ => "0.##"
            };

            string text = scaled.ToInvariant(format);

            // 999.6M rounds to "1000M", which belongs in the next unit; past trillions use E-notation.
            if (double.Parse(text, CultureInfo.InvariantCulture) >= 1000.0d)
                continue;

            return (value < 0.0d ? "-" : string.Empty) + text + suffix;
        }

        return value.ToInvariant("0.##E+0");
    }

    /// <summary>Formats a "start - end" range with short numbers; <c>Exact</c> holds the full range only when something was shortened.</summary>
    public static (string Display, string? Exact) FormatCompactRange(double start, string fullStart, double end, string fullEnd)
    {
        string? shortStart = FormatCompact(start);
        string? shortEnd = FormatCompact(end);
        string full = $"{fullStart} - {fullEnd}";
        if (shortStart == null && shortEnd == null)
            return (full, null);

        string display = $"{shortStart ?? fullStart} - {shortEnd ?? fullEnd}";
        return (display, full);
    }

    public static string FormatEncoding(TextEncoding encoding) => encoding switch
    {
        TextEncoding.Utf8 => "UTF-8",
        TextEncoding.Utf16LittleEndian => "UTF-16 LE",
        TextEncoding.Utf16BigEndian => "UTF-16 BE",
        TextEncoding.Utf32LittleEndian => "UTF-32 LE",
        TextEncoding.Utf32BigEndian => "UTF-32 BE",
        _ => "Unknown"
    };

    /// <summary>Formats a byte count in the largest fitting binary unit; whole bytes are always shown in full.</summary>
    public static string FormatBytes(double bytes, string format = "N2")
    {
        int unit = 0;
        string text = bytes.ToInvariant("N0");

        // 1,048,575 B rounds to "1,024.00 KiB", which belongs in the next unit.
        while (unit < _byteUnits.Length - 1 && double.Parse(text, CultureInfo.InvariantCulture) >= 1024.0d)
        {
            bytes /= 1024.0d;
            text = bytes.ToInvariant(format);
            unit++;
        }

        return $"{text} {_byteUnits[unit]}";
    }

    /// <summary>Formats a duration in the largest fitting unit from nanoseconds to seconds.</summary>
    public static string FormatDuration(double nanoseconds, string format = "N2")
    {
        string text = string.Empty;
        string suffix = string.Empty;

        // Try units from the smallest up: 999,999 ns rounds to "1,000.00 µs", which belongs in the next unit.
        for (int i = _durationUnits.Length - 1; i >= 0; i--)
        {
            (double unit, suffix) = _durationUnits[i];
            text = (nanoseconds / unit).ToInvariant(format);

            if (Math.Abs(double.Parse(text, CultureInfo.InvariantCulture)) < 1000.0d)
                break;
        }

        return $"{text} {suffix}";
    }

    /// <summary>Removes the generic arity suffix from a CLR type name, as in "HashTableContext`2".</summary>
    public static string StripGenericArity(string name)
    {
        int arity = name.IndexOf('`', StringComparison.Ordinal);
        return arity < 0 ? name : name[..arity];
    }

    public static string FormatFloatingPoint<T>(T value) where T : IFloatingPointIeee754<T>, IFormattable => value.ToInvariant("G6");

    public static string FormatFloatingPointExact<T>(T value) where T : IFloatingPointIeee754<T>, IFormattable => value.ToInvariant($"G{GetMaximumFloatingPointPrecision<T>()}");

    public static string GetFloatingPointDisplayFormat<T>(T minimum, T maximum) where T : IFloatingPointIeee754<T>, IFormattable => SelectFloatingPointDisplayFormat(minimum, maximum, GetMaximumFloatingPointPrecision<T>(), "R");

    public static (string Minimum, string Maximum) FormatFloatingPointRange<T>(T minimum, T maximum) where T : IFloatingPointIeee754<T>, IFormattable
    {
        string format = GetFloatingPointDisplayFormat(minimum, maximum);
        return (minimum.ToInvariant(format), maximum.ToInvariant(format));
    }

    public static (string Minimum, string Maximum) FormatFloatingPointRange<T>(double minimum, double maximum)
        where T : IFloatingPointIeee754<T>, IFormattable
    {
        int maximumPrecision = GetMaximumFloatingPointPrecision<T>();
        string format = SelectFloatingPointDisplayFormat(minimum, maximum, maximumPrecision, $"G{maximumPrecision}");
        return (minimum.ToInvariant(format), maximum.ToInvariant(format));
    }

    private static string SelectFloatingPointDisplayFormat<T>(T minimum, T maximum, int maximumPrecision, string fallbackFormat) where T : IFormattable
    {
        if (EqualityComparer<T>.Default.Equals(minimum, maximum))
            return "G6";

        for (int precision = 6; precision <= maximumPrecision; precision++)
        {
            string format = $"G{precision}";
            if (!string.Equals(minimum.ToInvariant(format), maximum.ToInvariant(format), StringComparison.Ordinal))
                return format;
        }

        return fallbackFormat;
    }

    private static int GetMaximumFloatingPointPrecision<T>() where T : IFloatingPointIeee754<T> => typeof(T) == typeof(float) ? 9 : 17;
}