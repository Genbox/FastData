using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using Genbox.FastData.Generator.Building;
using Genbox.FastData.Generator.CSharp;
using Genbox.FastData.Generator.Emission;
using Genbox.FastData.Generator.Lowering;
using Genbox.FastData.Generator.Model;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Testing.Helpers;

namespace Genbox.FastData.Generator.Tests;

public class ExpressionTranslationTests
{
    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(4, 4)]
    [InlineData(20, 16)]
    public void LoopPreservesDefaultLocalsCompoundAssignmentsBreakAndContinue(int input, int expected)
    {
        ParameterExpression limit = Expression.Parameter(typeof(int), "limit");
        ParameterExpression index = Expression.Variable(typeof(int), "index");
        ParameterExpression sum = Expression.Variable(typeof(int), "sum");
        LabelTarget done = Expression.Label("done");
        LabelTarget next = Expression.Label("next");
        Expression<Func<int, int>> expression = Expression.Lambda<Func<int, int>>(Expression.Block([index, sum],
            Expression.Assign(sum, Expression.Constant(0)),
            Expression.Loop(Expression.IfThenElse(Expression.LessThan(index, limit), Expression.Block(Expression.AddAssign(index, Expression.Constant(1)),
                Expression.IfThen(Expression.Equal(Expression.And(index, Expression.Constant(1)), Expression.Constant(0)), Expression.Continue(next)),
                Expression.AddAssign(sum, index),
                Expression.IfThen(Expression.GreaterThan(sum, Expression.Constant(10)), Expression.Break(done))), Expression.Break(done)), done, next),
            sum), limit);
        Assert.Equal(expected, Execute(expression, input));
    }

    [Theory]
    [InlineData(-1, -7)]
    [InlineData(0, 3)]
    [InlineData(5, 8)]
    public void ReturningBranchAndNestedAssignmentsKeepTheirOrder(int input, int expected)
    {
        ParameterExpression key = Expression.Parameter(typeof(int), "key");
        ParameterExpression result = Expression.Variable(typeof(int), "result");
        LabelTarget returned = Expression.Label(typeof(int), "returned");
        Expression<Func<int, int>> expression = Expression.Lambda<Func<int, int>>(Expression.Block([result],
            Expression.IfThen(Expression.LessThan(key, Expression.Constant(0)), Expression.Return(returned, Expression.Constant(-7))),
            Expression.Block(Expression.Assign(result, Expression.Add(key, Expression.Constant(1))),
                Expression.AddAssign(result, Expression.Constant(2))),
            result), key);
        Assert.Equal(expected, Execute(expression, input));
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(5, 5)]
    public void ConditionalAssignmentDefaultsOnlyTheUnassignedPath(int input, int expected)
    {
        ParameterExpression key = Expression.Parameter(typeof(int), "key");
        ParameterExpression result = Expression.Variable(typeof(int), "result");
        Expression<Func<int, int>> expression = Expression.Lambda<Func<int, int>>(Expression.Block([result],
            Expression.IfThen(Expression.GreaterThan(key, Expression.Constant(0)), Expression.Assign(result, key)), result), key);
        Assert.Equal(expected, Execute(expression, input));
    }

    [Theory]
    [InlineData(-1, 6)]
    [InlineData(0, 7)]
    [InlineData(5, 12)]
    public void CompoundAssignmentReadsTheDefaultLocal(int input, int expected)
    {
        ParameterExpression key = Expression.Parameter(typeof(int), "key");
        ParameterExpression result = Expression.Variable(typeof(int), "result");
        Expression<Func<int, int>> expression = Expression.Lambda<Func<int, int>>(Expression.Block([result],
            Expression.AddAssign(result, key), Expression.AddAssign(result, Expression.Constant(7))), key);
        Assert.Equal(expected, Execute(expression, input));
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 1)]
    [InlineData(5, 6)]
    public void SiblingScopesKeepDistinctLocalsWithTheSameName(int input, int expected)
    {
        ParameterExpression key = Expression.Parameter(typeof(int), "key");
        ParameterExpression result = Expression.Variable(typeof(int), "result");
        ParameterExpression first = Expression.Variable(typeof(int), "inner");
        ParameterExpression second = Expression.Variable(typeof(int), "inner");
        Expression<Func<int, int>> expression = Expression.Lambda<Func<int, int>>(Expression.Block([result],
            Expression.Block([first], Expression.Assign(first, Expression.Constant(1)), Expression.Assign(result, first)),
            Expression.Block([second], Expression.Assign(second, key), Expression.AddAssign(result, second), result)), key);
        Assert.Equal(expected, Execute(expression, input));
    }

    [Theory]
    [InlineData(false, 0, 3)]
    [InlineData(false, 1, 200)]
    [InlineData(true, 0, 3)]
    [InlineData(true, 1, 200)]
    [InlineData(true, 2, 7)]
    public void CapturedIntegerTablesAreReducedWhenEnabled(bool reduce, int input, int expected)
    {
        ParameterExpression key = Expression.Parameter(typeof(int), "key");
        Expression table = Expression.Property(Expression.Constant(new Table()), nameof(Table.Values));
        Expression<Func<int, int>> expression = Expression.Lambda<Func<int, int>>(Expression.ArrayIndex(table, key), key);
        Assert.Equal(expected, Execute(expression, input, reduce, program => Assert.Equal(reduce ? IrType.U8 : IrType.I32, Assert.Single(program.Data).Type.ElementType)));
    }

    [SuppressMessage("Correctness", "SS004:Implement Equals() and GetHashcode() methods for a type used in a collection.", Justification = "Expression parameters are variable identities and use reference equality.")]
    private static int Execute(Expression<Func<int, int>> expression, int input, bool reduce = false, Action<IrProgram>? inspect = null)
    {
        FastDataProgramBuilder builder = new FastDataProgramBuilder(IrType.I32);
        Dictionary<ParameterExpression, IrVariableId> variables = new Dictionary<ParameterExpression, IrVariableId>(ReferenceEqualityComparer.Instance)
        {
            [expression.Parameters[0]] = builder.KeyParameterId
        };
        ExpressionTranslator translator = new ExpressionTranslator(builder, builder.FindLocal, variables, new ExpressionTranslator.SharedData(builder.Program, null, reduce));
        FastDataProgram program = builder.Build(translator.TranslateLambda(expression));
        inspect?.Invoke(program.Program);
        IrInterpreter interpreter = new IrInterpreter(program.Program);
        int interpreted = Assert.IsType<IrI32Literal>(interpreter.Invoke(program.Contract.FindFunctionId, new IrI32Literal(input))).Value;
        SourceEmitter emitter = new CSharpCodeGenerator(new CSharpCodeGeneratorConfig("Lookup")).CreateEmitter(program);
        Type type = CompilationHelper.GetAssembly(emitter.Emit(), true).GetType("Lookup")!;
        MethodInfo function = type.GetMethod(emitter.Lookup.FunctionName(program.Contract.FindFunctionId), BindingFlags.Static | BindingFlags.NonPublic)!;
        Assert.Equal(interpreted, (int)function.Invoke(null, [input])!);
        return interpreted;
    }

    private sealed class Table
    {
        public int[] Values { get; } = [3, 200, 7];
    }
}