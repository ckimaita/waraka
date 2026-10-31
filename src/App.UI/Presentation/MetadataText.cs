using System.Globalization;
using System.Text;
using App.UI.Attachments;
using App.UI.Localization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using NodaTime;
using NodaTime.Text;

namespace App.UI.Presentation;

/// <summary>Localized display-only metadata, refreshed without recreating selection on culture changes.</summary>
public sealed class MetadataText : TextBlock
{
    private static readonly string[] SizeUnits = ["AttachmentBytes", "AttachmentKiB", "AttachmentMiB", "AttachmentGiB", "AttachmentTiB"];
    public static readonly StyledProperty<object?> ValueProperty = AvaloniaProperty.Register<MetadataText, object?>(nameof(Value));
    public static readonly StyledProperty<string> KindProperty = AvaloniaProperty.Register<MetadataText, string>(nameof(Kind), "size");
    public object? Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public string Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public MetadataText()
    {
        AttachedToVisualTree += (_, _) => { ResourceLocalizationService.Shared.CultureChanged += OnCulture; Refresh(); };
        DetachedFromVisualTree += (_, _) => ResourceLocalizationService.Shared.CultureChanged -= OnCulture;
    }
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ValueProperty || change.Property == KindProperty) Refresh();
    }
    private void OnCulture(object? sender, EventArgs e) => Refresh();
    private void Refresh()
    {
        Text = Format(Value, Kind);
        if (Kind == "compact-date") ToolTip.SetTip(this, Format(Value, "mail-date"));
        if (Kind == "unread") SetCurrentValue(IsVisibleProperty, Value is int count && count > 0);
        AutomationProperties.SetName(this, Kind == "unread" && Value is int unread
            ? ResourceLocalizationService.Shared.Format("FolderUnreadCount", unread) : Text);
    }
    public static string Format(object? value, string kind, DateTimeZone? zone = null)
    {
        var strings = ResourceLocalizationService.Shared;
        var culture = strings.CurrentCulture;
        switch (kind)
        {
            case "unread": return value is int count ? count.ToString("N0", culture) : "";
            case "size":
                if (value is not long bytes || bytes < 0) return strings.GetString("AttachmentSizeUnknown");
                decimal number = bytes; var unit = 0;
                while (number >= 1024 && unit < SizeUnits.Length - 1) { number /= 1024; unit++; }
                return strings.Format(SizeUnits[unit], number);
            case "compact-date":
                if (value is not App.Core.Mail.MailMessage rowMessage || (rowMessage.Received ?? rowMessage.Date) is not { } rowDate) return strings.GetString("AttachmentDateUnknown");
                return LocalDateTimePattern.Create("g", culture).Format(rowDate.InZone(zone ?? DateTimeZoneProviders.Tzdb.GetSystemDefault()).LocalDateTime);
            case "mail-date":
                return value is App.Core.Mail.MailMessage message
                    ? Format(message.Received ?? message.Date, message.Received is null ? "message-date" : "received-date", zone) : strings.GetString("AttachmentDateUnknown");
            case "message-date":
            case "received-date":
            case "date":
                Instant? timestamp = value switch { App.Core.Mail.AttachmentOccurrence row => row.Received, Instant date => date, _ => null };
                if (timestamp is not { } instant || instant == Instant.FromUnixTimeSeconds(0)) return strings.GetString(kind == "received-date" ? "MailReceivedUnknown" : "AttachmentDateUnknown");
                try
                {
                    var local = instant.InZone(zone ?? DateTimeZoneProviders.Tzdb.GetSystemDefault());
                    return strings.Format(kind == "message-date" ? "MailMessageDate" : value is App.Core.Mail.AttachmentOccurrence { Direction: "sent" } ? "AttachmentSentAt" : "AttachmentReceivedAt", LocalDateTimePattern.Create("g", culture).Format(local.LocalDateTime), local.Zone.Id);
                }
                catch (Exception error) when (error is ArgumentException or InvalidOperationException or OverflowException) { return strings.GetString("AttachmentDateUnknown"); }
            case "type":
                return strings.GetString((value as string) switch
                {
                    "pdf" => "AttachmentPdf",
                    "word" => "AttachmentWord",
                    "excel" => "AttachmentExcel",
                    "images" => "AttachmentImages",
                    "archives" => "AttachmentArchives",
                    _ => "AttachmentOther",
                });
            case "sender": return value is string sender && !string.IsNullOrWhiteSpace(sender) ? sender : strings.GetString("AttachmentUnknownSender");
            case "initials":
                var identity = value as string ?? ""; identity = identity[..Math.Min(identity.Length, 256)];
                var words = identity.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                var letters = !identity.Contains('@') && words.Length > 1
                    ? words.Take(2).SelectMany(w => w.EnumerateRunes().Where(Rune.IsLetterOrDigit).Take(1))
                    : identity.EnumerateRunes().TakeWhile(r => r.Value != '@').Where(Rune.IsLetterOrDigit).Take(2);
                var initials = string.Concat(letters.Select(r => r.ToString())).ToUpper(culture);
                return initials.Length > 0 ? initials : strings.GetString("AttachmentUnknownInitials");
            case "group":
                if (value is not AttachmentGroup group) return "";
                return group.MatchingCount is { } total
                    ? strings.Format("AttachmentGroupCounts", group.Items.Count, total)
                    : strings.Format("AttachmentGroupPageCount", group.Items.Count);
            default: return "";
        }
    }
}
