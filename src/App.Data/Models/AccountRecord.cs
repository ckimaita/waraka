namespace App.Data.Models;

public sealed record AccountRecord(
    long Id,
    string DisplayName,
    string Kind,
    string Email,
    string ConfigJson,
    string SecretReference,
    string SyncPolicyJson,
    long CreatedUtc);
