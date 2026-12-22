using System.Numerics;
using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Presentation.Statistics;
using Genbox.FastData.Library.Analysis.Enums;
using Genbox.FastData.Library.Analysis.Modeling;
using Genbox.FastData.Library.Analysis.Reports;
using Genbox.FastData.Library.Analysis.Stats;
using Microsoft.CodeAnalysis.CSharp;
using static Genbox.FastData.Analyzer.UI.Presentation.Charts.AnalyzerChartFactory;

namespace Genbox.FastData.Analyzer.UI.Features.Summary;

internal static class SummaryProjector
{
    public static SummaryTabData CreateData<T>(int inputCount, IntAnalysisReport<T> analysis)
        where T : struct, IBinaryInteger<T>, IFormattable
    {
        int uniqueCount = analysis.Values.Count;
        double minimum = double.CreateTruncating(analysis.Values.Min);
        double span = analysis.Range;
        SummaryCardViewModel[] cards = CreateNumericCards(uniqueCount, inputCount,
            Compact(minimum, analysis.Values.Min.ToInvariant("N0")),
            Compact(double.CreateTruncating(analysis.Values.Max), analysis.Values.Max.ToInvariant("N0")), null,
            Compact(span, analysis.Range.ToInvariant("N0")),
            Compact((double)analysis.Values.Mean, analysis.Values.Mean.ToInvariant("N2")),
            Compact((double)analysis.Values.Median, analysis.Values.Median.ToInvariant("N2")),
            GetPosition((double)analysis.Values.Mean, minimum, span), GetPosition((double)analysis.Values.Median, minimum, span));

        SummaryStatGroupViewModel[] groups = CreateSummaryStatGroups(analysis);
        return new SummaryTabData(groups, cards, [groups[1].Stats[0], groups[0].Stats[0]], analysis.Models.SelectedModel.RecognitionScore);
    }

    public static SummaryTabData CreateData<T>(int inputCount, FloatAnalysisReport<T> analysis)
        where T : struct, IFloatingPointIeee754<T>, IFormattable
    {
        int uniqueCount = analysis.Values.Count;
        ModelFit selectedModel = analysis.Models.SelectedModel;
        (string minimum, string maximum) = AnalyzerNumberFormat.FormatFloatingPointRange(analysis.Values.Min, analysis.Values.Max);

        SummaryStatGroupViewModel[] groups =
        [
            new SummaryStatGroupViewModel("Model",
            [
                new SummaryStatViewModel("Selected model", FormatModelType(selectedModel.Type)),
                new SummaryStatViewModel("Confidence", selectedModel.RecognitionScore.ToInvariant("P2")),
                new SummaryStatViewModel("Error", (1.0d - selectedModel.Score).ToInvariant("N2"))
            ], true),
            new SummaryStatGroupViewModel("Continuous spread",
            [
                new SummaryStatViewModel("Bucket randomness", analysis.Buckets.NormalizedEntropy.ToInvariant("P2"))
            ], true),
            new SummaryStatGroupViewModel("Normalized gaps",
            [
                new SummaryStatViewModel("Count", (analysis.Values.Count - 1).ToInvariant("N0")),
                new SummaryStatViewModel("Smallest", analysis.Gaps.Min.ToInvariant("G6")),
                new SummaryStatViewModel("Average", analysis.Gaps.Mean.ToInvariant("G6")),
                new SummaryStatViewModel("Largest", analysis.Gaps.Max.ToInvariant("G6")),
                new SummaryStatViewModel("Std. dev.", analysis.Gaps.StandardDeviation.ToInvariant("G6")),
                new SummaryStatViewModel("Randomness", analysis.Gaps.NormalizedEntropy.ToInvariant("P2"))
            ])
        ];

        double minimumValue = double.CreateTruncating(analysis.Values.Min);
        double spanValue = double.CreateTruncating(analysis.Values.Max) - minimumValue;
        SummaryCardViewModel[] cards = CreateNumericCards(uniqueCount, inputCount,
            Compact(minimumValue, minimum), Compact(double.CreateTruncating(analysis.Values.Max), maximum),
            $"{AnalyzerNumberFormat.FormatFloatingPointExact(analysis.Values.Min)} – {AnalyzerNumberFormat.FormatFloatingPointExact(analysis.Values.Max)}",
            Compact(spanValue, AnalyzerNumberFormat.FormatFloatingPoint(analysis.Values.Max - analysis.Values.Min)),
            Compact(double.CreateTruncating(analysis.Values.Mean), AnalyzerNumberFormat.FormatFloatingPoint(analysis.Values.Mean)),
            Compact(double.CreateTruncating(analysis.Values.Median), AnalyzerNumberFormat.FormatFloatingPoint(analysis.Values.Median)),
            GetPosition(double.CreateTruncating(analysis.Values.Mean), minimumValue, spanValue), GetPosition(double.CreateTruncating(analysis.Values.Median), minimumValue, spanValue));

        return new SummaryTabData(groups, cards, [groups[0].Stats[0]], selectedModel.RecognitionScore);
    }

