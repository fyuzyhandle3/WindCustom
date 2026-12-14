using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace WindCustomizer.Core;

public sealed record RegValue(string Path, string Name, string Kind, string? Data);

/// <summary>Снимок всех настроек, которые меняет приложение. Это и пресет, и резервная копия.</summary>
public sealed class Snapshot
{
    public string Name { get; set; } = "";
    public DateTime Created { get; set; }
    public List<RegValue> Values { get; set; } = [];
    public bool ClassicMenu { get; set; }
    public bool TaskbarAutoHide { get; set; }

    /// <summary>Копия картинки обоев: исходный файл могут удалить или переместить.</summary>
    public string? WallpaperBackup { get; set; }

    /// <summary>Темы модов Windhawk ("мод/параметр" → значение). null — Windhawk не установлен.</summary>
    public Dictionary<string, string>? Windhawk { get; set; }

    [JsonIgnore] public string FilePath { get; set; } = "";
}

internal static class SnapshotService
{
    private const string Missing = "Missing";

    private static readonly (string Path, string[] Names)[] Tracked =
    [
        (ThemeService.Personalize, ["AppsUseLightTheme", "SystemUsesLightTheme", "EnableTransparency", "ColorPrevalence"]),
        (ThemeService.Dwm, ["ColorPrevalence", "AccentColor", "ColorizationColor", "ColorizationAfterglow"]),
        (ThemeService.Accent, ["AccentColorMenu", "StartColorMenu", "AccentPalette"]),
        (WallpaperService.Desktop, ["Wallpaper", "WallpaperStyle", "TileWallpaper", "AutoColorization"]),
        (@"Control Panel\Colors", ["Background"]),
        (TaskbarService.Advanced, ["TaskbarAl", "ShowTaskViewButton", "TaskbarDa", "HideFileExt", "Hidden", "LaunchTo"]),
        (TaskbarService.Search, ["SearchboxTaskbarMode"]),
        (CursorService.Cursors, ["", "Scheme Source", "CursorBaseSize", .. CursorService.Names]),
    ];

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string DataDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WindCustomizer");

    private static string PresetsDir => Path.Combine(DataDir, "presets");
    private static string OriginalPath => Path.Combine(DataDir, "original.json");

    /// <param name="wallpaperCopy">Куда сохранить копию текущих обоев (без расширения).</param>
    public static Snapshot Capture(string name, string wallpaperCopy)
    {
        var snapshot = new Snapshot
        {
            Name = name,
            Created = DateTime.Now,
            ClassicMenu = ExplorerService.ClassicMenu,
            TaskbarAutoHide = TaskbarService.AutoHide,
            WallpaperBackup = BackupWallpaper(wallpaperCopy),
            Windhawk = WindhawkService.Capture(),
        };
        foreach (var (path, names) in Tracked)
        {
            using var key = Registry.CurrentUser.OpenSubKey(path);
            foreach (var name2 in names) snapshot.Values.Add(Read(key, path, name2));
        }
        return snapshot;
    }

