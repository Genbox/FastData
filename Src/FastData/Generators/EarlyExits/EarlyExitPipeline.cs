using System.Diagnostics.CodeAnalysis;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.EarlyExits.Abstracts;
using Genbox.FastData.Generators.EarlyExits.Exits;

namespace Genbox.FastData.Generators.EarlyExits;

/// <summary>Provides the combination and reduction pipeline steps for early exit processing.</summary>
internal static class EarlyExitPipeline
{
    /// <summary>Builds an automatic plan with key-only exits first.</summary>
    internal static EarlyExitPlan CreatePlan(IEnumerable<IEarlyExit> mandatory, ReadOnlySpan<IEarlyExit> analysis, bool optimize)
    {
        List<IEarlyExit> exits = CombineAndDedup(mandatory, analysis);
        if (optimize)
            Optimize(exits);

        IEarlyExit[] ordered = new IEarlyExit[exits.Count];
        int index = 0;

        foreach (IEarlyExit exit in exits)
        {
            if (!exit.RequiresHash)
                ordered[index++] = exit;
        }

        foreach (IEarlyExit exit in exits)
        {
            if (exit.RequiresHash)
                ordered[index++] = exit;
        }

        return new EarlyExitPlan(ordered, optimize);
    }

    /// <summary>Merges mandatory and analysis exits in order, keeping the first of any duplicates.</summary>
    internal static List<IEarlyExit> CombineAndDedup(IEnumerable<IEarlyExit> mandatory, ReadOnlySpan<IEarlyExit> analysis)
    {
        List<IEarlyExit> exits = new List<IEarlyExit>(8);

        foreach (IEarlyExit exit in mandatory)
            AddExit(exits, exit);

        foreach (IEarlyExit exit in analysis)
            AddExit(exits, exit);

        return exits;

        static void AddExit(List<IEarlyExit> exits, IEarlyExit exit)
        {
            for (int i = 0; i < exits.Count; i++)
            {
                //All exits are records, and as such, have value equality
                if (EqualityComparer<IEarlyExit>.Default.Equals(exit, exits[i]))
                    return;
            }

            exits.Add(exit);
        }
    }

    /// <summary>Optimizes early exits by reducing their number and increasing their strength.</summary>
    internal static void Optimize(List<IEarlyExit> exits)
    {
        Reduce(exits);
        MergeLengthBounds(exits);
        MergeUnitAtBounds(exits);
        MergeNumericBounds(exits);
        return;

        // Removes early exits that are strictly weaker than another exit in the list.
        static void Reduce(List<IEarlyExit> exits)
        {
            for (int i = exits.Count - 1; i >= 0; i--)
            {
                IEarlyExit current = exits[i];

                for (int j = exits.Count - 1; j >= 0; j--)
                {
                    if (i == j)
                        continue;

                    if (!current.IsWorseThan(exits[j]))
                        continue;

                    // A length prerequisite can guard a fixed-position read before the stronger check.
                    if (current is LengthLessThanEarlyExit && j > i)
                    {
                        exits[i] = exits[j];
                        exits.RemoveAt(j);
                    }
                    else
                        exits.RemoveAt(i);

                    break;
                }
            }
        }
    }

    [SuppressMessage("Usage", "SS057:Collection manipulated during traversal", Justification = "The loops return right after the merge changes the list.")]
    private static void MergeNumericBounds(List<IEarlyExit> exits)
    {
        for (int i = 0; i < exits.Count; i++)
        {
            if (exits[i] is not INumericLowerBound lower)
                continue;

            for (int j = 0; j < exits.Count; j++)
            {
                IEarlyExit? merged = lower.Merge(exits[j]);
                if (merged == null)
                    continue;

                int first = Math.Min(i, j);
                int second = Math.Max(i, j);
                exits.RemoveAt(second);
                exits[first] = merged;
                return;
            }
        }
    }

    private static void MergeLengthBounds(List<IEarlyExit> exits)
    {
        LengthLessThanEarlyExit? lt = null;
        int ltIdx = -1;

        LengthGreaterThanEarlyExit? gt = null;
        int gtIdx = -1;

        for (int i = 0; i < exits.Count; i++)
        {
            switch (exits[i])
            {
                case LengthLessThanEarlyExit a:
                    lt = a;
                    ltIdx = i;
                    break;
                case LengthGreaterThanEarlyExit b:
                    gt = b;
                    gtIdx = i;
                    break;
            }
        }

        if (lt == null || gt == null)
            return;

        int first = Math.Min(ltIdx, gtIdx);
        int second = Math.Max(ltIdx, gtIdx);

        // Remove the later index first so the earlier index remains valid.
        exits.RemoveAt(second);
        exits[first] = new LengthOutOfRangeEarlyExit(lt.Value, gt.Value);
    }

    private static void MergeUnitAtBounds(List<IEarlyExit> exits)
    {
        // Merge UnitAtLessThan/UnitAtGreaterThan pairs with the same offset.
        // There can be pairs for offset 0 and offset -1.
        for (int i = exits.Count - 1; i >= 0; i--)
        {
            if (exits[i] is not UnitAtLessThanEarlyExit lt)
                continue;

            for (int j = exits.Count - 1; j >= 0; j--)
            {
                if (i == j)
                    continue;

                if (exits[j] is not UnitAtGreaterThanEarlyExit gt || gt.Offset != lt.Offset)
                    continue;

                UnitAtOutOfRangeEarlyExit compound = new UnitAtOutOfRangeEarlyExit(lt.Value, gt.Value, lt.Offset);

                int first = Math.Min(i, j);
                int second = Math.Max(i, j);
                exits.RemoveAt(second);
                exits[first] = compound;

                // Restart since indices changed.
                i = exits.Count;
                break;
            }
        }
    }
}