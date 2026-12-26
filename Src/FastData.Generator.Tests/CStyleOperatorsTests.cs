using Genbox.FastData.Generator.Emission;

namespace Genbox.FastData.Generator.Tests;

public sealed class CStyleOperatorsTests
{
    [Theory]
    [InlineData("", "")]
    [InlineData("a", "a")]
    [InlineData("(a + b)", "a + b")]
    [InlineData("((a) + (b))", "(a) + (b)")]
    [InlineData("(a) + (b)", "(a) + (b)")]
    [InlineData("(int)(a)", "(int)(a)")]
    [InlineData("(a == \"\\\")(\")", "a == \"\\\")(\"")]
    [InlineData("(a == ')')", "a == ')'")]
    [InlineData(@"(a == '\'') && (b == '(')", @"(a == '\'') && (b == '(')")]
    [InlineData("(a['(']) + (b - ')')", "(a['(']) + (b - ')')")]
    [InlineData("""(a == '"') || (b == '"')""", """(a == '"') || (b == '"')""")]
    public void Unwrap_RemovesOnlyAnEnclosingPair(string expression, string expected) => Assert.Equal(expected, CStyleOperators.Unwrap(expression));
}