    public static SummaryTabData CreateData(int inputCount, StringAnalysisReport analysis)
    {
        StringValueStats values = analysis.Values;
        SummaryStatGroupViewModel[] groups =
        [
            new SummaryStatGroupViewModel("Lengths",
            [
                new SummaryStatViewModel("UTF-16 code units", FormatLengthStats(analysis.Utf16CodeUnits)),
                new SummaryStatViewModel("UTF-8 bytes", FormatLengthStats(analysis.Utf8Bytes)),
                new SummaryStatViewModel("Unicode scalars", FormatLengthStats(analysis.UnicodeScalars)),
                new SummaryStatViewModel("Common prefix UTF-16 code units", analysis.CommonPrefixUtf16CodeUnits.ToInvariant("N0")),
                new SummaryStatViewModel("Common suffix UTF-16 code units", analysis.CommonSuffixUtf16CodeUnits.ToInvariant("N0"))
            ]),
            new SummaryStatGroupViewModel("Characters",
            [
                new SummaryStatViewModel("Unicode scalars", analysis.Characters.TotalCount.ToInvariant("N0")),
                new SummaryStatViewModel("ASCII", analysis.Characters.AsciiRatio.ToInvariant("P2")),
                new SummaryStatViewModel("Letters", analysis.Characters.LetterRatio.ToInvariant("P2")),
                new SummaryStatViewModel("Digits", analysis.Characters.DigitRatio.ToInvariant("P2")),
                new SummaryStatViewModel("Whitespace", analysis.Characters.WhiteSpaceRatio.ToInvariant("P2")),
                new SummaryStatViewModel("Symbols", analysis.Characters.SymbolRatio.ToInvariant("P2"))
            ])
        ];

        SummaryCardViewModel[] cards = CreateStringCards(inputCount, values, analysis.Utf8Bytes);
        return new SummaryTabData(groups, cards, [])
        {
            ChartTitle = "UTF-8 length overview",
            ChartSubtitle = "String lengths in bytes across their sorted positions.",
            ChartValueLabel = "UTF-8 bytes"
        };
    }

    private static SummaryCardViewModel[] CreateNumericCards(int uniqueCount, int inputCount,
                                                             CardNumber minimum, CardNumber maximum, string? exactRange, CardNumber span,
                                                             CardNumber average, CardNumber median, double? averagePosition, double? medianPosition) =>
    [
        CreateUniqueCard(uniqueCount, inputCount),
        CreateDuplicatesCard(inputCount - uniqueCount, inputCount),
        new SummaryCardViewModel("Range", $"{minimum.Display} – {maximum.Display}", $"Span {span.Display}",
            exactRange ?? (minimum.IsShortened || maximum.IsShortened ? $"{minimum.Full} – {maximum.Full}" : null))
        {
            DetailToolTip = span.IsShortened ? $"Span {span.Full}" : null
        },
        new SummaryCardViewModel("Average", average.Display, $"Median {median.Display}", average.ToolTip)
        {
            DetailToolTip = median.IsShortened ? $"Median {median.Full}" : null,
            PrimaryMarker = averagePosition,
            SecondaryMarker = medianPosition,
            PrimaryLabel = "Average",
            SecondaryLabel = "Median",
            RangeStart = minimum.Display,
            RangeStartToolTip = minimum.ToolTip,
            RangeEnd = maximum.Display,
            RangeEndToolTip = maximum.ToolTip
        }
    ];

