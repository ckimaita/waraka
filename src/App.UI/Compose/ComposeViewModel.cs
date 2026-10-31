using System.ComponentModel;
using System.Runtime.CompilerServices;
using App.Core.Accounts;
using App.Core.Mail;

namespace App.UI.Compose;

public sealed class ComposeViewModel(IComposeService composeService, IActiveAccountScope accountScope, App.Core.Storage.IAppPreferences? preferences = null, IRecipientSuggestions? suggestions = null, App.Core.Security.ISmimeService? smime = null, IAccountSetupService? accounts = null) : INotifyPropertyChanged
{
    private long? composeAccountId = accountScope.AccountId;
    private AccountSummary? originatingAccount;
    public string FromIdentity => originatingAccount is { } account && account.Id == composeAccountId
        ? Localization.ResourceLocalizationService.Shared.Format("ComposeFromIdentity", account.DisplayName, account.Email)
        : Localization.ResourceLocalizationService.Shared.GetString("ComposeAccountUnavailable");
    public async Task LoadIdentityAsync()
    {
        var account = composeAccountId;
        try
        {
            var available = accounts is not null ? await accounts.ListAsync() : [];
            if (composeAccountId != account) return;
            originatingAccount = available.FirstOrDefault(a => a.Id == account);
        }
        catch { if (composeAccountId == account) originatingAccount = null; }
        PropertyChanged?.Invoke(this, new(nameof(FromIdentity)));
    }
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
    private int suggestionVersion;
    private string recipientField = nameof(To);
    private IReadOnlyList<RecipientSuggestion> recipients = [];
    public IReadOnlyList<RecipientSuggestion> RecipientSuggestions { get => recipients; private set => Set(ref recipients, value); }
    public RecipientSuggestion? SelectedRecipient { get; set; }
    private async Task SuggestAsync(string field, string value)
    {
        var version = ++suggestionVersion; recipientField = field;
        var prefix = value[(value.LastIndexOf(',') + 1)..].Trim();
        await Task.Delay(150);
        if (version != suggestionVersion) return;
        try
        {
            var result = suggestions is not null && composeAccountId is { } account ? await suggestions.FindAsync(account, prefix) : [];
            if (version == suggestionVersion) RecipientSuggestions = result;
        }
        catch { if (version == suggestionVersion) RecipientSuggestions = []; }
    }
    public Task ApplyRecipientAsync()
    {
        if (!IsEditingEnabled || SelectedRecipient is not { } item) return Task.CompletedTask;
        var value = recipientField == nameof(Cc) ? Cc : recipientField == nameof(Bcc) ? Bcc : To;
        var comma = value.LastIndexOf(','); var replacement = value[..(comma + 1)] + (comma >= 0 ? " " : "") + item.Address;
        if (recipientField == nameof(Cc)) Cc = replacement; else if (recipientField == nameof(Bcc)) Bcc = replacement; else To = replacement;
        suggestionVersion++; RecipientSuggestions = []; SelectedRecipient = null;
        return Task.CompletedTask;
    }
    private string signature = "";
    public string Signature { get => signature; set => Set(ref signature, value); }
    public async Task LoadSignatureAsync()
    {
        try
        {
            if (preferences is not null && composeAccountId is { } account)
            {
                var original = Signature; var loaded = await preferences.GetSignatureAsync(account) ?? "";
                if (Signature == original) Signature = loaded;
            }
        }
        catch { Status = "StatusError"; }
    }
    public async Task SaveSignatureAsync()
    {
        if (preferences is null || composeAccountId is not { } account || !IsEditingEnabled) return;
        try { await preferences.SetSignatureAsync(account, Signature); Status = "ComposeSignatureSaved"; }
        catch { Status = "StatusError"; }
    }
    public Task InsertSignatureAsync()
    {
        if (IsEditingEnabled && !string.IsNullOrWhiteSpace(Signature)) Body += "\n\n-- \n" + Signature;
        return Task.CompletedTask;
    }
    public System.Collections.ObjectModel.ObservableCollection<ComposeAttachment> Attachments { get; } = [];
    public ComposeAttachment? SelectedAttachment { get; set; }
    public bool SmimeSupported => smime?.IsSupported == true;
    private bool signMessage, encryptMessage;
    public bool SignMessage { get => signMessage; private set => Set(ref signMessage, value); }
    public bool EncryptMessage { get => encryptMessage; private set => Set(ref encryptMessage, value); }
    private string? certificateThumbprint;
    private IReadOnlyList<App.Core.Security.SmimeCertificate> certificates = [];
    public IReadOnlyList<App.Core.Security.SmimeCertificate> Certificates { get => certificates; private set => Set(ref certificates, value); }
    private App.Core.Security.SmimeCertificate? selectedCertificate;
    public App.Core.Security.SmimeCertificate? SelectedCertificate
    {
        get => selectedCertificate;
        set { Set(ref selectedCertificate, value); if (value is not null) certificateThumbprint = value.Thumbprint; }
    }
    public Task ToggleSigningAsync() { if (IsEditingEnabled && SmimeSupported) SignMessage = !SignMessage; return Task.CompletedTask; }
    public Task ToggleEncryptionAsync() { if (IsEditingEnabled && SmimeSupported) EncryptMessage = !EncryptMessage; return Task.CompletedTask; }
    public async Task LoadCertificatesAsync()
    {
        if (smime is null || !SmimeSupported || composeAccountId is not { } account) return;
        try { Certificates = await smime.ListAsync(account); SelectedCertificate = Certificates.FirstOrDefault(c => c.Thumbprint == certificateThumbprint); }
        catch { Status = "SmimeUnavailable"; }
    }
    public async Task ImportCertificateAsync(Stream input, char[] password)
    {
        byte[]? bundle = null;
        if (!IsEditingEnabled || !SmimeSupported || smime is null || composeAccountId is not { } account) { Array.Clear(password); return; }
        IsBusy = true;
        try
        {
            bundle = await Task.Run(async () =>
            {
                using var output = new MemoryStream(); var buffer = new byte[65536];
                try
                {
                    int count;
                    while ((count = await input.ReadAsync(buffer)) > 0)
                    {
                        if (output.Length + count > 4 * 1024 * 1024) throw new InvalidDataException();
                        await output.WriteAsync(buffer.AsMemory(0, count));
                    }
                    return output.ToArray();
                }
                finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(output.GetBuffer()); System.Security.Cryptography.CryptographicOperations.ZeroMemory(buffer); }
            });
            await smime.ImportAsync(account, bundle, password); await LoadCertificatesAsync(); Status = "SmimeImported";
        }
        catch (ArgumentException error) when (error.Message == "SmimeCertificateMismatch") { Status = "SmimeCertificateMismatch"; }
        catch { Status = "SmimeImportFailed"; }
        finally { if (bundle is not null) System.Security.Cryptography.CryptographicOperations.ZeroMemory(bundle); Array.Clear(password); IsBusy = false; }
    }
    public IReadOnlyList<int> UndoChoices { get; } = [5, 10, 15, 30, 60];
    private int undoSeconds = 5;
    public int UndoSeconds { get => undoSeconds; set { Set(ref undoSeconds, value); PropertyChanged?.Invoke(this, new(nameof(SendLabel))); } }
    public string SendLabel => Localization.ResourceLocalizationService.Shared.Format("ComposeSendAfterDelay", UndoSeconds);
    private string? inReplyTo;
    private IReadOnlyList<string>? references;
    public void SetReplyContext(App.Core.Providers.MailReplyContext? context, bool includeThreading = true)
    {
        EncryptMessage = context?.WasEncrypted == true;
        inReplyTo = includeThreading ? context?.MessageId : null;
        references = includeThreading && context?.MessageId is { } id ? (context.References ?? []).Append(id).Distinct(StringComparer.Ordinal).TakeLast(100).ToArray() : null;
    }
    private ComposeDraft Draft() => new(composeAccountId, To, Cc, Bcc, Subject, Body, Attachments.ToArray(), inReplyTo, references, new(SignMessage, EncryptMessage, certificateThumbprint), UndoSeconds);
    public async Task AddAttachmentAsync(string fileName, Stream source, CancellationToken token = default)
    {
        if (!IsEditingEnabled) return;
        IsBusy = true;
        try
        {
            var remaining = 25 * 1024 * 1024 - Attachments.Sum(a => a.Content.LongLength);
            if (Attachments.Count >= 20 || remaining <= 0) throw new InvalidDataException();
            var bytes = await Task.Run(async () =>
            {
                using var output = new MemoryStream(); var buffer = new byte[65536]; int count;
                while ((count = await source.ReadAsync(buffer, token)) > 0)
                {
                    if (output.Length + count > remaining) throw new InvalidDataException();
                    await output.WriteAsync(buffer.AsMemory(0, count), token);
                }
                return output.ToArray();
            }, token);
            Attachments.Add(new(fileName, "application/octet-stream", bytes));
            await SaveDraftAsync(token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (InvalidDataException) { Status = "ComposeAttachmentsTooLarge"; }
        catch { Status = "StatusError"; }
        finally { IsBusy = false; }
    }
    public async Task RemoveAttachmentAsync()
    {
        if (!IsEditingEnabled || SelectedAttachment is not { } item) return;
        Attachments.Remove(item); SelectedAttachment = null; await SaveDraftAsync();
    }
    public Avalonia.Media.FlowDirection FlowDirection => Localization.ResourceLocalizationService.Shared.CurrentCulture.TextInfo.IsRightToLeft ? Avalonia.Media.FlowDirection.RightToLeft : Avalonia.Media.FlowDirection.LeftToRight;
    public void RefreshCulture()
    {
        PropertyChanged?.Invoke(this, new(nameof(Status)));
        PropertyChanged?.Invoke(this, new(nameof(FlowDirection)));
        PropertyChanged?.Invoke(this, new(nameof(ReplyNotice)));
        PropertyChanged?.Invoke(this, new(nameof(SendLabel)));
        PropertyChanged?.Invoke(this, new(nameof(FromIdentity)));
    }
    public bool IsEditingEnabled => !queued && !IsBusy;
    public bool CanSend => !IsBusy && !queued;
    public bool CanClose { get; private set; }
    private bool missingReplyMetadata;
    public string ReplyNotice => missingReplyMetadata ? Localization.ResourceLocalizationService.Shared.GetString("ReplyMetadataUnavailable") : "";
    public void WarnMissingReplyMetadata() { missingReplyMetadata = true; PropertyChanged?.Invoke(this, new(nameof(ReplyNotice))); }
    public void Restore(LocalComposeDraft saved)
    {
        restoring = true;
        try { composeAccountId = saved.Draft.AccountId; UndoSeconds = saved.Draft.UndoSeconds; SignMessage = saved.Draft.Smime?.Sign ?? false; EncryptMessage = saved.Draft.Smime?.Encrypt ?? false; certificateThumbprint = saved.Draft.Smime?.CertificateThumbprint; inReplyTo = saved.Draft.InReplyTo; references = saved.Draft.References; Attachments.Clear(); foreach (var item in saved.Draft.Attachments ?? []) Attachments.Add(item); draftId = saved.Id; To = saved.Draft.To; Cc = saved.Draft.Cc; Bcc = saved.Draft.Bcc; Subject = saved.Draft.Subject; Body = saved.Draft.Body; }
        finally { restoring = false; }
        PropertyChanged?.Invoke(this, new(nameof(FromIdentity)));
        _ = LoadIdentityAsync();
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
            lastQueuedId = await composeService.SaveToOutboxAsync(Draft(), cancellationToken);
            queued = true; autosave?.Cancel();
            PropertyChanged?.Invoke(this, new(nameof(CanSend)));
            PropertyChanged?.Invoke(this, new(nameof(IsEditingEnabled)));
            if (draftId is not null) await composeService.DiscardDraftAsync(draftId, cancellationToken);
            Status = "ComposeQueued";
        }
        catch (ArgumentException exception)
        {
            Status = exception.Message is "ComposeAccountRequired" or "SmtpConfigurationRequired" or "ComposeInvalidHeader" or "ComposeInvalidRecipient" or "ComposeRecipientRequired" or "ComposeAttachmentsTooLarge" or "ComposeAttachmentInvalid" or "SmimeUnavailable" or "SmimeCertificateRequired" or "SmimeRecipientCertificateRequired" or "ComposeUndoDelayInvalid" ? exception.Message : "StatusError";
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
            await composeService.SaveDraftAsync(draftId, Draft(), token);
            Status = await composeService.IsDraftLocalOnlyAsync(draftId, token) ? "DraftSavedProtectedLocalOnly" : "DraftSaved";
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
        if (IsBusy) return false;
        autosave?.Cancel();
        var empty = string.IsNullOrWhiteSpace(To + Cc + Bcc + Subject + Body) && Attachments.Count == 0;
        if (!CanClose && !queued && !empty)
        {
            if (composeAccountId is null) { Status = "ComposeAccountRequired"; return false; }
            await SaveDraftAsync();
            if (status is not ("DraftSaved" or "DraftSavedProtectedLocalOnly")) return false;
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
        if (!restoring && propertyName is nameof(To) or nameof(Cc) or nameof(Bcc)) _ = SuggestAsync(propertyName!, value?.ToString() ?? "");
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        if (propertyName == nameof(IsBusy))
        {
            PropertyChanged?.Invoke(this, new(nameof(CanSend)));
            PropertyChanged?.Invoke(this, new(nameof(IsEditingEnabled)));
        }
        if (!restoring && propertyName is nameof(To) or nameof(Cc) or nameof(Bcc) or nameof(Subject) or nameof(Body) or nameof(SignMessage) or nameof(EncryptMessage) or nameof(SelectedCertificate) or nameof(UndoSeconds))
        {
            autosave?.Cancel(); autosave?.Dispose(); autosave = new CancellationTokenSource(); _ = AutosaveAsync(autosave.Token);
        }
    }
}
