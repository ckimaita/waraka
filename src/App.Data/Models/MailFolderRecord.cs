namespace App.Data.Models;

public sealed record MailFolderRecord(long Id, long AccountId, string ServerPath, string? Role, long? UidValidity, long? UidNext, long? HighestModSequence, string? DeltaToken, int UnreadCount);
