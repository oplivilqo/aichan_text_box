using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Manosaba.Platform.Windows;

public sealed class Win32WindowService
{
    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hWnd, out uint lpdwProcessId);

    public string? GetForegroundProcessName()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == nint.Zero)
        {
            return null;
        }

        GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0)
        {
            return null;
        }

        try
        {
            using var proc = Process.GetProcessById((int)pid);
            return proc.ProcessName + ".exe";
        }
        catch
        {
            return null;
        }
    }

    public bool IsForegroundAllowed(IEnumerable<string> whitelist)
    {
        var procName = GetForegroundProcessName();
        if (string.IsNullOrWhiteSpace(procName))
        {
            return false;
        }

        return whitelist.Any(w => string.Equals(w.Trim(), procName, StringComparison.OrdinalIgnoreCase));
    }
}
