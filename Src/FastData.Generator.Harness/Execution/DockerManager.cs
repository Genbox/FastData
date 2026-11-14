using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Docker.DotNet;
using Docker.DotNet.Models;

namespace Genbox.FastData.Generator.Harness.Execution;

internal sealed class DockerManager : IAsyncDisposable
{
    private const string WorkDir = "/work";
    private const string DefaultContainerPrefix = "fastdata";
    private readonly DockerClient _client;
    private readonly DockerClientConfiguration _configuration = new DockerClientConfiguration();
    private readonly SemaphoreSlim _containerGate = new SemaphoreSlim(1, 1);
    private readonly string _containerPrefix;
    private readonly ConcurrentDictionary<string, string> _containers = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
    private readonly string? _cpuSet;
    private readonly string _runId = Guid.NewGuid().ToString("N");

    public DockerManager(string containerPrefix = DefaultContainerPrefix, string? cpuSet = null)
    {
        if (string.IsNullOrWhiteSpace(containerPrefix))
            throw new ArgumentException("Container prefix must be provided.", nameof(containerPrefix));

        _cpuSet = string.IsNullOrWhiteSpace(cpuSet) ? null : cpuSet;
        _containerPrefix = containerPrefix;
        _client = _configuration.CreateClient();
    }

    public async ValueTask DisposeAsync()
    {
        await RemoveCreatedContainersAsync(CancellationToken.None);
        _containers.Clear();
        _containerGate.Dispose();
        _client.Dispose();
        _configuration.Dispose();
    }

    public static async Task<string?> GetAvailabilityErrorAsync(CancellationToken token = default)
    {
        using DockerClientConfiguration configuration = new DockerClientConfiguration();
        using DockerClient client = configuration.CreateClient();
        using CancellationTokenSource timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeoutSource.CancelAfter(TimeSpan.FromSeconds(5));

        try
        {
            await client.System.PingAsync(timeoutSource.Token);
            return null;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return "Docker daemon did not respond within 5 seconds.";
        }
        catch (Exception ex) when (ex is DockerApiException or HttpRequestException or IOException or TimeoutException)
        {
            return "Docker daemon is not available: " + ex.Message;
        }
    }

    public async Task<ProcessResult> RunInContainerAsync(string imageId, string workDir, string command, CancellationToken token = default)
    {
        string containerId = await GetOrCreateContainerAsync(imageId, workDir, token).ConfigureAwait(false);
        (string standardOutput, string standardError, int exitCode) = await ExecInContainerAsync(containerId, command, token).ConfigureAwait(false);

        return new ProcessResult(exitCode, standardOutput, standardError);
    }

    private async Task EnsureImageAsync(string imageId, CancellationToken token)
    {
        try
        {
            await _client.Images.InspectImageAsync(imageId, token).ConfigureAwait(false);
        }
        catch (DockerApiException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            (string repo, string? tag) = SplitImage(imageId);
            ImagesCreateParameters parameters = new ImagesCreateParameters
            {
                FromImage = repo
            };

            if (tag != null)
                parameters.Tag = tag;

            await _client.Images.CreateImageAsync(parameters, null, new Progress<JSONMessage>(), token).ConfigureAwait(false);
        }
    }

    private async Task<string> GetOrCreateContainerAsync(string imageId, string workDir, CancellationToken token)
    {
        // Backends can share an image while mounting distinct source directories.
        string sourceDirectoryKey = imageId + "\n" + Path.GetFullPath(workDir);
        if (_containers.TryGetValue(sourceDirectoryKey, out string? containerId))
            return containerId;

        await _containerGate.WaitAsync(token).ConfigureAwait(false);

        try
        {
            if (_containers.TryGetValue(sourceDirectoryKey, out containerId))
                return containerId;

            await EnsureImageAsync(imageId, token).ConfigureAwait(false);
            string newContainerId = await CreatePersistentContainerAsync(imageId, workDir, token).ConfigureAwait(false);
            _containers[sourceDirectoryKey] = newContainerId;
            return newContainerId;
        }
        finally
        {
            _containerGate.Release();
        }
    }

