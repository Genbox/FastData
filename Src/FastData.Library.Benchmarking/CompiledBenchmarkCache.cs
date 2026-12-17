using System.Diagnostics.CodeAnalysis;

namespace Genbox.FastData.Library.Benchmarking;

/// <summary>
/// Keeps the most recently compiled benchmark programs so re-running a structure, switching workloads or validating a source
/// before timing it does not compile and load the same source again. Used only by one execution at a time.
/// </summary>
internal sealed class CompiledBenchmarkCache(int capacity = 8) : IDisposable
{
    private readonly LinkedList<(CacheKey Key, IDisposable Program)> _entries = new LinkedList<(CacheKey Key, IDisposable Program)>();

    internal int Count => _entries.Count;

    public void Dispose()
    {
        foreach ((CacheKey _, IDisposable program) in _entries)
            program.Dispose();

        _entries.Clear();
    }

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP015:Member should not return created and cached instance", Justification = "The cache owns every program it returns, and callers never dispose them.")]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "The cache owns the evicted program.")]
    internal CompiledBenchmark<T> GetOrCompile<T>(BenchmarkExecutionRequest request, CancellationToken token)
    {
        CacheKey key = new CacheKey(typeof(T), request.Source, request.LookupTypeName, request.HashTarget);

        for (LinkedListNode<(CacheKey Key, IDisposable Program)>? node = _entries.First; node != null; node = node.Next)
        {
            if (!node.Value.Key.Equals(key))
                continue;

            // Most recently used first.
            _entries.Remove(node);
            _entries.AddFirst(node);
            return (CompiledBenchmark<T>)node.Value.Program;
        }

        CompiledBenchmark<T> program = RoslynBenchmarkCompiler.Compile<T>(request.Source, request.LookupTypeName, token, request.HashTarget);
        _entries.AddFirst((key, program));

        while (_entries.Count > capacity)
        {
            _entries.Last!.Value.Program.Dispose();
            _entries.RemoveLast();
        }

        return program;
    }

    private sealed record CacheKey(Type ElementType, string Source, string LookupTypeName, BenchmarkHashTarget? HashTarget);
}