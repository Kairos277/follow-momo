// 全局低级鼠标钩子：录制时可靠捕获任意窗口上的左键点击（比轮询更稳）
using System;
using System.Drawing;
using System.Runtime.InteropServices;

public static class MouseHook
{
    public static event Action<Point> LeftButtonDown;

    const int WH_MOUSE_LL = 14;
    const int WM_LBUTTONDOWN = 0x0201;
    delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);
    [StructLayout(LayoutKind.Sequential)]
    struct MSLLHOOKSTRUCT
    {
        public POINT pt;
        public uint mouseData;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X; public int Y; }

    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string lpModuleName);

    static IntPtr hook = IntPtr.Zero;
    static HookProc proc;          // 必须静态保存，防止被 GC 回收

    public static bool Installed { get { return hook != IntPtr.Zero; } }

    public static bool Install()
    {
        if (hook != IntPtr.Zero) return true;
        try
        {
            proc = Callback;
            hook = SetWindowsHookEx(WH_MOUSE_LL, proc, GetModuleHandle(null), 0);
            return hook != IntPtr.Zero;
        }
        catch { return false; }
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
            if (nCode >= 0 && wParam == (IntPtr)WM_LBUTTONDOWN)
            {
                var info = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
                var h = LeftButtonDown;
                if (h != null) h(new Point(info.pt.X, info.pt.Y));
            }
        }
        catch { }
        return CallNextHookEx(hook, nCode, wParam, lParam);
    }
}
