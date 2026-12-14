using System.Windows;
using System.Windows.Controls;
using WindCustomizer.Core;

namespace WindCustomizer.Pages;

public partial class ExplorerPage : UserControl, IRefreshable
{
    public ExplorerPage() => InitializeComponent();

    public void Refresh()
    {
        ClassicMenu.IsChecked = ExplorerService.ClassicMenu;
        ShowExtensions.IsChecked = ExplorerService.ShowExtensions;
        ShowHidden.IsChecked = ExplorerService.ShowHidden;
        OpenThisPc.IsChecked = ExplorerService.OpenThisPc;
    }

    private void OnClassicMenu(object s, RoutedEventArgs e) =>
        Ui.Toggle(s, v => ExplorerService.ClassicMenu = v,
            "Классическое меню включено. Перезапустите Проводник на главной странице.",
            "Меню Windows 11 вернётся после перезапуска Проводника.");

    private void OnShowExtensions(object s, RoutedEventArgs e) =>
        Ui.Toggle(s, v => ExplorerService.ShowExtensions = v, "Расширения файлов показаны.", "Расширения файлов скрыты.");

    private void OnShowHidden(object s, RoutedEventArgs e) =>
        Ui.Toggle(s, v => ExplorerService.ShowHidden = v, "Скрытые файлы показаны.", "Скрытые файлы снова скрыты.");

    private void OnOpenThisPc(object s, RoutedEventArgs e) =>
        Ui.Toggle(s, v => ExplorerService.OpenThisPc = v, "Проводник будет открываться на «Этот компьютер».", "Проводник будет открываться на «Главной».");
}
