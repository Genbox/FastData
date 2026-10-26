using System.Linq.Expressions;
using Genbox.FastData.Generators.StringHash.Framework;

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
        Assert.Equal(2, simple.ExpressionOperationCount);
        Assert.Equal(3, mixed.ExpressionOperationCount);
    }
}