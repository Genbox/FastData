using System.Globalization;
using System.Numerics;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

// Z3 AST wrappers share the short-lived native context; disposing that context releases the arena.
#pragma warning disable IDISP001, IDISP003, IDISP004, IDISP015

// Independent executable model: do not use IrOperations, optimizer reductions, or inferred ranges here.
internal sealed class IrSmtEncoder(Context context, Func<IrVariableId, Expr>? readVariable = null, Func<IrFunctionId, IReadOnlyList<Expr>, BoolExpr, IrSmtEncoder.Value>? invoke = null, IrSmtAggregateModel? aggregates = null, IrProgram? program = null)
{
    private readonly Dictionary<IrExpression, bool> _calls = new Dictionary<IrExpression, bool>(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<IrExpression, Value> _values = new Dictionary<IrExpression, Value>(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<IrVariableId, Expr> _variables = new Dictionary<IrVariableId, Expr>();
    internal List<BoolExpr> Assumptions { get; } = new List<BoolExpr>();
    internal IrSmtAggregateModel Aggregates { get; } = aggregates ?? new IrSmtAggregateModel(context, program: program);

    internal Value Encode(IrExpression expression, BoolExpr? path = null)
    {
        path ??= context.MkTrue();
        bool cacheable = invoke == null || !ContainsCall(expression);
        if (cacheable && _values.TryGetValue(expression, out Value cached))
            return cached;

        Value value = expression switch
        {
            IrVariableExpression variable when SupportedType(variable.Type, program) => Variable(variable),
            IrBoolLiteral literal => new Value(context.MkBool(literal.Value), context.MkInt(0)),
            IrCharLiteral literal => new Value(Bits(literal.Value, Width(literal.Type)), context.MkInt(0)),
            IrF32Literal literal => new Value(Bits(literal.Bits, 32), context.MkInt(0)),
            IrF64Literal literal => new Value(Bits(literal.Bits, 64), context.MkInt(0)),
            IrLiteral literal when literal.Type.IsIntegral => new Value(IntegerLiteral(literal), context.MkInt(0)),
            IrLiteral literal when literal.Type.AcceptsNull => new Value(Aggregates.Literal(literal, value => Encode(value)), context.MkInt(0)),
            IrDataExpression data when program != null => Encode(program.Resolve(data.DataId).Value),
            IrIndexExpression index => Index(index, path),
            IrFieldExpression field => Field(field, path),
            IrBinaryExpression binary => Binary(binary, path),
            IrLogicalExpression logical => Logical(logical, path),
            IrFunctionCallExpression call when invoke != null => Call(call, path),
            IrConversionExpression conversion when SupportsConversion(conversion) => Convert(conversion, path),
            _ => throw new NotSupportedException($"SMT verification does not support {expression.GetType().Name} ({expression.Type}).")
        };

        if (cacheable)
            _values.Add(expression, value);

        return value;
    }

    private bool ContainsCall(IrExpression expression)
    {
        if (_calls.TryGetValue(expression, out bool cached))
            return cached;

        bool result = expression switch
        {
            IrFunctionCallExpression => true,
            IrBinaryExpression binary => ContainsCall(binary.Left) || ContainsCall(binary.Right),
            IrLogicalExpression logical => ContainsCall(logical.Left) || ContainsCall(logical.Right),
            IrConversionExpression conversion => ContainsCall(conversion.Operand),
            IrIndexExpression index => ContainsCall(index.Collection) || ContainsCall(index.Index),
            IrFieldExpression field => ContainsCall(field.Receiver),
            _ => false
        };

        _calls.Add(expression, result);
        return result;
    }

    internal BoolExpr Succeeds(Value value) => context.MkEq(value.Trap, context.MkInt(0));

    internal static bool Supports(IrExpression expression, IrProgram? program = null) => expression switch
    {
        IrRecordLiteral record => record.Fields.All(field => Supports(field, program)),
        IrArrayLiteralBase array => SupportedType(array.Type, program)
                                    && Enumerable.Range(0, array.Count).All(index => Supports(array.ElementAt(index), program)),
        IrVariableExpression or IrLiteral => SupportedType(expression.Type, program),
        IrDataExpression data => program != null && Supports(program.Resolve(data.DataId).Value, program),
        IrIndexExpression index => Supports(index.Collection, program) && Supports(index.Index, program),
        IrFieldExpression field => Supports(field.Receiver, program),
        IrBinaryExpression binary => Supports(binary.Left, program) && Supports(binary.Right, program),
        IrLogicalExpression logical => Supports(logical.Left, program) && Supports(logical.Right, program),
        IrConversionExpression conversion => SupportsConversion(conversion) && Supports(conversion.Operand, program),
        _ => false
    };

    internal static bool SupportedType(IrType type, IrProgram? program = null)
    {
        HashSet<IrRecordId> visiting = new HashSet<IrRecordId>();

        bool Supported(IrType current)
        {
            if (current.Kind == IrTypeKind.Array)
                return Supported(current.ElementType!);

            if (current.Kind == IrTypeKind.Record)
            {
                IrRecordId id = current.RecordId!.Value;
                if (program == null || !visiting.Add(id))
                    return false;

                bool result = program.Resolve(id).Fields.All(field => Supported(field.Type));
                visiting.Remove(id);
                return result;
            }

            return current == IrType.Bool || current.IsIntegral || current.IsFloatingPoint || current.Kind == IrTypeKind.Char || current == IrType.String;
        }

        return Supported(type);
    }

    internal static bool SupportsConversion(IrConversionExpression conversion) => conversion.Conversion switch
    {
        ConversionKind.Numeric => SupportedType(conversion.Type) && SupportedType(conversion.Operand.Type)
                                                                 && !conversion.Type.IsFloatingPoint && !conversion.Operand.Type.IsFloatingPoint,
        ConversionKind.BitCast => conversion.Type.BitWidth == conversion.Operand.Type.BitWidth
                                  && ((conversion.Type.IsFloatingPoint && conversion.Operand.Type.IsIntegral)
                                      || (conversion.Type.IsIntegral && conversion.Operand.Type.IsFloatingPoint)),
        _ => false
    };

    private static int Width(IrType type) => type.CharacterKind switch
    {
        IrCharacterKind.Ascii => 8,
        IrCharacterKind.Utf16CodeUnit => 16,
        _ => type.BitWidth
    };

    private Value Variable(IrVariableExpression variable)
    {
        if (readVariable != null)
            return new Value(readVariable(variable.VariableId), context.MkInt(0));

        if (!_variables.TryGetValue(variable.VariableId, out Expr? result))
        {
            string name = $"v{variable.VariableId.Value}:{variable.Type}";
            result = context.MkConst(name, Aggregates.Sort(variable.Type));
            _variables.Add(variable.VariableId, result);
            BoolExpr valid = (BoolExpr)Aggregates.WellFormed(variable.Type, result).Simplify();
            if (!valid.IsTrue)
                Assumptions.Add(valid);
        }

        return new Value(result, context.MkInt(0));
    }

    private BitVecExpr IntegerLiteral(IrLiteral literal)
    {
        BigInteger value = literal switch
        {
            IrI8Literal x => x.Value,
            IrU8Literal x => x.Value,
            IrI16Literal x => x.Value,
            IrU16Literal x => x.Value,
            IrI32Literal x => x.Value,
            IrU32Literal x => x.Value,
            IrI64Literal x => x.Value,
            IrU64Literal x => x.Value,
            _ => throw new NotSupportedException($"Unsupported integer literal {literal.GetType().Name}.")
        };

        return Bits(value, literal.Type.BitWidth);
    }

    internal BitVecExpr Bits(BigInteger value, int width)
    {
        BigInteger modulus = BigInteger.One << width;
        BigInteger bits = ((value % modulus) + modulus) % modulus;
        return context.MkBV(bits.ToString(CultureInfo.InvariantCulture), (uint)width);
    }

    private Value Convert(IrConversionExpression conversion, BoolExpr path)
    {
        Value operand = Encode(conversion.Operand, path);

        // Floating-point values stay as raw bit-vectors throughout storage, returns and
        // casts. Never round-trip them through an FP sort: SMT FP values merge NaN payloads.
        if (conversion.Conversion == ConversionKind.BitCast)
            return operand;

        BitVecExpr source = (BitVecExpr)operand.Result;
        int width = Width(conversion.Type);
        BitVecExpr result = Resize(source, width, conversion.Operand.Type.IsSignedIntegral);
        IntExpr trap = conversion.Type.CharacterKind == IrCharacterKind.Ascii
            ? (IntExpr)context.MkITE(context.MkBVULE(result, Bits(127, width)), context.MkInt(0), context.MkInt(1))
            : context.MkInt(0);

        return new Value(result, FirstTrap(operand.Trap, trap));
    }

    private BitVecExpr Resize(BitVecExpr value, int width, bool signed)
    {
        int sourceWidth = (int)value.SortSize;
        if (width == sourceWidth)
            return value;

        if (width < sourceWidth)
            return context.MkExtract((uint)(width - 1), 0, value);

        return signed ? context.MkSignExt((uint)(width - sourceWidth), value) : context.MkZeroExt((uint)(width - sourceWidth), value);
    }

    private Value Logical(IrLogicalExpression logical, BoolExpr path)
    {
        Value left = Encode(logical.Left, path);
        BoolExpr a = (BoolExpr)left.Result;
        bool and = logical.Operation == LogicalOperation.AndAlso;
        Value right = Encode(logical.Right, context.MkAnd(path, Succeeds(left), and ? a : context.MkNot(a)));
        BoolExpr b = (BoolExpr)right.Result;
        IntExpr selected = (IntExpr)context.MkITE(and ? a : context.MkNot(a), right.Trap, context.MkInt(0));
        return new Value(and ? context.MkAnd(a, b) : context.MkOr(a, b), FirstTrap(left.Trap, selected));
    }

    private Value Call(IrFunctionCallExpression call, BoolExpr path)
    {
        Expr[] arguments = new Expr[call.Arguments.Count];
        IntExpr trap = context.MkInt(0);

        for (int i = 0; i < arguments.Length; i++)
        {
            Value argument = Encode(call.Arguments[i], path);
            arguments[i] = argument.Result;
            trap = FirstTrap(trap, argument.Trap);
            path = context.MkAnd(path, Succeeds(argument));
        }

        Value result = invoke!(call.FunctionId, arguments, path);
        return new Value(result.Result, FirstTrap(trap, result.Trap));
    }

    private Value Index(IrIndexExpression index, BoolExpr path)
    {
        Value collection = Encode(index.Collection, path);
        Value position = Encode(index.Index, context.MkAnd(path, Succeeds(collection)));
        SeqExpr sequence = (SeqExpr)Aggregates.Field(index.Collection.Type, collection.Result, 0);
        IntExpr offset = context.MkBV2Int((BitVecExpr)position.Result, true);
        BoolExpr valid = context.MkAnd(context.MkNot(Aggregates.IsNull(index.Collection.Type, collection.Result)),
            context.MkGe(offset, context.MkInt(0)), context.MkLt(offset, context.MkLength(sequence)));

        IntExpr ownTrap = (IntExpr)context.MkITE(valid, context.MkInt(0), context.MkInt(1));
        return new Value(context.MkNth(sequence, offset), FirstTrap(collection.Trap, FirstTrap(position.Trap, ownTrap)));
    }

    private Value Field(IrFieldExpression field, BoolExpr path)
    {
        Value receiver = Encode(field.Receiver, path);
        IntExpr ownTrap = (IntExpr)context.MkITE(Aggregates.IsNull(field.Receiver.Type, receiver.Result), context.MkInt(1), context.MkInt(0));
        return new Value(Aggregates.Field(field.Receiver.Type, receiver.Result, field.FieldId.Value), FirstTrap(receiver.Trap, ownTrap));
    }

    private Value Binary(IrBinaryExpression binary, BoolExpr path)
    {
        Value left = Encode(binary.Left, path);
        Value right = Encode(binary.Right, context.MkAnd(path, Succeeds(left)));
        Expr result;
        IntExpr ownTrap = context.MkInt(0);
        BinaryOperation operation = binary.Operation;

        if (binary.Left.Type == IrType.String)
        {
            result = StringComparison(operation, left.Result, right.Result);
            if (operation is not (BinaryOperation.Equal or BinaryOperation.NotEqual))
                ownTrap = (IntExpr)context.MkITE(context.MkOr(Aggregates.IsNull(IrType.String, left.Result), Aggregates.IsNull(IrType.String, right.Result)), context.MkInt(1), context.MkInt(0));
        }
        else if (binary.Left.Type.IsFloatingPoint)
            result = FloatingComparison(operation, (BitVecExpr)left.Result, (BitVecExpr)right.Result, binary.Left.Type);
        else if (operation is BinaryOperation.Equal or BinaryOperation.NotEqual)
        {
            BoolExpr equal = context.MkEq(left.Result, right.Result);
            result = operation == BinaryOperation.Equal ? equal : context.MkNot(equal);
        }
        else
        {
            BitVecExpr a = (BitVecExpr)left.Result;
            BitVecExpr b = (BitVecExpr)right.Result;
            bool signed = binary.Left.Type.IsSignedIntegral;
            int width = Width(binary.Left.Type);

            result = operation switch
            {
                BinaryOperation.Add => context.MkBVAdd(a, b),
                BinaryOperation.Subtract => context.MkBVSub(a, b),
                BinaryOperation.Multiply => context.MkBVMul(a, b),
                BinaryOperation.Divide => context.MkBVUDiv(a, b),
                BinaryOperation.Modulo => context.MkBVURem(a, b),
                BinaryOperation.And => context.MkBVAND(a, b),
                BinaryOperation.Or => context.MkBVOR(a, b),
                BinaryOperation.ExclusiveOr => context.MkBVXOR(a, b),
                BinaryOperation.ShiftLeft => context.MkBVSHL(a, Resize(b, width, false)),
                BinaryOperation.ShiftRight => context.MkBVLSHR(a, Resize(b, width, false)),
                BinaryOperation.LessThan => signed ? context.MkBVSLT(a, b) : context.MkBVULT(a, b),
                BinaryOperation.LessThanOrEqual => signed ? context.MkBVSLE(a, b) : context.MkBVULE(a, b),
                BinaryOperation.GreaterThan => signed ? context.MkBVSGT(a, b) : context.MkBVUGT(a, b),
                BinaryOperation.GreaterThanOrEqual => signed ? context.MkBVSGE(a, b) : context.MkBVUGE(a, b),
                _ => throw new NotSupportedException($"SMT verification does not support {operation}.")
            };

            BoolExpr valid = context.MkTrue();
            int trapCode = 1;

            if (signed && operation is BinaryOperation.Add or BinaryOperation.Subtract or BinaryOperation.Multiply)
            {
                // A double-width calculation is exact for all three operations. Truncating and
                // sign-extending it must recover the exact result, otherwise the IR traps.
                BitVecExpr wideA = context.MkSignExt((uint)width, a);
                BitVecExpr wideB = context.MkSignExt((uint)width, b);
                BitVecExpr exact = operation switch
                {
                    BinaryOperation.Add => context.MkBVAdd(wideA, wideB),
                    BinaryOperation.Subtract => context.MkBVSub(wideA, wideB),
                    _ => context.MkBVMul(wideA, wideB)
                };

                valid = context.MkEq(exact, context.MkSignExt((uint)width, (BitVecExpr)result));
            }
            else if (operation is BinaryOperation.Divide or BinaryOperation.Modulo)
            {
                valid = context.MkNot(context.MkEq(b, Bits(0, width)));
                trapCode = 2;
            }
            else if (operation is BinaryOperation.ShiftLeft or BinaryOperation.ShiftRight)
            {
                // Check the original I32 count before resizing it to the shifted operand's width.
                valid = context.MkAnd(context.MkBVSGE(b, Bits(0, 32)), context.MkBVSLT(b, Bits(width, 32)));
            }

            ownTrap = (IntExpr)context.MkITE(valid, context.MkInt(0), context.MkInt(trapCode));
        }

        return new Value(result, FirstTrap(left.Trap, FirstTrap(right.Trap, ownTrap)));
    }

    private IntExpr FirstTrap(IntExpr first, IntExpr next) => (IntExpr)context.MkITE(context.MkEq(first, context.MkInt(0)), next, first);

    private BoolExpr StringComparison(BinaryOperation operation, Expr left, Expr right)
    {
        if (operation is BinaryOperation.Equal or BinaryOperation.NotEqual)
            return operation == BinaryOperation.Equal ? context.MkEq(left, right) : context.MkNot(context.MkEq(left, right));

        SeqExpr a = (SeqExpr)Aggregates.Field(IrType.String, left, 0);
        SeqExpr b = (SeqExpr)Aggregates.Field(IrType.String, right, 0);
        return operation switch
        {
            BinaryOperation.LessThan => context.MkStringLt(a, b),
            BinaryOperation.LessThanOrEqual => context.MkStringLe(a, b),
            BinaryOperation.GreaterThan => context.MkStringLt(b, a),
            BinaryOperation.GreaterThanOrEqual => context.MkStringLe(b, a),
            _ => throw new NotSupportedException($"SMT string verification does not support {operation}.")
        };
    }

    private BoolExpr FloatingComparison(BinaryOperation operation, BitVecExpr left, BitVecExpr right, IrType type)
    {
        FPSort sort = type == IrType.F32 ? context.MkFPSort32() : context.MkFPSort64();
        FPExpr a = context.MkFPToFP(left, sort);
        FPExpr b = context.MkFPToFP(right, sort);

        // Use IEEE equality, not SMT term equality or raw-bit equality: NaNs are unequal
        // to everything, and +0 and -0 compare equal. Only NotEqual is true for NaN operands.
        return operation switch
        {
            BinaryOperation.Equal => context.MkFPEq(a, b),
            BinaryOperation.NotEqual => context.MkNot(context.MkFPEq(a, b)),
            BinaryOperation.LessThan => context.MkFPLt(a, b),
            BinaryOperation.LessThanOrEqual => context.MkFPLEq(a, b),
            BinaryOperation.GreaterThan => context.MkFPGt(a, b),
            BinaryOperation.GreaterThanOrEqual => context.MkFPGEq(a, b),
            _ => throw new NotSupportedException($"SMT floating-point verification does not support {operation}.")
        };
    }

    // Trap codes describe interpreter exception classes, not diagnostic messages: 0 = success,
    // 1 = IrExecutionException, 2 = DivideByZeroException. In bounded function checks only,
    // 3 marks a loop cutoff, 4 external nontermination, and >= 5 other external exception
    // classes. Cutoffs are not IR exceptions. Eager operands use interpreter order.
    internal readonly record struct Value(Expr Result, IntExpr Trap);
}