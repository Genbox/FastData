using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

// Terms share the caller's explicitly disposed context.
#pragma warning disable IDISP001, IDISP004

internal sealed class IrSmtQueryAbstraction(Context context, Params simplification, IrSmtProducts products = IrSmtProducts.Automatic)
{
    private readonly IrSmtPredicateProver _predicates = new IrSmtPredicateProver(context);
    private readonly Dictionary<Expr, Expr> _definitions = new Dictionary<Expr, Expr>();
    private readonly Dictionary<Expr, Expr> _rewritten = new Dictionary<Expr, Expr>();
    private readonly Dictionary<Expr, Expr> _abstract = new Dictionary<Expr, Expr>();
    private readonly Dictionary<(Z3_decl_kind Kind, uint Width, uint Arity), FuncDecl> _operations = new Dictionary<(Z3_decl_kind Kind, uint Width, uint Arity), FuncDecl>();
    private readonly HashSet<Expr> _active = new HashSet<Expr>();
    private bool _abstractPhase;
    private bool _abstractProducts;

    private BoolExpr[] Normalize(IReadOnlyList<BoolExpr> assertions)
    {
        BoolExpr[] expanded = assertions.Select(assertion => (BoolExpr)Rewrite(assertion)).ToArray();
        Dictionary<Expr, int> degrees = new Dictionary<Expr, int>();
        int peak = 0;
        [SuppressMessage("Major Code Smell", "S3241:Methods should not return values that are never used", Justification = "The recursion passes Degree as a method group and uses its results.")]
        int Degree(Expr expression)
        {
            if (degrees.TryGetValue(expression, out int existing))
                return existing;

            int[] children = expression.IsApp ? expression.Args.Select(Degree).ToArray() : [];
            int degree = 0;
            if (expression is BitVecExpr bits && bits.SortSize > 16 && !expression.IsNumeral)
            {
                degree = GetProductDegree(expression, children);
                peak = Math.Max(peak, degree);
            }
            degrees.Add(expression, degree);
            return degree;
        }
        foreach (BoolExpr assertion in expanded)
            Degree(assertion);

        // This selects a proof strategy only. The default retains exact shallow
        // products; preprocessed queries also try congruent UFs for them.
        _abstractProducts = products == IrSmtProducts.Congruent || (products == IrSmtProducts.Automatic && peak > 32);
        _definitions.Clear();
        _rewritten.Clear();
        _abstractPhase = true;
        return expanded.Select(assertion => (BoolExpr)Rewrite(assertion)).ToArray();
    }

    private static int GetProductDegree(Expr expression, int[] children) => expression.FuncDecl.DeclKind switch
    {
        Z3_decl_kind.Z3_OP_BMUL => Math.Min(33, children.Sum()),
        Z3_decl_kind.Z3_OP_UNINTERPRETED => 1,
        _ => children.DefaultIfEmpty(1).Max()
    };

    internal static bool TryProve(Context context, IReadOnlyList<BoolExpr> assertions, uint timeout, IReadOnlyDictionary<Expr, Expr>? definitions = null, IrSmtRefinement refinement = IrSmtRefinement.Exact)
        => Check(context, assertions, timeout, definitions, refinement).Status == Status.UNSATISFIABLE;

    internal static bool TryProvePreprocessed(Context context, IReadOnlyList<BoolExpr> assertions, uint timeout)
    {
        using Context isolated = new Context();
        // Translate one complete formula so shared declarations, datatype
        // constructors and all case bindings retain their identities together.
        BoolExpr formula = (BoolExpr)context.MkAnd(assertions.ToArray()).Translate(isolated);
        return Check(isolated, [formula], timeout, products: IrSmtProducts.Congruent, preprocessing: IrSmtPreprocessing.Ssa).Status == Status.UNSATISFIABLE
               || Check(isolated, [formula], timeout, preprocessing: IrSmtPreprocessing.Aig).Status == Status.UNSATISFIABLE;
    }

