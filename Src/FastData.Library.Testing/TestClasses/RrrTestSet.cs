namespace Genbox.FastData.Library.Testing.TestClasses;

/// <summary>A key set and whether the RRR bit vector is expected to store it sparsely.</summary>
internal sealed record RrrTestSet<TKey>(string Name, TKey[] Keys, bool Sparse);