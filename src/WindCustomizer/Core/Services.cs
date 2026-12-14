using System.Diagnostics;
using System.Windows.Media;
using Microsoft.Win32;

namespace WindCustomizer.Core;

/// <summary>Тёмная тема, прозрачность, акцентный цвет.</summary>
internal static class ThemeService
{
    public const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    public const string Dwm = @"Software\Microsoft\Windows\DWM";
    public const string Accent = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent";

    public static bool SystemDark
    {
        get => Reg.GetInt(Personalize, "SystemUsesLightTheme", 1) == 0;
        set => Set(Personalize, "SystemUsesLightTheme", value ? 0 : 1);
    }

    public static bool AppsDark
    {
        get => Reg.GetInt(Personalize, "AppsUseLightTheme", 1) == 0;
        set => Set(Personalize, "AppsUseLightTheme", value ? 0 : 1);
    }

    public static bool Transparency
    {
        get => Reg.GetInt(Personalize, "EnableTransparency", 1) == 1;
        set => Set(Personalize, "EnableTransparency", value ? 1 : 0);
    }

    /// <summary>Акцент на «Пуске» и панели задач (Windows разрешает только в тёмном режиме).</summary>
    public static bool AccentOnTaskbar
    {
        get => Reg.GetInt(Personalize, "ColorPrevalence", 0) == 1;
        set => Set(Personalize, "ColorPrevalence", value ? 1 : 0);
    }

    public static bool AccentOnTitleBars
    {
        get => Reg.GetInt(Dwm, "ColorPrevalence", 0) == 1;
        set => Set(Dwm, "ColorPrevalence", value ? 1 : 0);
    }

    /// <summary>Акцент — средний (4-й) оттенок палитры; DWM\AccentColor может быть отдельным цветом заголовков.</summary>
    public static Color GetAccent()
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Accent);
        return key?.GetValue("AccentPalette") is byte[] { Length: >= 16 } p
            ? Color.FromRgb(p[12], p[13], p[14])
            : GetTitleBarColor();
    }

    public static Color GetTitleBarColor() => ColorUtil.FromAbgr(Reg.GetInt(Dwm, "AccentColor", unchecked((int)0xFFD47800)));

    /// <summary>
    /// Свой цвет заголовков и рамок окон, независимо от акцента.
    /// shortcut: при следующей смене акцента заголовки снова станут цвета акцента.
    /// </summary>
    public static void SetTitleBarColor(Color c)
    {
        Reg.SetInt(Dwm, "AccentColor", ColorUtil.ToAbgr(c));
        int argb = unchecked((int)(0xC4000000u | (uint)c.R << 16 | (uint)c.G << 8 | c.B));
        Reg.SetInt(Dwm, "ColorizationColor", argb);
        Reg.SetInt(Dwm, "ColorizationAfterglow", argb);
        AccentOnTitleBars = true; // заодно разошлёт уведомление
    }

    public static void SetAccent(Color c)
    {
        // Палитра из 8 оттенков: [0..2] светлее, [3] сам цвет, [4..6] темнее, [7] запасной.
        double[] deltas = [0.30, 0.20, 0.10, 0, -0.10, -0.20, -0.30, -0.40];
        var palette = new byte[32];
        for (int i = 0; i < 8; i++)
        {
            var shade = ColorUtil.Shade(c, deltas[i]);
            palette[i * 4] = shade.R;
            palette[i * 4 + 1] = shade.G;
            palette[i * 4 + 2] = shade.B;
        }

        Reg.SetInt(@"Control Panel\Desktop", "AutoColorization", 0);
        Reg.SetBinary(Accent, "AccentPalette", palette);
        Reg.SetInt(Accent, "AccentColorMenu", ColorUtil.ToAbgr(ColorUtil.Shade(c, -0.10)));
        Reg.SetInt(Accent, "StartColorMenu", ColorUtil.ToAbgr(ColorUtil.Shade(c, -0.20)));
        Reg.SetInt(Dwm, "AccentColor", ColorUtil.ToAbgr(c));
        int argb = unchecked((int)(0xC4000000u | (uint)c.R << 16 | (uint)c.G << 8 | c.B));
        Reg.SetInt(Dwm, "ColorizationColor", argb);
        Reg.SetInt(Dwm, "ColorizationAfterglow", argb);
        Native.BroadcastSettingChange("ImmersiveColorSet");
    }

    private static void Set(string path, string name, int value)
    {
        Reg.SetInt(path, name, value);
        Native.BroadcastSettingChange("ImmersiveColorSet");
    }
}

/// <summary>Обои рабочего стола.</summary>
internal static class WallpaperService
{
    public const string Desktop = @"Control Panel\Desktop";

    public static readonly (string Name, string Style, string Tile)[] Styles =
    [
        ("Заполнение", "10", "0"),
        ("По размеру", "6", "0"),
        ("Растянуть", "2", "0"),
        ("Замостить", "0", "1"),
        ("По центру", "0", "0"),
        ("Расширение", "22", "0"),
    ];

