using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Unicode;

namespace Genbox.FastData.Library.Import.Internal;

/// <summary>Passes UTF-8 bytes through unchanged while rejecting invalid UTF-8, like a strict UTF-8 to UTF-8 transcoding stream.</summary>
/// <remarks>
/// Transcoding UTF-8 to UTF-8 decodes every byte to UTF-16 and encodes it back, which costs about ten times a plain read.
/// Validation alone keeps the same strictness. A multi-byte sequence split across reads is held back until it is complete.
/// </remarks>
[SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "Like the transcoding stream it replaces, this stream owns the inner stream; FileHandler.TranscodeToUTF8 documents that disposing it disposes the file.")]
internal sealed class Utf8ValidatingStream : Stream
{
    private const int DefaultBufferSize = 64 * 1024;
    private readonly byte[] _buffer;

    private readonly Stream _inner;
    private bool _disposed;
    private int _end;
    private bool _innerCompleted;
    private int _start;
    private int _validEnd;

    internal Utf8ValidatingStream(Stream inner, int bufferSize = DefaultBufferSize)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentOutOfRangeException.ThrowIfLessThan(bufferSize, 4);
        _inner = inner;
        _buffer = ArrayPool<byte>.Shared.Rent(bufferSize);
    }

    public override bool CanRead => !_disposed;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (buffer.IsEmpty)
            return 0;

        while (_start == _validEnd && !_innerCompleted)
            Validate(_inner.Read(PrepareFillMemory().Span));

        return CopyValidated(buffer);
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (buffer.IsEmpty)
            return 0;

        while (_start == _validEnd && !_innerCompleted)
            Validate(await _inner.ReadAsync(PrepareFillMemory(), cancellationToken).ConfigureAwait(false));

        return CopyValidated(buffer.Span);
    }

    public override void Flush() {}
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;

            try
            {
                _inner.Dispose();
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(_buffer);
            }
        }

        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        if (!_disposed)
        {
            _disposed = true;

            try
            {
                await _inner.DisposeAsync().ConfigureAwait(false);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(_buffer);
            }
        }

        await base.DisposeAsync().ConfigureAwait(false);
    }

    // Move a held-back partial sequence to the front, then expose the rest of the buffer for the next read.
    private Memory<byte> PrepareFillMemory()
    {
        int pending = _end - _validEnd;
        _buffer.AsSpan(_validEnd, pending).CopyTo(_buffer);
        _start = 0;
        _validEnd = 0;
        _end = pending;
        return _buffer.AsMemory(_end);
    }

    private void Validate(int bytesRead)
    {
        if (bytesRead == 0)
        {
            _innerCompleted = true;

            if (_end != 0)
                throw new DecoderFallbackException("The stream ends with an incomplete UTF-8 sequence.");

            return;
        }

        _end += bytesRead;
        int complete = _end - GetIncompleteSuffixLength(_buffer.AsSpan(0, _end));

        if (!Utf8.IsValid(_buffer.AsSpan(0, complete)))
            throw new DecoderFallbackException("The stream contains invalid UTF-8.");

        _validEnd = complete;
    }

    private int CopyValidated(Span<byte> destination)
    {
        int count = Math.Min(destination.Length, _validEnd - _start);
        _buffer.AsSpan(_start, count).CopyTo(destination);
        _start += count;
        return count;
    }

    // Returns the length of a trailing lead byte plus continuation bytes that do not yet form a complete sequence.
    private static int GetIncompleteSuffixLength(ReadOnlySpan<byte> data)
    {
        for (int length = 1; length <= Math.Min(3, data.Length); length++)
        {
            byte value = data[^length];

            // Continuation bytes are 10xxxxxx; keep looking for the sequence's lead byte.
            if ((value & 0xC0) == 0x80)
                continue;

            int sequenceLength = value switch
            {
                >= 0xF0 => 4,
                >= 0xE0 => 3,
                >= 0xC0 => 2,
                _ => 1
            };

            return sequenceLength > length ? length : 0;
        }

        // Three or more trailing continuation bytes cannot be completed by later input; validation rejects them.
        return 0;
    }
}