    private static BoolExpr[]? Preprocess(Context context, IReadOnlyList<BoolExpr> assertions, IReadOnlyDictionary<Expr, Expr>? definitions, IrSmtPreprocessing preprocessing, uint timeout)
    {
        // Supply only reachable exact definitions. A local lemma's definition
        // metadata need not already be asserted by its caller.
        HashSet<BoolExpr> premises = new HashSet<BoolExpr>(assertions);
        if (definitions != null)
        {
            HashSet<Expr> visited = new HashSet<Expr>();
            Stack<Expr> pending = new Stack<Expr>(assertions);
            while (pending.TryPop(out Expr? expression))
            {
                if (!visited.Add(expression))
                    continue;

                if (definitions.TryGetValue(expression, out Expr? definition))
                {
                    premises.Add(context.MkEq(expression, definition));
                    pending.Push(definition);
                }
                else if (expression.IsApp)
                {
                    foreach (Expr child in expression.Args)
                        pending.Push(child);
                }
            }
        }

        using Goal goal = context.MkGoal();
        goal.Assert(premises.ToArray());
        using Tactic simplify = context.MkTactic("simplify");
        using Params rewrite = context.MkParams();
        rewrite.Add("local_ctx", true);
        rewrite.Add("bv_sort_ac", true);
        rewrite.Add("sort_sums", true);
        using Tactic canonical = context.UsingParams(simplify, rewrite);
        using Tactic propagate = context.MkTactic("propagate-values");
        using Tactic equations = context.MkTactic("solve-eqs");
        using Tactic unconstrained = context.MkTactic("elim-uncnstr");
        using Tactic boolean = context.MkTactic("aig");
        using Tactic pipeline = preprocessing == IrSmtPreprocessing.Aig
            ? context.Then(canonical, propagate, equations, unconstrained, boolean, canonical)
            : context.Then(simplify, propagate, equations, simplify);
        using Tactic limited = context.TryFor(pipeline, timeout);
        ApplyResult result;
        try { result = limited.Apply(goal); }
        catch (Z3Exception exception) when (exception.Message.Contains("canceled", StringComparison.OrdinalIgnoreCase) || exception.Message.Contains("timeout", StringComparison.OrdinalIgnoreCase)) { return null; }
        using ApplyResult reduced = result;
        if (reduced.Subgoals.Length != 1)
            return null;

        return reduced.Subgoals[0].Formulas;
    }

