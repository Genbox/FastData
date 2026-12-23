using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Optimization;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;

public sealed class IrOptimizerAggregateSmtTests
{
    public static TheoryData<IrTextEncoding, BinaryOperation> StringCases
    {
        get
        {
            TheoryData<IrTextEncoding, BinaryOperation> cases = new TheoryData<IrTextEncoding, BinaryOperation>();
            BinaryOperation[] operations =
            [
                BinaryOperation.Equal, BinaryOperation.NotEqual, BinaryOperation.LessThan,
                BinaryOperation.LessThanOrEqual, BinaryOperation.GreaterThan, BinaryOperation.GreaterThanOrEqual
            ];

            foreach (IrTextEncoding encoding in new[] { IrTextEncoding.Utf8, IrTextEncoding.Utf16 })
            {
                foreach (BinaryOperation operation in operations)
                    cases.Add(encoding, operation);
            }

            return cases;
        }
    }

    [Fact]
    public void CheckEquivalent_ChangedAccessEvaluationOrder_ReturnsCounterexample()
    {
        IrType array = IrType.ArrayOf(IrType.U32);
        IrType strings = IrType.ArrayOf(IrType.String);
        IrProgramBuilder builder = new IrProgramBuilder();
        IrRecordId record = builder.DeclareRecord("Record");
        IrFieldId values = builder.AddField(record, "values", array);
        IrFieldId number = builder.AddField(record, "number", IrType.U32);
        IrProgram program = builder.Build();
        IrExpression zeroDivision = Divide(U32(1), U32(0));
        IrExpression count = Convert(IrType.I32, zeroDivision);
        IrExpression nullRead = Index(Null(array), I32(0));
        IrExpression indexFailure = Index(Null(array), count);
        IrExpression receiverFailure = Index(Field(Null(IrType.Record(record)), values), count);
        IrExpression fieldIndexFailure = Field(Index(new IrArrayLiteral(IrType.Record(record), [Null(IrType.Record(record))]), count), number);
        IrExpression stringFailure = Less(Null(IrType.String), Index(Null(strings), count));
        (IrExpression Before, IrExpression After)[] pairs =
        [
            (indexFailure, nullRead), (receiverFailure, indexFailure),
            (fieldIndexFailure, Field(Null(IrType.Record(record)), number)),
            (Add(nullRead, zeroDivision), Add(zeroDivision, nullRead)),
            (Multiply(Index(Read(new IrVariableId(0, array)), Read(new IrVariableId(1, IrType.I32))), U32(0)), U32(0)),
            (Multiply(Field(Read(new IrVariableId(3, IrType.Record(record))), number), U32(0)), U32(0)),
            (Less(Read(new IrVariableId(2, IrType.String)), Read(new IrVariableId(2, IrType.String))), Bool(false)),
            (stringFailure, Less(Null(IrType.String), Text("")))
        ];

        foreach ((IrExpression before, IrExpression after) in pairs)
            Assert.Equal(Status.SATISFIABLE, IrSmtVerifier.CheckEquivalent(before, after, program: program).Status);

        foreach (IrExpression expression in new[] { indexFailure, receiverFailure, fieldIndexFailure, stringFailure, Add(nullRead, zeroDivision), Add(zeroDivision, nullRead) })
            AssertConcrete(expression, IrTextEncoding.Utf16, program.Records);

        IrSmtVerifier.AssertEquivalent(AndAlso(Bool(false), Less(Null(IrType.String), Text(""))), Bool(false));
        IrSmtVerifier.AssertEquivalent(Equal(Index(new IrPackedArrayLiteral<uint>([]), I32(0)), U32(0)),
            IrOptimizer.Simplify(Equal(Index(new IrPackedArrayLiteral<uint>([]), I32(0)), U32(0))));
    }

