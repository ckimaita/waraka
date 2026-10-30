namespace App.Core.Storage;

public interface IAppPreferences
{
    Task<long?> GetActiveAccountAsync(CancellationToken token = default) => Task.FromResult<long?>(null);
    Task SetActiveAccountAsync(long? id, CancellationToken token = default) => Task.CompletedTask;
    Task<string?> GetCultureAsync(CancellationToken cancellationToken = default);
    Task SetCultureAsync(string culture, CancellationToken cancellationToken = default);
}
