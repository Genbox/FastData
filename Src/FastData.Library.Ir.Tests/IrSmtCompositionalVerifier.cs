using System.Diagnostics.CodeAnalysis;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Optimization;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrSmtInductiveVerifier;
using Transition = IrSmtFunctionEncoder.Transition;

// One disposable arena owns frozen specifications. Each stage has independent
// assumptions and solvers; no asserted facts or unproved summaries cross stages.
#pragma warning disable IDISP001, IDISP003, IDISP004, IDISP008, IDISP015

internal sealed class IrSmtCompositionalVerifier
{
    private readonly IrFunction _after;
    private readonly IrProgram? _afterProgram;
    private readonly HashSet<int> _afterWrites;
    private readonly IrFunction _before;
    private readonly IrProgram? _beforeProgram;
    private readonly HashSet<int> _beforeWrites;
    private readonly string _description;
    private readonly IrOptimizerOptions _options;
    private readonly Plan _plan;
    private readonly HashSet<LoopPair> _provedLoops = new HashSet<LoopPair>();
    private readonly RecursiveActivation? _recursive;
    private readonly ProofSession _session;

    private IrSmtCompositionalVerifier(IrFunction before, IrFunction after, Plan plan, IrProgram? beforeProgram, IrProgram? afterProgram, ProofSession session, RecursiveActivation? recursive = null)
    {
        _before = before;
        _after = after;
        _plan = plan;
        _beforeProgram = beforeProgram;
        _afterProgram = afterProgram;
        _options = session.Options;
        _session = session;
        _recursive = recursive;
        _beforeWrites = Writes(before.Body);
        _afterWrites = Writes(after.Body);
        _description = $"Before:\n{IrOptimizerSnapshotFormatter.Format(before)}\nAfter:\n{IrOptimizerSnapshotFormatter.Format(after)}";
    }

    internal static Result Check(IrFunction before, IrFunction after, Plan plan, IrProgram? beforeProgram, IrProgram? afterProgram, IrOptimizerOptions? options)
    {
        if (before.ReturnType != after.ReturnType || !before.Parameters.Select(variable => variable.Type).SequenceEqual(after.Parameters.Select(variable => variable.Type))
                                                  || !Supported(before, beforeProgram) || !Supported(after, afterProgram))
            return new Result(ProofStatus.Unsupported, 0, "Compositional induction requires matching signatures and supported IR/callable identities; no full proof.");

        Validate(before, beforeProgram);
        Validate(after, afterProgram);
        Plan captured = new Plan(plan.Loops.ToArray(), plan.Calls?.ToArray(), plan.Recursion?.ToArray());
        using ProofSession session = new ProofSession(beforeProgram, afterProgram, options);
        IrSmtCompositionalVerifier verifier = new IrSmtCompositionalVerifier(before, after, captured, beforeProgram, afterProgram, session);

        try
        {
            return verifier.Run();
        }
        catch (ProofFailureException failure) { return failure.Result; }
    }

    private Result Run(bool arbitraryEntry = false, CallCertificate? callCertificate = null)
    {
        Context context = _session.Context;
        Stage stage = new Stage(this, context);
        if (_recursive != null)
            stage.Ensure(context.MkTrue(), context.MkAnd(Nonnegative(context, stage.EntryRank(true)), Nonnegative(context, stage.EntryRank(false))), "recursive entry ranking nonnegativity");

        Expr[] initialA = Initial(stage.Inputs, _before);
        Expr[] initialB = Initial(stage.Inputs, _after);
        Expr? history = arbitraryEntry ? stage.Externals?.ArbitraryHistory() : null;
        Pair state = new Pair(stage.Start(_before, initialA, effects: history), stage.Start(_after, initialB, effects: history));
        Pair end = stage.Block(_before.Body, _after.Body, state);
        stage.Ensure(context.MkTrue(), CompletedSame(context, end.A, end.B), "function exit outcomes and effects");

        if (callCertificate != null)
        {
            stage.Ensure(end.A.Returned, stage.ReturnPost(callCertificate, initialA[.._before.Parameters.Count], end.A.Value.Result), "source callee return summary");
            stage.Ensure(end.B.Returned, stage.ReturnPost(callCertificate, initialB[.._after.Parameters.Count], end.B.Value.Result), "target callee return summary");
        }

        return new Result(ProofStatus.ProvenEquivalent, _session.Proved,
            $"Full unbounded equivalence proof: {_session.Proved} obligations proved for {_session.Loops} matched loops and {_session.Functions.Count} certified defined callees, including {_session.RecursiveGroups.Count} recursive groups and well-founded progress. No iteration or call-depth bound was used. Traps, external nontermination and ordered effects are preserved relative to source contracts.");
    }

