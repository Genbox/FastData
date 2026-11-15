using System.Diagnostics.CodeAnalysis;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

// ASTs live in the caller's disposable Z3 context. A new expression encoder is used at
// every evaluation point so its node cache never crosses a variable assignment.
#pragma warning disable IDISP001, IDISP003, IDISP004

internal sealed class IrSmtFunctionEncoder(Context context, IrSmtEncoder inputs, IrProgram? program = null, int? maxLoopIterations = null, IrSmtExternalModel? externalModel = null, bool assumeSourceReadStability = false, Func<IrFunctionId, IReadOnlyList<Expr>, BoolExpr, Expr, IrSmtFunctionEncoder.CallOutcome?>? invokeDefined = null)
{
    private readonly IrSmtExternalModel.State? _externalState = externalModel?.CreateState();

    // A loop-free fragment starts from explicit symbolic state. The inductive verifier
    // supplies arbitrary loop-head values, never defaults for loop-carried variables.
    internal Transition EncodeFragment(IrFunction function, IrBlock block, IReadOnlyList<Expr> variables, BoolExpr path, Expr? effects = null)
    {
        if (_externalState != null && effects != null)
            _externalState.Trace = effects;

        return ExecuteBlock(function, block, variables.ToArray(), path, new LoopControl(context.MkFalse(), context.MkFalse()));
    }

    internal Outcome Encode(IrFunction function)
    {
        if (!Supports(function, program, maxLoopIterations != null, externalModel != null))
            throw new NotSupportedException($"SMT function verification does not support '{function.Name}': records and calls require program declarations, recursive layouts/calls are unsupported, and loops require an explicit bound.");

        // Definite assignment and complete returns are prerequisites. Default terms for
        // locals below are placeholders on unreachable paths, never extra input symbols.
        if (program == null)
            _ = new IrProgram([function]);

        Expr[] arguments = new Expr[function.Parameters.Count];

        for (int i = 0; i < arguments.Length; i++)
            arguments[i] = inputs.Encode(IrFactory.Read(new IrVariableId(i, function.Parameters[i].Type))).Result;

        return Execute(function, arguments, context.MkTrue());
    }

    [SuppressMessage("Usage", "SS004:ElementaryMethodsOfTypeInCollectionNotOverridden", Justification = "Call-graph traversal deliberately compares declaration identity through ReferenceEqualityComparer.")]
    internal static bool Supports(IrFunction function, IrProgram? program = null, bool allowLoops = false, bool allowExternalCalls = false, bool allowRecursiveCalls = false)
    {
        HashSet<IrFunction> visiting = new HashSet<IrFunction>(ReferenceEqualityComparer.Instance);
        HashSet<IrFunction> supported = new HashSet<IrFunction>(ReferenceEqualityComparer.Instance);

        bool Function(IrFunction current)
        {
            if (supported.Contains(current))
                return true;

            if (!visiting.Add(current))
                return allowRecursiveCalls;

            bool result = IrSmtEncoder.SupportedType(current.ReturnType, program)
                          && current.Parameters.All(variable => IrSmtEncoder.SupportedType(variable.Type, program))
                          && current.Locals.All(variable => IrSmtEncoder.SupportedType(variable.Type, program))
                          && Block(current.Body);

            visiting.Remove(current);
            if (result)
                supported.Add(current);

            return result;
        }

        bool Expression(IrExpression expression) => expression switch
        {
            IrRecordLiteral record => program != null && IrSmtEncoder.Supports(record, program),
            IrBinaryExpression binary => Expression(binary.Left) && Expression(binary.Right),
            IrLogicalExpression logical => Expression(logical.Left) && Expression(logical.Right),
            IrConversionExpression conversion => IrSmtEncoder.SupportsConversion(conversion) && Expression(conversion.Operand),
            IrIndexExpression index => Expression(index.Collection) && Expression(index.Index),
            IrFieldExpression field => Expression(field.Receiver),
            IrFunctionCallExpression call => Call(call),
            _ => IrSmtEncoder.Supports(expression, program)
        };

        bool Call(IrFunctionCallExpression call)
        {
            if (program == null || !call.Arguments.All(Expression))
                return false;

            IrCallable callable = program.ResolveCallable(call.FunctionId);
            if (callable is IrFunction callee)
                return Function(callee);

            return allowExternalCalls && IrSmtEncoder.SupportedType(callable.Signature.ReturnType, program)
                                      && callable.Signature.Parameters.All(type => IrSmtEncoder.SupportedType(type, program));
        }

        bool Block(IrBlock block) => block.Statements.All(statement => statement switch
        {
            IrAssignmentStatement assignment => Expression(assignment.Value),
            IrReturnStatement returned => Expression(returned.Value),
            IrIfStatement branch => Expression(branch.Condition) && Block(branch.IfTrue) && (branch.IfFalse == null || Block(branch.IfFalse)),
            IrLoopStatement loop => allowLoops && Expression(loop.Condition) && Block(loop.Body),
            IrBreakStatement or IrContinueStatement => allowLoops,
            _ => false
        });

        return Function(function);
    }

