#if DEBUG
using WindCustomizer.Core;

namespace WindCustomizer;

/// <summary>
/// Только для разработки: WindCustomizer.exe --selftest проверяет фильтр чужих файлов образа.
/// Код выхода — число провалов, подробности в %TEMP%\windcustomizer-selftest.txt.
/// </summary>
internal static class SelfTest
{
    public static int Run()
    {
        const string tb = WindhawkService.TaskbarMod, sm = WindhawkService.StartMod;
        var evil = new Snapshot
        {
            Name = new string('x', 200),
            Values =
            [
                new(ThemeService.Accent, "AccentColorMenu", "DWord", "123"),
                new(@"Software\Microsoft\Windows\CurrentVersion\Run", "x", "String", "calc.exe"),
                new(CursorService.Cursors, "Arrow", "ExpandString", @"\\evil\share\a.cur"),
                new(CursorService.Cursors, "Hand", "ExpandString", "https://evil/a.cur"),
                new(WallpaperService.Desktop, "Wallpaper", "String", @"C:\x.jpg"),
                new(ThemeService.Accent, "AccentPalette", "Binary", "AAAA"),
                new(ThemeService.Accent, "AccentPalette", "Binary", "BBBB"),
                new(ThemeService.Accent, "StartColorMenu", "MultiString", "1"),
            ],
            Windhawk = new()
            {
                [$"{tb}/controlStyles[0].target"] = "Taskbar.TaskbarFrame > Grid#RootGrid > Taskbar.TaskbarBackground > Grid > Rectangle#BackgroundFill",
                [$"{tb}/controlStyles[0].styles[0]"] = "Fill:=<WindhawkBlur BlurAmount=\"30\" TintColor=\"#99112233\"/>",
                [$"{sm}/controlStyles[0].styles[0]"] = "Background:=<WindhawkBlur BlurAmount=\"30\" TintColor=\"#99112233\"/><Evil/>",
                [$"{tb}/controlStyles[1].target"] = "Something",
                [$"{tb}/controlStyles[0].styles[1]"] = "Visibility=Collapsed",
                [$"{sm}/controlStyles[1].styles[0]"] = "Visibility=Collapsed",
                [$"{sm}/theme"] = "",
                [$"{sm}/theme2"] = "",
                [$"{tb}/theme"] = "NoSuchTheme",
                ["some-mod/Disabled"] = "1",
                ["some-mod/Disabled2"] = "1",
                ["some-mod/Disabled3"] = null!,
            },
        };

        var s = SnapshotService.Sanitize(evil);
        var failures = new List<string>();
        void Check(bool ok, string what) { if (!ok) failures.Add(what); }

        Check(s.Name.Length == 80, "имя обрезано до 80 символов");
        Check(s.Values.Select(v => v.Name).SequenceEqual(["AccentColorMenu", "AccentPalette"]),
            "остались только разрешённые значения: " + string.Join(", ", s.Values.Select(v => v.Name)));
        Check(s.Values.Single(v => v.Name == "AccentPalette").Data == "AAAA", "из дублей взят первый");
        Check(s.Windhawk!.Keys.Order().SequenceEqual(new[]
            {
                $"{tb}/controlStyles[0].target", $"{tb}/controlStyles[0].styles[0]",
                $"{sm}/controlStyles[1].styles[0]", $"{sm}/theme", "some-mod/Disabled",
            }.Order()),
            "Windhawk: остались только безопасные ключи: " + string.Join(", ", s.Windhawk.Keys));

        // Проверка служб: журнал событий работает всегда, а выдуманной службы нет.
        Check(Native.ServiceRunning("EventLog") == true, "служба EventLog видна как работающая");
        Check(Native.ServiceRunning("WindCustomizer-no-such-service") == null, "несуществующая служба → null");

        File.WriteAllLines(Path.Combine(Path.GetTempPath(), "windcustomizer-selftest.txt"),
            failures.Count == 0 ? ["OK"] : failures);
        return failures.Count;
    }
}
#endif
