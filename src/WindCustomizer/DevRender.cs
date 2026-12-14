#if DEBUG
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WindCustomizer;

/// <summary>
/// Только для разработки: WindCustomizer.exe --render &lt;папка&gt; рисует каждую страницу в PNG и закрывается.
/// Ничего в Windows не меняет — страницы только читают настройки.
/// </summary>
internal static class DevRender
{
    public static string? OutputDir;

    public static async Task RunAsync(MainWindow window, ListBox nav, FrameworkElement host)
    {
        Directory.CreateDirectory(OutputDir!);
        for (int i = 0; i < nav.Items.Count; i++)
        {
            nav.SelectedIndex = i;
            for (int k = 0; k < 5; k++) await Dispatcher.Yield(DispatcherPriority.Background);
            await Task.Delay(700); // дать доиграть анимациям раскрытия
            var tag = ((ListBoxItem)nav.Items[i]).Tag;
            Save((FrameworkElement)window.Content, Path.Combine(OutputDir!, $"{i}-{tag}-window.png"));
            Save(host, Path.Combine(OutputDir!, $"{i}-{tag}-full.png"));
        }
        window.Close();
    }

    private static void Save(FrameworkElement element, string path)
    {
        int w = (int)Math.Ceiling(element.ActualWidth), h = (int)Math.Ceiling(element.ActualHeight);
        if (w == 0 || h == 0) return;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20)), null, new Rect(0, 0, w, h));
            dc.DrawRectangle(new VisualBrush(element), null, new Rect(0, 0, w, h));
        }
        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(path);
        enc.Save(fs);
    }
}
#endif
