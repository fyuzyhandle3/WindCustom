using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Wpf.Ui.Controls;
using WindCustomizer.Core;

namespace WindCustomizer.Pages;

public partial class WallpaperPage : UserControl, IRefreshable
{
    private static readonly string[] ImageExtensions = [".jpg", ".jpeg", ".png", ".bmp", ".webp", ".jfif"];
    private static readonly string[] SolidColors =
        ["#000000", "#1E1E1E", "#2B2B2B", "#0F172A", "#1E293B", "#312E81", "#4C1D95", "#064E3B",
         "#7F1D1D", "#0B3D91", "#F5F5F5", "#E0E7FF", "#FDE68A", "#FBCFE8", "#BBF7D0"];

    private bool _loading;

    public WallpaperPage()
    {
        InitializeComponent();
        foreach (var style in WallpaperService.Styles) StyleBox.Items.Add(style.Name);

        foreach (var preset in GradientWallpapers.All)
        {
            var thumb = new Border
            {
                Width = 200,
                Height = 112,
                CornerRadius = new CornerRadius(8),
                Background = Ui.ImageFill(GradientWallpapers.Render(preset, 320, 180)),
                Cursor = Cursors.Hand,
            };
            var tile = new StackPanel { Margin = new Thickness(0, 0, 12, 12), Children = { thumb, new System.Windows.Controls.TextBlock { Text = preset.Name, Margin = new Thickness(2, 6, 0, 0) } } };
            thumb.MouseLeftButtonUp += async (_, _) => await ApplyGradient(preset);
            Gallery.Children.Add(tile);
        }

        foreach (var hex in SolidColors)
            Solids.Children.Add(Ui.Swatch(ColorUtil.FromHex(hex), c =>
            {
                if (Ui.Run(() => WallpaperService.SetSolid(c), "Сплошной цвет установлен.")) Refresh();
            }, 40));
    }

    public void Refresh()
    {
        _loading = true;
        StyleBox.SelectedIndex = WallpaperService.CurrentStyleIndex;
        _loading = false;

        var path = WallpaperService.Current;
        CurrentPath.Text = path.Length > 0 ? path : "Сплошной цвет";
        CurrentPath.ToolTip = CurrentPath.Text;
        Preview.Background = LoadPreview(path) is { } img ? Ui.ImageFill(img) : new SolidColorBrush(Color.FromArgb(0x22, 0x80, 0x80, 0x80));
    }

    private static BitmapImage? LoadPreview(string path)
    {
        if (path.Length == 0 || !File.Exists(path)) return null;
        try
        {
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.UriSource = new Uri(path);
            bi.DecodePixelWidth = 576;
            bi.CacheOption = BitmapCacheOption.OnLoad;            // не держать файл открытым
            bi.CreateOptions = BitmapCreateOptions.IgnoreImageCache; // путь тот же, а картинка новая
            bi.EndInit();
            bi.Freeze();
            return bi;
        }
        catch
        {
            return null;
        }
    }

    private void SetWallpaper(string path)
    {
        var style = Math.Max(StyleBox.SelectedIndex, 0);
        if (Ui.Run(() => WallpaperService.Set(path, style), "Обои установлены.")) Refresh();
    }

    private async Task ApplyGradient(GradientPreset preset)
    {
        App.Notify($"Рисую обои «{preset.Name}»…", InfoBarSeverity.Informational);
        await Dispatcher.Yield(DispatcherPriority.Background);
        SetWallpaper(GradientWallpapers.Save(preset));
    }

    private void OnPickFile(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Выберите изображение для обоев",
            Filter = "Изображения|" + string.Join(';', ImageExtensions.Select(x => "*" + x)),
        };
        if (dialog.ShowDialog() == true) SetWallpaper(dialog.FileName);
    }

    private void OnRandomFromFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Папка с обоями" };
        if (dialog.ShowDialog() != true) return;

        var files = Directory.EnumerateFiles(dialog.FolderName)
            .Where(f => ImageExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
            .ToArray();
        if (files.Length == 0)
        {
            App.Notify("В этой папке нет картинок.", InfoBarSeverity.Warning);
            return;
        }
        SetWallpaper(files[Random.Shared.Next(files.Length)]);
    }

    private void OnStyleChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || StyleBox.SelectedIndex < 0) return;
        var path = WallpaperService.Current;
        if (path.Length > 0 && File.Exists(path)) SetWallpaper(path);
    }
}
