using Genbox.FastData.Config.Analysis;
using Genbox.FastData.Generators.StringHash;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Internal.Analysis.Properties;
using Genbox.FastData.Internal.Enums;
using Genbox.FastData.Internal.Helpers;
using Genbox.FastData.Internal.Misc;

namespace Genbox.FastData.Internal.Analysis.Analyzers;

/// <summary>Finds a hash in two independent steps: first the fewest fixed reads whose values tell the keys apart, then the cheapest mixing of those values that spreads them over the table.</summary>
/// <remarks>Each read is extracted once into a column of values, so the search runs over plain arrays and compiles nothing. Only the returned candidates are built as IR, and their compiled hash codes must equal the values the search computed.</remarks>
internal sealed class ProjectionAnalyzer(StringKeyProperties props, ProjectionAnalyzerConfig config, Simulator sim, bool ignoreCase = false) : IStringHashAnalyzer
{
    private const int MaxMultiplyCombines = 4;

    // More straight-line reads than this and a loop over the input is the smaller hash.
    private const int MaxCoverReads = 8;

    // Byte-aligned rotations first: they keep the bytes of two reads apart most often. Zero is a plain xor.
    private static readonly int[] Rotations = [0, 8, 16, 24, 32, 40, 48, 56, 5, 13, 29, 43];
    private static readonly int[] XorShifts = [32, 16, 24, 8, 40, 48, 56];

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
        List<Column> columns = BuildColumns(keys);

        if (columns.Count == 0)
        {
            if (config.IncludeWholeInput)
                return [CreateWholeInputCandidate()];

            return [];
        }

        // Columns come back in the order they were picked, so every prefix is the best selection of its size the search found.
        List<Column> greedy = SelectColumns(columns, keys.Length);
        List<Column> complete = Prune(greedy, keys.Length);
        ulong[] scratch = new ulong[keys.Length];
        ulong[] combined = new ulong[keys.Length];
        List<Candidate> candidates = new List<Candidate>(8);

        // The complete selection goes first, so it wins ties wherever candidate order decides.
        AddCandidates(complete, candidates, combined, scratch);

        // A table that cannot be perfect anyway can be served just as well by fewer reads, so the shorter selections compete too.
        for (int count = greedy.Count - 1; count >= 1; count--)
        {
            List<Column> prefix = greedy.GetRange(0, count);

            if (!SameColumns(prefix, complete))
                AddCandidates(prefix, candidates, combined, scratch);
        }

        // The fixed reads left some keys looking identical, so every byte has to take part.
        if (config.IncludeWholeInput && CountDistinct(complete, keys.Length) < keys.Length)
        {
            List<Column>? cover = BuildCover(keys);

            if (cover == null)
                candidates.Add(CreateWholeInputCandidate());
            else
                AddCandidates(cover, candidates, combined, scratch);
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
            cover.Add(CreateLengthColumn(keys));

        return cover;
    }

    private Candidate CreateWholeInputCandidate()
    {
        WholeInputStringHash hash = new WholeInputStringHash(ignoreCase);
        return sim.Run(hash, program => FitnessHelper.CalculateFitness(props, WholeInputStringHash.Segment, program));
    }

    // A wider read covers every narrower read inside it at the same cost, so only the widest read that fits the shortest key is used.
    private static int GetReadSize(int minLength)
    {
        int size = 8;

        while (size > minLength)
            size >>= 1;

        return size;
    }

    private static Column CreateLengthColumn(byte[][] keys)
    {
        ulong[] lengths = new ulong[keys.Length];

        for (int i = 0; i < keys.Length; i++)
            lengths[i] = (ulong)keys[i].Length;

        return new Column(null, lengths);
    }

    private void AddCandidates(List<Column> selected, List<Candidate> candidates, ulong[] combined, ulong[] scratch)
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

        (ProjectionCombine combine, ulong combineParameter) = SelectCombine(values, CountDistinct(selected, combined.Length), combined, scratch);

        int readBytes = 0;

        foreach (ProjectionRead read in reads)
            readBytes += read.Size;

        ArraySegment segment = new ArraySegment(0, readBytes, Alignment.Left);
        ProjectionRead[] readArray = reads.ToArray();