    internal static (Status Status, int Refinements) Check(Context context, IReadOnlyList<BoolExpr> assertions, uint timeout,
        IReadOnlyDictionary<Expr, Expr>? definitions = null, IrSmtRefinement refinement = IrSmtRefinement.Exact, Action<Observation, BoolExpr[]>? observe = null, IrSmtProducts products = IrSmtProducts.Automatic, IrSmtPreprocessing preprocessing = IrSmtPreprocessing.None)
    {
        if (preprocessing != IrSmtPreprocessing.None)
        {
            BoolExpr[]? reduced = Preprocess(context, assertions, definitions, preprocessing, timeout);
            if (reduced == null)
                return (Status.UNKNOWN, 0);

            assertions = reduced;
            definitions = null;
            if (products == IrSmtProducts.Automatic && preprocessing == IrSmtPreprocessing.Aig)
                products = IrSmtProducts.Congruent;
        }
        Prepared prepared;
        try { prepared = Prepare(context, assertions, definitions, refinement, products); }
        catch (NotSupportedException) { return (Status.UNKNOWN, 0); }
        BoolExpr[] rewritten = prepared.Normalized;
        if (rewritten.Any(assertion => assertion.IsFalse))
            return (Status.UNSATISFIABLE, 0);

        KeyValuePair<Expr, Expr>[] abstracted = prepared.Abstracted;
        KeyValuePair<Expr, Expr>[] operations = prepared.Operations;
        BoolExpr[] finite = prepared.Finite;
        int allLength = rewritten.Length + operations.Length;
        using Solver solver = IrSmtSolver.Create(context, tactic: prepared.Congruent ? null : "qfbv");
        HashSet<Expr> refined = new HashSet<Expr>();
        HashSet<Expr> reachable = new HashSet<Expr>();
        Dictionary<Expr, Expr> dependencies = abstracted.ToDictionary(pair => pair.Value, pair => pair.Key);
        void Include(IEnumerable<Expr> expressions)
        {
            Stack<Expr> pending = new Stack<Expr>(expressions);
            while (pending.TryPop(out Expr? expression))
            {
                if (!reachable.Add(expression))
                    continue;

                // A shared constant hides its operands. Validate the complete
                // dependency closure even when its outer equation already holds
                // in the current model; otherwise nested quotients can invent SAT.
                if (dependencies.TryGetValue(expression, out Expr? operation))
                    pending.Push(operation);

                if (expression.IsApp)
                {
                    foreach (Expr child in expression.Args)
                        pending.Push(child);
                }
            }
        }
        Include(rewritten);
        Expr[] liveOperations = observe == null ? [] : abstracted.Where(pair => reachable.Contains(pair.Value)).Select(pair => pair.Key).ToArray();
        Dictionary<Expr, int> degrees = new Dictionary<Expr, int>();
        int Degree(Expr expression)
        {
            if (degrees.TryGetValue(expression, out int degree))
                return degree;

            if (dependencies.TryGetValue(expression, out Expr? operation))
                degree = Degree(operation);
            else
            {
                int[] children = expression.IsApp ? expression.Args.Select(Degree).ToArray() : [];
                degree = expression.IsNumeral ? 0 : GetProductDegree(expression, children);
            }
            degrees.Add(expression, degree);
            return degree;
        }
        Expr[] liveProducts = liveOperations.Where(operation => operation.FuncDecl.DeclKind == Z3_decl_kind.Z3_OP_BMUL).ToArray();
        int deepProducts = liveProducts.Count(product => Degree(product) > 32);
        int productDegree = liveProducts.Select(Degree).DefaultIfEmpty(0).Max();
        uint width = liveOperations.Select(operation => ((BitVecExpr)operation).SortSize).DefaultIfEmpty(0U).Max();
        Stopwatch watch = Stopwatch.StartNew();
        solver.Assert(finite.Take(rewritten.Length).Concat(finite.Skip(allLength)).ToArray());
        while (watch.ElapsedMilliseconds < timeout)
        {
            IrSmtSolver.Configure(context, solver, (uint)Math.Max(1, timeout - watch.ElapsedMilliseconds));
            Status status = solver.Check();
            observe?.Invoke(new Observation(prepared.Congruent, liveOperations.Length, liveProducts.Length, deepProducts, width, productDegree, refined.Count, status), solver.Assertions);
            if (status != Status.SATISFIABLE)
                return (status, refined.Count);

            if (refinement == IrSmtRefinement.Coarse)
                return (Status.SATISFIABLE, 0);

            using Microsoft.Z3.Model model = solver.Model;
            List<BoolExpr> constraints = new List<BoolExpr>();
            for (int index = 0; index < operations.Length; index++)
            {
                (Expr operation, Expr symbol) = operations[index];
                BoolExpr equation = finite[rewritten.Length + index];
                if (reachable.Contains(symbol) && !refined.Contains(operation) && !model.Evaluate(equation, true).IsTrue)
                {
                    refined.Add(operation);
                    constraints.Add(equation);
                    // Avoid bit-blasting every unrolled product from one
                    // spurious model. This changes refinement order only:
                    // SAT still requires validating ALL reachable operations.
                    if (products == IrSmtProducts.Congruent)
                        break;
                }
            }
            if (constraints.Count == 0)
                return (Status.SATISFIABLE, refined.Count);

            solver.Assert(constraints.ToArray());
            Include(constraints);
        }
        return (Status.UNKNOWN, refined.Count);
    }

    private sealed record Prepared(BoolExpr[] Normalized, KeyValuePair<Expr, Expr>[] Abstracted, KeyValuePair<Expr, Expr>[] Operations, BoolExpr[] Finite, bool Congruent);

    // The same translation as Check, with every exact arithmetic equation present.
    // Used to examine the entire witness relation, not to replace CEGAR proofs.
    internal static BoolExpr[] EncodeExact(Context context, IReadOnlyList<BoolExpr> assertions, IReadOnlyDictionary<Expr, Expr>? definitions,
        IReadOnlySet<FuncDecl> retainedInputs, IrSmtPreprocessing preprocessing = IrSmtPreprocessing.None)
    {
        if (preprocessing != IrSmtPreprocessing.None)
        {
            assertions = Preprocess(context, assertions, definitions, preprocessing, IrSmtSolver.TimeoutMilliseconds)
                ?? throw new NotSupportedException("Witness preprocessing produced multiple subgoals.");
            definitions = null;
        }
        return Prepare(context, assertions, definitions, IrSmtRefinement.Exact, preprocessing == IrSmtPreprocessing.None ? IrSmtProducts.Automatic : IrSmtProducts.Congruent, retainedInputs).Finite;
    }

