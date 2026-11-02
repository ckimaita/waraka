using System.Net;
using System.Text;
using App.Core.Mail;
using App.UI.Localization;
using App.UI.Presentation;

namespace App.UI.Mail;

public sealed class MessagePrintDocument
{
    private MessagePrintDocument(string html, string plainText) { Html = html; PlainText = plainText; }
    public string Html { get; }
    public string PlainText { get; }
    public static MessagePrintDocument Create(MailMessage message, MailMessageBody body, IHtmlDocumentPolicy policy, ILocalizationService strings)
    {
        if (message.Id != body.Id) throw new ArgumentException();
        if ((body.PlainText?.Length ?? 0) > 2_097_152 || (body.SanitizedHtml?.Length ?? 0) > 2_097_152) throw new ArgumentException();
        var headers = new[]
        {
            (strings.GetString("Subject"), message.Subject ?? ""),
            (strings.GetString("PrintSender"), string.Join(" ", new[] { message.FromName, message.From }.Where(s => !string.IsNullOrWhiteSpace(s)))),
            (strings.GetString("To"), string.Join(", ", body.ReplyContext?.To ?? [])),
            (strings.GetString("Cc"), string.Join(", ", body.ReplyContext?.Cc ?? [])),
            (strings.GetString("PrintReceived"), MetadataText.Format(message.Received, "received-date"))
        };
        static string E(string text) => WebUtility.HtmlEncode(text);
        var plain = new StringBuilder(); var html = new StringBuilder();
        html.Append("<!doctype html><html><head><meta charset='utf-8'><meta name='referrer' content='no-referrer'><meta http-equiv='Content-Security-Policy' content=\"default-src 'none'; script-src 'none'; style-src 'unsafe-inline'; img-src data:; connect-src 'none'; frame-src 'none'; object-src 'none'; form-action 'none'; base-uri 'none'\"><style>html,body{background:white!important;color:black!important;font:11pt sans-serif}body{margin:18px;overflow-wrap:anywhere}dt{font-weight:bold}dd{margin:0 0 6px}pre{white-space:pre-wrap;overflow-wrap:anywhere;font:inherit}img{max-width:100%;height:auto}table{max-width:100%}a{color:black}@media print{@page{margin:16mm}thead{display:table-header-group}p,pre{orphans:3;widows:3}}</style></head><body><dl>");
        foreach (var (label, value) in headers)
        {
            html.Append("<dt>").Append(E(label)).Append("</dt><dd>").Append(E(value)).Append("</dd>");
            plain.Append(label).Append(": ").AppendLine(value);
        }
        html.Append("</dl><hr>");
        // Re-sanitize even already-rendered HTML with remote content denied. Never print the live reader DOM.
        var safe = body.SanitizedHtml is { } original ? policy.Sanitize(original, false) : null;
        html.Append(safe ?? "<pre>" + E(body.PlainText ?? strings.GetString("NoMessageContent")) + "</pre>");
        html.Append("</body></html>");
        plain.AppendLine().Append(body.PlainText ?? strings.GetString("NoMessageContent"));
        return new(html.ToString(), plain.ToString());
    }
}