    private Outcome Execute(IrFunction function, IReadOnlyList<Expr> arguments, BoolExpr path)
    {
        Expr[] variables = new Expr[function.VariableCount];

        for (int i = 0; i < arguments.Count; i++)
            variables[i] = arguments[i];

        for (int i = arguments.Count; i < variables.Length; i++)
            variables[i] = inputs.Encode(IrFactory.Default(function.Locals[i - arguments.Count].Type)).Result;

        Transition state = ExecuteBlock(function, function.Body, variables, path);
        return new Outcome(state.Value, state.Returned, context.MkEq(state.Value.Trap, context.MkInt(3)), state.Effects);
    }

    private Transition ExecuteBlock(IrFunction function, IrBlock body, Expr[] variables, BoolExpr path, LoopControl? rootLoop = null)
    {
        BoolExpr active = path;
        BoolExpr returned = context.MkFalse();
        Expr result = inputs.Encode(IrFactory.Default(function.ReturnType)).Result;
        IntExpr trap = context.MkInt(0);

        IrSmtEncoder.Value Evaluate(IrExpression expression)
        {
            IrSmtExternalModel.Region? region = assumeSourceReadStability && externalModel != null ? new IrSmtExternalModel.Region() : null;

            IrSmtEncoder.Value Invoke(IrFunctionId id, IReadOnlyList<Expr> values, BoolExpr callPath)
            {
                IrCallable callable = program!.ResolveCallable(id);

                if (callable is IrFunction defined)
                {
                    CallOutcome? summary = invokeDefined?.Invoke(id, values, callPath, _externalState?.Trace ?? context.MkInt(0));

                    if (summary != null)
                    {
                        if (_externalState != null)
                            _externalState.Trace = summary.Value.Effects;

                        return summary.Value.Value;
                    }

                    return Execute(defined, values, callPath).Value;
                }

                return externalModel!.Invoke(id, values, callPath, _externalState!, region);
            }

            IrSmtEncoder encoder = new IrSmtEncoder(context, id => variables[id.Value], Invoke, inputs.Aggregates, program);
            IrSmtEncoder.Value value = encoder.Encode(expression, active);
            BoolExpr succeeds = encoder.Succeeds(value);
            trap = (IntExpr)context.MkITE(context.MkAnd(active, context.MkNot(succeeds)), value.Trap, trap).Simplify();
            active = (BoolExpr)context.MkAnd(active, succeeds).Simplify();
            return value;
        }

        void Loop(IrLoopStatement statement)
        {
            BoolExpr exited = context.MkFalse();
            LoopControl control = new LoopControl(context.MkFalse(), context.MkFalse());
            int bound = maxLoopIterations!.Value;

            for (int iteration = 0; iteration <= bound; iteration++)
            {
                // Test once more after the last allowed body execution: a false condition
                // or a condition trap is a real outcome, while a true condition is a cutoff.
                IrSmtEncoder.Value condition = Evaluate(statement.Condition);
                BoolExpr test = (BoolExpr)condition.Result;
                exited = context.MkOr(exited, context.MkAnd(active, context.MkNot(test)));
                active = context.MkAnd(active, test);

                if (iteration == bound)
                {
                    trap = (IntExpr)context.MkITE(active, context.MkInt(3), trap);
                    active = context.MkFalse();
                    break;
                }

                control.Broken = context.MkFalse();
                control.Continued = context.MkFalse();
                Block(statement.Body, control);
                exited = context.MkOr(exited, control.Broken);
                active = context.MkOr(active, control.Continued);
            }

            active = exited;
        }

        void Block(IrBlock block, LoopControl? loop = null)
        {
            foreach (IrStatement statement in block.Statements)
            {
                switch (statement)
                {
                    case IrAssignmentStatement assignment:
                    {
                        IrSmtEncoder.Value value = Evaluate(assignment.Value);
                        int index = assignment.VariableId.Value;

                        // Substitution creates a new symbolic version; dead paths retain the old value.
                        variables[index] = context.MkITE(active, value.Result, variables[index]).Simplify();
                        break;
                    }
                    case IrReturnStatement exit:
                    {
                        IrSmtEncoder.Value value = Evaluate(exit.Value);
                        result = context.MkITE(active, value.Result, result);
                        returned = context.MkOr(returned, active);
                        active = context.MkFalse();
                        break;
                    }
                    case IrIfStatement branch:
                    {
                        IrSmtEncoder.Value condition = Evaluate(branch.Condition);
                        BoolExpr entry = active;
                        BoolExpr test = (BoolExpr)condition.Result;
                        active = context.MkAnd(entry, test);
                        Block(branch.IfTrue, loop);
                        BoolExpr continuing = active;
                        active = context.MkAnd(entry, context.MkNot(test));
                        if (branch.IfFalse != null)
                            Block(branch.IfFalse, loop);

                        active = context.MkOr(continuing, active);
                        break;
                    }
                    case IrLoopStatement iteration:
                        Loop(iteration);
                        break;
                    case IrBreakStatement:
                        loop!.Broken = context.MkOr(loop.Broken, active);
                        active = context.MkFalse();
                        break;
                    case IrContinueStatement:
                        loop!.Continued = context.MkOr(loop.Continued, active);
                        active = context.MkFalse();
                        break;
                    default:
                        throw new NotSupportedException($"SMT function verification does not support {statement.GetType().Name}.");
                }
            }
        }

        Block(body, rootLoop);
        Expr effects = _externalState?.Trace ?? context.MkInt(0);
        return new Transition(variables, new IrSmtEncoder.Value(result, trap), active, returned,
            rootLoop?.Broken ?? context.MkFalse(), rootLoop?.Continued ?? context.MkFalse(), effects);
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