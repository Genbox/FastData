using System.Runtime.InteropServices;
using Genbox.FastData.Config.Analysis;
using Genbox.FastData.Generators.StringHash;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Internal.Analysis.Hashing;
using Genbox.FastData.Internal.Analysis.Properties;
using Genbox.FastData.Internal.Enums;
using Genbox.FastData.Internal.Helpers;
using Genbox.FastData.Internal.Misc;

namespace Genbox.FastData.Internal.Analysis.Analyzers;

using static HashCost;

/// <summary>Finds a hash in two independent steps: first the fewest fixed reads whose values tell the keys apart, then the cheapest mixing of those values that spreads them over the table.</summary>
/// <remarks>Builds IR for finalists and verifies their compiled hashes against the search results.</remarks>
internal sealed class ProjectionAnalyzer(StringKeyProperties props, ProjectionAnalyzerConfig config, Simulator sim, bool ignoreCase = false, HashData.CollisionLayout? selectionLayout = null) : IStringHashAnalyzer
{
    private const int MaxMultiplyCombines = 4;
    private const int XorShiftWork = 2 * OperationWeight;

    // More straight-line reads than this and a loop over the input is the smaller hash.
    private const int MaxCoverReads = 8;

    // Byte-aligned rotations first: they keep the bytes of two reads apart most often. Zero is a plain xor.
    private static readonly int[] Rotations = [0, 8, 16, 24, 32, 40, 48, 56, 5, 13, 29, 43];
    private static readonly int[] XorShifts = [32, 16, 24, 8, 40, 48, 56];
    private static readonly (ProjectionFinalizer Finalizer, int Work)[] FinalizerWork =
    [
        (ProjectionFinalizer.None, 0),
        (ProjectionFinalizer.XorShift, XorShiftWork),
        (ProjectionFinalizer.MultiplyFold, MultiplyWeight + (2 * OperationWeight)),
        (ProjectionFinalizer.FoldMultiplyFold, MultiplyWeight + (4 * OperationWeight)),
        (ProjectionFinalizer.Avalanche, (2 * MultiplyWeight) + (6 * OperationWeight))
    ];

    public bool IsAppropriate()
    {
        if (config.MaxReads < 0 || config.MaxPositions < 1 || config.MaxMultipliers < 0)
            throw new InvalidOperationException("ProjectionAnalyzerConfig values must not be negative, and MaxPositions must be at least 1.");

        bool canRead = config.MaxReads > 0 && props.LengthData.MinByteLength >= sim.UnitSize;
        bool canUseLength = config.IncludeLength && props.LengthData.MinByteLength != props.LengthData.MaxByteLength;
        return sim.EncodedData.Length > 0 && (canRead || canUseLength || config.IncludeWholeInput);
    }

    public IEnumerable<Candidate> GetCandidates(ReadOnlySpan<string> data)
    {
        byte[][] keys = sim.EncodedData;
        List<ProjectionRead?> reads = GetCandidateReads();

        if (reads.Count == 0)
        {
            if (config.IncludeWholeInput)
                return [CreateWholeInputCandidate()];

            return [];
        }

        // Columns come back in the order they were picked, so every prefix is the best selection of its size the search found.
        Grouping grouping = new Grouping(keys.Length);
        List<(Column Column, int Distinct)> picks = SelectColumns(reads, keys, grouping);
        List<Column> greedy = picks.ConvertAll(static pick => pick.Column);
        int distinct = picks[^1].Distinct;
        List<Column> complete = Prune(greedy, distinct, grouping);
        ulong[] scratch = new ulong[keys.Length];
        ulong[] combined = new ulong[keys.Length];
        List<Candidate> candidates = new List<Candidate>(8);

        // The complete selection goes first, so it wins ties wherever candidate order decides.
        AddCandidates(complete, distinct, candidates, combined, scratch);

        // A table that cannot be perfect anyway can be served just as well by fewer reads, so the shorter selections compete too.
        for (int count = greedy.Count - 1; count >= 1; count--)
        {
            greedy.RemoveAt(count);
            AddCandidates(greedy, picks[count - 1].Distinct, candidates, combined, scratch);
        }

        // The fixed reads left some keys looking identical, so every byte has to take part.
        if (config.IncludeWholeInput && distinct < keys.Length)
        {
            List<Column>? cover = BuildCover(keys);

            if (cover == null)
                candidates.Add(CreateWholeInputCandidate());
            else
                AddCandidates(cover, grouping.CountDistinct(cover), candidates, combined, scratch);
        }

        return candidates;
    }

