using Genbox.FastData.Generator.Building;
using Genbox.FastData.Generator.Operations;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Interop;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Validation;
using static Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Generator.Harness.Features;

/// <summary>The feature programs that together exercise every IR construct. <see cref="FeatureCoverage" /> enforces that.</summary>
internal static class FeaturePrograms
{
    private const string MixedText = "Aé\U0001F600z";
    private static readonly IrType[] Integral = [IrType.I8, IrType.U8, IrType.I16, IrType.U16, IrType.I32, IrType.U32, IrType.I64, IrType.U64];
    private static readonly IrType Ascii = IrType.Char(IrCharacterKind.Ascii);
    private static readonly IrType Utf16 = IrType.Char(IrCharacterKind.Utf16CodeUnit);

    public static FeatureProgram[] All { get; } =
    [
        new FeatureProgram("Literals", Literals),
        new FeatureProgram("Arithmetic", Arithmetic),
        new FeatureProgram("Comparisons", Comparisons),
        new FeatureProgram("Logic", Logic),
        new FeatureProgram("Conversions", Conversions),
        new FeatureProgram("ControlFlow", ControlFlow),
        new FeatureProgram("Data", Data),
        new FeatureProgram("Calls", Calls),
        new FeatureProgram("Builtins", Builtins)
    ];

    public static FeatureProgram Get(string name) => All.FirstOrDefault(program => program.Name == name) ?? throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown feature program.");

    private static void Literals(FastDataProgramBuilder builder, FeatureCalls calls)
    {
        IrLiteral[] values =
        [
            Bool(true), Bool(false),
            new IrCharLiteral(IrCharacterKind.Ascii, 'A'), new IrCharLiteral(IrCharacterKind.Ascii, '\\'), new IrCharLiteral(IrCharacterKind.Ascii, '\''),
            new IrCharLiteral(IrCharacterKind.Utf16CodeUnit, '"'), new IrCharLiteral(IrCharacterKind.Utf16CodeUnit, 0xE000),
            new IrI8Literal(sbyte.MinValue), new IrI8Literal(sbyte.MaxValue), new IrU8Literal(byte.MaxValue),
            new IrI16Literal(short.MinValue), new IrI16Literal(short.MaxValue), new IrU16Literal(ushort.MaxValue),
            I32(int.MinValue), I32(int.MaxValue), U32(uint.MaxValue),
            I64(long.MinValue), I64(long.MaxValue), U64(ulong.MaxValue),
            new IrF32Literal(0), new IrF32Literal(0x8000_0000), new IrF32Literal(0x7FC0_0042), new IrF32Literal(0x7F80_0000), new IrF32Literal(0xFF80_0000),
            new IrF32Literal(1), new IrF32Literal(0x7F7F_FFFF), IrF32Literal.FromValue(1.5f),
            new IrF64Literal(0), new IrF64Literal(0x8000_0000_0000_0000), new IrF64Literal(0x7FF8_0000_0000_0042), new IrF64Literal(0x7FF0_0000_0000_0000),
            new IrF64Literal(0xFFF0_0000_0000_0000), new IrF64Literal(1), new IrF64Literal(0x7FEF_FFFF_FFFF_FFFF), IrF64Literal.FromValue(0.1),
            new IrStringLiteral(""), new IrStringLiteral("plain"), new IrStringLiteral("quote\"key"), new IrStringLiteral("back\\slash"),
            new IrStringLiteral("line\nfeed\ttab\rreturn"), new IrStringLiteral("nul\0byte"), new IrStringLiteral("\U0001F600"), new IrStringLiteral(""),
            new IrStringLiteral("{braces} $dollar #hash %d")
        ];

        for (int i = 0; i < values.Length; i++)
        {
            IrLiteral value = values[i];
            calls.Add(Function(builder, $"Literal{i}_{value.Type.Kind}", value.Type, [], _ => value));
        }
    }