    private void ProveLoop(LoopPair pair)
    {
        if (_provedLoops.Contains(pair))
            return;

        if (pair.Certificate.Rank == null)
            Fail(ProofStatus.Inconclusive, "A natural-number ranking function is required for every loop, including inner loops; no full proof.");

        // No caller assumptions or unproved parent summaries enter this stage.
        Context context = _session.Context;
        Stage stage = new Stage(this, context);
        Expr[] a = Head(context, stage.Inputs, _before, "sourceHead");
        Expr[] b = Head(context, stage.Inputs, _after, "targetHead");
        stage.Premise = context.MkAnd(stage.Premise, stage.Invariant(pair.Certificate, a, b));
        Expr rank = stage.LoopRank(pair.Certificate, a, b);
        stage.Ensure(context.MkTrue(), Nonnegative(context, rank), "ranking nonnegativity");
        Expr? history = stage.Externals?.ArbitraryHistory();
        Transition testA = stage.Test(_before, _beforeProgram, pair.Before.Condition, a, context.MkTrue(), history, true);
        Transition testB = stage.Test(_after, _afterProgram, pair.After.Condition, b, context.MkTrue(), history, false);
        stage.Ensure(context.MkTrue(), Same(context, testA, testB), "condition outcomes, guards and effects");
        BoolExpr enterA = context.MkAnd(testA.Returned, (BoolExpr)testA.Value.Result);
        BoolExpr enterB = context.MkAnd(testB.Returned, (BoolExpr)testB.Value.Result);
        BoolExpr exitA = context.MkAnd(testA.Returned, context.MkNot((BoolExpr)testA.Value.Result));
        BoolExpr exitB = context.MkAnd(testB.Returned, context.MkNot((BoolExpr)testB.Value.Result));
        stage.Ensure(context.MkOr(exitA, exitB), stage.ExitSummary(pair.Certificate, testA.Variables, testB.Variables), "false-condition exit summary");

        Pair body = stage.Block(pair.Before.Body, pair.After.Body,
            new Pair(stage.Start(_before, testA.Variables, enterA, testA.Effects), stage.Start(_after, testB.Variables, enterB, testB.Effects)));

        stage.Ensure(context.MkTrue(), Same(context, body.A, body.B), "body completion, traps, returns and effects");
        BoolExpr backedge = context.MkOr(body.A.Active, body.A.Continued);
        stage.Ensure(backedge, stage.Invariant(pair.Certificate, body.A.Variables, body.B.Variables), "invariant preservation");
        stage.Ensure(backedge, Decreases(context, stage.LoopRank(pair.Certificate, body.A.Variables, body.B.Variables), rank), "ranking strict decrease");
        stage.Ensure(context.MkOr(body.A.Broken, body.B.Broken), stage.ExitSummary(pair.Certificate, body.A.Variables, body.B.Variables), "break exit summary");

        // Publish only after every obligation succeeds. A parent cannot assume its
        // own theorem, and a failed/unknown child never supplies a usable summary.
        _provedLoops.Add(pair);
        _session.Loops++;
    }

    [DoesNotReturn]
    private void Fail(ProofStatus status, string reason) => throw new ProofFailureException(new Result(status, _session.Proved, reason + "\n" + _description));

    private (IrFunction Before, IrFunction After) Resolve(IrFunctionId id)
    {
        IrFunction? a = id.Value >= 0 && id.Value < (_beforeProgram?.Callables.Count ?? 0) ? _beforeProgram!.Callables[id.Value] as IrFunction : null;
        IrFunction? b = id.Value >= 0 && id.Value < (_afterProgram?.Callables.Count ?? 0) ? _afterProgram!.Callables[id.Value] as IrFunction : null;
        if (a == null || b == null || a.ReturnType != b.ReturnType || !a.Signature.Parameters.SequenceEqual(b.Signature.Parameters))
            Fail(ProofStatus.Unsupported, $"Defined callee #{id.Value} requires matching declarations and signatures in both programs; no full proof.");

        return (a, b);
    }

    private CallCertificate? ReturnCertificate(IrFunctionId id) => _plan.Calls?.FirstOrDefault(certificate => certificate.Function == id);

    private RecursiveCertificate RecursionCertificate(IrFunctionId id)
    {
        RecursiveCertificate? certificate = _plan.Recursion?.FirstOrDefault(candidate => candidate.Function == id);
        if (certificate?.Rank == null)
            Fail(ProofStatus.Inconclusive, $"Recursive function #{id.Value} needs an entry/ranking certificate; no full proof and no bounded fallback.");

        return certificate;
    }

    private void ProveFunction(IrFunctionId id)
    {
        if (_session.Functions.Contains(id))
            return;

        IrSmtCallGraph.Component? component = _session.Graph.Recursive(id);

        if (component != null)
        {
            ProveRecursiveGroup(component);
            return;
        }

        if (!_session.Proving.Add(id))
            Fail(ProofStatus.Inconclusive, "A circular procedure proof lacks a checked induction edge; no summary is assumed.");

        try
        {
            (IrFunction before, IrFunction after) = Resolve(id);
            if (!Supported(before, _beforeProgram) || !Supported(after, _afterProgram))
                Fail(ProofStatus.Unsupported, $"Defined callee #{id.Value} has unsupported reachable IR; no full proof.");

            IrSmtCompositionalVerifier callee = new IrSmtCompositionalVerifier(before, after, _plan, _beforeProgram, _afterProgram, _session);
            _ = callee.Run(true, ReturnCertificate(id));
            _session.Functions.Add(id);
        }
        catch (ProofFailureException failure)
        {
            throw new ProofFailureException(failure.Result with { Diagnostic = $"Defined callee #{id.Value} proof failed; its summary was not assumed.\n" + failure.Result.Diagnostic });
        }
        finally { _session.Proving.Remove(id); }
    }

