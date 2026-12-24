using Good.Family.Core;
using SkiaSharp;

namespace Good.Family.App.Services;

/// <summary>Turns an imported picture into a small square JPEG. Re-encoding drops location and all other metadata.</summary>
public static class PhotoNormalizer
{
    private const int MaxSourceBytes = 40 * 1024 * 1024;
    private const int MaxSourceSide = 12000;
    private const int WorkingSide = 1600;

    /// <summary>Decodes with the camera orientation applied, or returns null when it is not a usable picture.</summary>
    public static SKBitmap? Decode(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length is 0 or > MaxSourceBytes)
        {
            return null;
        }

        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data);
        if (codec is null || codec.Info.Width is < 1 or > MaxSourceSide || codec.Info.Height is < 1 or > MaxSourceSide)
        {
            return null;
        }

        using var decoded = SKBitmap.Decode(codec, new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        if (decoded is null)
        {
            return null;
        }

        var scale = Math.Min(1f, WorkingSide / (float)Math.Max(decoded.Width, decoded.Height));
        var (w, h) = (Math.Max(1, (int)(decoded.Width * scale)), Math.Max(1, (int)(decoded.Height * scale)));
        var turned = codec.EncodedOrigin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var result = new SKBitmap(turned ? h : w, turned ? w : h);
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.White);
        canvas.Concat(Orient(codec.EncodedOrigin, w, h));
        using var image = SKImage.FromBitmap(decoded);
        canvas.DrawImage(image, new SKRect(0, 0, w, h), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        return result;
    }

    /// <summary>Encodes a square region of the decoded picture within the stored size limits.</summary>
    public static byte[] Crop(SKBitmap source, SKRect square)
    {
        ArgumentNullException.ThrowIfNull(source);
        using var output = new SKBitmap(PhotoRules.NormalizedSize, PhotoRules.NormalizedSize, SKColorType.Rgba8888, SKAlphaType.Opaque);
        using (var canvas = new SKCanvas(output))
        using (var image = SKImage.FromBitmap(source))
        {
            canvas.Clear(SKColors.White);
            canvas.DrawImage(image, square, new SKRect(0, 0, output.Width, output.Height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        }

        for (var quality = 88; ; quality -= 12)
        {
            using var encoded = output.Encode(SKEncodedImageFormat.Jpeg, quality);
            if (encoded.Size <= PhotoRules.MaxBytes || quality < 20)
            {
                return encoded.ToArray();
            }
        }
    }

    private static SKMatrix Orient(SKEncodedOrigin origin, float w, float h) => origin switch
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
}
