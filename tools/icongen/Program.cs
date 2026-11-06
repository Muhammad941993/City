using SkiaSharp;

// One-off generator for the site's icons. Draws the same teal pin logo as the header (Services/Icons.cs "pin").
var outDir = args[0];
Directory.CreateDirectory(outDir);

var teal = SKColor.Parse("#0B7A83");
var tealDark = SKColor.Parse("#08626A");
var pinPath = SKPath.ParseSvgPathData("M12 21 s7 -6.2 7 -11 a7 7 0 1 0 -14 0 c0 4.8 7 11 7 11 z")!;

// Draws the 24x24 pin icon centred at (cx, cy) with the given on-screen size.
void Pin(SKCanvas c, float cx, float cy, float size, SKColor color, float stroke = 2.2f)
{
    c.Save();
    var s = size / 24f;
    c.Translate(cx - size / 2, cy - size / 2);
    c.Scale(s);
    using var paint = new SKPaint { Color = color, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = stroke, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
    c.DrawPath(pinPath, paint);
    c.DrawCircle(12, 10, 2.5f, paint);
    c.Restore();
}

void Save(SKBitmap bmp, string name)
{
    using var img = SKImage.FromBitmap(bmp);
    using var data = img.Encode(SKEncodedImageFormat.Png, 100);
    File.WriteAllBytes(Path.Combine(outDir, name), data.ToArray());
    Console.WriteLine($"{name} {bmp.Width}x{bmp.Height}");
}

// Square icon: teal background, white pin. pinRatio is the pin's share of the width (smaller for maskable: safe zone).
SKBitmap Square(int px, float pinRatio, float corner)
{
    var bmp = new SKBitmap(px, px);
    using var c = new SKCanvas(bmp);
    c.Clear(SKColors.Transparent);
    using var bg = new SKPaint { Color = teal, IsAntialias = true };
    c.DrawRoundRect(0, 0, px, px, corner * px, corner * px, bg);
    Pin(c, px / 2f, px / 2f, px * pinRatio, SKColors.White, 2f);
    return bmp;
}

Save(Square(192, 0.62f, 0.22f), "icon-192.png");
Save(Square(512, 0.62f, 0.22f), "icon-512.png");
Save(Square(512, 0.46f, 0f), "icon-maskable-512.png");   // full bleed, pin inside the 80% safe zone
Save(Square(180, 0.62f, 0f), "../apple-touch-icon.png");  // iOS rounds the corners itself

// Share image 1200x630 (WhatsApp / Facebook link previews): logo only, because Arabic text needs shaping this tool does not do.
{
    var bmp = new SKBitmap(1200, 630);
    using var c = new SKCanvas(bmp);
    using (var shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(1200, 630), [teal, tealDark], SKShaderTileMode.Clamp))
    using (var p = new SKPaint { Shader = shader })
        c.DrawRect(0, 0, 1200, 630, p);
    using var soft = new SKPaint { Color = new SKColor(255, 255, 255, 22), IsAntialias = true };
    c.DrawCircle(1080, 90, 260, soft);
    c.DrawCircle(110, 560, 210, soft);
    c.DrawCircle(600, 315, 250, new SKPaint { Color = new SKColor(255, 255, 255, 38), IsAntialias = true });
    Pin(c, 600, 315, 330, SKColors.White, 1.7f);
    Save(bmp, "share.png");
}