    public static string Current => Reg.GetString(Desktop, "Wallpaper") ?? "";

    /// <summary>Файл с картинкой обоев: исходный, а если его удалили — копия, которую Windows хранит сама.</summary>
    public static string CurrentImage
    {
        get
        {
            var path = Current;
            return path.Length > 0 && File.Exists(path)
                ? path
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");
        }
    }

    public static int CurrentStyleIndex
    {
        get
        {
            var style = Reg.GetString(Desktop, "WallpaperStyle") ?? "10";
            var tile = Reg.GetString(Desktop, "TileWallpaper") ?? "0";
            var index = Array.FindIndex(Styles, s => s.Style == style && s.Tile == tile);
            return index < 0 ? 0 : index;
        }
    }

    public static void Set(string path, int styleIndex)
    {
        var (_, style, tile) = Styles[styleIndex];
        Reg.SetString(Desktop, "WallpaperStyle", style);
        Reg.SetString(Desktop, "TileWallpaper", tile);
        if (!Native.SystemParametersInfo(Native.SPI_SETDESKWALLPAPER, 0, path, Native.SPIF_UPDATE_AND_SEND))
            throw new InvalidOperationException("Windows не приняла это изображение как обои.");
    }

    public static void SetSolid(Color c)
    {
        Reg.SetString(@"Control Panel\Colors", "Background", $"{c.R} {c.G} {c.B}");
        Native.SetSysColors(1, [1 /* COLOR_DESKTOP */], [c.R | c.G << 8 | c.B << 16]);
        Native.SystemParametersInfo(Native.SPI_SETDESKWALLPAPER, 0, "", Native.SPIF_UPDATE_AND_SEND);
    }

    /// <summary>Повторно применяет то, что записано в реестре (после восстановления пресета).</summary>
    public static void ReapplyFromRegistry()
    {
        var path = Current;
        if (path.Length > 0 && File.Exists(path))
        {
            Native.SystemParametersInfo(Native.SPI_SETDESKWALLPAPER, 0, path, Native.SPIF_UPDATE_AND_SEND);
            return;
        }
        var rgb = (Reg.GetString(@"Control Panel\Colors", "Background") ?? "0 0 0").Split(' ');
        if (rgb.Length == 3 && byte.TryParse(rgb[0], out var r) && byte.TryParse(rgb[1], out var g) && byte.TryParse(rgb[2], out var b))
            SetSolid(Color.FromRgb(r, g, b));
    }
}

/// <summary>Панель задач.</summary>
internal static class TaskbarService
{
    public const string Advanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    public const string Search = @"Software\Microsoft\Windows\CurrentVersion\Search";

    public static bool Centered
    {
        get => Reg.GetInt(Advanced, "TaskbarAl", 1) == 1;
        set => Set(Advanced, "TaskbarAl", value ? 1 : 0);
    }

    public static bool TaskView
    {
        get => Reg.GetInt(Advanced, "ShowTaskViewButton", 1) == 1;
        set => Set(Advanced, "ShowTaskViewButton", value ? 1 : 0);
    }

    /// <summary>В новых сборках Windows запрещает менять это значение сторонним программам.</summary>
    public static bool Widgets
    {
        get => Reg.GetInt(Advanced, "TaskbarDa", 1) == 1;
        set => Set(Advanced, "TaskbarDa", value ? 1 : 0);
    }

    /// <summary>0 — скрыть, 1 — значок, 2 — поле поиска, 3 — кнопка с надписью.</summary>
    public static int SearchMode
    {
        get => Math.Clamp(Reg.GetInt(Search, "SearchboxTaskbarMode", 1), 0, 3);
        set => Set(Search, "SearchboxTaskbarMode", value);
    }

    public static bool AutoHide
    {
        get => Native.GetTaskbarAutoHide();
        set => Native.SetTaskbarAutoHide(value);
    }

    private static void Set(string path, string name, int value)
    {
        Reg.SetInt(path, name, value);
        Native.BroadcastSettingChange("TraySettings");
    }
}

