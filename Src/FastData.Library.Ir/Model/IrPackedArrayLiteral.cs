using System.Diagnostics.CodeAnalysis;
using Genbox.FastData.Library.Ir.Internal;
using Genbox.FastData.Library.Ir.Interop;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Library.Ir.Model;

/// <summary>Stores primitive values in a contiguous typed array.</summary>
[SuppressMessage("Major Code Smell", "S2743:Static fields should not be used in generic types", Justification = "Metadata is intentionally cached separately for each primitive element type.")]
[SuppressMessage("ReSharper", "StaticMemberInGenericType")]
public sealed record IrPackedArrayLiteral<T> : IrArrayLiteralBase where T : struct
{
    private readonly T[] _values;

    /// <summary>
    /// Takes ownership of values whose element type is <typeparamref name="T" />'s default mapping,
    /// or an explicit type with the same payload.
    /// </summary>
    /// <remarks>
    /// The buffer is retained without copying. Callers must not modify it through any alias after construction, including views obtained from the literal.
    /// byte also holds Char(Ascii); character ranges are checked during construction.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// <paramref name="elementType" /> requires a different payload type, or an inferred type uses an unsupported <typeparamref name="T" />.
    /// </exception>
    public IrPackedArrayLiteral(T[] values, IrType? elementType = null)
    {
        _values = values;
        Values = _values;

        Type = elementType switch
        {
            null => DefaultType ?? throw new ArgumentException($"'{typeof(T)}' is not an IR primitive type.", nameof(elementType)),
            _ => IrType.ArrayOf(Check(elementType))
        };

        if (ElementType.CharacterKind == IrCharacterKind.Ascii)
        {
            foreach (byte value in (byte[])(object)values)
                Require(value <= 0x7F, "Packed character value is outside ASCII.");
        }
    }

    // Null marks an unsupported T so construction reports the argument error on each use.
    private static IrType? DefaultType { get; } = IrPrimitiveTypes.TryGet(typeof(T), out IrType? type) ? IrType.ArrayOf(type) : null;
    public IReadOnlyList<T> Values { get; }
    public override int Count => _values.Length;
    public override IrType Type { get; }

    public ReadOnlySpan<T> AsSpan() => _values;
    public override IrLiteral ElementAt(int index) => IrClrConverter.FromValue(_values[index], ElementType);

    private static IrType Check(IrType elementType)
    {
        if (!IrPrimitiveTypes.IsPayloadOf<T>(elementType))
            throw new ArgumentException($"'{typeof(T)}' values cannot hold '{elementType}' elements.", nameof(elementType));

        return elementType;
    }
}