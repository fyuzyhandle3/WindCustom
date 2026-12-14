using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Wpf.Ui.Controls;
using WindCustomizer.Core;

namespace WindCustomizer.Pages;

public partial class ShellStylePage : UserControl, IRefreshable
{
    public ShellStylePage() => InitializeComponent();

    public void Refresh()
    {
        bool installed = WindhawkService.Installed;
        NoWindhawk.Visibility = installed ? Visibility.Collapsed : Visibility.Visible;
        Controls.Visibility = installed ? Visibility.Visible : Visibility.Collapsed;
        if (!installed) return;

        Fill(TaskbarTheme, TaskbarHint, WindhawkService.TaskbarMod, "Windows 11 Taskbar Styler");
        Fill(StartTheme, StartHint, WindhawkService.StartMod, "Windows 11 Start Menu Styler");

        ModList.Children.Clear();
        foreach (var mod in WindhawkService.GetMods()) ModList.Children.Add(ModRow(mod));
    }

    private UIElement ModRow(ModInfo mod)
    {
        var toggle = new ToggleSwitch { IsChecked = mod.Enabled };
        // После применения Refresh() перестроит список, так что при отказе в UAC переключатель сам вернётся.
        toggle.Click += async (_, _) => await ApplyAsync(
            [new WindhawkChange(mod.Id, "Disabled", toggle.IsChecked == true ? "0" : "1")],
            toggle.IsChecked == true ? $"Мод «{mod.Name}» включён." : $"Мод «{mod.Name}» выключен.");

        return new CardControl
        {
            Margin = new Thickness(0, 0, 0, 4),
            Icon = new SymbolIcon(SymbolRegular.PuzzlePiece24) { FontSize = 20 },
            Header = new StackPanel
            {
                Children =
                {
                    new System.Windows.Controls.TextBlock { Text = mod.Name },
                    new System.Windows.Controls.TextBlock { Text = mod.Description, Style = (Style)FindResource("Hint") },
                },
            },
            Content = toggle,
        };
    }

    private static void Fill(ComboBox box, System.Windows.Controls.TextBlock hint, string mod, string modName)
    {
        if (!WindhawkService.ModInstalled(mod))
        {
            box.IsEnabled = false;
            box.ItemsSource = null;
            hint.Text = $"В Windhawk не установлен мод «{modName}». Откройте Windhawk → Explore, найдите его и нажмите Install.";
            return;
        }

        var current = WindhawkService.GetSetting(mod, "theme");
        var themes = WindhawkService.GetThemes(mod);
        if (!themes.Any(t => t.Id == current)) themes.Insert(0, new ThemeOption(current, current));
        box.IsEnabled = true;
        box.ItemsSource = themes;
        box.SelectedItem = themes.First(t => t.Id == current);
    }

    private List<WindhawkChange> Wanted(string taskbar, string start)
    {
        var wanted = new Dictionary<string, string>();
        foreach (var (box, mod, theme) in new[] { (TaskbarTheme, WindhawkService.TaskbarMod, taskbar), (StartTheme, WindhawkService.StartMod, start) })
        {
            if (!box.IsEnabled) continue;
            wanted[$"{mod}/theme"] = theme;
            // Свой цвет из «Цветов» лежит поверх темы и закрыл бы её фон — при смене темы убираем его.
            foreach (var c in WindhawkService.ColorChanges(mod, null, 0)) wanted[$"{mod}/{c.Name}"] = c.Value;
        }
        return WindhawkService.Diff(wanted);
    }

    private async Task ApplyAsync(List<WindhawkChange> changes, string success)
    {
        if (changes.Count == 0 && WindhawkService.EngineRunning)
        {
            App.Notify("Уже применено — менять нечего.", InfoBarSeverity.Informational);
            return;
        }
        try
        {
            if (await WindhawkService.ApplyAsync(changes))
                App.Notify(success);
            else
                App.Notify("Без разрешения администратора настройки Windhawk не изменить.", InfoBarSeverity.Warning);
        }
        catch (Exception ex)
        {
            App.Notify(ex.Message, InfoBarSeverity.Error);
        }
        (Application.Current.MainWindow as MainWindow)?.RefreshCurrentPage(); // и страницу, и статус Windhawk слева
    }

    private async void OnApply(object sender, RoutedEventArgs e)
    {
        var taskbar = (TaskbarTheme.SelectedItem as ThemeOption)?.Id ?? "";
        var start = (StartTheme.SelectedItem as ThemeOption)?.Id ?? "";
        await ApplyAsync(Wanted(taskbar, start), "Готово. Панель задач и «Пуск» обновятся через пару секунд.");
    }

    private async void OnReset(object sender, RoutedEventArgs e) =>
        await ApplyAsync(Wanted("", ""), "Вернул обычный вид панели задач и «Пуска».");

    private void OnOpenWindhawk(object sender, RoutedEventArgs e)
    {
        if (WindhawkService.FindWindhawkShortcut() is { } lnk)
            Process.Start(new ProcessStartInfo(lnk) { UseShellExecute = true });
        else
            App.Notify("Не нашёл ярлык Windhawk в меню «Пуск».", InfoBarSeverity.Warning);
    }

    private void OnOpenWebsite(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("https://windhawk.net") { UseShellExecute = true });
}
