using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Wpf.Ui.Controls;
using WindCustomizer.Core;
using TextBlock = System.Windows.Controls.TextBlock;

namespace WindCustomizer.Pages;

public partial class HomePage : UserControl, IRefreshable
{
    /// <summary>Разделы для поиска: тег страницы, название, слова (основы слов), по которым её найти.</summary>
    private static readonly (string Tag, string Title, string Words)[] Sections =
    [
        ("shell", "Вид панели и «Пуска»", "панель задач пуск меню тема windhawk прозрачн мод стиль"),
        ("colors", "Цвета", "цвет акцент тёмн темн светл тема заголов окн рамк прозрачн размыт панель задач пуск"),
        ("wallpaper", "Обои", "обои фон картинк изображен рабочий стол wallpaper"),
        ("taskbar", "Кнопки панели задач", "панель задач кнопк центр слева виджет поиск представлен скрыва автоскры"),
        ("explorer", "Проводник", "проводник расширен скрыт файл контекстн меню папк этот компьютер"),
        ("cursors", "Указатели мыши", "курсор указател мыш размер"),
    ];

    public HomePage()
    {
        InitializeComponent();
        foreach (var preset in GradientWallpapers.All) Styles.Children.Add(StyleCard(preset));
        ThumbGlass.Background = Ui.ImageFill(GradientWallpapers.Render(GradientWallpapers.All.First(p => p.Id == "ocean"), 192, 192));
        ThumbShare.Background = Ui.ImageFill(GradientWallpapers.Render(GradientWallpapers.All.First(p => p.Id == "neon"), 192, 192));
    }

    public void Refresh()
    {
        PresetList.Children.Clear();
        var presets = SnapshotService.LoadPresets();
        NoPresets.Visibility = presets.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var preset in presets) PresetList.Children.Add(PresetRow(preset));

