using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using WindCustomizer.Core;
using WindCustomizer.Pages;

namespace WindCustomizer;

public partial class MainWindow : FluentWindow
{
    private readonly Dictionary<string, UserControl> _pages = [];
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(5) };

    public MainWindow()
    {
        InitializeComponent();
#if DEBUG
        if (DevRender.OutputDir != null)
        {
            // Окно за пределами экрана, чтобы не мешать.
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = -20000;
            Top = 0;
            ShowActivated = false;
        }
#endif
        _toastTimer.Tick += (_, _) => { Toast.IsOpen = false; _toastTimer.Stop(); };

        // Оформление всегда тёмное, а акцент берём из Windows — сразу видно, как он поменялся.
        ApplicationAccentColorManager.ApplySystemAccent();
        SystemEvents.UserPreferenceChanged += OnWindowsPreferenceChanged;
        Closed += (_, _) => SystemEvents.UserPreferenceChanged -= OnWindowsPreferenceChanged;
#if DEBUG
        Loaded += async (_, _) => { if (DevRender.OutputDir != null) await DevRender.RunAsync(this, Nav, Host); };
#endif

        SandboxWarning.IsOpen = App.RunningInSandbox;
        Nav.SelectedIndex = 0;
    }

    private void UpdateStatus()
    {
        var (ok, text) = !WindhawkService.Installed ? (false, "Windhawk не установлен")
            : !WindhawkService.EngineRunning ? (false, "Windhawk выключен — включу при «Применить»")
            : (true, "Windhawk работает");
        StatusDot.Fill = new SolidColorBrush(ok ? Color.FromRgb(0x3F, 0xB9, 0x50) : Color.FromRgb(0xE3, 0xA0, 0x08));
        StatusText.Text = text;
    }

    private void OnWindowsPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) =>
        Dispatcher.BeginInvoke(ApplicationAccentColorManager.ApplySystemAccent);

    private async void OnRestoreOriginal(object sender, RoutedEventArgs e) => await Ui.RestoreOriginalAsync();

    /// <summary>Перечитать текущую страницу (после отката или применения пресета).</summary>
    public void RefreshCurrentPage()
    {
        (Host.Content as IRefreshable)?.Refresh();
        UpdateStatus();
    }

    public void Navigate(string tag) =>
        Nav.SelectedItem = Nav.Items.OfType<ListBoxItem>().First(i => (string)i.Tag == tag);

    private void OnNavigate(object sender, SelectionChangedEventArgs e)
    {
        if (Nav.SelectedItem is not ListBoxItem { Tag: string tag }) return;
        if (!_pages.TryGetValue(tag, out var page))
        {
            page = tag switch
            {
                "shell" => new ShellStylePage(),
                "colors" => new ColorsPage(),
                "wallpaper" => new WallpaperPage(),
                "taskbar" => new TaskbarPage(),
                "explorer" => new ExplorerPage(),
                "cursors" => new CursorsPage(),
                _ => new HomePage(),
            };
            _pages[tag] = page;
        }
        (page as IRefreshable)?.Refresh();
        Host.Content = page;
        UpdateStatus();
    }

    public void ShowToast(string message, InfoBarSeverity severity)
    {
        Toast.Title = severity switch
        {
            InfoBarSeverity.Error => "Не получилось",
            InfoBarSeverity.Warning => "Обратите внимание",
            InfoBarSeverity.Informational => "Подождите",
            _ => "Готово",
        };
        Toast.Message = message;
        Toast.Severity = severity;
        Toast.IsOpen = true;
        _toastTimer.Stop();
        _toastTimer.Start();
    }
}
