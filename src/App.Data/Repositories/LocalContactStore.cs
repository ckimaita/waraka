using App.Core.Contacts;
using App.Data.Sqlite;

namespace App.Data.Repositories;

public sealed class LocalContactStore(SqliteConnectionFactory connections, SqliteWriteQueue writes) : ILocalContactStore
{
    public Task<IReadOnlyList<LocalContact>> ListAsync(string search = "", int limit = 200, CancellationToken token = default) => QueryAsync(search, limit, null, token);
    public async Task<LocalContact?> FindAsync(long id, CancellationToken token = default) => (await QueryAsync("", 1, id, token)).FirstOrDefault();
    private async Task<IReadOnlyList<LocalContact>> QueryAsync(string search, int limit, long? id, CancellationToken token)
    {
        if (limit is < 1 or > 1001 || search.Length > 512) throw new ArgumentOutOfRangeException(nameof(limit));
        await using var connection = await connections.OpenAsync(token); await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT c.id,c.display_name,c.notes,
            (SELECT json_group_array(addr) FROM contact_emails WHERE contact_id=c.id),
            (SELECT json_group_array(number) FROM contact_phones WHERE contact_id=c.id),c.uid,c.vcard_text
            FROM contacts c WHERE c.is_local=1 AND c.account_id IS NULL AND ($id IS NULL OR c.id=$id)
            AND ($q='' OR instr(lower(COALESCE(c.display_name,'')),lower($q))>0
              OR EXISTS(SELECT 1 FROM contact_emails e WHERE e.contact_id=c.id AND instr(lower(e.addr),lower($q))>0)
              OR EXISTS(SELECT 1 FROM contact_phones p WHERE p.contact_id=c.id AND instr(lower(p.number),lower($q))>0))
            ORDER BY c.display_name COLLATE NOCASE,c.id LIMIT $limit
            """;
        command.Parameters.AddWithValue("$id", (object?)id ?? DBNull.Value); command.Parameters.AddWithValue("$q", search.Trim()); command.Parameters.AddWithValue("$limit", limit);
        await using var reader = await command.ExecuteReaderAsync(token); var result = new List<LocalContact>();
        while (await reader.ReadAsync(token)) result.Add(new(reader.GetInt64(0), reader.IsDBNull(1) ? "" : reader.GetString(1),
            System.Text.Json.JsonSerializer.Deserialize<string[]>(reader.GetString(3)) ?? [], System.Text.Json.JsonSerializer.Deserialize<string[]>(reader.GetString(4)) ?? [], reader.IsDBNull(2) ? "" : reader.GetString(2), reader.IsDBNull(5) ? null : reader.GetString(5), reader.IsDBNull(6) ? null : reader.GetString(6)));
        return result;
    }
    public Task<long> SaveAsync(LocalContact contact, CancellationToken token = default)
    {
        Validate(contact);
        return writes.ExecuteAsync((connection, transaction, ct) => SaveCoreAsync(connection, transaction, contact, ct), token);
    }
    private static void Validate(LocalContact contact)
    {
        if (contact.Id < 0 || string.IsNullOrWhiteSpace(contact.DisplayName) || contact.DisplayName.Length > 512 || contact.Notes.Length > 32768
            || contact.Emails.Count > 20 || contact.Phones.Count > 20 || contact.DisplayName.Any(char.IsControl)
            || contact.Emails.Any(e => e.Length is 0 or > 320 || e.Any(char.IsControl) || !ValidAddress(e))
            || contact.Phones.Any(p => p.Length is 0 or > 100 || p.Any(char.IsControl)) || contact.Uid?.Length > 1024 || contact.Uid?.Any(char.IsControl) == true || contact.RawVCard?.Length > 65536) throw new ArgumentException(nameof(contact));
    }
    private static bool ValidAddress(string value)
    {
        try { return new System.Net.Mail.MailAddress(value).Address == value; } catch (FormatException) { return false; }
    }
    public Task<ContactImportResult> ImportAsync(IReadOnlyList<LocalContact> contacts, CancellationToken token = default)
    {
        if (contacts.Count is < 1 or > 1000 || contacts.Sum(c => (long)(c.RawVCard?.Length ?? 0)) > 2_097_152) throw new ArgumentException(nameof(contacts));
        foreach (var contact in contacts) { Validate(contact); if (contact.Id != 0 || string.IsNullOrWhiteSpace(contact.Uid)) throw new ArgumentException(nameof(contacts)); }
        return writes.ExecuteAsync(async (connection, transaction, ct) =>
        {
            var added = 0; var skipped = 0;
            foreach (var contact in contacts)
            {
                await using var query = connection.CreateCommand(); query.Transaction = transaction;
                query.CommandText = "SELECT count(*) FROM contacts WHERE is_local=1 AND account_id IS NULL AND uid=$uid"; query.Parameters.AddWithValue("$uid", contact.Uid);
                if ((long)(await query.ExecuteScalarAsync(ct))! > 0) { skipped++; continue; }
                await SaveCoreAsync(connection, transaction, contact, ct); added++;
            }
            return new ContactImportResult(added, skipped);
        }, token);
    }
    private static async Task<long> SaveCoreAsync(Microsoft.Data.Sqlite.SqliteConnection connection, Microsoft.Data.Sqlite.SqliteTransaction transaction, LocalContact contact, CancellationToken ct)
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = contact.Id == 0
            ? "INSERT INTO contacts(uid,display_name,notes,vcard_text,is_local) VALUES($uid,$name,$notes,$raw,1); SELECT last_insert_rowid();"
            : "UPDATE contacts SET display_name=$name,notes=$notes WHERE id=$id AND is_local=1 AND account_id IS NULL RETURNING id";
        command.Parameters.AddWithValue("$id", contact.Id); command.Parameters.AddWithValue("$uid", contact.Uid ?? Guid.NewGuid().ToString("N"));
        command.Parameters.AddWithValue("$name", contact.DisplayName.Trim()); command.Parameters.AddWithValue("$notes", contact.Notes); command.Parameters.AddWithValue("$raw", (object?)contact.RawVCard ?? DBNull.Value);
        var value = await command.ExecuteScalarAsync(ct); if (value is null) throw new InvalidOperationException(); var id = (long)value;
        command.Parameters.Clear(); command.CommandText = "DELETE FROM contact_emails WHERE contact_id=$id; DELETE FROM contact_phones WHERE contact_id=$id"; command.Parameters.AddWithValue("$id", id); await command.ExecuteNonQueryAsync(ct);
        foreach (var email in contact.Emails.Select(e => e.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            command.Parameters.Clear(); command.CommandText = "INSERT INTO contact_emails(contact_id,addr) VALUES($id,$value)"; command.Parameters.AddWithValue("$id", id); command.Parameters.AddWithValue("$value", email); await command.ExecuteNonQueryAsync(ct);
        }
        foreach (var phone in contact.Phones.Select(p => p.Trim()).Distinct(StringComparer.Ordinal))
        {
            command.Parameters.Clear(); command.CommandText = "INSERT INTO contact_phones(contact_id,number) VALUES($id,$value)"; command.Parameters.AddWithValue("$id", id); command.Parameters.AddWithValue("$value", phone); await command.ExecuteNonQueryAsync(ct);
        }
        return id;
    }
    public Task DeleteAsync(long id, CancellationToken token = default) => writes.ExecuteAsync(async (connection, transaction, ct) =>
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "DELETE FROM contacts WHERE id=$id AND is_local=1 AND account_id IS NULL"; command.Parameters.AddWithValue("$id", id); await command.ExecuteNonQueryAsync(ct); return true;
    }, token);
}
