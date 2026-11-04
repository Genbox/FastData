using System.Globalization;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generator.Building;
using Genbox.FastData.Generators.EarlyExits;
using Genbox.FastData.Library.Ir.Interop;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generator.Lowering;

/// <summary>Lowers built-in rejection predicates directly into the lookup, caching reads at their first use.</summary>
internal sealed class EarlyExitLowerer(FastDataProgramBuilder builder, EarlyExitPlan plan) : IEarlyExitIrContext
{
    private readonly List<IrStatement> _statements = new List<IrStatement>();
    private readonly Dictionary<(int Offset, bool IgnoreCase), IrExpression> _units = new Dictionary<(int, bool), IrExpression>();
    private IrExpression? _length;
    private IrFunctionId? _fold = builder.Keys.FoldFunctionId;

    internal List<IrStatement> Build()
    {
        foreach (IEarlyExit exit in plan.Exits)
        {
            IrExpression condition = plan.GetCondition(exit, this);
            _statements.Add(If(condition, Return(I32(-1))));
        }
        return _statements;
    }

    public IrExpression Key => Read(builder.KeyParameterId);

    public IrExpression Length()
    {
        return _length ??= Cache("length", builder.Text.Length(Key));
    }

    public IrExpression UnitAt(int offset, bool ignoreCase)
    {
        if (_units.TryGetValue((offset, ignoreCase), out IrExpression? cached))
            return cached;
        IrFunctionId? fold = ignoreCase ? _fold ??= LookupText.CreateAsciiFold(builder.Program) : null;
        IrExpression index = offset < 0 ? Add(Length(), I32(offset)) : I32(offset);
        IrExpression value = Convert(IrType.U32, builder.Text.UnitAt(Key, index, fold));
        string suffix = offset < 0 ? "Neg" + (-(long)offset).ToString(CultureInfo.InvariantCulture) : offset.ToString(CultureInfo.InvariantCulture);
        IrExpression variable = Cache((ignoreCase ? "unitAtAsciiLower" : "unitAt") + suffix, value);
        _units.Add((offset, ignoreCase), variable);
        return variable;
    }

    public IrExpression EqualsAt(string fragment, int offset, bool ignoreCase)
    {
        IrFunctionId? fold = ignoreCase ? _fold ??= LookupText.CreateAsciiFold(builder.Program) : null;
        IrLiteral value = IrClrConverter.FromValue(fragment, IrType.String, builder.Program.Text.Encoding);
        return offset < 0 ? builder.Text.EndsWith(Key, value, fold) : builder.Text.EqualsAt(Key, I32(offset), value, fold);
    }

    public IrExpression IsAscii() => builder.Text.IsAscii(Key);

    private IrExpression Cache(string name, IrExpression value)
    {
        IrVariableId variable = builder.FindLocal(name, value.Type);
        _statements.Add(Assign(variable, value));
        return Read(variable);
    }
}