    // Every operation is tried against every integral type; the IR's own validation selects the valid combinations.
    private static void Arithmetic(FastDataProgramBuilder builder, FeatureCalls calls)
    {
        BinaryOperation[] operations =
        [
            BinaryOperation.Add, BinaryOperation.Subtract, BinaryOperation.Multiply, BinaryOperation.Divide, BinaryOperation.Modulo,
            BinaryOperation.And, BinaryOperation.Or, BinaryOperation.ExclusiveOr, BinaryOperation.ShiftLeft, BinaryOperation.ShiftRight
        ];

        foreach (IrType type in Integral)
        {
            IrLiteral[] samples = IntegerSamples(type);

            foreach (BinaryOperation operation in operations)
            {
                bool shift = operation is BinaryOperation.ShiftLeft or BinaryOperation.ShiftRight;
                IrType right = shift ? IrType.I32 : type;

                if (!IsValid(operation, type, right))
                    continue;

                IrFunctionId function = Function(builder, $"{operation}_{type.Kind}", type, [type, right], x => Binary(operation, x[0], x[1]));

                if (shift)
                {
                    foreach (int count in new[] { 0, 1, type.BitWidth - 1 })
                        calls.Add(function, samples[5], I32(count));
                }
                else
                {
                    // Wrapping, all-ones, and a mixed bit pattern; signed overflow is rejected by the interpreter and dropped.
                    calls.Add(function, samples[2], samples[1]);
                    calls.Add(function, samples[4], samples[2]);
                    calls.Add(function, samples[5], samples[1]);
                }
            }
        }
    }

    private static void Comparisons(FastDataProgramBuilder builder, FeatureCalls calls)
    {
        BinaryOperation[] operations =
        [
            BinaryOperation.Equal, BinaryOperation.NotEqual, BinaryOperation.LessThan, BinaryOperation.LessThanOrEqual,
            BinaryOperation.GreaterThan, BinaryOperation.GreaterThanOrEqual
        ];

        List<(IrType Type, (IrLiteral, IrLiteral)[] Pairs)> cases = new List<(IrType, (IrLiteral, IrLiteral)[])>();

        foreach (IrType type in Integral)
        {
            IrLiteral[] samples = IntegerSamples(type);

            // All-ones against one is negative for signed types and the maximum for unsigned types.
            cases.Add((type, [(samples[0], samples[1]), (samples[1], samples[0]), (samples[0], samples[0]), (samples[2], samples[0])]));
        }

        cases.Add((IrType.F32, [
            (IrF32Literal.FromValue(1.5f), IrF32Literal.FromValue(2.5f)), (IrF32Literal.FromValue(2.5f), IrF32Literal.FromValue(1.5f)),
            (IrF32Literal.FromValue(1.5f), IrF32Literal.FromValue(1.5f)), (new IrF32Literal(0x7FC0_0000), new IrF32Literal(0x7FC0_0000)),
            (new IrF32Literal(0x8000_0000), new IrF32Literal(0))
        ]));

        cases.Add((IrType.F64, [
            (IrF64Literal.FromValue(1.5), IrF64Literal.FromValue(2.5)), (IrF64Literal.FromValue(2.5), IrF64Literal.FromValue(1.5)),
            (IrF64Literal.FromValue(1.5), IrF64Literal.FromValue(1.5)), (new IrF64Literal(0x7FF8_0000_0000_0000), new IrF64Literal(0x7FF8_0000_0000_0000)),
            (new IrF64Literal(0x8000_0000_0000_0000), new IrF64Literal(0))
        ]));

        cases.Add((Ascii, [
            (new IrCharLiteral(IrCharacterKind.Ascii, 'a'), new IrCharLiteral(IrCharacterKind.Ascii, 'b')),
            (new IrCharLiteral(IrCharacterKind.Ascii, 'b'), new IrCharLiteral(IrCharacterKind.Ascii, 'a')),
            (new IrCharLiteral(IrCharacterKind.Ascii, 'a'), new IrCharLiteral(IrCharacterKind.Ascii, 'a'))
        ]));

        cases.Add((Utf16, [
            (new IrCharLiteral(IrCharacterKind.Utf16CodeUnit, 'a'), new IrCharLiteral(IrCharacterKind.Utf16CodeUnit, 0xE000)),
            (new IrCharLiteral(IrCharacterKind.Utf16CodeUnit, 0xE000), new IrCharLiteral(IrCharacterKind.Utf16CodeUnit, 'a')),
            (new IrCharLiteral(IrCharacterKind.Utf16CodeUnit, 'a'), new IrCharLiteral(IrCharacterKind.Utf16CodeUnit, 'a'))
        ]));

        // Ordinal order differs by encoding for a private-use unit against a surrogate pair.
        cases.Add((IrType.String, [
            (new IrStringLiteral("apple"), new IrStringLiteral("banana")), (new IrStringLiteral("banana"), new IrStringLiteral("apple")),
            (new IrStringLiteral("same"), new IrStringLiteral("same")), (new IrStringLiteral(""), new IrStringLiteral("\U0001F600")),
            (new IrStringLiteral(""), new IrStringLiteral("a"))
        ]));

        cases.Add((IrType.Bool, [(Bool(true), Bool(false)), (Bool(true), Bool(true))]));

        foreach ((IrType type, (IrLiteral Left, IrLiteral Right)[] pairs) in cases)
        {
            foreach (BinaryOperation operation in operations)
            {
                if (!IsValid(operation, type, type))
                    continue;

                IrFunctionId function = Function(builder, $"{operation}_{Name(type)}", IrType.Bool, [type, type], x => Binary(operation, x[0], x[1]));

                foreach ((IrLiteral left, IrLiteral right) in pairs)
                    calls.Add(function, left, right);
            }
        }
    }