    /// <summary>Builds straight-line reads that together touch every byte of every key, or returns null when the key lengths do not allow that in a few reads.</summary>
    /// <remarks>
    /// Blocks from the start cover the shortest key and blocks from the end cover what longer keys add. Reads from both ends must stay inside the shortest key, so this works when the longest key is at most twice the block-aligned length of the shortest. The length takes part when it varies,
    /// because overlapping blocks alone cannot tell "aaaa" from "aaaaa".
    /// </remarks>
    private List<Column>? BuildCover(byte[][] keys)
    {
        int minLength = props.LengthData.MinByteLength;
        int maxLength = props.LengthData.MaxByteLength;

        if (minLength < sim.UnitSize)
            return null;

        int size = GetReadSize(minLength);
        int leftBlocks = minLength / size;
        int rightBlocks = (((maxLength - (leftBlocks * size)) + size) - 1) / size;

        if (rightBlocks > leftBlocks || leftBlocks + rightBlocks > MaxCoverReads)
            return null;

        List<Column> cover = new List<Column>(leftBlocks + rightBlocks + 1);

        for (int i = 0; i < leftBlocks; i++)
            cover.Add(CreateColumn(keys, new ProjectionRead(Alignment.Left, i * size, size)));

        for (int i = 0; i < rightBlocks; i++)
            cover.Add(CreateColumn(keys, new ProjectionRead(Alignment.Right, i * size, size)));

        if (minLength != maxLength)
            cover.Add(CreateColumn(keys, null));

        return cover;
    }

    private Candidate CreateWholeInputCandidate()
    {
        WholeInputStringHash hash = new WholeInputStringHash(ignoreCase);
        return sim.Run(hash, program => FitnessHelper.CalculateFitness(props, WholeInputStringHash.Segment, program));
    }

    private void AddCandidates(List<Column> selected, int distinct, List<Candidate> candidates, ulong[] combined, ulong[] scratch)
    {
        // The hash folds the reads first and the length last.
        List<ProjectionRead> reads = new List<ProjectionRead>(selected.Count);
        List<ulong[]> values = new List<ulong[]>(selected.Count);
        Column? lengthColumn = null;

        foreach (Column column in selected)
        {
            if (column.Read == null)
            {
                lengthColumn = column;
                continue;
            }

            reads.Add(column.Read.Value);
            values.Add(column.Values);
        }

        if (lengthColumn != null)
            values.Add(lengthColumn.Values);

        // Identical tuples always collide, and no layout can occupy more buckets than it has slots.
        int maxOccupied = selectionLayout is {} configured ? Math.Min(distinct, Math.Max(configured.BaseSize, configured.RoundedSize)) : distinct;
        int collisionFloor = combined.Length - maxOccupied;
        (ProjectionCombine combine, ulong combineParameter) = SelectCombine(values, distinct, combined, scratch);
        int combines = values.Count - 1;
        Combination primary = new Combination(combine, combineParameter, CombineWork(combine, combineParameter) * combines, CountCollisions(combined), combined);
        Combination? alternate = null;
        Combination? cheapOnly = null;

        if (selectionLayout != null && combines > 0 && primary.Collisions > 0)
        {
            primary = primary with { CheapShift = FindFinalizer(ProjectionFinalizer.XorShift, combined, scratch, primary.Collisions, collisionFloor) };
            (alternate, cheapOnly) = SelectAlternates(values, primary, scratch, collisionFloor);
        }

        int readBytes = 0;

        foreach (ProjectionRead read in reads)
            readBytes += read.Size;

        ArraySegment segment = new ArraySegment(0, readBytes, Alignment.Left);
        ProjectionRead[] readArray = reads.ToArray();

        foreach (Finalist finalist in SelectFinalists(primary, alternate, cheapOnly, scratch, collisionFloor))
        {
            ProjectionStringHash hash = new ProjectionStringHash(readArray, lengthColumn != null, finalist.Combine.Kind, finalist.Combine.Parameter, finalist.Finalizer, finalist.Parameter, ignoreCase, sim.UnitSize);
            ApplyFinalizer(finalist.Finalizer, finalist.Parameter, finalist.Combine.HashCodes, scratch);
            Candidate candidate = sim.RunVerified(hash, scratch, program => FitnessHelper.CalculateFitness(props, segment, program));

            if (selectionLayout is {} layout)
                sim.RememberCollisions(candidate, layout, finalist.Collisions);

            candidates.Add(candidate);
        }
    }

