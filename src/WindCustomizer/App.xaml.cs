using System.Windows;
using Wpf.Ui.Controls;
using WindCustomizer.Core;

namespace WindCustomizer;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Короткий запуск с правами администратора: записать настройки Windhawk и выйти, без окна.
        if (e.Args is [WindhawkService.ElevatedArg, var payload])
        {
            Shutdown(WindhawkService.RunElevated(payload));
            return;
        }

        // Запуск при входе в Windows: без окна вернуть последний вид и выйти.
        if (e.Args is [AutostartService.Arg])
        {
            RestoreLastLookAndExit();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            Notify(args.Exception.Message, InfoBarSeverity.Error);
            args.Handled = true;
        };

#if DEBUG
        if (e.Args is ["--render", var dir]) DevRender.OutputDir = dir;
        if (e.Args is ["--selftest"])
        {
            Shutdown(SelfTest.Run());
            return;
        }
#endif
        // Из песочницы реальные настройки не видны — не запоминаем их как «исходные».
        if (!RunningInSandbox)
        {
            bool firstRun = SnapshotService.IsFirstRun;
            try { SnapshotService.EnsureOriginal(); }
            catch { /* без резервной копии работаем дальше, кнопка отката просто будет недоступна */ }

            // На новом компьютере автозапуск включён по умолчанию, дальше решает переключатель на главной.
            // Если уже включён — переписываем путь: exe могли переместить.
            try { if (firstRun || AutostartService.Enabled) AutostartService.Enabled = true; }
            catch { /* без автозапуска приложение всё равно работает */ }

            SessionEnding += (_, _) => SaveLastLook();
        }

        // Заставка с логотипом, пока грузится окно; гаснет, когда окно нарисовалось.
        SplashScreen? splash = null;
#if DEBUG
        if (DevRender.OutputDir == null)
#endif
        {
            splash = new SplashScreen("Assets/splash.png");
            splash.Show(autoClose: false, topMost: true);
        }

        base.OnStartup(e);
        MainWindow = new MainWindow();
        MainWindow.ContentRendered += (_, _) => splash?.Close(TimeSpan.FromMilliseconds(500));
        MainWindow.Closed += (_, _) => SaveLastLook();
        MainWindow.Show();
    }

    /// <summary>Запоминаем вид, чтобы после перезагрузки вернуть его, если Windows что-то сбросила.</summary>
    public static void SaveLastLook()
    {
        if (RunningInSandbox) return;
        try { SnapshotService.SaveLastLook(); }
        catch { /* не получилось — автозапуск просто вернёт предыдущий сохранённый вид */ }
    }

    private async void RestoreLastLookAndExit()
    {
        try
        {
            if (SnapshotService.LoadLastLook() is { } last)
            {
                // Настройки Windhawk лежат в HKLM и сами не сбрасываются, а их запись спросила бы UAC при каждом входе.
                last.Windhawk = null;
                await SnapshotService.ApplyAsync(last);
            }
        }
        catch
        {
            // Не мешаем входу в Windows.
        }
        Shutdown();
    }

    /// <summary>
    /// Запущено изнутри Claude: его песочница подменяет реестр и AppData, и Windows не видит наших изменений.
    /// </summary>
    public static bool RunningInSandbox => Environment.GetEnvironmentVariable("CLAUDECODE") != null;

    public static void Notify(string message, InfoBarSeverity severity = InfoBarSeverity.Success) =>
        (Current?.MainWindow as MainWindow)?.ShowToast(message, severity);
}
