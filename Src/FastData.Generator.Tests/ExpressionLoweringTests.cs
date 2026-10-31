using System.Linq.Expressions;
using Genbox.FastData.Generator.ExpressionLowering;

namespace Genbox.FastData.Generator.Tests;

public class ExpressionLoweringTests
{
    [Fact]
    public void LambdaLoweringMakesTerminalAssignmentAndReturnExplicit()
    {
        ParameterExpression input = Expression.Parameter(typeof(int), "input");
        ParameterExpression result = Expression.Variable(typeof(int), "result");
        BinaryExpression assignment = Expression.Assign(result, input);
        LambdaExpression expression = Expression.Lambda<Func<int, int>>(Expression.Block([result], assignment),
            input);

        LoweredProgram program = ExpressionProgramLowerer.LowerLambda(expression, nameof(ExpressionProgramLowerer));

        Assert.Same(result, Assert.Single(program.Body.Locals));
        Assert.Collection(program.Body.Statements,
            statement =>
            {
                LoweredAssignmentStatement loweredAssignment = Assert.IsType<LoweredAssignmentStatement>(statement);
                Assert.Same(assignment, loweredAssignment.Operation.Source);
                Assert.Same(result, loweredAssignment.AssignedLocal);
                Assert.Empty(loweredAssignment.Operation.LocalReads);
            },
            statement =>
            {
                LoweredReturnStatement returnStatement = Assert.IsType<LoweredReturnStatement>(statement);
                ValidatedExpression value = Assert.IsType<ValidatedExpression>(returnStatement.Value);
                Assert.Same(result, value.Source);
                Assert.Same(result, Assert.Single(value.LocalReads));
            });
    }

    [Fact]
    public void ValidatedExpressionContainsEachLocalReadOnce()
    {
        ParameterExpression local = Expression.Variable(typeof(int), "local");
        BinaryExpression sum = Expression.Add(local, local);
        LambdaExpression expression = Expression.Lambda<Func<int>>(Expression.Block([local], Expression.Assign(local, Expression.Constant(1)), sum));

        LoweredProgram program = ExpressionProgramLowerer.LowerLambda(expression, nameof(ExpressionProgramLowerer));

        LoweredReturnStatement returnStatement = Assert.IsType<LoweredReturnStatement>(program.Body.Statements[^1]);
        ValidatedExpression value = Assert.IsType<ValidatedExpression>(returnStatement.Value);
        Assert.Same(sum, value.Source);
        Assert.Same(local, Assert.Single(value.LocalReads));
    }

    [Fact]
    public void DefiniteAssignmentFindsReadsInNestedScopesAndLoops()
    {
        ParameterExpression condition = Expression.Parameter(typeof(bool), "condition");
        ParameterExpression nestedRead = Expression.Variable(typeof(int), "nestedRead");
        ParameterExpression loopRead = Expression.Variable(typeof(int), "loopRead");
        ParameterExpression inner = Expression.Variable(typeof(int), "inner");
        BlockExpression nestedScope = Expression.Block([inner],
            Expression.Assign(inner, nestedRead),
            Expression.Assign(nestedRead, Expression.Constant(1)));
        LabelTarget breakTarget = Expression.Label();
        BlockExpression loopBody = Expression.Block(Expression.Assign(loopRead, Expression.Add(loopRead, Expression.Constant(1))),
            Expression.Empty());
        LoopExpression loop = Expression.Loop(Expression.IfThenElse(condition, loopBody, Expression.Break(breakTarget)),
            breakTarget);
        LambdaExpression expression = Expression.Lambda<Func<bool, int>>(Expression.Block([nestedRead, loopRead], nestedScope, loop, Expression.Constant(0)),
            condition);

        LoweredProgram program = ExpressionProgramLowerer.LowerLambda(expression, nameof(ExpressionProgramLowerer));
        ParameterExpression nestedLocal = Assert.Single(program.Body.Locals, local => ReferenceEquals(local, nestedRead));
        ParameterExpression loopLocal = Assert.Single(program.Body.Locals, local => ReferenceEquals(local, loopRead));

        Assert.IsType<LoweredBlock>(program.Body.Statements[0]);
        Assert.True(program.RequiresDefaultInitialization(nestedLocal));
        Assert.True(program.RequiresDefaultInitialization(loopLocal));
    }

    [Fact]
    public void LambdaLoweringFlattensVariableFreeTerminalBlock()
    {
        ParameterExpression input = Expression.Parameter(typeof(int), "input");
        ParameterExpression result = Expression.Variable(typeof(int), "result");
        BinaryExpression initialAssignment = Expression.Assign(result, Expression.Constant(0));
        BinaryExpression terminalAssignment = Expression.Assign(result, input);
        BlockExpression terminal = Expression.Block(terminalAssignment, result);
        LambdaExpression expression = Expression.Lambda<Func<int, int>>(Expression.Block([result], initialAssignment, terminal),
            input);

        LoweredProgram program = ExpressionProgramLowerer.LowerLambda(expression, nameof(ExpressionProgramLowerer));

        Assert.DoesNotContain(program.Body.Statements, statement => statement is LoweredBlock);
        Assert.Collection(program.Body.Statements,
            statement => Assert.Same(initialAssignment, Assert.IsType<LoweredAssignmentStatement>(statement).Operation.Source),
            statement => Assert.Same(terminalAssignment, Assert.IsType<LoweredAssignmentStatement>(statement).Operation.Source),
            statement => Assert.IsType<LoweredReturnStatement>(statement));
    }
}