using Pantry.Api.Claude;
using Pantry.Api.Receipts;
using SkiaSharp;

namespace Pantry.Api.Tests.Receipts;

public class ReceiptImagePreparerTests
{
    private static byte[] SolidJpeg(int width, int height, SKColor? topHalf = null)
    {
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        if (topHalf is { } color) canvas.DrawRect(0, 0, width, height / 2f, new SKPaint { Color = color });
        return bitmap.Encode(SKEncodedImageFormat.Jpeg, 90).ToArray();
    }

    private static SKBitmap Decode(ClaudeContent part) => SKBitmap.Decode(((ClaudeContent.Image)part).Data);

    [Fact]
    public void Tall_receipt_is_split_into_two_tiles_within_1568()
    {
        var parts = ReceiptImagePreparer.Prepare(SolidJpeg(1000, 4000), "image/jpeg");
        Assert.Equal(2, parts.Count);
        Assert.All(parts, p =>
        {
            using var tile = Decode(p);
            Assert.True(Math.Max(tile.Width, tile.Height) <= 1568);
        });
    }

    [Fact]
    public void Small_photo_is_not_enlarged()
    {
        using var image = Decode(Assert.Single(ReceiptImagePreparer.Prepare(SolidJpeg(600, 800), "image/jpeg")));
        Assert.Equal((600, 800), (image.Width, image.Height));
    }

    [Fact]
    public void Phone_rotation_is_applied()
    {
        // Orientation 6: stored on its side, must be turned 90° clockwise. The stored top ends up on the right.
        byte[] exif =
        [
            0xFF, 0xE1, 0x00, 0x22, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0,
            (byte)'I', (byte)'I', 0x2A, 0, 8, 0, 0, 0, 1, 0, 0x12, 0x01, 3, 0, 1, 0, 0, 0, 6, 0, 0, 0, 0, 0, 0, 0,
        ];
        var jpeg = SolidJpeg(800, 400, topHalf: SKColors.Black);
        byte[] rotated = [.. jpeg[..2], .. exif, .. jpeg[2..]];

        using var image = Decode(Assert.Single(ReceiptImagePreparer.Prepare(rotated, "image/jpeg")));

        Assert.Equal((400, 800), (image.Width, image.Height));
        Assert.True(image.GetPixel(350, 400).Red < 50);
        Assert.True(image.GetPixel(50, 400).Red > 200);
    }

    [Fact]
    public void Pdf_passes_through()
    {
        var part = Assert.Single(ReceiptImagePreparer.Prepare([1, 2, 3], "application/pdf"));
        Assert.Equal(new byte[] { 1, 2, 3 }, Assert.IsType<ClaudeContent.Pdf>(part).Data);
    }

    [Fact]
    public void Unreadable_image_gives_a_clear_error() =>
        Assert.Throws<UnreadableImageException>(() => ReceiptImagePreparer.Prepare([1, 2, 3], "image/heic"));
}
