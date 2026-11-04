using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal;
using Genbox.FastData.Internal.Analysis.Hashing;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using static Genbox.FastData.Internal.Analysis.Hashing.HashIr;
using static Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Tests;

public class HashMetadataTests
{
    [Fact]
    public void ExpressionOperations_CountCalculationsInsteadOfParametersAndConstants()
    {
        HashBuildContext context = HashBuildContext.ForStringHash();
        IrVariableExpression length = context.Parameter(1);
        IrExpression result = Convert(Add(length, Constant(1)), IrType.U64);
        HashProgram expression = context.Finish([], result);
        StringHashInfo simple = new StringHashInfo(expression, "Length plus one");
        HashProgram mixedExpression = context.Finish([], Xor(result, Constant(123UL)));
        StringHashInfo mixed = new StringHashInfo(mixedExpression, "Mixed length");

        Assert.Equal("Length plus one", simple.Name);
        Assert.Equal(2, simple.HashInstructionCount);
        Assert.Equal(3, mixed.HashInstructionCount);
    }

    [Theory]
    [InlineData(1, false, 1)]
    [InlineData(1L, false, 1)]
    [InlineData(1f, false, 3)]
    [InlineData(1f, true, 10)]
    [InlineData(1d, false, 2)]
    [InlineData(1d, true, 9)]
    public void DefaultNumericHash_ProvidesFixedInstructionCount(object key, bool hasZero, int expected)
    {
        NumericGeneratorConfig config = NumericGeneratorConfigFactory.Create(StructureType.HashTable, 1, key, key, new Genbox.FastData.Generators.EarlyExits.EarlyExitPlan([]), false, hasZero, StructureCapability.Membership);

        Assert.Equal(expected, config.HashFunction!.HashInstructionCount);
    }

    [Theory]
    [InlineData(1, 12)]
    [InlineData(1f, 16)]
    [InlineData(1d, 15)]
    public void NumericHashExpression_CountsOperationsAndKeyNormalization(object key, int expected)
    {
        NumericGeneratorConfig config = NumericGeneratorConfigFactory.Create(StructureType.BloomFilter, 1, key, key, new Genbox.FastData.Generators.EarlyExits.EarlyExitPlan([]), false, false, StructureCapability.Membership);

        Assert.Equal(expected, config.HashFunction!.HashInstructionCount);
    }
}