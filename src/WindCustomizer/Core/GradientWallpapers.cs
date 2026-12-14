using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WindCustomizer.Core;

internal sealed record GradientPreset(string Id, string Name, bool Light, Color Accent, Color Base, Color[] Blobs);

/// <summary>Обои рисуются прямо в приложении — ничего не нужно скачивать.</summary>
internal static class GradientWallpapers
{
    private static Color C(string hex) => ColorUtil.FromHex(hex);

    public static readonly GradientPreset[] All =
    [
        new("aurora", "Аврора", false, C("#00B294"), C("#0B1026"), [C("#00C9A7"), C("#845EC2"), C("#1F6F78")]),
        new("neon", "Неон", false, C("#B146C2"), C("#0D0221"), [C("#FF00A0"), C("#7B2FF7"), C("#00D4FF")]),
        new("sunset", "Закат", false, C("#F7630C"), C("#2D1B3D"), [C("#FF6F61"), C("#FFB86F"), C("#A4243B")]),
        new("ocean", "Океан", false, C("#0099BC"), C("#031B34"), [C("#0077B6"), C("#00B4D8"), C("#023E8A")]),
        new("forest", "Лес", false, C("#10893E"), C("#0B1F14"), [C("#2D6A4F"), C("#74C69D"), C("#1B4332")]),
        new("graphite", "Графит", false, C("#68768A"), C("#111111"), [C("#3A3A3A"), C("#5C5C66"), C("#222228")]),
        new("peach", "Персик", true, C("#EF6950"), C("#FFE8DC"), [C("#FFB4A2"), C("#FFD6A5"), C("#F4ACB7")]),
        new("lavender", "Лаванда", true, C("#8764B8"), C("#EEE8F8"), [C("#B39DDB"), C("#90CAF9"), C("#E1BEE7")]),
    ];

    /// <summary>Положения «пятен» света: центр (доля ширины/высоты) и радиус (доля ширины).</summary>
    private static readonly (double X, double Y, double R)[] Spots = [(0.12, 0.2, 0.7), (0.9, 0.3, 0.6), (0.55, 1.0, 0.75)];

    public static BitmapSource Render(GradientPreset p, int width, int height)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var shift = p.Light ? 0.04 : -0.05;
            dc.DrawRectangle(new LinearGradientBrush(p.Base, ColorUtil.Shade(p.Base, shift), 45), null,
                new Rect(0, 0, width, height));

            for (int i = 0; i < p.Blobs.Length && i < Spots.Length; i++)
            {
                var color = p.Blobs[i];
                var brush = new RadialGradientBrush
                {
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(210, color.R, color.G, color.B), 0),
                        new GradientStop(Color.FromArgb(90, color.R, color.G, color.B), 0.45),
                        new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1),
                    },
                };
                var (x, y, r) = Spots[i];
                dc.DrawEllipse(brush, null, new Point(x * width, y * height), r * width, r * width);
            }
        }

        var bmp = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        bmp.Freeze();
        return bmp;
    }

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    /// <summary>Рисует обои в разрешении экрана и возвращает путь к PNG.</summary>
    public static string Save(GradientPreset p)
    {
        int w = Math.Clamp(GetSystemMetrics(0), 1280, 3840);
        int h = Math.Clamp(GetSystemMetrics(1), 720, 2160);
        var dir = Path.Combine(SnapshotService.DataDir, "wallpapers");
        var path = Path.Combine(dir, $"{p.Id}-{w}x{h}.png");
        if (File.Exists(path)) return path;

        Directory.CreateDirectory(dir);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(Render(p, w, h)));
        using var stream = File.Create(path);
        encoder.Save(stream);
        return path;
    }
}
