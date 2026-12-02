// 进程内全局低级键盘钩子：录制条的"兜底时间源"。
// 只识别配置的标记键/停止键，不记录其他按键、不读取按键内容，仅用于给录制打时间戳。
// 与 input-interval-recorder 的采集器互为备份：两边都发同一按键时由 RecordingForm 去重。
using System;
using System.Runtime.InteropServices;
using System.Threading;

public static class KeyHook
{
    const int WH_KEYBOARD_LL = 13;
    const int WM_KEYDOWN = 0x0100;
    const int WM_SYSKEYDOWN = 0x0104;
    const int WM_KEYUP = 0x0101;
    const int WM_SYSKEYUP = 0x0105;

    delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string lpModuleName);

    static IntPtr hook = IntPtr.Zero;
    static HookProc proc;              // 必须静态保存，防止被 GC 回收
    static ushort markVk, stopVk;
    static bool markDown, stopDown;

    /// <summary>按下标记键 / 停止键时触发（在钩子线程上，参数为虚拟键码）。</summary>
    public static event Action<ushort> Pressed;

    public static bool Installed { get { return hook != IntPtr.Zero; } }

    public static bool Install(ushort mark, ushort stop)
    {
        if (hook != IntPtr.Zero) { Uninstall(); }
        try
        {
            markVk = mark;
            stopVk = stop;
            markDown = false;
            stopDown = false;
            proc = Callback;
            hook = SetWindowsHookEx(WH_KEYBOARD_LL, proc, GetModuleHandle(null), 0);
            return hook != IntPtr.Zero;
        }
        catch
        {
            hook = IntPtr.Zero;
            return false;
        }
    }

    public static void Uninstall()
    {
        try { if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook); } catch { }
        hook = IntPtr.Zero;
        proc = null;
    }

    static IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (nCode >= 0)
            {
                int vk = Marshal.ReadInt32(lParam);
                int msg = wParam.ToInt32();
                if (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN)
                {
                    if (vk == markVk && !markDown)
                    {
                        markDown = true;
                        Action<ushort> h = Pressed;
                        if (h != null) h((ushort)vk);
                    }
                    else if (vk == stopVk && !stopDown)
                    {
                        stopDown = true;
                        Action<ushort> h = Pressed;
                        if (h != null) h((ushort)vk);
                    }
                }
                else if (msg == WM_KEYUP || msg == WM_SYSKEYUP)
                {
                    if (vk == markVk) markDown = false;
                    else if (vk == stopVk) stopDown = false;
                }
            }
        }
        catch { }
        return CallNextHookEx(hook, nCode, wParam, lParam);
    }
}
