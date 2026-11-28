using Genbox.FastData.Library.Ir.Model;

namespace Genbox.FastData.Library.Ir.Optimization;

internal readonly record struct IrShortAsciiPrefixBuiltins(IrFunctionId Length, IrFunctionId UnitAt, IrFunctionId EqualsAt, IrFunctionId ReadU16);