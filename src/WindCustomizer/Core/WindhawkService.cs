using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media;
using Microsoft.Win32;

namespace WindCustomizer.Core;

internal sealed record ThemeOption(string Id, string Name);

internal sealed record ModInfo(string Id, string Name, string Description, bool Enabled);

/// <summary>Одно изменение настройки мода. Name == "Disabled" — включение/выключение мода, иначе — параметр в Settings.</summary>
public sealed record WindhawkChange(string Mod, string Name, string Value);

/// <summary>
/// Глубокая настройка панели задач и «Пуска» через моды Windhawk.
/// Windhawk хранит настройки в HKLM и сам перечитывает их, когда меняется SettingsChangeTime.
/// Запись в HKLM требует прав администратора, поэтому пишем через короткий запуск себя же с UAC.
/// </summary>
internal static class WindhawkService
{
    public const string TaskbarMod = "windows-11-taskbar-styler";
    public const string StartMod = "windows-11-start-menu-styler";
    public const string ElevatedArg = "--windhawk-apply";

    private const string Root = @"SOFTWARE\Windhawk";
    private const string ModsKey = @"SOFTWARE\Windhawk\Engine\Mods";

    public static bool Installed
    {
        get
        {
            using var key = Registry.LocalMachine.OpenSubKey(ModsKey);
            return key != null;
        }
    }

    /// <summary>Служба-движок Windhawk (обычная установка). У портативной версии службы нет.</summary>
    private const string EngineService = "Windhawk";

    /// <summary>Моды работают, только пока работает движок. Портативный Windhawk (без службы) считаем работающим.</summary>
    public static bool EngineRunning => Native.ServiceRunning(EngineService) != false;

    public static bool ModInstalled(string mod)
    {
        using var key = Registry.LocalMachine.OpenSubKey($@"{ModsKey}\{mod}");
        return key != null;
    }

    public static bool ModEnabled(string mod)
    {
        using var key = Registry.LocalMachine.OpenSubKey($@"{ModsKey}\{mod}");
        return key?.GetValue("Disabled") is not int d || d == 0;
    }

    public static string GetSetting(string mod, string name)
    {
        using var key = Registry.LocalMachine.OpenSubKey($@"{ModsKey}\{mod}\Settings");
        return key?.GetValue(name)?.ToString() ?? "";
    }

    /// <summary>Текущее состояние всего, что мы умеем менять, — для резервной копии и пресетов.</summary>
    public static Dictionary<string, string>? Capture()
    {
        if (!Installed) return null;
        var state = new Dictionary<string, string>();
        foreach (var mod in new[] { TaskbarMod, StartMod })
        {
            if (!ModInstalled(mod)) continue;
            state[$"{mod}/theme"] = GetSetting(mod, "theme");
            foreach (var change in ColorChanges(mod, null, 0)) state[$"{mod}/{change.Name}"] = GetSetting(mod, change.Name);
        }
        foreach (var mod in GetMods()) state[$"{mod.Id}/Disabled"] = mod.Enabled ? "0" : "1";
        return state;
    }

    /// <summary>Что перекрашиваем: фон панели задач и фон «Пуска» (плюс убираем его штатную подложку).</summary>
    private static readonly Dictionary<string, (string Target, string Style)[]> ColorTargets = new()
    {
        [TaskbarMod] = [("Taskbar.TaskbarFrame > Grid#RootGrid > Taskbar.TaskbarBackground > Grid > Rectangle#BackgroundFill", "Fill:={0}")],
        [StartMod] = [("Border#AcrylicBorder", "Background:={0}"), ("Border#AcrylicOverlay", "Visibility=Collapsed")],
    };

    private static readonly Regex ColorStyle = new("^(Fill|Background):=<WindhawkBlur BlurAmount=\"(\\d{1,3})\" TintColor=\"#([0-9A-F]{8})\"/>$");

