using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Optimization;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;
using static IrOptimizerAggregateSmtTests;

public sealed class IrOptimizerStringSmtTests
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

        IrLiteral[][] cases = pairs.Select(pair => new[] { Text(pair.Left), Text(pair.Right) }).ToArray();
        IrLiteral[][] surrogates = encoding == IrTextEncoding.Utf16 ? [[Text("\uD800"), Text("\uDC00")], [Text("\uD800"), Text("\uE000")]] : [];

        foreach (BinaryOperation operation in operations)
        {
            IrFunction function = new IrFunction("Compare", IrType.Bool, [new IrVariable("left", IrType.String), new IrVariable("right", IrType.String)], [],
                Block(Return(Binary(operation, Read(new IrVariableId(0, IrType.String)), Read(new IrVariableId(1, IrType.String))))));

            IrSmtVerifier.AssertMatchesInterpreterCases(new IrProgram([function], textEncoding: encoding), new IrFunctionId(0, IrType.Bool), [.. cases, .. surrogates]);
            IrSmtVerifier.AssertSimplifiedEquivalent(cases.Select(pair => Binary(operation, pair[0], pair[1])), encoding);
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

        IrSmtVerifier.AssertSimplifiedEquivalent(expressions, encoding);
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
}