    private static void Logic(FastDataProgramBuilder builder, FeatureCalls calls)
    {
        IrFunctionId and = Function(builder, "AndAlso", IrType.Bool, [IrType.Bool, IrType.Bool], x => AndAlso(x[0], x[1]));
        IrFunctionId or = Function(builder, "OrElse", IrType.Bool, [IrType.Bool, IrType.Bool], x => OrElse(x[0], x[1]));
        IrFunctionId not = Function(builder, "Not", IrType.Bool, [IrType.Bool], x => Not(x[0]));
        IrFunctionId complement = Function(builder, "Complement", IrType.U32, [IrType.U32], x => Complement(x[0]));

        foreach (bool left in new[] { false, true })
        {
            foreach (bool right in new[] { false, true })
            {
                calls.Add(and, Bool(left), Bool(right));
                calls.Add(or, Bool(left), Bool(right));
            }

            calls.Add(not, Bool(left));
        }

        calls.Add(complement, U32(0x0F0F_0F0F));
    }

    private static void Conversions(FastDataProgramBuilder builder, FeatureCalls calls)
    {
        // Widening sign- or zero-extends and narrowing truncates, so the high bit and all-ones samples show both.
        foreach (IrType source in Integral)
        {
            IrLiteral[] samples = IntegerSamples(source);

            foreach (IrType target in Integral)
            {
                if (source == target)
                    continue;

                IrFunctionId function = Function(builder, $"Convert_{source.Kind}_{target.Kind}", target, [source], x => new IrConversionExpression(target, ConversionKind.Numeric, x[0]));
                calls.Add(function, samples[3]);
                calls.Add(function, samples[5]);
            }
        }

        (IrType Floating, IrType Integer, IrLiteral[] Samples)[] casts =
        [
            (IrType.F32, IrType.U32, [new IrF32Literal(0x7FC0_0042), new IrF32Literal(0x8000_0000), IrF32Literal.FromValue(1.5f)]),
            (IrType.F32, IrType.I32, [new IrF32Literal(0xFF80_0000), IrF32Literal.FromValue(-2.25f)]),
            (IrType.F64, IrType.U64, [new IrF64Literal(0x7FF8_0000_0000_0042), new IrF64Literal(0x8000_0000_0000_0000), IrF64Literal.FromValue(1.5)]),
            (IrType.F64, IrType.I64, [new IrF64Literal(0xFFF0_0000_0000_0000), IrF64Literal.FromValue(-2.25)])
        ];

        foreach ((IrType floating, IrType integer, IrLiteral[] samples) in casts)
        {
            IrFunctionId toBits = Function(builder, $"BitCast_{floating.Kind}_{integer.Kind}", integer, [floating], x => new IrConversionExpression(integer, ConversionKind.BitCast, x[0]));
            IrFunctionId fromBits = Function(builder, $"BitCast_{integer.Kind}_{floating.Kind}", floating, [integer], x => new IrConversionExpression(floating, ConversionKind.BitCast, x[0]));

            foreach (IrLiteral sample in samples)
            {
                calls.Add(toBits, sample);
                calls.Add(fromBits, IntegerBits(integer, sample is IrF32Literal single ? single.Bits : ((IrF64Literal)sample).Bits));
            }
        }

        foreach ((IrType character, IrType unit, uint value) in new[] { (Ascii, IrType.U8, 0x7Fu), (Utf16, IrType.U16, 0xE000u) })
        {
            IrCharacterKind kind = character.CharacterKind!.Value;
            IrFunctionId toUnit = Function(builder, $"Convert_{Name(character)}_{unit.Kind}", unit, [character], x => new IrConversionExpression(unit, ConversionKind.Numeric, x[0]));
            IrFunctionId toCharacter = Function(builder, $"Convert_{unit.Kind}_{Name(character)}", character, [unit], x => new IrConversionExpression(character, ConversionKind.Numeric, x[0]));
            calls.Add(toUnit, new IrCharLiteral(kind, 'A'));
            calls.Add(toUnit, new IrCharLiteral(kind, value));
            calls.Add(toCharacter, IntegerBits(unit, 'A'));
            calls.Add(toCharacter, IntegerBits(unit, value));
        }
    }

