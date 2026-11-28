using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Analysis.Properties;
using Genbox.FastData.Internal.Misc;

namespace Genbox.FastData.Internal.Helpers;

internal static class FitnessHelper
{
    internal static double CalculateFitness(StringKeyProperties props, ArraySegment segment, HashProgram program) => CalculateFitness(props, segment, program.NodeCount);

    internal static double CalculateFitness(StringKeyProperties props, ArraySegment segment, int nodeCount)
    {
        //The length of segment is a factor
        int minLen = props.LengthData.MinByteLength;

        // Length == -1 means unconstrained (full-tail): the hash reads all bytes from
        // the segment offset to the end of the string. Treat it as minLen for fitness
        // scoring so that full-string hashing gets the lowest segment fitness.
        int segLen = segment.Length == -1 ? minLen : segment.Length;
        double segFit;

        if (minLen > 1)
        {
            segFit = (minLen - segLen) / (double)(minLen - 1);

            if (segFit < 0.0)
                segFit = 0.0;
            else if (segFit > 1.0)
                segFit = 1.0;
        }
        else
            segFit = segLen == 1 ? 1.0 : 0.0;

        //The number of operations is a factor
        double countFit = 1.0 / nodeCount;

        return (segFit + countFit) / 2.0;
    }
}