using System.Numerics;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;

// The oracle below implements the small generated language directly. Do not use
// IrOperations, IrInterpreter, optimizer facts, or SMT evaluation in this oracle.
internal static class IrSmtFuzzProgram
{
    internal const int Bound = 3;

    internal static IrFunction Generate(Random random, int index, bool wide)
    {
        if (index >= 8)
            return Required(index == 9);

        IrVariableId x = new IrVariableId(0, wide ? IrType.U32 : IrType.U8);
        IrVariableId v = new IrVariableId(5, IrType.U32);
        IrVariableId w = new IrVariableId(6, IrType.U32);
        IrVariableId i = new IrVariableId(7, IrType.U32);
        IrVariableId j = new IrVariableId(8, IrType.U32);
        IrVariableId powerValue = new IrVariableId(9, IrType.U32);
        bool partial = index % 4 != 0;
        List<IrExpression> shared = new List<IrExpression>();

        IrExpression Word(int depth)
        {
            if (depth == 0)
            {
                return random.Next(5) switch
                {
                    0 => Convert(IrType.U32, Read(x)),
                    1 => Read(v),
                    2 => Read(w),
                    _ => U32((uint)random.Next(8))
                };
            }

            if (shared.Count != 0 && random.Next(5) == 0)
                return shared[random.Next(shared.Count)];

            IrExpression a = Word(depth - 1);
            IrExpression b = Word(depth - 1);
            IrExpression result = random.Next(partial ? 12 : 7) switch
            {
                0 => Add(a, b),
                1 => Subtract(a, b),
                2 => Multiply(a, b),
                3 => And(a, b),
                4 => Or(a, b),
                5 => Xor(a, b),
                6 => Convert(IrType.U32, Convert(new[] { IrType.I8, IrType.U16, IrType.I16, IrType.I64 }[random.Next(4)], a)),
                7 => Divide(a, And(b, U32(3))),
                8 => Mod(a, b),
                9 => ShiftLeft(a, I32(new[] { -1, 0, 1, 31, 32 }[random.Next(5)])),
                10 => ShiftRight(a, Convert(IrType.I32, b)),
                _ => Convert(IrType.U32, Add(Convert(IrType.I8, a), new IrI8Literal((sbyte)random.Next(-4, 5))))
            };

            shared.Add(result);
            return result;
        }

        IrExpression Condition(int depth)
        {
            if (depth == 0)
                return Read(new IrVariableId(1 + random.Next(4), IrType.Bool));

            return random.Next(6) switch
            {
                0 => AndAlso(Condition(depth - 1), Condition(depth - 1)),
                1 => OrElse(Condition(depth - 1), Condition(depth - 1)),
                2 => Equal(Condition(depth - 1), Bool(false)),
                3 => Less(Word(1), Word(1)),
                4 => Equal(Word(1), Word(1)),
                _ => Less(Convert(IrType.I8, Word(1)), Convert(IrType.I8, Word(1)))
            };
        }

        IrBlock Updates() => Block(Assign(w, Word(2)), Assign(v, Word(2)),
            IfElse(Condition(1), Block(Assign(v, Word(1))), Block(Assign(w, Word(1)))));

        List<IrStatement> statements = new List<IrStatement>
        {
            Assign(v, wide ? Read(x) : And(Convert(IrType.U32, Read(x)), U32(3))), Assign(w, U32((uint)random.Next(8))), Assign(powerValue, U32(0))
        };

        if (index % 4 == 0)
        {
            for (int power = 0; power < 6; power++)
                statements.Add(Assign(v, Multiply(Read(v), Read(v))));

            statements.Add(Assign(powerValue, Read(v)));
        }

        statements.AddRange(Updates().Statements);
        if (index % 3 == 1)
            statements.Add(Assign(x, Convert(x.Type, Word(1))));
        else if (index % 3 == 2)
            statements.Add(Assign(new IrVariableId(2, IrType.Bool), Condition(1)));

        if (index % 4 >= 2)
        {
            IrBlock body = Block(Assign(i, Add(Read(i), U32(1))),
                If(Read(new IrVariableId(1, IrType.Bool)), new IrContinueStatement()),
                Assign(j, U32(0)),
                While(Less(Read(j), U32(2)),
                    Assign(j, Add(Read(j), U32(1))),
                    If(Read(new IrVariableId(2, IrType.Bool)), new IrBreakStatement()),
                    Assign(v, Word(1))),
                Assign(w, Word(1)),
                If(Condition(1), new IrBreakStatement()));

            statements.Add(Assign(i, U32(0)));
            statements.Add(new IrLoopStatement(AndAlso(Less(Read(i), U32(2)), Condition(1)), body));
        }

        statements.Add(If(Read(new IrVariableId(3, IrType.Bool)), Return(Add(Word(1), Read(powerValue)))));
        statements.Add(Return(Add(Word(1), Read(powerValue))));
        return new IrFunction("Enumerated", IrType.U32,
            [
                new IrVariable("x", x.Type), new IrVariable("a", IrType.Bool), new IrVariable("b", IrType.Bool),
                new IrVariable("c", IrType.Bool), new IrVariable("d", IrType.Bool)
            ],
            [new IrVariable("v", IrType.U32), new IrVariable("w", IrType.U32), new IrVariable("i", IrType.U32), new IrVariable("j", IrType.U32), new IrVariable("power", IrType.U32)],
            new IrBlock(statements.ToArray()));
    }

