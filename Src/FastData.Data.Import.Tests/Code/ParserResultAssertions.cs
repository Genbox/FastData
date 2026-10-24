using Genbox.FastData.Data.Import.Enums;
using Genbox.FastData.Data.Import.Models;

namespace Genbox.FastData.Data.Import.Tests.Code;

internal static class ParserResultAssertions
{
    public static void AssertSuccess(ParserResult result, StorageType expectedType, long expectedPhysicalLines, long? expectedValues = null)
    {
        Assert.Equal(ParserStatus.Success, result.Status);
        Assert.Equal(expectedType, result.StorageType);
        Assert.Equal(expectedPhysicalLines, result.PhysicalLineCount);
        Assert.Equal(expectedValues ?? expectedPhysicalLines, result.ValueCount);
        Assert.Equal(0, result.ErrorLine);
    }

    public static void AssertFailure(ParserResult result, ParserStatus expectedStatus, long expectedPhysicalLines, long expectedErrorLine, long? expectedValues = null)
    {
        Assert.Equal(expectedStatus, result.Status);
        Assert.Equal(StorageType.None, result.StorageType);
        Assert.Equal(expectedPhysicalLines, result.PhysicalLineCount);
        Assert.Equal(expectedValues ?? expectedPhysicalLines, result.ValueCount);
        Assert.Equal(expectedErrorLine, result.ErrorLine);
    }
}