    private List<ProjectionRead?> GetCandidateReads()
    {
        int minLength = props.LengthData.MinByteLength;
        bool lengthsVary = minLength != props.LengthData.MaxByteLength;
        int unitSize = sim.UnitSize;
        List<ProjectionRead?> reads = new List<ProjectionRead?>();

        // The length is listed first: it costs no memory access, so it wins ties against a read.
        if (config.IncludeLength && lengthsVary)
            reads.Add(null);

        if (config.MaxReads == 0 || minLength < unitSize)
            return reads;

        int size = GetReadSize(minLength);
        int last = minLength - size;
        int stride = Math.Max(unitSize, size / 2);
        List<int> offsets = new List<int>();

        for (int offset = 0; offset < last && offsets.Count < config.MaxPositions - 1; offset += stride)
            offsets.Add(offset);

        offsets.Add(last);

        foreach (int offset in offsets)
            reads.Add(new ProjectionRead(Alignment.Left, offset, size));

        // With equal lengths a right-aligned read is the same read as a left-aligned one.
        if (lengthsVary)
        {
            foreach (int offset in offsets)
                reads.Add(new ProjectionRead(Alignment.Right, offset, size));
        }

        return reads;
    }

    private Column CreateColumn(byte[][] keys, ProjectionRead? read)
    {
        ulong[] values = new ulong[keys.Length];

        for (int i = 0; i < keys.Length; i++)
            values[i] = ReadColumnValue(keys[i], read);

        return new Column(read, values);
    }

    private ulong ReadColumnValue(byte[] key, ProjectionRead? read) => read is ProjectionRead fixedRead ? ProjectionStringHash.ReadValue(key, key.Length, fixedRead, ignoreCase) : (ulong)key.Length;

    /// <summary>Selects columns that distinguish ambiguous keys and tracks distinct tuples.</summary>
    private List<(Column Column, int Distinct)> SelectColumns(List<ProjectionRead?> candidates, byte[][] keys, Grouping grouping)
    {
        int count = keys.Length;
        int[] unresolved = new int[count];
        int unresolvedCount = count > 1 ? count : 0;
        int groupCount = 1;
        int distinct = 1;

        for (int i = 0; i < count; i++)
            unresolved[i] = i;

        List<(Column Column, int Distinct)> selected = new List<(Column, int)>();
        HashSet<(int, ulong)> seen = new HashSet<(int, ulong)>();
        List<int> sizes = new List<int>();
        bool[] used = new bool[candidates.Count];
        int reads = 0;

        while (unresolvedCount > 0)
        {
            int bestIndex = -1;
            int bestCount = groupCount;

            for (int c = 0; c < candidates.Count; c++)
            {
                ProjectionRead? read = candidates[c];

                if (used[c] || (read != null && reads >= config.MaxReads))
                    continue;

                seen.Clear();

                for (int i = 0; i < unresolvedCount; i++)
                {
                    int index = unresolved[i];
                    seen.Add((grouping[index], ReadColumnValue(keys[index], read)));
                }

                if (seen.Count <= bestCount)
                    continue;

                bestIndex = c;
                bestCount = seen.Count;

                // Later candidates can only tie once each unresolved key has its own group.
                if (bestCount == unresolvedCount)
                    break;
            }

            // No remaining column separates any of the ambiguous keys.
            if (bestIndex == -1)
                break;

            Column best = CreateColumn(keys, candidates[bestIndex]);
            distinct += bestCount - groupCount;
            selected.Add((best, distinct));

            if (bestCount == unresolvedCount)
                break;

            used[bestIndex] = true;
            if (best.Read != null)
                reads++;

            grouping.StartColumn();
            sizes.Clear();

            for (int i = 0; i < unresolvedCount; i++)
            {
                int index = unresolved[i];
                int id = grouping.Refine(index, best.Values[index]);

                if (id == sizes.Count)
                    sizes.Add(0);

                sizes[id]++;
            }

            // Keys that are alone in their group stay distinct whatever is added later.
            int remaining = 0;

            for (int i = 0; i < unresolvedCount; i++)
            {
                int index = unresolved[i];

                if (sizes[grouping[index]] > 1)
                    unresolved[remaining++] = index;
            }

            unresolvedCount = remaining;
            groupCount = 0;

            foreach (int size in sizes)
            {
                if (size > 1)
                    groupCount++;
            }
        }

        if (selected.Count == 0)
            selected.Add((CreateColumn(keys, candidates[0]), distinct));

        return selected;
    }

