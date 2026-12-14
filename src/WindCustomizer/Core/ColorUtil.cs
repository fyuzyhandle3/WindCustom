using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WindCustomizer.Core;

internal static class ColorUtil
{
    /// <summary>Палитра акцентных цветов из параметров Windows.</summary>
    public static readonly string[] WindowsAccents =
    [
        "#FFB900", "#FF8C00", "#F7630C", "#CA5010", "#DA3B01", "#EF6950", "#D13438", "#FF4343",
        "#E74856", "#E81123", "#EA005E", "#C30052", "#E3008C", "#BF0077", "#C239B3", "#9A0089",
        "#0078D4", "#0063B1", "#8E8CD8", "#6B69D6", "#8764B8", "#744DA9", "#B146C2", "#881798",
        "#0099BC", "#2D7D9A", "#00B7C3", "#038387", "#00B294", "#018574", "#00CC6A", "#10893E",
        "#7A7574", "#5D5A58", "#68768A", "#515C6B", "#567C73", "#486860", "#498205", "#107C10",
        "#767676", "#4C4A48", "#69797E", "#4A5459", "#647C64", "#525E54", "#847545", "#7E735F",
    ];

    public static Color FromHex(string hex)
    {
        var c = (Color)ColorConverter.ConvertFromString(hex.StartsWith('#') ? hex : "#" + hex);
        c.A = 255;
        return c;
    }

    public static bool TryParse(string text, out Color color)
    {
        try { color = FromHex(text.Trim()); return true; }
        catch { color = default; return false; }
    }

    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    /// <summary>Windows хранит цвета в реестре как 0xAABBGGRR.</summary>
    public static int ToAbgr(Color c) => unchecked((int)(0xFF000000u | (uint)c.B << 16 | (uint)c.G << 8 | c.R));

    public static Color FromAbgr(int value)
    {
        var u = unchecked((uint)value);
        return Color.FromRgb((byte)u, (byte)(u >> 8), (byte)(u >> 16));
    }

    public static Color Shade(Color c, double delta)
    {
        var (h, s, l) = ToHsl(c);
        return FromHsl(h, s, Math.Clamp(l + delta, 0, 1));
    }

    public static (double h, double s, double l) ToHsl(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        double h = 0, s = 0, l = (max + min) / 2;
        if (max != min)
        {
            double d = max - min;
            s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
            if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
            else if (max == g) h = (b - r) / d + 2;
            else h = (r - g) / d + 4;
            h /= 6;
        }
        return (h, s, l);
    }

    public static Color FromHsl(double h, double s, double l)
    {
        if (s == 0) { var v = ToByte(l); return Color.FromRgb(v, v, v); }
        double q = l < 0.5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
        return Color.FromRgb(ToByte(Hue(p, q, h + 1 / 3.0)), ToByte(Hue(p, q, h)), ToByte(Hue(p, q, h - 1 / 3.0)));
    }

    private static double Hue(double p, double q, double t)
    {
        if (t < 0) t += 1;
        if (t > 1) t -= 1;
        if (t < 1 / 6.0) return p + (q - p) * 6 * t;
        if (t < 0.5) return q;
        if (t < 2 / 3.0) return p + (q - p) * (2 / 3.0 - t) * 6;
        return p;
    }

    private static byte ToByte(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);

    /// <summary>Самый «яркий» преобладающий цвет картинки — подходит как акцент.</summary>
    public static Color? DominantColor(string imagePath)
    {
        try
        {
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.UriSource = new Uri(imagePath);
            bi.DecodePixelWidth = 80;
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.EndInit();
            var bmp = new FormatConvertedBitmap(bi, PixelFormats.Bgra32, null, 0);
            int w = bmp.PixelWidth, h = bmp.PixelHeight;
            var px = new byte[w * h * 4];
            bmp.CopyPixels(px, w * 4, 0);

            // 12 корзин по оттенку, вес = насыщенность², чтобы серые пиксели не побеждали.
            var sum = new double[12, 4];
            for (int i = 0; i < px.Length; i += 4)
            {
                var c = Color.FromRgb(px[i + 2], px[i + 1], px[i]);
                var (hue, sat, light) = ToHsl(c);
                if (light < 0.12 || light > 0.92) continue;
                double weight = sat * sat;
                int bin = (int)(hue * 12) % 12;
                sum[bin, 0] += c.R * weight;
                sum[bin, 1] += c.G * weight;
                sum[bin, 2] += c.B * weight;
                sum[bin, 3] += weight;
            }

            int best = 0;
            for (int i = 1; i < 12; i++) if (sum[i, 3] > sum[best, 3]) best = i;
            if (sum[best, 3] <= 0) return null;

            var avg = Color.FromRgb(
                (byte)(sum[best, 0] / sum[best, 3]),
                (byte)(sum[best, 1] / sum[best, 3]),
                (byte)(sum[best, 2] / sum[best, 3]));
            var (fh, fs, fl) = ToHsl(avg);
            return FromHsl(fh, Math.Max(fs, 0.5), Math.Clamp(fl, 0.38, 0.6));
        }
        catch
        {
            return null;
        }
    }
}
