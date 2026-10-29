using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Parsing;

namespace App.Desktop.Logging;

/// <summary>
/// Fail-closed boundary: arbitrary templates, properties and exceptions never reach disk.
/// Add diagnostics only through an explicitly reviewed, non-content event schema.
/// </summary>
public sealed class PrivacyLogSink(ILogger destination) : ILogEventSink, IDisposable
{
    private static readonly MessageTemplate Template = new MessageTemplateParser().Parse("Application diagnostic event");
    public void Emit(LogEvent logEvent) => destination.Write(new LogEvent(logEvent.Timestamp, logEvent.Level,
        null, Template, Array.Empty<LogEventProperty>()));
    public void Dispose() => (destination as IDisposable)?.Dispose();
}