    internal static IrFunction PruneRangeBranch(IrFunction function)
    {
        IrStatement[] statements = function.Body.Statements.Select(statement => statement is IrLoopStatement loop
            ? new IrLoopStatement(loop.Condition, new IrBlock(loop.Body.Statements.Where((_, index) => index != 2).ToArray()))
            : statement).ToArray();

        return new IrFunction(function.Name, function.ReturnType, function.Parameters, function.Locals, new IrBlock(statements));
    }

    internal static IrFunction Perturb(IrFunction function)
    {
        static IrBlock Change(IrBlock block) => new IrBlock(block.Statements.Select(statement => statement switch
        {
            IrReturnStatement returned => IfElse(Read(new IrVariableId(4, IrType.Bool)),
                Block(Return(Xor(returned.Value, U32(1)))), Block(Return(returned.Value))),
            IrIfStatement branch => new IrIfStatement(branch.Condition, Change(branch.IfTrue), branch.IfFalse == null ? null : Change(branch.IfFalse)),
            IrLoopStatement loop => new IrLoopStatement(loop.Condition, Change(loop.Body)),
            _ => statement
        }).ToArray());

        return new IrFunction(function.Name, function.ReturnType, function.Parameters, function.Locals, Change(function.Body));
    }

    internal static IrLiteral[] Arguments(int row, bool wide) => [wide ? U32((uint)row & 255) : new IrU8Literal((byte)(row & 255)), Bool((row & 256) != 0), Bool((row & 512) != 0), Bool((row & 1024) != 0), Bool((row & 2048) != 0)];

    internal static Result Evaluate(IrFunction function, int row)
    {
        ulong[] variables = new ulong[function.VariableCount];
        variables[0] = (uint)row & 255;
        for (int flag = 0; flag < 4; flag++)
            variables[flag + 1] = (row & (256 << flag)) == 0 ? 0UL : 1UL;

        ulong value = 0;

        try
        {
            Flow flow = Block(function.Body);
            return new Result(value, 0, flow == Flow.Return);
        }
        catch (IrExecutionException)
        {
            return new Result(0, 1, false);
        }
        catch (DivideByZeroException)
        {
            return new Result(0, 2, false);
        }

        ulong Expression(IrExpression expression)
        {
            switch (expression)
            {
                case IrVariableExpression read:
                    return variables[read.VariableId.Value];
                case IrBoolLiteral boolean:
                    return boolean.Value ? 1UL : 0UL;
                case IrU8Literal number:
                    return number.Value;
                case IrU32Literal number:
                    return number.Value;
                case IrI8Literal number:
                    return unchecked((byte)number.Value);
                case IrI32Literal number:
                    return unchecked((uint)number.Value);
                case IrConversionExpression conversion:
                {
                    ulong bits = Expression(conversion.Operand);
                    BigInteger numeric = Numeric(bits, conversion.Operand.Type);
                    return Wrap(numeric, conversion.Type);
                }
                case IrLogicalExpression logical:
                {
                    bool left = Expression(logical.Left) != 0;
                    if ((logical.Operation == LogicalOperation.AndAlso && !left) || (logical.Operation == LogicalOperation.OrElse && left))
                        return left ? 1UL : 0UL;

                    return Expression(logical.Right) == 0 ? 0UL : 1UL;
                }
                case IrBinaryExpression binary:
                {
                    ulong a = Expression(binary.Left);
                    ulong b = Expression(binary.Right);
                    BigInteger x = Numeric(a, binary.Left.Type);
                    BigInteger y = Numeric(b, binary.Right.Type);
                    if (binary.Operation is BinaryOperation.Equal or BinaryOperation.NotEqual)
                        return binary.Operation == BinaryOperation.Equal == (a == b) ? 1UL : 0UL;

                    if (binary.Operation is BinaryOperation.LessThan or BinaryOperation.LessThanOrEqual or BinaryOperation.GreaterThan or BinaryOperation.GreaterThanOrEqual)
                    {
                        return binary.Operation switch
                        {
                            BinaryOperation.LessThan => x < y, BinaryOperation.LessThanOrEqual => x <= y,
                            BinaryOperation.GreaterThan => x > y, _ => x >= y
                        }
                            ? 1UL
                            : 0UL;
                    }

                    if (binary.Operation is BinaryOperation.Divide or BinaryOperation.Modulo && b == 0)
                        throw new DivideByZeroException();

                    if (binary.Operation is BinaryOperation.ShiftLeft or BinaryOperation.ShiftRight && (y < 0 || y >= binary.Left.Type.BitWidth))
                        throw new IrExecutionException();

                    BigInteger result = binary.Operation switch
                    {
                        BinaryOperation.Add => x + y,
                        BinaryOperation.Subtract => x - y,
                        BinaryOperation.Multiply => x * y,
                        BinaryOperation.And => a & b,
                        BinaryOperation.Or => a | b,
                        BinaryOperation.ExclusiveOr => a ^ b,
                        BinaryOperation.Divide => a / b,
                        BinaryOperation.Modulo => a % b,
                        BinaryOperation.ShiftLeft => new BigInteger(a) << (int)y,
                        BinaryOperation.ShiftRight => a >> (int)y,
                        _ => throw new InvalidOperationException("Unknown enumerated operation.")
                    };

                    if (binary.Type.IsSignedIntegral && binary.Operation is BinaryOperation.Add or BinaryOperation.Subtract or BinaryOperation.Multiply
                                                     && (result < -(BigInteger.One << (binary.Type.BitWidth - 1)) || result >= BigInteger.One << (binary.Type.BitWidth - 1)))
                        throw new IrExecutionException();

                    return Wrap(result, binary.Type);
                }
                default:
                    throw new InvalidOperationException("Unknown enumerated expression.");
            }
        }

        Flow Block(IrBlock block)
        {
            foreach (IrStatement statement in block.Statements)
            {
                switch (statement)
                {
                    case IrAssignmentStatement assignment:
                        variables[assignment.VariableId.Value] = Expression(assignment.Value);
                        break;
                    case IrReturnStatement returned:
                        value = Expression(returned.Value);
                        return Flow.Return;
                    case IrIfStatement branch:
                    {
                        IrBlock? chosen = Expression(branch.Condition) != 0 ? branch.IfTrue : branch.IfFalse;
                        Flow flow = chosen == null ? Flow.Normal : Block(chosen);
                        if (flow != Flow.Normal)
                            return flow;

                        break;
                    }
                    case IrLoopStatement loop:
                    {
                        for (int iteration = 0; Expression(loop.Condition) != 0; iteration++)
                        {
                            if (iteration >= Bound)
                                throw new InvalidOperationException("Generated loop exceeded its enumeration bound.");

                            Flow flow = Block(loop.Body);
                            if (flow == Flow.Return)
                                return flow;

                            if (flow == Flow.Break)
                                break;
                        }

                        break;
                    }
                    case IrBreakStatement:
                        return Flow.Break;
                    case IrContinueStatement:
                        return Flow.Continue;
                    default:
                        throw new InvalidOperationException("Unknown enumerated statement.");
                }
            }

            return Flow.Normal;
        }
    }

