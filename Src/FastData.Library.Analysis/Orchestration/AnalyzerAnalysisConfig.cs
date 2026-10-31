using System.ComponentModel.DataAnnotations;
using Genbox.FastData.Library.Analysis.Metadata;

namespace Genbox.FastData.Library.Analysis.Orchestration;

public sealed class AnalyzerAnalysisConfig
{
    private const long DefaultBudgetFloorBytes = 512L * 1024L * 1024L;
    private const long ConstrainedBudgetFloorBytes = 128L * 1024L * 1024L;
    private const long FixedWorkingSetAllowanceBytes = 16L * 1024L * 1024L;

    /// <summary>
    /// Gets the maximum conservative peak-memory estimate accepted before loading typed values. The default is one
    /// quarter of the GC-reported available memory with a 128 MiB target floor that never exceeds the reported
    /// limit. A 512 MiB fallback is used only when the runtime does not report an available-memory limit.
    /// </summary>
    [Range(typeof(long), "1", "9223372036854775807")]
    public long PeakMemoryBudgetBytes { get; init; } = CreateDefaultPeakMemoryBudget();

    /// <summary>Estimates the peak memory for analyzing <paramref name="valueCount" /> values of <paramref name="typeCode" />, read from <paramref name="sourceBytes" /> bytes of text.</summary>
    public static long EstimatePeakMemoryBytes(TypeCode typeCode, long valueCount, long sourceBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(valueCount);

        AnalyzerTypeMetadata metadata = AnalyzerTypeMetadata.Get(typeCode);
        Int128 variableBytes;

        if (metadata.Category == AnalyzerValueCategory.String)
        {
            // Allow three times the source bytes for decoded text/frequency storage, plus two reference slots and a
            // conservative 64-byte per-value allowance for string, dictionary-entry, and array overhead. Ordinal sorting
            // adds a 24-byte (prefix, index) entry and one more reference slot per value.
            long perValueBytes = 64L + 24L + (3L * IntPtr.Size);
            variableBytes = ((Int128)Math.Max(0L, sourceBytes) * 3L) + ((Int128)valueCount * perValueBytes);
        }
        else
        {
            // Peak numeric ownership includes the raw typed values, a worst-case unique copy, and one additional
            // primitive/count-sized allowance for the radix sort buffer and analyzer working storage. Floating-point
            // sorting also holds an array of order-preserving keys.
            int sortArrays = metadata.Category is AnalyzerValueCategory.Float32 or AnalyzerValueCategory.Float64 ? 2 : 1;
            long perValueBytes = ((2L + sortArrays) * metadata.PrimitiveWidthBytes) + sizeof(int);
            variableBytes = (Int128)valueCount * perValueBytes;
        }

        return long.CreateSaturating(FixedWorkingSetAllowanceBytes + variableBytes);
    }

    private static long CreateDefaultPeakMemoryBudget()
    {
        long availableBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;

        if (availableBytes <= 0)
            return DefaultBudgetFloorBytes;

        long derivedBudget = Math.Max(ConstrainedBudgetFloorBytes, availableBytes / 4L);
        return Math.Min(availableBytes, derivedBudget);
    }
}