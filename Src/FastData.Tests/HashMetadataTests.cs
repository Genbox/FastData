using System.Linq.Expressions;
using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal;

namespace Genbox.FastData.Tests;

public class HashMetadataTests
{
    [Fact]
    public void ExpressionOperations_CountCalculationsInsteadOfParametersAndConstants()
    {
        Expression<StringHashFunc> expression = (_, length) => (ulong)(length + 1);
        StringHashInfo simple = new StringHashInfo(expression, null, "Length plus one");
        Expression<StringHashFunc> mixedExpression = (_, length) => (ulong)(length + 1) ^ 123UL;
        StringHashInfo mixed = new StringHashInfo(mixedExpression, null, "Mixed length");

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
        NumericGeneratorConfig config = NumericGeneratorConfigFactory.Create(StructureType.HashTable, 1, key, key, [], false, hasZero, StructureCapability.Membership);

        Assert.Equal(expected, config.HashFunction!.HashInstructionCount);
    }

    [Theory]
    [InlineData(1, 12)]
    [InlineData(1f, 16)]
    [InlineData(1d, 15)]
    public void NumericHashExpression_CountsOperationsAndKeyNormalization(object key, int expected)
    {
        NumericGeneratorConfig config = NumericGeneratorConfigFactory.Create(StructureType.BloomFilter, 1, key, key, [], false, false, StructureCapability.Membership);

        Assert.Equal(expected, config.HashFunction!.HashInstructionCount);
    }
}