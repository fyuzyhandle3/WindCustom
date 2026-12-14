using System.Runtime.InteropServices;
using System.Text;

namespace WindCustomizer.Core;

/// <summary>Вызовы WinAPI, через которые Windows узнаёт об изменённых настройках.</summary>
internal static class Native
{
    public const uint SPI_SETDESKWALLPAPER = 0x0014;
    public const uint SPI_SETCURSORS = 0x0057;
    public const uint SPIF_UPDATE_AND_SEND = 0x01 | 0x02;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool SystemParametersInfo(uint action, uint uParam, string? pvParam, uint winIni);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, string? lParam,
        uint flags, uint timeout, out IntPtr result);

    [DllImport("user32.dll")]
    public static extern bool SetSysColors(int count, int[] elements, int[] colors);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string className, string? windowName);

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

    [DllImport("shell32.dll")]
    private static extern UIntPtr SHAppBarMessage(uint msg, ref APPBARDATA data);

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int SHLoadIndirectString(string source, StringBuilder outBuf, int cch, IntPtr reserved);

    // ── Службы Windows (движок Windhawk работает службой) ──

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenSCManager(string? machine, string? database, uint access);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenService(IntPtr manager, string name, uint access);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool QueryServiceStatus(IntPtr service, out SERVICE_STATUS status);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool StartService(IntPtr service, int argc, IntPtr argv);

    [DllImport("advapi32.dll")]
    private static extern bool CloseServiceHandle(IntPtr handle);

    [StructLayout(LayoutKind.Sequential)]
    private struct SERVICE_STATUS { public int Type, State, Controls, ExitCode, SpecificExitCode, CheckPoint, WaitHint; }

    private const int ServiceRunningState = 4;

    /// <summary>true — служба работает, false — остановлена, null — такой службы нет (или нет доступа узнать).</summary>
    public static bool? ServiceRunning(string name)
    {
        var manager = OpenSCManager(null, null, 0x0001 /* CONNECT */);
        if (manager == IntPtr.Zero) return null;
        try
        {
            var service = OpenService(manager, name, 0x0004 /* QUERY_STATUS */);
            if (service == IntPtr.Zero) return null;
            try { return QueryServiceStatus(service, out var s) ? s.State == ServiceRunningState : null; }
            finally { CloseServiceHandle(service); }
        }
        finally { CloseServiceHandle(manager); }
    }

    /// <summary>Запускает службу и ждёт, пока она заработает. Нужны права администратора.</summary>
    public static void StartServiceAndWait(string name, TimeSpan timeout)
    {
        var manager = OpenSCManager(null, null, 0x0001);
        if (manager == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
        try
        {
            var service = OpenService(manager, name, 0x0010 /* START */ | 0x0004 /* QUERY_STATUS */);
            if (service == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            try
            {
                if (!StartService(service, 0, IntPtr.Zero) && Marshal.GetLastWin32Error() != 1056 /* уже запущена */)
                    throw new System.ComponentModel.Win32Exception();
                var deadline = DateTime.UtcNow + timeout;
                while (QueryServiceStatus(service, out var s) && s.State != ServiceRunningState && DateTime.UtcNow < deadline)
                    Thread.Sleep(200);
            }
            finally { CloseServiceHandle(service); }
        }
        finally { CloseServiceHandle(manager); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct APPBARDATA
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uCallbackMessage;
        public uint uEdge;
        public RECT rc;
        public IntPtr lParam;
    }

    /// <summary>WM_SETTINGCHANGE всем окнам. В фоне, чтобы зависшее окно не тормозило интерфейс.</summary>
    public static void BroadcastSettingChange(string? area) =>
        Task.Run(() => SendMessageTimeout((IntPtr)0xFFFF, 0x001A, IntPtr.Zero, area, 0x0002, 1000, out _));

    public static void RefreshShell()
    {
        SHChangeNotify(0x08000000 /* SHCNE_ASSOCCHANGED */, 0, IntPtr.Zero, IntPtr.Zero);
        BroadcastSettingChange(null);
    }

    private static APPBARDATA TaskbarData() => new()
    {
        cbSize = (uint)Marshal.SizeOf<APPBARDATA>(),
        hWnd = FindWindow("Shell_TrayWnd", null),
    };

    public static bool GetTaskbarAutoHide()
    {
        var data = TaskbarData();
        return (SHAppBarMessage(4 /* ABM_GETSTATE */, ref data).ToUInt64() & 1) != 0;
    }

    public static void SetTaskbarAutoHide(bool autoHide)
    {
        var data = TaskbarData();
        data.lParam = autoHide ? 1 : 0;
        SHAppBarMessage(10 /* ABM_SETSTATE */, ref data);
    }

    /// <summary>Превращает строки вида "@main.cpl,-1020" в нормальный текст.</summary>
    public static string ResolveIndirect(string s)
    {
        if (!s.StartsWith('@')) return s;
        var sb = new StringBuilder(512);
        return SHLoadIndirectString(s, sb, sb.Capacity, IntPtr.Zero) == 0 ? sb.ToString() : s;
    }
}
