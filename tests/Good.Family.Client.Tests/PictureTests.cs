using Good.Family.App.Services;
using Good.Family.Core;
using SkiaSharp;

namespace Good.Family.Client.Tests;

public class PictureTests
{
    [Fact]
    public void Every_catalog_avatar_has_its_picture() =>
        Assert.All(AvatarCatalog.All, a => Assert.True(AvatarImages.Exists(a.Id), a.Id));

    [Theory]
    [InlineData(1600, 1000)]
    [InlineData(90, 4000)]
    [InlineData(20, 20)]
    public void Imported_photo_meets_the_storage_rules(int width, int height)
    {
        using var decoded = PhotoNormalizer.Decode(Noise(width, height))!;
        var side = Math.Min(decoded.Width, decoded.Height);
        var photo = PhotoNormalizer.Crop(decoded, new SKRect(0, 0, side, side));
        Assert.True(PhotoRules.IsAcceptable(photo));
    }

    [Fact]
    public void Camera_orientation_is_applied_and_metadata_is_dropped()
    {
        // Left half red, right half blue, tagged "rotate 90 degrees clockwise": red must end up on top.
        using var bitmap = new SKBitmap(400, 200);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Blue);
            using var red = new SKPaint { Color = SKColors.Red };
            canvas.DrawRect(0, 0, 200, 200, red);
        }

        using var decoded = PhotoNormalizer.Decode(WithExif(bitmap.Encode(SKEncodedImageFormat.Jpeg, 95).ToArray()))!;
        Assert.Equal((200, 400), (decoded.Width, decoded.Height));
        Assert.True(decoded.GetPixel(100, 50).Red > 200 && decoded.GetPixel(100, 350).Blue > 200);
        Assert.Equal(-1, PhotoNormalizer.Crop(decoded, new SKRect(0, 0, 200, 200)).AsSpan().IndexOf("Exif"u8));
    }

    [Fact]
    public void Broken_files_are_refused()
    {
        Assert.Null(PhotoNormalizer.Decode([]));
        Assert.Null(PhotoNormalizer.Decode("not a picture"u8.ToArray()));
    }

    private static byte[] Noise(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        var random = new Random(1);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                bitmap.SetPixel(x, y, new SKColor((uint)random.Next() | 0xFF000000));
            }
        }

        return bitmap.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    private static byte[] WithExif(byte[] jpeg)
    {
        // A minimal big-endian EXIF block with one entry: orientation (0x0112) = 6.
        byte[] tiff = [0x4D, 0x4D, 0, 42, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, 6, 0, 0, 0, 0, 0, 0];
        byte[] payload = [.. "Exif\0\0"u8, .. tiff];
        return [0xFF, 0xD8, 0xFF, 0xE1, 0, (byte)(payload.Length + 2), .. payload, .. jpeg.AsSpan(2)];
    }
}
