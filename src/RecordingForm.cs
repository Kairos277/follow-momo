// 录制时间线：图标按钮悬浮条（无文字），点击穿透、不抢焦点、录制时鼠标完全无关。
// 标记键默认 F7（可用 FOLLOW_MOMO_MARK_KEY 改），停止键 Esc；标记动作由
// input-interval-recorder capture --machine 的全局键盘钩子提供时间戳，鼠标不参与。
using System;
using System.Threading;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

public class RecClick
{
    public int X;
    public int Y;
    public double Ms;
}

/// <summary>录制条上的圆形图标按钮：暂停/继续、结束（无文字）。</summary>
public class RecBarButton : Control
{
    public enum Glyph { Pause, Play, Stop }
    public Glyph Icon = Glyph.Pause;
    bool hover, pressed;

    public RecBarButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        Size = new Size(34, 34);
        TabStop = false;
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); }
        base.OnMouseDown(e);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && pressed)
        {
            pressed = false;
            Invalidate();
            OnClick(EventArgs.Empty);
        }
        else { pressed = false; Invalidate(); }
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bool stop = Icon == Glyph.Stop;
        float pad = 0.5f;
        RectangleF r = new RectangleF(pad, pad, Width - pad * 2, Height - pad * 2);
        float radius = r.Height / 2f;

        if (hover && !pressed)
            using (var hp = GlassUI.Round(new RectangleF(r.X - 2, r.Y - 2, r.Width + 4, r.Height + 4), radius + 2))
            using (var hb = new SolidBrush(Color.FromArgb(30, 232, 127, 174)))
                g.FillPath(hb, hp);

        using (var path = GlassUI.Round(r, radius))
        {
            Color fill = stop ? Color.White : Color.FromArgb(232, 127, 174);
            if (pressed) fill = stop ? Color.FromArgb(246, 240, 244) : Color.FromArgb(206, 104, 150);
            using (var b = new SolidBrush(fill)) g.FillPath(b, path);
            if (stop)
                using (var pen = new Pen(Color.FromArgb(232, 127, 174), 1.4f)) g.DrawPath(pen, path);
        }

        using (var b = new SolidBrush(stop ? Color.FromArgb(232, 127, 174) : Color.White))
        {
            if (Icon == Glyph.Pause)
            {
                g.FillRectangle(b, 11.5f, 10f, 3.2f, 14f);
                g.FillRectangle(b, 19.3f, 10f, 3.2f, 14f);
            }
            else if (Icon == Glyph.Play)
            {
                g.FillPolygon(b, new PointF[] {
                    new PointF(12.5f, 9.5f), new PointF(25f, 17f), new PointF(12.5f, 24.5f)
                });
            }
            else
            {
                g.FillRectangle(b, 11f, 11f, 12f, 12f);
            }
        }
    }
}

/// <summary>录制条上的数字计数图标：只显示已记点数，鼠标点击穿透。</summary>
public class RecCountBadge : Control
{
    int value;

    public int Value
    {
        get { return value; }
        set
        {
            if (this.value != value)
            {
                this.value = value;
                Invalidate();
            }
        }
    }

    public RecCountBadge()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Size = new Size(40, 34);
        TabStop = false;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x84) // WM_NCHITTEST：数字图标不吞点击，直接穿透
        {
            m.Result = (IntPtr)(-1);
            return;
        }
        base.WndProc(ref m);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
        using (var path = GlassUI.Round(r, r.Height / 2f))
        {
            using (var b = new SolidBrush(Color.FromArgb(251, 231, 240))) g.FillPath(b, path);
            using (var pen = new Pen(Color.FromArgb(232, 127, 174), 1.2f)) g.DrawPath(pen, path);
        }
        string text = value > 999 ? "999+" : value.ToString();
        using (var f = new Font("Microsoft YaHei", 10.5f, FontStyle.Bold))
        using (var b = new SolidBrush(Color.FromArgb(198, 76, 120)))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString(text, f, b, r, sf);
    }
}

