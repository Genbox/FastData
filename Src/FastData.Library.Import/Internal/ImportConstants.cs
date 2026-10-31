namespace Genbox.FastData.Library.Import.Internal;

internal static class ImportConstants
{
    internal const byte LineFeed = (byte)'\n';
    internal const byte CarriageReturn = (byte)'\r';

    // Largest UTF-8 value accepted on one line by both scanning and loading.
    internal const int MaximumLineLength = 8 * 1024 * 1024;
}