    /// <summary>
    /// Свой цвет поверх любой темы: размытие + оттенок с прозрачностью. null — убрать свой цвет.
    /// shortcut: занимаем первые записи «Control styles» мода — стили, добавленные туда вручную в Windhawk, перезапишутся.
    /// </summary>
    public static List<WindhawkChange> ColorChanges(string mod, Color? color, int blur)
    {
        var brush = color is { } c ? $"<WindhawkBlur BlurAmount=\"{blur}\" TintColor=\"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}\"/>" : null;
        var targets = ColorTargets[mod];
        var changes = new List<WindhawkChange>();
        for (int i = 0; i < targets.Length; i++)
        {
            changes.Add(new(mod, $"controlStyles[{i}].target", brush == null ? "" : targets[i].Target));
            changes.Add(new(mod, $"controlStyles[{i}].styles[0]", brush == null ? "" : string.Format(targets[i].Style, brush)));
        }
        return changes;
    }

    public static (Color Color, int Blur)? GetColor(string mod)
    {
        var m = ColorStyle.Match(GetSetting(mod, "controlStyles[0].styles[0]"));
        if (!m.Success) return null;
        var argb = Convert.ToUInt32(m.Groups[3].Value, 16);
        return (Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb), int.Parse(m.Groups[2].Value));
    }

    /// <summary>
    /// Значение из чужого файла образа: пропускаем только то, что умеет записать само приложение —
    /// тему из списка мода, свой цвет в нашем формате или вкл/выкл мода.
    /// </summary>
    public static bool IsSafeImportedValue(string key, string value)
    {
        var parts = key.Split('/', 2);
        if (parts.Length != 2) return false;
        var (mod, name) = (parts[0], parts[1]);
        if (name == "Disabled") return value is "0" or "1";
        if (name == "theme") return value.Length == 0 || GetThemes(mod).Any(t => t.Id == value);
        if (!ColorTargets.TryGetValue(mod, out var targets)) return false;
        for (int i = 0; i < targets.Length; i++)
        {
            if (name == $"controlStyles[{i}].target") return value.Length == 0 || value == targets[i].Target;
            if (name == $"controlStyles[{i}].styles[0]")
                return value.Length == 0 || (i == 0 ? ColorStyle.IsMatch(value) : value == targets[i].Style);
        }
        return false;
    }

    /// <summary>Установленные моды; название и описание берём из шапки исходника мода.</summary>
    public static List<ModInfo> GetMods()
    {
        using var key = Registry.LocalMachine.OpenSubKey(ModsKey);
        return (key?.GetSubKeyNames() ?? [])
            .Select(id =>
            {
                string name = id, description = "";
                try
                {
                    foreach (var line in File.ReadLines(SourcePath(id)).Take(40))
                    {
                        if (line.StartsWith("// @name ")) name = line[9..].Trim();
                        else if (line.StartsWith("// @description ")) description = line[16..].Trim();
                    }
                }
                catch { /* нет исходника — покажем id */ }
                return new ModInfo(id, name, description, ModEnabled(id));
            })
            .OrderBy(m => m.Name)
            .ToList();
    }

    private static string SourcePath(string mod) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Windhawk", "ModsSource", mod + ".wh.cpp");

    public static List<WindhawkChange> Diff(Dictionary<string, string> wanted)
    {
        var current = Capture() ?? [];
        var changes = new List<WindhawkChange>();
        foreach (var (key, value) in wanted)
        {
            var parts = key.Split('/', 2);
            if (parts.Length == 2 && current.TryGetValue(key, out var now) && now != value)
                changes.Add(new WindhawkChange(parts[0], parts[1], value));
        }
        return changes;
    }

    /// <summary>Темы читаем прямо из исходника мода — список всегда совпадает с установленной версией.</summary>
    public static List<ThemeOption> GetThemes(string mod)
    {
        var themes = new List<ThemeOption>();
        try
        {
            var lines = File.ReadAllLines(SourcePath(mod));
            int i = Array.FindIndex(lines, l => l.StartsWith("- theme:"));
            if (i < 0) return themes;
            while (++i < lines.Length && lines[i].Trim() != "$options:")
                if (lines[i].StartsWith("- ")) return themes;

            for (i++; i < lines.Length && !lines[i].StartsWith("- ") && !lines[i].StartsWith("*/"); i++)
            {
                var line = lines[i].TrimStart();
                if (!line.StartsWith("- ")) continue;
                int sep = line.IndexOf(": ", StringComparison.Ordinal);
                if (sep < 0) continue;
                var id = line[2..sep].Trim().Trim('"');
                var name = line[(sep + 2)..].Trim();
                if (name == ">-" && i + 1 < lines.Length) name = lines[++i].Trim();
                themes.Add(new ThemeOption(id, id.Length == 0 ? "Без темы (обычный вид Windows)" : name));
            }
        }
        catch
        {
            // Нет исходника — покажем хотя бы текущую тему.
        }
        return themes;
    }

    public static string? FindWindhawkShortcut()
    {
        foreach (var root in new[] { Environment.SpecialFolder.CommonStartMenu, Environment.SpecialFolder.StartMenu })
        {
            var lnk = Path.Combine(Environment.GetFolderPath(root), "Programs", "Windhawk.lnk");
            if (File.Exists(lnk)) return lnk;
        }
        return null;
    }

    private static bool IsAdmin => new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    /// <summary>
    /// Применяет изменения. Без прав администратора запускает себя же через UAC.
    /// Возвращает false, если пользователь отказал в UAC.
    /// </summary>
    public static async Task<bool> ApplyAsync(IReadOnlyCollection<WindhawkChange> changes)
    {
        if (changes.Count == 0 && EngineRunning) return true;
        if (IsAdmin)
        {
            Write(changes);
            RestartSleepingTargets(changes);
            return true;
        }

        var payload = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(changes)));
        var start = new ProcessStartInfo(Environment.ProcessPath!, $"{ElevatedArg} {payload}")
        {
            UseShellExecute = true,
            Verb = "runas",
        };
        try
        {
            using var process = Process.Start(start)!;
            await process.WaitForExitAsync();
            if (process.ExitCode != 0) throw new InvalidOperationException("Не удалось записать настройки Windhawk.");
            RestartSleepingTargets(changes);
            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) // пользователь нажал «Нет» в UAC
        {
            return false;
        }
    }

    /// <summary>
    /// «Пуск» и поиск спят, пока закрыты, и не замечают новых настроек мода. Перезапускаем их — Windows поднимет их сама
    /// (так же поступает и сам мод «Пуска»). Проводник не трогаем: моды панели задач перечитывают настройки на лету.
    /// </summary>
    private static void RestartSleepingTargets(IEnumerable<WindhawkChange> changes)
    {
        foreach (var mod in changes.Select(c => c.Mod).Distinct())
        {
            using var key = Registry.LocalMachine.OpenSubKey($@"{ModsKey}\{mod}");
            var include = key?.GetValue("Include") as string ?? "";
            foreach (var exe in include.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (exe.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase) || exe.Contains('*')) continue;
                foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
                {
                    try { p.Kill(); } catch { /* уже закрыт или нет доступа */ }
                }
            }
        }
    }

    /// <summary>Вызывается в процессе с правами администратора.</summary>
    public static int RunElevated(string payload)
    {
        try
        {
            var changes = JsonSerializer.Deserialize<List<WindhawkChange>>(Encoding.UTF8.GetString(Convert.FromBase64String(payload)));
            Write(changes ?? []);
            return 0;
        }
        catch
        {
            return 1;
        }
    }

    private static void Write(IEnumerable<WindhawkChange> changes)
    {
        foreach (var group in changes.GroupBy(c => c.Mod))
        {
            using var modKey = Registry.LocalMachine.OpenSubKey($@"{ModsKey}\{group.Key}", writable: true)
                               ?? throw new InvalidOperationException($"Мод {group.Key} не установлен в Windhawk.");
            foreach (var change in group)
            {
                if (change.Name == "Disabled")
                {
                    modKey.SetValue("Disabled", int.Parse(change.Value), RegistryValueKind.DWord);
                }
                else
                {
                    using var settings = modKey.CreateSubKey("Settings");
                    settings.SetValue(change.Name, change.Value, RegistryValueKind.String);
                }
            }
            // По этой метке Windhawk понимает, что настройки поменялись, и перезагружает мод.
            modKey.SetValue("SettingsChangeTime", (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds(), RegistryValueKind.DWord);
        }

        // Без работающей службы моды выгружены отовсюду — настройки некому применить.
        if (Native.ServiceRunning(EngineService) == false)
            Native.StartServiceAndWait(EngineService, TimeSpan.FromSeconds(15));
    }
}
