using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Library.Ir.Tests;

internal sealed class IrFuzzCoverage
{
    internal int Breaks;
    internal int Continues;
    internal int ExternalTraps;
    internal int Loops;
    internal int PureCalls;
    internal int TotalCalls;
    internal int UnknownCalls;

    internal string Summary => $"Live source execution: {Loops} loop iterations, {Breaks} breaks, {Continues} continues; {UnknownCalls} unknown, {PureCalls} pure, {TotalCalls} total calls; {ExternalTraps} external traps.";

    internal void Observe(IrStatement statement)
    {
        switch (statement)
        {
            case IrLoopStatement:
                Loops++;
                break;
            case IrBreakStatement:
                Breaks++;
                break;
            case IrContinueStatement:
                Continues++;
                break;
        }
    }

    internal void Require()
    {
        Assert.True(Loops > 0 && Breaks > 0 && Continues > 0, "Missing live loop/control coverage. " + Summary);
        Assert.True(UnknownCalls > 0 && PureCalls > 0 && TotalCalls > 0 && ExternalTraps > 0, "Missing live external results/effects/traps. " + Summary);
    }
}