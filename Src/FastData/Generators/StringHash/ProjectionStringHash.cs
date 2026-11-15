using System.Numerics;
using System.Runtime.InteropServices;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.EarlyExits.Exits;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Internal.Analysis.Hashing;
using Genbox.FastData.Internal.Enums;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generators.StringHash;

using static HashIr;
using static IrFactory;

/// <summary>How a new value is folded into the running hash.</summary>
internal enum ProjectionCombine : byte
{
    /// <summary>rotl(hash, parameter) ^ value. A parameter of zero is a plain xor.</summary>
    XorRotate,

    /// <summary>(hash * parameter) ^ value.</summary>
    MultiplyXor
}

/// <summary>How the combined value is spread before the table reduces it.</summary>
internal enum ProjectionFinalizer : byte
{
    /// <summary>The combined value is the hash.</summary>
    None,

    /// <summary>hash ^ (hash >> parameter).</summary>
    XorShift,

    /// <summary>hash *= parameter; hash ^= hash >> 32. Bijective, so distinct inputs keep distinct 64-bit hashes. Differences in the upper bits of the input do not reach the low bits.</summary>
    MultiplyFold,

    /// <summary>hash ^= hash >> 32; hash *= parameter; hash ^= hash >> 32. Bijective, and every input bit can reach the low bits.</summary>
    FoldMultiplyFold,

    /// <summary>The 64-bit Murmur3 finalizer.</summary>
    Avalanche
}

/// <summary>A fixed-size little-endian read. A right-aligned read ends <see cref="Offset" /> bytes before the end of the input.</summary>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct ProjectionRead(Alignment Alignment, int Offset, int Size)
{
    internal int RequiredBytes => Offset + Size;

    public override string ToString() => $"{(Alignment == Alignment.Left ? "L" : "R")}{Offset}:{Size}";
}

/// <summary>A hash over a few fixed reads (and optionally the length) that were chosen because together they tell the keys apart.</summary>
/// <remarks>The static <see cref="ReadValue" />, <see cref="Combine" /> and <see cref="Finish" /> functions define the semantics the analyzer searches with. <see cref="GetProgram" /> must emit the same operations.</remarks>
internal sealed record ProjectionStringHash : IStringHash
{
    private const ulong AvalancheMultiplier1 = 0xFF51AFD7ED558CCD;
    private const ulong AvalancheMultiplier2 = 0xC4CEB9FE1A85EC53;

    internal ProjectionStringHash(ProjectionRead[] reads, bool includeLength, ProjectionCombine combine, ulong combineParameter, ProjectionFinalizer finalizer, ulong finalizerParameter, bool ignoreCase, int unitSize)
    {
        if (reads.Length == 0 && !includeLength)
            throw new ArgumentException("A projection hash needs at least one read or the length.", nameof(reads));

        Reads = reads;
        IncludeLength = includeLength;
        CombineKind = combine;
        CombineParameter = combineParameter;
        Finalizer = finalizer;
        FinalizerParameter = finalizerParameter;
        IgnoreCase = ignoreCase;
        UnitSize = unitSize;
    }

    internal ProjectionRead[] Reads { get; }
    internal bool IncludeLength { get; }
    internal ProjectionCombine CombineKind { get; }
    internal ulong CombineParameter { get; }
    internal ProjectionFinalizer Finalizer { get; }
    internal ulong FinalizerParameter { get; }
    internal bool IgnoreCase { get; }
    internal int UnitSize { get; }

    /// <summary>The number of encoded bytes every input must have for the reads to be in bounds.</summary>
    internal int RequiredBytes
    {
        get
        {
            int required = 0;

            foreach (ProjectionRead read in Reads)
                required = Math.Max(required, read.RequiredBytes);

            return required;
        }
    }

    public string Name => "Projection";

    public IEnumerable<IEarlyExit> GetMandatoryExits()
    {
        int requiredUnits = ((RequiredBytes + UnitSize) - 1) / UnitSize;
        return requiredUnits > 0 ? [new LengthLessThanEarlyExit(requiredUnits)] : [];
    }

