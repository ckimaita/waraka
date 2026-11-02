namespace App.Core.Contacts;

public sealed record LocalContact(long Id, string DisplayName, IReadOnlyList<string> Emails, IReadOnlyList<string> Phones, string Notes, string? Uid = null, string? RawVCard = null, ContactOrigins Origins = ContactOrigins.Unknown, bool Reviewed = false);
public sealed record ContactImportResult(int Added, int Skipped);
public interface IContactDocumentCodec
{
    IReadOnlyList<LocalContact> ReadMany(string document);
    string WriteMany(IReadOnlyList<LocalContact> contacts);
}
public interface ILocalContactStore
{
    Task<IReadOnlyList<LocalContact>> ListAsync(string search = "", int limit = 200, CancellationToken token = default);
    async Task<IReadOnlyList<LocalContact>> ListByOriginAsync(string search, ContactOriginFilter filter, int limit = 200, CancellationToken token = default) => (await ListAsync(search, limit, token)).Where(c => AutomaticContactPolicy.Matches(c.Origins, filter)).ToArray();
    async Task<LocalContact?> FindAsync(long id, CancellationToken token = default) => (await ListAsync("", 1001, token)).FirstOrDefault(c => c.Id == id);
    Task<long> SaveAsync(LocalContact contact, CancellationToken token = default);
    Task<ContactImportResult> ImportAsync(IReadOnlyList<LocalContact> contacts, CancellationToken token = default) => throw new NotSupportedException();
    Task DeleteAsync(long id, CancellationToken token = default);
}
