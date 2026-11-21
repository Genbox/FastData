using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generators.EarlyExits;

/// <summary>Supplies the lookup key, hash, and target-aware text operations for early-exit IR construction.</summary>
public interface IEarlyExitIrContext
{
    /// <summary>Gets the lookup key.</summary>
    IrExpression Key { get; }

    /// <summary>Gets the computed base lookup hash as an unsigned 64-bit value.</summary>
    IrExpression Hash => throw new InvalidOperationException("The early-exit context does not provide a lookup hash.");

    /// <summary>Gets the key length in target encoding units.</summary>
    IrExpression Length();

    /// <summary>Reads a target encoding unit; negative offsets count from the end.</summary>
    IrExpression UnitAt(int offset, bool ignoreCase);

    /// <summary>Tests a fixed-position fragment; negative offsets test a suffix.</summary>
    IrExpression EqualsAt(string fragment, int offset, bool ignoreCase);

    /// <summary>Tests whether all encoded units are ASCII.</summary>
    IrExpression IsAscii();
}