    private static Prepared Prepare(Context context, IReadOnlyList<BoolExpr> assertions, IReadOnlyDictionary<Expr, Expr>? definitions, IrSmtRefinement refinement,
        IrSmtProducts products, IReadOnlySet<FuncDecl>? retainedInputs = null)
    {
        using Params simplification = context.MkParams();
        simplification.Add("flat", true);
        simplification.Add("cache_all", true);
        if (products == IrSmtProducts.Congruent)
            simplification.Add("bv_sort_ac", true);
        IrSmtQueryAbstraction abstraction = new IrSmtQueryAbstraction(context, simplification, products);
        if (definitions != null)
        {
            foreach ((Expr variable, Expr value) in definitions)
                abstraction._definitions.Add(variable, value);
        }
        else
        {
            foreach (BoolExpr assertion in assertions)
            {
                if (assertion.IsEq && assertion.Args[0].IsConst && !assertion.Args[0].IsNumeral
                    && assertion.Args[0].FuncDecl.DeclKind == Z3_decl_kind.Z3_OP_UNINTERPRETED)
                {
                    Expr variable = assertion.Args[0];
                    Expr value = assertion.Args[1];
                    HashSet<Expr> visited = new HashSet<Expr>();
                    Stack<Expr> pending = new Stack<Expr>();
                    pending.Push(value);
                    bool cyclic = false;
                    while (pending.TryPop(out Expr? term))
                    {
                        if (term.Equals(variable)) { cyclic = true; break; }
                        if (!visited.Add(term))
                            continue;

                        if (abstraction._definitions.TryGetValue(term, out Expr? definition))
                            pending.Push(definition);
                        else if (term.IsApp)
                        {
                            foreach (Expr child in term.Args)
                                pending.Push(child);
                        }
                    }
                    // Equations remain in the exact query; only optional inlining
                    // metadata is omitted when it would create a cyclic rewrite.
                    if (!cyclic)
                        abstraction._definitions.TryAdd(variable, value);
                }
            }
        }

        BoolExpr[] rewritten = abstraction.Normalize(assertions);
        if (rewritten.Any(assertion => assertion.IsFalse))
            return new Prepared(rewritten, [], [], rewritten, abstraction._abstractProducts);
        KeyValuePair<Expr, Expr>[] abstracted = abstraction._abstract.ToArray();
        KeyValuePair<Expr, Expr>[] operations = refinement == IrSmtRefinement.Exact ? abstracted : [];
        BoolExpr[] equations = operations.Select(pair => context.MkEq(pair.Value, pair.Key)).ToArray();
        BoolExpr[] all = rewritten.Concat(equations).ToArray();
        HashSet<FuncDecl> retained = abstraction._operations.Values.ToHashSet();
        if (retainedInputs != null)
            retained.UnionWith(retainedInputs);
        BoolExpr[] finite = new IrSmtFiniteQuery(context, retained).Encode(all);
        return new Prepared(rewritten, abstracted, operations, finite, abstraction._abstractProducts);
    }

    // Counts describe reachable applications actually abstracted in this query,
    // not the selected strategy or the number of solver retries. Degree saturates
    // at 33, the first degree above the deep-product strategy threshold.
    internal readonly record struct Observation(bool Congruent, int Operations, int Products, int DeepProducts, uint MaximumWidth, int ProductDegree, int Refinements, Status Status);

