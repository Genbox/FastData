using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Visiting;

namespace Genbox.FastData.Library.Ir.Optimization;

using static IrFactory;

internal static class IrFixedLengthHash
{
    private const int MaxByteLength = 32;

    internal static IrProgram Rewrite(IrProgram program, IrOptimizerOptions options, IrFunctionId lookupId, IrFunctionId hashId)
    {
        IrFunction finder = program.Resolve(lookupId);
        IReadOnlyList<IrStatement> statements = finder.Body.Statements;

        for (int i = 0; i < statements.Count; i++)
        {
            // Frontend lookups compute the imported hash once and reuse the stored result.
            if (statements[i] is not IrAssignmentStatement
                {
                    Value: IrFunctionCallExpression { Arguments: [IrVariableExpression key, IrI32Literal { Value: > 0 and <= MaxByteLength } length] } call
                } assignment || call.FunctionId != hashId)
                continue;

            IrFunction hash = program.Resolve(hashId);
            if (hash.ReturnType != IrType.U64 || hash.Parameters is not [IrVariable text, IrVariable byteLength] || text.Type != IrType.String || byteLength.Type != IrType.I32 || CountCalls(program, hashId) != 1)
                return program;

            // Keeping the former length parameter as the first local preserves all variable IDs in the copy.
            IrFunction clone = new IrFunction("HashFixedLength", hash.ReturnType, [text], [byteLength, .. hash.Locals], new IrBlock([Assign(new IrVariableId(1, IrType.I32), length), .. hash.Body.Statements]));
            IrOptimizationContext context = new IrOptimizationContext(options, program.TextEncoding, program);
            IrFunction constant = new IrFunctionOptimizer(context, clone).Optimize();
            IrFunction seeded = IrCountedLoopExit.Seed(constant);
            if (ReferenceEquals(seeded, constant))
                return program;

            IrFunction specialized = new IrFunctionOptimizer(context, seeded).Optimize();
            if (CountBranches(specialized) >= CountBranches(constant))
                return program;

            IrFunctionId specializedId = new IrFunctionId(program.Callables.Count, specialized.ReturnType);
            IrStatement[] rewritten = statements.ToArray();
            rewritten[i] = Assign(assignment.VariableId, Call(specializedId, key));
            IrCallable[] callables = [.. program.Callables, specialized];
            callables[lookupId.Value] = new IrFunction(finder.Name, finder.ReturnType, finder.Parameters, finder.Locals, new IrBlock(rewritten));
            return new IrProgram(callables, program.Data, program.Records, program.TextEncoding);
        }

        return program;
    }

    private static int CountCalls(IrProgram program, IrFunctionId target)
    {
        CostVisitor references = new CostVisitor(target);

        foreach (IrCallable callable in program.Callables)
        {
            if (callable is IrFunction function)
                references.Visit(function);
        }

        return references.Calls;
    }

    private static int CountBranches(IrFunction function)
    {
        CostVisitor visitor = new CostVisitor(null);
        visitor.Visit(function);
        return visitor.Branches;
    }

    private sealed class CostVisitor(IrFunctionId? target) : IrWalker
    {
        public int Calls { get; private set; }
        public int Branches { get; private set; }

        public override void VisitCall(IrFunctionCallExpression call)
        {
            if (call.FunctionId == target)
                Calls++;

            base.VisitCall(call);
        }

        public override void VisitIf(IrIfStatement branch)
        {
            Branches++;
            base.VisitIf(branch);
        }
    }
}