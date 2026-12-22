using System.Globalization;
using System.Numerics;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

internal static class IrSmtFuzzQuery
{
    // Explicit finite environments make enumeration complete, including reserved
    // and negative classes on inactive calls and distinct classes beyond UInt64.
    private static readonly BigInteger[] Classes = [-(BigInteger.One << 90), 0, 1, 2, 3, 4, 5, (BigInteger.One << 100) + 7, (BigInteger.One << 100) + 8];

    internal static int Run(int seed, int index, VerifierFuzzChecks checks)
    {
        Random random = new Random(unchecked((seed * 1000003) + index));

        Trace History(int depth)
        {
            if (depth == 0)
                return new Trace(0);

            return random.Next(3) switch
            {
                0 => new Trace(0),
                1 => new Trace(1, random.Next(2), random.Next(2), History(depth - 1)),
                _ => new Trace(2, random.Next(3), 0, History(depth - 1), History(depth - 1))
            };
        }

        Trace a = History(3);
        Trace b = index % 4 is 0 or 1 ? a : History(3);

        if (index % 4 == 2)
        {
            a = new Trace(1, 0, 0, new Trace(1, 1, 1, new Trace(0)));
            b = new Trace(1, 1, 1, new Trace(1, 0, 0, new Trace(0)));
        }

        Integer Number() => new Integer(random.Next(4), random.Next(Classes.Length));
        List<Predicate> shared = new List<Predicate>();

        Predicate Boolean(int depth)
        {
            if (shared.Count != 0 && random.Next(6) == 0)
                return shared[random.Next(shared.Count)];

            Predicate result = depth == 0
                ? random.Next(6) switch
                {
                    0 => new Predicate(Kind.P),
                    1 => new Predicate(Kind.Q),
                    2 => new Predicate(Kind.Guard),
                    3 => new Predicate(Kind.SameHistory),
                    4 => new Predicate(Kind.SameArgument),
                    _ => new Predicate(Kind.IntegerEqual, Left: Number(), Right: Number())
                }
                : random.Next(8) switch
                {
                    0 => new Predicate(Kind.Not, Boolean(depth - 1)),
                    1 => new Predicate(Kind.And, Boolean(depth - 1), Boolean(depth - 1)),
                    2 => new Predicate(Kind.Or, Boolean(depth - 1), Boolean(depth - 1)),
                    3 => new Predicate(Kind.Xor, Boolean(depth - 1), Boolean(depth - 1)),
                    4 => new Predicate(Kind.Implies, Boolean(depth - 1), Boolean(depth - 1)),
                    5 => new Predicate(Kind.Select, Boolean(depth - 1), Boolean(depth - 1), Boolean(depth - 1)),
                    6 => new Predicate(Kind.IntegerEqual, Left: Number(), Right: Number()),
                    _ => new Predicate(Kind.ZeroOrder, Left: Number(), Index: random.Next(8))
                };

            shared.Add(result);
            return result;
        }

        Predicate first = Boolean(3);
        Predicate second = Boolean(2);
        Predicate formula = (index % 4) switch
        {
            0 => new Predicate(Kind.Xor, new Predicate(Kind.And, first, second),
                new Predicate(Kind.Not, new Predicate(Kind.Or, new Predicate(Kind.Not, first), new Predicate(Kind.Not, second)))),
            1 => new Predicate(Kind.And, new Predicate(Kind.And, new Predicate(Kind.SameHistory), new Predicate(Kind.SameArgument)),
                new Predicate(Kind.Not, new Predicate(Kind.IntegerEqual, Left: new Integer(0), Right: new Integer(2)))),
            2 => new Predicate(Kind.And, new Predicate(Kind.Not, new Predicate(Kind.SameHistory)), first),
            _ => first
        };

        using Context context = new Context();
        BoolExpr p = context.MkBoolConst("p");
        BoolExpr q = context.MkBoolConst("q");
        BitVecExpr x = context.MkBVConst("x", 2);
        BitVecExpr y = context.MkBVConst("y", 2);
        using Constructor one = context.MkConstructor("call0", "isCall0", ["arg0"], [x.Sort], [0]);
        using Constructor two = context.MkConstructor("call1", "isCall1", ["arg1"], [x.Sort], [0]);
        DatatypeSort events = context.MkDatatypeSort("externalEvent", [one, two]);
        using Constructor initial = context.MkConstructor("initial", "isInitial", [], [], []);
        using Constructor step = context.MkConstructor("effect", "isEffect", ["previous", "event"], [null!, events], [0, 0]);
        DatatypeSort histories = context.MkDatatypeSort("externalHistory", [initial, step]);
        Dictionary<Expr, Expr> definitions = new Dictionary<Expr, Expr>();
        List<BoolExpr> premises = new List<BoolExpr>();

        Expr Define(string name, Expr value)
        {
            Expr variable = context.MkConst(name, value.Sort);
            definitions.Add(variable, value);
            premises.Add(context.MkEq(variable, value));
            return variable;
        }

        BoolExpr guard = (BoolExpr)Define("guard", context.MkXor(p, q));

        Expr NativeHistory(Trace trace) => trace.Kind switch
        {
            0 => histories.Constructors[0].Apply(),
            1 => histories.Constructors[1].Apply(NativeHistory(trace.A!), events.Constructors[trace.Index].Apply(trace.Argument == 0 ? x : y)),
            _ => context.MkITE(trace.Index switch { 0 => p, 1 => q, _ => context.MkEq(x, y) }, NativeHistory(trace.A!), NativeHistory(trace.B!))
        };

        Expr ha = Define("historyA", NativeHistory(a));
        Expr hb = Define("historyB", NativeHistory(b));
        FuncDecl completion = context.MkFuncDecl("completion", [histories, x.Sort], context.IntSort);
        IntExpr ca = (IntExpr)completion.Apply(ha, x);
        IntExpr cb = (IntExpr)completion.Apply(hb, y);
        IntExpr ia = (IntExpr)Define("integerA", ca);
        IntExpr ib = (IntExpr)Define("integerB", context.MkITE(guard, cb, Literal(Classes[index % Classes.Length])));
        IntNum Literal(BigInteger value) => context.MkInt(value.ToString(CultureInfo.InvariantCulture));
        Expr NativeInteger(Integer term) => term.Slot switch { 0 => ia, 1 => ib, 2 => cb, _ => Literal(Classes[term.Index]) };

        BoolExpr Native(Predicate term) => term.Kind switch
        {
            Kind.P => p,
            Kind.Q => q,
            Kind.Guard => guard,
            Kind.SameHistory => context.MkEq(ha, hb),
            Kind.SameArgument => context.MkEq(x, y),
            Kind.IntegerEqual => context.MkEq(NativeInteger(term.Left!), NativeInteger(term.Right!)),
            Kind.ZeroOrder => Order(term.Index, (ArithExpr)(term.Index < 4 ? NativeInteger(term.Left!) : Literal(0)),
                (ArithExpr)(term.Index < 4 ? Literal(0) : NativeInteger(term.Left!))),
            Kind.Not => context.MkNot(Native(term.A!)),
            Kind.And => context.MkAnd(Native(term.A!), Native(term.B!)),
            Kind.Or => context.MkOr(Native(term.A!), Native(term.B!)),
            Kind.Xor => context.MkXor(Native(term.A!), Native(term.B!)),
            Kind.Implies => context.MkImplies(Native(term.A!), Native(term.B!)),
            _ => (BoolExpr)context.MkITE(Native(term.A!), Native(term.B!), Native(term.C!))
        };

        BoolExpr Order(int operation, ArithExpr left, ArithExpr right) => (operation % 4) switch
        {
            0 => context.MkGe(left, right), 1 => context.MkGt(left, right), 2 => context.MkLe(left, right), _ => context.MkLt(left, right)
        };

        foreach (IntExpr value in new[] { ca, cb })
            premises.Add(context.MkOr(Classes.Select(code => context.MkEq(value, Literal(code))).ToArray()));

        premises.Add(context.MkImplies(guard, context.MkAnd(context.MkGe(ca, Literal(0)), context.MkNot(context.MkEq(ca, Literal(3))))));
        premises.Add(context.MkImplies(context.MkOr(p, q), context.MkAnd(context.MkGe(cb, Literal(0)), context.MkNot(context.MkEq(cb, Literal(3))))));
        BoolExpr query = Native(formula);
        Expr[] roots = [p, q, x, y];
        Expr[] substitutions = [.. roots, ca, cb, .. definitions.Keys];
        int[] positive = new int[4];
        int[] total = new int[4];
        (Expr[] Values, bool Truth)? trueWitness = null;
        (Expr[] Values, bool Truth)? falseWitness = null;
        int rows = 0;
        int congruenceRejections = 0;
        BitVecExpr choiceA = context.MkBVConst("completionChoiceA", 4);
        BitVecExpr choiceB = context.MkBVConst("completionChoiceB", 4);

        Expr Choice(BitVecExpr choice)
        {
            Expr result = Literal(Classes[^1]);
            for (int value = Classes.Length - 2; value >= 0; value--)
                result = context.MkITE(context.MkEq(choice, context.MkBV((uint)value, 4)), Literal(Classes[value]), result);

            return result;
        }

        List<IrSmtWitnessChecks.Row> members = new List<IrSmtWitnessChecks.Row>();
        List<IrSmtWitnessChecks.Row> negativeMembers = new List<IrSmtWitnessChecks.Row>();

        for (int flags = 0; flags < 4; flags++)
        for (int left = 0; left < 4; left++)
        for (int right = 0; right < 4; right++)
        {
            Row input = new Row((flags & 1) != 0, (flags & 2) != 0, left, right, 0, 0);
            string historyA = TraceValue(a, input);
            string historyB = TraceValue(b, input);
            bool sameKey = historyA == historyB && left == right;
            Expr[] inputValues = [context.MkBool(input.P), context.MkBool(input.Q), context.MkBV((uint)left, 2), context.MkBV((uint)right, 2)];
            Expr[] historyValues = definitions.Values.Take(3).Select(value => value.Substitute(roots, inputValues).Simplify()).ToArray();
            BoolExpr nativeSameKey = context.MkAnd(context.MkEq(historyValues[1], historyValues[2]), context.MkEq(inputValues[2], inputValues[3]));
            Assert.True(sameKey ? nativeSameKey.Simplify().IsTrue : nativeSameKey.Simplify().IsFalse, $"History-key oracle: seed={seed}, case={index}, flags={flags}, x={left}, y={right}, historyA={historyA}, historyB={historyB}");

            foreach (BigInteger codeA in Classes)
            {
                foreach (BigInteger codeB in Classes)
                {
                    Row row = input with { A = codeA, B = codeB };
                    bool valid = (!(input.P ^ input.Q) || (codeA >= 0 && codeA != 3))
                                 && (!(input.P || input.Q) || (codeB >= 0 && codeB != 3));

                    Expr[] literals =
                    [
                        .. inputValues, Literal(codeA), Literal(codeB), context.MkBool(input.P ^ input.Q), historyValues[1], historyValues[2],
                        Literal(codeA), Literal(input.P ^ input.Q ? codeB : Classes[index % Classes.Length])
                    ];

                    bool admitted = true;

                    for (int premiseIndex = 0; premiseIndex < premises.Count; premiseIndex++)
                    {
                        BoolExpr grounded = (BoolExpr)premises[premiseIndex].Substitute(substitutions, literals).Simplify();
                        if (!grounded.IsTrue && !grounded.IsFalse)
                            Assert.Fail($"Unresolved formula premise: seed={seed}, case={index}, premise={premiseIndex}, flags={flags}, x={left}, y={right}, a={codeA}, b={codeB}: {grounded}");

                        admitted &= grounded.IsTrue;
                    }

                    Assert.True(valid == admitted, $"Contract oracle: seed={seed}, case={index}, flags={flags}, x={left}, y={right}, a={codeA}, b={codeB}, historyA={historyA}, historyB={historyB}, valid={valid}, admitted={admitted}");

                    bool truth = Evaluate(formula, row, historyA == historyB, Classes[index % Classes.Length]);
                    BoolExpr literal = (BoolExpr)query.Substitute(substitutions, literals).Simplify();
                    Assert.True(truth ? literal.IsTrue : literal.IsFalse, $"Formula oracle disagreement: seed={seed}, case={index}, flags={flags}, x={left}, y={right}, a={codeA}, b={codeB}");
                    bool consistent = !sameKey || codeA == codeB;
                    members.Add(new IrSmtWitnessChecks.Row([
                        .. inputValues,
                        context.MkBV((uint)Array.IndexOf(Classes, codeA), 4), context.MkBV((uint)Array.IndexOf(Classes, codeB), 4)
                    ], valid && consistent && truth));

                    negativeMembers.Add(new IrSmtWitnessChecks.Row(members[^1].Values, valid && consistent && !truth));
                    if (index % 4 == 1 && sameKey && codeA != codeB && valid && truth)
                        congruenceRejections++;

                    if (!valid || !consistent)
                        continue;

                    total[flags]++;
                    if (truth)
                        positive[flags]++;

                    if (truth && trueWitness == null)
                        trueWitness = (literals[..6], true);

                    if (!truth && falseWitness == null)
                        falseWitness = (literals[..6], false);

                    rows++;
                }
            }
        }

        string identity = $"Formula verifier fuzz seed={seed}, case={index}";
        IrSmtWitnessChecks membership = new IrSmtWitnessChecks(context, [.. roots, choiceA, choiceB]);
        membership.Compare([
                .. premises, query, context.MkBVULE(choiceA, context.MkBV((uint)Classes.Length - 1, 4)),
                context.MkBVULE(choiceB, context.MkBV((uint)Classes.Length - 1, 4)), context.MkEq(ca, Choice(choiceA)), context.MkEq(cb, Choice(choiceB))
            ],
            members, identity + ", complete environment witness set", definitions);

        membership.Compare([
                .. premises, context.MkNot(query), context.MkBVULE(choiceA, context.MkBV((uint)Classes.Length - 1, 4)),
                context.MkBVULE(choiceB, context.MkBV((uint)Classes.Length - 1, 4)), context.MkEq(ca, Choice(choiceA)), context.MkEq(cb, Choice(choiceB))
            ],
            negativeMembers, identity + ", complete negative environment witness set", definitions);

        checks.RecordCongruenceRejections(congruenceRejections);
        checks.Compare(context, [.. premises, query], positive.Sum() != 0, identity + ", positive", definitions);
        checks.Compare(context, [.. premises, context.MkNot(query)], positive.Sum() != total.Sum(), identity + ", negative", definitions);
        for (int flags = 0; flags < 4; flags++)
            checks.Compare(context, [.. premises, context.MkEq(p, context.MkBool((flags & 1) != 0)), context.MkEq(q, context.MkBool((flags & 2) != 0)), query], positive[flags] != 0, identity + $", Boolean case={flags}", definitions);

        foreach ((Expr[] values, bool truth) in new[] { trueWitness, falseWitness }.Where(witness => witness != null).Select(witness => witness!.Value))
        {
            BoolExpr[] bindings = roots.Concat(new Expr[] { ca, cb }).Zip(values, context.MkEq).ToArray();
            checks.Compare(context, [.. premises, .. bindings, query], truth, identity + $", witness={truth}", definitions);
            checks.Compare(context, [.. premises, .. bindings, query], truth, identity + $", inferred definitions, witness={truth}");
        }

        return rows;
    }