    private (Combination? Alternate, Combination? CheapOnly) SelectAlternates(List<ulong[]> values, Combination primary, ulong[] scratch, int collisionFloor)
    {
        Combination bestBare = primary;
        Combination bestCheap = primary;
        ulong[]? hashCodes = null;

        foreach ((ProjectionCombine kind, ulong parameter) in GetCombines())
        {
            if (kind == primary.Kind && parameter == primary.Parameter)
                continue;

            int work = CombineWork(kind, parameter) * (values.Count - 1);
            (int Collisions, int Work) bestPossible = (collisionFloor, work);
            (int Collisions, int Work) bestCheapRank = CheapQuality(bestCheap);
            if (bestPossible.CompareTo((bestBare.Collisions, bestBare.Work)) >= 0 && bestPossible.CompareTo(bestCheapRank) >= 0)
                continue;

            hashCodes ??= new ulong[scratch.Length];
            ApplyCombine(values, kind, parameter, hashCodes);
            int collisions = CountCollisions(hashCodes);

            // A shift has to justify its extra work. The full ladder can evaluate it later if this becomes the bare alternate.
            FinalizerScore? shift = null;
            if (collisions > collisionFloor && (collisionFloor, work + XorShiftWork).CompareTo(bestCheapRank) < 0)
                shift = FindFinalizer(ProjectionFinalizer.XorShift, hashCodes, scratch, collisions, collisionFloor);

            Combination option = new Combination(kind, parameter, work, collisions, hashCodes, shift);
            if ((collisions, work).CompareTo((bestBare.Collisions, bestBare.Work)) < 0)
                bestBare = option;

            if (CheapQuality(option).CompareTo(bestCheapRank) < 0)
                bestCheap = option;
        }

        if (hashCodes == null)
            return (null, null);

        // Run the full finalizer search for the best bare alternate. Other combines compete on cheap results.
        Combination? alternate = SameCombine(bestBare, primary) ? null : Restore(bestBare, hashCodes);
        Combination? cheapOnly = null;
        if (!SameCombine(bestCheap, primary) && !SameCombine(bestCheap, bestBare))
            cheapOnly = Restore(bestCheap, alternate == null ? hashCodes : new ulong[scratch.Length]);

        return (alternate, cheapOnly);

        Combination Restore(Combination combine, ulong[] target)
        {
            ApplyCombine(values, combine.Kind, combine.Parameter, target);
            return combine with { HashCodes = target };
        }

        static bool SameCombine(Combination left, Combination right) => left.Kind == right.Kind && left.Parameter == right.Parameter;
    }

