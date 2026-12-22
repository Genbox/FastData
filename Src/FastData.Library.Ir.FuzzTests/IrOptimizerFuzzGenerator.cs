using System.Buffers.Binary;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Optimization;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;

/// <summary>Builds random single-function IR programs with heavy subexpression sharing. Loops are bounded by construction.</summary>
internal sealed class IrOptimizerFuzzGenerator(Random random)
{
    private static readonly IrType[] _integerTypes = [IrType.U8, IrType.U16, IrType.U32, IrType.U64, IrType.I8, IrType.I16, IrType.I32, IrType.I64];
    private static readonly IrType[] _parameterTypes = [IrType.U32, IrType.U32, IrType.U64, IrType.U8, IrType.I32, IrType.I32, IrType.I8, IrType.Bool, IrType.Bool, IrType.Bool, IrType.U16, IrType.I16, IrType.I64];
    private static readonly BinaryOperation[] _arithmetic = [BinaryOperation.Add, BinaryOperation.Subtract, BinaryOperation.Multiply, BinaryOperation.And, BinaryOperation.Or, BinaryOperation.ExclusiveOr];
    private static readonly BinaryOperation[] _comparisons = [BinaryOperation.Equal, BinaryOperation.NotEqual, BinaryOperation.LessThan, BinaryOperation.LessThanOrEqual, BinaryOperation.GreaterThan, BinaryOperation.GreaterThanOrEqual];

    private readonly Dictionary<IrType, List<IrExpression>> _expressionsByType = new Dictionary<IrType, List<IrExpression>>();
    private readonly Dictionary<IrType, List<IrVariableId>> _variablesByType = new Dictionary<IrType, List<IrVariableId>>();

    internal IrFunctionId PureId { get; private set; }
    internal IrFunctionId TotalId { get; private set; }
    internal IrFunctionId UnknownId { get; private set; }
    internal IrFunctionId FunctionId { get; private set; }

    internal IrFunctionEffects GetEffects(IrFunctionId id)
    {
        if (id == PureId)
            return IrFunctionEffects.Pure;

        if (id == TotalId)
            return IrFunctionEffects.Pure | IrFunctionEffects.Total;

        return IrFunctionEffects.None;
    }

    internal IrProgram Build()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        PureId = builder.ExternalFunction("pure", new IrFunctionSignature(IrType.U32, [IrType.U32]));
        TotalId = builder.ExternalFunction("total", new IrFunctionSignature(IrType.U32, [IrType.U32]));
        UnknownId = builder.ExternalFunction("unk", new IrFunctionSignature(IrType.U32, [IrType.U32]));
        IrType returnType = random.Next(2) == 0 ? IrType.Bool : _integerTypes[random.Next(_integerTypes.Length)];
        IrFunctionBuilder function = builder.Function("F", returnType);
        FunctionId = function.Id;

        for (int i = 0; i < _parameterTypes.Length; i++)
            GetVariables(_parameterTypes[i]).Add(function.Parameter("p" + i, _parameterTypes[i]));

        List<IrStatement> body = new List<IrStatement>();