    private static string TraceValue(Trace trace, Row row) => trace.Kind switch
    {
        0 => "",
        1 => TraceValue(trace.A!, row) + $"/{trace.Index}:{(trace.Argument == 0 ? row.X : row.Y)}",
        _ => TraceValue(trace.Index switch { 0 => row.P, 1 => row.Q, _ => row.X == row.Y } ? trace.A! : trace.B!, row)
    };

    private static bool Evaluate(Predicate predicate, Row row, bool sameHistory, BigInteger alternative)
    {
        BigInteger Number(Integer term) => term.Slot switch { 0 => row.A, 1 => row.P ^ row.Q ? row.B : alternative, 2 => row.B, _ => Classes[term.Index] };
        bool Child(Predicate term) => Evaluate(term, row, sameHistory, alternative);

        if (predicate.Kind == Kind.ZeroOrder)
        {
            BigInteger a = predicate.Index < 4 ? Number(predicate.Left!) : 0;
            BigInteger b = predicate.Index < 4 ? 0 : Number(predicate.Left!);
            return (predicate.Index % 4) switch { 0 => a >= b, 1 => a > b, 2 => a <= b, _ => a < b };
        }

        return predicate.Kind switch
        {
            Kind.P => row.P, Kind.Q => row.Q, Kind.Guard => row.P ^ row.Q,
            Kind.SameHistory => sameHistory, Kind.SameArgument => row.X == row.Y,
            Kind.IntegerEqual => Number(predicate.Left!) == Number(predicate.Right!),
            Kind.Not => !Child(predicate.A!), Kind.And => Child(predicate.A!) && Child(predicate.B!),
            Kind.Or => Child(predicate.A!) || Child(predicate.B!), Kind.Xor => Child(predicate.A!) ^ Child(predicate.B!),
            Kind.Implies => !Child(predicate.A!) || Child(predicate.B!),
            _ => Child(predicate.A!) ? Child(predicate.B!) : Child(predicate.C!)
        };
    }

    private enum Kind
    {
        P,
        Q,
        Guard,
        SameHistory,
        SameArgument,
        IntegerEqual,
        ZeroOrder,
        Not,
        And,
        Or,
        Xor,
        Implies,
        Select
    }

    private sealed record Trace(int Kind, int Index = 0, int Argument = 0, Trace? A = null, Trace? B = null);
    private sealed record Integer(int Slot, int Index = 0);
    private sealed record Predicate(Kind Kind, Predicate? A = null, Predicate? B = null, Predicate? C = null, Integer? Left = null, Integer? Right = null, int Index = 0);
    private readonly record struct Row(bool P, bool Q, int X, int Y, BigInteger A, BigInteger B);
}