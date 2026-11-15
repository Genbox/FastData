using System.Collections.Generic;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Library.Ir.Optimization;

/// <summary>Caches variable writes, unknown effects, and discardable expression work within a function.</summary>
internal sealed class IrBlockSummaries(IrOptimizationContext context)
{
    private readonly ConditionalWeakTable<IrBlock, Summary> _summaries = new ConditionalWeakTable<IrBlock, Summary>();
    private readonly Dictionary<IrExpression, ExpressionWork> _discardableWork = new Dictionary<IrExpression, ExpressionWork>(ReferenceEqualityComparer.Instance);
    private readonly Stack<(IrExpression Node, bool Expanded)> _pending = new Stack<(IrExpression, bool)>();

    internal int MaxDiscardableWork(IrExpression expression, bool allowCalls)
    {
        ExpressionWork work = MeasureWork(expression);
        return allowCalls ? work.Maximum : work.CallFreeMaximum;
    }

    private ExpressionWork MeasureWork(IrExpression expression)
    {
        if (_discardableWork.TryGetValue(expression, out ExpressionWork known))
            return known;

        _pending.Push((expression, false));
        while (_pending.Count > 0)
        {
            (IrExpression node, bool expanded) = _pending.Pop();
            if (_discardableWork.ContainsKey(node))
                continue;

            int work = context.Cost.Work(node);
            bool discardable = work != 0 && context.Discardable(node);
            // A parent weighs at least as much as its children, and any call saturates the work.
            if (work == 0 || (discardable && work < IrCost.Saturation))
            {
                _discardableWork.Add(node, new ExpressionWork(work, work, false));
                continue;
            }

            if (!expanded)
            {
                _pending.Push((node, true));
                foreach (IrExpression child in IrOptimizationContext.Children(node))
                {
                    if (!_discardableWork.ContainsKey(child))
                        _pending.Push((child, false));
                }

                continue;
            }

            int maximum = 0;
            int callFreeMaximum = 0;
            bool containsCall = node is IrFunctionCallExpression;
            foreach (IrExpression child in IrOptimizationContext.Children(node))
            {
                ExpressionWork childWork = _discardableWork[child];
                maximum = Math.Max(maximum, childWork.Maximum);
                callFreeMaximum = Math.Max(callFreeMaximum, childWork.CallFreeMaximum);
                containsCall |= childWork.ContainsCall;
            }

            if (discardable)
            {
                maximum = work;
                if (!containsCall)
                    callFreeMaximum = work;
            }

            _discardableWork.Add(node, new ExpressionWork(maximum, callFreeMaximum, containsCall));
        }

        return _discardableWork[expression];
    }

    internal Summary Get(IrBlock block)
    {
        if (_summaries.TryGetValue(block, out Summary? known))
            return known;

        RuntimeHelpers.EnsureSufficientExecutionStack();
        ImmutableHashSet<int> writes = ImmutableHashSet<int>.Empty;
        bool unknownEffects = false;
        int maxDiscardableWork = 0;
        int maxCallFreeWork = 0;
        foreach (IrStatement statement in block.Statements)
        {
            switch (statement)
            {
                case IrAssignmentStatement assignment:
                    writes = writes.Add(assignment.VariableId.Value);
                    IncludeExpression(assignment.Value);
                    break;
                case IrReturnStatement exit:
                    IncludeExpression(exit.Value);
                    break;
                case IrIfStatement branch:
                    IncludeExpression(branch.Condition);
                    IncludeBlock(branch.IfTrue);
                    if (branch.IfFalse != null)
                        IncludeBlock(branch.IfFalse);

                    break;
                case IrLoopStatement loop:
                    IncludeExpression(loop.Condition);
                    IncludeBlock(loop.Body);
                    break;
            }
        }

        Summary summary = new Summary(writes, unknownEffects, maxDiscardableWork, maxCallFreeWork);
        _summaries.Add(block, summary);
        return summary;

        void IncludeExpression(IrExpression expression)
        {
            unknownEffects = unknownEffects || !context.Reusable(expression);
            ExpressionWork work = MeasureWork(expression);
            maxDiscardableWork = Math.Max(maxDiscardableWork, work.Maximum);
            maxCallFreeWork = Math.Max(maxCallFreeWork, work.CallFreeMaximum);
        }

        void IncludeBlock(IrBlock child)
        {
            Summary childSummary = Get(child);
            // Extend the larger set so nested scopes can share their descendants' write sets.
            writes = writes.Count >= childSummary.Writes.Count ? writes.Union(childSummary.Writes) : childSummary.Writes.Union(writes);
            unknownEffects |= childSummary.HasUnknownEffects;
            maxDiscardableWork = Math.Max(maxDiscardableWork, childSummary.MaxDiscardableWork);
            maxCallFreeWork = Math.Max(maxCallFreeWork, childSummary.MaxCallFreeWork);
        }
    }

    private readonly record struct ExpressionWork(int Maximum, int CallFreeMaximum, bool ContainsCall);

    internal sealed record Summary(ImmutableHashSet<int> Writes, bool HasUnknownEffects, int MaxDiscardableWork, int MaxCallFreeWork)
    {
        internal int WorkBound(bool allowCalls) => allowCalls ? MaxDiscardableWork : MaxCallFreeWork;
    }
}