    public HashProgram GetProgram()
    {
        HashBuildContext context = HashBuildContext.ForStringHash();
        IrVariableExpression input = context.Parameter(0);
        IrVariableExpression length = context.Parameter(1);
        IrVariableExpression hash = context.Variable(IrType.U64, "hash");
        List<IrStatement> statements = new List<IrStatement>(Reads.Length + 4);
        bool first = true;

        foreach (ProjectionRead read in Reads)
        {
            IrExpression offset = read.Alignment == Alignment.Right ? Subtract(length, Constant(read.RequiredBytes)) : Constant(read.Offset);
            IrExpression value = IrHashBuilder.GetReadFunc(input, offset, read.Size, IgnoreCase);
            statements.Add(Assign(hash, first ? value : CombineIr(hash, value)));
            first = false;
        }

        if (IncludeLength)
        {
            IrExpression value = Convert(length, IrType.U64);
            statements.Add(Assign(hash, first ? value : CombineIr(hash, value)));
        }

        switch (Finalizer)
        {
            case ProjectionFinalizer.None:
                break;
            case ProjectionFinalizer.XorShift:
                statements.Add(Assign(hash, XorShift(hash, (int)FinalizerParameter)));
                break;
            case ProjectionFinalizer.MultiplyFold:
                statements.Add(Assign(hash, Multiply(hash, Constant(FinalizerParameter))));
                statements.Add(Assign(hash, XorShift(hash, 32)));
                break;
            case ProjectionFinalizer.FoldMultiplyFold:
                statements.Add(Assign(hash, XorShift(hash, 32)));
                statements.Add(Assign(hash, Multiply(hash, Constant(FinalizerParameter))));
                statements.Add(Assign(hash, XorShift(hash, 32)));
                break;
            case ProjectionFinalizer.Avalanche:
                statements.Add(Assign(hash, XorShift(hash, 33)));
                statements.Add(Assign(hash, Multiply(hash, Constant(AvalancheMultiplier1))));
                statements.Add(Assign(hash, XorShift(hash, 33)));
                statements.Add(Assign(hash, Multiply(hash, Constant(AvalancheMultiplier2))));
                statements.Add(Assign(hash, XorShift(hash, 33)));
                break;
            default:
                throw new InvalidOperationException($"Unsupported finalizer: {Finalizer}");
        }

        return context.Finish(statements, hash);
    }

    private IrBinaryExpression CombineIr(IrExpression hash, IrExpression value) => CombineKind switch
    {
        ProjectionCombine.XorRotate => CombineParameter == 0 ? Xor(hash, value) : Xor(RotateLeft(hash, (int)CombineParameter), value),
        ProjectionCombine.MultiplyXor => Xor(Multiply(hash, Constant(CombineParameter)), value),
        _ => throw new InvalidOperationException($"Unsupported combine: {CombineKind}")
    };

    /// <summary>Reads the value a <see cref="ProjectionRead" /> contributes for one encoded key.</summary>
    internal static ulong ReadValue(byte[] data, int length, ProjectionRead read, bool ignoreCase)
    {
        int offset = read.Alignment == Alignment.Right ? length - read.RequiredBytes : read.Offset;

        (ulong value, ulong mask) = read.Size switch
        {
            1 => (GeneratorFunctions.ReadU8(data, offset), 0x20UL),
            2 => (GeneratorFunctions.ReadU16(data, offset), 0x2020UL),
            4 => (GeneratorFunctions.ReadU32(data, offset), 0x20202020UL),
            8 => (GeneratorFunctions.ReadU64(data, offset), 0x2020202020202020UL),
            _ => throw new InvalidOperationException("Invalid read size")
        };

        return ignoreCase ? value | mask : value;
    }

    internal static ulong Combine(ProjectionCombine kind, ulong parameter, ulong hash, ulong value) => kind switch
    {
        ProjectionCombine.XorRotate => BitOperations.RotateLeft(hash, (int)parameter) ^ value,
        ProjectionCombine.MultiplyXor => unchecked(hash * parameter) ^ value,
        _ => throw new InvalidOperationException($"Unsupported combine: {kind}")
    };

    internal static ulong Finish(ProjectionFinalizer kind, ulong parameter, ulong hash)
    {
        unchecked
        {
            switch (kind)
            {
                case ProjectionFinalizer.None:
                    return hash;
                case ProjectionFinalizer.XorShift:
                    return hash ^ (hash >> (int)parameter);
                case ProjectionFinalizer.MultiplyFold:
                    hash *= parameter;
                    return hash ^ (hash >> 32);
                case ProjectionFinalizer.FoldMultiplyFold:
                    hash ^= hash >> 32;
                    hash *= parameter;
                    return hash ^ (hash >> 32);
                case ProjectionFinalizer.Avalanche:
                    hash ^= hash >> 33;
                    hash *= AvalancheMultiplier1;
                    hash ^= hash >> 33;
                    hash *= AvalancheMultiplier2;
                    return hash ^ (hash >> 33);
                default:
                    throw new InvalidOperationException($"Unsupported finalizer: {kind}");
            }
        }
    }

    public override string ToString() => $"""
                                          {nameof(Reads)} = {string.Join(", ", Reads)}
                                          {nameof(IncludeLength)} = {IncludeLength}
                                          {nameof(CombineKind)} = {CombineKind} ({CombineParameter})
                                          {nameof(Finalizer)} = {Finalizer} ({FinalizerParameter})
                                          """;
}