    private static void ControlFlow(FastDataProgramBuilder builder, FeatureCalls calls)
    {
        // A loop with locals, continue, and break.
        IrFunctionBuilder loop = builder.Program.Function("Loop", IrType.I32);
        IrVariableId limit = loop.Parameter("limit", IrType.I32);
        IrVariableId index = loop.Local("index", IrType.I32);
        IrVariableId sum = loop.Local("sum", IrType.I32);
        loop.Define(Block(Assign(index, I32(0)), Assign(sum, I32(0)),
            While(Less(Read(index), Read(limit)),
                Increment(index),
                If(Equal(And(Read(index), I32(1)), I32(0)), new IrContinueStatement()),
                Assign(sum, Add(Read(sum), Read(index))),
                If(Greater(Read(sum), I32(10)), new IrBreakStatement())),
            Return(Read(sum))));

        foreach (int value in new[] { -1, 0, 1, 4, 20 })
            calls.Add(loop.Id, I32(value));

        // Nested if/else chains with returns on every path.
        IrFunctionBuilder classify = builder.Program.Function("Classify", IrType.I32);
        IrVariableId x = classify.Parameter("x", IrType.I32);
        classify.Define(Block(IfElse(Less(Read(x), I32(0)),
            Block(Return(I32(-1))),
            Block(IfElse(Equal(Read(x), I32(0)),
                Block(Return(I32(0))),
                Block(If(Greater(Read(x), I32(100)), Return(I32(2))), Return(I32(1))))))));

        foreach (int value in new[] { -5, 0, 5, 500 })
            calls.Add(classify.Id, I32(value));

        // An early return from inside a loop.
        IrFunctionBuilder search = builder.Program.Function("FirstMultiple", IrType.I32);
        IrVariableId bound = search.Parameter("bound", IrType.I32);
        IrVariableId divisor = search.Parameter("divisor", IrType.U32);
        IrVariableId candidate = search.Local("candidate", IrType.I32);
        search.Define(Block(Assign(candidate, I32(1)),
            While(LessOrEqual(Read(candidate), Read(bound)),
                If(Equal(Mod(Convert(IrType.U32, Read(candidate)), Read(divisor)), U32(0)), Return(Read(candidate))),
                Increment(candidate)),
            Return(I32(-1))));

        calls.Add(search.Id, I32(10), U32(3));
        calls.Add(search.Id, I32(2), U32(5));

        // A local assigned on both branches before it is read.
        IrFunctionBuilder magnitude = builder.Program.Function("Magnitude", IrType.I32);
        IrVariableId value2 = magnitude.Parameter("value", IrType.I32);
        IrVariableId result = magnitude.Local("result", IrType.I32);
        magnitude.Define(Block(IfElse(Greater(Read(value2), I32(0)), Block(Assign(result, Read(value2))), Block(Assign(result, Subtract(I32(0), Read(value2))))),
            Return(Read(result))));

        calls.Add(magnitude.Id, I32(-3));
        calls.Add(magnitude.Id, I32(4));
    }

