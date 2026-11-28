using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Library.Ir.Tests;

internal sealed class IrFuzzCoverage
{
    internal int Loops;
    internal int Breaks;
    internal int Continues;
    internal int UnknownCalls;
    internal int PureCalls;
    internal int TotalCalls;
    internal int ExternalTraps;

    internal void Observe(IrStatement statement)
    {
        switch (statement)
        {
            case IrLoopStatement: Loops++; break;
            case IrBreakStatement: Breaks++; break;
            case IrContinueStatement: Continues++; break;
        }
    }

    internal string Summary => $"Live source execution: {Loops} loop iterations, {Breaks} breaks, {Continues} continues; {UnknownCalls} unknown, {PureCalls} pure, {TotalCalls} total calls; {ExternalTraps} external traps.";

    internal void Require()
    {
        Assert.True(Loops > 0 && Breaks > 0 && Continues > 0, "Missing live loop/control coverage. " + Summary);
        Assert.True(UnknownCalls > 0 && PureCalls > 0 && TotalCalls > 0 && ExternalTraps > 0, "Missing live external results/effects/traps. " + Summary);
    }
}