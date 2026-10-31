namespace Genbox.FastData.Library.Testing.TestClasses;

internal readonly record struct BenchmarkQueries(Array Keys, int ExpectedFoundCount, bool ValidateFoundCount);