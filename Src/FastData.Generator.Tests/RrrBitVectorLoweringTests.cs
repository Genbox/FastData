using System.Numerics;
using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generator.Execution;
using Genbox.FastData.Generator.Model;
using Genbox.FastData.Generator.Operations;
using Genbox.FastData.Generator.Tests.Code;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Interop;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Testing.Helpers;
using Genbox.FastData.Library.Testing.TestClasses;

namespace Genbox.FastData.Generator.Tests;

public class RrrBitVectorLoweringTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DenseLayoutsMatchTheKeySetAtEveryValue(bool reduce)
    {
        Check(RrrTestData.DenseRrrInt32, reduce);
        Check(RrrTestData.DenseRrrInt16, reduce);
        Check(RrrTestData.AlignedRunsInt32, reduce);
        Check(RrrTestData.HalfFullInt32, reduce);
    }

    [Fact]
    public void SparseLayoutsFindTheirKeysAndRejectTheirNeighbours()
    {
        Check(RrrTestData.SparseRrrInt64, true);
        Check(RrrTestData.SparseRrrUInt64, true);
        Check(RrrTestData.VerySparseUInt32, true);
    }

    // Small and very sparse sets are smaller as raw masks than as classes and offsets.
    [Fact]
    public void RawMaskLayoutsMatchTheirKeys()
    {
        Assert.True(UsesMasks(RrrTestData.HalfFullInt32));
        Assert.True(UsesMasks(RrrTestData.VerySparseUInt32));
        Assert.False(UsesMasks(RrrTestData.DenseRrrInt32));
        Assert.False(UsesMasks(RrrTestData.SparseRrrInt64));

        Check(RrrTestData.HalfFullInt32, true);
        Check(RrrTestData.VerySparseUInt32, true);

        static bool UsesMasks<TKey>(RrrTestSet<TKey> set) where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey> =>
            FastDataGenerator.Analyze(set.Keys, new NumericDataConfig { StructureTypeOverride = StructureType.RrrBitVector }).Dimensions.ContainsKey("masks");
    }

    // Disabling type reduction widens the directory and the pointers.
    [Fact]
    public void UnreducedStorageFindsItsKeysAndRejectsTheirNeighbours()
    {
        Check(RrrTestData.SparseRrrInt64, false);
        Check(RrrTestData.SparseRrrUInt64, false);
        Check(RrrTestData.VerySparseUInt32, false);
    }

    private static void Check<TKey>(RrrTestSet<TKey> set, bool reduce) where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey>
    {
        NumericDataConfig config = new NumericDataConfig { StructureTypeOverride = StructureType.RrrBitVector, TypeReductionEnabled = reduce, EarlyExitConfig = new EarlyExitConfig { Disabled = true } };
        GenerationInfo<TKey> info = FastDataGenerator.Analyze(set.Keys, config);
        PreparingGenerator generator = new PreparingGenerator(builtins: IrBuiltins.Required);
        FastDataGenerator.Generate(info, generator, TestContext.Current.CancellationToken);
        FastDataProgram lookup = generator.Lookup.Lookup;
        IrInterpreter interpreter = new IrInterpreter(lookup.Program, IrBuiltinEvaluator.CreateHandler(lookup.Program));

        // The analysis reports the bytes of exactly the arrays that reach the emitters. The other data are exported constants.
        IrData[] arrays = lookup.Program.Data.Where(static data => data.Value is IrArrayLiteralBase).ToArray();
        Assert.Equal(info.MemoryUsage.EstimatedDataBytes, arrays.Sum(static data => (long)((IrArrayLiteralBase)data.Value).Count * (data.Type.ElementType!.BitWidth / 8)));

        TKey min = set.Keys[0];
        TKey max = set.Keys[^1];
        HashSet<TKey> present = new HashSet<TKey>(set.Keys);
        Assert.All(set.Keys, key => Assert.Equal(0, Find(key)));

        if (!set.Sparse)
        {
            for (TKey key = min; key < max; key++)
                Assert.Equal(present.Contains(key) ? 0 : -1, Find(key));
        }
        else
            Assert.All(RrrTestData.Neighbours(set.Keys, int.MaxValue), key => Assert.Equal(-1, Find(key)));

        // The mandatory exits reject values on either side of the stored range.
        if (min != TKey.MinValue)
            Assert.Equal(-1, Find(min - TKey.One));

        if (max != TKey.MaxValue)
            Assert.Equal(-1, Find(max + TKey.One));

        int Find(TKey key) => ((IrI32Literal)interpreter.Invoke(lookup.Contract.FindFunctionId, IrClrConverter.FromValue(key))).Value;
    }
}