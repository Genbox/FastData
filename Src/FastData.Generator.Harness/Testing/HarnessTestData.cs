using Genbox.FastData.Generator.Harness.Execution;

namespace Genbox.FastData.Generator.Harness.Testing;

/// <summary>Theory data shared by every harness's tests.</summary>
public static class HarnessTestData
{
    private static readonly Lazy<Dictionary<string, (int Index, HarnessCase Case)>> NativeCatalog = new Lazy<Dictionary<string, (int, HarnessCase)>>(CreateNativeCatalog);

    /// <summary>Gets the names of the hand-written IR feature programs.</summary>
    public static TheoryData<string> FeaturePrograms => new TheoryData<string>(Features.FeaturePrograms.All.Select(static program => program.Name));

    /// <summary>Gets the names of the generated lookups whose public API is snapshotted.</summary>
    public static TheoryData<string> LookupPrograms => new TheoryData<string>(Testing.LookupPrograms.Names);

    /// <summary>Gets the names of the cases that run natively.</summary>
    public static TheoryData<string> NativeCases => new TheoryData<string>(NativeCatalog.Value.Keys);

    internal static (int Index, HarnessCase Case) GetNativeCase(string name) => NativeCatalog.Value[name];

    // Names identify theory rows, so a duplicate would silently merge two cases.
    private static Dictionary<string, (int, HarnessCase)> CreateNativeCatalog()
    {
        Dictionary<string, (int, HarnessCase)> catalog = new Dictionary<string, (int, HarnessCase)>(StringComparer.Ordinal);

        foreach (HarnessCase item in CaseCatalog.All())
        {
            if (!catalog.TryAdd(item.Name, (catalog.Count, item)))
                throw new InvalidOperationException($"Duplicate native case name '{item.Name}'.");
        }

        return catalog;
    }
}