    // Run the full ladder for at most two combines. Let the extra cheap probe compete in the same work order.
    private List<Finalist> SelectFinalists(Combination primary, Combination? alternate, Combination? cheapOnly, ulong[] scratch, int collisionFloor)
    {
        int rungCount = (FinalizerWork.Length * (alternate == null ? 1 : 2)) + (cheapOnly == null ? 0 : 2);
        List<(Combination Combine, ProjectionFinalizer Finalizer, int Work)> rungs = new List<(Combination, ProjectionFinalizer, int)>(rungCount);

        foreach ((ProjectionFinalizer finalizer, int work) in FinalizerWork)
        {
            rungs.Add((primary, finalizer, primary.Work + work));
            if (alternate is {} other)
                rungs.Add((other, finalizer, other.Work + work));
        }

        if (cheapOnly is {} probe)
        {
            rungs.Add((probe, ProjectionFinalizer.None, probe.Work));
            rungs.Add((probe, ProjectionFinalizer.XorShift, probe.Work + XorShiftWork));
        }

        List<Finalist> picks = new List<Finalist>(FinalizerWork.Length);
        int best = int.MaxValue;

        foreach ((Combination combine, ProjectionFinalizer finalizer, int work) in rungs.OrderBy(static rung => rung.Work))
        {
            FinalizerScore score = finalizer switch
            {
                ProjectionFinalizer.None => new FinalizerScore(0, combine.Collisions),
                ProjectionFinalizer.XorShift when combine.CheapShift is {} cached => cached,
                _ => FindFinalizer(finalizer, combine.HashCodes, scratch, best, collisionFloor)
            };

            if (score.Collisions >= best)
                continue;

            Finalist finalist = new Finalist(combine, finalizer, score.Parameter, work, score.Collisions);
            if (picks.Count > 0 && picks[^1].Work == work)
                picks[^1] = finalist;
            else
                picks.Add(finalist);

            best = score.Collisions;

            if (best == collisionFloor)
            {
                // The relative collision tolerance cannot admit an imperfect hash once the layout is perfect.
                if (best == 0 && selectionLayout != null && picks.Count > 1)
                    picks.RemoveRange(0, picks.Count - 1);

                break;
            }
        }

        return picks;
    }

    private FinalizerScore FindFinalizer(ProjectionFinalizer finalizer, ulong[] combined, ulong[] scratch, int maxCollisions, int collisionFloor)
    {
        FinalizerScore best = new FinalizerScore(0, maxCollisions);
        if (maxCollisions == collisionFloor)
            return best;

        foreach (ulong option in FinalizerParameters(finalizer))
        {
            ApplyFinalizer(finalizer, option, combined, scratch);
            int collisions = CountCollisions(scratch);
            if (collisions >= best.Collisions)
                continue;

            best = new FinalizerScore(option, collisions);
            if (collisions == collisionFloor)
                break;
        }

        return best;
    }

    private IEnumerable<ulong> FinalizerParameters(ProjectionFinalizer finalizer) => finalizer switch
    {
        ProjectionFinalizer.XorShift => XorShifts.Select(static shift => (ulong)shift),
        ProjectionFinalizer.MultiplyFold or ProjectionFinalizer.FoldMultiplyFold => Enumerable.Range(0, config.MaxMultipliers).Select(GetMultiplier),
        ProjectionFinalizer.Avalanche => [0UL],
        _ => throw new InvalidOperationException($"No parameters to search for {finalizer}.")
    };

    private int CountCollisions(ReadOnlySpan<ulong> hashCodes) => selectionLayout is {} layout ? layout.Measure(hashCodes).Collisions : sim.CountCollisions(hashCodes);

    // A wider read covers every narrower read inside it at the same cost, so only the widest read that fits the shortest key is used.
    private static int GetReadSize(int minLength)
    {
        int size = 8;

        while (size > minLength)
            size >>= 1;

        return size;
    }

    /// <summary>Drops columns that later picks made redundant.</summary>
    private static List<Column> Prune(List<Column> greedy, int distinct, Grouping grouping)
    {
        if (greedy.Count == 1)
            return greedy;

        List<Column> selected = new List<Column>(greedy);

        // The last pick strictly increased the distinct count over its prefix and so cannot be redundant.
        for (int i = selected.Count - 2; i >= 0; i--)
        {
            Column removed = selected[i];
            selected.RemoveAt(i);

            if (grouping.CountDistinct(selected) != distinct)
                selected.Insert(i, removed);
        }

        return selected;
    }

    /// <summary>Picks the cheapest combine that keeps the distinct value tuples distinct as 64-bit values, and leaves those values in <paramref name="combined" />.</summary>
    private static (ProjectionCombine Combine, ulong Parameter) SelectCombine(List<ulong[]> values, int targetDistinct, ulong[] combined, ulong[] scratch)
    {
        if (values.Count == 1)
        {
            values[0].CopyTo(combined, 0);
            return (ProjectionCombine.XorRotate, 0);
        }

        (ProjectionCombine Combine, ulong Parameter) best = (ProjectionCombine.XorRotate, 0);
        int bestDistinct = -1;

        foreach ((ProjectionCombine Combine, ulong Parameter) option in GetCombines())
        {
            ApplyCombine(values, option.Combine, option.Parameter, combined);
            int distinct = CountDistinctValues(combined, scratch);

            if (distinct > bestDistinct)
            {
                best = option;
                bestDistinct = distinct;
            }

            if (distinct == targetDistinct)
                break;
        }

        ApplyCombine(values, best.Combine, best.Parameter, combined);
        return best;
    }

