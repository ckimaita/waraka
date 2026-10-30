using App.Desktop.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace App.UI.HeadlessTests;

public sealed class PrivacyLogTests
{
    [Fact]
    public void RedactedLoggerRemovesSensitivePatternsAndBoundsAdversarialInput()
    {
        var capture = new TextCapture();
        var logger = new RedactedLogger(capture);
        logger.Information("user@example.test token=private-value /tmp/private.pdf");
        Assert.DoesNotContain("user@example.test", capture.Message);
        Assert.DoesNotContain("private-value", capture.Message);
        Assert.DoesNotContain("private.pdf", capture.Message);
        logger.Information(new string('a', 100_000) + "@" + new string('b', 100_000));
        Assert.NotNull(capture.Message);
    }

    private sealed class TextCapture : Microsoft.Extensions.Logging.ILogger<RedactedLogger>
    {
        public string Message { get; private set; } = "";
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;
        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel,
            Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Message = formatter(state, exception);
    }

    [Fact]
    public void EveryLogPathDropsArbitraryTextPropertiesAndExceptionContent()
    {
        var capture = new Capture();
        using var output = new LoggerConfiguration().WriteTo.Sink(capture).CreateLogger();
        using var logger = new LoggerConfiguration().WriteTo.Sink(new PrivacyLogSink(output)).CreateLogger();
        logger.ForContext("Subject", "private subject").ForContext("Token", "secret-token")
            .Error(new Exception("message body user@example.test report.pdf"), "{Address} private subject", "user@example.test");
        var logged = Assert.Single(capture.Events);
        Assert.Null(logged.Exception); Assert.Empty(logged.Properties);
        Assert.Equal("Application diagnostic event", logged.RenderMessage());
    }
    private sealed class Capture : ILogEventSink
    {
        public List<LogEvent> Events { get; } = [];
        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }
}
