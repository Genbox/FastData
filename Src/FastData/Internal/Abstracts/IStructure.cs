using Genbox.FastData.Generators.Abstracts;

namespace Genbox.FastData.Internal.Abstracts;

internal interface IStructure<TKey, TValue, out TContext> where TContext : class, IContext
{
    StructureInfo GetInfo(ReadOnlyMemory<TKey> keys);
    TContext? Create(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values);

    // Automatic selection builds its candidate during analysis. Structures with a search can interrupt it.
    TContext? Create(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
#pragma warning disable MA0040 // The fallback for structures without a cancellable construction
        return Create(keys, values);
#pragma warning restore MA0040
    }
}