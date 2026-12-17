using System;

namespace Genbox.FastData.Library.Ir.Tests;

// These limits abort setup; they never truncate a formula or discharge an obligation.
internal sealed class IrSmtEncodingWork
{
    internal const int ExpansionLimit = 65_536;
    private int _calls;

    internal void Call()
    {
        if (++_calls > ExpansionLimit)
            throw new IrSmtResourceLimitException("External/defined call encoding exceeded the setup expansion limit.");
    }
}

internal sealed class IrSmtResourceLimitException(string message) : Exception(message);