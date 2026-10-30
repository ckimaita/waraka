using System.Text.Json;

namespace App.Core.Accounts;

public static class AccountKinds
{
    public const string Imap = "imap";
    public const string Graph = "graph";
}

public sealed record ImapAccountConfig(
    string Host,
    int Port = 993,
    bool UseSsl = true,
    string? UserName = null,
    string AuthenticationType = "oauth2",
    string? SmtpHost = null, int SmtpPort = 587, bool SmtpUseSsl = false, string? SmtpUserName = null)
{
    public bool IsValid =>
        !string.IsNullOrWhiteSpace(Host) &&
        Port is >= 1 and <= 65535 &&
        !string.IsNullOrWhiteSpace(UserName) &&
        (AuthenticationType.Equals("oauth2", StringComparison.OrdinalIgnoreCase) ||
         AuthenticationType.Equals("password", StringComparison.OrdinalIgnoreCase));
}

public sealed record AccountSyncPolicy(
    int WindowDays = 90,
    int SyncIntervalMinutes = 15,
    string MirrorMode = "window")
{
    public int WindowDays { get; init; } = WindowDays is < 1 or > 3650 ? 90 : WindowDays;
    public int SyncIntervalMinutes { get; init; } = SyncIntervalMinutes is < 1 or > 1440 ? 15 : SyncIntervalMinutes;
    public string MirrorMode { get; init; } = MirrorMode is "headers" or "window" or "full" ? MirrorMode : "window";
}

public sealed record AccountSummary(
    long Id,
    string DisplayName,
    string Kind,
    string Email);

public static class AccountConfigSerializer
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    public static string SerializeImapConfig(ImapAccountConfig config) =>
        JsonSerializer.Serialize(config, JsonOptions);

    public static ImapAccountConfig? DeserializeImapConfig(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return JsonSerializer.Deserialize<ImapAccountConfig>(json, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string SerializeSyncPolicy(AccountSyncPolicy policy) =>
        JsonSerializer.Serialize(policy, JsonOptions);

    public static AccountSyncPolicy? DeserializeSyncPolicy(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return JsonSerializer.Deserialize<AccountSyncPolicy>(json, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