        switch (random.Next(10))
        {
            case 0:
                body.Add(Return(CreateExpression(returnType, 5)));
                break;
            case 1:
                body.Add(IfElse(CreateExpression(IrType.Bool, 4), Block(Return(CreateExpression(returnType, 3))), Block(Return(CreateExpression(returnType, 3)))));
                break;
            case 2:
            {
                IrType localType = _integerTypes[random.Next(_integerTypes.Length)];
                IrVariableId x = function.Local("x", localType);
                body.Add(Assign(x, CreateExpression(localType, 3)));
                GetVariables(localType).Add(x);
                body.Add(If(CreateExpression(IrType.Bool, 4), Assign(x, CreateExpression(localType, 3))));
                if (random.Next(2) == 0)
                    body.Add(IfElse(CreateExpression(IrType.Bool, 3), Block(Assign(x, CreateExpression(localType, 3))), Block(If(CreateExpression(IrType.Bool, 3), Return(CreateExpression(returnType, 2))))));

                body.Add(Return(CreateExpression(returnType, 4)));
                break;
            }
            case 3:
            {
                IrVariableId i = function.Local("i", IrType.U32);
                IrVariableId accumulator = function.Local("acc", IrType.U32);
                body.Add(Assign(i, U32(0)));
                body.Add(Assign(accumulator, CreateExpression(IrType.U32, 2)));
                GetVariables(IrType.U32).Add(i);
                GetVariables(IrType.U32).Add(accumulator);

                // The counter is incremented first in every iteration and is never assigned elsewhere, so both conditions stop within a few iterations.
                IrExpression condition = AndAlso(Less(Read(i), U32(4)), CreateExpression(IrType.Bool, 3));
                if (random.Next(2) == 0)
                    condition = Less(Add(Multiply(Read(i), Read(i)), Multiply(Read(i), Read(i))), Add(U32(20), And(CreateExpression(IrType.U32, 2), U32(7))));

                List<IrStatement> loop = new List<IrStatement>();
                loop.Add(Assign(i, Add(Read(i), U32(1))));
                if (random.Next(2) == 0)
                    loop.Add(If(CreateExpression(IrType.Bool, 3), new IrContinueStatement()));

                loop.Add(Assign(accumulator, CreateExpression(IrType.U32, 3)));
                if (random.Next(2) == 0)
                    loop.Add(If(CreateExpression(IrType.Bool, 3), new IrBreakStatement()));

                if (random.Next(3) == 0)
                    loop.Add(If(CreateExpression(IrType.Bool, 2), Return(CreateExpression(returnType, 2))));

                condition = AddLoopInvariants(loop, condition, i);
                body.Add(new IrLoopStatement(condition, new IrBlock(loop.ToArray())));
                body.Add(Return(CreateExpression(returnType, 3)));
                break;
            }
            case 4:
                body.Add(If(CreateExpression(IrType.Bool, 4), Return(CreateExpression(returnType, 3))));
                body.Add(IfElse(CreateExpression(IrType.Bool, 4), Block(Return(CreateExpression(returnType, 3))), Block(Return(CreateExpression(returnType, 3)))));
                break;
            case 5:
            {
                IrExpression shared = CreateExpression(returnType, 3);
                body.Add(IfElse(CreateExpression(IrType.Bool, 4), Block(Return(shared)), Block(Return(random.Next(2) == 0 ? shared : CreateExpression(returnType, 3)))));
                break;
            }
            default:
                BuildDataflowBody(function, returnType, body);
                break;
        }

