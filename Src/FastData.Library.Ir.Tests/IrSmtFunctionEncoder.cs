using System.Diagnostics.CodeAnalysis;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

// ASTs live in the caller's disposable Z3 context. A new expression encoder is used at
// every evaluation point so its node cache never crosses a variable assignment.
#pragma warning disable IDISP001, IDISP003, IDISP004

internal sealed class IrSmtFunctionEncoder(Context context, IrSmtEncoder inputs, IrProgram? program = null, int? maxLoopIterations = null, IrSmtExternalModel? externalModel = null, bool assumeSourceReadStability = false, Func<IrFunctionId, IReadOnlyList<Expr>, BoolExpr, Expr, IrSmtFunctionEncoder.CallOutcome?>? invokeDefined = null, Dictionary<Expr, Expr>? definitions = null)
{
    private readonly IrProgram? _program = program;
    private readonly int? _maxLoopIterations = maxLoopIterations;
    private readonly IrSmtExternalModel? _externalModel = externalModel;
    private readonly bool _assumeSourceReadStability = assumeSourceReadStability;
    private readonly Func<IrFunctionId, IReadOnlyList<Expr>, BoolExpr, Expr, CallOutcome?>? _invokeDefined = invokeDefined;
    private readonly Dictionary<Expr, Expr>? _definitions = definitions;
    private IrSmtExternalModel.State? _externalState;

    // A loop-free fragment starts from explicit symbolic state. The inductive verifier
    // supplies arbitrary loop-head values, never defaults for loop-carried variables.
    internal Transition EncodeFragment(IrFunction function, IrBlock block, IReadOnlyList<Expr> variables, BoolExpr path, Expr? effects = null)
    {
        _externalState = _externalModel?.CreateState();
        if (_externalState != null && effects != null)
            _externalState.Trace = effects;

        return ExecuteBlock(function, block, variables.ToArray(), path, new LoopControl(context.MkFalse(), context.MkFalse()));
    }

    internal Outcome Encode(IrFunction function)
    {
        if (!Supports(function, _program, _maxLoopIterations != null, _externalModel != null))
            throw new NotSupportedException($"SMT function verification does not support '{function.Name}': records and calls require program declarations, recursive layouts/calls are unsupported, and loops require an explicit bound.");

        // Definite assignment and complete returns are prerequisites. Default terms for
        // locals below are placeholders on unreachable paths, never extra input symbols.
        IrSmtCompositionalVerifier.Validate(function, _program);
        _externalState = _externalModel?.CreateState();

        return Execute(function, Arguments(context, inputs, function), context.MkTrue());
    }

    internal static Expr[] Arguments(Context context, IrSmtEncoder inputs, IrFunction function, IrFunction? other = null)
    {
        HashSet<int>? referenced = null;
        if (function.Parameters.Any(parameter => parameter.Type.AcceptsNull))
        {
            referenced = IrSmtTraversal.ReferencedVariables(function);
            if (other != null)
                referenced.UnionWith(IrSmtTraversal.ReferencedVariables(other));
        }

        Expr[] arguments = new Expr[function.Parameters.Count];
        for (int i = 0; i < arguments.Length; i++)
        {
            IrType type = function.Parameters[i].Type;
            // An unread, unwritten aggregate input cannot affect any outcome.
            // This inert frame slot is never inspected or assigned. In a paired
            // encoding, take the union of both versions' references first.
            arguments[i] = type.AcceptsNull && !referenced!.Contains(i) ? context.MkInt(0)
                : inputs.Encode(IrFactory.Read(new IrVariableId(i, type))).Result;
        }
        return arguments;
    }

    internal static bool Supports(IrFunction function, IrProgram? program = null, bool allowLoops = false, bool allowExternalCalls = false, bool allowRecursiveCalls = false)
        => new IrSmtSupport(program).Function(function, allowLoops, allowExternalCalls, allowRecursiveCalls);

    private Outcome Execute(IrFunction function, IReadOnlyList<Expr> arguments, BoolExpr path, IrSmtExternalModel.Region? enclosingRegion = null)
    {
        Expr[] variables = new Expr[function.VariableCount];

        for (int i = 0; i < arguments.Count; i++)
            variables[i] = arguments[i];

        for (int i = arguments.Count; i < variables.Length; i++)
            variables[i] = inputs.Encode(IrFactory.Default(function.Locals[i - arguments.Count].Type)).Result;

        Transition state = ExecuteBlock(function, function.Body, variables, path, fullFrame: true, enclosingRegion: enclosingRegion);
        return new Outcome(state.Value, state.Returned, context.MkEq(state.Value.Trap, context.MkInt(3)), state.Effects);
    }

