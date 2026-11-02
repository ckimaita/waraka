using NodaTime;

namespace App.Core.Contacts;

[Flags]
public enum ContactOrigins { Unknown = 0, Manual = 1, Imported = 2, AutomaticIncoming = 4, AutomaticOutgoing = 8, Synced = 16 }
public enum ContactOriginFilter { All, Manual, Automatic, Imported, Synced, Unknown }
public sealed record ContactCaptureFacts(bool Known, bool SingleSender, bool ListMessage, bool Bulk, bool Automated)
{
    public bool Eligible => Known && SingleSender && !ListMessage && !Bulk && !Automated;
}
public sealed record ContactCandidate(string Address, string? Name = null);
public sealed record AutomaticContactSettings(bool Enabled, Instant EnabledSince, IReadOnlyList<string> ExcludedLocalParts);
public interface IAutomaticContactSettings
{
    Task<AutomaticContactSettings> GetAsync(CancellationToken token = default);
    Task SaveAsync(bool enabled, IReadOnlyList<string> excludedLocalParts, CancellationToken token = default);
}
public interface IAutomaticContactWorker { Task ProcessAsync(long accountId, CancellationToken token = default); }
public static class AutomaticContactPolicy
{
    public static IReadOnlyList<string> DefaultExcludedParts { get; } = ["noreply", "no-reply", "donotreply", "do-not-reply", "mailer-daemon", "postmaster", "bounce", "bounces", "newsletter", "newsletters", "unsubscribe"];
    public static string Normalize(string address) => address.Trim().ToLowerInvariant();
    public static bool IsGeneric(string address, IReadOnlyList<string> excluded)
    {
        var at = address.LastIndexOf('@'); if (at < 1) return true; var local = address[..at].Split('+')[0]; return excluded.Contains(local, StringComparer.OrdinalIgnoreCase);
    }
    public static bool Matches(ContactOrigins origin, ContactOriginFilter filter) => filter switch
    {
        ContactOriginFilter.Manual => origin.HasFlag(ContactOrigins.Manual),
        ContactOriginFilter.Imported => origin.HasFlag(ContactOrigins.Imported),
        ContactOriginFilter.Synced => origin.HasFlag(ContactOrigins.Synced),
        ContactOriginFilter.Automatic => (origin & (ContactOrigins.AutomaticIncoming | ContactOrigins.AutomaticOutgoing)) != 0 && (origin & (ContactOrigins.Manual | ContactOrigins.Imported | ContactOrigins.Synced)) == 0,
        ContactOriginFilter.Unknown => origin == ContactOrigins.Unknown,
        _ => true
    };
}
