namespace App.Core.Mail;

public interface IRemoteContentPolicy
{
    Task<bool> IsAllowedAsync(string sender, CancellationToken cancellationToken = default);
    Task AllowAsync(string sender, CancellationToken cancellationToken = default);
}
