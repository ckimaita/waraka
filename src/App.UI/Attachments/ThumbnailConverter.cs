using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;

namespace App.UI.Attachments;

public sealed class ThumbnailConverter : IValueConverter
{
    private static readonly ConditionalWeakTable<byte[], Bitmap> Images = new();
    public object? Convert(object? value, Type type, object? parameter, CultureInfo culture) => value is byte[] bytes ? Images.GetValue(bytes, data => new Bitmap(new MemoryStream(data, false))) : null;
    public object ConvertBack(object? value, Type type, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
