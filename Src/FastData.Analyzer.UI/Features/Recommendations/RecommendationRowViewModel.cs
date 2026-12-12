using System.Globalization;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Benchmarking;
using Genbox.FastData.Enums;

namespace Genbox.FastData.Analyzer.UI.Features.Recommendations;

internal sealed partial class RecommendationRowViewModel : ObservableObject
{
    private readonly string _reason;

    internal RecommendationRowViewModel(BenchmarkPlanResult plan, StructureType structureType, RecommendationTier tier, string reason, bool isDefault, string fitReason = "", string? structureName = null)
    {
        PlanDetails = new RecommendationPlanDetails(plan);
        StructureType = structureType;
        Tier = tier;
        _reason = reason;
        FitReason = fitReason;
        IsDefault = isDefault;
        IsApproximate = plan.IsApproximate;
        StructureName = structureName ?? FormatStructure(structureType);
        StructureDetail = !isDefault && plan.RequestedStructureId != structureType ? $"Generated: {FormatStructure(structureType)}" : string.Empty;
    }

    /// <summary>The tab's command that measures a row; it takes this row as its parameter.</summary>
    public ICommand? RunBenchmarkCommand { get; internal init; }

    /// <summary>The tab's command that shows a row's generated code; it takes this row as its parameter.</summary>
    public ICommand? ViewGeneratedCodeCommand { get; internal init; }

    internal Action? AvailabilityChanged { get; init; }

    public bool IsSupported => Plan.IsApplicable;
    public string MemoryDisplayText => IsSupported ? PlanDetails.GeneratedSizeText : "—";
    public string TimingDisplayText => IsSupported ? MeasurementDetails.BenchmarkStatusText : "—";

    internal BenchmarkPlanResult Plan => PlanDetails.Source;
    internal StructureType StructureType { get; }
    internal StructureType RequestedStructure => IsDefault ? StructureType.Auto : StructureType;
    internal RecommendationTier Tier { get; }
    internal BenchmarkResult? BenchmarkResult => MeasurementDetails.Result;
    internal bool HasCompleteMemory => IsSupported && Plan.MemoryUsage?.IsComplete() == true;
    internal long GeneratedBytes => Plan.MemoryUsage?.EstimatedDataBytes ?? 0;
    internal double? CorrectedNanosecondsPerQuery => BenchmarkResult?.Execution?.CorrectedNanosecondsPerQuery;
    public RecommendationPlanDetails PlanDetails { get; private set; }
    public RecommendationMeasurementDetails MeasurementDetails { get; private set; } = RecommendationMeasurementDetails.Empty;
    public string StructureName { get; private set; }
    public string StructureDetail { get; }
    public bool HasStructureDetail => StructureDetail.Length > 0;
    public bool IsPromising => IsSupported && Tier == RecommendationTier.Promising;
    public string Reason => Plan.InapplicableReason ?? _reason;

    /// <summary>Why the analysis evidence suits this structure; empty when nothing specific matched.</summary>
    public string FitReason { get; }

    public bool IsDefault { get; }
    public bool IsApproximate { get; }
    public string ApproximationWarning => IsApproximate ? "Approximate membership: false positives are possible. Approximate candidates are excluded from exact rankings." : string.Empty;

    [ObservableProperty]
    public partial bool IsBenchmarking { get; internal set; }

    [ObservableProperty]
    public partial bool IsFastest { get; private set; }

    [ObservableProperty]
    public partial bool IsSmallest { get; private set; }

    [ObservableProperty]
    public partial bool IsParetoOptimal { get; private set; }

    /// <summary>Estimated lookup-data memory usage relative to the other candidates on a log scale, 0–1.</summary>
    [ObservableProperty]
    public partial double SizeBar { get; private set; }

    /// <summary>Corrected time per query relative to the slowest measured candidate, 0–1.</summary>
    [ObservableProperty]
    public partial double TimeBar { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EfficiencyText))]
    public partial double? Efficiency { get; private set; }

    public string EfficiencyText => Efficiency?.ToInvariant("P1") ?? "—";
    public static string EfficiencyDescription => "Higher is better: best (logical bytes × measured time/query) divided by this structure's (logical bytes × measured time/query). The best scores 100%. Only exact structures with complete, positive memory and timing estimates are scored for the selected workload.";

    public string EarlyExitCountText => PlanDetails.EarlyExits.Count.ToString(CultureInfo.InvariantCulture);

    /// <summary>A row for a candidate that could not be planned.</summary>
    internal static RecommendationRowViewModel Unavailable(string structureName, string reason, StructureType structure = StructureType.Auto) =>
        new RecommendationRowViewModel(BenchmarkPlanResult.Inapplicable(structure, reason), structure, RecommendationTier.Candidate, reason, false, structureName: structureName);

    internal void ApplyState(BenchmarkPlanResult plan, RecommendationMeasurementDetails measurement)
    {
        // The layout belongs to the candidate. Only timing and workload errors depend on the selected measurement.
        bool supportChanged = IsSupported != plan.IsApplicable;
        MeasurementDetails = measurement;

        if (!ReferenceEquals(Plan, plan))
        {
            PlanDetails = new RecommendationPlanDetails(plan);
            if (plan.ActualStructureId is {} actual)
                StructureName = FormatStructure(actual);

            // Regroup before notifying row bindings so a disabled candidate cannot remain in the active set.
            if (supportChanged)
            {
                AvailabilityChanged?.Invoke();
                ApplyRanking(default);
                OnPropertyChanged(nameof(IsSupported));
                OnPropertyChanged(nameof(IsPromising));
                OnPropertyChanged(nameof(Reason));
            }

            OnPropertyChanged(nameof(StructureName));
            OnPropertyChanged(nameof(PlanDetails));
            OnPropertyChanged(nameof(EarlyExitCountText));
            OnPropertyChanged(nameof(MemoryDisplayText));
        }

        OnPropertyChanged(nameof(MeasurementDetails));
        OnPropertyChanged(nameof(TimingDisplayText));
    }

    internal void ApplyRanking(RecommendationRanking ranking)
    {
        IsFastest = ranking.IsFastest;
        IsSmallest = ranking.IsSmallest;
        IsParetoOptimal = ranking.IsParetoOptimal;
        SizeBar = ranking.SizeBar;
        TimeBar = ranking.TimeBar;
        Efficiency = ranking.Efficiency;
    }

    internal static string FormatStructure(StructureType structure) => structure switch
    {
        StructureType.Auto => "Automatic",
        StructureType.BinarySearch => "Binary search",
        StructureType.BinarySearchInterpolation => "Interpolation search",
        StructureType.BitSet => "Bit set",
        StructureType.BloomFilter => "Bloom filter",
        StructureType.EliasFano => "Elias-Fano",
        StructureType.HashTable => "Hash table",
        StructureType.HashTableCompact => "Compact hash table",
        StructureType.HashTablePerfect => "Perfect hash table",
        StructureType.KeyLength => "Key length",
        StructureType.Pgm => "PGM index",
        StructureType.RrrBitVector => "RRR bit vector",
        StructureType.SingleValue => "Single value",
        _ => structure.ToString()
    };
}