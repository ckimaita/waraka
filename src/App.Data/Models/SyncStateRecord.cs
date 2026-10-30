namespace App.Data.Models;

public sealed record SyncStateRecord(
    long Id,
    long AccountId,
    string CollectionKey,
    string? Cursor,
    long? UidValidity,
    long? UidNext,
    long? HighestModSequence,
    string? ETag,
    long UpdatedUtc);