/// <summary>录制用全局低级鼠标钩子：只捕获左键按下，用于记录点击时间与位置。</summary>
public static class MouseClickHook
{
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
    struct POINT { public int X, Y; }

    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string lpModuleName);

    static IntPtr hook = IntPtr.Zero;
    static HookProc proc;

    public static event Action<int, int> LeftClick;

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
            if (nCode >= 0 && wParam == (IntPtr)WM_LBUTTONDOWN)
            {
                var info = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
                var h = LeftClick;
                if (h != null) h(info.pt.X, info.pt.Y);
            }
        }
        catch { }
        return CallNextHookEx(hook, nCode, wParam, lParam);
    }
}

public class RecordingForm : Form
{
    public event Action<List<RecClick>> StopRequested;
    public event Action Aborted;

    const int BAR_W = 152;
    const int BAR_H = 46;

    readonly List<RecClick> clicks = new List<RecClick>();
    readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
    System.Windows.Forms.Timer timer;
    RecCountBadge badge;
    RecBarButton btnPause, btnStop;
    ToolTip tips;
    System.Threading.Thread worker;
    volatile bool workerRun;
    volatile bool finished;
    bool paused;
    bool precise;
    bool nativeOk;
    double pythonOffset = double.NaN;
    bool hasMark;
    double lastMarkInternal = -1000;
    RecorderBridge bridge;
    bool prevMark;
    System.Threading.Thread pollThread;
    volatile bool pollRun;
    bool pollPrevMark, pollPrevStop, pollPrevMb;
    bool pollPrevClick;
    bool clickHookOk = false;
    ushort markButtonVk;
    RecordFrame frame;
    ClickCatcher catcher;
    System.Windows.Forms.Timer diagTimer;
    int diagHookFires;
    int diagPollSees;
    const int POLL_MS = 3;

