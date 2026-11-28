using System.Numerics;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

// Rejects integral values whose low byte is absent from the observed key set.
// The filter represents all 8 low bits: 256 buckets stored as four 64-bit words.
/// <summary>Rejects integral keys whose low-byte value is absent from the configured bitmap.</summary>
/// <param name="Word0">The bitmap of accepted low-byte values from 0 through 63.</param>
/// <param name="Word1">The bitmap of accepted low-byte values from 64 through 127.</param>
/// <param name="Word2">The bitmap of accepted low-byte values from 128 through 191.</param>
/// <param name="Word3">The bitmap of accepted low-byte values from 192 through 255.</param>
public sealed record ValueLowByteBitmapEarlyExit(ulong Word0, ulong Word1, ulong Word2, ulong Word3) : IEarlyExit
{
    /// <summary>Gets the fraction of low-byte values represented by the bitmap.</summary>
    public float AcceptedDensity => (BitOperations.PopCount(Word0) + BitOperations.PopCount(Word1) + BitOperations.PopCount(Word2) + BitOperations.PopCount(Word3)) / 256f;

    IrExpression IEarlyExit.GetCondition(IEarlyExitIrContext context) => EarlyExitIr.LowByteBitmap(context, Word0, Word1, Word2, Word3);

    IrExpression? IEarlyExit.GetEmissionCondition(IEarlyExitIrContext context) => EarlyExitIr.IndexedLowByteBitmap(context.Key, [Word0, Word1, Word2, Word3]);

    /// <inheritdoc />
    public bool IsWorseThan(IEarlyExit other) => false;

    /// <inheritdoc />
    public ulong KeyspaceSize => 256UL - (ulong)(BitOperations.PopCount(Word0) + BitOperations.PopCount(Word1) + BitOperations.PopCount(Word2) + BitOperations.PopCount(Word3));
}