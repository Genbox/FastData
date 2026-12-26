using System.Runtime.CompilerServices;
using Genbox.FastData.Generator.Prepared;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Visiting;

namespace Genbox.FastData.Generator.Preparation;

/// <summary>Names aggregate and large text literals and orders their declarations by dependency.</summary>
internal sealed class DataPreparation(Func<IrArrayLiteral, bool>? inlineElements, CancellationToken token) : IrWalker
{
    private const int InlineTextLimit = 4096;
    private readonly List<PreparedData> _declarations = [];
    private readonly Dictionary<IrLiteral, string> _names = new Dictionary<IrLiteral, string>();
    private readonly Dictionary<IrStringLiteral, string> _textReferences = new Dictionary<IrStringLiteral, string>(ReferenceEqualityComparer.Instance);
    private readonly HashSet<IrExpression> _visited = new HashSet<IrExpression>(ReferenceEqualityComparer.Instance);
    private int _next;
    private List<PreparedData>? _textStorage;

    private void Add(PreparedData data)
    {
        token.ThrowIfCancellationRequested();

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
        // Exports are never referenced, so backends can declare them after all private data.
        if (!data.Exported && data.Value is IrArrayLiteralBase or IrRecordLiteral)
            _names.TryAdd(data.Value, data.Name);

        _declarations.Add(data);
    }

    public static PreparedEmissionPlan Build(IReadOnlyList<PreparedData> data, IReadOnlyList<PreparedFunction> functions, Func<IrArrayLiteral, bool>? inlineElements = null, CancellationToken token = default)
    {
        DataPreparation preparation = new DataPreparation(inlineElements, token);
        foreach (PreparedData declaration in data)
            preparation.Add(declaration);

        foreach (PreparedFunction function in functions)
            preparation.Visit(function.Function);

        // Embedded text owns private storage. Otherwise the first named declaration owns the payload.
        foreach (PreparedData declaration in data)
        {
            if (!declaration.Exported && declaration.Value is IrStringLiteral { Value.Length: > InlineTextLimit } text)
                preparation.BindText(text, declaration.Name);
        }

        // An embedded use can be discovered after an explicit declaration of the same text.
        if (preparation._textStorage is {} textStorage)
            preparation._declarations.InsertRange(0, textStorage);

        return new PreparedEmissionPlan(preparation._declarations, functions, preparation._names, preparation._textReferences);
    }

    public override void Visit(IrExpression expression)
    {
        token.ThrowIfCancellationRequested();
        if (expression is IrVariableExpression or IrDataExpression or IrLiteral and not (IrArrayLiteralBase or IrRecordLiteral or IrStringLiteral { Value.Length: > InlineTextLimit }) || !_visited.Add(expression))
            return;

        RuntimeHelpers.EnsureSufficientExecutionStack();
        base.Visit(expression);
    }

    public override void VisitLiteral(IrLiteral literal)
    {
        if (literal is IrStringLiteral { Value.Length: > InlineTextLimit } text)
            BindText(text);
        else if (literal is IrArrayLiteralBase or IrRecordLiteral && !_names.ContainsKey(literal))
            Add(new PreparedData(PreparedNames.Name("fdLiteral", _next++), literal));
    }

    private void BindText(IrStringLiteral text, string? declarationName = null)
    {
        if (_textReferences.ContainsKey(text))
            return;

        if (!_names.TryGetValue(text, out string? name))
        {
            name = declarationName ?? PreparedNames.Name("fdLiteral", _next++);
            _names.Add(text, name);
            if (declarationName == null)
                (_textStorage ??= []).Add(new PreparedData(name, text));
        }

        _textReferences.Add(text, name);
    }
}