using System.Diagnostics.CodeAnalysis;
using System;
using System.Collections.Generic;
using System.Linq;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Library.Ir.Tests;

// Execute with the real reference interpreter. Fuel instrumentation is applied
// after optimization, only to its private execution copy, never to an SMT query.
internal sealed class IrTestInterpreter
{
    internal const int DefaultBudget = 4096;
    private readonly IrProgram _program;
    private readonly IrExternalFunction _tick = new IrExternalFunction("testInterpreterFuel", new IrFunctionSignature(IrType.Bool, [IrType.U32]));
    private readonly int _budget;
    private readonly List<IrStatement?> _events = new List<IrStatement?> { null };

    internal IrTestInterpreter(IrProgram program, int budget = DefaultBudget)
    {
        _budget = budget;
        IrFunctionId tick = new IrFunctionId(program.Callables.Count, IrType.Bool);
        IrCallable Instrument(IrCallable callable)
        {
            if (callable is not IrFunction function)
                return callable;

            IrVariableId fuel = new IrVariableId(function.VariableCount, IrType.Bool);
            IrStatement Step(IrStatement? statement = null)
            {
                int index = 0;
                if (statement != null)
                {
                    index = _events.Count;
                    _events.Add(statement);
                }
                return IrFactory.Assign(fuel, IrFactory.Call(tick, IrFactory.U32((uint)index)));
            }
            IrBlock Block(IrBlock block)
            {
                List<IrStatement> result = new List<IrStatement>();
                foreach (IrStatement statement in block.Statements)
                {
                    if (statement is IrBreakStatement or IrContinueStatement)
                        result.Add(Step(statement));

                    result.Add(statement switch
                    {
                        IrIfStatement branch => new IrIfStatement(branch.Condition, Block(branch.IfTrue), branch.IfFalse == null ? null : Block(branch.IfFalse)),
                        IrLoopStatement loop => new IrLoopStatement(loop.Condition, new IrBlock([Step(loop), .. Block(loop.Body).Statements])),
                        _ => statement
                    });
                }
                return new IrBlock(result.ToArray());
            }

            return new IrFunction(function.Name, function.ReturnType, function.Parameters,
                [.. function.Locals, new IrVariable("testInterpreterFuel", IrType.Bool)], new IrBlock([Step(), .. Block(function.Body).Statements]));
        }

        _program = new IrProgram([.. program.Callables.Select(Instrument), _tick], program.Data, program.Records, program.TextEncoding);
    }

    internal IrLiteral Invoke(IrFunctionId id, IrLiteral[] arguments, IrExternalHandler? handler = null, Action<IrStatement>? observe = null, IrExternalSlotHandler? slotHandler = null)
    {
        int remaining = _budget;
        IrLiteral External(IrFunctionId externalId, IrExternalFunction function, IReadOnlyList<IrLiteral> values)
        {
            if (ReferenceEquals(function, _tick))
            {
                if (remaining-- <= 0)
                    throw new BudgetExceededException(_budget);

                IrStatement? executed = _events[(int)((IrU32Literal)values[0]).Value];
                if (executed != null)
                    observe?.Invoke(executed);

                return IrFactory.Bool(true);
            }

            if (slotHandler != null)
                return slotHandler(externalId, function, values);

            return handler == null ? throw new NotSupportedException("A concrete external handler is required.") : handler(function, values);
        }

        return new IrInterpreter(_program, null, External).Invoke(id, arguments);
    }

    // This is a harness failure, never an IR trap or evidence of equivalence.
    [SuppressMessage("Major Code Smell", "S3871", Justification = "The test verifier catches this fuel limit separately from traps produced by the program.")]
    internal sealed class BudgetExceededException(int budget) : Exception($"Reference execution exceeded {budget} control-flow steps (function entries, loop iterations, breaks and continues); execution incomplete, not a program trap.");
}