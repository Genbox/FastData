using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Helpers;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Enums;
using Genbox.FastData.Internal.Misc;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Internal.Analysis.Hashing;

using static HashIr;
using static IrFactory;

internal static class IrHashBuilder
{
    /// <summary>Produces a hash IR that reads the whole input one encoding unit at a time.</summary>
    /// <remarks>This intentionally emits a simple serial loop. Use it for default/debug scenarios where preserving the byte/code-unit order is more important than throughput.</remarks>
    internal static HashProgram BuildOneByOne(ulong initialSeed, Mixer mixer, Avalanche avalanche, GeneratorEncoding encoding, bool ignoreCase = false)
    {
        (HashBuildContext context, List<IrStatement> statements, IrVariableExpression hash) = BuildOneByOneBody(initialSeed, mixer, encoding, ignoreCase);
        statements.Add(Assign(hash, avalanche(hash)));
        return context.Finish(statements, hash);
    }

    /// <summary>Produces a serial hash with the standard 64-bit avalanche finalizer.</summary>
    internal static HashProgram BuildOneByOneWithFinalizer(ulong initialSeed, Mixer mixer, GeneratorEncoding encoding, bool ignoreCase = false)
    {
        (HashBuildContext context, List<IrStatement> statements, IrVariableExpression hash) = BuildOneByOneBody(initialSeed, mixer, encoding, ignoreCase);
        IrExpression result = AvalancheNumericHash.Finalize(context, statements, hash);
        return context.Finish(statements, result);
    }

    private static (HashBuildContext Context, List<IrStatement> Statements, IrVariableExpression Hash) BuildOneByOneBody(ulong initialSeed, Mixer mixer, GeneratorEncoding encoding, bool ignoreCase)
    {
        HashBuildContext context = HashBuildContext.ForStringHash();
        IrVariableExpression input = context.Parameter(0);
        IrVariableExpression length = context.Parameter(1);
        IrVariableExpression offset = context.Variable(IrType.I32, "offset");
        IrVariableExpression hash = context.Variable(IrType.U64, "hash");
        List<IrStatement> statements =
        [
            // int offset = 0
            Assign(offset, Constant(0)),

            // ulong hash = <seed>
            Assign(hash, Constant(initialSeed))
        ];

        int size = StringHelper.GetSize(encoding);

        // while (length > 0)
        IrLoopStatement loop = new IrLoopStatement(Greater(length, Constant(0)),
            Block(Assign(hash, mixer(hash, GetReadFunc(input, offset, size, ignoreCase))),
                AddAssign(offset, Constant(size)),
                SubtractAssign(length, Constant(size))));

        statements.Add(loop);

        return (context, statements, hash);
    }

    /// <summary>Produces a hash IR for a string byte segment.</summary>
    /// <remarks>
    /// A fixed-size segment is emitted as straight-line chunked reads. A full-tail segment, represented by <see cref="ArraySegment.Length" /> equal to -1, emits a throughput-oriented loop: four independent 8-byte mixer lanes for 32-byte blocks, then 8/4/2/1-byte tail handling, followed by the
    /// avalanche.
    /// </remarks>
    internal static HashProgram Build(ArraySegment segment, Mixer mixer, Avalanche avalanche, bool ignoreCase = false, ulong initialSeed = 0UL)
    {
        HashBuildContext context = HashBuildContext.ForStringHash();
        IrVariableExpression input = context.Parameter(0);
        IrVariableExpression length = context.Parameter(1);
        IrVariableExpression? offset = segment.Length == -1 ? context.Variable(IrType.I32, "offset") : null;
        IrVariableExpression hash = context.Variable(IrType.U64, "hash");
        List<IrStatement> statements =
        [
            // ulong hash = <seed>
            Assign(hash, Constant(initialSeed))
        ];

        if (segment.Length == -1)
            BuildFullHash(context, statements, segment, length, input, hash, offset!, mixer, ignoreCase, initialSeed);
        else
        {
            IrExpression offsetExpr = segment.Alignment == Alignment.Right ? Subtract(length, Constant((int)segment.Offset + segment.Length)) : Constant((int)segment.Offset);

            int rem = segment.Length;
            int consumed = 0;

            while (rem > 0)
            {
                int chunk = rem switch
                {
                    >= 8 => 8,
                    >= 4 => 4,
                    >= 2 => 2,
                    _ => 1
                };

                IrExpression readOffset = consumed == 0 ? offsetExpr : Add(offsetExpr, Constant(consumed));

                // Mixer(hash, Read(data, offset))
                statements.Add(Assign(hash, mixer(hash, GetReadFunc(input, readOffset, chunk, ignoreCase))));
                consumed += chunk;
                rem -= chunk;
            }
        }

        // hash = avalanche(hash);
        statements.Add(Assign(hash, avalanche(hash)));

        return context.Finish(statements, hash);
    }

