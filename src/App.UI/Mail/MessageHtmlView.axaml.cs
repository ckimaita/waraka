using Avalonia;
using Avalonia.Controls;

namespace App.UI.Mail;

public partial class MessageHtmlView : UserControl
{
	public static readonly StyledProperty<string?> HtmlProperty =
		AvaloniaProperty.Register<MessageHtmlView, string?>(nameof(Html));
	public static readonly StyledProperty<bool> AllowRemoteContentProperty =
		AvaloniaProperty.Register<MessageHtmlView, bool>(nameof(AllowRemoteContent));

	public string? Html
	{
		get => GetValue(HtmlProperty);
		set => SetValue(HtmlProperty, value);
	}

	public bool AllowRemoteContent
	{
		get => GetValue(AllowRemoteContentProperty);
		set => SetValue(AllowRemoteContentProperty, value);
	}

	public MessageHtmlView()
	{
		InitializeComponent();
		PropertyChanged += (_, args) =>
		{
			if (args.Property == HtmlProperty || args.Property == AllowRemoteContentProperty)
			{
				Navigate(Html);
			}
		};
	}

	private void Navigate(string? html)
	{
		ContentText.Text = string.IsNullOrWhiteSpace(html)
			? "No HTML content is available for this message."
			: StripMarkup(html);
	}

	private static string StripMarkup(string html)
	{
		var text = System.Text.RegularExpressions.Regex.Replace(html, "<[^>]+>", " ");
		return System.Net.WebUtility.HtmlDecode(text).Trim();
	}
}
