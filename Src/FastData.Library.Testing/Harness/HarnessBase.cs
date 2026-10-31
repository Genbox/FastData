using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Library.Testing.Harness.Enums;
using Genbox.FastData.Library.Testing.Helpers;
using Genbox.FastData.Library.Testing.Misc;

namespace Genbox.FastData.Library.Testing.Harness;

internal abstract class HarnessBase(BootstrapBase bootstrap, DockerManager dockerManager)
{
    private protected BootstrapBase BootstrapInstance { get; } = bootstrap;

    public string Name => BootstrapInstance.Name;
    public ICodeGenerator Generator => BootstrapInstance.Generator;

    protected async Task<ProcessResult> RunAsync(string program, string id, bool useCache, CancellationToken token = default)
    {
        string fileName = id + BootstrapInstance.Ext;
        string fullPath = Path.Combine(BootstrapInstance.RootDir, fileName);

        string command = string.Format(CultureInfo.InvariantCulture, BootstrapInstance.CommandTemplate, fileName, id);

        bool cacheEnabled = BootstrapInstance.Type == HarnessType.Test && useCache;
        string hashFile = string.Empty;
        string programHash = string.Empty;

        if (cacheEnabled)
        {
            hashFile = fullPath + ".fastdata.hash";
            programHash = ComputeHash(program);

            if (File.Exists(fullPath) && await HashMatchesAsync(hashFile, programHash, token).ConfigureAwait(false))
                return new ProcessResult(1, string.Empty, string.Empty);
        }

        await File.WriteAllTextAsync(fullPath, program, token).ConfigureAwait(false);

        ProcessResult res = await dockerManager.RunInContainerAsync(BootstrapInstance.DockerImage, BootstrapInstance.RootDir, command, token).ConfigureAwait(false);

        if (res.ExitCode != 0 && (res.ExitCode != 1 || HasError(res.StandardError)))
            throw new InvalidOperationException($"Failed to compile or run. Exit code: {res.ExitCode}\nSTDOUT:\n{res.StandardOutput}\nSTDERR:\n{res.StandardError}");

        if (cacheEnabled && res.ExitCode == 1)
            await File.WriteAllTextAsync(hashFile, programHash, token).ConfigureAwait(false);

        return res;
    }

    protected async Task BuildProgramAsync(string program, string id, CancellationToken token = default)
    {
        string fileName = id + BootstrapInstance.Ext;
        string fullPath = Path.Combine(BootstrapInstance.RootDir, fileName);
        await File.WriteAllTextAsync(fullPath, program, token).ConfigureAwait(false);

        if (BootstrapInstance.BuildCommandTemplate == null)
            return;

        string command = string.Format(CultureInfo.InvariantCulture, BootstrapInstance.BuildCommandTemplate, fileName, id);
        ProcessResult res = await dockerManager.RunInContainerAsync(BootstrapInstance.DockerImage, BootstrapInstance.RootDir, command, token).ConfigureAwait(false);

        if (res.ExitCode != 0)
            throw new InvalidOperationException($"Failed to compile benchmark. Exit code: {res.ExitCode}\nSTDERR:\n{res.StandardError}");
    }

    protected async Task<ProcessResult> RunProgramAsync(string id, string arguments, CancellationToken token = default)
    {
        if (BootstrapInstance.RunCommandTemplate == null)
            throw new InvalidOperationException("The bootstrap does not define a benchmark run command.");

        string fileName = id + BootstrapInstance.Ext;
        string command = string.Format(CultureInfo.InvariantCulture, BootstrapInstance.RunCommandTemplate, fileName, id, arguments);
        ProcessResult res = await dockerManager.RunInContainerAsync(BootstrapInstance.DockerImage, BootstrapInstance.RootDir, command, token).ConfigureAwait(false);

        if (res.ExitCode != 0)
            throw new InvalidOperationException($"Failed to run benchmark. Exit code: {res.ExitCode}\nSTDERR:\n{res.StandardError}");

        return res;
    }

    public override string ToString() => BootstrapInstance.Name;

    private static bool HasError(string standardError)
    {
        if (string.IsNullOrWhiteSpace(standardError))
            return false;

        return standardError.Contains("error", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<bool> HashMatchesAsync(string hashFile, string programHash, CancellationToken token)
    {
        if (!File.Exists(hashFile))
            return false;

        string storedHash = await File.ReadAllTextAsync(hashFile, token).ConfigureAwait(false);
        return string.Equals(storedHash, programHash, StringComparison.Ordinal);
    }

    private static string ComputeHash(string program)
    {
        byte[] data = System.Text.Encoding.UTF8.GetBytes(program);
        byte[] hash = SHA256.HashData(data);
        return Convert.ToHexString(hash);
    }
}