    private static SummaryCardViewModel[] CreateStringCards(int inputCount, StringValueStats values, StringLengthStats lengths) =>
    [
        CreateUniqueCard(values.Count, inputCount),
        CreateDuplicatesCard(inputCount - values.Count, inputCount),
        new SummaryCardViewModel("Ordinal range", SymbolDisplay.FormatLiteral(values.Min, true), $"to {SymbolDisplay.FormatLiteral(values.Max, true)}"),
        new SummaryCardViewModel("Average UTF-8 bytes", lengths.Average.ToInvariant("N2"),
            $"Lengths {lengths.Min.ToInvariant("N0")} – {lengths.Max.ToInvariant("N0")} bytes")
        {
            PrimaryMarker = GetPosition(lengths.Average, lengths.Min, lengths.Max - lengths.Min),
            PrimaryLabel = "Average length",
            RangeStart = lengths.Min.ToInvariant("N0"),
            RangeEnd = lengths.Max.ToInvariant("N0")
        }
    ];

    private static SummaryCardViewModel CreateUniqueCard(int uniqueCount, int inputCount)
    {
        CardNumber unique = Compact(uniqueCount);
        CardNumber input = Compact(inputCount);
        return new SummaryCardViewModel("Unique", unique.Display, $"of {input.Display} values", unique.ToolTip)
        {
            DetailToolTip = input.IsShortened ? $"of {input.Full} values" : null,
            Share = uniqueCount / (double)inputCount
        };
    }

    private static SummaryCardViewModel CreateDuplicatesCard(int duplicateCount, int inputCount)
    {
        CardNumber duplicates = Compact(duplicateCount);
        return new SummaryCardViewModel("Duplicates", duplicates.Display,
            $"{(duplicateCount / (double)inputCount).ToInvariant("P1")} of values", duplicates.ToolTip)
        {
            Share = duplicateCount / (double)inputCount,
            IsAttentionShare = true
        };
    }

    private static CardNumber Compact(int count) => Compact(count, count.ToInvariant("N0"));

    private static CardNumber Compact(double value, string full) => new CardNumber(AnalyzerNumberFormat.FormatCompact(value) ?? full, full);

    /// <summary>Relative position of a value within a range, or the middle when the range is empty.</summary>
    private static double? GetPosition(double value, double minimum, double span) => (double.IsFinite(value) && double.IsFinite(span)) switch
    {
        false => null,
        true when span <= 0.0d => 0.5d,
        true => Math.Clamp((value - minimum) / span, 0.0d, 1.0d)
    };