    /// <summary>
    /// Копирует текущие обои. Если файла по пути из реестра уже нет — берём кэш, который Windows хранит сама.
    /// </summary>
    private static string? BackupWallpaper(string targetWithoutExtension)
    {
        try
        {
            var source = WallpaperService.CurrentImage;
            if (!File.Exists(source)) return null;

            var ext = Path.GetExtension(source);
            var target = targetWithoutExtension + (ext.Length > 0 ? ext : ".jpg");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, overwrite: true);
            return target;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Записывает снимок обратно. Возвращает число значений, которые Windows не дала изменить
    /// (или -1, если пользователь отказал в правах администратора для Windhawk).
    /// </summary>
    public static async Task<int> ApplyAsync(Snapshot snapshot)
    {
        int failed = 0;
        foreach (var v in snapshot.Values)
        {
            try
            {
                using (var current = Registry.CurrentUser.OpenSubKey(v.Path))
                    if (Read(current, v.Path, v.Name) == v) continue;

                if (v.Kind == Missing)
                {
                    using var key = Registry.CurrentUser.OpenSubKey(v.Path, writable: true);
                    key?.DeleteValue(v.Name, throwOnMissingValue: false);
                }
                else
                {
                    var kind = Enum.Parse<RegistryValueKind>(v.Kind);
                    object value = kind switch
                    {
                        RegistryValueKind.DWord => int.Parse(v.Data!),
                        RegistryValueKind.QWord => long.Parse(v.Data!),
                        RegistryValueKind.Binary => Convert.FromBase64String(v.Data!),
                        RegistryValueKind.MultiString => v.Data!.Split('\n'),
                        _ => v.Data ?? "",
                    };
                    using var key = Registry.CurrentUser.CreateSubKey(v.Path);
                    key.SetValue(v.Name, value, kind);
                }
            }
            catch
            {
                failed++;
            }
        }

        try { if (ExplorerService.ClassicMenu != snapshot.ClassicMenu) ExplorerService.ClassicMenu = snapshot.ClassicMenu; }
        catch { failed++; }
        try { if (TaskbarService.AutoHide != snapshot.TaskbarAutoHide) TaskbarService.AutoHide = snapshot.TaskbarAutoHide; }
        catch { failed++; }

        // Файла обоев больше нет — ставим сохранённую копию.
        var wallpaper = WallpaperService.Current;
        if (wallpaper.Length > 0 && !File.Exists(wallpaper) && snapshot.WallpaperBackup is { } backup && File.Exists(backup))
            Reg.SetString(WallpaperService.Desktop, "Wallpaper", backup);

        WallpaperService.ReapplyFromRegistry();
        CursorService.Reload();
        Native.BroadcastSettingChange("ImmersiveColorSet");
        Native.BroadcastSettingChange("TraySettings");
        Native.BroadcastSettingChange("WindowsThemeElement");
        Native.RefreshShell();

        if (snapshot.Windhawk != null)
        {
            var changes = WindhawkService.Diff(snapshot.Windhawk);
            try
            {
                if (!await WindhawkService.ApplyAsync(changes)) return -1;
            }
            catch
            {
                failed += changes.Count;
            }
        }
        return failed;
    }

    /// <summary>Один раз, при первом запуске: запоминаем, как было до нас.</summary>
    public static void EnsureOriginal()
    {
        Directory.CreateDirectory(DataDir);
        var backupBase = Path.Combine(DataDir, "original-wallpaper");
        if (!File.Exists(OriginalPath))
        {
            File.WriteAllText(OriginalPath, JsonSerializer.Serialize(Capture("Исходные настройки Windows", backupBase), Json));
            return;
        }

        // Копия от старой версии приложения: дописываем то, чего в ней ещё не было, пока это не изменили.
        var original = LoadOriginal();
        if (original == null) return;
        bool changed = false;
        if (original.Windhawk == null && WindhawkService.Capture() is { } wh) { original.Windhawk = wh; changed = true; }
        if (original.WallpaperBackup == null && BackupWallpaper(backupBase) is { } wp) { original.WallpaperBackup = wp; changed = true; }
        if (changed) File.WriteAllText(OriginalPath, JsonSerializer.Serialize(original, Json));
    }

    /// <summary>Приложение ещё ни разу не запускалось на этом компьютере (по-настоящему, не из песочницы).</summary>
    public static bool IsFirstRun => !File.Exists(OriginalPath);

    private static string LastLookPath => Path.Combine(DataDir, "last.json");

    /// <summary>Вид Windows на момент закрытия приложения — его вернёт автозапуск после перезагрузки.</summary>
    public static void SaveLastLook() =>
        File.WriteAllText(LastLookPath, JsonSerializer.Serialize(Capture("Последний вид", Path.Combine(DataDir, "last-wallpaper")), Json));

    public static Snapshot? LoadLastLook() =>
        File.Exists(LastLookPath) ? JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(LastLookPath)) : null;

