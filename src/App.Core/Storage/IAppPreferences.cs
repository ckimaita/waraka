namespace App.Core.Storage;

public interface IAppPreferences
{
    Task<string?> GetThemeAsync(CancellationToken token = default) => Task.FromResult<string?>(null);
    Task SetThemeAsync(string theme, CancellationToken token = default) => Task.CompletedTask;
    Task<string?> GetSignatureAsync(long accountId, CancellationToken token = default) => Task.FromResult<string?>(null);
    Task SetSignatureAsync(long accountId, string signature, CancellationToken token = default) => Task.CompletedTask;
    Task<long?> GetActiveAccountAsync(CancellationToken token = default) => Task.FromResult<long?>(null);
    Task SetActiveAccountAsync(long? id, CancellationToken token = default) => Task.CompletedTask;
    Task<string?> GetCultureAsync(CancellationToken cancellationToken = default);
    Task SetCultureAsync(string culture, CancellationToken cancellationToken = default);
}
