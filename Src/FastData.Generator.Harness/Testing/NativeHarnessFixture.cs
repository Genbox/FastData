using Genbox.FastData.Generator.Harness.Execution;

namespace Genbox.FastData.Generator.Harness.Testing;

/// <summary>Shares one Docker connection and artifact directory across a harness's native tests.</summary>
/// <remarks>Docker is contacted on the first native test, so snapshot-only runs never need it.</remarks>
public sealed class NativeHarnessFixture : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
    private DockerHarness? _docker;
    private string? _unavailable;

    /// <summary>Gets the directory that receives generated sources, build logs, and manifests.</summary>
    public string ArtifactDirectory { get; } = Path.Combine(Path.GetTempPath(), "FastData", "IrHarness", Guid.NewGuid().ToString("N"));

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_docker != null)
            await _docker.DisposeAsync();

        _gate.Dispose();
    }

    internal async Task<DockerHarness> GetDockerAsync(CancellationToken token)
    {
        await _gate.WaitAsync(token);

        try
        {
            if (_docker == null && _unavailable == null)
            {
                _unavailable = await DockerManager.GetAvailabilityErrorAsync(token);

                if (_unavailable == null)
                    _docker = new DockerHarness();
            }
        }
        finally
        {
            _gate.Release();
        }

        return _docker ?? throw new InvalidOperationException(_unavailable + " Native harness tests require Docker. Start Docker, or exclude them with --filter-not-trait \"Requires=Docker\".");
    }
}