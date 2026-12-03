using Pantry.Api.Claude;
using SkiaSharp;

namespace Pantry.Api.Receipts;

public class UnreadableImageException()
    : Exception("This image format can't be read. Take a new photo, or upload a JPEG, PNG or PDF.");

/// <summary>Turns an upload into images Claude reads well: upright, and long receipts cut into tiles.</summary>
public static class ReceiptImagePreparer
{
    private const int MaxEdge = 1568;
    private const float Overlap = 0.1f;

    public static IReadOnlyList<ClaudeContent> Prepare(byte[] data, string mediaType)
    {
        if (mediaType == "application/pdf") return [new ClaudeContent.Pdf(data)];

        using var image = DecodeUpright(data);
        var ratio = (float)image.Height / image.Width;
        var tiles = ratio > 2.5f ? (int)Math.Ceiling(ratio / 2) : 1;
        var tileHeight = image.Height / (tiles - (tiles - 1) * Overlap);
        return Enumerable.Range(0, tiles)
            .Select(i => Encode(image, SKRect.Create(0, i * tileHeight * (1 - Overlap), image.Width, tileHeight)))
            .ToList<ClaudeContent>();
    }

    private static SKBitmap DecodeUpright(byte[] data)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(data)) ?? throw new UnreadableImageException();
        using var stored = SKBitmap.Decode(codec) ?? throw new UnreadableImageException();
        float w = stored.Width, h = stored.Height;

        // Maps stored pixels to upright ones: x' = a·x + b·y + c, y' = d·x + e·y + f.
        var matrix = codec.EncodedOrigin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
            SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1),
            _ => SKMatrix.Identity,
        };
        var turned = codec.EncodedOrigin >= SKEncodedOrigin.LeftTop;
        var upright = turned ? new SKBitmap(stored.Height, stored.Width) : new SKBitmap(stored.Width, stored.Height);
        using var canvas = new SKCanvas(upright);
        canvas.Clear(SKColors.White);
        canvas.SetMatrix(matrix);
        canvas.DrawBitmap(stored, 0, 0);
        return upright;
    }

    private static ClaudeContent.Image Encode(SKBitmap image, SKRect part)
    {
        var scale = Math.Min(1, MaxEdge / Math.Max(part.Width, part.Height));
        using var tile = new SKBitmap((int)(part.Width * scale), (int)(part.Height * scale));
        using (var canvas = new SKCanvas(tile))
        using (var source = SKImage.FromBitmap(image))
            canvas.DrawImage(source, part, SKRect.Create(tile.Width, tile.Height),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        return new ClaudeContent.Image(tile.Encode(SKEncodedImageFormat.Jpeg, 85).ToArray(), "image/jpeg");
    }
}
