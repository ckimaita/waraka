using System.ComponentModel;
using App.Core.Accounts;
using App.Core.Mail;
using App.Core.Security;
using App.UI.Localization;

namespace App.UI.Mail;

/// <summary>Per-message in-memory replies. No draft persistence or S/MIME processing.</summary>
public sealed class QuickReplyViewModel(IComposeService? composer, IActiveAccountScope? active,
    Func<(MailMessage? Message, MailMessageBody? Content)>? selection = null) : INotifyPropertyChanged
{
    private sealed class Reply(long account, string messageId)
    {
        public long Account { get; } = account;
        public string MessageId { get; } = messageId;
        public ComposeDraft? Target;
        public string Body = "", Quote = "", Status = "", SentBody = "";
        public long? QueuedId;
        public bool Ready, Busy;
        public string? SourceText, SourceSubject, SourceCulture;
        public int QuoteVersion, PreparedVersion;
        public Task Preparation = Task.CompletedTask;
    }
    private readonly Dictionary<(long Account, string Message), Reply> replies = [];
    private Reply? current;
    public string Body
    {
        get => current?.Body ?? "";
        set { if (current is null || current.Busy || current.Body == value) return; current.Body = value; Refresh(); }
    }
    public string Recipient => current?.Target?.To ?? "";
    public string Subject => current?.Target?.Subject ?? "";
    public string Quote => current?.Quote ?? "";
    public bool IsOpen { get; private set; }
    public bool IsBusy => current?.Busy == true;
    public bool CanSend => IsOpen && composer is not null && current is { Ready: true, Busy: false, Target: not null } reply
        && reply.Account == active?.AccountId && !string.IsNullOrWhiteSpace(reply.Body);
    public bool CanUndo => IsOpen && current is { QueuedId: not null, Busy: false } reply
        && reply.Account == active?.AccountId && string.IsNullOrWhiteSpace(reply.Body);
    public string Status => current?.Status is { Length: > 0 } key ? ResourceLocalizationService.Shared.GetString(key) : "";
    public event PropertyChangedEventHandler? PropertyChanged;

    public void Toggle(MailMessage? message, MailMessageBody? content)
    {
        if (IsOpen) { IsOpen = false; Refresh(); }
        else Begin(message, content);
    }
    public void Begin(MailMessage? message, MailMessageBody? content)
    {
        IsOpen = true; UpdateSelection(message, content);
    }
    public void UpdateSelection(MailMessage? message, MailMessageBody? content)
    {
        if (!IsOpen) return;
        if (active?.AccountId is not { } account || message is null) { current = null; Refresh(); return; }
        // Account changes can precede the reader clearing its old selection.
        if (current is { } previous && previous.Account != account && previous.MessageId == message.Id)
        { previous.Ready = false; previous.Status = "QuickReplyAccountChanged"; Refresh(); return; }
        if (current is { Busy: false, QueuedId: null } empty && (empty.Account != account || empty.MessageId != message.Id) && string.IsNullOrWhiteSpace(empty.Body))
        {
            empty.QuoteVersion++; replies.Remove((empty.Account, empty.MessageId));
        }
        var key = (account, message.Id);
        if (!replies.TryGetValue(key, out var reply)) replies.Add(key, reply = new(account, message.Id));
        current = reply;
        var loaded = content?.Id == message.Id;
        var context = loaded ? content?.ReplyContext : null;
        var strings = ResourceLocalizationService.Shared;
        var originalSubject = string.IsNullOrWhiteSpace(message.Subject) ? strings.GetString("MailNoSubject") : message.Subject;
        var prefix = strings.GetString("MailReplyPrefix");
        var subject = originalSubject.StartsWith(prefix.TrimEnd(), StringComparison.OrdinalIgnoreCase) ? originalSubject : prefix + originalSubject;
        var recipient = context?.ReplyTo is { Count: > 0 } addresses ? string.Join(", ", addresses) : message.From ?? "";
        var references = (context?.References ?? []).Concat(context?.MessageId is { } id ? new[] { id } : []).Distinct(StringComparer.Ordinal).TakeLast(100).ToArray();
        reply.Target = new(account, recipient, "", "", subject, "", InReplyTo: context?.MessageId, References: references);
        var protectedQuote = loaded && (context?.WasEncrypted == true || content?.Smime is SmimeState.DecryptedUnsigned or SmimeState.CannotDecrypt or SmimeState.Unavailable);
        var canQuote = loaded && content?.PlainText is not null && !protectedQuote && !string.IsNullOrWhiteSpace(recipient);
        if (!canQuote)
        {
            reply.Ready = false; reply.Quote = ""; reply.QuoteVersion++;
            reply.SourceText = reply.SourceSubject = null;
            reply.Status = protectedQuote ? "QuickReplyProtectedQuote" : "QuickReplyLoading";
        }
        else if (reply.SourceText != content!.PlainText || reply.SourceSubject != originalSubject || reply.SourceCulture != strings.CurrentCulture.Name)
        {
            reply.SourceText = content.PlainText; reply.SourceSubject = originalSubject; reply.SourceCulture = strings.CurrentCulture.Name;
            reply.Ready = false; reply.Quote = ""; reply.Status = "QuickReplyLoading";
            var version = ++reply.QuoteVersion;
            reply.Preparation = PrepareQuoteAsync(reply, originalSubject, content.PlainText!, version);
        }
        else
        {
            reply.Ready = reply.PreparedVersion == reply.QuoteVersion && reply.Quote.Length > 0;
            if (reply.Ready && reply.Status == "QuickReplyAccountChanged") reply.Status = "";
        }
        Refresh();
    }
    public Task WaitForPreparationAsync() => current?.Preparation ?? Task.CompletedTask;
    private async Task PrepareQuoteAsync(Reply reply, string subject, string text, int version)
    {
        try
        {
            var strings = ResourceLocalizationService.Shared;
            var heading = strings.GetString("MailQuotedMessage");
            var subjectLine = strings.Format("QuickReplyQuoteSubject", subject);
            var quote = await Task.Run(() => BuildQuote(heading, subjectLine, text));
            if (version != reply.QuoteVersion) return;
            reply.Quote = quote; reply.PreparedVersion = version; reply.Ready = true;
            if (reply.Status is "QuickReplyLoading" or "QuickReplyProtectedQuote" or "QuickReplyAccountChanged") reply.Status = "";
        }
        catch { if (version == reply.QuoteVersion) { reply.Ready = false; reply.Status = "StatusError"; } }
        if (ReferenceEquals(current, reply)) Refresh();
    }
    private static string BuildQuote(string heading, string subjectLine, string text)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        return heading + "\n> " + subjectLine
            + "\n>\n" + string.Join("\n", lines.Select(line => "> " + line));
    }
    public void Discard()
    {
        if (!IsOpen || IsBusy) return;
        if (current is { } reply) replies.Remove((reply.Account, reply.MessageId));
        current = null; IsOpen = false; Refresh();
    }
    public async Task SendAsync()
    {
        if (selection is not null) { var selected = selection(); UpdateSelection(selected.Message, selected.Content); }
        if (!CanSend || composer is null || current?.Target is not { } target) return;
        var reply = current;
        // Capture everything before awaiting: navigation must never retarget an in-flight send.
        var authored = reply.Body; var outgoing = target with { Body = authored + "\n\n" + reply.Quote };
        reply.Busy = true; Refresh();
        try { reply.QueuedId = await composer.SaveToOutboxAsync(outgoing); reply.SentBody = authored; reply.Body = ""; reply.Status = "ComposeQueued"; }
        catch { reply.Status = "StatusError"; }
        finally { reply.Busy = false; Refresh(); }
    }
    public async Task UndoAsync()
    {
        if (selection is not null) { var selected = selection(); UpdateSelection(selected.Message, selected.Content); }
        if (!CanUndo || current is not { QueuedId: { } id } reply || composer is null) return;
        reply.Busy = true; Refresh();
        try { if (await composer.UndoAsync(id)) { reply.Body = reply.SentBody; reply.QueuedId = null; reply.Status = "QuickReplyUndone"; } else reply.Status = "QuickReplyUndoExpired"; }
        catch { reply.Status = "StatusError"; }
        finally { reply.Busy = false; Refresh(); }
    }
    public void RefreshCulture()
    {
        if (selection is not null && IsOpen) { var selected = selection(); UpdateSelection(selected.Message, selected.Content); }
        else Refresh();
    }
    private void Refresh()
    {
        foreach (var name in new[] { nameof(Body), nameof(Recipient), nameof(Subject), nameof(Quote), nameof(IsOpen), nameof(IsBusy), nameof(CanSend), nameof(CanUndo), nameof(Status) })
            PropertyChanged?.Invoke(this, new(name));
    }
}
