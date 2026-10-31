using Genbox.FastData.Generator.Operations;

namespace Genbox.FastData.Generator.Prepared;

/// <summary>A callable's generated name and optional native builtin implementation.</summary>
public sealed record PreparedCall(string Name, IrBuiltinOperation Operation);