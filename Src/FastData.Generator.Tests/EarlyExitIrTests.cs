using Genbox.FastData.Enums;
using Genbox.FastData.Generator.Building;
using Genbox.FastData.Generator.Execution;
using Genbox.FastData.Generator.Lowering;
using Genbox.FastData.Generator.Model;
using Genbox.FastData.Generator.Prepared;
using Genbox.FastData.Generator.Tests.Code;
using Genbox.FastData.Generators;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Generators.EarlyExits;
using Genbox.FastData.Generators.EarlyExits.Exits;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Interop;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Visiting;

namespace Genbox.FastData.Generator.Tests;

using static IrFactory;

public class EarlyExitIrTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Lower_BuiltinEarlyExit_RejectsExcludedValue(bool optimize)
    {
        foreach (IrTextEncoding encoding in new[] { IrTextEncoding.Utf8, IrTextEncoding.Utf16 })
        {
            Check(new LengthLessThanEarlyExit(2), "a", "ab", optimize, encoding);
            Check(new LengthGreaterThanEarlyExit(2), "abc", "ab", optimize, encoding);
            Check(new LengthNotEqualEarlyExit(2), "a", "ab", optimize, encoding);
            Check(new LengthInRangeEarlyExit(1, 3), "ab", "abc", optimize, encoding);
            Check(new LengthOutOfRangeEarlyExit(2, 3), "a", "ab", optimize, encoding);
            Check(new LengthBitmapEarlyExit(2), "a", "ab", optimize, encoding);
            Check(new UnitAtLessThanEarlyExit('b'), "a", "b", optimize, encoding);
            Check(new UnitAtGreaterThanEarlyExit('b'), "c", "b", optimize, encoding);
            Check(new UnitAtNotEqualEarlyExit('b', true), "a", "B", optimize, encoding);
            Check(new UnitAtInRangeEarlyExit('a', 'c'), "b", "c", optimize, encoding);
            Check(new UnitAtOutOfRangeEarlyExit('a', 'b'), "c", "b", optimize, encoding);
            Check(new UnitAtBitmapEarlyExit(0, 1UL << 33, true), "b", "A", optimize, encoding);
            Check(new UnitAtBitmapEarlyExit(1UL << 32, 0, false), "a", " ", optimize, encoding);
            Check(new UnitAtBitmapEarlyExit(1UL << 32, 1UL << 33, false), "b", "a", optimize, encoding);
            Check(new EqualsAtEarlyExit("ab", 0, true), "ac", "AB", optimize, encoding);
            Check(new EqualsAtEarlyExit("ab", -1, true), "xxac", "xxAB", optimize, encoding);
            Check(new IsAsciiOnlyEarlyExit(), "Æ", "a", optimize, encoding);
        }

        Check(new ValueLessThanEarlyExit<int>(0), -1, 0, optimize);
        Check(new ValueGreaterThanEarlyExit<int>(0), 1, 0, optimize);
        Check(new ValueNotEqualEarlyExit<int>(0), 1, 0, optimize);
        Check(new ValueInRangeEarlyExit<int>(-2, 2), 0, 2, optimize);
        Check(new ValueOutOfRangeEarlyExit<int>(-2, 2, 0, 0), int.MinValue, -2, optimize);
        Check(new ValueOutOfRangeEarlyExit<sbyte>(-2, 2, 0, 0), sbyte.MinValue, (sbyte)-2, optimize);
        Check(new ValueOutOfRangeEarlyExit<short>(-2, 2, 0, 0), short.MinValue, (short)-2, optimize);
        Check(new ValueOutOfRangeEarlyExit<byte>(2, 4, 0, 0), (byte)0, (byte)2, optimize);
        Check(new ValueOutOfRangeEarlyExit<ushort>(2, 4, 0, 0), (ushort)0, (ushort)2, optimize);
        Check(new ValueOutOfRangeEarlyExit<uint>(2, 4, 0, 0), uint.MaxValue, 2U, optimize);
        Check(new ValueOutOfRangeEarlyExit<long>(-2, 2, 0, 0), long.MinValue, -2L, optimize);
        Check(new ValueOutOfRangeEarlyExit<ulong>(ulong.MaxValue - 2, ulong.MaxValue, 0, 0), 0UL, ulong.MaxValue, optimize);
        Check(new ValueOutOfRangeEarlyExit<double>(-2, 2, 0, 0), double.PositiveInfinity, -2.0, optimize);
        Check(new ValueInRangeEarlyExit<float>(-2, 2), 0F, 2F, optimize);
        Check(new ValueBitMaskEarlyExit(128), (sbyte)-1, (sbyte)1, optimize);
        Check(new ValueBitSetEarlyExit<long>(-2, 2, 4), 0L, long.MinValue, optimize);
        Check(new ValueLowByteBitmapEarlyExit(2, 0, ulong.MaxValue, 0), -1, 1, optimize);
    }

    [Fact]
    public void Lower_EndRelativeUnitRead_DefinesLengthBeforeUse()
    {
        FastDataProgramBuilder builder = new FastDataProgramBuilder(IrType.String, IrTextEncoding.Utf8);
        EarlyExitPlan plan = new EarlyExitPlan([new UnitAtNotEqualEarlyExit('a', false, -1)], false);
        List<IrStatement> body = new List<IrStatement>();
        new EarlyExitLowerer(builder, plan, body).Lower();
        AssertSingleLengthCallFirst(builder, body);
        Assert.IsType<IrAssignmentStatement>(body[1]);
    }

    [Fact]
    public void Lower_EndRelativeUnitReadAfterLengthExit_ReusesCachedLength()
    {
        FastDataProgramBuilder builder = new FastDataProgramBuilder(IrType.String, IrTextEncoding.Utf8);
        EarlyExitPlan plan = new EarlyExitPlan([new LengthLessThanEarlyExit(1), new UnitAtNotEqualEarlyExit('a', false, -1)], false);
        List<IrStatement> body = new List<IrStatement>();
        new EarlyExitLowerer(builder, plan, body).Lower();
        AssertSingleLengthCallFirst(builder, body);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Lower_SuffixReadsAfterLengthGuard_ChecksLengthBeforeReading(bool optimize)
    {
        PreparedLookup prepared = Build<string>([new LengthLessThanEarlyExit(1), new UnitAtLessThanEarlyExit('a', -1), new UnitAtGreaterThanEarlyExit('c', -1)], optimize, IrTextEncoding.Utf8);
        FastDataProgram lookup = prepared.Lookup;
        IrInterpreter interpreter = new IrInterpreter(lookup.Program, IrBuiltinEvaluator.CreateHandler(lookup.Program));
        Assert.Equal(-1, Invoke(interpreter, lookup, "", IrTextEncoding.Utf8));
        Assert.Equal(-1, Invoke(interpreter, lookup, "Z", IrTextEncoding.Utf8));
        Assert.Equal(-1, Invoke(interpreter, lookup, "d", IrTextEncoding.Utf8));
        Assert.Equal(0, Invoke(interpreter, lookup, "b", IrTextEncoding.Utf8));
        string name = prepared.FunctionName(lookup.Contract.FindFunctionId);
        IrFunction find = Assert.Single(prepared.Functions, function => function.Name == name).Function;
        Assert.Equal(2, find.Locals.Count);
        Assert.Equal(optimize ? 2 : 3, find.Body.Statements.OfType<IrIfStatement>().Count());
    }

    [Theory]
    [InlineData(IrTextEncoding.Utf8, 0)]
    [InlineData(IrTextEncoding.Utf16, -1)]
    public void Lower_LengthExit_CountsTargetEncodingUnits(IrTextEncoding encoding, int expected)
    {
        FastDataProgram lookup = Build<string>([new LengthLessThanEarlyExit(2)], true, encoding).Lookup;
        IrInterpreter interpreter = new IrInterpreter(lookup.Program, IrBuiltinEvaluator.CreateHandler(lookup.Program));
        Assert.Equal(expected, Invoke(interpreter, lookup, "Æ", encoding));
    }

    private static void Check<T>(IEarlyExit exit, T rejected, T accepted, bool optimize, IrTextEncoding encoding = IrTextEncoding.Utf16)
    {
        FastDataProgram lookup = Build<T>([exit], optimize, encoding).Lookup;
        IrInterpreter interpreter = new IrInterpreter(lookup.Program, IrBuiltinEvaluator.CreateHandler(lookup.Program));
        Assert.Equal(-1, Invoke(interpreter, lookup, rejected!, encoding));
        Assert.Equal(0, Invoke(interpreter, lookup, accepted!, encoding));
    }

    private static PreparedLookup Build<T>(IEarlyExit[] exits, bool optimize, IrTextEncoding encoding)
    {
        GeneratorEncoding targetEncoding = encoding == IrTextEncoding.Utf8 ? GeneratorEncoding.Utf8Bytes : GeneratorEncoding.Utf16CodeUnits;
        PreparingGenerator generator = new PreparingGenerator(targetEncoding);
        EarlyExitPlan plan = new EarlyExitPlan(exits, optimize);
        ((ICodeGenerator)generator).Generate<T, byte>(new EarlyExitOnlyGeneratorConfig(plan), new EarlyExitOnlyContext());
        return generator.Lookup;
    }

    private static int Invoke(IrInterpreter interpreter, FastDataProgram lookup, object key, IrTextEncoding encoding) => Assert.IsType<IrI32Literal>(interpreter.Invoke(lookup.Contract.FindFunctionId, IrClrConverter.FromValue(key, encoding: encoding))).Value;

    private static void AssertSingleLengthCallFirst(FastDataProgramBuilder builder, List<IrStatement> body)
    {
        IrFunctionId lengthId = builder.Text.Length(Read(builder.KeyParameterId)).FunctionId;
        LengthCallCounter counter = new LengthCallCounter(lengthId);
        foreach (IrStatement statement in body)
            counter.Visit(statement);

        Assert.Equal(1, counter.Count);
        IrAssignmentStatement first = Assert.IsType<IrAssignmentStatement>(body[0]);
        Assert.Equal(lengthId, Assert.IsType<IrFunctionCallExpression>(first.Value).FunctionId);
    }

    private sealed class LengthCallCounter(IrFunctionId lengthId) : IrWalker
    {
        internal int Count { get; private set; }

        public override void VisitCall(IrFunctionCallExpression call)
        {
            if (call.FunctionId == lengthId)
                Count++;

            base.VisitCall(call);
        }
    }
}