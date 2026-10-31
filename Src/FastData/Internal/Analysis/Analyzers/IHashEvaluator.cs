namespace Genbox.FastData.Internal.Analysis.Analyzers;

internal interface IHashEvaluator
{
    ulong Evaluate(byte[] data, int length);
    int CountCollisions(byte[][] keys, int[] buckets);
}