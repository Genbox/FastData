using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Interop;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Library.Ir.Tests;

public class IrObjectConverterTests
{
    [Fact]
    public void Capture_FiniteSelfReferencingModel_ReturnsNestedRecords()
    {
        IrObjectConverter converter = new IrObjectConverter(new IrProgramBuilder());
        Node value = new Node { Id = 1, Next = new Node { Id = 2 } };

        IrRecordLiteral outer = Assert.IsType<IrRecordLiteral>(converter.Capture(value, typeof(Node), IrTextEncoding.Utf16));
        IrRecordLiteral inner = Assert.IsType<IrRecordLiteral>(outer.Fields[1]);
        Assert.Equal(new IrI32Literal(2), inner.Fields[0]);
        Assert.IsType<IrNullLiteral>(inner.Fields[1]);
    }

    [Fact]
    public void Capture_CyclicGraph_ThrowsNotSupportedException()
    {
        IrObjectConverter converter = new IrObjectConverter(new IrProgramBuilder());
        Node cycle = new Node { Id = 1 };
        cycle.Next = cycle;

        Assert.Throws<NotSupportedException>(() => converter.Capture(cycle, typeof(Node), IrTextEncoding.Utf16));

        // DateTime.Date returns another DateTime, so its property graph never ends.
        Assert.Throws<NotSupportedException>(() => converter.Capture(DateTime.UnixEpoch, typeof(DateTime), IrTextEncoding.Utf16));
    }

    [Theory]
    [InlineData(typeof(int?))]
    [InlineData(typeof(KeyValuePair<int, string>))]
    [InlineData(typeof(WithNullable))]
    public void TypeOf_UnnameableGenericType_ThrowsNotSupportedException(Type type)
    {
        IrObjectConverter converter = new IrObjectConverter(new IrProgramBuilder());
        Assert.Throws<NotSupportedException>(() => converter.TypeOf(type));
    }

    private sealed class Node
    {
        public int Id { get; set; }
        public Node? Next { get; set; }
    }

    private sealed class WithNullable
    {
        public int? Count { get; set; }
    }
}