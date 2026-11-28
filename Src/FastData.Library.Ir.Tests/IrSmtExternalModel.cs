using System.Diagnostics.CodeAnalysis;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Optimization;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

// ASTs and declarations share the query's disposable Z3 context.
#pragma warning disable IDISP001, IDISP003, IDISP004, IDISP015

internal sealed class IrSmtExternalModel
{
    private readonly Context _context;
    private readonly DatatypeSort _events;
    private readonly Dictionary<IrFunctionId, External> _functions = new Dictionary<IrFunctionId, External>();
    private readonly DatatypeSort _history;
    private readonly IrSmtEncoder _inputs;
    private readonly Dictionary<IrProgram, Dictionary<IrFunction, bool>> _readOnly = new Dictionary<IrProgram, Dictionary<IrFunction, bool>>(ReferenceEqualityComparer.Instance);

    internal IrSmtExternalModel(Context context, IrSmtEncoder inputs, IrProgram program, IrOptimizerOptions? options = null)
    {
        _context = context;
        _inputs = inputs;
        List<(IrFunctionId Id, IrExternalFunction Function)> functions = new List<(IrFunctionId Id, IrExternalFunction Function)>();

        for (int i = 0; i < program.Callables.Count; i++)
        {
            if (program.Callables[i] is IrExternalFunction function && IrSmtEncoder.SupportedType(function.Signature.ReturnType, program)
                                                                    && function.Signature.Parameters.All(type => IrSmtEncoder.SupportedType(type, program)))
                functions.Add((new IrFunctionId(i, function.Signature.ReturnType), function));
        }

        Constructor[] constructors = new Constructor[Math.Max(1, functions.Count)];
        if (functions.Count == 0)
            constructors[0] = context.MkConstructor("unusedExternal", "isUnusedExternal", [], [], []);

        for (int i = 0; i < functions.Count; i++)
        {
            string name = "external" + functions[i].Id.Value;
            Sort[] fields = functions[i].Function.Signature.Parameters.Select(inputs.Aggregates.Sort).ToArray();
            string[] names = Enumerable.Range(0, fields.Length).Select(index => name + "_arg" + index).ToArray();
            constructors[i] = context.MkConstructor(name, "is_" + name, names, fields, new uint[fields.Length]);
        }

        try
        {
            _events = context.MkDatatypeSort("externalEvent", constructors);
        }
        finally
        {
            foreach (Constructor constructor in constructors)
                constructor.Dispose();
        }

        using Constructor initial = context.MkConstructor("initial", "isInitial", [], [], []);
        using Constructor step = context.MkConstructor("effect", "isEffect", ["previous", "event"], [null!, _events], [0, 0]);
        _history = context.MkDatatypeSort("externalHistory", [initial, step]);

        for (int i = 0; i < functions.Count; i++)
        {
            (IrFunctionId id, IrExternalFunction function) = functions[i];
            IrFunctionEffects effects = options?.FunctionEffects?.Invoke(id) ?? IrFunctionEffects.None;

            // The optimizer treats Total without Pure as unknown.
            if ((effects & IrFunctionEffects.Pure) == IrFunctionEffects.None)
                effects = IrFunctionEffects.None;

            Sort[] domain = [_history, .. function.Signature.Parameters.Select(inputs.Aggregates.Sort)];
            string name = "external" + id.Value;
            _functions.Add(id, new External(effects, function.Signature.ReturnType, _events.Constructors[i],
                context.MkFuncDecl(name + "_result", domain, inputs.Aggregates.Sort(function.Signature.ReturnType)),
                context.MkFuncDecl(name + "_completion", domain, context.IntSort)));
        }
    }

    internal State CreateState() => new State(_history.Constructors[0].Apply());

    internal Expr ArbitraryHistory() => _context.MkFreshConst("loopHistory", _history);

    internal bool HasObservableEffects(IrFunctionId id) => (_functions[id].Effects & IrFunctionEffects.Pure) == IrFunctionEffects.None;