    private static (int Collisions, int Work) CheapQuality(Combination combine) => combine.CheapShift is {} shift && shift.Collisions < combine.Collisions ? (shift.Collisions, combine.Work + XorShiftWork) : (combine.Collisions, combine.Work);

    // Rotating emits two shifts and an OR before the XOR.
    private static int CombineWork(ProjectionCombine kind, ulong parameter) => kind switch
    {
        ProjectionCombine.XorRotate when parameter == 0 => OperationWeight,
        ProjectionCombine.XorRotate => 4 * OperationWeight,
        ProjectionCombine.MultiplyXor => MultiplyWeight + OperationWeight,
        _ => throw new InvalidOperationException($"Unsupported combine: {kind}.")
    };

    private static IEnumerable<(ProjectionCombine Combine, ulong Parameter)> GetCombines()
    {
        foreach (int rotation in Rotations)
            yield return (ProjectionCombine.XorRotate, (ulong)rotation);

        for (int i = 0; i < MaxMultiplyCombines; i++)
            yield return (ProjectionCombine.MultiplyXor, GetMultiplier(i));
    }

    private static void ApplyCombine(List<ulong[]> values, ProjectionCombine combine, ulong parameter, ulong[] combined)
    {
        values[0].CopyTo(combined, 0);

        for (int v = 1; v < values.Count; v++)
        {
            ulong[] column = values[v];

            for (int i = 0; i < combined.Length; i++)
                combined[i] = ProjectionStringHash.Combine(combine, parameter, combined[i], column[i]);
        }
    }

    private static int CountDistinctValues(ulong[] values, ulong[] scratch)
    {
        values.CopyTo(scratch, 0);
        Array.Sort(scratch);
        int distinct = 1;

        for (int i = 1; i < scratch.Length; i++)
        {
            if (scratch[i] != scratch[i - 1])
                distinct++;
        }

        return distinct;
    }

    private static void ApplyFinalizer(ProjectionFinalizer finalizer, ulong parameter, ulong[] combined, ulong[] target)
    {
        for (int i = 0; i < combined.Length; i++)
            target[i] = ProjectionStringHash.Finish(finalizer, parameter, combined[i]);
    }

    /// <summary>A fixed sequence of odd 64-bit constants (SplitMix64), so repeated runs try the same multipliers in the same order.</summary>
    private static ulong GetMultiplier(int index)
    {
        unchecked
        {
            ulong z = (ulong)(index + 1) * 0x9E3779B97F4A7C15;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
            return (z ^ (z >> 31)) | 1;
        }
    }

    private sealed class Column(ProjectionRead? read, ulong[] values)
    {
        internal ProjectionRead? Read { get; } = read;
        internal ulong[] Values { get; } = values;
    }

    private sealed class Grouping(int count)
    {
        private readonly int[] _groups = new int[count];
        private readonly Dictionary<(int, ulong), int> _ids = new Dictionary<(int, ulong), int>();

        internal int this[int index] => _groups[index];

        internal void StartColumn() => _ids.Clear();

        internal int Refine(int index, ulong value)
        {
            ref int id = ref CollectionsMarshal.GetValueRefOrAddDefault(_ids, (_groups[index], value), out bool exists);
            if (!exists)
                id = _ids.Count - 1;

            _groups[index] = id;
            return id;
        }

        internal int CountDistinct(List<Column> columns)
        {
            Array.Clear(_groups);

            foreach (Column column in columns)
            {
                StartColumn();

                for (int i = 0; i < _groups.Length; i++)
                    Refine(i, column.Values[i]);
            }

            return _ids.Count;
        }
    }

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct Combination(ProjectionCombine Kind, ulong Parameter, int Work, int Collisions, ulong[] HashCodes, FinalizerScore? CheapShift = null);

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct FinalizerScore(ulong Parameter, int Collisions);

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct Finalist(Combination Combine, ProjectionFinalizer Finalizer, ulong Parameter, int Work, int Collisions);
}