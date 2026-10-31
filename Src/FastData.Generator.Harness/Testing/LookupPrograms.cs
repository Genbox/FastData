using Genbox.FastData.Config;
using Genbox.FastData.Enums;

namespace Genbox.FastData.Generator.Harness.Testing;

/// <summary>Small lookups generated through the full pipeline, which snapshot each emitter's public API templates.</summary>
/// <remarks>Structures are fixed and early exits disabled so the snapshots change only when emission does.</remarks>
internal static class LookupPrograms
{
    private static readonly int[] IntegerKeys = [7, 3, 11];
    private static readonly string[] TextKeys = ["alpha", "beta", "gamma"];
    private static readonly int[] IntegerValues = [1, 2, 3];
    private static readonly string?[] TextValues = ["seven", null, ""];

    public static string[] Names { get; } = ["Membership_Int32", "Values_String", "NullableStrings", "NullableRecords", "Conditional_Int32"];

    public static string Generate(string name, CodeGenerator generator) => name switch
    {
        "Membership_Int32" => FastDataGenerator.Generate(IntegerKeys, Numeric(StructureType.Array), generator).Source,
        "Values_String" => FastDataGenerator.GenerateKeyed(TextKeys, IntegerValues, Text(StructureType.Array), generator).Source,
        "NullableStrings" => FastDataGenerator.GenerateKeyed(IntegerKeys, TextValues, Numeric(StructureType.Array), generator).Source,
        "NullableRecords" => FastDataGenerator.GenerateKeyed(IntegerKeys, new[] { new Item { Name = "first", Count = 1 }, null, new Item { Name = "last", Child = new Item() } }, Numeric(StructureType.Array), generator).Source,
        "Conditional_Int32" => FastDataGenerator.GenerateKeyed(IntegerKeys, IntegerValues, Numeric(StructureType.Conditional), generator).Source,
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown lookup program.")
    };

    private static NumericDataConfig Numeric(StructureType structure) => new NumericDataConfig { StructureTypeOverride = structure, EarlyExitConfig = EarlyExitConfig.Default with { Disabled = true } };
    private static StringDataConfig Text(StructureType structure) => new StringDataConfig { StructureTypeOverride = structure, StringAnalyzerConfig = null, EarlyExitConfig = EarlyExitConfig.Default with { Disabled = true } };

    private sealed class Item
    {
        public string Name { get; init; } = "";
        public int Count { get; init; }
        public Item? Child { get; init; }
    }
}