    private bool CanInlineInitialLocals(IrFunction function)
    {
        // Only complete, validated declarations can use definite assignment.
        // Fragments may start from arbitrary incoming local values instead.
        if (_program != null && !_program.Callables.Any(callable => ReferenceEquals(callable, function)))
            return false;

        return !IrSmtTraversal.ContainsLoop(function.Body);
    }

    private Transition ExecuteBlock(IrFunction function, IrBlock body, Expr[] variables, BoolExpr path, LoopControl? rootLoop = null, bool fullFrame = false, IrSmtExternalModel.Region? enclosingRegion = null)
    {
        ExecutionFrame frame = new ExecutionFrame(this, context, inputs, function, variables, path, fullFrame, enclosingRegion);
        return frame.Run(body, rootLoop);
    }

    private sealed class ExecutionFrame(IrSmtFunctionEncoder owner, Context context, IrSmtEncoder inputs, IrFunction function, Expr[] variables,
        BoolExpr path, bool fullFrame, IrSmtExternalModel.Region? enclosingRegion)
    {
        private readonly HashSet<int>? _initializedLocals = fullFrame && owner.CanInlineInitialLocals(function) ? new HashSet<int>() : null;
        [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP008", Justification = "The caller's Z3 context owns the incoming path and every derived guard stored here.")]
        private BoolExpr _active = path;
        private BoolExpr _returned = context.MkFalse();
        private Expr _result = inputs.Encode(IrFactory.Default(function.ReturnType)).Result;
        private IntExpr _trap = context.MkInt(0);

        internal Transition Run(IrBlock body, LoopControl? rootLoop)
        {
            Block(body, rootLoop);
            Expr effects = owner._externalState?.Trace ?? context.MkInt(0);
            return new Transition(variables, new IrSmtEncoder.Value(_result, _trap), _active, _returned,
                rootLoop?.Broken ?? context.MkFalse(), rootLoop?.Continued ?? context.MkFalse(), effects);
        }

        private Expr ShareState(Expr expression, string name)
        {
            if (!fullFrame || owner._maxLoopIterations == null || owner._externalModel == null || expression.IsConst)
                return expression;

            Expr shared = context.MkFreshConst(name, expression.Sort);
            owner._definitions?.Add(shared, expression);
            inputs.Assumptions.Add(context.MkEq(shared, expression));
            return shared;
        }

        private IrSmtEncoder.Value Evaluate(IrExpression expression)
        {
            // Read-only defined helpers participate in the enclosing expression's
            // source contract. Effectful callees retain statement-local regions.
            IrSmtExternalModel.Region? region = enclosingRegion ?? (owner._assumeSourceReadStability && owner._externalModel != null ? new IrSmtExternalModel.Region() : null);

            IrSmtEncoder encoder = new IrSmtEncoder(context, id => variables[id.Value], (id, values, callPath) => Invoke(id, values, callPath, region), inputs.Aggregates, owner._program, inputs.Work);
            IrSmtEncoder.Value value = encoder.Encode(expression, _active);
            BoolExpr succeeds = encoder.Succeeds(value);
            _trap = (IntExpr)context.MkITE(context.MkAnd(_active, context.MkNot(succeeds)), value.Trap, _trap).Simplify();
            _active = (BoolExpr)context.MkAnd(_active, succeeds).Simplify();
            _trap = (IntExpr)ShareState(_trap, "trap");
            _active = (BoolExpr)ShareState(_active, "active");
            if (owner._externalState != null)
                owner._externalState.Trace = ShareState(owner._externalState.Trace, "history");

            return value;
        }

        private IrSmtEncoder.Value Invoke(IrFunctionId id, IReadOnlyList<Expr> values, BoolExpr callPath, IrSmtExternalModel.Region? region)
        {
            IrCallable callable = owner._program!.ResolveCallable(id);

            if (callable is IrFunction defined)
            {
                CallOutcome? summary = owner._invokeDefined?.Invoke(id, values, callPath, owner._externalState?.Trace ?? context.MkInt(0));

                if (summary != null)
                {
                    if (owner._externalState != null)
                        owner._externalState.Trace = summary.Value.Effects;

                    return summary.Value.Value;
                }

                IrSmtExternalModel.Region? inherited = region != null && owner._externalModel!.IsReadOnly(defined, owner._program!) ? region : null;
                return owner.Execute(defined, values, callPath, inherited).Value;
            }

            return owner._externalModel!.Invoke(id, values, callPath, owner._externalState!, region);
        }

        private void Loop(IrLoopStatement statement)
        {
            BoolExpr exited = context.MkFalse();
            LoopControl control = new LoopControl(context.MkFalse(), context.MkFalse());
            int bound = owner._maxLoopIterations!.Value;

            for (int iteration = 0; iteration <= bound; iteration++)
            {
                // No further condition is evaluated after all paths have exited,
                // returned or trapped. Exits already collected below still resume.
                _active = (BoolExpr)_active.Simplify();
                if (_active.IsFalse)
                    break;

                // Test once more after the last allowed body execution: a false condition
                // or a condition trap is a real outcome, while a true condition is a cutoff.
                IrSmtEncoder.Value condition = Evaluate(statement.Condition);
                BoolExpr test = (BoolExpr)condition.Result;
                exited = context.MkOr(exited, context.MkAnd(_active, context.MkNot(test)));
                _active = context.MkAnd(_active, test);

                if (iteration == bound)
                {
                    _trap = (IntExpr)context.MkITE(_active, context.MkInt(3), _trap);
                    _active = context.MkFalse();
                    break;
                }

                control.Broken = context.MkFalse();
                control.Continued = context.MkFalse();
                Block(statement.Body, control);
                exited = context.MkOr(exited, control.Broken);
                _active = context.MkOr(_active, control.Continued);
            }

            _active = exited;
        }

        private void Block(IrBlock block, LoopControl? loop = null)
        {
            if (owner._maxLoopIterations != null)
                _active = (BoolExpr)ShareState(_active.Simplify(), "active");

            foreach (IrStatement statement in block.Statements)
            {
                // A syntactically false path has no evaluations or state updates.
                // In particular, do not expand dead nested loops after an exit.
                if (owner._maxLoopIterations != null && _active.IsFalse)
                    break;

                switch (statement)
                {
                    case IrAssignmentStatement assignment:
                    {
                        IrSmtEncoder.Value value = Evaluate(assignment.Value);
                        int index = assignment.VariableId.Value;

                        // In a validated loop-free frame, a local's first static
                        // write can expose its value directly. On paths skipping
                        // that write, any valid read must follow a later successful
                        // write that overwrites it. Its old default is unobservable.
                        // Parameters and all subsequent writes retain their guards.
                        Expr updated = context.MkITE(_active, value.Result, variables[index]);
                        bool firstWrite = _initializedLocals != null && index >= function.Parameters.Count && _initializedLocals.Add(index);
                        if (fullFrame && owner._maxLoopIterations != null)
                        {
                            // Exact SSA definitions keep repeated loop assignments
                            // shared instead of expanding their expression trees.
                            Expr assigned = context.MkFreshConst("write", updated.Sort);
                            owner._definitions?.Add(assigned, updated);
                            inputs.Assumptions.Add(context.MkEq(assigned, updated));
                            variables[index] = assigned;
                        }
                        else if (firstWrite)
                            variables[index] = value.Result;
                        else if (_initializedLocals == null)
                            variables[index] = updated.Simplify();
                        else
                            variables[index] = updated;
                        break;
                    }
                    case IrReturnStatement exit:
                    {
                        IrSmtEncoder.Value value = Evaluate(exit.Value);
                        _result = ShareState(context.MkITE(_active, value.Result, _result), "result");
                        _returned = (BoolExpr)ShareState(context.MkOr(_returned, _active), "returned");
                        _active = context.MkFalse();
                        break;
                    }
                    case IrIfStatement branch:
                    {
                        IrSmtEncoder.Value condition = Evaluate(branch.Condition);
                        BoolExpr entry = _active;
                        BoolExpr test = (BoolExpr)condition.Result;
                        _active = context.MkAnd(entry, test);
                        Block(branch.IfTrue, loop);
                        BoolExpr continuing = _active;
                        _active = context.MkAnd(entry, context.MkNot(test));
                        if (branch.IfFalse != null)
                            Block(branch.IfFalse, loop);

                        _active = context.MkOr(continuing, _active);
                        break;
                    }
                    case IrLoopStatement iteration:
                        Loop(iteration);
                        break;
                    case IrBreakStatement:
                        loop!.Broken = context.MkOr(loop.Broken, _active);
                        _active = context.MkFalse();
                        break;
                    case IrContinueStatement:
                        loop!.Continued = context.MkOr(loop.Continued, _active);
                        _active = context.MkFalse();
                        break;
                    default:
                        throw new NotSupportedException($"SMT function verification does not support {statement.GetType().Name}.");
                }
            }
        }
    }

    internal readonly record struct Outcome(IrSmtEncoder.Value Value, BoolExpr Returned, BoolExpr BoundExceeded, Expr Effects);

    internal sealed record Transition(Expr[] Variables, IrSmtEncoder.Value Value, BoolExpr Active, BoolExpr Returned, BoolExpr Broken, BoolExpr Continued, Expr Effects);

    internal readonly record struct CallOutcome(IrSmtEncoder.Value Value, Expr Effects);

    private sealed class LoopControl(BoolExpr broken, BoolExpr continued)
    {
        internal BoolExpr Broken { get; set; } = broken;
        internal BoolExpr Continued { get; set; } = continued;
    }
}