        foreach ((ProjectionFinalizer finalizer, ulong parameter, ulong[] hashCodes) in SelectFinalizers(combined, scratch))
        {
            ProjectionStringHash hash = new ProjectionStringHash(readArray, lengthColumn != null, combine, combineParameter, finalizer, parameter, ignoreCase, sim.UnitSize);
            Candidate candidate = sim.Run(hash, program => FitnessHelper.CalculateFitness(props, segment, program));

            // The search evaluated the hash over columns. The emitted IR is the source of truth, so it has to agree for every key.
            if (!sim.GetHashCodes(candidate).AsSpan().SequenceEqual(hashCodes))
                throw new InvalidOperationException("The projection hash program does not produce the hash codes the search computed.");

            candidates.Add(candidate);
        }
    }

    private static bool SameColumns(List<Column> left, List<Column> right)
    {
        if (left.Count != right.Count)
            return false;

        foreach (Column column in left)
        {
            bool found = false;

            foreach (Column other in right)
                found |= ReferenceEquals(column, other);

            if (!found)
                return false;
        }

        return true;
    }

    private List<Column> BuildColumns(byte[][] keys)
    {
        int minLength = props.LengthData.MinByteLength;
        bool lengthsVary = minLength != props.LengthData.MaxByteLength;
        int unitSize = sim.UnitSize;
        List<Column> columns = new List<Column>();

        // The length is listed first: it costs no memory access, so it wins ties against a read.
        if (config.IncludeLength && lengthsVary)
            columns.Add(CreateLengthColumn(keys));

        if (config.MaxReads == 0 || minLength < unitSize)
            return columns;

        int size = GetReadSize(minLength);
        int last = minLength - size;
        int stride = Math.Max(unitSize, size / 2);
        List<int> offsets = new List<int>();

        for (int offset = 0; offset < last && offsets.Count < config.MaxPositions - 1; offset += stride)
            offsets.Add(offset);

        offsets.Add(last);

        foreach (int offset in offsets)
            columns.Add(CreateColumn(keys, new ProjectionRead(Alignment.Left, offset, size)));

        // With equal lengths a right-aligned read is the same read as a left-aligned one.
        if (lengthsVary)
        {
            foreach (int offset in offsets)
                columns.Add(CreateColumn(keys, new ProjectionRead(Alignment.Right, offset, size)));
        }

        return columns;
    }

    private Column CreateColumn(byte[][] keys, ProjectionRead read)
    {
        ulong[] values = new ulong[keys.Length];

        for (int i = 0; i < keys.Length; i++)
            values[i] = ProjectionStringHash.ReadValue(keys[i], keys[i].Length, read, ignoreCase);

        return new Column(read, values);
    }

    /// <summary>Greedily adds the column that splits the still-ambiguous keys the most. The result is in pick order.</summary>
    private List<Column> SelectColumns(List<Column> columns, int count)
    {
        int[] groups = new int[count];
        int[] unresolved = new int[count];
        int unresolvedCount = count > 1 ? count : 0;
        int groupCount = 1;

        for (int i = 0; i < count; i++)
            unresolved[i] = i;

        List<Column> selected = new List<Column>();
        HashSet<(int, ulong)> seen = new HashSet<(int, ulong)>();
        Dictionary<(int, ulong), int> ids = new Dictionary<(int, ulong), int>();
        List<int> sizes = new List<int>();
        bool[] used = new bool[columns.Count];
        int reads = 0;

        while (unresolvedCount > 0)
        {
            int bestIndex = -1;
            int bestCount = groupCount;

            for (int c = 0; c < columns.Count; c++)
            {
                Column column = columns[c];

                if (used[c] || (column.Read != null && reads >= config.MaxReads))
                    continue;

                seen.Clear();

                for (int i = 0; i < unresolvedCount; i++)
                {
                    int index = unresolved[i];
                    seen.Add((groups[index], column.Values[index]));
                }

                if (seen.Count > bestCount)
                {
                    bestIndex = c;
                    bestCount = seen.Count;
                }
            }

            // No remaining column separates any of the ambiguous keys.
            if (bestIndex == -1)
                break;

            Column best = columns[bestIndex];
            used[bestIndex] = true;
            selected.Add(best);

            if (best.Read != null)
                reads++;

            ids.Clear();
            sizes.Clear();

            for (int i = 0; i < unresolvedCount; i++)
            {
                int index = unresolved[i];
                (int, ulong) key = (groups[index], best.Values[index]);

                if (!ids.TryGetValue(key, out int id))
                {
                    id = ids.Count;
                    ids.Add(key, id);
                    sizes.Add(0);
                }

                groups[index] = id;
                sizes[id]++;
            }

            // Keys that are alone in their group stay distinct whatever is added later.
            int remaining = 0;

            for (int i = 0; i < unresolvedCount; i++)
            {
                int index = unresolved[i];

                if (sizes[groups[index]] > 1)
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
            selected.Add(columns[0]);

        return selected;
    }

    /// <summary>Drops columns that later picks made redundant.</summary>
    private static List<Column> Prune(List<Column> greedy, int count)
    {
        List<Column> selected = new List<Column>(greedy);
        int distinct = CountDistinct(selected, count);

        for (int i = selected.Count - 1; i >= 0 && selected.Count > 1; i--)
        {
            Column removed = selected[i];
            selected.RemoveAt(i);

            if (CountDistinct(selected, count) != distinct)
                selected.Insert(i, removed);
        }

        return selected;
    }

    /// <summary>Counts the distinct value tuples the columns produce over all keys.</summary>
    private static int CountDistinct(List<Column> columns, int count)
    {
        int[] groups = new int[count];
        Dictionary<(int, ulong), int> ids = new Dictionary<(int, ulong), int>();
        int distinct = 1;

        foreach (Column column in columns)
        {
            ids.Clear();

            for (int i = 0; i < count; i++)
            {
                (int, ulong) key = (groups[i], column.Values[i]);

                if (!ids.TryGetValue(key, out int id))
                {
                    id = ids.Count;
                    ids.Add(key, id);
                }

                groups[i] = id;
            }

            distinct = ids.Count;
        }

        return distinct;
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

    /// <summary>Walks the finalizers from cheapest to most expensive and returns each one that has fewer collisions than every cheaper one.</summary>
    private List<(ProjectionFinalizer Finalizer, ulong Parameter, ulong[] HashCodes)> SelectFinalizers(ulong[] combined, ulong[] scratch)
    {
        List<(ProjectionFinalizer, ulong, ulong[])> picks = new List<(ProjectionFinalizer, ulong, ulong[])>(4);
        int best = int.MaxValue;

        Consider(ProjectionFinalizer.None, [0UL]);

        if (best > 0)
            Consider(ProjectionFinalizer.XorShift, XorShifts.Select(static shift => (ulong)shift));

        if (best > 0)
            Consider(ProjectionFinalizer.MultiplyFold, Enumerable.Range(0, config.MaxMultipliers).Select(GetMultiplier));

        if (best > 0)
            Consider(ProjectionFinalizer.FoldMultiplyFold, Enumerable.Range(0, config.MaxMultipliers).Select(GetMultiplier));

        if (best > 0)
            Consider(ProjectionFinalizer.Avalanche, [0UL]);

        return picks;

        void Consider(ProjectionFinalizer finalizer, IEnumerable<ulong> parameters)
        {
            int classBest = best;
            ulong classParameter = 0;

            foreach (ulong parameter in parameters)
            {
                int collisions = sim.CountCollisions(Apply(finalizer, parameter, scratch));

                if (collisions < classBest)
                {
                    classBest = collisions;
                    classParameter = parameter;
                }

                if (classBest == 0)
                    break;
            }

            if (classBest >= best)
                return;

            best = classBest;
            picks.Add((finalizer, classParameter, Apply(finalizer, classParameter, new ulong[combined.Length])));
        }

        ulong[] Apply(ProjectionFinalizer finalizer, ulong parameter, ulong[] target)
        {
            for (int i = 0; i < combined.Length; i++)
                target[i] = ProjectionStringHash.Finish(finalizer, parameter, combined[i]);

            return target;
        }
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
}