using System;
using System.Collections.Generic;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

// Finite inputs in wide BV theory deliberately reach arithmetic abstraction.
// Truth comes from independent unsigned arithmetic, not another SMT encoding.
#pragma warning disable IDISP001, IDISP004
internal static class IrSmtFuzzArithmetic
{
    internal static void Run(int seed, VerifierFuzzChecks checks)
    {
        using Context context = new Context();
        BitVecExpr x = context.MkBVConst("arithmeticX", 32);
        BitVecExpr y = context.MkBVConst("arithmeticY", 32);
        BoolExpr domain = context.MkAnd(context.MkBVULE(x, context.MkBV(3, 32)), context.MkBVULE(y, context.MkBV(3, 32)));
        Dictionary<Expr, Expr> definitions = new Dictionary<Expr, Expr>();
        BitVecExpr RepeatedSquare(BitVecExpr value, int remaining) => remaining == 0 ? value : RepeatedSquare(context.MkBVMul(value, value), remaining - 1);
        BoolExpr unequalPowers = context.MkNot(context.MkEq(RepeatedSquare(x, 6), RepeatedSquare(y, 6)));
        BoolExpr largerQuotient = context.MkBVUGT(context.MkBVUDiv(x, y), x);
        bool quotientWitness = false;
        bool sameInputWitness = false;
        bool powerWitness = false;
        for (uint left = 0; left < 4; left++)
        for (uint right = 0; right < 4; right++)
        {
            uint leftPower = left;
            uint rightPower = right;
            for (int power = 0; power < 6; power++)
            {
                leftPower = unchecked(leftPower * leftPower);
                rightPower = unchecked(rightPower * rightPower);
            }
            quotientWitness |= right != 0 && left / right > left;
            sameInputWitness |= left == right && leftPower != rightPower;
            powerWitness |= leftPower != rightPower;
        }
        string identity = $"Arithmetic verifier fuzz seed={seed}";
        checks.Compare(context, [domain, context.MkNot(context.MkEq(y, context.MkBV(0, 32))), largerQuotient], quotientWitness,
            identity + ", quotient range", definitions);
        checks.Compare(context, [domain, context.MkEq(x, y), unequalPowers], sameInputWitness,
            identity + ", congruent deep products", definitions);
        checks.Compare(context, [domain, unequalPowers], powerWitness,
            identity + ", distinct deep products", definitions);
    }
}