    readonly string markKeyName;
    readonly string stopKeyName;
    readonly ushort markVk;
    readonly ushort stopVk;

    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vKey);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }

    // 点击穿透 / 不抢焦点
    const int WM_NCHITTEST = 0x84;
    const int WM_MOUSEACTIVATE = 0x21;
    const int HTTRANSPARENT = -1;
    const int MA_NOACTIVATE = 3;
    const int WS_EX_NOACTIVATE = 0x08000000;
    const int WS_EX_TOOLWINDOW = 0x00000080;

    public RecordingForm()
    {
        string mk = Environment.GetEnvironmentVariable("FOLLOW_MOMO_MARK_KEY");
        string sk = Environment.GetEnvironmentVariable("FOLLOW_MOMO_STOP_KEY");
        markKeyName = string.IsNullOrEmpty(mk) ? "F7" : mk.Trim().ToUpperInvariant();
        stopKeyName = string.IsNullOrEmpty(sk) ? "ESC" : sk.Trim().ToUpperInvariant();
        markVk = VkOf(markKeyName);
        stopVk = VkOf(stopKeyName);
        markButtonVk = MouseButtonVk(Environment.GetEnvironmentVariable("FOLLOW_MOMO_MARK_BUTTON"));

        FormBorderStyle = FormBorderStyle.None;
        TopMost = true;
        ShowInTaskbar = false;
        Text = "录制";
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(BAR_W, BAR_H);
        BackColor = Color.FromArgb(246, 248, 252);
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);

        var wa = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(wa.Right - BAR_W - 10, wa.Bottom - BAR_H - 10);
        UpdateRoundedRegion();
        clock.Start();

        badge = new RecCountBadge();
        badge.SetBounds(10, 6, 40, 34);
        Controls.Add(badge);

        btnPause = new RecBarButton();
        btnPause.Icon = RecBarButton.Glyph.Pause;
        btnPause.SetBounds(58, 6, 34, 34);
        btnPause.Click += delegate { TogglePause(); };
        Controls.Add(btnPause);

        btnStop = new RecBarButton();
        btnStop.Icon = RecBarButton.Glyph.Stop;
        btnStop.SetBounds(102, 6, 34, 34);
        btnStop.Click += delegate
        {
            Log.Write("录制：点击结束按钮");
            RequestFinish();
        };
        Controls.Add(btnStop);

        tips = new ToolTip();
        tips.SetToolTip(btnPause, "暂停 / 继续");
        tips.SetToolTip(btnStop, "结束录制（Esc）");

        Shown += delegate
        {
            Program.ModalEscHandler = RequestFinish;
            Log.Write("录制：按键计时模式（F7 记点 / Esc 结束；鼠标点击将自动退出录制）");
            TopMost = true;
            BringToFront();
            frame = new RecordFrame();
            frame.Show();
            Log.Write("录制：全屏录制框已显示（边框提示，鼠标穿透）");
            catcher = new ClickCatcher();
            catcher.Clicked += AbortRecording;
            catcher.Show();
            BringToFront();
            Log.Write("录制：鼠标点击拦截层已显示（点击即退出录制）");
            KeyHook.Pressed += OnKeyHookPressed;
            nativeOk = KeyHook.Install(markVk, stopVk);
            Log.Write(nativeOk
                ? "录制：键盘钩子已安装（F7 记点）"
                : "录制：键盘钩子安装失败，依赖全局热键/轮询");
            StartPolling();
        };
        KeyPreview = true;
    }

    static ushort VkOf(string name)
    {
        if (string.IsNullOrEmpty(name)) return 0x76;
        if (name == "ESC" || name == "ESCAPE") return 0x1B;
        if (name == "SPACE") return 0x20;
        if (name == "ENTER") return 0x0D;
        if (name.StartsWith("F"))
        {
            int n;
            if (int.TryParse(name.Substring(1), out n) && n >= 1 && n <= 24) return (ushort)(0x6F + n);
        }
        return 0x76; // 默认 F7
    }

    // 可选的鼠标标记键（F7 被目标软件吞掉时的替代方案；左键仍完全忽略）
    static ushort MouseButtonVk(string name)
    {
        if (string.IsNullOrEmpty(name)) return 0;
        name = name.Trim().ToUpperInvariant();
        if (name == "MIDDLE" || name == "M") return 0x04;   // VK_MBUTTON
        if (name == "X1" || name == "XBUTTON1") return 0x05; // VK_XBUTTON1
        if (name == "X2" || name == "XBUTTON2") return 0x06; // VK_XBUTTON2
        return 0;
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
            return cp;
        }
    }

    // ------------------------------------------------------------------
    // 点击穿透：只有两个图标按钮可点，其余区域鼠标事件直接穿过
    // ------------------------------------------------------------------
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_MOUSEACTIVATE)
        {
            m.Result = (IntPtr)MA_NOACTIVATE;
            return;
        }
        if (m.Msg == WM_NCHITTEST)
        {
            int lp = m.LParam.ToInt32();
            int sx = (short)(lp & 0xFFFF);
            int sy = (short)((lp >> 16) & 0xFFFF);
            try
            {
                Point client = PointToClient(new Point(sx, sy));
                if (!btnPause.Bounds.Contains(client) && !btnStop.Bounds.Contains(client))
                {
                    m.Result = (IntPtr)HTTRANSPARENT;
                    return;
                }
            }
            catch { }
        }
        base.WndProc(ref m);
    }

    // ------------------------------------------------------------------
    // 精确计时（input-interval-recorder capture --machine）启动与事件处理
    // ------------------------------------------------------------------
    void BeginPreciseSetup()
    {
        bridge = new RecorderBridge(markKeyName, stopKeyName);
        bridge.Mark += OnBridgeMark;
        bridge.BridgeStopped += OnBridgeStopped;
        bridge.BridgeLog += OnBridgeLog;
        btnPause.Icon = RecBarButton.Glyph.Pause;
        Log.Write("录制：启动精确计时（标记键 " + markKeyName + " / 停止键 " + stopKeyName + "）");

        Thread thread = new Thread(delegate ()
        {
            bool ok = false;
            string error = "";
            try
            {
                if (bridge.Start())
                {
                    ok = bridge.WaitReady(4000);
                    if (!ok) error = bridge.LastError;
                }
                else
                {
                    error = bridge.LastError;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
            try { BeginInvoke(new Action<bool, string>(OnPreciseReady), new object[] { ok, error }); }
            catch { }
        });
        thread.IsBackground = true;
        thread.Name = "recording-precise-setup";
        thread.Start();
    }

    void OnPreciseReady(bool ok, string error)
    {
        if (finished)
        {
            try { if (bridge != null) bridge.Dispose(); } catch { }
            return;
        }
        if (ok)
        {
            precise = true;
            Log.Write("录制：精确计时就绪（全局键盘钩子；鼠标点击不影响录制）");
            return;
        }
        Log.Write("录制：精确计时不可用，回退内置计时。" + error);
        try
        {
            if (bridge != null)
            {
                bridge.Dispose();
                bridge = null;
            }
        }
        catch { }
        precise = false;
        if (nativeOk)
        {
            Log.Write("录制：精确计时不可用，改用内置键盘钩子计时");
            return;
        }
        StartLegacy();
    }

    void OnBridgeLog(string message)
    {
        try { Log.Write(message); } catch { }
    }

    void OnBridgeMark(RecorderMark mark)
    {
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action<RecorderMark>(OnBridgeMark), new object[] { mark }); }
            catch { }
            return;
        }
        if (finished) return;
        if (double.IsNaN(pythonOffset))
            pythonOffset = clock.Elapsed.TotalMilliseconds - mark.Ms;
        OnMark(mark.Ms + pythonOffset, "采集器");
    }

    // ------------------------------------------------------------------
    // 标记合并：内置钩子 / 采集器 / 轮询三个来源，统一时间基准并去重
    // ------------------------------------------------------------------
    void OnKeyHookPressed(ushort vk)
    {
        double ms = clock.Elapsed.TotalMilliseconds;
        try { BeginInvoke(new Action<ushort, double>(HandleNativeKey), new object[] { vk, ms }); }
        catch { }
    }

    void HandleNativeKey(ushort vk, double ms)
    {
        if (finished) return;
        if (vk == stopVk)
        {
            Log.Write("录制：内置键盘钩子收到停止键");
            RequestFinish();
            return;
        }
        if (vk == markVk) OnMark(ms, "内置钩子");
    }

    void OnMark(double internalMs, string source)
    {
        if (finished) return;
        if (hasMark && internalMs - lastMarkInternal < 80)
        {
            Log.Write("录制：去重标记（来源 " + source + "）");
            return;
        }
        hasMark = true;
        lastMarkInternal = internalMs;
        if (paused)
        {
            SetPaused(false);
            Log.Write("录制：暂停中收到标记键，自动恢复录制");
        }
        Log.Write("录制：标记来源=" + source + " t=" + internalMs.ToString("0.0"));
        AddClickFromCursor(internalMs);
    }

    void OnBridgeStopped(string reason)
    {
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action<string>(OnBridgeStopped), new object[] { reason }); }
            catch { }
            return;
        }
        if (finished) return;
        if (reason == "hotkey")
        {
            Log.Write("录制：用户按停止键，结束录制");
            RequestFinish();
            return;
        }
        Log.Write("录制：精确计时意外结束（" + reason + "），切回内置计时继续录制");
        try
        {
            if (bridge != null)
            {
                bridge.Dispose();
                bridge = null;
            }
        }
        catch { }
        if (!precise) return;
        precise = false;
        if (nativeOk)
        {
            Log.Write("录制：采集器停止，内置键盘钩子继续计时");
            return;
        }
        StartLegacy();
    }

    // ------------------------------------------------------------------
    // 回退模式：内置轮询计时（精度较低；只轮询键盘，鼠标同样无关）
    // ------------------------------------------------------------------
    void StartLegacy()
    {
        prevMark = false;
        timer = new System.Windows.Forms.Timer();
        timer.Interval = 20;
        timer.Tick += delegate { Poll(); };
        timer.Start();
        workerRun = true;
        worker = new System.Threading.Thread(delegate ()
        {
            while (workerRun)
            {
                System.Threading.Thread.Sleep(15);
                try { Poll(); } catch { }
            }
        });
        worker.IsBackground = true;
        worker.Start();
        Log.Write("录制：内置计时已启动（回退模式）");
    }

    void Poll()
    {
        if (finished || precise) return;
        if ((GetAsyncKeyState(stopVk) & 0x8000) != 0) { RequestFinish(); return; }
        bool mk = (GetAsyncKeyState(markVk) & 0x8000) != 0;
        if (mk && !prevMark)
            OnMark(clock.Elapsed.TotalMilliseconds, "轮询");
        prevMark = mk;
    }

    /// <summary>由全局热键（WM_HOTKEY）触发记点：不依赖低级钩子，与焦点/窗口完整性无关。</summary>
    public void MarkFromHotkey()
    {
        if (finished) return;
        double ms = clock.Elapsed.TotalMilliseconds;
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action(MarkFromHotkey)); } catch { }
            return;
        }
        OnMark(ms, "热键");
    }

    // ------------------------------------------------------------------
    // 第三道保险：键盘状态轮询（GetAsyncKeyState）
    // 不经过低级钩子/热键派发链：某些窗口抢焦点或吞按键时，钩子与热键都可能收不到，
    // 但系统按键状态通常仍可读取，用于保证"计数不因点击而停止"。
    // ------------------------------------------------------------------
    void StartPolling()
    {
        pollRun = true;
        pollPrevMark = false;
        pollPrevStop = false;
        pollThread = new System.Threading.Thread(delegate ()
        {
            while (pollRun)
            {
                try
                {
                    bool m = (GetAsyncKeyState(markVk) & 0x8000) != 0;
                    if (m && !pollPrevMark)
                    {
                        pollPrevMark = true;
                        double ms = clock.Elapsed.TotalMilliseconds;
                        try { BeginInvoke(new Action<double>(OnPollMark), new object[] { ms }); } catch { }
                    }
                    else if (!m) pollPrevMark = false;

                    bool s = (GetAsyncKeyState(stopVk) & 0x8000) != 0;
                    if (s && !pollPrevStop)
                    {
                        pollPrevStop = true;
                        try { BeginInvoke(new Action(OnPollStop)); } catch { }
                    }
                    else if (!s) pollPrevStop = false;

                    if (markButtonVk != 0)
                    {
                        bool mb = (GetAsyncKeyState(markButtonVk) & 0x8000) != 0;
                        if (mb && !pollPrevMb)
                        {
                            pollPrevMb = true;
                            double mms = clock.Elapsed.TotalMilliseconds;
                            try { BeginInvoke(new Action<double>(OnPollMouseMark), new object[] { mms }); } catch { }
                        }
                        else if (!mb) pollPrevMb = false;
                    }
                }
                catch { }
                System.Threading.Thread.Sleep(POLL_MS);
            }
        });
        pollThread.IsBackground = true;
        pollThread.Name = "recording-key-poll";
        pollThread.Start();
        Log.Write("录制：键盘状态轮询已启动（3ms 兜底保险）");
        if (markButtonVk != 0)
            Log.Write("录制：鼠标标记键已启用（VK=0x" + markButtonVk.ToString("X2") + "；左键点击仍忽略）");
    }

    void OnPollMark(double ms)
    {
        if (finished) return;
        Log.Write("录制：轮询检测到标记键");
        OnMark(ms, "轮询");
    }

    void OnPollMouseMark(double ms)
    {
        if (finished) return;
        Log.Write("录制：轮询检测到鼠标标记键");
        OnMark(ms, "鼠标标记键");
    }

    void OnPollStop()
    {
        if (finished) return;
        Log.Write("录制：轮询检测到停止键");
        RequestFinish();
    }

    // ------------------------------------------------------------------
    // 基础版：3ms 轮询鼠标左键状态 → 每次点击记一步（点击本身就是计数）
    // 只读按键状态，不挂钩子、不看焦点；左键点击穿透到目标软件，同时被记录。
    // ------------------------------------------------------------------
    void StartClickPolling()
    {
        pollRun = true;
        pollPrevClick = false;
        pollThread = new System.Threading.Thread(delegate ()
        {
            while (pollRun)
            {
                try
                {
                    bool c = (GetAsyncKeyState(0x01) & 0x8000) != 0; // VK_LBUTTON
                    if (c)
                    {
                        diagPollSees++;
                        if (!pollPrevClick)
                        {
                            pollPrevClick = true;
                            double ms = clock.Elapsed.TotalMilliseconds;
                            try { BeginInvoke(new Action<double>(OnPollClick), new object[] { ms }); } catch { }
                        }
                    }
                    else pollPrevClick = false;
                }
                catch { }
                System.Threading.Thread.Sleep(POLL_MS);
            }
        });
        pollThread.IsBackground = true;
        pollThread.Name = "recording-click-poll";
        pollThread.Start();
        Log.Write("录制：鼠标左键状态轮询已启动（3ms，只读系统按键状态）");
    }

    void StartDiagnostics()
    {
        diagTimer = new System.Windows.Forms.Timer();
        diagTimer.Interval = 1000;
        diagTimer.Tick += delegate
        {
            if (finished) return;
            try
            {
                short raw = GetAsyncKeyState(0x01);
                Log.Write("诊断：钩子点击=" + diagHookFires + " 轮询按下=" + diagPollSees
                    + " 左键状态=0x" + ((ushort)raw).ToString("X4")
                    + " 前台=" + ForegroundTitle());
            }
            catch { }
        };
        diagTimer.Start();
        Log.Write("录制：诊断日志已启动（每秒记录钩子/轮询/前台窗口）");
    }

    static string ForegroundTitle()
    {
        try
        {
            IntPtr h = GetForegroundWindow();
            var sb = new System.Text.StringBuilder(256);
            GetWindowTextW(h, sb, 256);
            return sb.ToString();
        }
        catch { return "?"; }
    }

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, System.Text.StringBuilder sb, int n);

    void OnMouseHookClick(int x, int y)
    {
        diagHookFires++;
        double ms = clock.Elapsed.TotalMilliseconds;
        try { BeginInvoke(new Action<int, int, double>(HandleClick), new object[] { x, y, ms }); }
        catch { }
    }

    void HandleClick(int x, int y, double ms)
    {
        if (finished || paused) return;
        if (Bounds.Contains(new Point(x, y))) return; // 点到录制条自身按钮
        Log.Write("录制：检测到鼠标点击（" + (clickHookOk ? "钩子" : "轮询") + "）");
        AddClick(x, y, ms);
    }

    void OnPollClick(double ms)
    {
        if (finished) return;
        POINT p;
        if (!GetCursorPos(out p)) return;
        HandleClick(p.X, p.Y, ms);
    }

    void AddClickFromCursor(double ms)
    {
        POINT p;
        if (!GetCursorPos(out p)) return;
        AddClick(p.X, p.Y, ms);
    }

    // ------------------------------------------------------------------
    // 通用
    // ------------------------------------------------------------------
    void TogglePause()
    {
        Log.Write(paused ? "录制：点击继续按钮" : "录制：点击暂停按钮");
        SetPaused(!paused);
    }

    void SetPaused(bool value)
    {
        paused = value;
        if (btnPause != null) btnPause.Icon = paused ? RecBarButton.Glyph.Play : RecBarButton.Glyph.Pause;
        prevMark = true; // 回退模式：暂停/恢复的瞬间不误记
        Log.Write(paused ? "录制已暂停" : "录制继续");
    }

    void AddClick(int x, int y, double ms)
    {
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action<int, int, double>(AddClick), new object[] { x, y, ms }); }
            catch { }
            return;
        }
        if (clicks.Count > 0)
        {
            var last = clicks[clicks.Count - 1];
            if (Math.Abs(ms - last.Ms) < 150 && Math.Abs(x - last.X) < 10 && Math.Abs(y - last.Y) < 10) return;
        }
        var c = new RecClick();
        c.X = x;
        c.Y = y;
        c.Ms = ms;
        clicks.Add(c);
        if (badge != null) badge.Value = clicks.Count;
        Log.Write("录制点击 #" + clicks.Count + " (" + x + "," + y + ") @" + (int)c.Ms + "ms");
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); UpdateRoundedRegion(); }

    void UpdateRoundedRegion()
    {
        try
        {
            using (var path = GlassUI.Round(new RectangleF(0f, 0f, Width, Height), BAR_H / 2f))
                Region = new Region(path);
        }
        catch { }
    }

    public void StopNow() { RequestFinish(); }

    /// <summary>录制中检测到鼠标点击：直接退出录制，不生成时间线。</summary>
    public void AbortRecording()
    {
        if (finished) return;
        finished = true;
        pollRun = false;
        if (timer != null) timer.Stop();
        if (diagTimer != null) { diagTimer.Stop(); diagTimer.Dispose(); diagTimer = null; }
        try { KeyHook.Pressed -= OnKeyHookPressed; } catch { }
        KeyHook.Uninstall();
        try { MouseClickHook.LeftClick -= OnMouseHookClick; } catch { }
        MouseClickHook.Uninstall();
        if (catcher != null) { try { catcher.Close(); catcher.Dispose(); } catch { } catcher = null; }
        if (frame != null) { try { frame.Close(); frame.Dispose(); } catch { } frame = null; }
        Program.ModalEscHandler = null;
        Log.Write("录制：检测到鼠标点击，自动退出录制（未生成时间线）");
        Action h = Aborted;
        if (h != null) { try { h(); } catch { } }
        Close();
    }

    int finishGate;

    void RequestFinish()
    {
        if (Interlocked.Exchange(ref finishGate, 1) != 0) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action(FinishOnUi)); }
            catch { }
        }
        else FinishOnUi();
    }

    void FinishOnUi()
    {
        if (finished) return;
        finished = true;
        workerRun = false;
        if (timer != null) timer.Stop();
        Program.ModalEscHandler = null;
        if (bridge != null) { try { bridge.Stop(); } catch { } }
        Log.Write("录制结束，共 " + clicks.Count + " 次点击");
        var list = new List<RecClick>(clicks);
        if (StopRequested != null) StopRequested(list);
        Close();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        pollRun = false;
        if (diagTimer != null) { diagTimer.Stop(); diagTimer.Dispose(); diagTimer = null; }
        if (catcher != null) { try { catcher.Close(); catcher.Dispose(); } catch { } catcher = null; }
        try { MouseClickHook.LeftClick -= OnMouseHookClick; } catch { }
        MouseClickHook.Uninstall();
        if (frame != null) { try { frame.Close(); frame.Dispose(); } catch { } frame = null; }
        if (timer != null) { timer.Stop(); timer.Dispose(); timer = null; }
        if (tips != null) { tips.Dispose(); tips = null; }
        try { KeyHook.Pressed -= OnKeyHookPressed; } catch { }
        KeyHook.Uninstall();
        Program.ModalEscHandler = null;
        if (bridge != null) { try { bridge.Dispose(); } catch { } bridge = null; }
        base.OnFormClosed(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { RequestFinish(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = GlassUI.Round(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), BAR_H / 2f))
        {
            using (var b = new LinearGradientBrush(new RectangleF(0, 0, Width, Height), Color.FromArgb(235, 255, 255, 255), Color.FromArgb(200, 244, 246, 252), LinearGradientMode.Vertical))
                g.FillPath(b, path);
            using (var pen = new Pen(Color.FromArgb(110, 90, 100, 112), 1.1f))
                g.DrawPath(pen, path);
        }
    }
}

