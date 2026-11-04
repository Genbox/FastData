using System.Numerics;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Ir = Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

// UnitAt(inputKey, Offset) bitmap check
/// <summary>Rejects strings whose unit at a fixed offset is absent from the configured ASCII bitmap.</summary>
/// <param name="Low">The bitmap of accepted normalized unit values from 0 through 63.</param>
/// <param name="High">The bitmap of accepted normalized unit values from 64 through 127.</param>
/// <param name="IgnoreCase">Whether to normalize ASCII letters to lowercase.</param>
/// <param name="Offset">The start-relative index, or a negative end-relative index.</param>
public sealed record UnitAtBitmapEarlyExit(ulong Low, ulong High, bool IgnoreCase, int Offset = 0) : IEarlyExit
{
    IrExpression IEarlyExit.GetCondition(IEarlyExitIrContext context) => EarlyExitIr.UnitBitmap(context.UnitAt(Offset, IgnoreCase), Low, High);

    /// <inheritdoc />
    public ulong KeyspaceSize => 128UL - (ulong)(BitOperations.PopCount(Low) + BitOperations.PopCount(High));

    /// <inheritdoc />
    public bool IsWorseThan(IEarlyExit other) => false;
}