    private static SummaryStatGroupViewModel[] CreateSummaryStatGroups<T>(IntAnalysisReport<T> analysis)
    {
        ModelFit selectedModel = analysis.Models.SelectedModel;
        return
        [
            new SummaryStatGroupViewModel("Model",
            [
                new SummaryStatViewModel("Selected model", FormatModelType(selectedModel.Type), CreateModelHelpText(analysis, selectedModel)),
                new SummaryStatViewModel("Confidence", selectedModel.RecognitionScore.ToInvariant("P2")),
                new SummaryStatViewModel("Error", (1.0d - selectedModel.Score).ToInvariant("N2"))
            ], true),
            new SummaryStatGroupViewModel("Spread",
            [
                new SummaryStatViewModel("Pattern", FormatSpatialSpread(analysis.Structure.SpatialSpread), CreateSpatialSpreadHelpText(analysis.Distribution.MaximumQuantileDeviation, analysis.Distribution.OccupancyDispersion)),
                new SummaryStatViewModel("Density", analysis.Density.ToInvariant("P2")),
                new SummaryStatViewModel("Bucket randomness", analysis.Distribution.NormalizedEntropy.ToInvariant("P2"))
            ], true),
            new SummaryStatGroupViewModel("Gaps",
            [
                new SummaryStatViewModel("Pattern", FormatGapPattern(analysis.Structure.GapPattern, analysis.Gaps), CreateGapPatternHelpText(analysis.Gaps)),
                new SummaryStatViewModel("Count", analysis.Gaps.Count.ToInvariant("N0")),
                new SummaryStatViewModel("Smallest", analysis.Gaps.Min.ToInvariant("N0")),
                new SummaryStatViewModel("Average", analysis.Gaps.Mean.ToInvariant("N2")),
                new SummaryStatViewModel("Largest", analysis.Gaps.Max.ToInvariant("N0")),
                new SummaryStatViewModel("Std. dev.", analysis.Gaps.StandardDeviation.ToInvariant("N2")),
                new SummaryStatViewModel("Randomness", analysis.Gaps.NormalizedEntropy.ToInvariant("P2"), ValueToolTip: FormatEntropyEstimationMode(analysis.Gaps.EntropyStats.Mode))
            ]),
            new SummaryStatGroupViewModel("Ranges",
            [
                new SummaryStatViewModel("Structure", FormatRangeStructure(analysis.Structure.RangeStructure), CreateRangeStructureHelpText(analysis.MultiValueRangeRatio, analysis.Ranges.Mean)),
                new SummaryStatViewModel("Count", analysis.Ranges.Count.ToInvariant("N0")),
                new SummaryStatViewModel("Smallest", analysis.Ranges.Min.ToInvariant("N0")),
                new SummaryStatViewModel("Average", analysis.Ranges.Mean.ToInvariant("N2")),
                new SummaryStatViewModel("Largest", analysis.Ranges.Max.ToInvariant("N0")),
                new SummaryStatViewModel("Std. dev.", analysis.Ranges.StandardDeviation.ToInvariant("N2")),
                new SummaryStatViewModel("Randomness", analysis.Ranges.NormalizedEntropy.ToInvariant("P2"))
            ]),
            new SummaryStatGroupViewModel("Bits",
            [
                new SummaryStatViewModel("Structure", FormatBitStructure(analysis.Structure.BitStructure), CreateBitStructureHelpText(analysis.Bits)),
                new SummaryStatViewModel("Alignment", analysis.Bits.TrailingZeroAlignment.ToInvariant("N0") + (analysis.Bits.TrailingZeroAlignment == 1 ? " trailing zero" : " trailing zeros")),
                new SummaryStatViewModel("Constant", analysis.Bits.ConstantBitRatio.ToInvariant("P2")),
                new SummaryStatViewModel("Low-bit randomness", analysis.Bits.NormalizedLowBitsEntropy.ToInvariant("P2"))
            ])
        ];
    }

    private static string FormatSpatialSpread(SpatialSpreadType type) => type switch
    {
        SpatialSpreadType.UniformSpread => "Uniform spread",
        SpatialSpreadType.Clustered => "Clustered",
        SpatialSpreadType.Mixed => "Mixed",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown spatial spread type.")
    };

    private static string CreateSpatialSpreadHelpText(double maximumQuantileDeviation, double occupancyDispersion) => $"""
                                                                                                                       Describes how evenly unique values occupy their numeric span.

                                                                                                                       Evidence:
                                                                                                                       Maximum quantile deviation: {maximumQuantileDeviation.ToInvariant("P2")}
                                                                                                                       Occupancy dispersion: {occupancyDispersion.ToInvariant("N2")}
                                                                                                                       """;

    private static string FormatGapPattern(GapPatternType type, IntGapStats stats) => type switch
    {
        GapPatternType.Constant => "Constant",
        GapPatternType.PiecewiseConstant => "Piecewise constant",
        GapPatternType.Periodic => $"Periodic (period {stats.DominantCycleLength.ToInvariant("N0")})",
        GapPatternType.Irregular => "Irregular",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown gap pattern type.")
    };

    private static string CreateGapPatternHelpText(IntGapStats stats) => $"""
                                                                          Describes repetition and variation in adjacent value gaps.

                                                                          Evidence:
                                                                          Cycle match: {stats.CycleMatchRatio.ToInvariant("P2")}
                                                                          Coefficient of variation: {stats.CoefficientOfVariation.ToInvariant("N2")}
                                                                          """;

    private static string FormatEntropyEstimationMode(EntropyEstimationMode mode) => mode switch
    {
        EntropyEstimationMode.Exact => "Exact gap entropy",
        EntropyEstimationMode.HashedBuckets => "Estimated from hashed gap buckets",
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown entropy estimation mode.")
    };

