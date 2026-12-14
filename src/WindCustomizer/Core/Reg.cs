using Microsoft.Win32;

namespace WindCustomizer.Core;

/// <summary>Короткие помощники для HKEY_CURRENT_USER.</summary>
internal static class Reg
{
    public static int GetInt(string path, string name, int fallback)
    {
        using var key = Registry.CurrentUser.OpenSubKey(path);
        return key?.GetValue(name) is int value ? value : fallback;
    }

    public static void SetInt(string path, string name, int value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(path);
        key.SetValue(name, value, RegistryValueKind.DWord);
    }

    public static string? GetString(string path, string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(path);
        return key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames)?.ToString();
    }

    public static void SetString(string path, string name, string value,
        RegistryValueKind kind = RegistryValueKind.String)
    {
        using var key = Registry.CurrentUser.CreateSubKey(path);
        key.SetValue(name, value, kind);
    }

    public static void SetBinary(string path, string name, byte[] value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(path);
        key.SetValue(name, value, RegistryValueKind.Binary);
    }
}
