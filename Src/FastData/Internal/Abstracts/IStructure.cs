using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Internal.Structures;

namespace Genbox.FastData.Internal.Abstracts;

internal interface IStructure<TKey, TValue, out TContext> where TContext : class, IContext
{
    StructureInfo GetInfo(ReadOnlyMemory<TKey> keys);
    TContext? Create(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values);
}