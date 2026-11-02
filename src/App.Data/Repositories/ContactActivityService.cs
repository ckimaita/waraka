using App.Core.Accounts;
using App.Core.Contacts;
using App.Core.Mail;
using App.Data.Sqlite;
using NodaTime;
using System.Globalization;
namespace App.Data.Repositories;

internal static class ContactActivitySql
{
    // Restrict contact identity to the personal address book; match exact normalized addresses.
    public const string Match = "m.id IN (SELECT id FROM messages WHERE from_normalized IN(SELECT e.normalized_addr FROM contact_emails e JOIN contacts c ON c.id=e.contact_id WHERE c.id=$contact AND c.is_local=1 AND c.account_id IS NULL) UNION SELECT r.message_id FROM message_recipients r WHERE r.kind IN('to','cc') AND r.normalized_addr IN(SELECT e.normalized_addr FROM contact_emails e JOIN contacts c ON c.id=e.contact_id WHERE c.id=$contact AND c.is_local=1 AND c.account_id IS NULL))";
}
public sealed class ContactActivityService(SqliteConnectionFactory connections, AttachmentRepository attachments, IActiveAccountScope account) : IContactActivityService
{
    public async Task<ContactActivity> LoadAsync(long contactId, CancellationToken token = default)
    {
        var empty = new ContactActivity([], [], 0, false); if (account.AccountId is not { } id) return empty;
        await using var connection = await connections.OpenAsync(token); await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT m.id,m.folder_id,m.subject,COALESCE(m.received_utc,m.date_utc) FROM messages m JOIN folders f ON f.id=m.folder_id WHERE f.account_id=$account AND (m.flags&24)=0 AND COALESCE(lower(f.role),'') NOT IN('drafts','junk','trash') AND " + ContactActivitySql.Match + " ORDER BY COALESCE(m.received_utc,m.date_utc) DESC,m.id DESC LIMIT 10"; cmd.Parameters.AddWithValue("$account", id); cmd.Parameters.AddWithValue("$contact", contactId);
        var messages = new List<ContactMessage>(); await using (var reader = await cmd.ExecuteReaderAsync(token)) while (await reader.ReadAsync(token)) messages.Add(new(reader.GetInt64(0).ToString(CultureInfo.InvariantCulture), reader.GetInt64(1).ToString(CultureInfo.InvariantCulture), reader.IsDBNull(2) ? null : reader.GetString(2), reader.IsDBNull(3) ? null : Instant.FromUnixTimeMilliseconds(reader.GetInt64(3))));
        var files = await attachments.QueryAsync(id, new(Limit: 5, ContactId: contactId), token);
        return account.AccountId == id ? new(messages, files.Items, files.Total) : empty;
    }
}
