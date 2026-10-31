using Ganss.Xss;
using App.Core.Mail;
using App.Core.Providers;

namespace App.Mail.Rendering;

public sealed class SafeMessageRenderer : IHtmlDocumentPolicy
{
    public string? Sanitize(string html, bool allowRemoteContent) => html.Length > 2_097_152 ? null
        : Render(new MessageContent("host", null, html, []), allowRemoteContent).SanitizedHtml;
    public MailMessageBody Render(MessageContent content, bool allowRemoteContent = false)
    {
        if (content.Html is null) return new(content.Id, content.Text, null, ProjectAttachments(content), content.ReplyContext, content.Smime);
        var sanitizer = new HtmlSanitizer();
        sanitizer.AllowedTags.Clear();
        foreach (var tag in new[] { "p", "br", "div", "span", "strong", "b", "em", "i", "u", "s", "blockquote", "pre", "code", "ul", "ol", "li", "table", "thead", "tbody", "tr", "th", "td", "h1", "h2", "h3", "h4", "hr", "a", "img" }) sanitizer.AllowedTags.Add(tag);
        sanitizer.AllowedAttributes.Clear();
        foreach (var attribute in new[] { "href", "src", "alt", "title", "colspan", "rowspan" }) sanitizer.AllowedAttributes.Add(attribute);
        sanitizer.AllowedSchemes.Clear();
        sanitizer.AllowedSchemes.Add("data"); sanitizer.AllowedSchemes.Add("https"); sanitizer.AllowedSchemes.Add("http"); sanitizer.AllowedSchemes.Add("mailto");
        sanitizer.AllowedCssProperties.Clear(); sanitizer.AllowedAtRules.Clear();
        using var document = sanitizer.SanitizeDom(content.Html);
        foreach (var image in document.QuerySelectorAll("img"))
        {
            var source = image.GetAttribute("src");
            if (!InlineImagePolicy.IsSafeDataUri(source) && (!allowRemoteContent || !Uri.TryCreate(source, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))) image.RemoveAttribute("src");
        }
        foreach (var anchor in document.QuerySelectorAll("a"))
        {
            var target = anchor.GetAttribute("href");
            if (!Uri.TryCreate(target, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http" or "mailto")) anchor.RemoveAttribute("href");
        }
        var csp = "default-src 'none'; script-src 'none'; style-src 'none'; object-src 'none'; frame-src 'none'; connect-src 'none'; form-action 'none'; base-uri 'none'; img-src " + (allowRemoteContent ? "data: https: http:" : "data:") + ";";
        var html = "<!doctype html><html><head><meta charset=\"utf-8\"><meta http-equiv=\"Content-Security-Policy\" content=\"" + csp + "\"><meta name=\"referrer\" content=\"no-referrer\"></head><body>" + document.Body?.InnerHtml + "</body></html>";
        return new(content.Id, content.Text ?? document.Body?.TextContent, html, ProjectAttachments(content), content.ReplyContext, content.Smime);
    }
    private static MailAttachment[] ProjectAttachments(MessageContent content) => content.Attachments.Select(a => new MailAttachment(a.Id, a.FileName, a.ContentType, a.Size)).ToArray();
}
