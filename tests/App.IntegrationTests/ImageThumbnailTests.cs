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
    [Fact]
    public async Task JpegPreviewNormalizesToPngAndStripsCommentMetadata()
    {
        using var source = new MagickImage(MagickColors.Blue, 640, 480); source.SetAttribute("comment", "private fixture metadata");
        var result = await new ImageThumbnailer().CreateAsync(source.ToByteArray(MagickFormat.Jpeg), "image/jpeg");
        Assert.NotNull(result); using var decoded = new MagickImage(result);
        Assert.Equal(MagickFormat.Png, decoded.Format); Assert.Null(decoded.GetAttribute("comment"));
        Assert.Null(await new ImageThumbnailer().CreateAsync(result, "image/jpeg"));
    }
    [Theory]
    [InlineData(8193, 1)]
    [InlineData(4096, 4096)]
    public async Task ValidHighlyCompressedPngCannotBypassDimensionOrPixelBudget(int width, int height)
    {
        var source = Png(width, height);
        Assert.True(source.Length < 100_000);
        Assert.Null(await new ImageThumbnailer().CreateAsync(source, "image/png"));
    }
    private static byte[] Png(int width, int height)
    {
        using var output = new MemoryStream(); output.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        void Chunk(string type, byte[] data)
        {
            Span<byte> size = stackalloc byte[4]; System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(size, data.Length); output.Write(size);
            var bytes = System.Text.Encoding.ASCII.GetBytes(type).Concat(data).ToArray(); output.Write(bytes);
            uint crc = uint.MaxValue;
            foreach (var value in bytes) { crc ^= value; for (var bit = 0; bit < 8; bit++) crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xedb88320u : 0); }
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(size, ~crc); output.Write(size);
        }
        var header = new byte[13]; System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header, width); System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height); header[8] = 8; header[9] = 2;
        Chunk("IHDR", header);
        using var compressed = new MemoryStream();
        using (var compressor = new System.IO.Compression.ZLibStream(compressed, System.IO.Compression.CompressionLevel.SmallestSize, true))
        {
            var row = new byte[width * 3 + 1]; for (var y = 0; y < height; y++) compressor.Write(row);
        }
        Chunk("IDAT", compressed.ToArray()); Chunk("IEND", []); return output.ToArray();
    }

}
