namespace App.Data.Models;

public sealed record OutboxRecord(
    long Id,
    long? AccountId,
    byte[]? RawMime,
    long? SendAfterUtc,
    int Attempts,
    string? LastError,
    string State);
