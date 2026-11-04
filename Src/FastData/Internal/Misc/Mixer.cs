using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Internal.Misc;

internal delegate IrExpression Mixer(IrExpression hash, IrExpression readFunc);