namespace App.Core.Mail;

public sealed record RecipientSuggestion(string Address, string? Name);
public interface IRecipientSuggestions
{
    Task<IReadOnlyList<RecipientSuggestion>> FindAsync(long accountId, string text, CancellationToken token = default);
}
