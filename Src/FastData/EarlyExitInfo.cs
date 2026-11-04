namespace Genbox.FastData;

/// <summary>A selected early-exit strategy and its static IR predicate cost (excluding cached reads and helper bodies).</summary>
public sealed record EarlyExitInfo(string Name, int OperationCount);