    [Fact]
    public void CheckEquivalent_AggregateResults_ComparesContentsAndDistinguishesNullFromEmpty()
    {
        IrType array = IrType.ArrayOf(IrType.U32);
        IrLiteral first = new IrPackedArrayLiteral<uint>([1, 2]);
        IrLiteral same = new IrPackedArrayLiteral<uint>([1, 2]);
        IrLiteral different = new IrPackedArrayLiteral<uint>([1, 3]);
        IrSmtVerifier.AssertEquivalent(first, same);
        Assert.Equal(Status.SATISFIABLE, IrSmtVerifier.CheckEquivalent(first, different).Status);
        Assert.Equal(Status.SATISFIABLE, IrSmtVerifier.CheckEquivalent(Null(array), new IrPackedArrayLiteral<uint>([])).Status);
        IrProgramBuilder builder = new IrProgramBuilder();
        IrRecordId record = builder.DeclareRecord("Values");
        builder.AddField(record, "values", array);
        IrProgram program = builder.Build();
        IrSmtVerifier.AssertEquivalent(new IrRecordLiteral(record, [first]), new IrRecordLiteral(record, [same]), program: program);
        Assert.Equal(Status.SATISFIABLE, IrSmtVerifier.CheckEquivalent(new IrRecordLiteral(record, [first]), new IrRecordLiteral(record, [different]), program: program).Status);

        IrDataId data = new IrDataId(0, array);
        IrFunction read = new IrFunction("ReadData", IrType.U32, [], [], Block(Return(Index(Read(data), I32(1)))));
        IrProgram before = new IrProgram([read], [new IrData("values", first)]);
        IrProgram after = new IrProgram([read], [new IrData("values", different)]);
        Assert.Equal(Status.SATISFIABLE, IrSmtVerifier.CheckEquivalent(read, read, before, after).Status);
    }

    [Fact]
    public void Optimize_AggregateAccessesInBoundedLoops_PreservesGuards()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrRecordId record = builder.DeclareRecord("Values");
        IrFieldId values = builder.AddField(record, "values", IrType.ArrayOf(IrType.U32));
        IrFunctionBuilder function = builder.Function("Sum", IrType.U32);
        IrVariableId input = function.Parameter("input", IrType.Record(record));
        IrVariableId n = function.Parameter("n", IrType.U32);
        IrVariableId i = function.Local("i", IrType.U32);
        IrVariableId sum = function.Local("sum", IrType.U32);
        function.Define(Block(Assign(i, U32(0)), Assign(sum, U32(0)), While(Less(Read(i), And(Read(n), U32(3))),
            If(Equal(Read(input), Null(IrType.Record(record))), new IrBreakStatement()),
            Assign(sum, Add(Read(sum), Index(Field(Read(input), values), Convert(IrType.I32, Read(i))))),
            Assign(i, Add(Read(i), U32(1))), If(Equal(And(Read(sum), U32(1)), U32(1)), new IrContinueStatement()),
            Assign(sum, Add(Read(sum), U32(1)))), Return(Read(sum))));

        IrProgram before = builder.Build();
        IrProgram after = IrOptimizer.Optimize(before);
        IrSmtVerifier.AssertBoundedEquivalent(before.Resolve(function.Id), after.Resolve(function.Id), 3, before, after);
        IrLiteral[] inputs =
        [
            Null(IrType.Record(record)), new IrRecordLiteral(record, [Null(IrType.ArrayOf(IrType.U32))]),
            new IrRecordLiteral(record, [new IrPackedArrayLiteral<uint>([])]), new IrRecordLiteral(record, [new IrPackedArrayLiteral<uint>([2, 3, 5])])
        ];