    private static void Data(FastDataProgramBuilder builder, FeatureCalls calls)
    {
        IrProgramBuilder program = builder.Program;
        Array[] arrays =
        [
            new sbyte[] { sbyte.MinValue, -1, sbyte.MaxValue }, new byte[] { 0, 127, byte.MaxValue },
            new short[] { short.MinValue, -1, short.MaxValue }, new ushort[] { 0, 0x8000, ushort.MaxValue },
            new[] { int.MinValue, -1, int.MaxValue }, new uint[] { 0, 0x8000_0000, uint.MaxValue },
            new[] { long.MinValue, -1, long.MaxValue }, new ulong[] { 0, 1UL << 63, ulong.MaxValue },
            new[] { -0f, BitConverter.UInt32BitsToSingle(0x7FC0_0042), float.NegativeInfinity, float.Epsilon },
            new[] { -0d, BitConverter.UInt64BitsToDouble(0x7FF8_0000_0000_0042), double.NegativeInfinity, double.Epsilon },
            new[] { true, false, true }
        ];

        foreach (Array array in arrays)
        {
            IrDataId data = program.AddData(array.GetType().GetElementType()!.Name + "Values", IrClrConverter.FromValue(array));
            IrType element = data.Type.ElementType!;
            IrFunctionId at = Function(builder, $"At_{element.Kind}", element, [IrType.I32], x => Index(Read(data), x[0]));

            for (int i = 0; i < array.Length; i++)
                calls.Add(at, I32(i));
        }

        // Packed text with a null entry.
        string?[] texts = ["alpha", null, "", "\U0001F600"];
        IrDataId text = program.AddData("Texts", IrClrConverter.FromValue(texts, encoding: program.Text.Encoding));
        IrFunctionId textAt = Function(builder, "TextAt", IrType.String, [IrType.I32], x => Index(Read(text), x[0]));
        IrFunctionId textIsNull = Function(builder, "TextIsNull", IrType.Bool, [IrType.I32], x => Equal(Index(Read(text), x[0]), new IrNullLiteral(IrType.String)));

        for (int i = 0; i < texts.Length; i++)
        {
            if (texts[i] != null)
                calls.Add(textAt, I32(i));

            calls.Add(textIsNull, I32(i));
        }

        // Nested records with null records and null fields.
        IrRecordId inner = program.DeclareRecord("Inner");
        IrFieldId id = program.AddField(inner, "Id", IrType.I32);
        IrFieldId name = program.AddField(inner, "Name", IrType.String);
        IrFieldId weight = program.AddField(inner, "Weight", IrType.F64);
        IrFieldId active = program.AddField(inner, "Active", IrType.Bool);
        IrRecordId outer = program.DeclareRecord("Outer");
        IrFieldId child = program.AddField(outer, "Child", IrType.Record(inner));
        IrFieldId count = program.AddField(outer, "Count", IrType.U16);
        IrType innerType = IrType.Record(inner);
        IrType outerType = IrType.Record(outer);

        IrDataId items = program.AddData("Items", new IrArrayLiteral(outerType, [
            new IrRecordLiteral(outer, [new IrRecordLiteral(inner, [I32(7), new IrStringLiteral("seven"), IrF64Literal.FromValue(0.5), Bool(true)]), new IrU16Literal(3)]),
            new IrNullLiteral(outerType),
            new IrRecordLiteral(outer, [new IrNullLiteral(innerType), new IrU16Literal(ushort.MaxValue)]),
            new IrRecordLiteral(outer, [new IrRecordLiteral(inner, [I32(-1), new IrNullLiteral(IrType.String), new IrF64Literal(0x8000_0000_0000_0000), Bool(false)]), new IrU16Literal(0)])
        ]));

        IrExpression Item(IrExpression i) => Index(Read(items), i);
        IrExpression Child(IrExpression i) => Field(Item(i), child);

        IrFunctionId[] functions =
        [
            Function(builder, "ItemIsNull", IrType.Bool, [IrType.I32], x => Equal(Item(x[0]), new IrNullLiteral(outerType))),
            Function(builder, "ItemCount", IrType.U16, [IrType.I32], x => Field(Item(x[0]), count)),
            Function(builder, "ChildIsNull", IrType.Bool, [IrType.I32], x => Equal(Child(x[0]), new IrNullLiteral(innerType))),
            Function(builder, "ChildId", IrType.I32, [IrType.I32], x => Field(Child(x[0]), id)),
            Function(builder, "ChildNameIsNull", IrType.Bool, [IrType.I32], x => Equal(Field(Child(x[0]), name), new IrNullLiteral(IrType.String))),
            Function(builder, "ChildWeight", IrType.F64, [IrType.I32], x => Field(Child(x[0]), weight)),
            Function(builder, "ChildActive", IrType.Bool, [IrType.I32], x => Field(Child(x[0]), active))
        ];

        // Calls that dereference a null record are rejected by the interpreter and dropped.
        foreach (IrFunctionId function in functions)
        {
            for (int i = 0; i < 4; i++)
                calls.Add(function, I32(i));
        }
    }

