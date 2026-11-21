using Genbox.FastData.Generator.Building;
using Genbox.FastData.Generator.Execution;
using Genbox.FastData.Generator.Lowering;
using Genbox.FastData.Generator.Model;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.EarlyExits;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Interop;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Tests;

using static IrFactory;

internal static class EarlyExitTestEvaluator
{
    internal static Func<T, bool> Create<T>(IEarlyExit exit)
    {
        FastDataProgramBuilder builder = new FastDataProgramBuilder(IrClrConverter.FromClrType(typeof(T)));
        List<IrStatement> body = new List<IrStatement>();
        new EarlyExitLowerer(builder, new EarlyExitPlan([exit]), body).Lower();
        body.Add(Return(I32(0)));
        FastDataProgram lookup = builder.Build(new IrBlock(body));
        IrInterpreter interpreter = new IrInterpreter(lookup.Program, IrBuiltinEvaluator.CreateHandler(lookup.Program));
        return key => ((IrI32Literal)interpreter.Invoke(lookup.Contract.FindFunctionId, IrClrConverter.FromValue(key))).Value < 0;
    }
}