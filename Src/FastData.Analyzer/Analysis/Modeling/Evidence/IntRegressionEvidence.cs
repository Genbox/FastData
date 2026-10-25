using System.Runtime.InteropServices;

namespace Genbox.FastData.Analyzer.Analysis.Modeling.Evidence;

[StructLayout(LayoutKind.Auto)]
internal readonly record struct IntRegressionEvidence(int Count, double RSquared, double Slope, double Intercept);