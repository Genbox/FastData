using System.Diagnostics.CodeAnalysis;

namespace Genbox.FastData.Generator.Harness.Execution;

internal sealed class DockerHarness(DockerManager? manager = null) : IAsyncDisposable
{
    private readonly DockerManager _manager = manager ?? new DockerManager("fastdata-ir");

    [SuppressMessage("Usage", "IDISP007:Don't dispose injected", Justification = "Only the internally created Docker manager is owned and disposed.")]
    public ValueTask DisposeAsync() => manager == null ? _manager.DisposeAsync() : ValueTask.CompletedTask;

    public async Task BuildAsync(HarnessBackend backend, string directory, string id, bool benchmark, CancellationToken cancellationToken)
    {
        backend.PrepareBuildFiles(directory);

        // Linux shell continuations require LF even when raw strings come from a Windows checkout.
        string command = backend.BuildCommand(id, benchmark).ReplaceLineEndings("\n");
        ProcessResult result = await _manager.RunInContainerAsync(backend.Image, directory, command, cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(directory, id + ".build.log"), result.StandardOutput + result.StandardError, cancellationToken);
        if (result.ExitCode != 0)
            throw new InvalidOperationException($"Compilation failed ({result.ExitCode}): {result.StandardOutput}{result.StandardError}");
    }

    public async Task<ProcessResult> RunAsync(HarnessBackend backend, string directory, string id, string arguments, CancellationToken cancellationToken)
    {
        string command = backend.RunCommand(id, arguments).ReplaceLineEndings("\n");
        ProcessResult result = await _manager.RunInContainerAsync(backend.Image, directory, command, cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(directory, id + ".run.log"), result.StandardOutput + result.StandardError, cancellationToken);
        return result;
    }
}