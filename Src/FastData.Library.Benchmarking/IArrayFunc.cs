namespace Genbox.FastData.Library.Benchmarking;

/// <summary>Calls a generic function with the concrete element type of an analyzer key array.</summary>
internal interface IArrayFunc<out TResult>
{
    TResult Invoke<T>(T[] values) where T : notnull;
}