/// <summary>Проводник и контекстное меню.</summary>
internal static class ExplorerService
{
    private const string ClassicMenuKey = @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}";

    public static bool ShowExtensions
    {
        get => Reg.GetInt(TaskbarService.Advanced, "HideFileExt", 1) == 0;
        set => Set("HideFileExt", value ? 0 : 1);
    }

    public static bool ShowHidden
    {
        get => Reg.GetInt(TaskbarService.Advanced, "Hidden", 2) == 1;
        set => Set("Hidden", value ? 1 : 2);
    }

    public static bool OpenThisPc
    {
        get => Reg.GetInt(TaskbarService.Advanced, "LaunchTo", 2) == 1;
        set => Set("LaunchTo", value ? 1 : 2);
    }

    /// <summary>Полное контекстное меню, как в Windows 10. Нужен перезапуск Проводника.</summary>
    public static bool ClassicMenu
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(ClassicMenuKey + @"\InprocServer32");
            return key != null;
        }
        set
        {
            if (value)
            {
                using var key = Registry.CurrentUser.CreateSubKey(ClassicMenuKey + @"\InprocServer32");
                key.SetValue("", "");
            }
            else
            {
                Registry.CurrentUser.DeleteSubKeyTree(ClassicMenuKey, false);
            }
        }
    }

    public static async Task RestartAsync()
    {
        foreach (var p in Process.GetProcessesByName("explorer"))
        {
            try { p.Kill(); } catch { /* уже закрыт */ }
        }
        await Task.Delay(2000);
        // Обычно Windows сама поднимает Проводник; если нет — запускаем.
        if (Process.GetProcessesByName("explorer").Length == 0)
            Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true });
    }

    private static void Set(string name, int value)
    {
        Reg.SetInt(TaskbarService.Advanced, name, value);
        Native.RefreshShell();
    }
}

internal sealed record CursorScheme(string Id, string Display);

/// <summary>Указатели мыши.</summary>
internal static class CursorService
{
    public const string Cursors = @"Control Panel\Cursors";
    private const string SchemesKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Control Panel\Cursors\Schemes";

    /// <summary>Порядок совпадает с порядком путей в строке схемы.</summary>
    public static readonly string[] Names =
    [
        "Arrow", "Help", "AppStarting", "Wait", "Crosshair", "IBeam", "NWPen", "No", "SizeNS",
        "SizeWE", "SizeNWSE", "SizeNESW", "SizeAll", "UpArrow", "Hand", "Pin", "Person",
    ];

    public static string CurrentScheme => Reg.GetString(Cursors, "") ?? "";

    public static List<CursorScheme> GetSchemes()
    {
        using var key = Registry.LocalMachine.OpenSubKey(SchemesKey);
        if (key == null) return [];
        return key.GetValueNames()
            .Where(n => n.Length > 0)
            .Select(n => new CursorScheme(n, Native.ResolveIndirect(n)))
            .OrderBy(s => s.Display)
            .ToList();
    }

    public static void Apply(string schemeId)
    {
        using var schemes = Registry.LocalMachine.OpenSubKey(SchemesKey);
        var value = schemes?.GetValue(schemeId, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string
                    ?? throw new InvalidOperationException("Схема не найдена.");
        var paths = value.Split(',');
        using var key = Registry.CurrentUser.CreateSubKey(Cursors);
        for (int i = 0; i < Names.Length; i++)
            key.SetValue(Names[i], i < paths.Length ? paths[i] : "", RegistryValueKind.ExpandString);
        key.SetValue("", schemeId);
        key.SetValue("Scheme Source", 2, RegistryValueKind.DWord);
        Reload();
    }

    /// <summary>Пустые пути = стандартные указатели Windows.</summary>
    public static void ResetToDefault()
    {
        using var key = Registry.CurrentUser.CreateSubKey(Cursors);
        foreach (var name in Names) key.SetValue(name, "", RegistryValueKind.ExpandString);
        key.SetValue("", "");
        key.SetValue("Scheme Source", 0, RegistryValueKind.DWord);
        Reload();
    }

    public static int Size
    {
        get => Reg.GetInt(Cursors, "CursorBaseSize", 32);
        set { Reg.SetInt(Cursors, "CursorBaseSize", value); Reload(); }
    }

    public static void Reload() =>
        Native.SystemParametersInfo(Native.SPI_SETCURSORS, 0, null, Native.SPIF_UPDATE_AND_SEND);
}

/// <summary>Автозапуск при входе в Windows: приложение без окна возвращает сохранённый вид и закрывается.</summary>
internal static class AutostartService
{
    public const string Arg = "--autostart";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "WindCustomizer";

    public static bool Enabled
    {
        get => Reg.GetString(RunKey, Name) != null;
        set
        {
            if (value)
            {
                Reg.SetString(RunKey, Name, $"\"{Environment.ProcessPath}\" {Arg}");
                return;
            }
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            key?.DeleteValue(Name, throwOnMissingValue: false);
        }
    }

    /// <summary>Метка «выключил сам» — после неё автозапуск по умолчанию больше не включаем.</summary>
    private static string OffMarker => Path.Combine(SnapshotService.DataDir, "autostart-off");

    /// <summary>По умолчанию автозапуск включён. Заодно переписывает путь, если exe переместили.</summary>
    public static void EnsureDefault()
    {
        if (!File.Exists(OffMarker)) Enabled = true;
    }

    /// <summary>Переключатель на главной: выбор пользователя запоминаем.</summary>
    public static void SetByUser(bool on)
    {
        Enabled = on;
        if (on)
        {
            File.Delete(OffMarker);
            return;
        }
        Directory.CreateDirectory(SnapshotService.DataDir);
        File.WriteAllText(OffMarker, "");
    }
}
