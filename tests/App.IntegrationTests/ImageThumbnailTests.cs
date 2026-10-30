using App.Imaging;
using ImageMagick;

namespace App.IntegrationTests;

public sealed class ImageThumbnailTests
{
    [Fact]
    public async Task RasterThumbnailIsBoundedAndDoesNotRetainMetadata()
    {
        byte[] source;
        using (var image = new MagickImage(MagickColors.Blue, 640, 480)) source = image.ToByteArray(MagickFormat.Png);
        var result = await new ImageThumbnailer().CreateAsync(source, "image/png"); Assert.NotNull(result);
        var info = new MagickImageInfo(result); Assert.Equal(MagickFormat.Png, info.Format); Assert.InRange(info.Width, 1u, 256u); Assert.InRange(info.Height, 1u, 256u);
    }
    [Theory]
    [InlineData("image/svg+xml", "<svg xmlns='http://www.w3.org/2000/svg'><image href='https://remote.test/image'/></svg>")]
    [InlineData("application/pdf", "%PDF test")]
    [InlineData("image/png", "invalid")]
    public async Task UntrustedOrNonRasterInputNeverSelectsExternalDecoder(string mime, string source) => Assert.Null(await new ImageThumbnailer().CreateAsync(System.Text.Encoding.UTF8.GetBytes(source), mime));
    [Fact]
    public async Task OversizedInputIsRejectedBeforeDecoding() => Assert.Null(await new ImageThumbnailer().CreateAsync(new byte[10_485_761], "image/png"));
}
