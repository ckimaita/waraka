using Ganss.Xss;
using App.Core.Mail;
using App.Core.Providers;

namespace App.Mail.Rendering;

public sealed class SafeMessageRenderer : IHtmlDocumentPolicy
{
    public string? Sanitize(string html, bool allowRemoteContent) => html.Length > 2_097_152 ? null
        : SanitizeBody(html, allowRemoteContent).Html;
    public GuardedHtmlDocument? Prepare(string html, bool allowRemoteContent)
    {
        if (html.Length > 2_097_152) return null;
        var links = new Dictionary<string, Uri>(StringComparer.Ordinal);
        return new(SanitizeBody(html, allowRemoteContent, links).Html, links);
    }
    public MailMessageBody Render(MessageContent content, bool allowRemoteContent = false)
    {
        if (content.Html is null) return new(content.Id, content.Text, null, ProjectAttachments(content), content.ReplyContext, content.Smime);
        var body = SanitizeBody(content.Html, allowRemoteContent);
        var csp = "default-src 'none'; script-src 'none'; style-src 'none'; object-src 'none'; frame-src 'none'; connect-src 'none'; form-action 'none'; base-uri 'none'; img-src " + (allowRemoteContent ? "data: https: http:" : "data:") + ";";
        var html = "<!doctype html><html><head><meta charset=\"utf-8\"><meta http-equiv=\"Content-Security-Policy\" content=\"" + csp + "\"><meta name=\"referrer\" content=\"no-referrer\"></head><body>" + body.Html + "</body></html>";
        return new(content.Id, content.Text ?? body.Text, html, ProjectAttachments(content), content.ReplyContext, content.Smime);
    }
    private static (string Html, string? Text) SanitizeBody(string html, bool allowRemoteContent, Dictionary<string, Uri>? links = null)
    {
        var sanitizer = new HtmlSanitizer();
        sanitizer.AllowedTags.Clear();
        foreach (var tag in new[] { "p", "br", "div", "span", "strong", "b", "em", "i", "u", "s", "blockquote", "pre", "code", "ul", "ol", "li", "table", "thead", "tbody", "tr", "th", "td", "h1", "h2", "h3", "h4", "hr", "a", "img" }) sanitizer.AllowedTags.Add(tag);
        sanitizer.AllowedAttributes.Clear();
        foreach (var attribute in new[] { "href", "src", "alt", "title", "colspan", "rowspan" }) sanitizer.AllowedAttributes.Add(attribute);
        sanitizer.AllowedSchemes.Clear();
        sanitizer.AllowedSchemes.Add("data"); sanitizer.AllowedSchemes.Add("https"); sanitizer.AllowedSchemes.Add("http"); sanitizer.AllowedSchemes.Add("mailto");
        sanitizer.AllowedCssProperties.Clear(); sanitizer.AllowedAtRules.Clear();
        using var document = sanitizer.SanitizeDom(html);
        foreach (var image in document.QuerySelectorAll("img"))
        {
            var source = image.GetAttribute("src");
            if (!InlineImagePolicy.IsSafeDataUri(source) && (!allowRemoteContent || !Uri.TryCreate(source, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))) image.RemoveAttribute("src");
        }
        var linkPrefix = "about:blank?waraka-link=" + Guid.NewGuid().ToString("N") + "-";
        foreach (var anchor in document.QuerySelectorAll("a"))
        {
            var target = anchor.GetAttribute("href");
            if (!Uri.TryCreate(target, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http" or "mailto")) anchor.RemoveAttribute("href");
            else if (links is not null)
            {
                if (links.Count >= 4096) { anchor.RemoveAttribute("href"); continue; }
                // A canceled browser navigation can still begin fetching. Only local opaque
                // targets enter the engine; the real URL stays in the host's per-document map.
                var token = linkPrefix + links.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
                links.Add(token, uri); anchor.SetAttribute("href", token); anchor.SetAttribute("title", uri.AbsoluteUri);
            }
        }
        return (document.Body?.InnerHtml ?? string.Empty, document.Body?.TextContent);
    }
    private static MailAttachment[] ProjectAttachments(MessageContent content) => content.Attachments.Select(a => new MailAttachment(a.Id, a.FileName, a.ContentType, a.Size)).ToArray();
}
