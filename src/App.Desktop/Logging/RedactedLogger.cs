using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

namespace App.Desktop.Logging;

public sealed class RedactedLogger(ILogger<RedactedLogger> logger) : IRedactedLogger
{
    private static readonly Regex EmailAddressPattern = new(@"\b[\w.%+-]+@[\w.-]+\.[A-Za-z]{2,}\b", RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex BearerTokenPattern = new(@"(?i)\b(?:bearer|token|password|secret)\s*[:=]\s*[^\s,;]+", RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex FileNamePattern = new(@"(?i)(?:[A-Za-z]:\\|/|\\)[^\s]+\.(?:eml|msg|pdf|docx?|xlsx?|zip|png|jpe?g)\b", RegexOptions.CultureInvariant | RegexOptions.Compiled);
    public void Information(string message) => logger.LogInformation("{Message}", Redact(message));

    public void Warning(string message) => logger.LogWarning("{Message}", Redact(message));

    public void Error(string message, Exception? exception = null)
    {
        if (exception is null)
        {
            logger.LogError("{Message}", Redact(message));
        }
        else
        {
            logger.LogError("{Message}", Redact(message));
        }
    }

    private static string Redact(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var result = EmailAddressPattern.Replace(message, "[REDACTED ADDRESS]");
        result = BearerTokenPattern.Replace(result, "[REDACTED TOKEN]");
        result = FileNamePattern.Replace(result, "[REDACTED FILENAME]");
        return result;
    }
}
