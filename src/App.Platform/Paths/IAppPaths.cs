namespace App.Platform.Paths;

public interface IAppPaths
{
    string ApplicationDataDirectory { get; }
    string DatabaseFile { get; }
    string LogDirectory { get; }
    string SettingsFile { get; }
    string SecretsFile { get; }
}

public sealed class AppPaths : IAppPaths
{
    public AppPaths(string? applicationDataDirectory = null)
    {
        ApplicationDataDirectory = applicationDataDirectory ?? ResolveApplicationDataDirectory();
        Directory.CreateDirectory(ApplicationDataDirectory);
        LogDirectory = Path.Combine(ApplicationDataDirectory, "logs");
        Directory.CreateDirectory(LogDirectory);
        DatabaseFile = Path.Combine(ApplicationDataDirectory, "waraka.db");
        SettingsFile = Path.Combine(ApplicationDataDirectory, "settings.json");
        SecretsFile = Path.Combine(ApplicationDataDirectory, "secrets.dat");
    }

    public string ApplicationDataDirectory { get; }
    public string DatabaseFile { get; }
    public string LogDirectory { get; }
    public string SettingsFile { get; }
    public string SecretsFile { get; }

    private static string ResolveApplicationDataDirectory()
    {
        if (OperatingSystem.IsLinux())
        {
            var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            return Path.Combine(
                string.IsNullOrWhiteSpace(dataHome)
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share")
                    : dataHome,
                "waraka");
        }

        var applicationData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(applicationData, "Byte10", "Waraka");
    }
}
