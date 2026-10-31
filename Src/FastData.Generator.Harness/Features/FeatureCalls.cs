using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generator.Harness.Features;

/// <summary>The calls a feature program registers, in registration order.</summary>
internal sealed class FeatureCalls
{
    private readonly List<(IrFunctionId Function, IrLiteral[] Arguments)> _calls = new List<(IrFunctionId, IrLiteral[])>();
    private readonly List<IrFunctionId> _functions = new List<IrFunctionId>();

    public int Count => _calls.Count;
    public IReadOnlyList<IrFunctionId> Functions => _functions;
    public (IrFunctionId Function, IrLiteral[] Arguments) this[int index] => _calls[index];

    public void Add(IrFunctionId function, params IrLiteral[] arguments)
    {
        if (!_functions.Contains(function))
            _functions.Add(function);

        _calls.Add((function, arguments));
    }
}