    private async Task<string> CreatePersistentContainerAsync(string imageId, string workDir, CancellationToken token)
    {
        string name = _containerPrefix + "-" + _runId + "-" + Guid.NewGuid().ToString("N");
        CreateContainerResponse created = await _client.Containers.CreateContainerAsync(new CreateContainerParameters
        {
            Image = imageId,
            Name = name,
            Labels = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["genbox.fastdata.owner"] = "DockerManager",
                ["genbox.fastdata.run-id"] = _runId
            },
            WorkingDir = WorkDir,
            Cmd = ["/bin/sh", "-c", "sleep infinity"],
            AttachStdout = false,
            AttachStderr = false,
            Tty = false,
            HostConfig = new HostConfig
            {
                AutoRemove = false,
                Binds = new List<string> { $"{workDir}:{WorkDir}" },
                CpusetCpus = _cpuSet
            }
        }, token).ConfigureAwait(false);

        try
        {
            await _client.Containers.StartContainerAsync(created.ID, new ContainerStartParameters(), token).ConfigureAwait(false);
        }
        catch
        {
            await RemoveContainerAsync(created.ID, CancellationToken.None).ConfigureAwait(false);
            throw;
        }

        return created.ID;
    }

    private async Task<(string StandardOutput, string StandardError, int ExitCode)> ExecInContainerAsync(string containerId, string command, CancellationToken token)
    {
        ContainerExecCreateParameters execCreateParameters = new ContainerExecCreateParameters
        {
            AttachStdout = true,
            AttachStderr = true,
            Cmd = ["/bin/sh", "-c", command],
            WorkingDir = WorkDir
        };

        ContainerExecCreateResponse created = await _client.Exec.ExecCreateContainerAsync(containerId, execCreateParameters, token).ConfigureAwait(false);
        using MultiplexedStream stream = await _client.Exec.StartAndAttachContainerExecAsync(created.ID, false, token).ConfigureAwait(false);

        await using MemoryStream stdOut = new MemoryStream();
        await using MemoryStream stdErr = new MemoryStream();
        await stream.CopyOutputToAsync(Stream.Null, stdOut, stdErr, token).ConfigureAwait(false);

        ContainerExecInspectResponse execInspect = await _client.Exec.InspectContainerExecAsync(created.ID, token).ConfigureAwait(false);

        string standardOutput = Encoding.UTF8.GetString(stdOut.ToArray());
        string standardError = Encoding.UTF8.GetString(stdErr.ToArray());
        return (standardOutput, standardError, checked((int)execInspect.ExitCode));
    }

    private async Task RemoveCreatedContainersAsync(CancellationToken token)
    {
        // Do not delete by name prefix: tests and benchmark runs can share prefixes concurrently.
        // Only containers created by this instance are safe to remove here.
        foreach (string containerId in _containers.Values)
            await RemoveContainerAsync(containerId, token).ConfigureAwait(false);
    }

    private async Task RemoveContainerAsync(string containerId, CancellationToken token)
    {
        try
        {
            await _client.Containers.RemoveContainerAsync(containerId, new ContainerRemoveParameters
            {
                Force = true,
                RemoveVolumes = true
            }, token).ConfigureAwait(false);
        }
        catch
        {
            // Do nothing
        }
    }

    private static (string Repo, string? Tag) SplitImage(string imageId)
    {
        if (imageId.Contains('@', StringComparison.Ordinal))
            return (imageId, null);

        int lastColon = imageId.LastIndexOf(':');
        if (lastColon > 0 && lastColon < imageId.Length - 1 && imageId.IndexOf('/', StringComparison.Ordinal) < lastColon)
            return (imageId[..lastColon], imageId[(lastColon + 1)..]);

        return (imageId, "latest");
    }
}