    private void ProveRecursiveGroup(IrSmtCallGraph.Component component)
    {
        if (_session.RecursiveGroups.Contains(component.Key))
            return;

        foreach (IrFunctionId id in component.Members)
            _ = RecursionCertificate(id);

        if (!_session.ProvingGroups.Add(component.Key))
            Fail(ProofStatus.Inconclusive, "A recursive induction hypothesis was requested without a checked rank decrease; no full proof.");

        try
        {
            foreach (IrFunctionId id in component.Members)
            {
                (IrFunction before, IrFunction after) = Resolve(id);
                if (!Supported(before, _beforeProgram) || !Supported(after, _afterProgram))
                    Fail(ProofStatus.Unsupported, $"Recursive member #{id.Value} contains unsupported IR; no full proof.");

                RecursiveActivation activation = new RecursiveActivation(component, RecursionCertificate(id));
                IrSmtCompositionalVerifier member = new IrSmtCompositionalVerifier(before, after, _plan, _beforeProgram, _afterProgram, _session, activation);
                _ = member.Run(true, ReturnCertificate(id));
            }

            // Atomic publication: no member escapes while another member is unproved.
            _session.RecursiveGroups.Add(component.Key);

            foreach (IrFunctionId id in component.Members)
                _session.Functions.Add(id);
        }
        catch (ProofFailureException failure)
        {
            throw new ProofFailureException(failure.Result with { Diagnostic = $"Recursive group #{component.Key} failed; no member summary was published.\n" + failure.Result.Diagnostic });
        }
        finally { _session.ProvingGroups.Remove(component.Key); }
    }

    private static HashSet<int> Writes(IrBlock body)
    {
        HashSet<int> writes = new HashSet<int>();

        void Collect(IrBlock block)
        {
            foreach (IrStatement statement in block.Statements)
            {
                switch (statement)
                {
                    case IrAssignmentStatement assignment:
                        writes.Add(assignment.VariableId.Value);
                        break;
                    case IrLoopStatement loop:
                        Collect(loop.Body);
                        break;
                    case IrIfStatement branch:
                        Collect(branch.IfTrue);
                        if (branch.IfFalse != null)
                            Collect(branch.IfFalse);

                        break;
                }
            }
        }

        Collect(body);
        return writes;
    }

    private sealed record RecursiveActivation(IrSmtCallGraph.Component Component, RecursiveCertificate Certificate);
    private sealed record RecursiveForm(Expr[] Parameters, BoolExpr Entry, Expr Rank);
    private sealed record ReturnForm(Expr[] ParametersAndResult, BoolExpr Predicate);
    private sealed record LoopForm(Expr[] Parameters, BoolExpr Invariant, Expr? Rank, BoolExpr Summary, BoolExpr Invocation);

    private sealed class ProofSession : IDisposable
    {
        internal int Loops;
        internal int Proved;

        internal ProofSession(IrProgram? before, IrProgram? after, IrOptimizerOptions? options)
        {
            Aggregates = new IrSmtAggregateModel(Context, program: before);
            Graph = new IrSmtCallGraph(before, after);
            Dictionary<IrFunctionId, IrFunctionEffects> effects = new Dictionary<IrFunctionId, IrFunctionEffects>();
            Options = new IrOptimizerOptions
            {
                FunctionEffects = id =>
                {
                    if (!effects.TryGetValue(id, out IrFunctionEffects value))
                    {
                        value = options?.FunctionEffects?.Invoke(id) ?? IrFunctionEffects.None;
                        effects.Add(id, value);
                    }

                    return value;
                }
            };
        }

        internal Context Context { get; } = new Context();
        internal IrSmtAggregateModel Aggregates { get; }
        internal IrOptimizerOptions Options { get; }
        internal IrSmtCallGraph Graph { get; }
        internal Dictionary<IrFunctionId, RecursiveForm> RecursiveForms { get; } = new Dictionary<IrFunctionId, RecursiveForm>();
        internal Dictionary<IrFunctionId, ReturnForm> ReturnForms { get; } = new Dictionary<IrFunctionId, ReturnForm>();
        internal Dictionary<(IrFunction Before, IrFunction After, Certificate Certificate), LoopForm> LoopForms { get; } = new Dictionary<(IrFunction Before, IrFunction After, Certificate Certificate), LoopForm>();
        internal HashSet<IrFunctionId> Functions { get; } = new HashSet<IrFunctionId>();
        internal HashSet<IrFunctionId> Proving { get; } = new HashSet<IrFunctionId>();
        internal HashSet<int> RecursiveGroups { get; } = new HashSet<int>();
        internal HashSet<int> ProvingGroups { get; } = new HashSet<int>();
        internal Dictionary<int, string> RankDomains { get; } = new Dictionary<int, string>();

        public void Dispose() => Context.Dispose();
    }

    private sealed record Pair(Transition A, Transition B);
    private sealed record Piece(IrBlock Straight, IrStatement? Control);

    [SuppressMessage("Major Code Smell", "S3871", Justification = "This private exception transports a proof result through recursive stages; it is caught at the verifier boundary.")]
    [SuppressMessage("Design", "CA1032", Justification = "The private proof-abort signal always requires a typed proof result.")]
    private sealed class ProofFailureException(Result result) : Exception(result.Diagnostic)
    {
        internal Result Result { get; } = result;
    }

