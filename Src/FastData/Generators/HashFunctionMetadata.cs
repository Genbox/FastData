namespace Genbox.FastData.Generators;

/// <summary>Describes the hash used by a lookup without inspecting generated source.</summary>
/// <param name="Name">Display name supplied by the hash implementation.</param>
/// <param name="HashInstructionCount">Static operation count, computed from an expression or fixed by the hash implementation.</param>
/// <param name="TakesLength">Whether the hash accepts a string length argument.</param>
/// <param name="LengthMultiplier">Multiplier converting the generator's string length units into hash byte length.</param>
public sealed record HashFunctionMetadata(string Name, int HashInstructionCount, bool TakesLength, int LengthMultiplier);