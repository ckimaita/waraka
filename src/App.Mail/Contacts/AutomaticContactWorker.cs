using App.Core.Contacts;
using App.Data.Repositories;
using MimeKit;

namespace App.Mail.Contacts;

public static class ContactHeaderClassifier
{
    public static ContactCaptureFacts? Classify(HeaderList? headers, bool singleSender)
    {
        if (headers is null) return null;
        if (headers.Count > 32 || headers.Any(h => h.Value.Length > 4096)) return new(false, singleSender, false, false, false);
        bool Has(string field) => headers.Any(h => h.Field.Equals(field, StringComparison.OrdinalIgnoreCase));
        var precedence = headers.Where(h => h.Field.Equals("Precedence", StringComparison.OrdinalIgnoreCase)).SelectMany(h => h.Value.Split([' ', '\t', ',', ';', '('], StringSplitOptions.RemoveEmptyEntries));
        var bulk = precedence.Any(t => t.Equals("bulk", StringComparison.OrdinalIgnoreCase) || t.Equals("list", StringComparison.OrdinalIgnoreCase) || t.Equals("junk", StringComparison.OrdinalIgnoreCase));
        var automatic = headers.Where(h => h.Field.Equals("Auto-Submitted", StringComparison.OrdinalIgnoreCase)).Any(h => !h.Value.Split(';')[0].Trim().Equals("no", StringComparison.OrdinalIgnoreCase));
        return new(true, singleSender, Has("List-Id") || Has("List-Unsubscribe"), bulk, automatic);
    }
}
public sealed class AutomaticContactWorker(AutomaticContactRepository repository) : IAutomaticContactWorker
{
    public async Task ProcessAsync(long accountId, CancellationToken token = default)
    {
        foreach (var job in await repository.PendingAsync(accountId, token))
        {
            var candidates = new List<ContactCandidate>();
            if (job.Kind == "outgoing" && job.Headers is { } prefix)
            {
                try
                {
                    // Only a bounded header prefix is read from SQLite, never attachment bodies.
                    var boundary = prefix.AsSpan().IndexOf("\r\n\r\n"u8); if (boundary < 0) boundary = prefix.AsSpan().IndexOf("\n\n"u8);
                    if (boundary >= 0)
                    {
                        using var stream = new MemoryStream(prefix, false); var headers = await HeaderList.LoadAsync(stream, token);
                        foreach (var header in headers.Where(h => h.Field.Equals("To", StringComparison.OrdinalIgnoreCase) || h.Field.Equals("Cc", StringComparison.OrdinalIgnoreCase)))
                        {
                            if (!InternetAddressList.TryParse(header.Value, out var parsed)) continue;
                            foreach (var address in parsed.Mailboxes) { if (candidates.Count >= 256) { candidates.Clear(); throw new InvalidDataException(); } candidates.Add(new(address.Address, address.Name)); }
                        }
                    }
                }
                catch (Exception e) when (e is FormatException or InvalidDataException or ArgumentException) { candidates.Clear(); }
            }
            await repository.ApplyAsync(job, candidates, token);
        }
    }
}