    private sealed class Stage
    {
        private readonly Expr[] _argumentsA;
        private readonly Expr[] _argumentsB;
        private readonly Context _context;
        private readonly Dictionary<IrFunctionId, DefinedSummary> _defined = new Dictionary<IrFunctionId, DefinedSummary>();
        private readonly IrSmtCompositionalVerifier _owner;

        internal Stage(IrSmtCompositionalVerifier owner, Context context)
        {
            _owner = owner;
            _context = context;
            Inputs = new IrSmtEncoder(context, aggregates: owner._session.Aggregates, program: owner._beforeProgram);
            Externals = ExternalModel(context, Inputs, owner._beforeProgram, owner._options);
            _argumentsA = Initial(Inputs, owner._before)[..owner._before.Parameters.Count];
            _argumentsB = Initial(Inputs, owner._after)[..owner._after.Parameters.Count];
            Premise = owner._recursive == null ? context.MkTrue() : context.MkAnd(Entry(owner._recursive.Certificate, _argumentsA), Entry(owner._recursive.Certificate, _argumentsB));
        }

        internal IrSmtEncoder Inputs { get; }
        internal IrSmtExternalModel? Externals { get; }
        internal BoolExpr Premise { get; set; }

        private Expr[] FormalArguments(IrFunctionId id)
        {
            (IrFunction function, _) = _owner.Resolve(id);
            return function.Signature.Parameters.Select((type, index) => _context.MkFreshConst("formal" + id.Value + "_" + index, Inputs.Aggregates.Sort(type))).ToArray();
        }

        private RecursiveForm RecursionForm(RecursiveCertificate certificate)
        {
            if (!_owner._session.RecursiveForms.TryGetValue(certificate.Function, out RecursiveForm? form))
            {
                Expr[] parameters = FormalArguments(certificate.Function);
                form = new RecursiveForm(parameters, certificate.Entry?.Invoke(_context, parameters) ?? _context.MkTrue(), certificate.Rank!(_context, parameters));
                Closed(parameters, form.Entry);
                Closed(parameters, form.Rank);
                _owner._session.RecursiveForms.Add(certificate.Function, form);
            }

            return form;
        }

        private BoolExpr Entry(RecursiveCertificate certificate, IReadOnlyList<Expr> arguments)
        {
            RecursiveForm form = RecursionForm(certificate);
            return (BoolExpr)form.Entry.Substitute(form.Parameters, arguments.ToArray());
        }

        private Expr Rank(RecursiveCertificate certificate, IReadOnlyList<Expr> arguments)
        {
            RecursiveForm form = RecursionForm(certificate);
            return form.Rank.Substitute(form.Parameters, arguments.ToArray());
        }

        internal BoolExpr ReturnPost(CallCertificate certificate, IReadOnlyList<Expr> arguments, Expr value)
        {
            if (!_owner._session.ReturnForms.TryGetValue(certificate.Function, out ReturnForm? form))
            {
                Expr[] parameters = FormalArguments(certificate.Function);
                Expr result = _context.MkFreshConst("formalResult", Inputs.Aggregates.Sort(certificate.Function.ReturnType));
                form = new ReturnForm([.. parameters, result], certificate.Returns(_context, parameters, result));
                Closed(form.ParametersAndResult, form.Predicate);
                _owner._session.ReturnForms.Add(certificate.Function, form);
            }

            return (BoolExpr)form.Predicate.Substitute(form.ParametersAndResult, [.. arguments, value]);
        }

        internal Expr EntryRank(bool source)
        {
            RecursiveActivation activation = _owner._recursive!;
            Expr rank = Rank(activation.Certificate, source ? _argumentsA : _argumentsB);
            CheckRankDomain(activation.Component.Key, rank);
            return rank;
        }

        private void CheckRankDomain(int group, Expr rank)
        {
            string domain = rank switch
            {
                IntExpr => "Int",
                BitVecExpr bits => "UnsignedBV" + bits.SortSize,
                _ => string.Empty
            };

            if (domain.Length == 0 || (_owner._session.RankDomains.TryGetValue(group, out string? expected) && domain != expected))
                _owner.Fail(ProofStatus.Unsupported, "Every rank in a recursive group must use one common integer or unsigned bit-vector domain; no full proof.");

            _owner._session.RankDomains[group] = domain;
        }

        private BoolExpr Invocation(Certificate certificate, IReadOnlyList<Expr> a, IReadOnlyList<Expr> b)
        {
            LoopForm form = LoopSpecification(certificate);
            List<BoolExpr> facts = new List<BoolExpr> { (BoolExpr)Apply(form, form.Invocation, a, b) };

            for (int i = 0; i < _argumentsA.Length; i++)
            {
                if (!_owner._beforeWrites.Contains(i))
                    facts.Add(_context.MkEq(a[i], _argumentsA[i]));

                if (!_owner._afterWrites.Contains(i))
                    facts.Add(_context.MkEq(b[i], _argumentsB[i]));
            }

            return _context.MkAnd(facts.ToArray());
        }

        internal BoolExpr Invariant(Certificate certificate, IReadOnlyList<Expr> a, IReadOnlyList<Expr> b) => _context.MkAnd((BoolExpr)Apply(LoopSpecification(certificate), LoopSpecification(certificate).Invariant, a, b), Invocation(certificate, a, b));

