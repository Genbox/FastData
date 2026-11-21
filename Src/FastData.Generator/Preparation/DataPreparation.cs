using Genbox.FastData.Generator.Prepared;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Visiting;

namespace Genbox.FastData.Generator.Preparation;

/// <summary>Names aggregate literals and orders their storage before the declarations that use them.</summary>
internal sealed class DataPreparation(Func<IrArrayLiteral, bool>? inlineElements) : IrWalker
{
    private readonly List<PreparedData> _declarations = [];
    private readonly Dictionary<IrLiteral, string> _names = new Dictionary<IrLiteral, string>();
    private int _next;

    private void Add(PreparedData data)
    {
        if (data.Value is IrArrayLiteral array && inlineElements?.Invoke(array) == true)
        {
            // Inlined elements only need storage when another declaration or function references them.
            foreach (IrLiteral element in array.Elements)
                base.VisitLiteral(element);

            data = new PreparedData(data.Name, data.Value, data.Exported) { InlineElements = true };
        }
        else
            base.VisitLiteral(data.Value);

        // The first name is the canonical reference; each explicitly named declaration is still emitted.
        if (data.Value is IrArrayLiteralBase or IrRecordLiteral)
            _names.TryAdd(data.Value, data.Name);

        _declarations.Add(data);
    }

    public static PreparedEmissionPlan Build(IReadOnlyList<PreparedData> data, IReadOnlyList<PreparedFunction> functions, Func<IrArrayLiteral, bool>? inlineElements = null)
    {
        DataPreparation preparation = new DataPreparation(inlineElements);
        foreach (PreparedData declaration in data)
            preparation.Add(declaration);

        foreach (PreparedFunction function in functions)
            preparation.Visit(function.Function);

        return new PreparedEmissionPlan(preparation._declarations, functions, preparation._names);
    }

    public override void VisitLiteral(IrLiteral literal)
    {
        if (literal is IrArrayLiteralBase or IrRecordLiteral && !_names.ContainsKey(literal))
            Add(new PreparedData(PreparedNames.Name("fdLiteral", _next++), literal));
    }
}