    private static string FormatRangeStructure(RangeStructureType type) => type switch
    {
        RangeStructureType.DenseRanges => "Dense ranges",
        RangeStructureType.Sparse => "Sparse",
        RangeStructureType.Mixed => "Mixed",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown range structure type.")
    };

    private static string CreateRangeStructureHelpText(double multiValueRangeRatio, double averageRangeSize) => $"""
                                                                                                                 Describes how unique values form consecutive runs.

                                                                                                                 Evidence:
                                                                                                                 Multi-value range coverage: {multiValueRangeRatio.ToInvariant("P2")}
                                                                                                                 Average run length: {averageRangeSize.ToInvariant("N2")}
                                                                                                                 """;

    private static string FormatBitStructure(BitStructureType type)
    {
        if (type == BitStructureType.None)
            return "None";

        List<string> labels = new List<string>(3);

        if (type.HasFlag(BitStructureType.Alignment))
            labels.Add("Alignment");

        if (type.HasFlag(BitStructureType.FixedBits))
            labels.Add("Fixed bits");

        if (type.HasFlag(BitStructureType.LowBitPattern))
            labels.Add("Low-bit pattern");

        return string.Join(", ", labels);
    }

    private static string CreateBitStructureHelpText(IntBitStats stats) => $"""
                                                                            Describes independent alignment, fixed-bit, and low-bit patterns.

                                                                            Evidence:
                                                                            Trailing zero alignment: {stats.TrailingZeroAlignment.ToInvariant("N0")}
                                                                            Constant-bit ratio: {stats.ConstantBitRatio.ToInvariant("P2")}
                                                                            Low-bit randomness: {stats.NormalizedLowBitsEntropy.ToInvariant("P2")}
                                                                            """;

    private static string CreateModelHelpText<T>(IntAnalysisReport<T> analysis, ModelFit model)
    {
        string explanation = model.Type switch
        {
            ModelType.Linear => "Linear means values are best explained by a near-straight trend by index, usually a stable stride or slowly changing offset.",
            ModelType.PiecewiseLinear => "Piecewise linear means values are best explained by multiple locally linear runs rather than one global trend.",
            ModelType.Exponential => "Exponential means values are best explained by multiplicative growth or decay, producing a near-linear trend after a logarithmic transform.",
            ModelType.PowerLaw => "Power law means values are best explained by scale-dependent growth, producing a near-linear trend on log-log axes.",
            ModelType.UniformRandom => "Uniform random means entropy is high and no stronger structural model explains the values better.",
            ModelType.BitPattern => "Bit pattern means fixed, aligned, or low-bit structure explains the values better than a numeric trend.",
            ModelType.DenseRanges => "Dense ranges means consecutive ranges explain the values better than a global numeric trend.",
            ModelType.PeriodicGaps => "Periodic gaps means an adjacent-gap cycle repeats strongly enough to beat the other model candidates.",
            ModelType.Other => "Other means no candidate model reached enough confidence to be treated as the main explanation.",
            _ => throw new ArgumentOutOfRangeException(nameof(model), model.Type, "Unknown numeric model type.")
        };

        return $"""
                {explanation}

                Evidence:
                Confidence: {model.RecognitionScore.ToInvariant("P2")}
                Error: {(1.0d - model.Score).ToInvariant("N2")}
                {CreateModelEvidenceText(analysis, model.Type)}

                Model confidences:
                {CreateModelConfidencesText(analysis.Models)}
                """;
    }

    private static string CreateModelConfidencesText(ModelFitSet models)
    {
        ReadOnlySpan<ModelFit> candidates = models.Candidates;
        string[] confidences = new string[candidates.Length];

        for (int i = 0; i < candidates.Length; i++)
            confidences[i] = $"{FormatModelType(candidates[i].Type)}: {candidates[i].RecognitionScore.ToInvariant("P2")}";

        return string.Join('\n', confidences);
    }

