using Genbox.FastData.Config.Limits;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.EarlyExits.Exits;

namespace Genbox.FastData.Config;

/// <summary>Controls generation, filtering, and reduction of early-exit checks.</summary>
public sealed record EarlyExitConfig
{
    private HashSet<Type> DisabledTypes { get; init; } = new HashSet<Type>();
    private HashSet<StructureType> DisabledStructures { get; init; } = new HashSet<StructureType>();
    private Dictionary<Type, List<ILimit>> Limits { get; init; } = new Dictionary<Type, List<ILimit>>();

    /// <summary>Gets the default early-exit configuration.</summary>
    public static EarlyExitConfig Default { get; } = CreateDefault();

    /// <summary>Gets or sets a value indicating whether generated early exits are disabled.</summary>
    public bool Disabled { get; init; }

    /// <summary>Gets or sets the minimum item count required before early exits are considered.</summary>
    public uint MinItemCount { get; init; }

    /// <summary>Gets or sets the maximum number of generated early-exit candidates to keep.</summary>
    public int MaxCandidates { get; init; }

    /// <summary>Gets or sets a value indicating whether early-exit expressions are optimized.</summary>
    public bool Optimize { get; init; }

    /// <summary>Gets or sets the minimum fraction of the measured key or hash space an early exit must reject to be kept.</summary>
    public float MinRejectionRatio { get; init; }

    private static EarlyExitConfig CreateDefault()
    {
        EarlyExitConfig cfg = new EarlyExitConfig { MinItemCount = 3, MaxCandidates = 4, Optimize = true, MinRejectionRatio = 0.05f };

        // These don't support early exits
        cfg.DisabledStructures.Add(StructureType.Range);
        cfg.DisabledStructures.Add(StructureType.SingleValue);

        cfg.Limits[typeof(ValueBitMaskEarlyExit)] = [new ValueDensityMinMaxLimit(0, 0.25f)];
        cfg.Limits[typeof(ValueLowByteBitmapEarlyExit)] = [new ValueDensityMinMaxLimit(0, 0.50f)];
        cfg.Limits[typeof(LengthBitmapEarlyExit)] = [new ValueDensityMinMaxLimit(0, 0.45f)];
        cfg.Limits[typeof(UnitAtBitmapEarlyExit)] = [new ValueDensityMinMaxLimit(0, 0.45f)];

        return cfg;
    }

    /// <summary>Returns a configuration with a specific early-exit type disabled.</summary>
    /// <param name="earlyExitType">The early-exit type to disable.</param>
    public EarlyExitConfig WithoutEarlyExit(Type earlyExitType) => this with { DisabledTypes = new HashSet<Type>(DisabledTypes) { earlyExitType } };

    /// <summary>Returns a configuration with generated early exits disabled for a specific structure type.</summary>
    /// <param name="structureType">The structure type.</param>
    public EarlyExitConfig WithoutStructure(StructureType structureType) => this with { DisabledStructures = new HashSet<StructureType>(DisabledStructures) { structureType } };

    /// <summary>Returns a configuration with an additional limit for a specific early-exit type.</summary>
    /// <param name="type">The early-exit type.</param>
    /// <param name="limit">The limit to apply when the early exit is considered.</param>
    public EarlyExitConfig WithLimit(Type type, ILimit limit)
    {
        Dictionary<Type, List<ILimit>> limits = new Dictionary<Type, List<ILimit>>(Limits);
        List<ILimit> list = Limits.TryGetValue(type, out List<ILimit>? existing) ? new List<ILimit>(existing) : new List<ILimit>();
        list.Add(limit);
        limits[type] = list;
        return this with { Limits = limits };
    }

    internal bool CheckDensityLimits(Type earlyExitType, float density)
    {
        foreach (ValueDensityMinMaxLimit limit in GetLimitsOfType<ValueDensityMinMaxLimit>(earlyExitType))
        {
            if (!limit.IsWithinLimit(density))
                return false;
        }

        return true;
    }

    internal bool IsEarlyExitEnabled(Type earlyExitType) => !DisabledTypes.Contains(earlyExitType);

    internal bool IsEnabledForStructure(StructureType structureType) => !DisabledStructures.Contains(structureType);

    private IEnumerable<T> GetLimitsOfType<T>(Type type) where T : ILimit
    {
        if (Limits.TryGetValue(type, out List<ILimit>? limits))
        {
            foreach (ILimit limit in limits)
            {
                if (limit is T typed)
                    yield return typed;
            }
        }
    }
}