    private static void Calls(FastDataProgramBuilder builder, FeatureCalls calls)
    {
        IrFunctionId square = Function(builder, "Square", IrType.I64, [IrType.I64], x => Multiply(x[0], x[0]));
        IrFunctionId sumOfSquares = Function(builder, "SumOfSquares", IrType.I64, [IrType.I64, IrType.I64], x => Add(Call(square, x[0]), Call(square, x[1])));
        IrFunctionId isLong = Function(builder, "IsLong", IrType.Bool, [IrType.String, IrType.I32], x => GreaterOrEqual(builder.Builtins.Call(IrBuiltinOperation.TextLength, x[0]), x[1]));

        // Mixed parameter types, with a call as an if condition.
        IrFunctionBuilder mixed = builder.Program.Function("Mixed", IrType.U64);
        IrVariableId a = mixed.Parameter("a", IrType.I32);
        IrVariableId b = mixed.Parameter("b", IrType.U64);
        IrVariableId c = mixed.Parameter("c", IrType.Bool);
        IrVariableId d = mixed.Parameter("d", IrType.String);
        mixed.Define(Block(If(AndAlso(Read(c), Call(isLong, Read(d), I32(3))), Return(Add(Read(b), Convert(IrType.U64, Convert(IrType.U32, Read(a)))))),
            Return(Read(b))));

        calls.Add(square, I64(-9));
        calls.Add(sumOfSquares, I64(3), I64(4));
        calls.Add(isLong, new IrStringLiteral("hello"), I32(5));
        calls.Add(isLong, new IrStringLiteral("hi"), I32(5));
        calls.Add(mixed.Id, I32(7), U64(100), Bool(true), new IrStringLiteral("text"));
        calls.Add(mixed.Id, I32(7), U64(100), Bool(false), new IrStringLiteral("text"));
        calls.Add(mixed.Id, I32(-1), U64(1), Bool(true), new IrStringLiteral("ab"));
    }