    private static string CreateModelEvidenceText<T>(IntAnalysisReport<T> analysis, ModelType type) => type switch
    {
        ModelType.Linear =>
            $"""
             Average gap: {analysis.Gaps.Mean.ToInvariant("N2")}
             Gap std. dev.: {analysis.Gaps.StandardDeviation.ToInvariant("N2")}
             Gap randomness: {analysis.Gaps.NormalizedEntropy.ToInvariant("P2")}
             Arithmetic progression: {(analysis.Gaps.IsArithmeticProgression ? "Yes" : "No")}
             """,
        ModelType.PiecewiseLinear =>
            $"""
             Repeated gap runs: {analysis.Gaps.RepeatedGapRunCount.ToInvariant("N0")}
             Repeated gap share: {(analysis.Gaps.Count == 0 ? 0d : analysis.Gaps.RepeatedGapCount / (double)analysis.Gaps.Count).ToInvariant("P2")}
             Gap randomness: {analysis.Gaps.NormalizedEntropy.ToInvariant("P2")}
             """,
        ModelType.Exponential =>
            $"""
             First gap: {analysis.Gaps.First.ToInvariant("N0")}
             Last gap: {analysis.Gaps.Last.ToInvariant("N0")}
             Largest gap is last: {(analysis.Gaps.Last == analysis.Gaps.Max ? "Yes" : "No")}
             """,
        ModelType.PowerLaw =>
            $"""
             First gap: {analysis.Gaps.First.ToInvariant("N0")}
             Last gap: {analysis.Gaps.Last.ToInvariant("N0")}
             Largest gap: {analysis.Gaps.Max.ToInvariant("N0")}
             """,
        ModelType.UniformRandom =>
            $"""
             Bucket randomness: {analysis.Distribution.NormalizedEntropy.ToInvariant("P2")}
             Gap randomness: {analysis.Gaps.NormalizedEntropy.ToInvariant("P2")}
             Low-bit randomness: {analysis.Bits.NormalizedLowBitsEntropy.ToInvariant("P2")}
             Density: {analysis.Density.ToInvariant("P2")}
             """,
        ModelType.BitPattern =>
            $"""
             Variable bits: {analysis.Bits.VariableBitCount.ToInvariant("N0")}
             Trailing zero alignment: {analysis.Bits.TrailingZeroAlignment.ToInvariant("N0")}
             Low-bit randomness: {analysis.Bits.NormalizedLowBitsEntropy.ToInvariant("P2")}
             Delta-bit randomness: {analysis.NormalizedDeltaBitEntropy.ToInvariant("P2")}
             """,
        ModelType.DenseRanges =>
            $"""
             Multi-value range coverage: {analysis.MultiValueRangeRatio.ToInvariant("P2")}
             Average range size: {analysis.Ranges.Mean.ToInvariant("N2")}
             Range count: {analysis.Ranges.Count.ToInvariant("N0")}
             Density: {analysis.Density.ToInvariant("P2")}
             """,
        ModelType.PeriodicGaps =>
            $"""
             Dominant period: {analysis.Gaps.DominantCycleLength.ToInvariant("N0")}
             Cycle match: {analysis.Gaps.CycleMatchRatio.ToInvariant("P2")}
             Adjacent match: {analysis.Gaps.AdjacentMatchRatio.ToInvariant("P2")}
             Gap std. dev.: {analysis.Gaps.StandardDeviation.ToInvariant("N2")}
             """,
        ModelType.Other =>
            $"""
             Density: {analysis.Density.ToInvariant("P2")}
             Average gap: {analysis.Gaps.Mean.ToInvariant("N2")}
             Gap std. dev.: {analysis.Gaps.StandardDeviation.ToInvariant("N2")}
             Gap randomness: {analysis.Gaps.NormalizedEntropy.ToInvariant("P2")}
             """,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown numeric model type.")
    };

    private static string FormatLengthStats(StringLengthStats stats) => $"{stats.Min.ToInvariant("N0")} - {stats.Max.ToInvariant("N0")} (avg. {stats.Average.ToInvariant("N2")})";

    /// <summary>A number as shown on a card, with its full form for the tooltip when the two differ.</summary>
    private readonly record struct CardNumber(string Display, string Full)
    {
        public bool IsShortened => !string.Equals(Display, Full, StringComparison.Ordinal);
        public string? ToolTip => IsShortened ? Full : null;
    }
}