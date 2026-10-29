namespace App.Core.Storage;

public sealed record AccountStorageUsage(long AccountId, string DisplayName, long MessageCount, long AttachmentBytes);
public interface IStorageMaintenance
{
    Task<IReadOnlyList<AccountStorageUsage>> GetUsageAsync(CancellationToken cancellationToken = default);
    Task<bool> CheckIntegrityAsync(CancellationToken cancellationToken = default);
    Task VacuumAsync(CancellationToken cancellationToken = default);
}