    private static IrFunction Required(bool nonlinearLoop)
    {
        IrVariableId x = new IrVariableId(0, IrType.U8);
        IrVariableId v = new IrVariableId(5, IrType.U32);
        IrVariableId w = new IrVariableId(6, IrType.U32);
        IrVariableId i = new IrVariableId(7, IrType.U32);
        IrExpression word = Convert(IrType.U32, Read(x));
        List<IrStatement> body = new List<IrStatement>();

        if (nonlinearLoop)
        {
            IrVariableId basis = new IrVariableId(9, IrType.U32);
            body.Add(Assign(basis, word));
            IrExpression power = Read(basis);
            for (int n = 0; n < 6; n++)
                power = Multiply(power, power);

            body.AddRange(Block(Assign(v, U32(0)), Assign(w, U32(0)), Assign(i, U32(0)),
                While(Less(Read(i), U32(2)), Assign(i, Add(Read(i), U32(1))), Assign(v, power),
                    If(Greater(Divide(Read(v), Or(And(word, U32(3)), U32(1))), Read(v)), Return(Xor(Read(v), U32(1)))),
                    Assign(w, Divide(Add(Read(v), U32(1)), And(word, U32(3)))),
                    If(Read(new IrVariableId(1, IrType.Bool)), new IrContinueStatement()),
                    If(Read(new IrVariableId(2, IrType.Bool)), new IrBreakStatement()))).Statements);

            word = Add(Read(v), Read(w));
        }

        body.Add(Return(word));
        return new IrFunction(nonlinearLoop ? "RequiredNonlinearLoop" : "RequiredBooleanWitness", IrType.U32,
            [
                new IrVariable("x", IrType.U8), new IrVariable("a", IrType.Bool), new IrVariable("b", IrType.Bool),
                new IrVariable("c", IrType.Bool), new IrVariable("d", IrType.Bool)
            ],
            [new IrVariable("v", IrType.U32), new IrVariable("w", IrType.U32), new IrVariable("i", IrType.U32), new IrVariable("j", IrType.U32), new IrVariable("power", IrType.U32)],
            new IrBlock(body.ToArray()));
    }

    private static BigInteger Numeric(ulong bits, IrType type) => type.IsSignedIntegral && (bits & (1UL << (type.BitWidth - 1))) != 0 ? new BigInteger(bits) - (BigInteger.One << type.BitWidth) : bits;

    private static ulong Wrap(BigInteger value, IrType type) => (ulong)(value & ((BigInteger.One << type.BitWidth) - 1));

    internal readonly record struct Result(ulong Value, int Trap, bool Returned);

    private enum Flow
    {
        Normal,
        Return,
        Break,
        Continue
    }
}