    /// <summary>Adds the full-tail hash body for an unconstrained segment.</summary>
    /// <remarks>The generated IR mutates <paramref name="length" /> into the number of unread bytes and <paramref name="offset" /> into the current read position.</remarks>
    private static void BuildFullHash(HashBuildContext context, List<IrStatement> statements, ArraySegment seg, IrVariableExpression length, IrExpression input, IrVariableExpression hash, IrVariableExpression offset, Mixer mixer, bool ignoreCase, ulong initialSeed)
    {
        IrVariableExpression v1 = context.Variable(IrType.U64, "v1");
        IrVariableExpression v2 = context.Variable(IrType.U64, "v2");
        IrVariableExpression v3 = context.Variable(IrType.U64, "v3");
        IrVariableExpression v4 = context.Variable(IrType.U64, "v4");

        // int offset = <offset>
        // length -= offset
        statements.Add(Assign(offset, Constant((int)seg.Offset)));
        statements.Add(SubtractAssign(length, offset));

        // Use independent lanes for large inputs so the generated code exposes instruction-level parallelism.
        statements.Add(new IrIfStatement(GreaterOrEqual(length, Constant(32)),
            Block(Assign(v1, Constant(initialSeed)),
                Assign(v2, Constant(initialSeed)),
                Assign(v3, Constant(initialSeed)),
                Assign(v4, Constant(initialSeed)),
                BuildParallelLaneLoop(input, offset, length, mixer, ignoreCase, v1, v2, v3, v4),
                Assign(hash, mixer(hash, v1)),
                Assign(hash, mixer(hash, v2)),
                Assign(hash, mixer(hash, v3)),
                Assign(hash, mixer(hash, v4)))));

        statements.Add(new IrLoopStatement(GreaterOrEqual(length, Constant(8)), DynamicChunk(8, input, offset, length, hash, mixer, ignoreCase)));
        statements.Add(new IrIfStatement(GreaterOrEqual(length, Constant(4)), DynamicChunk(4, input, offset, length, hash, mixer, ignoreCase)));
        statements.Add(new IrIfStatement(GreaterOrEqual(length, Constant(2)), DynamicChunk(2, input, offset, length, hash, mixer, ignoreCase)));
        statements.Add(new IrIfStatement(Greater(length, Constant(0)), DynamicChunk(1, input, offset, length, hash, mixer, ignoreCase)));
    }

    /// <summary>Builds the 32-byte loop that feeds four independent 8-byte reads into four mixer lanes.</summary>
    private static IrLoopStatement BuildParallelLaneLoop(IrExpression data, IrVariableExpression offset, IrVariableExpression length, Mixer mixer, bool ignoreCase, IrVariableExpression v1, IrVariableExpression v2, IrVariableExpression v3, IrVariableExpression v4)
    {
        List<IrStatement> body = new List<IrStatement>();
        body.AddRange(DynamicChunk(8, data, offset, length, v1, mixer, ignoreCase, false).Statements);
        body.AddRange(DynamicChunk(8, data, offset, length, v2, mixer, ignoreCase, false).Statements);
        body.AddRange(DynamicChunk(8, data, offset, length, v3, mixer, ignoreCase, false).Statements);
        body.AddRange(DynamicChunk(8, data, offset, length, v4, mixer, ignoreCase, false).Statements);
        body.Add(SubtractAssign(length, Constant(32)));
        return new IrLoopStatement(GreaterOrEqual(length, Constant(32)), new IrBlock(body));
    }

    /// <summary>Builds one read/mix step for a 1, 2, 4, or 8 byte chunk.</summary>
    private static IrBlock DynamicChunk(int chunk, IrExpression data, IrVariableExpression offset, IrVariableExpression length, IrVariableExpression hash, Mixer mixer, bool ignoreCase, bool subtractLength = true)
    {
        IrExpression readCall = GetReadFunc(data, offset, chunk, ignoreCase);

        // hash = mixer(hash, Read(data, offset))
        // offset += chunk
        // length -= chunk
        return subtractLength
            ? Block(Assign(hash, mixer(hash, readCall)),
                AddAssign(offset, Constant(chunk)),
                SubtractAssign(length, Constant(chunk)))
            : Block(Assign(hash, mixer(hash, readCall)),
                AddAssign(offset, Constant(chunk)));
    }

    /// <summary>Builds a call to the generated unaligned read helper for a 1, 2, 4, or 8 byte chunk.</summary>
    internal static IrExpression GetReadFunc(IrExpression data, IrExpression idx, int length, bool ignoreCase)
    {
        IrExpression read = Convert(new IrFunctionCallExpression(HashRead.FromSize(length).Id, [data, idx]), IrType.U64);

        if (ignoreCase)
        {
            // Apply ASCII case folding by setting bit 5 in every byte: read | mask.
            // This maps A-Z to a-z. Non-letter bytes are also affected, but since the
            // same transformation is applied at both build time and lookup time, the hash
            // values remain consistent.
            ulong mask = length switch
            {
                1 => 0x20UL,
                2 => 0x2020UL,
                4 => 0x20202020UL,
                8 => 0x2020202020202020UL,
                _ => throw new InvalidOperationException("Invalid size")
            };

            read = Or(read, Constant(mask));
        }

        return read;
    }
}