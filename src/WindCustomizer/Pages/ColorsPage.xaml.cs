using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Wpf.Ui.Controls;
using WindCustomizer.Core;

namespace WindCustomizer.Pages;

public partial class ColorsPage : UserControl, IRefreshable
{
    private static readonly Color DefaultShellColor = Color.FromArgb(0x80, 0x10, 0x10, 0x10);

    public ColorsPage()
    {
        InitializeComponent();

        Bind(AccentPicker, AccentSwatch);
        AccentPicker.Applied += (c, _) => Ui.Run(() => ThemeService.SetAccent(c), $"Акцентный цвет {ColorUtil.ToHex(c)} применён.");
        AccentPicker.ResetRequested += () =>
        {
            if (Ui.Run(() => ThemeService.SetAccent(ColorUtil.FromHex("#0078D4")), "Вернул стандартный синий акцент.")) Refresh();
        };

        Bind(TitlePicker, TitleSwatch);
        TitlePicker.Applied += (c, _) => Ui.Run(() => ThemeService.SetTitleBarColor(c), $"Заголовки окон теперь {ColorUtil.ToHex(c)}.");
        TitlePicker.ResetRequested += () =>
        {
            if (Ui.Run(() => ThemeService.AccentOnTitleBars = false, "Заголовки окон снова стандартные.")) Refresh();
        };

        BindShell(TaskbarPicker, TaskbarSwatch, WindhawkService.TaskbarMod, "Панель задач");
        BindShell(StartPicker, StartSwatch, WindhawkService.StartMod, "«Пуск»");
    }

    private static void Bind(ColorPicker picker, Border swatch) =>
        picker.Changed += c => swatch.Background = new SolidColorBrush(c);

    private void BindShell(ColorPicker picker, Border swatch, string mod, string what)
    {
        Bind(picker, swatch);
        picker.Applied += async (c, blur) =>
            await ApplyShellAsync(WindhawkService.ColorChanges(mod, c, blur), $"{what}: цвет применён. Обновится через пару секунд.");
        picker.ResetRequested += async () =>
            await ApplyShellAsync(WindhawkService.ColorChanges(mod, null, 0), $"{what}: свой цвет убран, остался цвет темы.");
    }

    private async Task ApplyShellAsync(List<WindhawkChange> changes, string success)
    {
        try
        {
            if (await WindhawkService.ApplyAsync(changes)) App.Notify(success);
            else App.Notify("Без разрешения администратора настройки Windhawk не изменить.", InfoBarSeverity.Warning);
        }
        catch (Exception ex)
        {
            App.Notify(ex.Message, InfoBarSeverity.Error);
        }
    }

    public void Refresh()
    {
        SystemDark.IsChecked = ThemeService.SystemDark;
        AppsDark.IsChecked = ThemeService.AppsDark;
        Transparency.IsChecked = ThemeService.Transparency;
        AccentOnTaskbar.IsChecked = ThemeService.AccentOnTaskbar;

        AccentPicker.SetColor(ThemeService.GetAccent());
        TitlePicker.SetColor(ThemeService.AccentOnTitleBars ? ThemeService.GetTitleBarColor() : Colors.Black);
        TitleHint.Text = ThemeService.AccentOnTitleBars
            ? "Цвет полосы с названием окна и тонкой рамки вокруг"
            : "Сейчас стандартные. Выберите цвет — и заголовки всех окон станут им";

        RefreshShell(TaskbarExpander, TaskbarPicker, TaskbarHint, WindhawkService.TaskbarMod, "Фон панели: цвет, прозрачность и размытие поверх любой темы");
        RefreshShell(StartExpander, StartPicker, StartHint, WindhawkService.StartMod, "Фон меню: цвет, прозрачность и размытие поверх любой темы");
    }

    private static void RefreshShell(CardExpander expander, ColorPicker picker, System.Windows.Controls.TextBlock hint, string mod, string text)
    {
        bool ok = WindhawkService.ModInstalled(mod);
        expander.IsEnabled = ok;
        if (!ok)
        {
            expander.IsExpanded = false;
            hint.Text = "Нужен Windhawk с модом стилей — см. раздел «Вид панели и «Пуска»»";
            return;
        }
        hint.Text = text;
        var current = WindhawkService.GetColor(mod);
        picker.SetColor(current?.Color ?? DefaultShellColor, current?.Blur ?? 25);
    }

    private void OnSystemDark(object s, RoutedEventArgs e) =>
        Ui.Toggle(s, v => ThemeService.SystemDark = v, "Тёмная тема Windows включена.", "Светлая тема Windows включена.");

    private void OnAppsDark(object s, RoutedEventArgs e) =>
        Ui.Toggle(s, v => ThemeService.AppsDark = v, "Приложения теперь тёмные.", "Приложения теперь светлые.");

    private void OnTransparency(object s, RoutedEventArgs e) =>
        Ui.Toggle(s, v => ThemeService.Transparency = v, "Прозрачность включена.", "Прозрачность выключена.");

    private void OnAccentOnTaskbar(object s, RoutedEventArgs e) =>
        Ui.Toggle(s, v => ThemeService.AccentOnTaskbar = v, "Акцент на панели задач включён.", "Акцент на панели задач выключен.");
}
