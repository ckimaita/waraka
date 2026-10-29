using System.Net;
using System.Text.RegularExpressions;
using App.Core.Mail;
using App.Core.Providers;

namespace App.Mail.Rendering;

public sealed class SafeMessageRenderer
{
	private static readonly Regex DangerousElements = new("<(script|style|form|iframe|object|embed)\\b[^>]*>.*?</\\1\\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
	private static readonly Regex EventAttributes = new("\\s+on[a-z]+\\s*=\\s*(\"[^\"]*\"|'[^']*'|[^\\s>]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
	private static readonly Regex RemoteSources = new("\\s+(src|href)\\s*=\\s*(\"|')https?://.*?\\2", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	public MailMessageBody Render(MessageContent content, bool allowRemoteContent = false)
	{
		var plainText = content.Text;
		var sanitizedHtml = content.Html is null ? null : Sanitize(content.Html, allowRemoteContent);
		if (sanitizedHtml is null && plainText is null)
		{
			plainText = "This message has no displayable content.";
		}

		return new MailMessageBody(content.Id, plainText, sanitizedHtml, content.Attachments.Select(a => new MailAttachment(a.Id, a.FileName, a.ContentType, a.Size)).ToArray());
	}

	private static string Sanitize(string html, bool allowRemoteContent)
	{
		var result = DangerousElements.Replace(html, string.Empty);
		result = EventAttributes.Replace(result, string.Empty);
		result = Regex.Replace(result, "\\s+(src|href)\\s*=\\s*(\\\"|')(?!(?:https?:|cid:|data:)) .*?\\2", string.Empty, RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace);
		if (!allowRemoteContent)
		{
			result = RemoteSources.Replace(result, string.Empty);
		}
		return result;
	}
}