        internal BoolExpr ExitSummary(Certificate certificate, IReadOnlyList<Expr> a, IReadOnlyList<Expr> b) => _context.MkAnd((BoolExpr)Apply(LoopSpecification(certificate), LoopSpecification(certificate).Summary, a, b), Invocation(certificate, a, b));

        internal Expr LoopRank(Certificate certificate, IReadOnlyList<Expr> a, IReadOnlyList<Expr> b) => Apply(LoopSpecification(certificate), LoopSpecification(certificate).Rank!, a, b);

        private Expr Apply(LoopForm form, Expr expression, IReadOnlyList<Expr> a, IReadOnlyList<Expr> b) => expression.Substitute(form.Parameters, [.. _argumentsA, .. _argumentsB, .. a, .. b]);

        private LoopForm LoopSpecification(Certificate certificate)
        {
            (IrFunction, IrFunction, Certificate) key = (_owner._before, _owner._after, certificate);

            if (!_owner._session.LoopForms.TryGetValue(key, out LoopForm? form))
            {
                Expr[] Variables(IrFunction function) => function.Parameters.Concat(function.Locals)
                                                                 .Select(variable => _context.MkFreshConst("formalVariable", Inputs.Aggregates.Sort(variable.Type))).ToArray();

                Expr[] a = Variables(_owner._before);
                Expr[] b = Variables(_owner._after);
                Expr[] originalA = a[.._argumentsA.Length].Select(value => _context.MkFreshConst("formalOriginal", value.Sort)).ToArray();
                Expr[] originalB = b[.._argumentsB.Length].Select(value => _context.MkFreshConst("formalOriginal", value.Sort)).ToArray();
                BoolExpr invariant = certificate.Invariant(_context, a, b);
                form = new LoopForm([.. originalA, .. originalB, .. a, .. b], invariant, certificate.Rank?.Invoke(_context, a, b),
                    certificate.Summary?.Invoke(_context, a, b) ?? invariant,
                    certificate.InvocationInvariant?.Invoke(_context, originalA, originalB, a, b) ?? _context.MkTrue());

                Closed(form.Parameters, form.Invariant);
                if (form.Rank != null)
                    Closed(form.Parameters, form.Rank);

                Closed(form.Parameters, form.Summary);
                Closed(form.Parameters, form.Invocation);
                _owner._session.LoopForms.Add(key, form);
            }

            return form;
        }

        // A specification is a mathematical function of its explicit arguments.
        // Hidden solver symbols could alias a stage's inputs and invalidate induction.
        private void Closed(Expr[] parameters, Expr expression)
        {
            HashSet<Expr> allowed = parameters.ToHashSet();
            HashSet<(Expr, uint)> visited = new HashSet<(Expr, uint)>();
            HashSet<(FuncDecl, uint)> declarations = new HashSet<(FuncDecl, uint)>();

            bool Declaration(FuncDecl declaration, uint bound)
            {
                if (!declarations.Add((declaration, bound)))
                    return true;

                if (declaration.DeclKind is Z3_decl_kind.Z3_OP_UNINTERPRETED or Z3_decl_kind.Z3_OP_RECURSIVE or Z3_decl_kind.Z3_OP_INTERNAL)
                    return false;

                // Operators such as as-array/map can hide a function declaration
                // in metadata rather than in their expression arguments.
                return declaration.Parameters.All(parameter => parameter.ParameterKind switch
                {
                    Z3_parameter_kind.Z3_PARAMETER_FUNC_DECL => Declaration(parameter.FuncDecl, bound),
                    Z3_parameter_kind.Z3_PARAMETER_AST => parameter.AST switch
                    {
                        Expr child => Visit(child, bound),
                        FuncDecl nested => Declaration(nested, bound),
                        Sort => true,
                        _ => false
                    },
                    Z3_parameter_kind.Z3_PARAMETER_INTERNAL => false,
                    _ => true
                });
            }

            bool Visit(Expr value, uint bound)
            {
                if (allowed.Contains(value))
                    return true;

                if (!visited.Add((value, bound)))
                    return true;

                if (value is Quantifier quantifier)
                    return Visit(quantifier.Body, bound + quantifier.NumBound);

                if (value.IsVar)
                    return value.Index < bound;

                if (!value.IsApp)
                    return value.IsNumeral;

                if (!Declaration(value.FuncDecl, bound))
                    return false;

                return value.Args.All(child => Visit(child, bound));
            }

            if (!Visit(expression, 0))
                _owner.Fail(ProofStatus.Inconclusive, "An inductive specification contains hidden solver symbols instead of only its formal arguments; no full proof.");
        }

        // Continue and fallthrough agree only at a body end, not before a child.
        private static BoolExpr Aligned(Context context, Transition a, Transition b) => context.MkAnd(Same(context, a, b), context.MkEq(a.Active, b.Active), context.MkEq(a.Continued, b.Continued));

        internal void Ensure(BoolExpr path, BoolExpr conclusion, string name)
        {
            Result? failure = Prove(_context, Inputs, _context.MkAnd(Premise, path), conclusion, name, _owner._description, ref _owner._session.Proved);
            if (failure != null)
                throw new ProofFailureException(failure.Value);
        }

