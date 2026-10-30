namespace App.Desktop.Logging;

public interface IRedactedLogger
{
    void Information(string message);
    void Warning(string message);
    void Error(string message, Exception? exception = null);
}
