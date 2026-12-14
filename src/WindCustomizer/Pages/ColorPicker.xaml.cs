using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Wpf.Ui.Controls;
using WindCustomizer.Core;

namespace WindCustomizer.Pages;

/// <summary>Выбор любого цвета: оттенок/насыщенность/яркость, при желании прозрачность и размытие.</summary>
public partial class ColorPicker : UserControl
{
    private bool _updating;
    private bool _withTransparency;

    /// <summary>Цвет и размытие, когда нажали «Применить».</summary>
    public event Action<Color, int>? Applied;
    public event Action? ResetRequested;

    /// <summary>Срабатывает при каждом движении ползунков — для превью в заголовке.</summary>
    public event Action<Color>? Changed;

    public Color Color { get; private set; }

    public ColorPicker()
    {
        InitializeComponent();

        var hue = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        for (int i = 0; i <= 6; i++) hue.GradientStops.Add(new GradientStop(ColorUtil.FromHsl(i / 6.0, 1, 0.5), i / 6.0));
        HueTrack.Background = hue;

        foreach (var hex in ColorUtil.WindowsAccents.Where((_, i) => i % 3 == 0).Append("#000000").Append("#FFFFFF"))
            Swatches.Children.Add(Ui.Swatch(ColorUtil.FromHex(hex), c => SetColor(c, (int)BlurSlider.Value, keepAlpha: true), 28));

        // Подписываемся после InitializeComponent: иначе ползунки дёргают обработчик раньше, чем созданы остальные элементы.
        foreach (var slider in new[] { HueSlider, SatSlider, LightSlider, TransparencySlider, BlurSlider })
            slider.ValueChanged += (_, _) => { if (!_updating) Update(); };
    }

    /// <summary>Для панели задач и «Пуска»: прозрачность и размытие фона.</summary>
    public bool WithTransparency
    {
        get => _withTransparency;
        set
        {
            _withTransparency = value;
            TransparencyRow.Visibility = BlurRow.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    public void SetColor(Color c, int blur = 25, bool keepAlpha = false)
    {
        _updating = true;
        var (h, s, l) = ColorUtil.ToHsl(c);
        HueSlider.Value = h * 360;
        SatSlider.Value = s * 100;
        LightSlider.Value = l * 100;
        if (!keepAlpha) TransparencySlider.Value = 100 - c.A * 100 / 255.0;
        BlurSlider.Value = blur;
        _updating = false;
        Update();
    }

    private void Update()
    {
        double h = HueSlider.Value / 360, s = SatSlider.Value / 100, l = LightSlider.Value / 100;
        var rgb = ColorUtil.FromHsl(h, s, l);
        byte alpha = _withTransparency ? (byte)Math.Round((100 - TransparencySlider.Value) * 2.55) : (byte)255;
        Color = Color.FromArgb(alpha, rgb.R, rgb.G, rgb.B);

        Preview.Background = new SolidColorBrush(Color);
        HexBox.Text = ColorUtil.ToHex(Color);
        SatTrack.Background = new LinearGradientBrush(ColorUtil.FromHsl(h, 0, l), ColorUtil.FromHsl(h, 1, l), 0);
        LightTrack.Background = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 0),
            GradientStops =
            {
                new GradientStop(Colors.Black, 0),
                new GradientStop(ColorUtil.FromHsl(h, s, 0.5), 0.5),
                new GradientStop(Colors.White, 1),
            },
        };
        TransparencyLabel.Text = $"Прозрачность: {(int)TransparencySlider.Value}%";
        BlurLabel.Text = $"Размытие: {(int)BlurSlider.Value}";
        Changed?.Invoke(Color);
    }

    private bool TakeHex()
    {
        if (ColorUtil.ToHex(Color).Equals(HexBox.Text.Trim(), StringComparison.OrdinalIgnoreCase)) return true;
        if (!ColorUtil.TryParse(HexBox.Text, out var c))
        {
            App.Notify("Введите цвет в формате #RRGGBB, например #FF5A5F.", InfoBarSeverity.Warning);
            return false;
        }
        SetColor(c, (int)BlurSlider.Value, keepAlpha: true);
        return true;
    }

    private void OnHexKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) TakeHex();
    }

    private void OnApply(object sender, RoutedEventArgs e)
    {
        if (TakeHex()) Applied?.Invoke(Color, (int)BlurSlider.Value);
    }

    private void OnFromWallpaper(object sender, RoutedEventArgs e)
    {
        if (ColorUtil.DominantColor(WallpaperService.CurrentImage) is { } c) SetColor(c, (int)BlurSlider.Value, keepAlpha: true);
        else App.Notify("Не удалось определить цвет: обои не найдены или слишком однотонные.", InfoBarSeverity.Warning);
    }

    private void OnReset(object sender, RoutedEventArgs e) => ResetRequested?.Invoke();
}