        foreach (IrLiteral value in inputs)
        {
            foreach (uint count in new[] { 0U, 1U, 3U })
                IrSmtVerifier.AssertMatchesInterpreter(before, function.Id, [value, U32(count)], 3);
        }
    }

    [Theory]
    [InlineData(IrCharacterKind.Ascii)]
    [InlineData(IrCharacterKind.Utf16CodeUnit)]
    public void AssertEquivalent_CharacterArrayElements_RetainsUnitDomains(IrCharacterKind kind)
    {
        IrType character = IrType.Char(kind);
        IrType unit = IrType.UnitOf(kind);
        IrType array = IrType.ArrayOf(character);
        IrVariableId values = new IrVariableId(0, array);
        IrVariableId index = new IrVariableId(1, IrType.I32);
        IrVariableId saved = new IrVariableId(2, character);
        IrVariable[] parameters = [new IrVariable("values", array), new IrVariable("index", IrType.I32)];
        IrVariable[] locals = [new IrVariable("saved", character)];
        IrLiteral maximum = IntegerBits(unit, kind == IrCharacterKind.Ascii ? 127UL : 65535UL);
        IrBlock body = Block(Assign(saved, Index(Read(values), Read(index))), Return(LessOrEqual(Convert(unit, Read(saved)), maximum)));
        IrFunction before = new IrFunction("Units", IrType.Bool, parameters, locals, body);
        IrFunction after = new IrFunction("Units", IrType.Bool, parameters, locals,
            Block(Assign(saved, Index(Read(values), Read(index))), Return(Bool(true))));

        IrSmtVerifier.AssertEquivalent(before, after);
        IrSmtVerifier.AssertEquivalent(before, IrOptimizer.Optimize(before));
        IrLiteral literal = kind == IrCharacterKind.Ascii ? new IrPackedArrayLiteral<byte>([0, 127], character) : new IrPackedArrayLiteral<char>(['\0', '\uD800']);
        IrProgram program = new IrProgram([before]);

        foreach (int position in new[] { -1, 0, 1, 2 })
            IrSmtVerifier.AssertMatchesInterpreter(program, new IrFunctionId(0, IrType.Bool), [literal, I32(position)]);
    }

    [Theory]
    [InlineData(IrTypeKind.U32)]
    [InlineData(IrTypeKind.Bool)]
    [InlineData(IrTypeKind.F64)]
    [InlineData(IrTypeKind.String)]
    public void Optimize_PackedArrayAccesses_PreservesNullBoundsAndRepeatedReads(IrTypeKind kind)
    {
        IrType type = IrType.Scalar(kind);
        IrType array = IrType.ArrayOf(type);
        IrVariableId values = new IrVariableId(0, array);
        IrVariableId index = new IrVariableId(1, IrType.I32);
        IrVariableId choose = new IrVariableId(2, IrType.Bool);
        IrVariableId saved = new IrVariableId(3, type);
        IrExpression access = Index(Read(values), Read(index));
        IrFunction function = new IrFunction("Read", IrType.Bool,
            [new IrVariable("values", array), new IrVariable("index", IrType.I32), new IrVariable("choose", IrType.Bool)], [new IrVariable("saved", type)],
            Block(Assign(saved, access), If(Read(choose), Return(Equal(access, Read(saved)))), Return(Equal(Read(saved), Read(saved)))));

        IrSmtVerifier.AssertEquivalent(function, IrOptimizer.Optimize(function));
        IrArrayLiteralBase literal = kind switch
        {
            IrTypeKind.U32 => new IrPackedArrayLiteral<uint>([7, 9]),
            IrTypeKind.Bool => new IrPackedArrayLiteral<bool>([false, true]),
            IrTypeKind.F64 => new IrPackedArrayLiteral<double>([BitConverter.UInt64BitsToDouble(0x8000000000000000), BitConverter.UInt64BitsToDouble(0x7FF0123456789ABC)]),
            _ => new IrText(IrTextEncoding.Utf16).PackStrings([null, "😀"])
        };

        IrProgram program = new IrProgram([function]);

        foreach (IrLiteral collection in new IrLiteral[] { Null(array), literal })
        {
            foreach (int position in new[] { int.MinValue, -1, 0, 1, 2, int.MaxValue })
                IrSmtVerifier.AssertMatchesInterpreter(program, new IrFunctionId(0, IrType.Bool), [collection, I32(position), Bool(true)]);
        }

        IrExpression element = Index(literal, I32(1));
        IrSmtVerifier.AssertEquivalent(element, IrOptimizer.Simplify(element));
        AssertConcrete(element, IrTextEncoding.Utf16);
    }

    [Theory]
    [InlineData(IrTextEncoding.Utf8)]
    [InlineData(IrTextEncoding.Utf16)]
    public void Optimize_RecordFieldsNestedArraysAndData_PreservesValuesAndTraps(IrTextEncoding encoding)
    {
        IrProgramBuilder builder = new IrProgramBuilder(encoding);
        IrRecordId row = builder.DeclareRecord("Row");
        IrFieldId text = builder.AddField(row, "text", IrType.String);
        IrFieldId number = builder.AddField(row, "number", IrType.F64);
        IrType rowType = IrType.Record(row);
        IrRecordId table = builder.DeclareRecord("Table");
        IrFieldId rows = builder.AddField(table, "rows", IrType.ArrayOf(rowType));
        IrFieldId grid = builder.AddField(table, "grid", IrType.ArrayOf(IrType.ArrayOf(IrType.U32)));
        IrRecordLiteral first = new IrRecordLiteral(row, [Text("😀"), new IrF64Literal(0x7FF0123456789ABC)]);
        IrRecordLiteral last = new IrRecordLiteral(row, [Text(null), new IrF64Literal(0x8000000000000000)]);
        IrRecordLiteral data = new IrRecordLiteral(table,
        [
            new IrArrayLiteral(rowType, [first, Null(rowType), last]),
            new IrArrayLiteral(IrType.ArrayOf(IrType.U32), [new IrPackedArrayLiteral<uint>([5, 6]), Null(IrType.ArrayOf(IrType.U32))])
        ]);

        IrDataId stored = builder.AddData("table", data);
        IrFunctionBuilder function = builder.Function("Lookup", IrType.Bool);
        IrVariableId input = function.Parameter("table", IrType.Record(table));
        IrVariableId index = function.Parameter("row", IrType.I32);
        IrVariableId column = function.Parameter("column", IrType.I32);
        IrVariableId choose = function.Parameter("text", IrType.Bool);
        IrExpression selected = Index(Field(Read(input), rows), Read(index));
        function.Define(Block(If(Read(choose), Return(Less(Field(selected, text), Text("\uE000")))),
            Return(Equal(Index(Index(Field(Read(input), grid), Read(index)), Read(column)), U32(5)))));

        IrFunctionBuilder fromData = builder.Function("FromData", IrType.String);
        IrVariableId dataIndex = fromData.Parameter("row", IrType.I32);
        fromData.Define(Block(Return(Field(Index(Field(Read(stored), rows), Read(dataIndex)), text))));
        IrFunctionBuilder bits = builder.Function("Bits", IrType.U64);
        IrVariableId bitIndex = bits.Parameter("row", IrType.I32);
        bits.Define(Block(Return(new IrConversionExpression(IrType.U64, ConversionKind.BitCast,
            Field(Index(Field(Read(stored), rows), Read(bitIndex)), number)))));

        IrProgram before = builder.Build();
        IrProgram after = IrOptimizer.Optimize(before);

        foreach (IrFunctionId id in new[] { function.Id, fromData.Id, bits.Id })
            IrSmtVerifier.AssertEquivalent(before.Resolve(id), after.Resolve(id), before, after);

        foreach (int position in new[] { -1, 0, 1, 2, 3 })
        {
            IrSmtVerifier.AssertMatchesInterpreter(before, fromData.Id, [I32(position)]);
            IrSmtVerifier.AssertMatchesInterpreter(before, bits.Id, [I32(position)]);

            foreach (bool useText in new[] { false, true })
                IrSmtVerifier.AssertMatchesInterpreter(before, function.Id, [data, I32(position), I32(0), Bool(useText)]);
        }

        IrSmtVerifier.AssertMatchesInterpreter(before, function.Id, [Null(IrType.Record(table)), I32(0), I32(0), Bool(true)]);
        IrExpression literalField = Field(first, text);
        IrSmtVerifier.AssertEquivalent(literalField, IrOptimizer.Simplify(literalField, encoding: encoding), encoding);

        // Array/record outputs compare contents, including exact floating-point field bits.
        IrSmtVerifier.AssertEquivalent(first, new IrRecordLiteral(row, [Text("😀"), new IrF64Literal(0x7FF0123456789ABC)]), encoding, before);
        Assert.Equal(Status.SATISFIABLE, IrSmtVerifier.CheckEquivalent(first,
            new IrRecordLiteral(row, [Text("😀"), new IrF64Literal(0x7FF8123456789ABC)]), encoding, before).Status);
    }

    [Theory]
    [InlineData(IrTextEncoding.Utf8)]
    [InlineData(IrTextEncoding.Utf16)]
    public void Optimize_StringAssignmentsAndCalls_KeepsNullEmptyAndEncodedContentsDistinct(IrTextEncoding encoding)
    {
        IrProgramBuilder builder = new IrProgramBuilder(encoding);
        IrFunctionBuilder identity = builder.Function("Identity", IrType.String);
        IrVariableId input = identity.Parameter("input", IrType.String);
        identity.Define(Block(Return(Read(input))));
        IrFunctionBuilder function = builder.Function("Choose", IrType.String);
        IrVariableId x = function.Parameter("x", IrType.String);
        IrVariableId y = function.Parameter("y", IrType.String);
        IrVariableId choose = function.Parameter("choose", IrType.Bool);
        IrVariableId result = function.Local("result", IrType.String);
        function.Define(Block(Assign(result, Read(x)), If(Read(choose), Assign(result, Read(y))),
            If(NotEqual(Read(result), Null(IrType.String)), Return(Call(identity.Id, Read(result)))), Return(Call(identity.Id, Read(y)))));

        IrProgram before = builder.Build();
        IrProgram after = IrOptimizer.Optimize(before);
        IrSmtVerifier.AssertEquivalent(before.Resolve(function.Id), after.Resolve(function.Id), before, after);

        foreach (string? text in new[] { null, "", "a\0b", "😀", "\U0010FFFF" })
        {
            foreach (bool select in new[] { false, true })
                IrSmtVerifier.AssertMatchesInterpreter(before, function.Id, [Text(text), Text("é"), Bool(select)]);
        }

        Assert.Equal(Status.SATISFIABLE, IrSmtVerifier.CheckEquivalent(Text(null), Text(""), encoding).Status);
    }

    [Theory]
    [InlineData(IrTextEncoding.Utf8)]
    [InlineData(IrTextEncoding.Utf16)]
    public void Simplify_StringCodeUnitOrdering_AgreesWithInterpreter(IrTextEncoding encoding)
    {
        (string? Left, string? Right)[] pairs =
        [
            (null, null), (null, ""), ("", null), ("", ""), ("\0", ""), ("a\0b", "a"),
            ("a", "ab"), ("a", "A"), ("é", "e\u0301"), ("😀", "\uE000"),
            ("\U0010FFFF", "😀"), ("\uD7FF", "\uE000")
        ];

        BinaryOperation[] operations =
        [
            BinaryOperation.Equal, BinaryOperation.NotEqual, BinaryOperation.LessThan,
            BinaryOperation.LessThanOrEqual, BinaryOperation.GreaterThan, BinaryOperation.GreaterThanOrEqual
        ];

        foreach ((string? left, string? right) in pairs)
        {
            foreach (BinaryOperation operation in operations)
            {
                IrExpression expression = Binary(operation, Text(left), Text(right));
                AssertConcrete(expression, encoding);
                IrSmtVerifier.AssertEquivalent(expression, IrOptimizer.Simplify(expression, encoding: encoding), encoding);
            }
        }

        if (encoding == IrTextEncoding.Utf16)
        {
            foreach (BinaryOperation operation in operations)
            {
                AssertConcrete(Binary(operation, Text("\uD800"), Text("\uDC00")), encoding);
                AssertConcrete(Binary(operation, Text("\uD800"), Text("\uE000")), encoding);
            }
        }

        IrSmtVerifier.AssertEquivalent(Less(Text("😀"), Text("\uE000")), Bool(encoding == IrTextEncoding.Utf16), encoding);
    }

    [Theory]
    [MemberData(nameof(StringCases))]
    public void Simplify_StringComparisons_PreservesEncodedOrderAndNullTraps(IrTextEncoding encoding, BinaryOperation operation)
    {
        IrExpression x = Read(new IrVariableId(0, IrType.String));
        IrExpression y = Read(new IrVariableId(1, IrType.String));
        IrExpression comparison = Binary(operation, x, y);
        IrExpression[] expressions =
        [
            comparison, Binary(operation, Text("😀"), x), Binary(operation, x, x),
            Not(comparison), AndAlso(comparison, comparison), OrElse(comparison, Not(comparison)),
            AndAlso(NotEqual(x, Null(IrType.String)), Less(x, y))
        ];

        foreach (IrExpression expression in expressions)
            IrSmtVerifier.AssertEquivalent(expression, IrOptimizer.Simplify(expression, encoding: encoding), encoding);
    }

    private static IrNullLiteral Null(IrType type) => new IrNullLiteral(type);

    private static IrLiteral Text(string? value) => value == null ? Null(IrType.String) : new IrStringLiteral(value);

    private static void AssertConcrete(IrExpression expression, IrTextEncoding encoding, IReadOnlyList<IrRecord>? records = null)
    {
        IrFunction function = new IrFunction("Evaluate", expression.Type, [], [], Block(Return(expression)));
        IrProgram program = new IrProgram([function], records: records, textEncoding: encoding);
        IrSmtVerifier.AssertMatchesInterpreter(program, new IrFunctionId(0, expression.Type), []);
    }
}