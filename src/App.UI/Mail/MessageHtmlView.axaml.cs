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
		var body = string.IsNullOrWhiteSpace(html)
			? "<p>No HTML content is available for this message.</p>"
			: html;
		var imageSources = AllowRemoteContent ? "https: data: cid:" : "data: cid:";
		var document = $"""
			<!doctype html>
			<html><head><meta charset="utf-8"><meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'; img-src {imageSources}; font-src data:;"></head>
			<body style="font-family: sans-serif; line-height: 1.45; margin: 0.5rem;">{body}</body></html>
			""";
		WebView.NavigateToString(document);
	}
}
