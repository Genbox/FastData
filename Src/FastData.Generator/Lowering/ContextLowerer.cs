using Genbox.FastData.Generator.DataStructures;
using Genbox.FastData.Generator.Model;
using Genbox.FastData.Generators;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Generator.Lowering;

/// <summary>Lowers frontend structure contexts into portable IR lookup programs.</summary>
internal static class ContextLowerer
{
    public static LoweredLookup Lower<TKey, TValue>(GeneratorConfigBase config, IContext context, IrTextEncoding textEncoding)
    {
        LoweringContext<TKey, TValue> lowering = new LoweringContext<TKey, TValue>(config, textEncoding);
        (IrBlock Body, IrVariableId LastLocal)? emission = null;
        EarlyExitLowerer exits = new EarlyExitLowerer(lowering.Builder, config.EarlyExits, lowering.Body, lowering.Functions);
        exits.Lower();

        switch (context)
        {
            case EarlyExitOnlyContext:
                lowering.Body.Add(Return(I32(0)));
                break;
            case SingleValueContext<TKey, TValue> single:
                SingleValue<TKey, TValue>.Lower(lowering, single);
                break;
            case ArrayContext<TKey, TValue> array:
                emission = Array<TKey, TValue>.Lower(lowering, array.Keys, array.Values);
                break;
            case BinarySearchContext<TKey, TValue> search:
                emission = BinarySearch<TKey, TValue>.Lower(lowering, search);
                break;
            case ConditionalContext<TKey, TValue> conditional:
                Conditional<TKey, TValue>.Lower(lowering, conditional.Keys, conditional.Values);
                break;
            case HashTableContext<TKey, TValue> table:
                HashTable<TKey, TValue>.Lower(lowering, table);
                break;
            case HashTableCompactContext<TKey, TValue> compact:
                HashTableCompact<TKey, TValue>.Lower(lowering, compact);
                break;
            case HashTablePerfectContext<TKey, TValue> perfect:
                HashTablePerfect<TKey, TValue>.Lower(lowering, perfect);
                break;
            case BinarySearchInterpolationContext<TKey, TValue> interpolation:
                BinarySearchInterpolation<TKey, TValue>.Lower(lowering, interpolation);
                break;
            case BloomFilterContext bloom:
                BloomFilter<TKey, TValue>.Lower(lowering, bloom);
                break;
            case HybleContext<TKey, TValue> hyble:
                Hyble<TKey, TValue>.Lower(lowering, hyble);
                break;
            case ConstMapContext<TKey, TValue> map:
                ConstMap<TKey, TValue>.Lower(lowering, map);
                break;
            case EliasFanoContext elias:
                EliasFano<TKey, TValue>.Lower(lowering, elias);
                break;
            case RrrBitVectorContext rrr:
                RrrBitVector<TKey, TValue>.Lower(lowering, rrr);
                break;
            case PgmContext<TKey, TValue> pgm:
                Pgm<TKey, TValue>.Lower(lowering, pgm);
                break;
            case RangeContext<TKey> range:
                Range<TKey, TValue>.Lower(lowering, GetArray(range.Ranges));
                break;
            case BitSetContext<TValue> bitSet:
                BitSet<TKey, TValue>.Lower(lowering, bitSet);
                break;
            case KeyLengthContext<TValue> keyLength:
                KeyLength<TKey, TValue>.Lower(lowering, keyLength);
                break;
            case KeyLengthBucketsContext<TKey, TValue> lengthBuckets:
                emission = KeyLengthBuckets<TKey, TValue>.Lower(lowering, lengthBuckets, exits);
                break;
            default:
                throw new NotSupportedException($"IR frontend lowering does not support the {config.StructureType} structure yet.");
        }

        lowering.ExportConstants();
        FastDataProgram lookup = lowering.Builder.Build(new IrBlock(lowering.Body));
        IrFunction find = lookup.Program.Resolve(lookup.Contract.FindFunctionId);
        IrBlock emissionBody = exits.ForEmission(emission?.Body ?? find.Body);
        IrFunction? emissionFind = null;

        if (!ReferenceEquals(emissionBody, find.Body))
        {
            IReadOnlyList<IrVariable> locals = emission is {} alternative ? find.Locals.Take((alternative.LastLocal.Value + 1) - find.Parameters.Count).ToArray() : find.Locals;
            emissionFind = new IrFunction(find.Name, find.ReturnType, find.Parameters, locals, emissionBody);
        }

        return new LoweredLookup(lookup, lowering.KeyStorage, lowering.ValueStorage)
        {
            ValuesMayBeNull = lowering.ValuesMayBeNull,
            InlineRecords = lowering.InlineRecords,
            ClrRecords = lowering.Objects.Records,
            StringHashFunctionId = lowering.Functions.StringHashFunctionId,
            EmissionFind = emissionFind
        };
    }
}