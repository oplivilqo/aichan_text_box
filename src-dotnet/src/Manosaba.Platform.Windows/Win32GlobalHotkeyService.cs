using System.Runtime.InteropServices;

namespace Manosaba.Platform.Windows;

/// <summary>
/// 动态解析原版 keymap 格式（如 &lt;ctrl&gt;+e、&lt;ctrl&gt;+&lt;shift&gt;+l、&lt;ctrl&gt;+&lt;alt&gt;+p、&lt;ctrl&gt;+1）
/// 并在独立 Win32 消息线程中注册全部全局热键。
/// </summary>
public sealed class Win32GlobalHotkeyService : IDisposable
{
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_SHIFT = 0x0004;
    private const uint MOD_WIN = 0x0008;
    private const uint MOD_NOREPEAT = 0x4000;

    private const uint WM_HOTKEY = 0x0312;
    private const uint WM_QUIT = 0x0012;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(nint hWnd, int id);

    [DllImport("user32.dll")]
    private static extern int GetMessage(out MSG lpMsg, nint hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostThreadMessage(uint idThread, uint Msg, nint wParam, nint lParam);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public nint hwnd;
        public uint message;
        public nint wParam;
        public nint lParam;
        public uint time;
        public int ptX;
        public int ptY;
    }

    private readonly Dictionary<string, string> _keymap;
    private Thread? _thread;
    private uint _threadId;
    private bool _disposed;

    public event Action<string>? ActionTriggered;
    public event Action<string>? StatusMessage;

    public Win32GlobalHotkeyService(Dictionary<string, string> keymap)
    {
        _keymap = new Dictionary<string, string>(keymap, StringComparer.OrdinalIgnoreCase);
    }

    public void Start()
    {
        if (_thread is not null) return;

        _thread = new Thread(MessageLoop)
        {
            IsBackground = true,
            Name = "Win32GlobalHotkeyLoop"
        };
        _thread.Start();
    }

    private void MessageLoop()
    {
        _threadId = GetCurrentThreadId();

        var idToAction = new Dictionary<int, string>();
        var registeredIds = new List<int>();
        var failed = new List<string>();
        var nextId = 1;

        foreach (var (action, combo) in _keymap)
        {
            if (!TryParseHotkey(combo, out var mods, out var vk))
            {
                failed.Add($"{action}({combo})");
                continue;
            }

            var id = nextId++;
            if (RegisterHotKey(nint.Zero, id, mods | MOD_NOREPEAT, vk))
            {
                idToAction[id] = action;
                registeredIds.Add(id);
            }
            else
            {
                failed.Add($"{action}({combo})");
            }
        }

        var triggerCombo = _keymap.GetValueOrDefault("start_generate", "<ctrl>+e");
        var toggleCombo = _keymap.GetValueOrDefault("toggle_listener", "<ctrl>+<alt>+p");
        StatusMessage?.Invoke(failed.Count == 0
            ? $"全部 {registeredIds.Count} 个热键已就绪（发送: {triggerCombo} / 暂停: {toggleCombo}）"
            : $"已注册 {registeredIds.Count} 个热键，冲突/失败: {string.Join(", ", failed)}");

        while (GetMessage(out var msg, nint.Zero, 0, 0) > 0)
        {
            if (msg.message == WM_HOTKEY && idToAction.TryGetValue(msg.wParam.ToInt32(), out var action))
            {
                ActionTriggered?.Invoke(action);
            }
        }

        foreach (var id in registeredIds)
        {
            UnregisterHotKey(nint.Zero, id);
        }
    }

    public static bool TryParseHotkey(string combo, out uint modifiers, out uint vk)
    {
        modifiers = 0;
        vk = 0;
        if (string.IsNullOrWhiteSpace(combo)) return false;

        var parts = combo.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var raw in parts)
        {
            var token = raw.Trim().Trim('<', '>').ToLowerInvariant();
            switch (token)
            {
                case "ctrl":
                case "control":
                    modifiers |= MOD_CONTROL;
                    break;
                case "alt":
                    modifiers |= MOD_ALT;
                    break;
                case "shift":
                    modifiers |= MOD_SHIFT;
                    break;
                case "win":
                case "cmd":
                case "super":
                    modifiers |= MOD_WIN;
                    break;
                default:
                    if (!TryMapVirtualKey(token, out vk))
                    {
                        return false;
                    }
                    break;
            }
        }

        return vk != 0;
    }

    private static bool TryMapVirtualKey(string key, out uint vk)
    {
        vk = 0;
        if (key.Length == 1)
        {
            var ch = char.ToUpperInvariant(key[0]);
            if (ch is >= 'A' and <= 'Z' or >= '0' and <= '9')
            {
                vk = ch;
                return true;
            }
        }

        vk = key switch
        {
            "enter" or "return" => 0x0D,
            "space" => 0x20,
            "tab" => 0x09,
            "esc" or "escape" => 0x1B,
            "f1" => 0x70, "f2" => 0x71, "f3" => 0x72, "f4" => 0x73,
            "f5" => 0x74, "f6" => 0x75, "f7" => 0x76, "f8" => 0x77,
            "f9" => 0x78, "f10" => 0x79, "f11" => 0x7A, "f12" => 0x7B,
            _ => 0
        };
        return vk != 0;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_threadId != 0)
        {
            PostThreadMessage(_threadId, WM_QUIT, nint.Zero, nint.Zero);
        }

        _thread?.Join(500);
    }
}
