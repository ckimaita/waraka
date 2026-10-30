using System.ComponentModel;
using System.Runtime.CompilerServices;
using App.Core.Accounts;
using App.Core.Mail;

namespace App.UI.Compose;

public sealed class ComposeViewModel(IComposeService composeService, IActiveAccountScope accountScope) : INotifyPropertyChanged
{
    private readonly long? composeAccountId = accountScope.AccountId;
    private string to = "";
    private string cc = "";
    private string bcc = "";
    private string subject = "";
    private string body = "";
    private string status = "";
    private bool isBusy;
    private long? lastQueuedId;
    private string? draftId;
    private CancellationTokenSource? autosave;
    private bool restoring;
    private bool queued;
    public Avalonia.Media.FlowDirection FlowDirection => Localization.ResourceLocalizationService.Shared.CurrentCulture.TextInfo.IsRightToLeft ? Avalonia.Media.FlowDirection.RightToLeft : Avalonia.Media.FlowDirection.LeftToRight;
    public void RefreshCulture()
    {
        PropertyChanged?.Invoke(this, new(nameof(Status)));
        PropertyChanged?.Invoke(this, new(nameof(FlowDirection)));
    }
    public bool IsEditingEnabled => !queued && !IsBusy;
    public bool CanSend => !IsBusy && !queued;
    public bool CanClose { get; private set; }
    public void Restore(LocalComposeDraft saved)
    {
        restoring = true;
        try { draftId = saved.Id; To = saved.Draft.To; Cc = saved.Draft.Cc; Bcc = saved.Draft.Bcc; Subject = saved.Draft.Subject; Body = saved.Draft.Body; }
        finally { restoring = false; }
    }

    public string To { get => to; set => Set(ref to, value); }
    public string Cc { get => cc; set => Set(ref cc, value); }
    public string Bcc { get => bcc; set => Set(ref bcc, value); }
    public string Subject { get => subject; set => Set(ref subject, value); }
    public string Body { get => body; set => Set(ref body, value); }
    public string Status { get => string.IsNullOrEmpty(status) ? "" : Localization.ResourceLocalizationService.Shared.GetString(status); private set => Set(ref status, value); }
    public bool IsBusy { get => isBusy; private set => Set(ref isBusy, value); }

    public event PropertyChangedEventHandler? PropertyChanged;

    public async Task SaveAsync(CancellationToken cancellationToken = default)
    {
        if (IsBusy || queued) return;
        if (string.IsNullOrWhiteSpace(To) && string.IsNullOrWhiteSpace(Cc) && string.IsNullOrWhiteSpace(Bcc))
        {
            Status = "ComposeRecipientRequired";
            return;
        }
        IsBusy = true;
        try
        {
            lastQueuedId = await composeService.SaveToOutboxAsync(new ComposeDraft(composeAccountId, To, Cc, Bcc, Subject, Body), cancellationToken);
            queued = true; autosave?.Cancel();
            PropertyChanged?.Invoke(this, new(nameof(CanSend)));
            PropertyChanged?.Invoke(this, new(nameof(IsEditingEnabled)));
            if (draftId is not null) await composeService.DiscardDraftAsync(draftId, cancellationToken);
            Status = "ComposeQueued";
        }
        catch (ArgumentException exception)
        {
            Status = exception.Message is "ComposeAccountRequired" or "SmtpConfigurationRequired" or "ComposeInvalidHeader" or "ComposeInvalidRecipient" or "ComposeRecipientRequired" ? exception.Message : "StatusError";
        }
        catch (Exception) { Status = "StatusError"; }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task UndoAsync()
    {
        if (lastQueuedId is { } id && await composeService.UndoAsync(id))
        {
            queued = false; draftId = null;
            await SaveDraftAsync();
            if (status == "DraftSaved") Status = "ComposeUndone";
            PropertyChanged?.Invoke(this, new(nameof(CanSend)));
            PropertyChanged?.Invoke(this, new(nameof(IsEditingEnabled)));
        }
        else Status = "ComposeUndoUnavailable";
    }

    public async Task SaveDraftAsync(CancellationToken token = default)
    {
        if (queued || composeAccountId is null) return;
        draftId ??= Guid.NewGuid().ToString("N");
        try
        {
            await composeService.SaveDraftAsync(draftId, new(composeAccountId, To, Cc, Bcc, Subject, Body), token);
            Status = "DraftSaved";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch { Status = "StatusError"; }
    }
    public async Task DiscardAsync()
    {
        autosave?.Cancel();
        if (draftId is not null) await composeService.DiscardDraftAsync(draftId);
        CanClose = true;
    }
    public async Task<bool> PrepareCloseAsync()
    {
        autosave?.Cancel();
        var empty = string.IsNullOrWhiteSpace(To + Cc + Bcc + Subject + Body);
        if (!CanClose && !queued && !empty)
        {
            if (composeAccountId is null) { Status = "ComposeAccountRequired"; return false; }
            await SaveDraftAsync();
            if (status != "DraftSaved") return false;
        }
        CanClose = true; return true;
    }
    private async Task AutosaveAsync(CancellationToken token)
    {
        try { await Task.Delay(750, token); await SaveDraftAsync(token); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        if (propertyName == nameof(IsBusy))
        {
            PropertyChanged?.Invoke(this, new(nameof(CanSend)));
            PropertyChanged?.Invoke(this, new(nameof(IsEditingEnabled)));
        }
        if (!restoring && propertyName is nameof(To) or nameof(Cc) or nameof(Bcc) or nameof(Subject) or nameof(Body))
        {
            autosave?.Cancel(); autosave?.Dispose(); autosave = new CancellationTokenSource(); _ = AutosaveAsync(autosave.Token);
        }
    }
}
