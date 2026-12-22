using System.Globalization;
using Genbox.FastData.Generator.Building;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.EarlyExits;
using Genbox.FastData.Library.Ir.Interop;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Optimization;

namespace Genbox.FastData.Generator.Lowering;

/// <summary>Lowers built-in rejection predicates directly into the lookup, caching reads at their first use.</summary>
internal sealed class EarlyExitLowerer(FastDataProgramBuilder builder, EarlyExitPlan plan, List<IrStatement> body, LookupFunctions? functions = null) : IEarlyExitIrContext
{
    private readonly Dictionary<(int Offset, bool IgnoreCase), IrExpression> _units = new Dictionary<(int, bool), IrExpression>();
    private List<(int Index, IrStatement Guard)>? _emissionGuards;
    private IrFunctionId? _fold = builder.Keys.FoldFunctionId;
    private IrExpression? _length;

    public IrExpression Key => Read(builder.KeyParameterId);

    public IrExpression Hash => Read(functions?.GetOrComputeHash() ?? throw new InvalidOperationException("This lookup does not provide a hash."));

    public IrExpression Length() => _length ??= Cache("length", builder.Text.Length(Key));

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

    internal void Lower()
    {
        foreach (IEarlyExit exit in plan.Exits)
        {
            IrExpression condition = plan.GetCondition(exit, this);
            IrReturnStatement miss = Return(I32(-1));
            if (plan.Optimize && exit.GetEmissionCondition(this) is {} emission)
                (_emissionGuards ??= []).Add((body.Count, If(emission, miss)));

            body.Add(If(condition, miss));
        }
    }

    internal IrBlock ForEmission(IrBlock block)
    {
        if (_emissionGuards == null)
            return block;

        IrStatement[] statements = block.Statements.ToArray();
        foreach ((int index, IrStatement guard) in _emissionGuards)
            statements[index] = guard;

        return new IrBlock(statements);
    }

    internal bool GuardsLengthRange(int minimum, long maximum)
    {
        if (_length is not IrVariableExpression length)
            return false;

        // Cached reads in the rejection prefix have a single assignment. A successful text length is nonnegative.
        IrOptimizationContext context = new IrOptimizationContext(new IrOptimizerOptions(), builder.Program.Text.Encoding);
        IrValueRange surviving = IrRangePropagation.AfterRejections(length, body.OfType<IrIfStatement>(), new IrExpressionReducer(context));
        return (minimum == 0 || surviving.Min >= minimum) && surviving.Max <= maximum;
    }

    private IrVariableExpression Cache(string name, IrExpression value)
    {
        IrVariableId variable = builder.FindLocal(name, value.Type);
        body.Add(Assign(variable, value));
        return Read(variable);
    }
}