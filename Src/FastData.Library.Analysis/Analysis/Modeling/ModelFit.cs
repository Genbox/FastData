using System.Runtime.InteropServices;
using Genbox.FastData.Library.Analysis.Analysis.Enums;

namespace Genbox.FastData.Library.Analysis.Analysis.Modeling;

/// <summary>Describes heuristic model evidence. Neither score is a probability or a measured prediction error.</summary>
/// <param name="Type">The candidate model, or Other when no candidate meets the recognition threshold.</param>
/// <param name="Score">The undamped heuristic fit quality in [0, 1]. Scores from different families use different evidence.</param>
/// <param name="RecognitionScore">The fit score damped by n/(n+2) for its sample count. This is a ranking heuristic, not calibrated confidence.</param>
/// <remarks>Other has zero scores; rejecting the supported candidates does not establish a fit to an alternative model.</remarks>
[StructLayout(LayoutKind.Auto)]
public readonly record struct ModelFit(ModelType Type, double Score, double RecognitionScore);