        internal Transition Start(IrFunction function, Expr[] variables, BoolExpr? path = null, Expr? effects = null) => new Transition(variables, new IrSmtEncoder.Value(Inputs.Encode(IrFactory.Default(function.ReturnType)).Result, _context.MkInt(0)),
            path ?? _context.MkTrue(), _context.MkFalse(), _context.MkFalse(), _context.MkFalse(), effects ?? Externals?.CreateState().Trace ?? _context.MkInt(0));

        internal Pair Block(IrBlock before, IrBlock after, Pair state)
        {
            Piece[] a = Pieces(before);
            Piece[] b = Pieces(after);
            if (a.Length != b.Length)
                _owner.Fail(ProofStatus.Unsupported, "The loop/branch cutpoints do not align; no full proof and no bounded fallback.");

            for (int i = 0; i < a.Length; i++)
            {
                state = new Pair(Append(_owner._before, _owner._beforeProgram, a[i].Straight, state.A, true),
                    Append(_owner._after, _owner._afterProgram, b[i].Straight, state.B, false));

                if (a[i].Control is IrLoopStatement loopA && b[i].Control is IrLoopStatement loopB)
                    state = Loop(loopA, loopB, state);
                else if (a[i].Control is IrIfStatement branchA && b[i].Control is IrIfStatement branchB)
                    state = Branch(branchA, branchB, state);
                else if (a[i].Control != null || b[i].Control != null)
                    _owner.Fail(ProofStatus.Unsupported, "Different loop/branch structures require a different alignment; no full proof.");
            }

            return state;
        }

        private Pair Loop(IrLoopStatement before, IrLoopStatement after, Pair state)
        {
            LoopPair? pair = _owner._plan.Loops.FirstOrDefault(candidate => ReferenceEquals(candidate.Before, before) && ReferenceEquals(candidate.After, after));
            if (pair == null)
                _owner.Fail(ProofStatus.Inconclusive, "A matched loop has no certificate in the proof plan; no full proof.");

            Ensure(_context.MkTrue(), Aligned(_context, state.A, state.B), "loop entry outcomes and effects");
            Ensure(state.A.Active, Invariant(pair.Certificate, state.A.Variables, state.B.Variables), "invariant initiation");
            _owner.ProveLoop(pair);

            // Havoc the loop's write footprint, keeping all other variables exactly.
            // Shared terminal outcomes/history are justified by the proved theorem.
            Expr[] a = Havoc(_owner._before, before.Body, state.A);
            Expr[] b = Havoc(_owner._after, after.Body, state.B);
            IntExpr trap = (IntExpr)_context.MkFreshConst("loopTrap", _context.IntSort);
            BoolExpr returned = (BoolExpr)_context.MkFreshConst("loopReturned", _context.BoolSort);

            // Returns in called functions return to this frame, not from this loop's
            // function. Only a return statement in the loop body can escape it.
            if (!ContainsReturn(before.Body) && !ContainsReturn(after.Body))
                Inputs.Assumptions.Add(_context.MkNot(returned));

            Inputs.Assumptions.Add(_context.MkAnd(_context.MkGe(trap, _context.MkInt(0)), _context.MkNot(_context.MkEq(trap, _context.MkInt(3)))));
            Expr value = _context.MkFreshConst("loopResult", Inputs.Aggregates.Sort(_owner._before.ReturnType));
            Inputs.Assumptions.Add(Inputs.Aggregates.WellFormed(_owner._before.ReturnType, value));
            Expr? effects = HasEffects(before, _owner._beforeProgram) || HasEffects(after, _owner._afterProgram) ? Externals?.ArbitraryHistory() : null;
            Transition summaryA = AbstractExit(state.A, a, trap, returned, value, effects);
            Transition summaryB = AbstractExit(state.B, b, trap, returned, value, effects);
            Inputs.Assumptions.Add(_context.MkImplies(_context.MkAnd(Premise, summaryA.Active), ExitSummary(pair.Certificate, a, b)));
            return new Pair(summaryA, summaryB);
        }

        private Transition AbstractExit(Transition entry, Expr[] variables, IntExpr trap, BoolExpr returned, Expr value, Expr? effects)
        {
            BoolExpr succeeds = _context.MkEq(trap, _context.MkInt(0));
            return new Transition(variables,
                new IrSmtEncoder.Value(_context.MkITE(_context.MkAnd(entry.Active, succeeds, returned), value, entry.Value.Result),
                    (IntExpr)_context.MkITE(entry.Active, trap, entry.Value.Trap)),
                _context.MkAnd(entry.Active, succeeds, _context.MkNot(returned)),
                _context.MkOr(entry.Returned, _context.MkAnd(entry.Active, succeeds, returned)), entry.Broken, entry.Continued,
                effects == null ? entry.Effects : _context.MkITE(entry.Active, effects, entry.Effects));
        }

        private Expr[] Havoc(IrFunction function, IrBlock body, Transition entry)
        {
            Expr[] variables = entry.Variables.ToArray();

            foreach (int index in Writes(body))
            {
                IrType type = index < function.Parameters.Count ? function.Parameters[index].Type : function.Locals[index - function.Parameters.Count].Type;
                Expr value = _context.MkFreshConst("loopVariable" + index, Inputs.Aggregates.Sort(type));
                Inputs.Assumptions.Add(Inputs.Aggregates.WellFormed(type, value));
                variables[index] = _context.MkITE(entry.Active, value, variables[index]);
            }

            return variables;
        }

