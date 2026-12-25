// Helpers for the Screenshot Maker action. Never part of the app.
//   seed <family.db>                               writes an invented family with the real storage code
//   render <screenshots.json> <raw dir> <out dir>  puts real captures into the approved Good Games layout
using System.Text.Json;
using Good.Family.Core;
using Good.Family.Storage;
using SkiaSharp;

switch (args)
{
    case ["seed", var path]:
        await SeedAsync(path);
        break;
    case ["render", var list, var raw, var output]:
        Render(list, raw, output);
        break;
    default:
        throw new ArgumentException("Use: seed <family.db> | render <screenshots.json> <raw dir> <out dir>");
}

static async Task SeedAsync(string path)
{
    if (File.Exists(path))
    {
        throw new IOException("Refusing to change an existing family.");
    }

    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
    var store = new SqliteFamilyStore(path);
    static WeeklyAllowance Minutes(int weekday, int weekend) => new(TimeSpan.FromMinutes(weekday), TimeSpan.FromMinutes(weekend));
    var open = new Dictionary<string, GamePolicy>();
    await store.CreateProfileAsync(new ProfileEdit("Maya", AvatarKind.Illustration, "panda", "0000", AutoLockDelay.FiveMinutes, Minutes(60, 120),
        new Dictionary<string, GamePolicy> { ["good-pixel"] = new(false, Minutes(30, 60)), ["good-gulp"] = new(true, WeeklyAllowance.Unlimited) }));
    await store.CreateProfileAsync(new ProfileEdit("Leo", AvatarKind.Illustration, "rocket", null, AutoLockDelay.FiveMinutes, Minutes(45, 90), open));
    await store.CreateProfileAsync(new ProfileEdit("Mom", AvatarKind.Illustration, "sunflower", "0000", AutoLockDelay.OneMinute, WeeklyAllowance.Unlimited, open));
    await store.CreateProfileAsync(new ProfileEdit("Grandpa", AvatarKind.Illustration, "owl", null, AutoLockDelay.Never, WeeklyAllowance.Unlimited, open));
    await store.SetFamilyPinAsync("0000");

    // The daily catalog check counts as done, so every capture shows the bundled game list.
    var now = DateTimeOffset.UtcNow;
    await store.SaveCatalogStateAsync(new CatalogState(null, null, now, now, null));
    Console.WriteLine($"Seeded {(await store.GetOverviewAsync()).Profiles.Count} invented profiles.");
}

// Proportions of Good.Games assets/templates/store-screenshot-candidate.svg, reflowed for the size of the capture.
static void Render(string list, string raw, string output)
{
    using var json = JsonDocument.Parse(File.ReadAllBytes(list));
    var app = json.RootElement.GetProperty("app").GetString()!;
    var slogan = json.RootElement.GetProperty("slogan").GetString()!;
    using var regular = SystemFont(SKFontStyleWeight.Normal);
    using var semibold = SystemFont(SKFontStyleWeight.SemiBold);
    using var bold = SystemFont(SKFontStyleWeight.Bold);
    Directory.CreateDirectory(output);
    foreach (var screen in json.RootElement.GetProperty("screens").EnumerateArray())
    {
        var file = screen.GetProperty("id").GetString() + ".png";
        using var capture = SKBitmap.Decode(Path.Combine(raw, file)) ?? throw new InvalidDataException("Not a picture: " + file);
        int width = capture.Width, height = capture.Height;
        var unit = height / 2868f;
        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque, SKColorSpace.CreateSrgb()));
        var canvas = surface.Canvas;
        Background(canvas, width, height);

        var left = 100 * unit;
        Text(canvas, app, semibold, 44 * unit, left, 160 * unit, SKTextAlign.Left, new SKColor(0xB5, 0xDA, 0xFF), width - (2 * left));
        Text(canvas, screen.GetProperty("headline").GetString()!, bold, 74 * unit, left, 285 * unit, SKTextAlign.Left, SKColors.White, width - (2 * left));
        Text(canvas, slogan, regular, 44 * unit, width / 2f, 2715 * unit, SKTextAlign.Center, SKColors.White, width - (2 * left));

        // The whole capture, never cropped or stretched.
        var area = new SKRect(108 * unit, 430 * unit, width - (108 * unit), 2500 * unit);
        var place = area.AspectFit(new SKSize(width, height));
        using var frame = new SKRoundRect(place, 48 * unit);
        canvas.Save();
        canvas.ClipRoundRect(frame, antialias: true);
        using (var picture = SKImage.FromBitmap(capture))
        {
            canvas.DrawImage(picture, place, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        }

        canvas.Restore();
        using var edge = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 3 * unit, Color = new SKColor(0x63, 0x76, 0xA1) };
        canvas.DrawRoundRect(frame, edge);

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(output, file), data.ToArray());
        Console.WriteLine($"Rendered {file} at {width}x{height}.");
    }
}

static void Background(SKCanvas canvas, int width, int height)
{
    // SVG gradients in bounding-box units stretch with the page, so draw them on a unit square.
    canvas.Save();
    canvas.Scale(width, height);
    var page = new SKRect(0, 0, 1, 1);
    using var baseShader = SKShader.CreateRadialGradient(new SKPoint(.42f, .45f), .75f,
        [new SKColor(0x14, 0x1A, 0x6E), new SKColor(0x07, 0x0A, 0x3C), new SKColor(0x05, 0x06, 0x2A)], [0, .6f, 1], SKShaderTileMode.Clamp);
    using var glowShader = SKShader.CreateRadialGradient(new SKPoint(1, 1), .6f,
        [new SKColor(0x9A, 0x18, 0xE0, 217), new SKColor(0x9A, 0x18, 0xE0, 0)], [0, 1], SKShaderTileMode.Clamp);
    using var paint = new SKPaint { Shader = baseShader, IsDither = true };
    canvas.DrawRect(page, paint);
    paint.Shader = glowShader;
    canvas.DrawRect(page, paint);
    canvas.Restore();
}

static void Text(SKCanvas canvas, string text, SKTypeface face, float size, float x, float y, SKTextAlign align, SKColor color, float room)
{
    using var font = new SKFont(face, size) { Subpixel = true };
    if (font.MeasureText(text) > room)
    {
        throw new InvalidDataException("Too long for one line: " + text);
    }

    using var paint = new SKPaint { Color = color, IsAntialias = true };
    canvas.DrawText(text, x, y, align, font, paint);
}

static SKTypeface SystemFont(SKFontStyleWeight weight)
{
    var family = OperatingSystem.IsMacOS() ? ".AppleSystemUIFont" : OperatingSystem.IsWindows() ? "Segoe UI" : null;
    var face = SKTypeface.FromFamilyName(family, weight, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright) ?? SKTypeface.Default;
    Console.WriteLine($"Font for {weight}: {face.FamilyName} {face.FontWeight}");
    return face;
}
