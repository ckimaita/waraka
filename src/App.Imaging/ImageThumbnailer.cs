using App.Core.Mail;
using ImageMagick;

namespace App.Imaging;

/// <summary>Raster-only, first-frame previews. Never selects an external delegate or trusts a filename.</summary>
public sealed class ImageThumbnailer : IImageThumbnailer
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static bool initialized;
    public Task<byte[]?> CreateAsync(byte[] data, string mimeType, CancellationToken token = default) => Task.Run<byte[]?>(async () =>
    {
        if (data.Length is 0 or > 10_485_760) return null;
        MagickFormat format;
        if (mimeType == "image/png" && data.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) format = MagickFormat.Png;
        else if (mimeType == "image/jpeg" && data.AsSpan().StartsWith(new byte[] { 255, 216, 255 })) format = MagickFormat.Jpeg;
        else return null;
        await Gate.WaitAsync(token);
        try
        {
            if (!initialized)
            {
                ResourceLimits.Memory = 64 * 1024 * 1024; ResourceLimits.Disk = 0; ResourceLimits.Thread = 1;
                ResourceLimits.Width = 8192; ResourceLimits.Height = 8192; ResourceLimits.MaxProfileSize = 1024 * 1024;
                initialized = true;
            }
            var settings = new MagickReadSettings { Format = format, FrameIndex = 0, FrameCount = 1 };
            var info = new MagickImageInfo(data, settings);
            if (info.Width == 0 || info.Height == 0 || (ulong)info.Width * info.Height > 12_000_000) return null;
            token.ThrowIfCancellationRequested();
            using var image = new MagickImage(data, settings); image.AutoOrient(); image.Thumbnail(256, 256); image.Strip();
            var output = image.ToByteArray(MagickFormat.Png); token.ThrowIfCancellationRequested(); return output;
        }
        catch (MagickException) { return null; }
        finally { Gate.Release(); }
    }, token);
}
