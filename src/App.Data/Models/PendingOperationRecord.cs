namespace App.Data.Models;

public sealed record PendingOperationRecord(
    long Id,
    long? AccountId,
    string Kind,
    string Target,
    string PayloadJson,
    long CreatedUtc,
    int Attempts,
    string State);
