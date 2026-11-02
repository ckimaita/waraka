namespace App.Core.Contacts;

public sealed record LocalContact(long Id, string DisplayName, IReadOnlyList<string> Emails, IReadOnlyList<string> Phones, string Notes);
public interface ILocalContactStore
{
    Task<IReadOnlyList<LocalContact>> ListAsync(string search = "", int limit = 200, CancellationToken token = default);
    Task<long> SaveAsync(LocalContact contact, CancellationToken token = default);
    Task DeleteAsync(long id, CancellationToken token = default);
}
