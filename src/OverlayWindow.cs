// 窗口层：每块显示器一个「无边框 + 透明 + 置顶 + 鼠标穿透」的分层窗口
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

public class OverlayWindow : Form
{
    const int WS_EX_LAYERED = 0x80000;
    const int WS_EX_TRANSPARENT = 0x20;
    const int WS_EX_TOOLWINDOW = 0x80;
    const int WS_EX_NOACTIVATE = 0x8000000;
    const int WS_EX_TOPMOST = 0x8;
    const int GWL_EXSTYLE = -20;
    const int ULW_ALPHA = 0x2;

    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X; public int Y; public POINT(int x, int y) { X = x; Y = y; } }
    [StructLayout(LayoutKind.Sequential)]
    struct SIZE { public int CX; public int CY; public SIZE(int x, int y) { CX = x; CY = y; } }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct BLENDFUNCTION { public byte BlendOp; public byte BlendFlags; public byte SourceConstantAlpha; public byte AlphaFormat; }

    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr hIcon);

    public readonly Screen Screen;
    public readonly int ScreenIndex;
    public Timeline Timeline;
    public bool Interactive;
    public bool LayerVisible = true;

    Bitmap frame;
    bool hasRendered;

    public OverlayWindow(Screen screen, int index, Timeline timeline)
    {
        Screen = screen;
        ScreenIndex = index;
        Timeline = timeline;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        Bounds = screen.Bounds;
        SetStyle(ControlStyles.Opaque, true);
        SetStyle(ControlStyles.UserPaint, false);
        DoubleBuffered = false;
        BackColor = Color.Black;
        frame = new Bitmap(Math.Max(1, screen.Bounds.Width), Math.Max(1, screen.Bounds.Height), PixelFormat.Format32bppPArgb);
    }

    public void SetInteractive(bool on)
    {
        Interactive = on;
        if (!IsHandleCreated) return;
        ApplyClickThrough();
    }

    void ApplyClickThrough()
    {
        int style = GetWindowLong(Handle, GWL_EXSTYLE);
        if (Interactive) style &= ~WS_EX_TRANSPARENT;
        else style |= WS_EX_TRANSPARENT;
        SetWindowLong(Handle, GWL_EXSTYLE, style);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyClickThrough();
    }

    public void SetLayerVisible(bool visible)
    {
        LayerVisible = visible;
        if (visible)
        {
            if (!IsHandleCreated) Show();
            else if (!Visible) Show();
            RenderOnce();
        }
        else if (IsHandleCreated && Visible)
        {
            Hide();
        }
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST;
            return cp;
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnPaint(PaintEventArgs e) { }

    public void RenderOnce()
    {
        if (!IsHandleCreated || !LayerVisible) return;
        Render(0);
    }

    public bool MatchesScreen(StepDef step)
    {
        string target = (step.Screen == null ? "all" : step.Screen.Trim().ToLowerInvariant());
        if (target == "" || target == "all") return true;
        if (target == "primary") return Screen.Primary;
        int idx;
        if (int.TryParse(target, out idx)) return idx == ScreenIndex;
        return true;
    }

    // 编辑时的实时预览：只画某一步（暂停状态）
    public void RenderLive(StepDef step)
    {
        if (!IsHandleCreated || !LayerVisible) return;
        var list = new List<ActiveState>();
        if (MatchesScreen(step))
        {
            var st = new ActiveState();
            st.Step = step;
            st.Index = 0;
            st.Elapsed = Math.Min(600.0, Math.Max(60.0, step.Duration / 3.0));
            st.Alpha = 1f;
            st.BlinkAlpha = 1f;
            st.Pulse = 0f;
            st.Text = step.Text.Content;
            list.Add(st);
        }
        Draw.RenderFrame(frame, Screen.Bounds, list, false);
        PushToScreen();
    }

    public void Render(double timeMs)
    {
        if (!IsHandleCreated || !LayerVisible) return;
        var all = Timeline.StatesAt(timeMs);
        var states = new List<ActiveState>();
        foreach (var s in all) if (MatchesScreen(s.Step)) states.Add(s);

        Draw.RenderFrame(frame, Screen.Bounds, states, Interactive);
        PushToScreen();
        hasRendered = true;
    }

    public bool HasRendered { get { return hasRendered; } }

    public string Describe()
    {
        int ex = IsHandleCreated ? GetWindowLong(Handle, GWL_EXSTYLE) : 0;
        return "screen " + ScreenIndex + " bounds=" + Screen.Bounds + " visible=" + Visible +
               " handle=" + IsHandleCreated + " layerVisible=" + LayerVisible + " exstyle=0x" + ex.ToString("X");
    }

    void PushToScreen()
    {
        IntPtr screenDc = GetDC(IntPtr.Zero);
        IntPtr memDc = CreateCompatibleDC(screenDc);
        IntPtr hBitmap = frame.GetHbitmap(Color.FromArgb(0));
        IntPtr old = SelectObject(memDc, hBitmap);
        POINT ptDst = new POINT(Left, Top);
        POINT ptSrc = new POINT(0, 0);
        SIZE size = new SIZE(frame.Width, frame.Height);
        BLENDFUNCTION blend = new BLENDFUNCTION();
        blend.BlendOp = 0;
        blend.BlendFlags = 0;
        blend.SourceConstantAlpha = 255;
        blend.AlphaFormat = 1;
        UpdateLayeredWindow(Handle, screenDc, ref ptDst, ref size, memDc, ref ptSrc, 0, ref blend, ULW_ALPHA);
        SelectObject(memDc, old);
        DeleteObject(hBitmap);
        DeleteDC(memDc);
        ReleaseDC(IntPtr.Zero, screenDc);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && frame != null) { frame.Dispose(); frame = null; }
        base.Dispose(disposing);
    }
}