    [System.Diagnostics.CodeAnalysis.SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP003:Dispose previous before re-assigning", Justification = "AST wrappers can alias cached terms and share the caller's Z3 context.")]
    private Expr Rewrite(Expr expression)
    {
        if (_rewritten.TryGetValue(expression, out Expr? existing))
            return existing;

        if ((!expression.IsApp && !expression.IsNumeral) || !_active.Add(expression))
            throw new NotSupportedException("Only ground acyclic definitions can be expanded.");

        Expr result;
        if (_definitions.TryGetValue(expression, out Expr? definition))
            result = Rewrite(definition);
        else if (expression.IsConst || expression.IsNumeral)
            result = expression;
        else
        {
            result = expression.FuncDecl.Apply(expression.Args.Select(Rewrite).ToArray()).Simplify(simplification);
            if (!_abstractPhase && result is BitVecExpr extracted
                && result.FuncDecl.DeclKind == Z3_decl_kind.Z3_OP_EXTRACT
                && result.Args[0].FuncDecl.DeclKind is Z3_decl_kind.Z3_OP_BUREM or Z3_decl_kind.Z3_OP_BUREM_I
                && result.Args[0].Args[1] is BitVecNum divisor && divisor.BigInteger > 0)
            {
                // For every unsigned dividend, x % d is in [0, d - 1].
                // Extracted bits above that range are exactly zero, regardless
                // of how complex x became through loop-state substitutions.
                int low = result.FuncDecl.Parameters[1].Int;
                if (divisor.BigInteger <= BigInteger.One << low)
                    result = context.MkBV(0, extracted.SortSize);
            }
            if (!_abstractPhase && products == IrSmtProducts.Congruent && result is BitVecExpr quotient && result.NumArgs == 2
                && result.FuncDecl.DeclKind is Z3_decl_kind.Z3_OP_BUDIV or Z3_decl_kind.Z3_OP_BUDIV_I
                && (result.Args[0].Equals(result.Args[1]) || result.Args[0] is BitVecNum { BigInteger.IsZero: true }))
            {
                // Keep the original zero-divisor term, including Z3's internal
                // division form. Only the nonzero branch reduces to a constant;
                // operand and IR divide-by-zero traps remain independent.
                BitVecExpr zero = context.MkBV(0, quotient.SortSize);
                BitVecExpr nonzero = result.Args[0].Equals(result.Args[1]) ? context.MkBV(1, quotient.SortSize) : zero;
                result = context.MkITE(context.MkEq(result.Args[1], zero), quotient, nonzero).Simplify(simplification);
            }
            if (!_abstractPhase && result is BitVecExpr valueBits && result.NumArgs == 2)
            {
                Z3_decl_kind operation = result.FuncDecl.DeclKind;
                bool remainder = operation is Z3_decl_kind.Z3_OP_BUREM or Z3_decl_kind.Z3_OP_BUREM_I
                    or Z3_decl_kind.Z3_OP_BSREM or Z3_decl_kind.Z3_OP_BSREM_I;
                bool shift = operation is Z3_decl_kind.Z3_OP_BSHL or Z3_decl_kind.Z3_OP_BLSHR or Z3_decl_kind.Z3_OP_BASHR;
                if (((remainder || shift) && result.Args[0] is BitVecNum { BigInteger.IsZero: true })
                    || (remainder && result.Args[0].Equals(result.Args[1])))
                {
                    BitVecNum zero = context.MkBV(0, valueBits.SortSize);
                    if (_predicates.Reduce(context.MkEq(result, zero)).IsTrue)
                        result = zero;
                }
            }
            if (_abstractPhase && ShouldAbstract(result))
            {
                // Dropping arithmetic constraints enlarges the model set. Equal
                // applications share an abstraction; no property of the operation or
                // optimizer is assumed. Only UNSAT can discharge a proof goal.
                if (!_abstract.TryGetValue(result, out Expr? value))
                {
                    if (_abstractProducts)
                    {
                        (Z3_decl_kind, uint, uint) key = (result.FuncDecl.DeclKind, ((BitVecExpr)result).SortSize, result.NumArgs);
                        if (!_operations.TryGetValue(key, out FuncDecl? operation))
                        {
                            operation = context.MkFreshFuncDecl("arithmetic", result.Args.Select(argument => argument.Sort).ToArray(), result.Sort);
                            _operations.Add(key, operation);
                        }

                        value = operation.Apply(result.Args);
                    }
                    else
                        value = context.MkFreshConst("arithmetic", result.Sort);

                    _abstract.Add(result, value);
                }

                result = value;
            }
        }

        _active.Remove(expression);
        _rewritten.Add(expression, result);
        return result;
    }

    private bool ShouldAbstract(Expr expression)
    {
        if (expression is not BitVecExpr bits || bits.SortSize <= 16 || !expression.IsApp)
            return false;

        return expression.FuncDecl.DeclKind switch
        {
            Z3_decl_kind.Z3_OP_BMUL => _abstractProducts && expression.Args.Where(argument => argument is not BitVecNum).Skip(1).Any(),
            Z3_decl_kind.Z3_OP_BUDIV or Z3_decl_kind.Z3_OP_BSDIV or Z3_decl_kind.Z3_OP_BUREM or Z3_decl_kind.Z3_OP_BSREM or Z3_decl_kind.Z3_OP_BSMOD
                or Z3_decl_kind.Z3_OP_BUDIV_I or Z3_decl_kind.Z3_OP_BSDIV_I or Z3_decl_kind.Z3_OP_BUREM_I or Z3_decl_kind.Z3_OP_BSREM_I or Z3_decl_kind.Z3_OP_BSMOD_I
                => expression.Args[1] is not BitVecNum,
            _ => false
        };
    }
}