    [SuppressMessage("Usage", "SS004:ElementaryMethodsOfTypeInCollectionNotOverridden", Justification = "The caches and block traversal use explicit reference comparers to distinguish different IR instances.")]
    internal bool IsReadOnly(IrFunction function, IrProgram program)
    {
        if (!_readOnly.TryGetValue(program, out Dictionary<IrFunction, bool>? functions))
        {
            functions = new Dictionary<IrFunction, bool>(ReferenceEqualityComparer.Instance);
            _readOnly.Add(program, functions);
        }

        if (functions.TryGetValue(function, out bool cached))
            return cached;

        // Determine this directly from declarations and the bodies, independently
        // of the optimizer's effect analysis. An effectful callee's statements
        // keep their own expression boundaries; a read-only helper participates
        // in the caller's stable read region.
        HashSet<object> visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
        Stack<IrBlock> pending = new Stack<IrBlock>();
        pending.Push(function.Body);
        while (pending.TryPop(out IrBlock? body))
        {
            foreach (IrFunctionCallExpression call in IrSmtTraversal.Nodes(body, visited: visited).OfType<IrFunctionCallExpression>())
            {
                if (program.ResolveCallable(call.FunctionId) is IrFunction callee)
                    pending.Push(callee.Body);
                else if (HasObservableEffects(call.FunctionId))
                {
                    functions[function] = false;
                    return false;
                }
            }
        }

        functions[function] = true;
        return true;
    }

    internal IrSmtEncoder.Value Invoke(IrFunctionId id, IReadOnlyList<Expr> arguments, BoolExpr path, State state, Region? sourceRegion = null, BoolExpr? tracePath = null)
    {
        External function = _functions[id];
        Expr[] input = [state.Trace, .. arguments];
        Expr result = function.Result.Apply(input);
        bool pure = (function.Effects & IrFunctionEffects.Pure) != IrFunctionEffects.None;
        bool total = pure && (function.Effects & IrFunctionEffects.Total) != IrFunctionEffects.None;

        // 0 = return, 1/2 = existing IR trap classes, 3 = reserved loop cutoff,
        // 4 = external nontermination, >= 5 = other exception classes.
        IntExpr completion = total ? _context.MkInt(0) : (IntExpr)function.Completion.Apply(input);
        if (!total)
            _inputs.Assumptions.Add(_context.MkImplies(path, _context.MkAnd(_context.MkGe(completion, _context.MkInt(0)), _context.MkNot(_context.MkEq(completion, _context.MkInt(3))))));

        BoolExpr returns = _context.MkAnd(path, _context.MkEq(completion, _context.MkInt(0)));
        _inputs.Assumptions.Add(_context.MkImplies(returns, _inputs.Aggregates.WellFormed(function.ReturnType, result)));
        IrSmtEncoder.Value value = new IrSmtEncoder.Value(result, completion);

        // Expression stability is an assumption about the source's executions only.
        // The target must not add equalities between memory versions by regrouping
        // reads into an expression: that would restrict away source counterexamples.
        if (pure && sourceRegion != null)
        {
            foreach (Read earlier in sourceRegion.Reads)
            {
                if (earlier.Id != id)
                    continue;

                BoolExpr sameArguments = _context.MkAnd(arguments.Select((argument, index) => _context.MkEq(argument, earlier.Arguments[index])).ToArray());
                BoolExpr both = _context.MkAnd(path, earlier.Path, sameArguments);
                BoolExpr sameOutcome = _context.MkAnd(_context.MkEq(completion, earlier.Value.Trap),
                    _context.MkImplies(_context.MkEq(completion, _context.MkInt(0)), _context.MkEq(result, earlier.Value.Result)));

                _inputs.Assumptions.Add(_context.MkImplies(both, sameOutcome));
            }

            sourceRegion.Reads.Add(new Read(id, arguments, path, value));
        }
        else if (!pure)
        {
            // Append on entry, including calls that trap or fail to terminate. A history
            // prefix distinguishes independent invocations while coupling equal traces
            // between versions to the same arbitrary environment choices.
            Expr next = _history.Constructors[1].Apply(state.Trace, function.Event.Apply(arguments.ToArray()));
            state.Trace = _context.MkITE(tracePath ?? path, next, state.Trace);
        }

        return value;
    }

    internal sealed class State(Expr trace)
    {
        internal Expr Trace { get; set; } = trace;
    }

    internal sealed class Region
    {
        internal List<Read> Reads { get; } = new List<Read>();
    }

    internal readonly record struct Read(IrFunctionId Id, IReadOnlyList<Expr> Arguments, BoolExpr Path, IrSmtEncoder.Value Value);

    private sealed record External(IrFunctionEffects Effects, IrType ReturnType, FuncDecl Event, FuncDecl Result, FuncDecl Completion);
}