    public static Snapshot? LoadOriginal() =>
        File.Exists(OriginalPath) ? JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(OriginalPath)) : null;

    public static List<Snapshot> LoadPresets()
    {
        if (!Directory.Exists(PresetsDir)) return [];
        var list = new List<Snapshot>();
        foreach (var file in Directory.GetFiles(PresetsDir, "*.json"))
        {
            try
            {
                var s = JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(file));
                if (s == null) continue;
                s.FilePath = file;
                list.Add(s);
            }
            catch { /* битый файл — пропускаем */ }
        }
        return list.OrderByDescending(s => s.Created).ToList();
    }

    public static void SavePreset(string name)
    {
        Directory.CreateDirectory(PresetsDir);
        var id = $"{DateTime.Now:yyyyMMdd-HHmmss-fff}";
        var snapshot = Capture(name, Path.Combine(PresetsDir, id + "-wallpaper"));
        File.WriteAllText(Path.Combine(PresetsDir, id + ".json"), JsonSerializer.Serialize(snapshot, Json));
    }

    // ── Образ одним файлом (.windlook): zip с look.json и картинкой обоев ──

    public const string LookFilter = "Образ Windows (*.windlook)|*.windlook";
    private const string LookJson = "look.json";
    private static readonly string[] ImageExtensions = [".jpg", ".jpeg", ".png", ".bmp"];

    /// <summary>Текущий вид Windows — во временную папку, чтобы сразу отдать файлом.</summary>
    public static Snapshot CaptureForShare() =>
        Capture("Мой вид Windows", Path.Combine(Path.GetTempPath(), "WindCustomizer", "share-wallpaper"));

    public static void ExportLook(Snapshot snapshot, string path)
    {
        // Путь к обоям выдаёт имя пользователя и папки — в файл не кладём, картинку кладём отдельно.
        var data = JsonSerializer.Deserialize<Snapshot>(JsonSerializer.Serialize(snapshot))!;
        data.WallpaperBackup = null;
        data.Values.RemoveAll(IsWallpaperPath);

        File.Delete(path);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        using (var stream = zip.CreateEntry(LookJson).Open())
            JsonSerializer.Serialize(stream, data, Json);
        if (snapshot.WallpaperBackup is { } wp && File.Exists(wp) && ImageExtensions.Contains(Path.GetExtension(wp).ToLowerInvariant()))
            zip.CreateEntryFromFile(wp, "wallpaper" + Path.GetExtension(wp).ToLowerInvariant());
    }

    /// <summary>Открывает чужой файл образа и сохраняет его как пресет (применяет пользователь сам).</summary>
    public static Snapshot ImportLook(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        var entry = zip.GetEntry(LookJson);
        if (entry == null || entry.Length > 1 << 20) throw new InvalidDataException("Это не файл образа WindCustomizer.");
        Snapshot raw;
        using (var stream = entry.Open())
            raw = JsonSerializer.Deserialize<Snapshot>(stream) ?? throw new InvalidDataException("Файл образа пустой.");

        var snapshot = Sanitize(raw);
        Directory.CreateDirectory(PresetsDir);
        var id = $"{DateTime.Now:yyyyMMdd-HHmmss-fff}";

        var image = zip.Entries.FirstOrDefault(e =>
            e.FullName.StartsWith("wallpaper.", StringComparison.Ordinal) && ImageExtensions.Contains(Path.GetExtension(e.FullName).ToLowerInvariant()));
        if (image != null)
        {
            var target = Path.Combine(PresetsDir, id + "-wallpaper" + Path.GetExtension(image.FullName).ToLowerInvariant());
            CopyLimited(image, target, 64L << 20);
            snapshot.WallpaperBackup = target;
            snapshot.Values.Add(new RegValue(WallpaperService.Desktop, "Wallpaper", nameof(RegistryValueKind.String), target));
        }

        snapshot.FilePath = Path.Combine(PresetsDir, id + ".json");
        File.WriteAllText(snapshot.FilePath, JsonSerializer.Serialize(snapshot, Json));
        return snapshot;
    }

    /// <summary>Из чужого файла берём только то, что приложение умеет менять само: никаких других ключей реестра и сетевых путей.</summary>
    internal static Snapshot Sanitize(Snapshot raw)
    {
        var allowed = Tracked.SelectMany(t => t.Names.Select(n => (t.Path, n))).ToHashSet();
        var kinds = new[] { Missing, nameof(RegistryValueKind.DWord), nameof(RegistryValueKind.String), nameof(RegistryValueKind.ExpandString), nameof(RegistryValueKind.Binary) };
        var name = (raw.Name ?? "").Trim();
        return new Snapshot
        {
            Name = name.Length == 0 ? "Образ из файла" : name[..Math.Min(name.Length, 80)],
            Created = DateTime.Now,
            ClassicMenu = raw.ClassicMenu,
            TaskbarAutoHide = raw.TaskbarAutoHide,
            Values = (raw.Values ?? [])
                .Where(v => v != null && allowed.Contains((v.Path, v.Name)) && !IsWallpaperPath(v) && kinds.Contains(v.Kind))
                .Where(v => v.Data is not { } d || (d.Length <= 4096 && !d.StartsWith(@"\\") && !d.Contains("://")))
                .DistinctBy(v => (v.Path, v.Name))
                .ToList(),
            Windhawk = raw.Windhawk?
                .Where(kv => WindhawkService.IsSafeImportedValue(kv.Key, kv.Value ?? ""))
                .ToDictionary(kv => kv.Key, kv => kv.Value ?? ""),
        };
    }

    private static bool IsWallpaperPath(RegValue v) => v.Path == WallpaperService.Desktop && v.Name == "Wallpaper";

    private static void CopyLimited(ZipArchiveEntry entry, string target, long limit)
    {
        using var input = entry.Open();
        using var output = File.Create(target);
        var buffer = new byte[81920];
        long total = 0;
        for (int n; (n = input.Read(buffer)) > 0;)
        {
            if ((total += n) > limit) { output.Close(); File.Delete(target); throw new InvalidDataException("Картинка обоев в файле слишком большая."); }
            output.Write(buffer, 0, n);
        }
    }

    public static void DeletePreset(Snapshot s)
    {
        File.Delete(s.FilePath);
        if (s.WallpaperBackup != null && s.WallpaperBackup.StartsWith(PresetsDir, StringComparison.OrdinalIgnoreCase))
            File.Delete(s.WallpaperBackup);
    }

    private static RegValue Read(RegistryKey? key, string path, string name)
    {
        if (key == null || !key.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase))
            return new RegValue(path, name, Missing, null);

        var kind = key.GetValueKind(name);
        var raw = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        string? data = kind switch
        {
            RegistryValueKind.DWord => ((int)raw!).ToString(),
            RegistryValueKind.QWord => ((long)raw!).ToString(),
            RegistryValueKind.Binary => Convert.ToBase64String((byte[])raw!),
            RegistryValueKind.MultiString => string.Join('\n', (string[])raw!),
            _ => raw?.ToString(),
        };
        return new RegValue(path, name, kind.ToString(), data);
    }
}
