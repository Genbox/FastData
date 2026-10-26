namespace Genbox.FastData.Generators;

/// <summary>Describes the hash used by a lookup without inspecting generated source.</summary>
/// <param name="Name">Display name supplied by the hash implementation.</param>
/// <param name="ExpressionOperationCount">Static expression operation count, when available.</param>
/// <param name="TakesLength">Whether the hash accepts a string length argument.</param>
/// <param name="LengthMultiplier">Multiplier converting the generator's string length units into hash byte length.</param>
public sealed record HashFunctionMetadata(string Name, int? ExpressionOperationCount, bool TakesLength, int LengthMultiplier);