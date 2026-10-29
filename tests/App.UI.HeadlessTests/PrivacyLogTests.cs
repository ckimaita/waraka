using App.Desktop.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace App.UI.HeadlessTests;

public sealed class PrivacyLogTests
{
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