        function.Define(new IrBlock(body.ToArray()));
        return builder.Build();
    }

    // These generated prefix programs go through the same interpreter/replay and
    // once/twice symbolic verification as the random cases. Coverage is measured
    // from execution, so unreachable syntax cannot satisfy the requirements.
    internal IrProgram BuildCoverage(int index)
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        PureId = builder.ExternalFunction("pure", new IrFunctionSignature(IrType.U32, [IrType.U32]));
        TotalId = builder.ExternalFunction("total", new IrFunctionSignature(IrType.U32, [IrType.U32]));
        UnknownId = builder.ExternalFunction("unk", new IrFunctionSignature(IrType.U32, [IrType.U32]));
        IrFunctionBuilder function = builder.Function("Coverage", IrType.U32);
        FunctionId = function.Id;
        for (int i = 0; i < _parameterTypes.Length; i++)
            GetVariables(_parameterTypes[i]).Add(function.Parameter("p" + i, _parameterTypes[i]));

        IrVariableId value = function.Local("value", IrType.U32);
        IrVariableId counter = function.Local("counter", IrType.U32);
        IrExpression input = Read(new IrVariableId(0, IrType.U32));
        IrBlock body = index switch
        {
            -4 => Block(Assign(value, Add(Call(PureId, U32(0)), Call(TotalId, input))), Assign(counter, U32(0)),
                While(Less(Read(counter), U32(3)), Assign(counter, Add(Read(counter), U32(1))),
                    If(Equal(Read(counter), U32(1)), new IrContinueStatement()),
                    Assign(value, Add(Read(value), Call(UnknownId, input))), new IrBreakStatement()), Return(Read(value))),
            -3 => Block(Return(Call(PureId, U32(3)))),
            -2 => Block(Return(Call(TotalId, input))),
            _ => Block(Assign(value, Call(UnknownId, input)), Return(Call(UnknownId, input)))
        };

        function.Define(body);
        return builder.Build();
    }

    // Locals and parameters that are reassigned across statements, in branches and in loops, with values that often repeat earlier expressions.
    private void BuildDataflowBody(IrFunctionBuilder function, IrType returnType, List<IrStatement> body)
    {
        int locals = random.Next(2, 5);

        for (int i = 0; i < locals; i++)
        {
            IrType type = random.Next(5) == 0 ? IrType.Bool : _integerTypes[random.Next(_integerTypes.Length)];
            IrVariableId v = function.Local("v" + i, type);
            body.Add(Assign(v, CreateExpression(type, 2)));
            GetVariables(type).Add(v);
        }

        int loops = 0;
        Statements(function, returnType, body, 3, false, ref loops);
        body.Add(Return(CreateExpression(returnType, 3)));
    }

    private void Statements(IrFunctionBuilder function, IrType returnType, List<IrStatement> output, int depth, bool inLoop, ref int loops)
    {
        int count = random.Next(2, 6);

        for (int k = 0; k < count; k++)
        {
            switch (random.Next(depth > 0 ? 11 : 6))
            {
                case 0:
                case 1:
                case 2:
                {
                    IrVariableId v = GetRandomVariable();
                    output.Add(Assign(v, CreateExpression(v.Type, 3)));
                    break;
                }
                case 3:
                {
                    IrVariableId v = GetRandomVariable();
                    output.Add(Assign(v, CreateLiteral(v.Type)));
                    break;
                }
                case 4:
                {
                    IrVariableId v = GetRandomVariable();
                    List<IrVariableId> same = GetVariables(v.Type);
                    output.Add(Assign(v, Read(same[random.Next(same.Count)])));
                    break;
                }
                case 5:
                {
                    // An update that reads the variable it writes.
                    IrVariableId v = GetRandomVariable();
                    output.Add(Assign(v, v.Type == IrType.Bool ? Not(Read(v)) : Binary(_arithmetic[random.Next(_arithmetic.Length)], Read(v), CreateExpression(v.Type, 2))));
                    break;
                }
                case 6:
                case 7:
                {
                    List<IrStatement> yes = new List<IrStatement>();
                    Statements(function, returnType, yes, depth - 1, inLoop, ref loops);
                    List<IrStatement> no = new List<IrStatement>();
                    if (random.Next(2) == 0)
                        Statements(function, returnType, no, depth - 1, inLoop, ref loops);

                    output.Add(no.Count == 0 ? new IrIfStatement(CreateExpression(IrType.Bool, 3), new IrBlock(yes.ToArray())) : IfElse(CreateExpression(IrType.Bool, 3), new IrBlock(yes.ToArray()), new IrBlock(no.ToArray())));
                    break;
                }
                case 8:
                case 9:
                {
                    // The counter is assigned nowhere else and is incremented first in every iteration, so the loop stops within a few iterations.
                    IrVariableId counter = function.Local("i" + loops++, IrType.U32);
                    output.Add(Assign(counter, U32(0)));
                    List<IrStatement> loop = new List<IrStatement>();
                    loop.Add(Assign(counter, Add(Read(counter), U32(1))));
                    Statements(function, returnType, loop, depth - 1, true, ref loops);
                    IrExpression condition = random.Next(2) == 0 ? AndAlso(Less(Read(counter), U32(4)), CreateExpression(IrType.Bool, 2)) : Less(Read(counter), U32(3));
                    condition = AddLoopInvariants(loop, condition, counter);
                    output.Add(new IrLoopStatement(condition, new IrBlock(loop.ToArray())));
                    break;
                }
                default:
                    if (inLoop && random.Next(2) == 0)
                        output.Add(If(CreateExpression(IrType.Bool, 2), random.Next(2) == 0 ? new IrBreakStatement() : new IrContinueStatement()));
                    else
                        output.Add(If(CreateExpression(IrType.Bool, 2), Return(CreateExpression(returnType, 2))));

                    break;
            }
        }
    }

    // Adds statements and a condition guard that compute expressions over variables the loop never assigns, so that hoisting has candidates.
    // Guards come first in the condition, which keeps the loop bounded and makes zero-iteration loops common.
    private IrExpression AddLoopInvariants(List<IrStatement> loop, IrExpression condition, IrVariableId counter)
    {
        if (random.Next(100) >= 60)
            return condition;

        HashSet<int> assigned = new HashSet<int>();

        foreach (IrStatement statement in loop)
            Assigned(statement, assigned);

        int count = random.Next(1, 3);
        IrVariableId[] destinations = Enumerable.Range(0, count).Select(_ => GetRandomVariable()).Where(variable => variable != counter).ToArray();
        foreach (IrVariableId destination in destinations)
            assigned.Add(destination.Value);

        foreach (IrVariableId v in destinations)
        {
            // The counter is only assigned by the loop's own increment, which is what bounds the loop.
            if (v == counter)
                continue;

            IrExpression value = CreateInvariantExpression(v.Type, assigned, 3);
            if (v.Type != IrType.Bool && random.Next(2) == 0)
                value = Binary(_arithmetic[random.Next(_arithmetic.Length)], Read(v), value);

            loop.Insert(random.Next(loop.Count + 1), Assign(v, value));
        }

        if (random.Next(3) == 0)
            return AndAlso(CreateInvariantExpression(IrType.Bool, assigned, 3), condition);

        if (random.Next(4) == 0)
            return AndAlso(condition, CreateInvariantExpression(IrType.Bool, assigned, 2));

        return condition;
    }

    // Builds an expression from variables outside the assigned set, mixing total and trapping operations and calls.
    private IrExpression CreateInvariantExpression(IrType type, HashSet<int> assigned, int depth)
    {
        List<IrVariableId> free = new List<IrVariableId>();

        foreach (IrVariableId v in GetVariables(type))
        {
            if (!assigned.Contains(v.Value))
                free.Add(v);
        }

        if (depth <= 0 || random.Next(100) < 15)
            return free.Count > 0 && random.Next(100) < 85 ? Read(free[random.Next(free.Count)]) : CreateLiteral(type);

        if (type == IrType.Bool)
        {
            switch (random.Next(4))
            {
                case 0:
                    return new IrLogicalExpression(random.Next(2) == 0 ? LogicalOperation.AndAlso : LogicalOperation.OrElse, CreateInvariantExpression(type, assigned, depth - 1), CreateInvariantExpression(type, assigned, depth - 1));
                case 1:
                    return Not(CreateInvariantExpression(type, assigned, depth - 1));
                default:
                {
                    IrType integerType = _integerTypes[random.Next(_integerTypes.Length)];
                    return Binary(_comparisons[random.Next(_comparisons.Length)], CreateInvariantExpression(integerType, assigned, depth - 1), CreateInvariantExpression(integerType, assigned, depth - 1));
                }
            }
        }

        int choice = random.Next(100);
        if (choice < 10)
            return new IrConversionExpression(type, ConversionKind.Numeric, CreateInvariantExpression(_integerTypes[random.Next(_integerTypes.Length)], assigned, depth - 1));

        if (type == IrType.U32 && choice < 25)
            return Call(random.Next(4) switch { 0 => UnknownId, 1 => TotalId, _ => PureId }, CreateInvariantExpression(IrType.U32, assigned, depth - 1));

        if (type.IsUnsignedIntegral && choice < 40)
            return Binary(random.Next(2) == 0 ? BinaryOperation.ShiftLeft : BinaryOperation.ShiftRight, CreateInvariantExpression(type, assigned, depth - 1), random.Next(2) == 0 ? CreateInvariantExpression(IrType.I32, assigned, depth - 1) : I32(random.Next(0, type.BitWidth)));

        if (type.IsUnsignedIntegral && choice < 55)
            return Binary(random.Next(2) == 0 ? BinaryOperation.Divide : BinaryOperation.Modulo, CreateInvariantExpression(type, assigned, depth - 1), CreateInvariantExpression(type, assigned, depth - 1));

        return Binary(_arithmetic[random.Next(_arithmetic.Length)], CreateInvariantExpression(type, assigned, depth - 1), CreateInvariantExpression(type, assigned, depth - 1));
    }

    private IrVariableId GetRandomVariable()
    {
        List<IrVariableId> all = new List<IrVariableId>();

        foreach (List<IrVariableId> list in _variablesByType.Values)
            all.AddRange(list);

        return all[random.Next(all.Count)];
    }

    internal IrLiteral[] Inputs()
    {
        IrLiteral[] result = new IrLiteral[_parameterTypes.Length];

        for (int i = 0; i < result.Length; i++)
            result[i] = CreateLiteral(_parameterTypes[i]);

        return result;
    }

    private List<IrVariableId> GetVariables(IrType type)
    {
        if (_variablesByType.TryGetValue(type, out List<IrVariableId>? list))
            return list;

        return _variablesByType[type] = new List<IrVariableId>();
    }

    private List<IrExpression> GetExpressionPool(IrType type)
    {
        if (_expressionsByType.TryGetValue(type, out List<IrExpression>? list))
            return list;

        return _expressionsByType[type] = new List<IrExpression>();
    }

    private IrLiteral CreateLiteral(IrType type)
    {
        if (type == IrType.Bool)
            return Bool(random.Next(2) == 0);

        ulong mask = type.BitWidth == 64 ? ulong.MaxValue : (1UL << type.BitWidth) - 1;
        ulong v = random.Next(8) switch
        {
            0 => 0,
            1 => 1,
            2 => mask,
            3 => mask >> 1,
            4 => (mask >> 1) + 1,
            5 => (ulong)random.Next(0, 9),
            _ => RandomBits()
        };

        return IntegerBits(type, v & mask);
    }

    // Reuses an already generated node ~30% of the time so that equal subtrees (the same instance) occur in many places.
    private IrExpression CreateExpression(IrType type, int depth)
    {
        List<IrExpression> pool = GetExpressionPool(type);

        if (pool.Count > 0 && random.Next(100) < 30)
        {
            IrExpression reused = pool[random.Next(pool.Count)];

            // A commuted copy exercises commutative interning and constant canonicalization.
            if (random.Next(3) == 0 && reused is IrBinaryExpression binary && GetCommutedOperation(binary) is BinaryOperation swapped)
                return Binary(swapped, binary.Right, binary.Left);

            return reused;
        }

        IrExpression expression = CreateNewExpression(type, depth);
        pool.Add(expression);
        return expression;
    }

    private IrExpression CreateNewExpression(IrType type, int depth)
    {
        if (depth <= 0 || random.Next(100) < 12)
        {
            List<IrVariableId> variables = GetVariables(type);
            return variables.Count > 0 && random.Next(100) < 65 ? Read(variables[random.Next(variables.Count)]) : CreateLiteral(type);
        }

        if (type == IrType.Bool)
        {
            switch (random.Next(10))
            {
                case 0:
                case 1:
                case 2:
                    return new IrLogicalExpression(random.Next(2) == 0 ? LogicalOperation.AndAlso : LogicalOperation.OrElse, CreateExpression(type, depth - 1), CreateExpression(type, depth - 1));
                case 3:
                    return Binary(random.Next(2) == 0 ? BinaryOperation.Equal : BinaryOperation.NotEqual, CreateExpression(type, depth - 1), CreateExpression(type, depth - 1));
                case 4:
                    return Not(CreateExpression(type, depth - 1));
                case 5:
                case 6:
                {
                    // Compare a masked or reduced value against a small literal, which a range analysis can decide.
                    IrType integerType = _integerTypes[random.Next(_integerTypes.Length)];
                    return Binary(_comparisons[random.Next(_comparisons.Length)], CreateBoundedExpression(integerType, depth - 1), CreateSmallLiteral(integerType));
                }
                default:
                {
                    IrType integerType = _integerTypes[random.Next(_integerTypes.Length)];
                    return Binary(_comparisons[random.Next(_comparisons.Length)], CreateExpression(integerType, depth - 1), CreateExpression(integerType, depth - 1));
                }
            }
        }

        int choice = random.Next(100);
        if (choice >= 88)
            return CreateRangeExpression(type, depth);

        if (choice < 12)
            return new IrConversionExpression(type, ConversionKind.Numeric, CreateExpression(_integerTypes[random.Next(_integerTypes.Length)], depth - 1));

        if (type == IrType.U32 && choice < 24)
            return Call(random.Next(4) switch { 0 => UnknownId, 1 => TotalId, _ => PureId }, CreateExpression(IrType.U32, depth - 1));

        if (type.IsUnsignedIntegral && choice < 40)
        {
            // Unmasked and out-of-range counts trap; a zero operand exercises the 0 << n identity.
            IrExpression count = random.Next(5) switch
            {
                0 => And(CreateExpression(IrType.I32, depth - 1), I32(type.BitWidth - 1)),
                1 => CreateExpression(IrType.I32, depth - 1),
                2 => I32(random.Next(type.BitWidth, type.BitWidth + 4)),
                _ => I32(random.Next(0, type.BitWidth))
            };

            IrExpression value = random.Next(4) == 0 ? new IrConversionExpression(type, ConversionKind.Numeric, I32(0)) : CreateExpression(type, depth - 1);
            return Binary(random.Next(2) == 0 ? BinaryOperation.ShiftLeft : BinaryOperation.ShiftRight, value, count);
        }

        if (type.IsUnsignedIntegral && choice < 50)
            return Binary(random.Next(2) == 0 ? BinaryOperation.Divide : BinaryOperation.Modulo, CreateExpression(type, depth - 1), CreateExpression(type, depth - 1));

        return Binary(_arithmetic[random.Next(_arithmetic.Length)], CreateExpression(type, depth - 1), CreateExpression(type, depth - 1));
    }

    private ulong RandomBits()
    {
        Span<byte> bytes = stackalloc byte[8];
        random.NextBytes(bytes);
        return BinaryPrimitives.ReadUInt64LittleEndian(bytes);
    }

    private IrLiteral CreateSmallLiteral(IrType type) => IntegerBits(type, (ulong)random.Next(0, 10) & Mask(type));

    // A value with a narrow range: masked below the type's sign bit, or reduced by a small literal for unsigned types.
    private IrExpression CreateBoundedExpression(IrType type, int depth)
    {
        if (type.IsUnsignedIntegral && random.Next(3) == 0)
            return Binary(BinaryOperation.Modulo, CreateExpression(type, depth), IntegerBits(type, (ulong)random.Next(0, 40) & Mask(type)));

        int bits = random.Next(0, Math.Min(type.BitWidth, 12) + 1);
        ulong mask = ((1UL << bits) - 1) & (type.IsSignedIntegral ? Mask(type) >> 1 : Mask(type));
        return And(CreateExpression(type, depth), IntegerBits(type, mask));
    }

    // Expressions whose ranges are interesting: masked values, remainders by literals, small additions on signed types, bounded shift counts and divisors.
    private IrExpression CreateRangeExpression(IrType type, int depth)
    {
        switch (random.Next(6))
        {
            case 0:
                return CreateBoundedExpression(type, depth - 1);
            case 1:
                return Binary(_arithmetic[random.Next(3)], CreateBoundedExpression(type, depth - 1), random.Next(2) == 0 ? CreateSmallLiteral(type) : CreateBoundedExpression(type, depth - 1));
            case 2 when type.IsUnsignedIntegral:
            {
                IrExpression count = Convert(IrType.I32, Binary(BinaryOperation.Modulo, CreateExpression(IrType.U32, depth - 1), U32((uint)random.Next(1, 40))));
                return Binary(random.Next(2) == 0 ? BinaryOperation.ShiftLeft : BinaryOperation.ShiftRight, random.Next(3) == 0 ? IntegerBits(type, 0) : CreateExpression(type, depth - 1), count);
            }
            case 3 when type.IsUnsignedIntegral:
            {
                // Divisors that are a literal, or a masked value plus a small literal and so sometimes never zero.
                IrExpression divisor = random.Next(2) == 0 ? IntegerBits(type, (ulong)random.Next(0, 6)) : Binary(BinaryOperation.Add, CreateBoundedExpression(type, depth - 1), CreateSmallLiteral(type));
                return Binary(random.Next(2) == 0 ? BinaryOperation.Divide : BinaryOperation.Modulo, CreateExpression(type, depth - 1), divisor);
            }
            case 4:
                return Binary(random.Next(2) == 0 ? BinaryOperation.Or : BinaryOperation.ExclusiveOr, CreateBoundedExpression(type, depth - 1), CreateBoundedExpression(type, depth - 1));
            default:
                return new IrConversionExpression(type, ConversionKind.Numeric, CreateBoundedExpression(_integerTypes[random.Next(_integerTypes.Length)], depth - 1));
        }
    }

    private static void Assigned(IrStatement statement, HashSet<int> result)
    {
        switch (statement)
        {
            case IrAssignmentStatement assignment:
                result.Add(assignment.VariableId.Value);
                break;
            case IrIfStatement branch:
                foreach (IrStatement inner in branch.IfTrue.Statements)
                    Assigned(inner, result);

                if (branch.IfFalse != null)
                {
                    foreach (IrStatement inner in branch.IfFalse.Statements)
                        Assigned(inner, result);
                }

                break;
            case IrLoopStatement inner:
                foreach (IrStatement nested in inner.Body.Statements)
                    Assigned(nested, result);

                break;
        }
    }

    private static BinaryOperation? GetCommutedOperation(IrBinaryExpression binary) => binary.Operation switch
    {
        BinaryOperation.Add or BinaryOperation.Multiply or BinaryOperation.And or BinaryOperation.Or or BinaryOperation.ExclusiveOr
            or BinaryOperation.Equal or BinaryOperation.NotEqual => binary.Operation,
        BinaryOperation.LessThan => BinaryOperation.GreaterThan,
        BinaryOperation.LessThanOrEqual => BinaryOperation.GreaterThanOrEqual,
        BinaryOperation.GreaterThan => BinaryOperation.LessThan,
        BinaryOperation.GreaterThanOrEqual => BinaryOperation.LessThanOrEqual,
        _ => null
    };

    private static ulong Mask(IrType type) => type.BitWidth == 64 ? ulong.MaxValue : (1UL << type.BitWidth) - 1;
}