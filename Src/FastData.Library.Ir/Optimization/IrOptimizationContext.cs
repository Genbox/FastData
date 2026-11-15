using System.Runtime.CompilerServices;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Library.Ir.Optimization;

internal sealed class IrOptimizationContext(IrOptimizerOptions options, IrTextEncoding encoding, IrProgram? program = null)
{
    private readonly Dictionary<IrExpression, IrFunctionEffects> _effects = new Dictionary<IrExpression, IrFunctionEffects>(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<IrFunctionId, IrFunctionEffects> _functions = new Dictionary<IrFunctionId, IrFunctionEffects>();
    private readonly Dictionary<IrExpression, IrExpression> _interned = new Dictionary<IrExpression, IrExpression>(IrExpressionComparer.Instance);
    internal IrCost Cost { get; } = new IrCost();
    internal IrOptimizerOptions Options => options;
    internal IrTextEncoding Encoding => encoding;

    internal IrExpression Intern(IrExpression expression)
    {
        if (_interned.TryGetValue(expression, out IrExpression? existing)) return existing;
        // Operands without effects can be evaluated in either order, so a commutative operation shares the node of its swapped form.
        // The swapped form is only a lookup key and is never stored. Operands that may trap or have effects keep their order.
        // Literals are excluded, since the reducer puts them on the right and must not be undone by a match.
        if (expression is IrBinaryExpression binary && IsCommutative(binary) && !ReferenceEquals(binary.Left, binary.Right)
            && binary.Left is not IrLiteral && binary.Right is not IrLiteral
            && Discardable(binary.Left) && Discardable(binary.Right)
            && _interned.TryGetValue(new IrBinaryExpression(binary.Operation, binary.Right, binary.Left), out existing))
            return existing;

        _interned.Add(expression, expression);
        return expression;
    }

    // Floating-point arithmetic is excluded, but floating-point equality is symmetric.
    private static bool IsCommutative(IrBinaryExpression binary) => binary.Operation switch
    {
        BinaryOperation.Equal or BinaryOperation.NotEqual => true,
        BinaryOperation.Add or BinaryOperation.Multiply or BinaryOperation.And or BinaryOperation.Or or BinaryOperation.ExclusiveOr => binary.Left.Type.IsIntegral,
        _ => false
    };

    internal bool Reusable(IrExpression expression) => (Effects(expression) & IrFunctionEffects.Pure) != IrFunctionEffects.None;
    internal bool Discardable(IrExpression expression) => Effects(expression) == (IrFunctionEffects.Pure | IrFunctionEffects.Total);

    private IrFunctionEffects Effects(IrExpression expression)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();

        if (_effects.TryGetValue(expression, out IrFunctionEffects existing)) return existing;
        IrFunctionEffects result = expression switch
        {
            IrLiteral or IrVariableExpression or IrDataExpression => IrFunctionEffects.Pure | IrFunctionEffects.Total,
            IrBinaryExpression binary => Effects(binary.Left) & Effects(binary.Right) & BinaryEffects(binary),
            IrLogicalExpression logical => Effects(logical.Left) & Effects(logical.Right),
            IrConversionExpression conversion => Effects(conversion.Operand) & (conversion.Type.CharacterKind == IrCharacterKind.Ascii ? IrFunctionEffects.Pure : IrFunctionEffects.Pure | IrFunctionEffects.Total),
            IrIndexExpression index => Effects(index.Collection) & Effects(index.Index) & IrFunctionEffects.Pure,
            IrFieldExpression field => Effects(field.Receiver) & IrFunctionEffects.Pure,
            IrFunctionCallExpression call => CallEffects(call),
            _ => IrFunctionEffects.None
        };
        _effects.Add(expression, result);
        return result;
    }

