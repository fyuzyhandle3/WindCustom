using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Wpf.Ui.Controls;
using WindCustomizer.Core;

namespace WindCustomizer.Pages;

/// <summary>Страница перечитывает настройки Windows, когда её открывают.</summary>
internal interface IRefreshable
{
    void Refresh();
}

internal static class Ui
{
    public static Border Swatch(Color color, Action<Color> onPick, double size = 34)
    {
        var swatch = new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(6),
            Margin = new Thickness(0, 0, 6, 6),
            Background = new SolidColorBrush(color),
            Cursor = Cursors.Hand,
            ToolTip = ColorUtil.ToHex(color),
        };
        swatch.MouseLeftButtonUp += (_, _) => onPick(color);
        return swatch;
    }

    /// <summary>Выполняет действие и показывает результат во всплывающей плашке.</summary>
    public static bool Run(Action action, string success)
    {
        try
        {
            action();
            App.Notify(success);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            App.Notify("Windows не разрешает сторонним программам менять этот параметр. Его можно поменять только в «Параметрах».",
                InfoBarSeverity.Warning);
        }
        catch (Exception ex)
        {
            App.Notify(ex.Message, InfoBarSeverity.Error);
        }
        return false;
    }

    public static async Task RestoreOriginalAsync()
    {
        var original = SnapshotService.LoadOriginal();
        if (original == null)
        {
            App.Notify("Резервной копии пока нет: она создаётся при первом обычном запуске приложения.", InfoBarSeverity.Warning);
            return;
        }

        var answer = await new Wpf.Ui.Controls.MessageBox
        {
            Title = "Вернуть всё как было?",
            Content = $"Тема, цвета, обои, панель задач, «Пуск», Проводник и указатели вернутся к состоянию " +
                      $"от {original.Created:d MMMM yyyy, HH:mm} — до первого запуска WindCustomizer.\n\nВаши пресеты останутся.",
            PrimaryButtonText = "Вернуть",
            CloseButtonText = "Отмена",
        }.ShowDialogAsync();

        if (answer == Wpf.Ui.Controls.MessageBoxResult.Primary) await ApplySnapshotAsync(original);
    }

    public static async Task ApplySnapshotAsync(Snapshot snapshot)
    {
        App.Notify($"Применяю «{snapshot.Name}»…", InfoBarSeverity.Informational);
        try
        {
            int failed = await SnapshotService.ApplyAsync(snapshot);
            if (failed == 0) App.Notify($"«{snapshot.Name}» применён. Если что-то не обновилось — перезапустите Проводник на главной.");
            else if (failed < 0) App.Notify("Готово, кроме вида панели и «Пуска»: без прав администратора Windhawk не изменить.", InfoBarSeverity.Warning);
            else App.Notify($"«{snapshot.Name}» применён, но {failed} параметр(ов) Windows изменить не дала.", InfoBarSeverity.Warning);
        }
        catch (Exception ex)
        {
            App.Notify(ex.Message, InfoBarSeverity.Error);
        }
        (Application.Current.MainWindow as MainWindow)?.RefreshCurrentPage();
    }

    public static ImageBrush ImageFill(ImageSource source) => new(source) { Stretch = Stretch.UniformToFill };

    /// <summary>Переключатель: применяет значение, а при ошибке возвращается в прежнее положение.</summary>
    public static void Toggle(object sender, Action<bool> apply, string onText, string offText)
    {
        var toggle = (System.Windows.Controls.Primitives.ToggleButton)sender;
        bool on = toggle.IsChecked == true;
        if (!Run(() => apply(on), on ? onText : offText))
            toggle.IsChecked = !on;
    }
}
