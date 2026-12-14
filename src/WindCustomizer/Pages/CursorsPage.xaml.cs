using System.Windows;
using System.Windows.Controls;
using Wpf.Ui.Controls;
using WindCustomizer.Core;

namespace WindCustomizer.Pages;

public partial class CursorsPage : UserControl, IRefreshable
{
    public CursorsPage() => InitializeComponent();

    public void Refresh()
    {
        var schemes = CursorService.GetSchemes();
        Schemes.ItemsSource = schemes;
        var current = CursorService.CurrentScheme;
        Schemes.SelectedItem = schemes.FirstOrDefault(s => s.Id.Equals(current, StringComparison.OrdinalIgnoreCase));
        SizeSlider.Value = CursorService.Size;
        SizeText.Text = $"{(int)SizeSlider.Value} px";
    }

    private void OnApply(object sender, RoutedEventArgs e)
    {
        if (Schemes.SelectedItem is CursorScheme scheme)
            Ui.Run(() => CursorService.Apply(scheme.Id), $"Схема «{scheme.Display}» применена.");
        else
            App.Notify("Сначала выберите схему в списке.", InfoBarSeverity.Warning);
    }

    private void OnReset(object sender, RoutedEventArgs e)
    {
        if (Ui.Run(CursorService.ResetToDefault, "Вернулись стандартные указатели.")) Schemes.SelectedItem = null;
    }

    // Срабатывает ещё при загрузке разметки, когда подписи ещё нет.
    private void OnSizeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (SizeText != null) SizeText.Text = $"{(int)SizeSlider.Value} px";
    }

    private void OnApplySize(object sender, RoutedEventArgs e)
    {
        var size = (int)SizeSlider.Value;
        Ui.Run(() => CursorService.Size = size, $"Размер указателя: {size} px.");
    }
}
