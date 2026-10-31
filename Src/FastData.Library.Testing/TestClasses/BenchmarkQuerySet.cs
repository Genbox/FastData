namespace Genbox.FastData.Library.Testing.TestClasses;

internal readonly record struct BenchmarkQuerySet(string[] Keys, int ExpectedFoundCount, bool ValidateFoundCount);