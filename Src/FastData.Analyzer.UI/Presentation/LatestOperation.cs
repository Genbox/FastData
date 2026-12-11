using System.Diagnostics.CodeAnalysis;

namespace Genbox.FastData.Analyzer.UI.Presentation;

/// <summary>Owns the current request identity; each request disposes its token source after its work finishes.</summary>
/// <remarks>The identity is swapped atomically, because continuations can complete requests from pool threads.</remarks>
[SuppressMessage("Correctness", "IDISP003:Dispose previous before re-assigning", Justification = "Replacing or clearing the current source only changes the request identity; each request disposes its own source in Complete.")]
internal sealed class LatestOperation : IDisposable
{
    [SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "Requests call Complete after active work finishes; cancellation must not dispose a worker's token source.")]
    private CancellationTokenSource? _current;
    private volatile bool _disposed;

    public void Dispose()
    {
        _disposed = true;
        Invalidate();
    }

    // Every source is unique, so its reference is also the request identity.
    public CancellationTokenSource Begin(CancellationToken token = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        CancellationTokenSource current = CancellationTokenSource.CreateLinkedTokenSource(token);
        TryCancel(Interlocked.Exchange(ref _current, current));
        return current;
    }

    public bool IsCurrent(CancellationTokenSource cancellation) => !_disposed && ReferenceEquals(Volatile.Read(ref _current), cancellation);

    [SuppressMessage("Correctness", "IDISP007:Don't dispose injected", Justification = "Begin creates the source; the request returns it to Complete to release it after its work finishes.")]
    public bool Complete(CancellationTokenSource cancellation)
    {
        bool wasCurrent = ReferenceEquals(Interlocked.CompareExchange(ref _current, null, cancellation), cancellation);
        cancellation.Dispose();
        return wasCurrent;
    }

    public void Cancel() => TryCancel(Volatile.Read(ref _current));

    public void Invalidate() => TryCancel(Interlocked.Exchange(ref _current, null));

    internal static void TryCancel(CancellationTokenSource? cancellation)
    {
        try { cancellation?.Cancel(); }
        catch (ObjectDisposedException)
        {
            // Completion can race cancellation; the request owns disposal.
        }
    }
}