using App.Core.Mail;
using App.Data.Sqlite;

namespace App.Data;

public sealed class RecipientSuggestions(SqliteConnectionFactory connections) : IRecipientSuggestions
{
    public Task<IReadOnlyList<RecipientSuggestion>> FindAsync(long accountId, string text, CancellationToken token = default) => Task.Run<IReadOnlyList<RecipientSuggestion>>(async () =>
    {
        if (text.Trim().Length < 2) return [];
        await using var connection = await connections.OpenAsync(token); await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT address, MIN(name) FROM (
              SELECT e.addr AS address,c.display_name AS name FROM contact_emails e JOIN contacts c ON c.id=e.contact_id WHERE c.account_id=$account OR (c.account_id IS NULL AND c.is_local=1)
              UNION ALL
              SELECT m.from_addr,m.from_name FROM messages m JOIN folders f ON f.id=m.folder_id WHERE f.account_id=$account
            ) WHERE address IS NOT NULL AND instr(lower(address || ' ' || COALESCE(name,'')),lower($text))>0
            GROUP BY address COLLATE NOCASE ORDER BY address COLLATE NOCASE LIMIT 20
            """;
        command.Parameters.AddWithValue("$account", accountId); command.Parameters.AddWithValue("$text", text.Trim());
        await using var reader = await command.ExecuteReaderAsync(token); var result = new List<RecipientSuggestion>();
        while (await reader.ReadAsync(token))
        {
            var address = reader.GetString(0);
            if (address.Length <= 320 && !address.Any(char.IsControl)) result.Add(new(address, reader.IsDBNull(1) ? null : reader.GetString(1)));
        }
        return result;
    }, token);
}
