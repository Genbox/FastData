using System.Linq.Expressions;
using Genbox.FastData.Generators;
using Genbox.FastData.Internal.Enums;
using Genbox.FastData.Internal.Misc;

namespace Genbox.FastData.Internal.Analysis.Analyzers;

/// <summary>Scores single-segment, zero-seeded hashes without compiling every segment/operator combination.</summary>
internal sealed class BruteForceHashEvaluator(ArraySegment segment, Func<ulong, ulong, ulong> mix, Func<ulong, ulong> avalanche, bool ignoreCase)
{
    internal static Func<ulong, ulong, ulong> Compile(Mixer mixer)
    {
        ParameterExpression hash = Parameter(typeof(ulong), "hash");
        ParameterExpression read = Parameter(typeof(ulong), "read");
        return Lambda<Func<ulong, ulong, ulong>>(mixer(hash, read), hash, read).Compile();
    }

    internal static Func<ulong, ulong> Compile(Avalanche avalanche)
    {
        ParameterExpression hash = Parameter(typeof(ulong), "hash");
        return Lambda<Func<ulong, ulong>>(avalanche(hash), hash).Compile();
    }

    internal ulong Evaluate(byte[] data, int length)
    {
        int remaining = segment.Length;
        int offset = segment.Alignment == Alignment.Right ? length - (int)segment.Offset - remaining : (int)segment.Offset;
        ulong hash = 0;

        if (remaining == -1)
        {
            offset = (int)segment.Offset;
            remaining = length - offset;

            if (remaining >= 32)
            {
                ulong v1 = 0;
                ulong v2 = 0;
                ulong v3 = 0;
                ulong v4 = 0;

                do
                {
                    v1 = mix(v1, Read(data, offset, 8));
                    v2 = mix(v2, Read(data, offset + 8, 8));
                    v3 = mix(v3, Read(data, offset + 16, 8));
                    v4 = mix(v4, Read(data, offset + 24, 8));
                    offset += 32;
                    remaining -= 32;
                } while (remaining >= 32);

                hash = mix(mix(mix(mix(hash, v1), v2), v3), v4);
            }
        }

        while (remaining > 0)
        {
            int size = remaining switch
            {
                >= 8 => 8,
                >= 4 => 4,
                >= 2 => 2,
                _ => 1
            };
            hash = mix(hash, Read(data, offset, size));
            offset += size;
            remaining -= size;
        }

        return avalanche(hash);
    }

    private ulong Read(byte[] data, int offset, int size)
    {
        ulong value = size switch
        {
            8 => GeneratorFunctions.ReadU64(data, offset),
            4 => GeneratorFunctions.ReadU32(data, offset),
            2 => GeneratorFunctions.ReadU16(data, offset),
            _ => GeneratorFunctions.ReadU8(data, offset)
        };
        if (!ignoreCase)
            return value;
        return value | size switch
        {
            8 => 0x2020202020202020UL,
            4 => 0x20202020UL,
            2 => 0x2020UL,
            _ => 0x20UL
        };
    }
}