using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace Genbox.FastData.SourceGenerator;

// Generation deliberately runs outside the compiler host so the engine can use .NET 10.
[SuppressMessage("MicrosoftCodeAnalysisCorrectness", "RS1035:Do not use APIs banned for analyzers", Justification = "The .NET Standard entry point launches its bundled .NET 10 generation worker.")]
internal static class WorkerClient
{
    // The extracted worker is intentionally kept in temp (named by content hash) so later calls and compiler processes reuse it.
    private static readonly Lazy<string> _workerDirectory = new Lazy<string>(ExtractWorker, LazyThreadSafetyMode.PublicationOnly);

    [SuppressMessage("Usage", "VSTHRD002:Avoid problematic synchronous waits", Justification = "Roslyn requires synchronous output; both redirected pipes are drained asynchronously without capturing the compiler synchronization context.")]
    public static string Generate(GenerationRequest request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string directory = _workerDirectory.Value;

        ProcessStartInfo startInfo = new ProcessStartInfo
        {
            FileName = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet",
            Arguments = "exec \"" + Path.Combine(directory, "FastData.SourceGenerator.Worker.dll") + "\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        using Process process = Process.Start(startInfo) ?? throw new InvalidOperationException("Unable to start the FastData worker. Install the .NET 10 runtime.");
        using CancellationTokenRegistration registration = token.Register(() => Stop(process));

        try
        {
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> error = process.StandardError.ReadToEndAsync();
            request.Write(process.StandardInput.BaseStream);
            process.StandardInput.Close();
            process.WaitForExit();
            token.ThrowIfCancellationRequested();
            string source = output.GetAwaiter().GetResult();
            string diagnostics = error.GetAwaiter().GetResult();
            if (process.ExitCode != 0)
                throw new InvalidOperationException("FastData worker failed. The .NET 10 runtime is required. " + diagnostics);

            return source;
        }
        catch
        {
            token.ThrowIfCancellationRequested();
            throw;
        }
        finally
        {
            Stop(process);
            process.WaitForExit();
        }
    }

    [SuppressMessage("Security", "S5443:Using publicly writable directories is security-sensitive", Justification = "The directory name is derived from the worker content hash and is published by an atomic move of a private copy.")]
    private static string ExtractWorker()
    {
        byte[] zip;

        using (Stream resource = OpenResource())
        using (MemoryStream buffer = new MemoryStream())
        {
            resource.CopyTo(buffer);
            zip = buffer.ToArray();
        }

        StringBuilder name = new StringBuilder("FastData-");

        using (SHA256 hash = SHA256.Create())
        {
            byte[] digest = hash.ComputeHash(zip);
            for (int i = 0; i < 16; i++)
                name.Append(digest[i].ToString("x2", CultureInfo.InvariantCulture));
        }

        string root = Path.GetTempPath();
        string final = Path.Combine(root, name.ToString());
        if (Directory.Exists(final))
            return final;

        // Extract into a private sibling and publish it with an atomic move, so the final directory is never partial.
        string temp = Path.Combine(root, name + "-" + Guid.NewGuid().ToString("N") + ".tmp");

        try
        {
            Extract(zip, temp);

            try
            {
                Directory.Move(temp, final);
            }
            catch (IOException) when (Directory.Exists(final))
            {
                // Another process published the same worker first; use theirs.
            }
        }
        finally
        {
            DeleteQuietly(temp);
        }

        return final;
    }

    private static void Extract(byte[] zip, string directory)
    {
        using MemoryStream stream = new MemoryStream(zip);
        using ZipArchive archive = new ZipArchive(stream, ZipArchiveMode.Read);
        string fullDirectory = Path.GetFullPath(directory) + Path.DirectorySeparatorChar;

        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            string path = Path.GetFullPath(Path.Combine(directory, entry.FullName));
            if (!path.StartsWith(fullDirectory, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The FastData generation worker contains an invalid entry.");

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (entry.Name.Length == 0)
                continue;

            using Stream input = entry.Open();
            using FileStream output = File.Create(path);
            input.CopyTo(output);
        }
    }

    private static Stream OpenResource() => typeof(WorkerClient).GetTypeInfo().Assembly.GetManifestResourceStream("FastData.Worker.zip") ?? throw new InvalidOperationException("The FastData generation worker is missing.");

    private static void DeleteQuietly(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, true);
        }
        catch (IOException)
        {
            // Best effort cleanup of a leftover temporary copy.
        }
        catch (UnauthorizedAccessException)
        {
            // Best effort cleanup of a leftover temporary copy.
        }
    }

    private static void Stop(Process process)
    {
        try
        {
            if (!process.HasExited)
                process.Kill();
        }
        catch (InvalidOperationException)
        {
            // The process can exit between HasExited and Kill.
        }
    }
}