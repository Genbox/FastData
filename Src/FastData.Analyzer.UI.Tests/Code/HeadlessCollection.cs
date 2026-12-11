using System.Diagnostics.CodeAnalysis;

namespace Genbox.FastData.Analyzer.UI.Tests.Code;

/// <summary>
/// Headless tests run alone: the session binds Avalonia's UI dispatcher to its own thread, and a test on another thread
/// touching the dispatcher during that setup would steal it.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
[SuppressMessage("Design", "CA1515:Consider making public types internal", Justification = "xUnit requires collection definition classes to be public (xUnit1027).")]
public sealed class HeadlessCollection
{
    public const string Name = "Headless";

    private HeadlessCollection() {}
}