        ThumbMatch.Background = WallpaperThumb() ?? Ui.ImageFill(GradientWallpapers.Render(GradientWallpapers.All[0], 192, 192));
        bool glass = WindhawkService.ModInstalled(WindhawkService.TaskbarMod) || WindhawkService.ModInstalled(WindhawkService.StartMod);
        GlassDot.Fill = new SolidColorBrush(glass ? Color.FromRgb(0x3F, 0xB9, 0x50) : Color.FromRgb(0xE3, 0xA0, 0x08));
        GlassStatus.Text = glass ? "Работает" : "Нужен Windhawk";
        Autostart.IsChecked = AutostartService.Enabled;
    }

    private void OnAutostart(object sender, RoutedEventArgs e) =>
        Ui.Toggle(sender, on =>
            {
                AutostartService.SetByUser(on);
                if (on) App.SaveLastLook(); // чтобы было что вернуть, даже если приложение не закрывали
            },
            "Буду запускаться вместе с Windows и возвращать ваш вид.", "Автозапуск выключен.");

    private static ImageBrush? WallpaperThumb()
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.UriSource = new Uri(WallpaperService.CurrentImage);
            image.DecodePixelWidth = 192;
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            return Ui.ImageFill(image);
        }
        catch
        {
            return null;
        }
    }

    private static void Go(string tag) => (Application.Current.MainWindow as MainWindow)?.Navigate(tag);

    // ── Поиск ──

    private void OnSearch(object sender, TextChangedEventArgs e)
    {
        var words = Search.Text.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        SearchResults.Children.Clear();
        foreach (var s in Sections.Where(s => words.Length > 0 && words.All(w => (s.Title + " " + s.Words).ToLowerInvariant().Contains(w))))
        {
            var item = new Wpf.Ui.Controls.Button
            {
                Content = s.Title,
                Icon = new SymbolIcon(SymbolRegular.ArrowRight24),
                Appearance = ControlAppearance.Transparent,
                BorderThickness = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(12, 8, 12, 8),
            };
            item.Click += (_, _) => { SearchPopup.IsOpen = false; Search.Text = ""; Go(s.Tag); };
            SearchResults.Children.Add(item);
        }
        if (words.Length > 0 && SearchResults.Children.Count == 0)
            SearchResults.Children.Add(new TextBlock { Text = "Ничего не нашлось", Margin = new Thickness(12, 8, 12, 8), Opacity = 0.7 });
        SearchPopup.IsOpen = words.Length > 0;
    }

    private void OnSearchKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && SearchResults.Children.OfType<Wpf.Ui.Controls.Button>().FirstOrDefault() is { } first)
            first.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        else if (e.Key == Key.Escape)
            SearchPopup.IsOpen = false;
    }

    // ── Баннер и карточки ──

    private void OnHero(object sender, RoutedEventArgs e) => Go("colors");

    /// <summary>Как Material You: берём главный цвет обоев и красим им акцент, заголовки окон, панель задач и «Пуск».</summary>
    private async void OnMatchWallpaper(object sender, RoutedEventArgs e)
    {
        if (ColorUtil.DominantColor(WallpaperService.CurrentImage) is not { } c)
        {
            App.Notify("Не удалось определить цвет: обои не найдены или слишком однотонные.", InfoBarSeverity.Warning);
            return;
        }
        if (!Ui.Run(() =>
            {
                ThemeService.SetAccent(c);
                ThemeService.SetTitleBarColor(ColorUtil.Shade(c, -0.12));
            }, $"Акцент и заголовки окон теперь в цвет обоев ({ColorUtil.ToHex(c)}).")) return;

        // Панель и «Пуск» — тёмный оттенок того же цвета, полупрозрачный и размытый.
        var (h, s, _) = ColorUtil.ToHsl(c);
        var deep = ColorUtil.FromHsl(h, Math.Min(s, 0.6), 0.12);
        var changes = new List<WindhawkChange>();
        if (WindhawkService.ModInstalled(WindhawkService.TaskbarMod))
            changes.AddRange(WindhawkService.ColorChanges(WindhawkService.TaskbarMod, Color.FromArgb(0x99, deep.R, deep.G, deep.B), 30));
        if (WindhawkService.ModInstalled(WindhawkService.StartMod))
            changes.AddRange(WindhawkService.ColorChanges(WindhawkService.StartMod, Color.FromArgb(0xB3, deep.R, deep.G, deep.B), 40));
        if (changes.Count == 0) return;

        try
        {
            if (await WindhawkService.ApplyAsync(changes))
                App.Notify($"Всё в цвет обоев ({ColorUtil.ToHex(c)}): акцент, окна, панель задач и «Пуск».");
            else
                App.Notify("Акцент и окна перекрашены, а панель и «Пуск» — нет: нужно разрешение администратора.", InfoBarSeverity.Warning);
        }
        catch (Exception ex)
        {
            App.Notify(ex.Message, InfoBarSeverity.Error);
        }
    }

    /// <summary>Тот самый вид: прозрачная панель задач и полупрозрачный «Пуск». Свой цвет убираем, иначе он перекроет прозрачность.</summary>
    private async void OnTransparentShell(object sender, RoutedEventArgs e)
    {
        var wanted = new Dictionary<string, string>();
        foreach (var (mod, theme) in new[] { (WindhawkService.TaskbarMod, "SimplyTransparent"), (WindhawkService.StartMod, "TranslucentStartMenu") })
        {
            if (!WindhawkService.ModInstalled(mod)) continue;
            wanted[$"{mod}/theme"] = theme;
            foreach (var c in WindhawkService.ColorChanges(mod, null, 0)) wanted[$"{mod}/{c.Name}"] = c.Value;
        }
        if (wanted.Count == 0)
        {
            Go("shell");
            App.Notify("Для этого нужен Windhawk — его можно поставить на этой странице.", InfoBarSeverity.Warning);
            return;
        }

        var changes = WindhawkService.Diff(wanted);
        if (changes.Count == 0 && WindhawkService.EngineRunning)
        {
            App.Notify("Прозрачная панель уже включена.", InfoBarSeverity.Informational);
            return;
        }
        try
        {
            if (await WindhawkService.ApplyAsync(changes)) App.Notify("Панель задач стала прозрачной, «Пуск» — полупрозрачным.");
            else App.Notify("Без разрешения администратора настройки Windhawk не изменить.", InfoBarSeverity.Warning);
        }
        catch (Exception ex)
        {
            App.Notify(ex.Message, InfoBarSeverity.Error);
        }
    }

    // ── Образы файлом ──

    private void OnShareCurrent(object sender, RoutedEventArgs e)
    {
        Snapshot current;
        try { current = SnapshotService.CaptureForShare(); }
        catch (Exception ex) { App.Notify(ex.Message, InfoBarSeverity.Error); return; }
        Share(current);
    }

    private static void Share(Snapshot snapshot)
    {
        var name = string.Concat(snapshot.Name.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = SnapshotService.LookFilter, FileName = name + ".windlook" };
        if (dialog.ShowDialog() != true) return;
        Ui.Run(() => SnapshotService.ExportLook(snapshot, dialog.FileName),
            $"Сохранил «{Path.GetFileName(dialog.FileName)}». Отправьте файл другу: он откроет его в WindCustomizer → «Открыть файл образа».");
    }

    private void OnImport(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = SnapshotService.LookFilter };
        if (dialog.ShowDialog() != true) return;
        if (Ui.Run(() => SnapshotService.ImportLook(dialog.FileName), "Образ добавлен в «Мои образы». Нажмите «Применить», чтобы включить его."))
            Refresh();
    }

    // ── Мои образы и быстрые стили ──

    private UIElement StyleCard(GradientPreset preset)
    {
        var apply = new Wpf.Ui.Controls.Button
        {
            Content = "Применить",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0, 10, 0, 0),
        };
        apply.Click += async (_, _) => await ApplyStyle(preset);

        return new Card
        {
            Width = 236,
            Margin = new Thickness(0, 0, 10, 10),
            Content = new StackPanel
            {
                Children =
                {
                    new Border
                    {
                        Height = 112,
                        CornerRadius = new CornerRadius(6),
                        Background = Ui.ImageFill(GradientWallpapers.Render(preset, 320, 180)),
                    },
                    new TextBlock { Text = preset.Name, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 0) },
                    new TextBlock { Text = preset.Light ? "Светлая тема" : "Тёмная тема", Style = (Style)FindResource("Hint") },
                    apply,
                },
            },
        };
    }

    private async Task ApplyStyle(GradientPreset preset)
    {
        App.Notify($"Применяю стиль «{preset.Name}»…", InfoBarSeverity.Informational);
        await Dispatcher.Yield(DispatcherPriority.Background);
        Ui.Run(() =>
        {
            var wallpaper = GradientWallpapers.Save(preset);
            ThemeService.SystemDark = !preset.Light;
            ThemeService.AppsDark = !preset.Light;
            ThemeService.Transparency = true;
            ThemeService.SetAccent(preset.Accent);
            WallpaperService.Set(wallpaper, 0);
        }, $"Стиль «{preset.Name}» применён.");
    }

    private UIElement PresetRow(Snapshot preset)
    {
        var apply = new Wpf.Ui.Controls.Button { Content = "Применить", Appearance = ControlAppearance.Primary, Margin = new Thickness(0, 0, 8, 0) };
        apply.Click += async (_, _) => await Ui.ApplySnapshotAsync(preset);

        var share = new Wpf.Ui.Controls.Button { Icon = new SymbolIcon(SymbolRegular.Share24), ToolTip = "Сохранить в файл, чтобы поделиться", Margin = new Thickness(0, 0, 8, 0) };
        share.Click += (_, _) => Share(preset);

        var delete = new Wpf.Ui.Controls.Button { Icon = new SymbolIcon(SymbolRegular.Delete24), ToolTip = "Удалить" };
        delete.Click += (_, _) => Ui.Run(() => { SnapshotService.DeletePreset(preset); Refresh(); }, $"Образ «{preset.Name}» удалён.");

        return new CardControl
        {
            Margin = new Thickness(0, 0, 0, 4),
            Icon = new SymbolIcon(SymbolRegular.Color24) { FontSize = 20 },
            Header = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = preset.Name },
                    new TextBlock { Text = $"Сохранён {preset.Created:d MMMM yyyy, HH:mm}", Style = (Style)FindResource("Hint") },
                },
            },
            Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { apply, share, delete } },
        };
    }

    private void OnSavePreset(object sender, RoutedEventArgs e)
    {
        var name = PresetName.Text.Trim();
        if (name.Length == 0) name = $"Образ от {DateTime.Now:d MMMM, HH:mm}";
        if (Ui.Run(() => SnapshotService.SavePreset(name), $"Образ «{name}» сохранён."))
        {
            PresetName.Text = "";
            Refresh();
        }
    }

    private async void OnRestartExplorer(object sender, RoutedEventArgs e)
    {
        App.Notify("Перезапускаю Проводник…", InfoBarSeverity.Informational);
        try
        {
            await ExplorerService.RestartAsync();
            App.Notify("Проводник перезапущен.");
        }
        catch (Exception ex)
        {
            App.Notify(ex.Message, InfoBarSeverity.Error);
        }
    }
}
