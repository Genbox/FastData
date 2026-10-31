using System.Runtime.InteropServices;

namespace Genbox.FastData.Library.Analysis.Analysis.Modeling;

/// <summary>Reusable candidate scores before allocating the final immutable report model set.</summary>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct FloatModelFits(ModelFit Linear, ModelFit Exponential, ModelFit PowerLaw, ModelFit UniformRandom)
{
    public ModelFit SelectedModel => ModelSelectionPolicy.Select([Linear, Exponential, PowerLaw, UniformRandom]);

    public ModelFitSet ToModelFitSet() => new ModelFitSet(Linear, Exponential, PowerLaw, UniformRandom);
}