namespace Genbox.FastData.Generator.Harness.Execution;

internal sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError);