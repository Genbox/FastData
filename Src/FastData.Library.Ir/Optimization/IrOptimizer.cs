using System.Collections.Generic;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Visiting;

namespace Genbox.FastData.Library.Ir.Optimization;

/// <summary>Reduces generic IR, materializes statement-local common subexpressions, and applies copy/constant propagation, cross-statement value reuse and dead store elimination.</summary>
/// <remarks>
/// Functions retain their signatures and the IDs of their parameters and locals; optimizer-created temporary locals are appended and the surviving ones are renumbered densely, while unused ones are removed. Calls are shared only when proven pure. The input and its retained collections are
/// never modified.
/// </remarks>
public static class IrOptimizer
{
    /// <summary>Optimizes all defined functions while retaining callable, data, record, and contract identities.</summary>
    public static IrProgram Optimize(IrProgram program, IrOptimizerOptions? options = null)
    {
        IrOptimizationContext context = new IrOptimizationContext(options ?? new IrOptimizerOptions(), program.TextEncoding, program);
        IrCallable[] callables = new IrCallable[program.Callables.Count];
        bool changed = false;

        for (int i = 0; i < callables.Length; i++)
        {
            callables[i] = program.Callables[i] is IrFunction function ? new IrFunctionOptimizer(context, function).Optimize(denseRankTable: options?.ConditionalLookup?.Function.Value == i, packedStringScan: options?.PackedStringScan?.Find.Value == i) : program.Callables[i];
            changed |= !ReferenceEquals(callables[i], program.Callables[i]);
        }

        IrProgram optimized = changed ? new IrProgram(callables, program.Data, program.Records, program.TextEncoding) : program;
        return options?.FixedLengthHash is {} target ? IrFixedLengthHash.Rewrite(optimized, options, target.Lookup, target.Hash) : optimized;
    }

    /// <summary>Optimizes a standalone function. Supply execution facts for any callees.</summary>
    public static IrFunction Optimize(IrFunction function, IrOptimizerOptions? options = null, IrTextEncoding encoding = IrTextEncoding.Utf16) => new IrFunctionOptimizer(new IrOptimizationContext(options ?? new IrOptimizerOptions(), encoding), function).Optimize();

    /// <summary>Reduces an expression without introducing temporary locals. Use a function or program for CSE.</summary>
    public static IrExpression Simplify(IrExpression expression, IrOptimizerOptions? options = null, IrTextEncoding encoding = IrTextEncoding.Utf16) => new IrExpressionReducer(new IrOptimizationContext(options ?? new IrOptimizerOptions(), encoding)).Visit(expression);

    internal static HashSet<int> ReferencedData(IEnumerable<IrFunction> functions)
    {
        HashSet<int> references = new HashSet<int>();
        DataReferences visitor = new DataReferences(references);
        foreach (IrFunction function in functions)
            visitor.Visit(function);

        return references;
    }

    private sealed class DataReferences(HashSet<int> references) : IrWalker
    {
        public override void VisitData(IrDataExpression data) => references.Add(data.DataId.Value);

        public override void VisitLiteral(IrLiteral literal)
        {
            // Literal initializers cannot reference named data.
        }
    }
}