namespace Genbox.FastData;

/// <summary>A selected early-exit strategy and its static expression cost.</summary>
public sealed record EarlyExitInfo(string Name, int ExpressionOperationCount);