        private Pair Branch(IrIfStatement before, IrIfStatement after, Pair entry)
        {
            Transition testA = Test(_owner._before, _owner._beforeProgram, before.Condition, entry.A.Variables, entry.A.Active, entry.A.Effects, true);
            Transition testB = Test(_owner._after, _owner._afterProgram, after.Condition, entry.B.Variables, entry.B.Active, entry.B.Effects, false);
            Transition a = AfterTest(entry.A, testA);
            Transition b = AfterTest(entry.B, testB);
            Ensure(_context.MkTrue(), _context.MkAnd(Aligned(_context, a, b),
                _context.MkImplies(_context.MkAnd(a.Active, b.Active), _context.MkEq(testA.Value.Result, testB.Value.Result))), "branch outcomes, guards and effects");

            BoolExpr left = (BoolExpr)testA.Value.Result;
            BoolExpr right = (BoolExpr)testB.Value.Result;
            Pair yes = Block(before.IfTrue, after.IfTrue,
                new Pair(a with { Active = _context.MkAnd(a.Active, left) }, b with { Active = _context.MkAnd(b.Active, right) }));

            Pair no = Block(before.IfFalse ?? new IrBlock([]), after.IfFalse ?? new IrBlock([]),
                new Pair(a with { Active = _context.MkAnd(a.Active, _context.MkNot(left)) }, b with { Active = _context.MkAnd(b.Active, _context.MkNot(right)) }));

            return new Pair(Merge(left, yes.A, no.A), Merge(right, yes.B, no.B));
        }

        private Transition AfterTest(Transition entry, Transition test) => new Transition(test.Variables, new IrSmtEncoder.Value(entry.Value.Result,
                (IntExpr)_context.MkITE(entry.Active, test.Value.Trap, entry.Value.Trap)), test.Returned,
            entry.Returned, entry.Broken, entry.Continued, test.Effects);

        private Transition Merge(BoolExpr condition, Transition a, Transition b)
        {
            Expr Select(Expr x, Expr y) => _context.MkITE(condition, x, y);

            return new Transition(a.Variables.Select((value, index) => Select(value, b.Variables[index])).ToArray(),
                new IrSmtEncoder.Value(Select(a.Value.Result, b.Value.Result), (IntExpr)Select(a.Value.Trap, b.Value.Trap)),
                (BoolExpr)Select(a.Active, b.Active), (BoolExpr)Select(a.Returned, b.Returned),
                (BoolExpr)Select(a.Broken, b.Broken), (BoolExpr)Select(a.Continued, b.Continued), Select(a.Effects, b.Effects));
        }

        private Transition Append(IrFunction function, IrProgram? program, IrBlock block, Transition entry, bool source)
        {
            Transition next = Fragment(_context, Inputs, Externals, program, function, block, entry.Variables, entry.Active, entry.Effects, source,
                (id, arguments, path, effects) => InvokeDefined(id, arguments, path, effects, source));

            return new Transition(next.Variables, new IrSmtEncoder.Value(_context.MkITE(next.Returned, next.Value.Result, entry.Value.Result),
                    (IntExpr)_context.MkITE(entry.Active, next.Value.Trap, entry.Value.Trap)), next.Active,
                _context.MkOr(entry.Returned, next.Returned), _context.MkOr(entry.Broken, next.Broken),
                _context.MkOr(entry.Continued, next.Continued), next.Effects);
        }

        internal Transition Test(IrFunction function, IrProgram? program, IrExpression expression, Expr[] variables, BoolExpr path, Expr? effects, bool source)
        {
            IrBlock body = IrFactory.Block(IrFactory.Return(expression));
            IrFunction condition = new IrFunction(function.Name + " condition", IrType.Bool, function.Parameters, function.Locals, body);
            return Fragment(_context, Inputs, Externals, program, condition, body, variables, path, effects, source,
                (id, arguments, callPath, history) => InvokeDefined(id, arguments, callPath, history, source));
        }

        private IrSmtFunctionEncoder.CallOutcome? InvokeDefined(IrFunctionId id, IReadOnlyList<Expr> arguments, BoolExpr path, Expr effects, bool source)
        {
            // A failed earlier operand/argument must not execute or require a proof of
            // an unreachable callee. Loop-free wrappers still execute in private frames.
            if (((BoolExpr)path.Simplify()).IsFalse)
                return new IrSmtFunctionEncoder.CallOutcome(new IrSmtEncoder.Value(Inputs.Encode(IrFactory.Default(id.ReturnType)).Result, _context.MkInt(0)), effects);

            (IrFunction before, IrFunction after) = _owner.Resolve(id);
            IrSmtCallGraph.Component? component = _owner._session.Graph.Recursive(id);
            if (component == null && !ContainsLoop(before.Body) && !ContainsLoop(after.Body))
                return null;

            if (component != null && _owner._recursive?.Component.Key == component.Key)
            {
                RecursiveCertificate target = _owner.RecursionCertificate(id);
                Ensure(path, Entry(target, arguments), "recursive call entry invariant");
                Expr nextRank = Rank(target, arguments);
                CheckRankDomain(component.Key, nextRank);
                Expr previousRank = EntryRank(source);
                Ensure(path, _context.MkAnd(Nonnegative(_context, nextRank), Decreases(_context, nextRank, previousRank)), "recursive call strict rank decrease");
            }
            else
            {
                _owner.ProveFunction(id);
                if (component != null)
                    Ensure(path, Entry(_owner.RecursionCertificate(id), arguments), "defined call entry invariant");
            }

            if (!_defined.TryGetValue(id, out DefinedSummary? summary))
            {
                Sort[] domain = [effects.Sort, .. before.Signature.Parameters.Select(Inputs.Aggregates.Sort)];
                string name = "defined" + id.Value;
                bool effectful = before.Body.Statements.Any(statement => HasEffects(statement, _owner._beforeProgram))
                                 || after.Body.Statements.Any(statement => HasEffects(statement, _owner._afterProgram));

                summary = new DefinedSummary(before.ReturnType,
                    _context.MkFuncDecl(name + "_result", domain, Inputs.Aggregates.Sort(before.ReturnType)),
                    _context.MkFuncDecl(name + "_completion", domain, _context.IntSort),
                    effectful ? _context.MkFuncDecl(name + "_history", domain, effects.Sort) : null);

                _defined.Add(id, summary);
            }

            Expr[] input = [effects, .. arguments];
            Expr value = summary.Result.Apply(input);
            IntExpr completion = (IntExpr)summary.Completion.Apply(input);
            Inputs.Assumptions.Add(_context.MkImplies(path, _context.MkAnd(_context.MkGe(completion, _context.MkInt(0)),
                _context.MkNot(_context.MkEq(completion, _context.MkInt(3))))));

            BoolExpr returns = _context.MkAnd(path, _context.MkEq(completion, _context.MkInt(0)));
            Inputs.Assumptions.Add(_context.MkImplies(returns, Inputs.Aggregates.WellFormed(summary.ReturnType, value)));
            CallCertificate? certificate = _owner.ReturnCertificate(id);
            if (certificate != null)
                Inputs.Assumptions.Add(_context.MkImplies(returns, ReturnPost(certificate, arguments, value)));

            // No effects are attributed to the defined-call boundary itself. All
            // observable changes come from its proved body and guarded exit history.
            Expr history = summary.History == null ? effects : _context.MkITE(path, summary.History.Apply(input), effects);
            return new IrSmtFunctionEncoder.CallOutcome(new IrSmtEncoder.Value(value, completion), history);
        }

        private bool HasEffects(IrStatement statement, IrProgram? program, HashSet<IrFunctionId>? visited = null)
        {
            visited ??= new HashSet<IrFunctionId>();

            bool Expression(IrExpression expression) => expression switch
            {
                IrFunctionCallExpression call => call.Arguments.Any(Expression) || (program!.ResolveCallable(call.FunctionId) is IrFunction function
                    ? visited.Add(call.FunctionId) && function.Body.Statements.Any(child => HasEffects(child, program, visited))
                    : Externals!.HasObservableEffects(call.FunctionId)),
                IrBinaryExpression binary => Expression(binary.Left) || Expression(binary.Right),
                IrLogicalExpression logical => Expression(logical.Left) || Expression(logical.Right),
                IrConversionExpression conversion => Expression(conversion.Operand),
                IrIndexExpression index => Expression(index.Collection) || Expression(index.Index),
                IrFieldExpression field => Expression(field.Receiver),
                _ => false
            };

            return statement switch
            {
                IrAssignmentStatement assignment => Expression(assignment.Value),
                IrReturnStatement exit => Expression(exit.Value),
                IrLoopStatement loop => Expression(loop.Condition) || loop.Body.Statements.Any(child => HasEffects(child, program, visited)),
                IrIfStatement branch => Expression(branch.Condition) || branch.IfTrue.Statements.Any(child => HasEffects(child, program, visited))
                                                                     || (branch.IfFalse != null && branch.IfFalse.Statements.Any(child => HasEffects(child, program, visited))),
                _ => false
            };
        }

        private static bool ContainsReturn(IrBlock block) => block.Statements.Any(statement => statement is IrReturnStatement
                                                                                               || (statement is IrLoopStatement loop && ContainsReturn(loop.Body))
                                                                                               || (statement is IrIfStatement branch && (ContainsReturn(branch.IfTrue) || (branch.IfFalse != null && ContainsReturn(branch.IfFalse)))));

        private static Piece[] Pieces(IrBlock block)
        {
            List<Piece> pieces = new List<Piece>();
            List<IrStatement> straight = new List<IrStatement>();

            foreach (IrStatement statement in block.Statements)
            {
                if (statement is IrLoopStatement || (statement is IrIfStatement branch && (ContainsLoop(branch.IfTrue) || (branch.IfFalse != null && ContainsLoop(branch.IfFalse)))))
                {
                    pieces.Add(new Piece(new IrBlock(straight.ToArray()), statement));
                    straight.Clear();
                }
                else
                    straight.Add(statement);
            }

            pieces.Add(new Piece(new IrBlock(straight.ToArray()), null));
            return pieces.ToArray();
        }

        private sealed record DefinedSummary(IrType ReturnType, FuncDecl Result, FuncDecl Completion, FuncDecl? History);
    }
}