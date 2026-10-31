using System.Runtime.InteropServices;

namespace Genbox.FastData.Library.Analysis.Analysis.Modeling.Evidence;

[StructLayout(LayoutKind.Auto)]
internal readonly record struct IntRegressionEvidence(int Count, double RSquared, double Slope, double Intercept);