using System.Numerics;
using Genbox.FastData.Enums;
using Genbox.FastData.Library.Testing.Helpers;
using Genbox.FastData.Library.Testing.TestClasses;

namespace Genbox.FastData.Generator.Harness.Execution;

/// <summary>Native cases for the RRR bit vector, stored densely and sparsely, as RRR and as raw masks.</summary>
internal static class RrrCases
{
    // Enough absent neighbours to probe every kind of block without bloating the generated harness.
    private const int MaxMisses = 2000;

    public static IEnumerable<HarnessCase> All()
    {
        yield return Create(RrrTestData.DenseRrrInt32);
        yield return Create(RrrTestData.DenseRrrInt16);
        yield return Create(RrrTestData.AlignedRunsInt32);
        yield return Create(RrrTestData.SparseRrrInt64);
        yield return Create(RrrTestData.SparseRrrUInt64);
        yield return Create(RrrTestData.HalfFullInt32);
        yield return Create(RrrTestData.VerySparseUInt32);
    }

    private static NumericHarnessCase<TKey, byte> Create<TKey>(RrrTestSet<TKey> set) where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey> =>
        new NumericHarnessCase<TKey, byte>("RrrBitVector_" + set.Name, StructureType.RrrBitVector, set.Keys, RrrTestData.Neighbours(set.Keys, MaxMisses));
}