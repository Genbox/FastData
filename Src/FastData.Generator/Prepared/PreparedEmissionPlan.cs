using Genbox.FastData.Generator.Preparation;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generator.Prepared;

/// <summary>Complete, dependency-ordered storage and functions for one emitted scope.</summary>
public sealed class PreparedEmissionPlan
{
    private readonly Dictionary<IrLiteral, string> _references;
    private readonly Dictionary<IrStringLiteral, string> _textReferences;

    internal PreparedEmissionPlan(IReadOnlyList<PreparedData> data, IReadOnlyList<PreparedFunction> functions, Dictionary<IrLiteral, string> references, Dictionary<IrStringLiteral, string> textReferences)
    {
        Data = data;
        Functions = functions;
        _references = references;
        _textReferences = textReferences;
    }

    public IReadOnlyList<PreparedData> Data { get; }
    public IReadOnlyList<PreparedFunction> Functions { get; }
    public string? Reference(IrLiteral literal) => literal is IrStringLiteral text ? _textReferences.GetValueOrDefault(text) : _references.GetValueOrDefault(literal);

    public static PreparedEmissionPlan Create(IReadOnlyList<PreparedData> data, IReadOnlyList<PreparedFunction> functions) => DataPreparation.Build(data, functions, token: CancellationToken.None);
}