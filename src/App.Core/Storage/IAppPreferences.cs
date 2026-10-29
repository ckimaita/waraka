namespace App.Core.Storage;

public interface IAppPreferences
{
    Task<string?> GetCultureAsync(CancellationToken cancellationToken = default);
    Task SetCultureAsync(string culture, CancellationToken cancellationToken = default);
}
