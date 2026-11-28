using Genbox.FastData.Library.Ir.Model;

namespace Genbox.FastData.Library.Ir.Optimization;

internal readonly record struct IrSerialHashReadBuiltins(IrFunctionId Byte, IrFunctionId Word, IrFunctionId DoubleWord);