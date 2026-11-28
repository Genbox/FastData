using System;
using System.IO;
using System.Linq;
using System.Text;

namespace Genbox.FastData.Library.Ir.Tests;

internal static class IrSmtDiagnosticFiles
{
    internal static string Write(string directoryName, string identity, string diagnostic, string extension)
    {
        try
        {
            string directory = Path.Combine(AppContext.BaseDirectory, directoryName);
            Directory.CreateDirectory(directory);
            string safe = string.Concat(identity.Take(100).Select(unit => char.IsAsciiLetterOrDigit(unit) ? unit : '-'));
            string path = Path.Combine(directory, $"{safe}-{DateTime.UtcNow:yyyyMMddTHHmmssfffffff}-{Guid.NewGuid():N}{extension}");
            using FileStream stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            using StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(false));
            writer.Write(diagnostic.TrimEnd('\r', '\n'));
            return path;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // A secondary artifact failure must never replace the original case,
            // solver status, or encoder exception carried by the caller.
            return $"Artifact unavailable: {exception.GetType().Name}: {exception.Message}";
        }
    }
}