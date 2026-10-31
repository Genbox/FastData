namespace Genbox.FastData.Library.Analysis.Analysis.Helpers;

internal static class CancellationHelper
{
    private const int PollingInterval = 4096;

    public static void ThrowIfCancellationRequested(int index, CancellationToken token)
    {
        if ((index & (PollingInterval - 1)) == 0)
            token.ThrowIfCancellationRequested();
    }
}