    private static IrFunctionEffects BinaryEffects(IrBinaryExpression binary)
    {
        if (binary.Operation is BinaryOperation.Divide or BinaryOperation.Modulo)
            return IrFunctionEffects.Pure;
        if (binary.Operation is BinaryOperation.ShiftLeft or BinaryOperation.ShiftRight && !ShiftCountInRange(binary.Right, binary.Left.Type.BitWidth))
            return IrFunctionEffects.Pure;
        if (binary.Operation is BinaryOperation.Add or BinaryOperation.Subtract or BinaryOperation.Multiply && binary.Left.Type.IsSignedIntegral)
            return IrFunctionEffects.Pure;
        if (binary.Left.Type == IrType.String && binary.Operation is not (BinaryOperation.Equal or BinaryOperation.NotEqual))
            return IrFunctionEffects.Pure;
        return IrFunctionEffects.Pure | IrFunctionEffects.Total;
    }

    // A count is in range when it is a literal below the width, or masked by a non-negative literal below the width.
    private static bool ShiftCountInRange(IrExpression count, int width)
    {
        if (count is IrConversionExpression { Conversion: ConversionKind.Numeric } conversion && conversion.Operand.Type.IsIntegral)
            count = conversion.Operand;
        if (count is IrBinaryExpression { Operation: BinaryOperation.And } masked)
            return InRange(masked.Right, width) || InRange(masked.Left, width);
        return InRange(count, width);

        static bool InRange(IrExpression value, int width) => value switch
        {
            IrI32Literal x => x.Value >= 0 && x.Value < width,
            IrU32Literal x => x.Value < (uint)width,
            IrI64Literal x => x.Value >= 0 && x.Value < width,
            IrU64Literal x => x.Value < (ulong)width,
            IrU8Literal x => x.Value < width,
            IrU16Literal x => x.Value < width,
            _ => false
        };
    }

    private IrFunctionEffects CallEffects(IrFunctionCallExpression call)
    {
        if (!_functions.TryGetValue(call.FunctionId, out IrFunctionEffects effects))
        {
            // Recursion is conservatively unknown, including nontermination.
            _functions.Add(call.FunctionId, IrFunctionEffects.None);
            effects = program?.ResolveCallable(call.FunctionId) is IrFunction function
                ? BlockEffects(function.Body)
                : options.FunctionEffects?.Invoke(call.FunctionId) ?? IrFunctionEffects.None;
            if ((effects & IrFunctionEffects.Pure) == IrFunctionEffects.None) effects = IrFunctionEffects.None;
            _functions[call.FunctionId] = effects;
        }

        foreach (IrExpression argument in call.Arguments) effects &= Effects(argument);
        return effects;
    }

    private IrFunctionEffects BlockEffects(IrBlock block)
    {
        IrFunctionEffects result = IrFunctionEffects.Pure | IrFunctionEffects.Total;

        foreach (IrStatement statement in block.Statements)
        {
            result &= statement switch
            {
                IrAssignmentStatement assignment => Effects(assignment.Value),
                IrReturnStatement value => Effects(value.Value),
                IrIfStatement branch => Effects(branch.Condition) & BlockEffects(branch.IfTrue) & (branch.IfFalse == null ? IrFunctionEffects.Pure | IrFunctionEffects.Total : BlockEffects(branch.IfFalse)),
                IrLoopStatement loop => Effects(loop.Condition) & BlockEffects(loop.Body) & IrFunctionEffects.Pure,
                IrBreakStatement or IrContinueStatement => IrFunctionEffects.Pure | IrFunctionEffects.Total,
                _ => IrFunctionEffects.None
            };
        }

        return result;
    }

    internal static IEnumerable<IrExpression> Children(IrExpression expression) => expression switch
    {
        IrBinaryExpression binary => [binary.Left, binary.Right],
        IrLogicalExpression logical => [logical.Left, logical.Right],
        IrConversionExpression conversion => [conversion.Operand],
        IrIndexExpression index => [index.Collection, index.Index],
        IrFieldExpression field => [field.Receiver],
        IrFunctionCallExpression call => call.Arguments,
        _ => []
    };
}