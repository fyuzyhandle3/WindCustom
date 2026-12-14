using System.Windows;
using System.Windows.Controls;
using WindCustomizer.Core;

namespace WindCustomizer.Pages;

public partial class TaskbarPage : UserControl, IRefreshable
{
    private bool _loading;

    public TaskbarPage() => InitializeComponent();

    public void Refresh()
    {
        _loading = true;
        Centered.IsChecked = TaskbarService.Centered;
        TaskView.IsChecked = TaskbarService.TaskView;
        Widgets.IsChecked = TaskbarService.Widgets;
        AutoHide.IsChecked = TaskbarService.AutoHide;
        SearchMode.SelectedIndex = TaskbarService.SearchMode;
        _loading = false;
    }

    private void OnSearchMode(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || SearchMode.SelectedIndex < 0) return;
        var mode = SearchMode.SelectedIndex;
        Ui.Run(() => TaskbarService.SearchMode = mode, "Поиск на панели задач изменён.");
    }

    private void OnCentered(object s, RoutedEventArgs e) =>
        Ui.Toggle(s, v => TaskbarService.Centered = v, "Значки по центру.", "Значки слева.");

    private void OnTaskView(object s, RoutedEventArgs e) =>
        Ui.Toggle(s, v => TaskbarService.TaskView = v, "Кнопка «Представление задач» показана.", "Кнопка «Представление задач» скрыта.");

    // Windows защищает этот параметр от сторонних программ. Тогда открываем нужный раздел «Параметров».
    private void OnWidgets(object s, RoutedEventArgs e)
    {
        bool on = Widgets.IsChecked == true;
        try
        {
            TaskbarService.Widgets = on;
            App.Notify(on ? "Виджеты включены." : "Виджеты скрыты.");
        }
        catch (UnauthorizedAccessException)
        {
            Widgets.IsChecked = !on;
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:taskbar") { UseShellExecute = true });
            App.Notify("Виджеты Windows разрешает переключать только в «Параметрах» — открыл нужный раздел, переключатель «Мини-приложения».",
                Wpf.Ui.Controls.InfoBarSeverity.Informational);
        }
    }

    private void OnAutoHide(object s, RoutedEventArgs e) =>
        Ui.Toggle(s, v => TaskbarService.AutoHide = v, "Панель задач будет скрываться.", "Панель задач всегда видна.");
}