/// <summary>全屏"点击拦截层"：几乎不可见（alpha 1%），但能接收鼠标点击；
/// 录制中一旦收到点击就通知退出录制。用普通窗口消息检测，不受全局输入拦截影响。</summary>
public class ClickCatcher : Form
{
    const int WS_EX_TOOLWINDOW = 0x80;
    const int WS_EX_NOACTIVATE = 0x08000000;
    const int WM_LBUTTONDOWN = 0x0201;
    const int WM_RBUTTONDOWN = 0x0204;
    const int WM_MBUTTONDOWN = 0x0207;
    const int WM_XBUTTONDOWN = 0x020B;

    public event Action Clicked;

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            return cp;
        }
    }

    public ClickCatcher()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Bounds = SystemInformation.VirtualScreen;
        BackColor = Color.Black;
        Opacity = 0.01; // 几乎不可见；全局 alpha 不影响命中测试，仍能接收点击
        DoubleBuffered = true;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_LBUTTONDOWN || m.Msg == WM_RBUTTONDOWN || m.Msg == WM_MBUTTONDOWN || m.Msg == WM_XBUTTONDOWN)
        {
            Action h = Clicked;
            if (h != null) { try { h(); } catch { } }
            return;
        }
        base.WndProc(ref m);
    }
}

/// <summary>全屏置顶"录制框"：只画一圈粉色边框，鼠标穿透、不抢焦点、不进任务栏。</summary>
public class RecordFrame : Form
{
    const int WS_EX_TRANSPARENT = 0x20;
    const int WS_EX_TOOLWINDOW = 0x80;
    const int WS_EX_NOACTIVATE = 0x08000000;

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            return cp;
        }
    }

    public RecordFrame()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Bounds = SystemInformation.VirtualScreen;
        BackColor = Color.Fuchsia;
        TransparencyKey = Color.Fuchsia;
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.None;
        using (var pen = new Pen(Color.FromArgb(232, 127, 174), 4f))
        {
            g.DrawRectangle(pen, 2f, 2f, Width - 4f, Height - 4f);
        }
    }
}


