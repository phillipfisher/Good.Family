// Renders art/avatars/*.svg (the source artwork) into the PNG files embedded in Good.Family.Client.
// Usage: dotnet run --project tools/RenderArt -- <svg folder> <output folder> <size> [contact sheet]
using SkiaSharp;
using Svg.Skia;

var size = int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture);
Directory.CreateDirectory(args[1]);
var files = Directory.GetFiles(args[0], "*.svg").Order(StringComparer.Ordinal).ToArray();
const int Columns = 8;
using var sheet = new SKBitmap(Columns * size, (files.Length + Columns - 1) / Columns * size);
using var sheetCanvas = new SKCanvas(sheet);
sheetCanvas.Clear(SKColors.White);
for (var i = 0; i < files.Length; i++)
{
    using var svg = new SKSvg();
    var picture = svg.Load(files[i]) ?? throw new InvalidDataException(files[i]);
    using var bitmap = new SKBitmap(size, size);
    using (var canvas = new SKCanvas(bitmap))
    {
        canvas.Clear(SKColors.Transparent);
        canvas.Scale(size / picture.CullRect.Width);
        canvas.DrawPicture(picture);
    }

    using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
    File.WriteAllBytes(Path.Combine(args[1], Path.GetFileNameWithoutExtension(files[i]) + ".png"), data.ToArray());

    var x = i % Columns * size;
    var y = i / Columns * size;
    using var clip = new SKPath();
    clip.AddCircle(x + (size / 2f), y + (size / 2f), size / 2f - 4);
    sheetCanvas.Save();
    sheetCanvas.ClipPath(clip, antialias: true);
    sheetCanvas.DrawBitmap(bitmap, x, y);
    sheetCanvas.Restore();
}

if (args.Length > 3)
{
    using var data = sheet.Encode(SKEncodedImageFormat.Png, 100);
    File.WriteAllBytes(args[3], data.ToArray());
}

Console.WriteLine($"Rendered {files.Length} avatars at {size}px.");