    // Unsupported builtins resolve to the generator's IR fallbacks, so each backend's snapshot shows which ones it implements natively.
    private static void Builtins(FastDataProgramBuilder builder, FeatureCalls calls)
    {
        const string bytes = "0123456789abcdef";

        foreach (IrBuiltinOperation operation in Enum.GetValues<IrBuiltinOperation>())
        {
            if (operation == IrBuiltinOperation.None)
                continue;

            // The interpreter invokes defined functions only, so each builtin is called through a wrapper.
            IrFunctionId builtin = builder.Builtins.Declare(operation);
            IrFunctionSignature signature = IrBuiltins.GetSignature(operation, builder.Program.Text.Encoding);
            IrFunctionId function = Function(builder, "Call" + operation, signature.ReturnType, signature.Parameters.ToArray(), x => Call(builtin, x));

            switch (operation)
            {
                case IrBuiltinOperation.TextUnitAt:
                    foreach (int offset in new[] { 0, 1, 3 })
                        calls.Add(function, new IrStringLiteral(MixedText), I32(offset));

                    break;
                case IrBuiltinOperation.TextLength:
                    foreach (string value in new[] { "", "plain", MixedText })
                        calls.Add(function, new IrStringLiteral(value));

                    break;
                case IrBuiltinOperation.TextEqualsAt:
                    calls.Add(function, new IrStringLiteral(MixedText), I32(0), new IrStringLiteral("A"));
                    calls.Add(function, new IrStringLiteral(MixedText), I32(1), new IrStringLiteral("é"));
                    calls.Add(function, new IrStringLiteral("prefix-suffix"), I32(7), new IrStringLiteral("suffix"));
                    calls.Add(function, new IrStringLiteral(MixedText), I32(0), new IrStringLiteral("B"));
                    break;
                case IrBuiltinOperation.TextEqualsAtAsciiIgnoreCase:
                    calls.Add(function, new IrStringLiteral("prefix-TOKEN"), I32(7), new IrStringLiteral("Token"));
                    calls.Add(function, new IrStringLiteral("prefix-["), I32(7), new IrStringLiteral("{"));
                    calls.Add(function, new IrStringLiteral("é"), I32(0), new IrStringLiteral("é"));
                    break;
                case IrBuiltinOperation.TextIsAscii:
                    calls.Add(function, new IrStringLiteral("plain"));
                    calls.Add(function, new IrStringLiteral(MixedText));
                    break;
                case IrBuiltinOperation.ReadU8:
                case IrBuiltinOperation.ReadU16LittleEndian:
                case IrBuiltinOperation.ReadU32LittleEndian:
                case IrBuiltinOperation.ReadU64LittleEndian:
                    calls.Add(function, new IrStringLiteral(bytes), I32(0));
                    calls.Add(function, new IrStringLiteral(bytes), I32(3));
                    break;
                case IrBuiltinOperation.MultiplyHigh:
                    calls.Add(function, U64(ulong.MaxValue), U64(ulong.MaxValue));
                    calls.Add(function, U64(1UL << 63), U64(4));
                    calls.Add(function, U64(12345), U64(678));
                    break;
                case IrBuiltinOperation.PopCount:
                case IrBuiltinOperation.TrailingZeroCount:
                    foreach (ulong value in new[] { 0UL, 1UL, 0xF0UL, 1UL << 63, ulong.MaxValue })
                        calls.Add(function, U64(value));

                    break;
                default:
                    throw new NotSupportedException($"Add calls for the {operation} builtin to the Builtins feature program.");
            }
        }
    }

    private static IrFunctionId Function(FastDataProgramBuilder builder, string name, IrType returnType, IrType[] parameters, Func<IrExpression[], IrExpression> body)
    {
        IrFunctionBuilder function = builder.Program.Function(name, returnType);
        IrExpression[] arguments = new IrExpression[parameters.Length];

        for (int i = 0; i < parameters.Length; i++)
            arguments[i] = Read(function.Parameter("p" + i, parameters[i]));

        function.Define(Block(Return(body(arguments))));
        return function.Id;
    }

    // One, three, all ones, the high bit alone, the high bit minus one, and a mixed pattern, at the type's width.
    private static IrLiteral[] IntegerSamples(IrType type)
    {
        int width = type.BitWidth;
        ulong mask = width == 64 ? ulong.MaxValue : (1UL << width) - 1;
        ulong high = 1UL << (width - 1);
        return [IntegerBits(type, 1), IntegerBits(type, 3), IntegerBits(type, mask), IntegerBits(type, high), IntegerBits(type, high - 1), IntegerBits(type, 0xA5A5_A5A5_A5A5_A5A5 & mask)];
    }

    private static bool IsValid(BinaryOperation operation, IrType left, IrType right)
    {
        try
        {
            _ = new IrBinaryExpression(operation, Default(left), Default(right));
            return true;
        }
        catch (IrValidationException)
        {
            return false;
        }
    }

    private static string Name(IrType type) => type.CharacterKind is {} kind ? "Char" + kind : type.Kind.ToString();
}