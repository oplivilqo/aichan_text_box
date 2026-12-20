using System.Runtime.InteropServices;

namespace Manosaba.Platform.Windows;

public sealed class Win32InputService
{
    private const uint INPUT_KEYBOARD = 1;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    private const ushort VK_CONTROL = 0x11;
    private const ushort VK_MENU = 0x12; // Alt
    private const ushort VK_SHIFT = 0x10;
    private const ushort VK_RETURN = 0x0D;
    private const ushort VK_END = 0x23;
    private const ushort VK_HOME = 0x24;
    private const ushort VK_A = 0x41;
    private const ushort VK_X = 0x58;
    private const ushort VK_V = 0x56;

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint uCode, uint uMapType);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public nint dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public nint dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }

    /// <summary>
    /// 等待触发热键的修饰键（Alt/Ctrl/Shift）全部松开，避免模拟 Ctrl+A/X 时串键
    /// </summary>
    public async Task WaitModifiersReleasedAsync(int maxWaitMs = 500, CancellationToken ct = default)
    {
        var waited = 0;
        while (waited < maxWaitMs && !ct.IsCancellationRequested)
        {
            var altDown = (GetAsyncKeyState(VK_MENU) & 0x8000) != 0;
            var ctrlDown = (GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0;
            var shiftDown = (GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0;
            if (!altDown && !ctrlDown && !shiftDown)
            {
                return;
            }

            await Task.Delay(15, ct);
            waited += 15;
        }
    }

    public async Task SendCtrlAAsync(CancellationToken ct = default) => await SendChordAsync(VK_CONTROL, VK_A, ct);
    public async Task SendCtrlXAsync(CancellationToken ct = default) => await SendChordAsync(VK_CONTROL, VK_X, ct);
    public async Task SendCtrlVAsync(CancellationToken ct = default) => await SendChordAsync(VK_CONTROL, VK_V, ct);
    public async Task SendEnterAsync(CancellationToken ct = default) => await SendSingleKeyAsync(VK_RETURN, ct);
    public async Task SendEndAsync(CancellationToken ct = default) => await SendSingleKeyAsync(VK_END, ct);
    public async Task SendShiftHomeAsync(CancellationToken ct = default) => await SendChordAsync(VK_SHIFT, VK_HOME, ct);

    private static async Task SendChordAsync(ushort modifier, ushort key, CancellationToken ct)
    {
        SendOne(KeyDown(modifier));
        await Task.Delay(12, ct);
        SendOne(KeyDown(key));
        await Task.Delay(12, ct);
        SendOne(KeyUp(key));
        await Task.Delay(12, ct);
        SendOne(KeyUp(modifier));
    }

    private static async Task SendSingleKeyAsync(ushort key, CancellationToken ct)
    {
        SendOne(KeyDown(key));
        await Task.Delay(15, ct);
        SendOne(KeyUp(key));
    }

    private static void SendOne(INPUT input)
    {
        SendInput(1, [input], Marshal.SizeOf<INPUT>());
    }

    private static INPUT KeyDown(ushort vk) => new()
    {
        type = INPUT_KEYBOARD,
        U = new InputUnion
        {
            ki = new KEYBDINPUT
            {
                wVk = vk,
                wScan = (ushort)MapVirtualKey(vk, 0)
            }
        }
    };

    private static INPUT KeyUp(ushort vk) => new()
    {
        type = INPUT_KEYBOARD,
        U = new InputUnion
        {
            ki = new KEYBDINPUT
            {
                wVk = vk,
                wScan = (ushort)MapVirtualKey(vk, 0),
                dwFlags = KEYEVENTF_KEYUP
            }
        }
    };
}
