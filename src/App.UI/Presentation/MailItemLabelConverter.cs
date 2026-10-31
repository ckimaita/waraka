using System.Globalization;
using App.Core.Mail;
using App.UI.Localization;
using Avalonia.Data.Converters;

namespace App.UI.Presentation;

/// <summary>Names list containers using user-facing fields, not a record's diagnostic ToString.</summary>
public sealed class MailItemLabelConverter : IMultiValueConverter
{
    public object Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        var strings = ResourceLocalizationService.Shared;
        return values.FirstOrDefault() switch
        {
            MailFolder folder => strings.Format("FolderAccessibleName", folder.Name, folder.UnreadCount),
            MailMessage message => strings.Format("MessageAccessibleName",
                string.IsNullOrWhiteSpace(message.Subject) ? strings.GetString("MailNoSubject") : message.Subject,
                string.IsNullOrWhiteSpace(message.From) ? strings.GetString("AttachmentUnknownSender") : message.From),
            _ => "",
        };
    }
}
