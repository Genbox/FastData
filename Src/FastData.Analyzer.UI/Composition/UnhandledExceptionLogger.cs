using Avalonia.Threading;
using Microsoft.Extensions.Logging;

namespace Genbox.FastData.Analyzer.UI.Composition;

/// <summary>Logs exceptions that would otherwise end the process without a trace. It never marks them handled, so the application still fails fast.</summary>
internal sealed partial class UnhandledExceptionLogger(ILogger<UnhandledExceptionLogger> logger) : IDisposable
{
    private Dispatcher? _dispatcher;

    // A UI-thread exception that nobody handles escapes the dispatcher and is reported again by the AppDomain; it is logged once.
    private Exception? _lastLogged;

    public void Dispose()
    {
        if (_dispatcher == null)
            return;

        _dispatcher.UnhandledException -= OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException -= OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
        _dispatcher = null;
    }

    public void Attach(Dispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);

        if (_dispatcher != null)
            throw new InvalidOperationException("The logger is already attached.");

        _dispatcher = dispatcher;
        dispatcher.UnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    private void OnDispatcherUnhandledException(object? sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _lastLogged = e.Exception;
        LogUnhandledUiException(e.Exception);
    }

    internal void OnDomainUnhandledException(object? sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception exception && !ReferenceEquals(exception, _lastLogged))
            LogUnhandledException(exception, e.IsTerminating);
    }

    internal void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e) => LogUnobservedTaskException(e.Exception);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Unhandled exception on the UI thread")]
    private partial void LogUnhandledUiException(Exception exception);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Unhandled exception (terminating: {IsTerminating})")]
    private partial void LogUnhandledException(Exception exception, bool isTerminating);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unobserved task exception")]
    private partial void LogUnobservedTaskException(Exception exception);
}