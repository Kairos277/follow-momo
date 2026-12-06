// 入口 + 控制器 + 自检截图
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

public static class Program
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    // 低级键盘钩子：作为 Esc 的兜底（RegisterHotKey 被占用或收不到时也能停）
    delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);

    const int WH_KEYBOARD_LL = 13;
    const int WM_KEYDOWN = 0x0100;
    static IntPtr escHook = IntPtr.Zero;
    static LowLevelKeyboardProc escProc;
    public static Action EscAction;
    public static Action ModalEscHandler;   // 编辑/选框打开时，Esc 优先交给它

    public static Control EscTarget;

    public static void HandleEscape()
    {
        var target = EscTarget;
        if (target != null && target.IsHandleCreated && target.InvokeRequired)
        {
            try { target.BeginInvoke(new Action(HandleEscapeCore)); return; } catch { }
        }
        HandleEscapeCore();
    }

    static void HandleEscapeCore()
    {
        var modal = ModalEscHandler;
        if (modal != null) { try { modal(); } catch { } return; }
        if (EscAction != null) { try { EscAction(); } catch { } }
    }
    static DateTime lastEsc = DateTime.MinValue;

    public static void InstallEscHook()
    {
        try
        {
            escProc = delegate (int nCode, IntPtr wParam, IntPtr lParam)
            {
                if (nCode >= 0 && wParam == (IntPtr)WM_KEYDOWN)
                {
                    int vk = Marshal.ReadInt32(lParam);
                    if (vk == 0x1B && (DateTime.Now - lastEsc).TotalMilliseconds > 400)
                    {
                        lastEsc = DateTime.Now;
                        HandleEscape();
                    }
                }
                return CallNextHookEx(escHook, nCode, wParam, lParam);
            };
            escHook = SetWindowsHookEx(WH_KEYBOARD_LL, escProc, GetModuleHandle(null), 0);
            Log.Write(escHook == IntPtr.Zero ? "Esc 键盘钩子安装失败（仍可用面板停止按钮）" : "Esc 键盘钩子已安装（兜底）");
        }
        catch (Exception ex)
        {
            Log.Write("Esc 钩子异常：" + ex.Message);
        }
    }

    public static void UninstallEscHook()
    {
        if (escHook != IntPtr.Zero)
        {
            try { UnhookWindowsHookEx(escHook); } catch { }
            escHook = IntPtr.Zero;
        }
    }

    public static void EnableDpi()
    {
        // 默认不做 Per-Monitor DPI 感知，让 Windows 把整个窗口按同一比例缩放，
        // 避免 150%/200% 缩放下“字体变大但窗口仍是 456px”导致界面逼仄。
        // 需要逐显示器精确坐标时可用 FOLLOW_MOMO_DPI_AWARE=1 恢复。
        if (Environment.GetEnvironmentVariable("FOLLOW_MOMO_DPI_AWARE") != "1") return;
        try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } // PER_MONITOR_AWARE_V2
        catch { try { SetProcessDPIAware(); } catch { } }
    }


    [STAThread]
    static void Main(string[] args)
    {
        EnableDpi();
        try { SetCurrentProcessExplicitAppUserModelID("GenMiaoZou.CatPaw"); } catch { }
        Log.Init();
        if (args.Length >= 1 && args[0] == "--selftest")
        {
            SelfTest.Run(args.Length >= 2 ? args[1] : ".");
            return;
        }
        bool created;
        using (var mutex = new Mutex(true, "EacSpotlightNativeTool", out created))
        {
            if (!created)
            {
                BringExistingToFront();
                return;
            }
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                Log.Write("未处理异常：" + e.Exception);
                MessageBox.Show("程序出错了，详情已写入 运行日志.txt。\r\n\r\n" + e.Exception.Message, "跟喵走", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            EnsureStartupRegistered();
            var controller = new Controller(args);
            Application.Run(controller.Panel);
        }
    }

    const string StartupRunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    internal static bool IsStartupRegistered()
    {
        try
        {
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(StartupRunKey))
            {
                if (key == null) return false;
                object v = key.GetValue("FollowMomo");
                return v != null && string.Equals(v.ToString(), "\"" + Application.ExecutablePath + "\"",
                    StringComparison.OrdinalIgnoreCase);
            }
        }
        catch { return false; }
    }

    internal static void SetStartupRegistered(bool on)
    {
        try
        {
            using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(StartupRunKey))
            {
                if (key == null) return;
                if (on) key.SetValue("FollowMomo", "\"" + Application.ExecutablePath + "\"", Microsoft.Win32.RegistryValueKind.String);
                else key.DeleteValue("FollowMomo", false);
            }
        }
        catch (Exception ex) { Log.Write("设置开机自启动失败：" + ex.Message); }
    }

    static void EnsureStartupRegistered()
    {
        if (!IsStartupRegistered()) SetStartupRegistered(true);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint flags);

    static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

    internal static void KeepPanelTopmost(PanelForm panel)
    {
        if (panel == null || !panel.IsHandleCreated) return;
        try
        {
            if (!panel.Visible) return;
            panel.TopMost = true;
            panel.BringToFront();
            SetWindowPos(panel.Handle, HWND_TOPMOST, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
        }
        catch { }
    }

    [System.Runtime.InteropServices.DllImport("shell32.dll")]
    static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    internal static extern short GetAsyncKeyState(int vKey);

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern IntPtr FindWindow(string cls, string title);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool ShowWindow(IntPtr h, int cmd);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr h);

    // 重复双击时：把已经在运行的控制台拉到最前面，而不是只弹一个提示框
    static void BringExistingToFront()
    {
        try
        {
            var h = FindWindow(null, "跟喵走");
            if (h != IntPtr.Zero)
            {
                ShowWindow(h, 5);   // SW_SHOW
                ShowWindow(h, 9);   // SW_RESTORE
                SetForegroundWindow(h);
                return;
            }
        }
        catch { }
        try
        {
            MessageBox.Show("跟喵走已经在运行了（看右下角托盘图标）。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch { }
    }
    public static string ExeDir()
    {
        return Path.GetDirectoryName(Application.ExecutablePath);
    }
}

public class Controller
{
    public const string AppVersion = "0.1.0";
    public PanelForm Panel;

    Config config;
    Timeline timeline;
    readonly List<OverlayWindow> windows = new List<OverlayWindow>();
    string configPath;
    string defaultConfigPath;
    NotifyIcon tray;
    PlaybackExitButton playbackExit;
    ToolStripMenuItem trayOverlayItem, trayPauseItem, trayStartupItem;
    System.Windows.Forms.Timer trayClickTimer;
    Icon trayIcon;
    System.Windows.Forms.Timer trayPromoteTimer;
    int trayPromoteTries;
    System.Windows.Forms.Timer timer;
    System.Windows.Forms.Timer recPrevTimer;
    readonly Stopwatch clock = new Stopwatch();
    double startAt;
    double pausedAt;
    bool paused;
    bool stopped;
    bool previewMode;
    bool escPollingDown;
    System.Threading.Timer escWatch;
    volatile bool escWatchOn;
    int escWatchDown;
    bool interactive;
    bool overlayVisible = true;
    bool loop = true;
    int currentStep = -1;
    int lastStateCount = -1;
    bool dirty = true;
    double lastPanelAt;
    List<StepRow> rows = new List<StepRow>();
    readonly Dictionary<int, Action> hotkeys = new Dictionary<int, Action>();

    const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4;
    const int HK_INTERACTIVE = 1, HK_RESTART = 2, HK_PANEL = 3, HK_QUIT = 4, HK_PLAY = 5, HK_ESC = 6, HK_RECORD = 7, HK_REC_MARK = 8;
    const uint VK_ESCAPE = 0x1B;

    public Controller(string[] args)
    {
        configPath = ResolveConfig(args);
        Panel = new PanelForm();
        Panel.AutoScaleMode = AutoScaleMode.None;
        Panel.Command += OnCommand;
        Panel.StepClicked += OnStepClicked;
        Panel.EditRequested += OnEditRequested;
        Panel.DeleteRequested += OnDeleteRequested;
        Panel.ReorderRequested += OnReorderRequested;
        Panel.TextEdited += OnTextEdited;
        Panel.TimeEditRequested += OnTimeEditRequested;
        Panel.CopyRequested += CopyStep;
        Panel.AddRequested += OnAddRequested;
        Panel.UndoRequested += Undo;
        Panel.RedoRequested += Redo;
        Panel.ResetRequested += ResetDefaults;
        Panel.QuitRequested += Quit;
        Panel.SaveRequested += delegate { SaveSteps("已保存", false); };
        Panel.AutoSaveRequested += AutoSaveBeforeSwitch;
        Panel.HistoryResetRequested += ResetHistoryToCurrent;
        Panel.DataRowsSaveRequested += SaveCurrentDataRows;
        Panel.DataRowsManualSaveRequested += SaveCurrentDataRowsManual;
        Panel.DataRowsReloadRequested += LoadCurrentDataRows;
        Panel.LibraryUndoRequested += LibraryUndo;
        Panel.LibrarySortChanged += SaveLibrarySort;
        Panel.LibraryCopyShortcutRequested += CopyLibraryShortcut;
        Panel.LibraryCutShortcutRequested += CutLibraryShortcut;
        Panel.LibraryPasteShortcutRequested += PasteLibraryShortcut;
        Panel.StepCopyShortcutRequested += CopyStepShortcut;
        Panel.StepCutShortcutRequested += CutStepShortcut;
        Panel.StepPasteShortcutRequested += PasteStepShortcut;
        Panel.LibraryRedoRequested += LibraryRedo;
        Panel.RecordRequested += StartRecording;
        Panel.StopRecordingRequested += () => { if (recording && recordingForm != null) recordingForm.StopNow(); };
        Panel.LibraryRequested += ToggleLibrary;
        Panel.LibraryNewRequested += NewTimeline;
        Panel.LibraryOpenRequested += OpenTimelineByName;
        Panel.FootprintExportRequested += ExportFootprintPreset;
        Panel.FootprintImportRequested += ImportFootprintPreset;
        Panel.LibraryDeleteRequested += DeleteTimelinePrompt;
        Panel.LibraryPinRequested += PinTimeline;
        Panel.LibraryCopyRequested += CopyTimeline;
        Panel.LibraryBatchDeleteRequested += BatchDeleteFootprints;
        Panel.LibraryRenameTextRequested += RenameTimelineTo;
        Panel.StepBatchDeleteRequested += BatchDeleteSteps;
        Panel.StepBatchTimeRequested += BatchEditStepTimes;
        Panel.StepBatchMoveRequested += BatchMoveSteps;
        Panel.LibraryCoverFileRequested += SetCoverFromFile;
        Panel.LibraryCoverScreenRequested += SetCoverFromScreen;
        Panel.LibraryResetCoverRequested += ResetCoverToDefault;
        Panel.HotkeyPressed += OnHotkey;
        Panel.HandleCreated += OnPanelHandleCreated;
        Panel.FormClosed += (s, e) => { DisposeTray(); };
        Panel.Shown += (s, e) =>
        {
            // 等主窗体显示、消息泵启动后再创建/刷新托盘图标，
            // 避免在 Application.Run 之前创建时 Windows 不注册图标
            try
            {
                if (tray == null) BuildTray();
                else
                {
                    tray.Visible = false;
                    Application.DoEvents();
                    tray.Visible = true;
                }
                UpdateTrayMenu(true);
                ScheduleTrayPromotion();
            }
            catch { }
        };
        Panel.CreateControl();
        Program.EscTarget = Panel;

        defaultConfigPath = configPath;
        bool explicitFile = false;
        foreach (var a in args) { if (!a.StartsWith("--") && File.Exists(a)) { explicitFile = true; break; } }
        if (explicitFile)
        {
            LoadEverything();
        }
        else
        {
            // 启动先不加载任何时间线：主面板空状态 + 直接打开右侧时间线库卡片面板
            config = new Config();
            timeline = new Timeline(config);
            rows = new List<StepRow>();
            loop = true;
            EnsureLibrary();
            SeedBuiltInExamples();
            MigrateLegacyDataSidecars();
            Panel.OpenLibrary(BuildLibraryItems());
            // 以当前编辑好的「默认设置」卡片作为启动默认配置
            string defaultCard = Path.Combine(LibraryDir, "【默认设置】.json");
            if (File.Exists(defaultCard))
            {
                Panel.RefreshLibrary(BuildLibraryItems(), "【默认设置】");
                OpenTimeline(defaultCard);
            }
            else
            {
                Panel.SetTimelineName("未选择大喵足迹");
            }
        }
        LoadLibrarySort();
        LoadPins();
        InitHistory();
        clock.Start();
        startAt = 0;

        timer = new System.Windows.Forms.Timer();
        timer.Interval = 33;
        timer.Tick += (s, e) => Tick();
        timer.Start();

        // 后台轮询 Esc：不依赖窗体焦点/键盘钩子，播放期间始终有效
        escWatch = new System.Threading.Timer(EscWatchTick, null, 200, 80);

        Program.EscAction = StopPlayback;
        Program.InstallEscHook();
        Application.ApplicationExit += (s, e) => Cleanup();
        // 位置由 PanelForm 自己居中，这里不再覆盖
        // 面板显示；设置环境变量 SPOTLIGHT_NO_PANEL=1 可只显示蒙层
        if (Environment.GetEnvironmentVariable("SPOTLIGHT_NO_PANEL") == "1") Panel.Hide();
        // 启动后不自动播放：先停在"暂停"状态、蒙层收起，用户按 ▶ 才开始
        paused = true;
        pausedAt = 0;
        dirty = false;
        SetOverlayVisible(false);
        UpdatePanel(true);
        Log.Write("启动完成（未自动播放）：steps=" + config.Steps.Count + " total=" + config.TotalDuration + "ms loop=" + loop);
        Log.Write("配置文件：" + configPath + (string.IsNullOrEmpty(config.Error) ? "" : "  错误：" + config.Error));
    }

    static string ResolveConfig(string[] args)
    {
        foreach (var a in args)
        {
            if (!a.StartsWith("--") && File.Exists(a)) return Path.GetFullPath(a);
        }
        string def = Path.Combine(Program.ExeDir(), "config", "spotlight.json");
        return def;
    }

    void LoadEverything()
    {
        config = ConfigLoader.Load(configPath);
        try { Panel.SetTimelineName(Path.GetFileNameWithoutExtension(configPath)); } catch { }
        timeline = new Timeline(config);
        loop = config.Loop;
        rows = new List<StepRow>();
        foreach (var s in config.Steps)
        {
            var row = new StepRow();
            row.Text = config.PreviewOf(s);
            row.At = config.StartDelay + s.At;
            row.Duration = s.Duration;
            row.Gap = Math.Max(0, s.Gap);
            rows.Add(row);
        }
        if (windows.Count == 0)
        {
            BuildWindows();
        }
        else
        {
            // 保存/重载时只更新定时线，不重建全屏窗口（重建会偶发已释放对象异常）
            foreach (var w in windows) { w.Timeline = timeline; w.SetLayerVisible(overlayVisible); }
        }
    }

    void BuildWindows()
    {
        foreach (var w in windows) { try { w.Dispose(); } catch { } }
        windows.Clear();
        var screens = Screen.AllScreens;
        Log.Write("屏幕数量=" + screens.Length);
        for (int i = 0; i < screens.Length; i++)
        {
            var win = new OverlayWindow(screens[i], i, timeline);
            windows.Add(win);
        }
        foreach (var w in windows)
        {
            w.SetInteractive(interactive);
            w.SetLayerVisible(overlayVisible);
            Log.Write(w.Describe());
        }
        dirty = true;
    }

    void Rebuild()
    {
        LoadEverything();
        dirty = true;
        currentStep = -1;
        // 保存/重载后保持"暂停"，不自动开始播放
        paused = true;
        pausedAt = 0;
        startAt = 0;
        lastStateCount = -1;
        UpdatePanel(true);
    }

    double Now()
    {
        return paused ? pausedAt : clock.Elapsed.TotalMilliseconds - startAt;
    }

    void Tick()
    {
        if (timeline == null) return;
        // 暂停且没有待处理变化时，整段什么都不做（连面板都不刷），彻底避免闪烁
        if (paused && !dirty) return;

        // 播放时轮询 Esc：即使系统键盘钩子/热键失效也能停止并恢复窗口
        if (!paused)
        {
            bool down = (Program.GetAsyncKeyState(0x1B) & 0x8000) != 0;
            if (down && !escPollingDown)
            {
                escPollingDown = true;
                Program.HandleEscape();
                return;
            }
            if (!down) escPollingDown = false;
        }
        else escPollingDown = false;

        double elapsed = clock.Elapsed.TotalMilliseconds - startAt;
        // 非循环播放：到结尾自动停止并显示主窗口
        if (!paused && !loop && config != null && config.TotalDuration > 0 && elapsed >= config.TotalDuration)
        {
            StopPlayback();
            return;
        }
        double t = paused ? pausedAt : timeline.Wrap(elapsed);

        var states = timeline.StatesAt(t);
        int n = states.Count;
        // 暂停时不要每帧重绘（全屏分层窗口每帧都推一次会肉眼可见地闪）
        bool need;
        if (dirty) need = true;
        else if (!paused && n > 0) need = true;
        else need = n != lastStateCount;
        if (need)
        {
            foreach (var w in windows) w.Render(t);
            lastStateCount = n;
            dirty = false;
        }

        int idx = timeline.StepIndexAt(t);
        if (idx != currentStep)
        {
            // 切到新步骤时播放提示音（可在面板编辑器里换音效或关掉）
            if (idx >= 0 && idx < config.Steps.Count && overlayVisible) SoundCue.Play(config, config.Steps[idx]);
            currentStep = idx;
            dirty = true;
        }

        if (clock.Elapsed.TotalMilliseconds - lastPanelAt > 120)
        {
            lastPanelAt = clock.Elapsed.TotalMilliseconds;
            UpdatePanel(false);
        }
    }

    void UpdatePanel(bool force)
    {
        if (Panel == null || Panel.IsDisposed) return;
        var st = new ControllerState();
        st.Paused = paused;
        st.Stopped = stopped;
        st.OverlayVisible = overlayVisible;
        st.Loop = loop;
        st.Interactive = interactive;
        st.Preview = previewMode;
        st.Steps = rows;
        st.Current = currentStep;
        st.Total = config == null ? 0 : config.TotalDuration;
        st.Time = Math.Max(0, Math.Min(Now(), st.Total));
        if (currentStep >= 0 && currentStep < config.Steps.Count) st.StepText = config.PreviewOf(config.Steps[currentStep]);
        else st.StepText = "等待播放";
        st.Error = config == null ? "" : config.Error;
        st.Info = "配置：" + configPath + (overlayVisible ? "" : "（蒙层已隐藏）");
        Panel.UpdateState(st);
        UpdateTrayMenu(false);
    }

    void OnPanelHandleCreated(object sender, EventArgs e)
    {
        hotkeys.Clear();
        RegisterHotkey(HK_INTERACTIVE, MOD_CONTROL | MOD_SHIFT | MOD_ALT, (uint)'I', delegate { ToggleInteractive(); });
        RegisterHotkey(HK_RESTART, MOD_CONTROL | MOD_SHIFT | MOD_ALT, (uint)'R', delegate { Restart(); });
        RegisterHotkey(HK_PANEL, MOD_CONTROL | MOD_SHIFT | MOD_ALT, (uint)'P', delegate { TogglePanel(); });
        RegisterHotkey(HK_QUIT, MOD_CONTROL | MOD_SHIFT | MOD_ALT, (uint)'Q', delegate { Quit(); });
        RegisterHotkey(HK_PLAY, MOD_CONTROL | MOD_SHIFT | MOD_ALT, (uint)'S', delegate { TogglePlay(); });
        RegisterHotkey(HK_RECORD, MOD_CONTROL | MOD_SHIFT | MOD_ALT, (uint)'M', delegate {
            if (recording) { if (recordingForm != null) recordingForm.StopNow(); }
            else StartRecording(false);
        });
        // 单独一个 Esc：随时退出播放（程序留在托盘），程序退出后自动释放
        if (Program.RegisterHotKey(Panel.Handle, HK_ESC, 0, VK_ESCAPE))
        {
            hotkeys[HK_ESC] = delegate { Program.HandleEscape(); };
            Log.Write("Esc 退出播放快捷键已注册");
        }
        else Log.Write("Esc 快捷键注册失败（可能被其它程序占用）");
    }

    void RegisterHotkey(int id, uint mods, uint vk, Action action)
    {
        if (!Program.RegisterHotKey(Panel.Handle, id, mods, vk))
        {
            Log.Write("快捷键注册失败 id=" + id);
            return;
        }
        hotkeys[id] = action;
        Log.Write("快捷键注册成功 id=" + id);
    }

    void OnHotkey(int id)
    {
        Action action;
        if (hotkeys.TryGetValue(id, out action)) action();
    }

    // ---------------- 录制的标记热键（不依赖低级钩子，焦点/完整性无关） ----------------
    ushort MarkVk()
    {
        string name = Environment.GetEnvironmentVariable("FOLLOW_MOMO_MARK_KEY");
        if (string.IsNullOrEmpty(name)) name = "F7";
        name = name.Trim().ToUpperInvariant();
        if (name == "ESC" || name == "ESCAPE") return 0x1B;
        if (name == "SPACE") return 0x20;
        if (name.StartsWith("F"))
        {
            int n;
            if (int.TryParse(name.Substring(1), out n) && n >= 1 && n <= 24) return (ushort)(0x6F + n);
        }
        return 0x76; // 默认 F7
    }

    void RegisterRecordingMarkHotkey()
    {
        try
        {
            ushort vk = MarkVk();
            Program.UnregisterHotKey(Panel.Handle, HK_REC_MARK);
            if (Program.RegisterHotKey(Panel.Handle, HK_REC_MARK, 0, vk))
            {
                hotkeys[HK_REC_MARK] = delegate
                {
                    if (recording && recordingForm != null) recordingForm.MarkFromHotkey();
                };
                Log.Write("录制标记热键已注册：VK=0x" + vk.ToString("X2") + "（默认 F7=0x76，可用 FOLLOW_MOMO_MARK_KEY 修改）");
            }
            else
            {
                Log.Write("录制标记热键注册失败（可能被占用）：VK=0x" + vk.ToString("X2") + "，将仅依赖键盘钩子");
            }
        }
        catch (Exception ex) { Log.Write("录制标记热键异常：" + ex.Message); }
    }

    void UnregisterRecordingMarkHotkey()
    {
        try { if (Panel != null && Panel.IsHandleCreated) Program.UnregisterHotKey(Panel.Handle, HK_REC_MARK); } catch { }
        hotkeys.Remove(HK_REC_MARK);
    }

    void OnCommand(string command)
    {
        if (command.StartsWith("jump:"))
        {
            int idx;
            if (int.TryParse(command.Substring(5), out idx)) PreviewStep(idx);
            return;
        }
        switch (command)
        {
            case "toggle-play": TogglePlay(); break;
            case "restart": Restart(); break;
            case "prev": PreviewStep(Math.Max(0, currentStep - 1)); break;
            case "next": PreviewStep(Math.Min(config.Steps.Count - 1, currentStep < 0 ? 0 : currentStep + 1)); break;
            case "overlay-on": SetOverlayVisible(true); break;
            case "overlay-off": SetOverlayVisible(false); break;
            case "loop-on": loop = true; config.Loop = true; dirty = true; UpdatePanel(true); break;
            case "loop-off": loop = false; config.Loop = false; dirty = true; UpdatePanel(true); break;
            case "reload": ReloadConfig(); break;
            case "stop": StopPlayback(); break;
            case "clear-footprint":
                    SaveHistoryForCurrentPath();
                    configPath = "";
                    history.Clear(); historyPos = -1; historyFloor = 0;
                    Panel.SetDataContextKey("");
                    config = new Config();
                    timeline = new Timeline(config);
                    rows = new List<StepRow>();
                    currentStep = -1;
                    previewMode = false;
                    pausedAt = -1;
                    paused = true;
                    lastStateCount = -1;
                    SetOverlayVisible(false);
                    UpdatePanel(true);
                    UpdateHistoryButtons();
                    break;
                case "clear-selection":
                    currentStep = -1;
                    previewMode = false;
                    pausedAt = -1;          // 防止 Tick 按 pausedAt 又把当前喵步恢复成选中
                    lastStateCount = -1;
                    SetOverlayVisible(false);
                    UpdatePanel(true);
                    break;
            case "undo": Undo(); break;
            case "redo": Redo(); break;
            case "reset": ResetDefaults(); break;
            case "quit": Quit(); break;
        }
        dirty = true;
        UpdatePanel(true);
    }

    void TogglePlay()
    {
        if (config == null || config.Steps.Count == 0)
        {
            Panel.ShowToast("还没有喵步，先新增一步");
            return;
        }
        if (paused)
        {
            // 先隐藏面板再显示蒙层，避免“面板 → 蒙层 → 面板消失”的闪烁
            EnsureTrayVisible();
            Panel.Hide();
            if (!overlayVisible) SetOverlayVisible(true);
            if (previewMode) { pausedAt = 0; previewMode = false; }
            startAt = clock.Elapsed.TotalMilliseconds - pausedAt;
            paused = false;
            stopped = false;
            previewMode = false;
            dirty = true;
            lastStateCount = -1;
            escWatchOn = true;
            ShowPlaybackExit();
        }
        else
        {
            pausedAt = Now();
            paused = true;
            escWatchOn = false;
            HidePlaybackExit();
            Panel.Show();
            Panel.BringToFront();
        }
        // 暂停时不标脏，避免整屏重绘造成闪现；继续播放后下一帧自然会画
        UpdatePanel(true);
    }

    void Restart()
    {
        if (config == null || config.Steps.Count == 0)
        {
            Panel.ShowToast("还没有喵步，先新增一步");
            return;
        }
        startAt = clock.Elapsed.TotalMilliseconds;
        paused = false;
        pausedAt = 0;
        dirty = true;
        lastStateCount = -1;
        escWatchOn = true;
        EnsureTrayVisible();
        Panel.Hide();
        if (!overlayVisible) SetOverlayVisible(true);
        foreach (var w in windows) w.RenderOnce();
        ShowPlaybackExit();
        UpdatePanel(true);
    }

    // 点击时间线/上一步/下一步：只"预览"这一步，不自动开始播放
    void PreviewStep(int index)
    {
        if (index < 0 || index >= config.Steps.Count) return;
        double start = timeline.StartOfStep(index);
        double t = start + Math.Min(600.0, Math.Max(60.0, config.Steps[index].Duration / 3.0));
        pausedAt = t;
        paused = true;
        stopped = false;
        previewMode = true;
        if (!overlayVisible) SetOverlayVisible(true);
        currentStep = index;
        dirty = true;
        lastStateCount = -1;
        UpdatePanel(true);
    }

    // ---------- 撤销 / 重做 / 恢复默认 ----------
    readonly List<string> history = new List<string>();
    int historyPos = -1;
    int historyFloor = 0;
    class TimelineHistoryState
    {
        public List<string> Items = new List<string>();
        public int Pos = -1;
        public int Floor = 0;
    }
    readonly Dictionary<string, TimelineHistoryState> historyByPath =
        new Dictionary<string, TimelineHistoryState>(StringComparer.OrdinalIgnoreCase);
    string clipFootprint;
    bool clipFootprintCut;
    StepDef clipStep;   // 打开当前足迹/界面时的状态，不允许撤销到它之前
    readonly Stack<string[]> renameUndo = new Stack<string[]>();
    readonly Stack<string[]> renameRedo = new Stack<string[]>();

    void InitHistory()
    {
        LoadHistoryForPath(configPath);
        if (history.Count == 0)
        {
            try { if (File.Exists(configPath)) PushHistory(File.ReadAllText(configPath)); } catch { }
        }
        UpdateHistoryButtons();
    }

    void SaveHistoryForCurrentPath()
    {
        string key = configPath ?? "";
        if (string.IsNullOrEmpty(key)) return;
        var state = new TimelineHistoryState();
        state.Items.AddRange(history);
        state.Pos = historyPos;
        state.Floor = historyFloor;
        historyByPath[key] = state;
    }

    void LoadHistoryForPath(string path)
    {
        string key = path ?? "";
        history.Clear();
        historyPos = -1;
        historyFloor = 0;
        TimelineHistoryState state;
        if (historyByPath.TryGetValue(key, out state))
        {
            history.AddRange(state.Items);
            historyPos = state.Pos;
            historyFloor = state.Floor;
        }
    }

    void ClearHistoryForCurrentPath()
    {
        string key = configPath ?? "";
        if (!string.IsNullOrEmpty(key)) historyByPath.Remove(key);
        history.Clear();
        historyPos = -1;
        historyFloor = 0;
    }

    void PushHistory(string content)
    {
        if (historyPos < history.Count - 1)
            history.RemoveRange(historyPos + 1, history.Count - historyPos - 1);
        history.Add(content);
        historyPos = history.Count - 1;
        if (history.Count > 40) { history.RemoveAt(0); historyPos--; }
        UpdateHistoryButtons();
    }

    void PushHistoryIfChanged(string content)
    {
        if (historyPos >= 0 && historyPos < history.Count && history[historyPos] == content) return;
        PushHistory(content);
    }

    void UpdateHistoryButtons()
    {
        if (Panel == null || Panel.IsDisposed) return;
        Panel.SetHistoryState(historyPos > historyFloor, historyPos >= 0 && historyPos < history.Count - 1);
    }

    void Undo()
    {
        if (historyPos <= historyFloor) { Panel.ShowToast("没有可撤销的喵步操作"); return; }
        historyPos--;
        ApplySnapshot(history[historyPos], "已撤销");
    }

    void Redo()
    {
        if (historyPos >= history.Count - 1) { Panel.ShowToast("没有可重做的喵步操作"); return; }
        historyPos++;
        ApplySnapshot(history[historyPos], "已重做");
    }

    void NoteRename(string oldName, string newName)
    {
        renameUndo.Push(new string[] { oldName, newName });
        renameRedo.Clear();
        Panel.SetLibraryHistoryState(renameUndo.Count > 0, renameRedo.Count > 0);
    }

    void LibraryUndo()
    {
        if (renameUndo.Count == 0) { Panel.ShowLibraryToast("没有可撤销的大喵足迹操作"); return; }
        var pair = renameUndo.Pop();
        bool ok;
        if (pair[0] == "__new__") ok = DeleteFootprintForUndo(pair[1]);
        else if (pair[0] == "__delete__") ok = RestoreDeletedFootprint(pair);
        else ok = ApplyRename(pair[1], pair[0]);
        if (ok)
        {
            renameRedo.Push(pair);
            Panel.SetLibraryHistoryState(renameUndo.Count > 0, renameRedo.Count > 0);
            Panel.ShowLibraryToast(pair[0] == "__new__" ? "已撤销新建足迹"
                : pair[0] == "__delete__" ? "已撤销删除足迹" : "已撤销重命名");
        }
    }

    void LibraryRedo()
    {
        if (renameRedo.Count == 0) { Panel.ShowLibraryToast("没有可恢复的大喵足迹操作"); return; }
        var pair = renameRedo.Pop();
        bool ok;
        if (pair[0] == "__new__") ok = RecreateFootprint(pair[1], pair.Length > 2 ? pair[2] : "");
        else if (pair[0] == "__delete__") ok = DeleteFootprintForUndo(pair[1]);
        else ok = ApplyRename(pair[0], pair[1]);
        if (ok)
        {
            renameUndo.Push(pair);
            Panel.SetLibraryHistoryState(renameUndo.Count > 0, renameRedo.Count > 0);
            Panel.ShowLibraryToast(pair[0] == "__new__" ? "已恢复新建足迹"
                : pair[0] == "__delete__" ? "已恢复删除足迹" : "已恢复重命名");
        }
    }

    void NoteNewFootprint(string name, string content)
    {
        renameUndo.Push(new string[] { "__new__", name, content });
        renameRedo.Clear();
        Panel.SetLibraryHistoryState(renameUndo.Count > 0, renameRedo.Count > 0);
    }

    void NoteDeletedFootprint(string name, string content, bool pinnedCard, string coverBase64)
    {
        renameUndo.Push(new string[] { "__delete__", name, content, pinnedCard ? "1" : "0", coverBase64 ?? "" });
        renameRedo.Clear();
        Panel.SetLibraryHistoryState(renameUndo.Count > 0, renameRedo.Count > 0);
    }

    bool RestoreDeletedFootprint(string[] a)
    {
        try
        {
            if (a.Length < 3) return false;
            EnsureLibrary();
            string name = a[1];
            string path = Path.Combine(LibraryDir, name + ".json");
            if (File.Exists(path)) return false;
            File.WriteAllText(path, a[2], new System.Text.UTF8Encoding(true));
            if (a.Length > 4 && !string.IsNullOrEmpty(a[4]))
                File.WriteAllBytes(Path.Combine(CoversDir, name + ".png"), Convert.FromBase64String(a[4]));
            if (a.Length > 3 && a[3] == "1") { pinned.Add(name); PinTimelineSave(); }
            RefreshLibrary();
            return true;
        }
        catch (Exception ex) { Log.Write("撤销删除足迹失败：" + ex.Message); return false; }
    }

    bool DeleteFootprintForUndo(string name)
    {
        try
        {
            string path = Path.Combine(LibraryDir, name + ".json");
            if (!File.Exists(path)) return false;
            bool isCurrent = string.Equals(configPath, path, StringComparison.OrdinalIgnoreCase);
            if (isCurrent) configPath = "";
            File.Delete(path);
            try { File.Delete(Path.Combine(CoversDir, name + ".png")); } catch { }
            pinned.Remove(name); PinTimelineSave();
            if (isCurrent)
            {
                string first = null;
                try { var fs = Directory.GetFiles(LibraryDir, "*.json"); if (fs.Length > 0) { Array.Sort(fs); first = fs[0]; } } catch { }
                if (first != null) OpenTimeline(first);
                else
                {
                    configPath = "";
                    config = new Config();
                    timeline = new Timeline(config);
                    currentStep = -1;
                    SetOverlayVisible(false);
                    UpdatePanel(true);
                }
            }
            RefreshLibrary();
            return true;
        }
        catch (Exception ex) { Log.Write("撤销新建失败：" + ex.Message); return false; }
    }

    bool RecreateFootprint(string name, string content)
    {
        try
        {
            EnsureLibrary();
            File.WriteAllText(Path.Combine(LibraryDir, name + ".json"), content, new System.Text.UTF8Encoding(true));
            RefreshLibrary();
            return true;
        }
        catch (Exception ex) { Log.Write("恢复新建失败：" + ex.Message); return false; }
    }

    bool ApplyRename(string from, string to)
    {
        try
        {
            string oldPath = Path.Combine(LibraryDir, from + ".json");
            string newPath = Path.Combine(LibraryDir, to + ".json");
            if (!File.Exists(oldPath) || File.Exists(newPath)) return false;
            File.Move(oldPath, newPath);
            try { string oc = Path.Combine(CoversDir, from + ".png"); if (File.Exists(oc)) File.Move(oc, Path.Combine(CoversDir, to + ".png")); } catch { }
            if (pinned.Remove(from)) pinned.Add(to);
            PinTimelineSave();
            if (string.Equals(configPath, oldPath, StringComparison.OrdinalIgnoreCase)) configPath = newPath;
            Panel.RenameLibraryItemInPlace(from, to);
            if (configPath.Length > 0) Panel.SetTimelineName(Path.GetFileNameWithoutExtension(configPath));
            Panel.SetLibraryHistoryState(renameUndo.Count > 0, renameRedo.Count > 0);
            return true;
        }
        catch (Exception ex) { Log.Write("重命名撤销失败：" + ex); return false; }
    }

    void ApplySnapshot(string content, string message)
    {
        try
        {
            File.WriteAllText(configPath, content, new System.Text.UTF8Encoding(true));
            Rebuild();
            Log.Write(message + "（历史位置 " + historyPos + "/" + (history.Count - 1) + "）");
            try { Panel.ShowToast(message); } catch { }
        }
        catch (Exception ex) { Log.Write(message + "失败：" + ex.Message); }
        UpdateHistoryButtons();
    }

    Config LoadResetSource(out string sourceName)
    {
        string dir = Path.Combine(Program.ExeDir(), "samples", "library");
        string current = Path.GetFileNameWithoutExtension(configPath ?? "");
        string[] own = { "【示例】流连风光_实况版", "【示例】流连风光_联机版" };
        bool useOwn = false;
        foreach (var n in own) if (string.Equals(current, n, StringComparison.OrdinalIgnoreCase)) useOwn = true;
        sourceName = useOwn ? current : "【示例】快速上手";
        string file = Path.Combine(dir, sourceName + ".json");
        if (File.Exists(file))
        {
            var cfg = ConfigLoader.Load(file);
            if (cfg != null && string.IsNullOrEmpty(cfg.Error)) return cfg;
        }
        sourceName = "内置默认配置";
        return DefaultConfig.Build();
    }

    void ResetDefaults()
    {
        string sourceName;
        var def = LoadResetSource(out sourceName);
        if (MessageBox.Show("恢复为「" + sourceName + "」的初始配置？\r\n当前配置会先备份。", "恢复默认设置",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        try
        {
            if (string.IsNullOrEmpty(configPath)) return;
            ConfigWriter.Save(def, configPath);
            Rebuild();
            LoadCurrentDataRows();
            PushHistoryIfChanged(File.ReadAllText(configPath));
            Log.Write("已恢复默认设置：" + sourceName);
            try { Panel.ShowToast("已恢复为「" + sourceName + "」初始配置"); } catch { }
            PreviewStep(0);
        }
        catch (Exception ex) { Log.Write("恢复默认失败：" + ex.Message); }
        UpdatePanel(true);
    }


    void SetOverlayVisible(bool visible)
    {
        overlayVisible = visible;
        foreach (var w in windows) { try { w.SetLayerVisible(visible); } catch { } }
        if (visible && Panel != null)
        {
            Program.KeepPanelTopmost(Panel);
        }
        dirty = true;
    }

    void ToggleInteractive()
    {
        interactive = !interactive;
        foreach (var w in windows) { try { w.SetInteractive(interactive); } catch { } }
        dirty = true;
    }

    void TogglePanel()
    {
        if (Panel.Visible) Panel.Hide();
        else { Panel.Show(); Panel.BringToFront(); Panel.Activate(); }
    }

    void CopyLibraryShortcut()
    {
        string n = Panel.SelectedLibraryName;
        if (string.IsNullOrEmpty(n)) { Panel.ShowLibraryToast("请先选中一张大喵足迹"); return; }
        clipFootprint = n; clipFootprintCut = false;
        Panel.SetFootprintClipboardAvailable(true);
        Panel.ShowLibraryToast("已复制足迹「" + n + "」");
    }

    void CutLibraryShortcut()
    {
        string n = Panel.SelectedLibraryName;
        if (string.IsNullOrEmpty(n)) { Panel.ShowLibraryToast("请先选中一张大喵足迹"); return; }
        clipFootprint = n; clipFootprintCut = true;
        Panel.SetFootprintClipboardAvailable(true);
        Panel.ShowLibraryToast("已剪切足迹「" + n + "」");
    }

    void PasteLibraryShortcut()
    {
        if (string.IsNullOrEmpty(clipFootprint)) { Panel.ShowLibraryToast("没有可粘贴的大喵足迹"); return; }
        string src = clipFootprint;
        CopyTimeline(src);
        if (clipFootprintCut)
        {
            try
            {
                string p = Path.Combine(LibraryDir, src + ".json");
                if (File.Exists(p)) File.Delete(p);
                try { File.Delete(Path.Combine(CoversDir, src + ".png")); } catch { }
                pinned.Remove(src); PinTimelineSave();
                RefreshLibrary();
            }
            catch (Exception ex) { Log.Write("剪切粘贴删除原足迹失败：" + ex.Message); }
        }
        clipFootprint = null; clipFootprintCut = false;
        Panel.SetFootprintClipboardAvailable(false);
    }


    void CopyStepShortcut(int index)
    {
        if (config == null || index < 0 || index >= config.Steps.Count) { Panel.ShowToast("请先选中一个喵步"); return; }
        clipStep = CloneStep(config.Steps[index]);
        Panel.ShowToast("已复制喵步");
    }

    void CutStepShortcut(int index)
    {
        if (config == null || index < 0 || index >= config.Steps.Count) { Panel.ShowToast("请先选中一个喵步"); return; }
        clipStep = CloneStep(config.Steps[index]);
        config.Steps.RemoveAt(index);
        currentStep = -1; SetOverlayVisible(false);
        SaveSteps("已剪切喵步"); UpdatePanel(true);
        Panel.ShowToast("已剪切喵步");
    }

    void PasteStepShortcut()
    {
        if (clipStep == null || config == null) { Panel.ShowToast("没有可粘贴的喵步"); return; }
        int idx = currentStep >= 0 && currentStep < config.Steps.Count ? currentStep + 1 : config.Steps.Count;
        config.Steps.Insert(idx, CloneStep(clipStep));
        SaveSteps("已粘贴喵步");
        PreviewStep(idx);
        Panel.ShowToast("已粘贴喵步");
    }
    string LegacyDataPath(string cfgPath)
    {
        if (string.IsNullOrEmpty(cfgPath)) return null;
        string dir = Path.GetDirectoryName(cfgPath);
        return Path.Combine(dir, Path.GetFileNameWithoutExtension(cfgPath) + ".params.json");
    }

    void SaveCurrentDataRows()
    {
        try
        {
            if (config == null || string.IsNullOrEmpty(configPath) || Panel == null) return;
            var rows = Panel.ExportDataRows();
            if (rows == null) return;
            // 喵数直接写入卡片自己的配置文件，默默覆盖保存，不再产生额外文件
            config.DataRows = rows;
            config.HasDataRows = true;
            ConfigWriter.Save(config, configPath);
        }
        catch (Exception ex) { Log.Write("自动保存喵数失败：" + ex.Message); }
    }

    void SaveCurrentDataRowsManual()
    {
        SaveCurrentDataRows();
        try
        {
            string rel = configPath ?? "";
            string root = Program.ExeDir() + Path.DirectorySeparatorChar;
            if (rel.StartsWith(root, StringComparison.OrdinalIgnoreCase)) rel = rel.Substring(root.Length);
            Panel.ShowToast("已保存到：" + rel);
        }
        catch { }
    }

    void LoadCurrentDataRows()
    {
        try
        {
            if (config == null || Panel == null) return;
            Panel.SetDataContextKey(configPath);
            // 兼容旧版 .params.json：迁移进卡片配置后删除旧文件
            string legacy = LegacyDataPath(configPath);
            if (!config.HasDataRows && legacy != null && File.Exists(legacy))
            {
                var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
                var rows = ser.Deserialize<List<DataPanel.DataRow>>(File.ReadAllText(legacy, System.Text.Encoding.UTF8));
                if (rows != null)
                {
                    config.DataRows = rows;
                    config.HasDataRows = true;
                    Panel.LoadDataRows(rows);
                    ConfigWriter.Save(config, configPath);
                    try { File.Delete(legacy); } catch { }
                    return;
                }
            }
            if (config.HasDataRows)
            {
                Panel.LoadDataRows(config.DataRows);
                return;
            }
        }
        catch (Exception ex) { Log.Write("读取喵数失败：" + ex.Message); }
        // 旧配置没有喵数：按喵步数生成示例参数
        if (!string.IsNullOrEmpty(configPath)) UpdatePanel(true);
    }

    void MigrateLegacyDataSidecars()
    {
        try
        {
            foreach (var sidecar in Directory.GetFiles(LibraryDir, "*.params.json"))
            {
                string baseName = Path.GetFileNameWithoutExtension(sidecar);
                if (baseName.EndsWith(".params", StringComparison.OrdinalIgnoreCase))
                    baseName = baseName.Substring(0, baseName.Length - 7);
                string card = Path.Combine(LibraryDir, baseName + ".json");
                if (!File.Exists(card)) { try { File.Delete(sidecar); } catch { } continue; }
                var cfg = ConfigLoader.Load(card);
                if (cfg.HasDataRows || !string.IsNullOrEmpty(cfg.Error)) continue;
                var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
                var rows = ser.Deserialize<List<DataPanel.DataRow>>(File.ReadAllText(sidecar, System.Text.Encoding.UTF8));
                if (rows == null) continue;
                cfg.DataRows = rows;
                cfg.HasDataRows = true;
                ConfigWriter.Save(cfg, card);
                try { File.Delete(sidecar); } catch { }
            }
        }
        catch (Exception ex) { Log.Write("迁移旧喵数文件失败：" + ex.Message); }
    }

    void AutoSaveBeforeSwitch()
    {
        try
        {
            if (config != null && config.Steps.Count > 0 && !string.IsNullOrEmpty(configPath))
                SaveSteps("已自动保存", false);
        }
        catch { }
    }

    void ResetHistoryToCurrent()
    {
        if (history.Count == 0)
        {
            try
            {
                if (!string.IsNullOrEmpty(configPath) && File.Exists(configPath))
                {
                    history.Add(File.ReadAllText(configPath));
                    historyPos = 0;
                    historyFloor = 0;
                }
            }
            catch { }
        }
        UpdateHistoryButtons();
    }

    void ReloadConfig()
    {
        try
        {
            Rebuild();
            PreviewStep(Math.Max(0, Math.Min(currentStep, config.Steps.Count - 1)));
            Log.Write("配置已重新加载");
        }
        catch (Exception ex)
        {
            config.Error = "重载失败：" + ex.Message;
            Log.Write("重载失败：" + ex);
        }
    }

    // ---------- 步骤编辑（面板上的行内编辑 / 新增 / 删除 / 拖动排序） ----------
    void OnStepClicked(int index)
    {
        PreviewStep(index);
    }

    void OnEditRequested(int index)
    {
        EditStep(index);
    }

    void OnDeleteRequested(int index)
    {
        DeleteStep(index);
    }

    void OnAddRequested()
    {
        AddStep(currentStep);
    }

    void OnReorderRequested(int from, int to)
    {
        MoveStep(from, to);
    }

    void EditStep(int index)
    {
        if (BlockedByRecording()) return;
        if (index < 0 || index >= config.Steps.Count) index = 0;
        // 直接进入全屏选框：编辑期间隐藏蒙层，选框自己画实时预览，避免闪烁
        paused = true;
        SetOverlayVisible(false);
        dirty = false;
        try { Panel.EndTextEdit(); Panel.Hide(); } catch { }
        try
        {
            using (var dlg = new StepPickerForm(config.Steps[index], config))
            {
                if (dlg.ShowDialog(Panel) != DialogResult.OK || dlg.Result == null) return;
                config.Steps[index] = dlg.Result;
                SaveSteps("已保存第 " + (index + 1) + " 步");
                PreviewStep(index);
            }
        }
        catch (Exception ex)
        {
            Log.Write("打开喵步选框失败：" + ex);
            try { Panel.ShowToast("打开选框失败：" + ex.Message); } catch { }
        }
        finally
        {
            Panel.SuspendLayout();
            try
            {
                Panel.Show();
                Panel.BringToFront();
                UpdatePanel(true);
            }
            finally
            {
                Panel.ResumeLayout(false);
                Panel.PerformLayout();
            }
            Panel.Invalidate();
        }
    }

    void CopyStep(int index)
    {
        if (BlockedByRecording()) return;
        StopPlaybackIfRunning();
        try
        {
            if (BlockedByRecording()) return;
            if (index < 0 || index >= config.Steps.Count) return;
            var src = config.Steps[index];
            var copy = CloneStep(src);
            copy.Id = src.Id + "-copy-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            config.Steps.Insert(index + 1, copy);
            SaveSteps("已复制第 " + (index + 1) + " 步");
        }
        catch (Exception ex)
        {
            Log.Write("复制失败：" + ex);
            MessageBox.Show(Panel, "复制失败：" + ex.Message, "跟喵走", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
    static StepDef CloneStep(StepDef s)
    {
        var c = new StepDef();
        c.Id = s.Id + "-copy";
        c.Duration = s.Duration; c.Gap = s.Gap; c.At = s.At; c.AtExplicit = s.AtExplicit;
        c.Screen = s.Screen; c.Padding = s.Padding; c.MaskAlpha = s.MaskAlpha; c.MaskColor = s.MaskColor;
        c.Shape = new ShapeDef();
        if (s.Shape != null)
        {
            c.Shape.Type = s.Shape.Type; c.Shape.RawType = s.Shape.RawType; c.Shape.Relative = s.Shape.Relative;
            c.Shape.X = s.Shape.X; c.Shape.Y = s.Shape.Y; c.Shape.W = s.Shape.W; c.Shape.H = s.Shape.H; c.Shape.R = s.Shape.R;
            c.Shape.Points = s.Shape.Points == null ? null : (PointF[])s.Shape.Points.Clone();
        }
        c.Ring = new RingDef();
        if (s.Ring != null)
        {
            c.Ring.Enabled = s.Ring.Enabled; c.Ring.Color = s.Ring.Color; c.Ring.Width = s.Ring.Width;
            c.Ring.Glow = s.Ring.Glow; c.Ring.Animated = s.Ring.Animated; c.Ring.Style = s.Ring.Style; c.Ring.Dash = s.Ring.Dash;
        }
        c.Text = new TextDef();
        if (s.Text != null)
        {
            c.Text = new TextDef();
            c.Text.Content = s.Text.Content; c.Text.Position = s.Text.Position; c.Text.Gap = s.Text.Gap;
            c.Text.FontSize = s.Text.FontSize; c.Text.FontName = s.Text.FontName;
            c.Text.Color = s.Text.Color; c.Text.Background = s.Text.Background; c.Text.BackgroundAlpha = s.Text.BackgroundAlpha;
            c.Text.MaxWidth = s.Text.MaxWidth; c.Text.Align = s.Text.Align; c.Text.Bold = s.Text.Bold;
        }
        else c.Text = new TextDef();
        c.Blink = new BlinkDef();
        if (s.Blink != null)
        {
            c.Blink.Enabled = s.Blink.Enabled; c.Blink.Color = s.Blink.Color; c.Blink.Period = s.Blink.Period;
            c.Blink.MinAlpha = s.Blink.MinAlpha; c.Blink.Radius = s.Blink.Radius;
        }
        c.Slideshow = new SlideshowDef();
        if (s.Slideshow != null)
        {
            c.Slideshow.Items = s.Slideshow.Items == null ? null : new List<string>(s.Slideshow.Items);
            c.Slideshow.Interval = s.Slideshow.Interval;
        }
        c.Fade = new FadeDef();
        if (s.Fade != null) { c.Fade.In = s.Fade.In; c.Fade.Out = s.Fade.Out; }
        c.Sound = new SoundDef();
        if (s.Sound != null)
        {
            c.Sound.Enabled = s.Sound.Enabled; c.Sound.File = s.Sound.File; c.Sound.Freq = s.Sound.Freq;
            c.Sound.DurationMs = s.Sound.DurationMs; c.Sound.Volume = s.Sound.Volume;
        }
        return c;
    }

    void OnTextEdited(int index, string text)
    {
        if (index < 0 || index >= config.Steps.Count || string.IsNullOrEmpty(text)) return;
        config.Steps[index].Text.Content = text;
        SaveSteps("已修改第 " + (index + 1) + " 步文字");
        PreviewStep(index);
    }

    void OnTimeEditRequested(int index)
    {
        if (index < 0 || index >= config.Steps.Count) return;
        using (var dlg = new TimeEditForm(config.Steps[index].Duration, Math.Max(0, config.Steps[index].Gap), index,
            config.StartDelay, index == 0))
        {
            if (dlg.ShowDialog(Panel) != DialogResult.OK) return;
            config.Steps[index].Duration = dlg.DurationMs;
            config.Steps[index].Gap = dlg.GapMs;
            if (index == 0) config.StartDelay = Math.Max(0, dlg.StartDelayMs);
            SaveSteps("已修改第 " + (index + 1) + " 步时间");
            PreviewStep(index);
        }
    }

    void RenderLivePreview(StepDef step)
    {
        if (!overlayVisible) SetOverlayVisible(true);
        foreach (var w in windows) w.RenderLive(step);
    }

    // 把画面恢复成"当前暂停时刻"的样子（取消编辑时用）
    void RestoreView()
    {
        if (!overlayVisible) return;
        double t = paused ? pausedAt : Now();
        foreach (var w in windows) w.Render(t);
        dirty = false;
    }

    void MoveStep(int from, int to)
    {
        if (from < 0 || from >= config.Steps.Count) return;
        if (to < 0) to = 0;
        if (to > config.Steps.Count) to = config.Steps.Count;
        if (from == to) return;
        int pos = from < to ? to - 1 : to;
        if (pos < 0) pos = 0;
        if (pos >= config.Steps.Count) pos = config.Steps.Count - 1;
        if (pos == from) return;
        var step = config.Steps[from];
        config.Steps.RemoveAt(from);
        config.Steps.Insert(pos, step);
        SaveSteps("已调整步骤顺序（第 " + (from + 1) + " 步 → 第 " + (pos + 1) + " 位）");
        // 排序后不自动选中/预览被拖动的喵步
        currentStep = -1;
        previewMode = false;
        pausedAt = -1;
        lastStateCount = -1;
        SetOverlayVisible(false);
        UpdatePanel(true);
    }

    // Esc：停止播放，而不是直接杀掉程序
    void StopPlayback()
    {
        escWatchOn = false;
        HidePlaybackExit();
        if (paused && !overlayVisible)
        {
            Panel.Show(); Panel.BringToFront();
            return;
        }
        if (!paused) { pausedAt = Now(); paused = true; }
        stopped = true;
        previewMode = false;
        pausedAt = 0;   // 下次播放默认从头开始
        overlayVisible = false;
        currentStep = -1;
        dirty = true;
        Log.Write("Esc：退出播放（蒙层已隐藏，程序仍在运行；彻底退出请按 Ctrl+Shift+Alt+Q 或托盘退出）");

        // 先恢复主面板，再隐藏全屏蒙层；避免先隐藏蒙层时桌面闪一下，
        // 同时暂停布局并合并为一次重绘，减少恢复瞬间的掉帧感。
        Panel.SuspendLayout();
        try
        {
            Panel.Show();
            Panel.BringToFront();
            foreach (var w in windows) { try { w.SetLayerVisible(false); } catch { } }
            UpdatePanel(true);
        }
        finally
        {
            Panel.ResumeLayout(false);
            Panel.PerformLayout();
        }
        Panel.Invalidate();
    }

    void AddStep(int index)
    {
        if (BlockedByRecording()) return;
        StopPlaybackIfRunning();
        var s = new StepDef();
        s.Id = "step-" + (config.Steps.Count + 1);
        s.Duration = 1000;
        s.Gap = 1000;
        s.Shape = new ShapeDef();
        s.Shape.Relative = true;
        s.Shape.Type = ShapeType.Rect;
        s.Shape.RawType = "rect";
        s.Shape.X = 0.40f;
        s.Shape.Y = 0.35f;
        s.Shape.W = 0.20f;
        s.Shape.H = 0.20f;
        s.Shape.R = 0f;
        s.Text = new TextDef();
        s.Text.Content = "新的提示文字";
        s.Ring = new RingDef();
        s.Ring.Enabled = true;
        s.Ring.Width = 0.5f;
        s.Ring.Style = "solid";
        s.Ring.Dash = null;
        s.Blink = new BlinkDef();
        s.Blink.Enabled = true;
        s.Slideshow = new SlideshowDef();
        s.Fade = new FadeDef();
        // 新增的节点一律追加到时间线末尾，并立刻进入文字编辑状态；
        // 不自动打开选框预览（保持原有设置）
        int pos = config.Steps.Count;
        config.Steps.Add(s);
        SaveSteps("已新增一步");
        currentStep = pos;
        dirty = true;
        lastStateCount = -1;
        UpdatePanel(true);
        Panel.EditTextAt(pos);
    }

    void DeleteStep(int index)
    {
        if (BlockedByRecording()) return;
        StopPlaybackIfRunning();
        if (index < 0 || index >= config.Steps.Count) return;
        if (MessageBox.Show("确定删除第 " + (index + 1) + " 步？\r\n（原配置会备份为 spotlight.json.bak）", "确认删除",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        config.Steps.RemoveAt(index);
        SaveSteps("已删除第 " + (index + 1) + " 步");
        currentStep = -1;
        SetOverlayVisible(false);
        UpdatePanel(true);
    }

    void ShowPlaybackExit()
    {
        try
        {
            if (playbackExit == null || playbackExit.IsDisposed)
            {
                playbackExit = new PlaybackExitButton();
                playbackExit.Click += delegate { StopPlayback(); };
            }
            var wa = Screen.PrimaryScreen.WorkingArea;
            int size = playbackExit.Width;
            playbackExit.Location = new Point(wa.Right - size - 28, wa.Top + 28);
            playbackExit.Show();
            playbackExit.BringToFront();
        }
        catch { }
    }

    void HidePlaybackExit()
    {
        try { if (playbackExit != null && !playbackExit.IsDisposed) playbackExit.Hide(); } catch { }
    }

    void DisposePlaybackExit()
    {
        try { if (playbackExit != null) { playbackExit.Hide(); playbackExit.Dispose(); } } catch { }
        playbackExit = null;
    }

    void StopPlaybackIfRunning()
    {
        try { if (!paused || overlayVisible) StopPlayback(); } catch { }
    }
    bool BlockedByRecording()
    {
        if (!recording) return false;
        Panel.ShowToast("录制中，请先结束录制");
        return true;
    }
    bool recording;
    RecordingForm recordingForm;

    // ---------------- 时间线库（侧栏） ----------------
    string LibraryDir { get { return Path.Combine(Program.ExeDir(), "config", "library"); } }
    HashSet<string> pinned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    string CoversDir { get { return Path.Combine(LibraryDir, "covers"); } }
    string PresetsDir { get { return Path.Combine(Program.ExeDir(), "config", "presets"); } }

    void EnsureLibrary()
    {
        try { Directory.CreateDirectory(LibraryDir); Directory.CreateDirectory(CoversDir); } catch { }
    }

    // 空配置目录首次启动时，把程序自带的三个示例复制进去；封面只补缺失，已有用户数据绝不覆盖
    void SeedBuiltInExamples()
    {
        try
        {
            string seedDir = Path.Combine(Program.ExeDir(), "samples", "library");
            if (!Directory.Exists(seedDir)) return;
            if (Directory.GetFiles(LibraryDir, "*.json").Length == 0)
            {
                foreach (var f in Directory.GetFiles(seedDir, "*.json"))
                {
                    string dst = Path.Combine(LibraryDir, Path.GetFileName(f));
                    if (!File.Exists(dst)) File.Copy(f, dst);
                }
                Log.Write("已写入内置示例足迹");
            }
            string seedCovers = Path.Combine(seedDir, "covers");
            if (Directory.Exists(seedCovers))
            {
                Directory.CreateDirectory(CoversDir);
                foreach (var f in Directory.GetFiles(seedCovers, "*.png"))
                {
                    string dst = Path.Combine(CoversDir, Path.GetFileName(f));
                    if (!File.Exists(dst)) File.Copy(f, dst);
                }
            }
        }
        catch (Exception ex) { Log.Write("写入内置示例失败：" + ex.Message); }
    }

    string CreateBlankTimeline(string name)
    {
        EnsureLibrary();
        string path = Path.Combine(LibraryDir, name + ".json");
        if (File.Exists(path))
        {
            MessageBox.Show(Panel, "「" + name + "」已存在，换个名字吧。", "喵步库", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return null;
        }
        var cfg = new Config();
        cfg.StartDelay = 1000;
        cfg.Loop = true;
        cfg.Sound = new SoundDef { Enabled = true, Freq = 880, DurationMs = 120, Volume = 45 };
        var step = new StepDef();
        step.Id = "step-1";
        step.Duration = 1000;
        step.Gap = 1000;
        step.AtExplicit = false;
        step.Shape = new ShapeDef();
        step.Shape.Relative = true;
        step.Shape.Type = ShapeType.Rect;
        step.Shape.RawType = "rect";
        step.Shape.X = 0.4f; step.Shape.Y = 0.35f; step.Shape.W = 0.2f; step.Shape.H = 0.12f;
        step.Ring = new RingDef();
        step.Ring.Enabled = true;
        step.Ring.Width = 0.5f;
        step.Ring.Style = "solid";
        step.Ring.Color = Color.FromArgb(253, 245, 200);
        step.Text = new TextDef();
        step.Text.Content = "新的提示文字";
        step.Text.Position = "auto";
        step.Text.Gap = 16f;
        step.Text.FontSize = 16f;
        step.Text.MaxWidth = 460f;
        step.Blink = new BlinkDef();
        step.Blink.Enabled = true;
        step.Slideshow = new SlideshowDef();
        step.Fade = new FadeDef();
        step.Sound = new SoundDef();
        cfg.Steps.Add(step);
        cfg.TotalDuration = cfg.StartDelay + step.Duration;
        ConfigWriter.Save(cfg, path);
        return path;
    }
    void ToggleLibrary()
    {
        if (Panel.LibraryOpen) Panel.CloseLibraryPublic(); else ShowLibrary();
    }

    void ShowLibrary()
    {
        EnsureLibrary();
        Panel.OpenLibrary(BuildLibraryItems());
    }

    List<LibItem> BuildLibraryItems()
    {
        var list = new List<LibItem>();
        try
        {
            foreach (var f in Directory.GetFiles(LibraryDir, "*.json"))
            {
                if (f.EndsWith(".params.json", StringComparison.OrdinalIgnoreCase)) continue;
                var it = new LibItem();
                it.Name = Path.GetFileNameWithoutExtension(f);
                it.Path = f;
                it.Cover = Path.Combine(CoversDir, it.Name + ".png");
                int n = 0;
                try { n = ConfigLoader.Load(f).Steps.Count; } catch { }
                var writeTime = File.GetLastWriteTime(f);
                it.Timestamp = writeTime;
                it.Created = File.GetCreationTime(f);
                it.Info = (writeTime.Year == DateTime.Now.Year ? "" : writeTime.Year + "-") + writeTime.ToString("MM-dd HH:mm");
                it.Pinned = pinned.Contains(it.Name);
                list.Add(it);
            }
        }
        catch { }
        list.Sort((a, b) =>
        {
            if (a.Pinned != b.Pinned) return a.Pinned ? -1 : 1;
            return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        });
        return list;
    }

    void RefreshLibrary()
    {
        string cur = Path.GetFileNameWithoutExtension(configPath);
        Panel.RefreshLibrary(BuildLibraryItems(), cur);
    }

    // 导出一个足迹的参数代码，弹框展示，可一键复制
    void ExportFootprintPreset(string name)
    {
        try
        {
            string path = Path.Combine(LibraryDir, name + ".json");
            if (!File.Exists(path))
            {
                MessageBox.Show(Panel, "找不到这个足迹的配置文件。", "导出足迹参数", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
            string cfgText = StripJsonComments(File.ReadAllText(path));
            var cfgDict = ser.Deserialize<Dictionary<string, object>>(cfgText);
            if (cfgDict == null) throw new InvalidDataException("配置文件内容为空或格式不正确。");
            var dto = new Dictionary<string, object>();
            dto["format"] = "momo-footprint";
            dto["name"] = name;
            dto["config"] = cfgDict;
            // 封面不放进分享码：一张封面转成 Base64 会比配置本身大很多，
            // 需要封面的场合请单独发送图片。
            string shareCode = EncodeShareCode(ser.Serialize(dto));
            using (var dlg = new PresetCodeForm(true, "导出足迹参数"))
            {
                dlg.Code = shareCode;
                dlg.ShowDialog(Panel);
            }
        }
        catch (Exception ex)
        {
            Log.Write("导出足迹参数失败：" + ex);
            MessageBox.Show(Panel, "导出失败：" + ex.Message, "导出足迹参数", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    // 导入：用户粘贴参数代码，直接生成一张新足迹卡片
    void ImportFootprintPreset()
    {
        try
        {
            string code;
            using (var dlg = new PresetCodeForm(false, "导入足迹参数"))
            {
                if (dlg.ShowDialog(Panel) != DialogResult.OK) return;
                code = dlg.Code;
            }
            code = (code ?? "").Trim();
            if (code.StartsWith("```"))
            {
                int nl = code.IndexOf('\n');
                if (nl >= 0) code = code.Substring(nl + 1).Trim();
                if (code.EndsWith("```")) code = code.Substring(0, code.Length - 3).Trim();
            }

            if (code.StartsWith("momo1:", StringComparison.OrdinalIgnoreCase))
            {
                string decoded, decodeError;
                if (!TryDecodeShareCode(code, out decoded, out decodeError))
                    throw new InvalidDataException("足迹分享码无法解码：" + decodeError);
                code = decoded;
            }

            var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
            var dto = ser.Deserialize<Dictionary<string, object>>(code);
            if (dto == null) throw new InvalidDataException("内容不是有效的 JSON 代码。");
            object format; dto.TryGetValue("format", out format);
            string fmt = format == null ? "" : format.ToString();
            if (fmt != "momo-footprint" && fmt != "follow-momo-footprint")
                throw new InvalidDataException("不是「跟喵走」足迹参数代码（缺少 format 标记）。");

            object cfgObj; dto.TryGetValue("config", out cfgObj);
            if (cfgObj == null) throw new InvalidDataException("代码里没有足迹参数（config 为空）。");
            string configJson;
            var cfgDict = cfgObj as Dictionary<string, object>;
            if (cfgDict != null) configJson = ser.Serialize(cfgDict);
            else configJson = cfgObj.ToString();
            if (string.IsNullOrEmpty(configJson)) throw new InvalidDataException("代码里没有足迹参数（config 为空）。");

            string baseName = "导入足迹";
            object nameObj; dto.TryGetValue("name", out nameObj);
            if (nameObj != null && !string.IsNullOrEmpty(nameObj.ToString())) baseName = nameObj.ToString();

            // 先校验参数能否被正常解析（临时目录不可写时改用足迹目录）
            string tmp = null;
            Exception tmpEx = null;
            try
            {
                tmp = Path.Combine(Path.GetTempPath(), "momo_import_" + Guid.NewGuid().ToString("N") + ".json");
                File.WriteAllText(tmp, configJson, new System.Text.UTF8Encoding(true));
            }
            catch (Exception ex)
            {
                tmpEx = ex;
                try
                {
                    Directory.CreateDirectory(LibraryDir);
                    tmp = Path.Combine(LibraryDir, ".momo_probe_" + Guid.NewGuid().ToString("N") + ".json");
                    File.WriteAllText(tmp, configJson, new System.Text.UTF8Encoding(true));
                }
                catch (Exception ex2)
                {
                    throw new InvalidOperationException("无法创建用于校验的临时文件，可能是文件夹权限被限制。\r\n临时目录错误：" + ex.Message + "\r\n足迹目录错误：" + ex2.Message, ex2);
                }
            }
            Config probe = ConfigLoader.Load(tmp);
            try { File.Delete(tmp); } catch { }
            if (!string.IsNullOrEmpty(probe.Error))
                throw new InvalidDataException("足迹参数无法解析：" + probe.Error);

            string newName = UniquePresetName(baseName);
            try
            {
                Directory.CreateDirectory(LibraryDir);
                File.WriteAllText(Path.Combine(LibraryDir, newName + ".json"), configJson, new System.Text.UTF8Encoding(true));
            }
            catch (Exception writeEx)
            {
                // 名称/路径不可写时，退回时间戳名称，避免整次导入失败
                Log.Write("导入写入失败，尝试备用名称：" + writeEx.Message);
                string fallback = "导入足迹_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
                try
                {
                    File.WriteAllText(Path.Combine(LibraryDir, fallback + ".json"), configJson, new System.Text.UTF8Encoding(true));
                    newName = fallback;
                }
                catch (Exception ex2)
                {
                    throw new InvalidOperationException(
                        "无法写入足迹文件夹：\r\n" + LibraryDir +
                        "\r\n\r\n请检查该文件夹是否只读、是否被 Windows 安全中心“受控文件夹访问”拦截，" +
                        "或把程序放到有写入权限的目录后重试。\r\n\r\n原始错误：" + writeEx.Message + "\r\n备用写入错误：" + ex2.Message, writeEx);
                }
            }
            object coverObj; dto.TryGetValue("coverPng", out coverObj);
            if (coverObj != null && !string.IsNullOrEmpty(coverObj.ToString()))
            {
                try { Directory.CreateDirectory(CoversDir); File.WriteAllBytes(Path.Combine(CoversDir, newName + ".png"), Convert.FromBase64String(coverObj.ToString())); }
                catch (Exception ex) { Log.Write("导入封面失败：" + ex.Message); }
            }

            Panel.RefreshLibrary(BuildLibraryItems(), newName);
            Panel.ShowLibraryToast("已导入「" + newName + "」");
            Log.Write("已导入足迹参数代码：" + newName);
        }
        catch (Exception ex)
        {
            Log.Write("导入足迹参数失败：" + ex);
            MessageBox.Show(Panel, "导入失败：" + ex.Message, "导入足迹参数", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    // 配置文件允许以 // 开头的整行注释，转对象前先去掉
    static string StripJsonComments(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var sb = new System.Text.StringBuilder(text.Length);
        using (var reader = new System.IO.StringReader(text))
        {
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                if (line.TrimStart().StartsWith("//")) continue;
                sb.AppendLine(line);
            }
        }
        return sb.ToString().Trim();
    }

    // 简单 JSON 缩进，方便用户阅读/复制参数代码
    static string EncodeShareCode(string json)
    {
        byte[] raw = System.Text.Encoding.UTF8.GetBytes(json ?? "");
        using (var ms = new MemoryStream())
        {
            using (var z = new DeflateStream(ms, CompressionMode.Compress, true))
                z.Write(raw, 0, raw.Length);
            string b64 = Convert.ToBase64String(ms.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            return "momo1:" + b64;
        }
    }

    static bool TryDecodeShareCode(string code, out string json, out string error)
    {
        json = null;
        error = "";
        try
        {
            string b64 = code.Substring("momo1:".Length).Replace('-', '+').Replace('_', '/');
            int pad = (4 - b64.Length % 4) % 4;
            if (pad > 0) b64 = b64.PadRight(b64.Length + pad, '=');
            byte[] compressed = Convert.FromBase64String(b64);
            using (var input = new MemoryStream(compressed))
            using (var z = new DeflateStream(input, CompressionMode.Decompress))
            using (var output = new MemoryStream())
            {
                z.CopyTo(output);
                json = System.Text.Encoding.UTF8.GetString(output.ToArray());
            }
            return !string.IsNullOrEmpty(json);
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    static string PrettyJson(string s)
    {
        if (string.IsNullOrEmpty(s)) return s;
        var sb = new System.Text.StringBuilder(s.Length * 2);
        int indent = 0;
        bool inStr = false, esc = false;
        foreach (char c in s)
        {
            if (inStr)
            {
                sb.Append(c);
                if (esc) esc = false;
                else if (c == '\\') esc = true;
                else if (c == '"') inStr = false;
                continue;
            }
            switch (c)
            {
                case '"': inStr = true; sb.Append(c); break;
                case '{':
                case '[':
                    sb.Append(c); sb.Append('\n'); indent++; sb.Append(' ', indent * 2); break;
                case '}':
                case ']':
                    sb.Append('\n'); indent = Math.Max(0, indent - 1); sb.Append(' ', indent * 2); sb.Append(c); break;
                case ',':
                    sb.Append(c); sb.Append('\n'); sb.Append(' ', indent * 2); break;
                case ':':
                    sb.Append(": "); break;
                default:
                    if (!char.IsWhiteSpace(c)) sb.Append(c);
                    break;
            }
        }
        return sb.ToString();
    }

    static string SafePresetFileName(string name)
    {
        if (string.IsNullOrEmpty(name)) return "足迹预设";
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        name = name.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Trim();
        while (name.Length > 0 && (name.EndsWith(".") || name.EndsWith(" ")))
            name = name.Substring(0, name.Length - 1);
        if (name.Length > 40) name = name.Substring(0, 40).Trim();
        string[] reserved = { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };
        foreach (string r in reserved) if (string.Equals(name, r, StringComparison.OrdinalIgnoreCase)) name = "足迹_" + name;
        return name.Length == 0 ? "足迹预设" : name;
    }

    string UniquePresetName(string baseName)
    {
        baseName = SafePresetFileName(baseName).Trim();
        if (baseName.Length == 0) baseName = "导入足迹";
        string name = baseName;
        int n = 0;
        while (File.Exists(Path.Combine(LibraryDir, name + ".json")) || File.Exists(Path.Combine(CoversDir, name + ".png")))
        {
            n++;
            name = baseName + " · 导入" + (n == 1 ? "" : n.ToString());
        }
        return name;
    }

    void OpenTimeline(string path)
    {
        if (BlockedByRecording()) return;
        if (!File.Exists(path)) return;
        try
        {
            Panel.BeforeContextSwitch();
            SaveHistoryForCurrentPath();
            configPath = path;
            LoadHistoryForPath(configPath);
            Panel.SetDataContextKey(configPath);
            LoadEverything();
            paused = true;
            stopped = false;
            pausedAt = 0;
            previewMode = false;
            currentStep = -1;
            SetOverlayVisible(false);
            dirty = true;
            UpdatePanel(true);
            if (history.Count == 0) PushHistory(File.ReadAllText(configPath));
            Panel.AfterContextSwitch();
            Log.Write("已切换时间线：" + path);
        }
        catch (Exception ex) { MessageBox.Show(Panel, "打开喵步失败：" + ex.Message, "跟喵走", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }
    string NextFootprintName()
    {
        int max = 0;
        try
        {
            foreach (var f in Directory.GetFiles(LibraryDir, "*.json"))
            {
                string n = Path.GetFileNameWithoutExtension(f);
                if (!n.StartsWith("新足迹")) continue;
                int v;
                if (int.TryParse(n.Substring(3), out v) && v > max) max = v;
            }
        }
        catch { }
        return "新足迹" + (max + 1).ToString("00");
    }
    void NewTimeline()
    {
        if (BlockedByRecording()) return;
        string newName = NextFootprintName();
        string path = CreateBlankTimeline(newName);
        if (path == null) return;
        try
        {
            SaveHistoryForCurrentPath();
            configPath = path;
            LoadHistoryForPath(configPath);
            LoadEverything();
            paused = true; stopped = false; pausedAt = 0; previewMode = false;
            currentStep = -1;
            SetOverlayVisible(false);
            dirty = true;
            UpdatePanel(true);
            PushHistory(File.ReadAllText(configPath));
            ResetHistoryToCurrent();
            try { NoteNewFootprint(newName, File.ReadAllText(path)); } catch { }
            Log.Write("新建时间线：" + path);
            RefreshLibrary();
            Panel.ShowLibraryToast("已新建「" + newName + "」");
        }
        catch (Exception ex) { MessageBox.Show(Panel, "新建失败：" + ex.Message, "跟喵走", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    void OpenTimelineByName(string name)
    {
        OpenTimeline(Path.Combine(LibraryDir, name + ".json"));
    }

    void RenameTimelinePrompt(string name)
    {
        var f = new NamePromptForm("重命名时间线", name);
        if (f.ShowDialog(Panel) != DialogResult.OK) return;
        string finalName = f.Value;
        bool exceeded = false;
        using (var nf = new Font("Microsoft YaHei", 11f, FontStyle.Bold))
            finalName = LibraryPanel.FitTwoLines(finalName, 140, nf, out exceeded);
        if (exceeded)
            MessageBox.Show(Panel, "文字字数超出显示限度，请调整（已只保留前两行）。", "重命名", MessageBoxButtons.OK, MessageBoxIcon.Information);
        try
        {
            string oldPath = Path.Combine(LibraryDir, name + ".json");
            string newPath = Path.Combine(LibraryDir, finalName + ".json");
            if (File.Exists(newPath)) { MessageBox.Show(Panel, "「" + finalName + "」已存在。", "喵步库", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            File.Move(oldPath, newPath);
            try { File.Move(Path.Combine(CoversDir, name + ".png"), Path.Combine(CoversDir, finalName + ".png")); } catch { }
            if (string.Equals(configPath, oldPath, StringComparison.OrdinalIgnoreCase)) configPath = newPath;
            Panel.RenameLibraryItemInPlace(name, finalName);
            NoteRename(name, finalName);
            if (configPath.Length > 0) Panel.SetTimelineName(Path.GetFileNameWithoutExtension(configPath));
            Panel.ShowLibraryToast("已重命名为「" + finalName + "」");
        }
        catch (Exception ex) { MessageBox.Show(Panel, "重命名失败：" + ex.Message, "跟喵走", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    string SortFile { get { return Path.Combine(LibraryDir, "library-sort.txt"); } }

    void LoadLibrarySort()
    {
        LibraryPanel.SortMode mode = LibraryPanel.SortMode.ModifiedNewest;
        try
        {
            if (File.Exists(SortFile))
            {
                LibraryPanel.SortMode parsed;
                if (Enum.TryParse<LibraryPanel.SortMode>(File.ReadAllText(SortFile).Trim(), out parsed)) mode = parsed;
            }
        }
        catch { }
        try { Panel.SetLibrarySort(mode); } catch { }
    }

    void SaveLibrarySort(LibraryPanel.SortMode mode)
    {
        try { EnsureLibrary(); File.WriteAllText(SortFile, mode.ToString(), new System.Text.UTF8Encoding(false)); }
        catch { }
    }

    void LoadPins()
    {
        try
        {
            string f = Path.Combine(LibraryDir, "pinned.txt");
            if (File.Exists(f)) foreach (var l in File.ReadAllLines(f)) { var n = l.Trim(); if (n.Length > 0) pinned.Add(n); }
        }
        catch { }
    }

    void BatchDeleteFootprints(List<string> names)
    {
        if (names == null || names.Count == 0) return;
        var uniq = new List<string>();
        foreach (var n in names) if (!string.IsNullOrEmpty(n) && !uniq.Contains(n)) uniq.Add(n);
        bool includesCurrent = false;
        foreach (var n in uniq) if (string.Equals(Path.Combine(LibraryDir, n + ".json"), configPath, StringComparison.OrdinalIgnoreCase)) includesCurrent = true;
        string msg = "删除选中的 " + uniq.Count + " 个大喵足迹？" + (includesCurrent ? "\r\n其中包含当前正在使用的大喵足迹。" : "") + "\r\n删除后喵步/喵数界面将回到未选择状态。";
        if (MessageBox.Show(Panel, msg, "确认删除", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        try
        {
            foreach (var n in uniq)
            {
                string p = Path.Combine(LibraryDir, n + ".json");
                if (File.Exists(p))
                {
                    try
                    {
                        string content = File.ReadAllText(p);
                        string coverB64 = "";
                        string cover = Path.Combine(CoversDir, n + ".png");
                        if (File.Exists(cover)) coverB64 = Convert.ToBase64String(File.ReadAllBytes(cover));
                        NoteDeletedFootprint(n, content, pinned.Contains(n), coverB64);
                    }
                    catch { }
                    File.Delete(p);
                }
                try { File.Delete(Path.Combine(CoversDir, n + ".png")); } catch { }
                pinned.Remove(n);
            }
            PinTimelineSave();
            // 批量删除后：喵步/喵数统一回到空白、未选中的初始状态
            SaveHistoryForCurrentPath();
            config = new Config();
            configPath = "";
            history.Clear(); historyPos = -1; historyFloor = 0;
            timeline = new Timeline(config);
            rows = new List<StepRow>();
            loop = true;
            currentStep = -1;
            paused = true; stopped = false; pausedAt = 0;
            SetOverlayVisible(false);
            dirty = false;
            UpdatePanel(true);
            Panel.SetTimelineName("未选择大喵足迹");
            try { Panel.AfterContextSwitch(); } catch { }
            ResetHistoryToCurrent();
            Panel.RefreshLibrary(BuildLibraryItems(), null);
            Panel.ShowLibraryToast("已删除选中足迹");
        }
        catch (Exception ex) { MessageBox.Show(Panel, "批量删除失败：" + ex.Message, "跟喵走", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    void BatchMoveSteps(List<int> indices, int target)
    {
        if (BlockedByRecording()) return;
        StopPlaybackIfRunning();
        try
        {
            if (indices == null || indices.Count == 0) return;
            var sel = new List<int>();
            foreach (var i in indices) if (i >= 0 && i < config.Steps.Count && !sel.Contains(i)) sel.Add(i);
            sel.Sort();
            if (sel.Count < 2) return;
            var moving = new List<StepDef>();
            foreach (var i in sel) moving.Add(config.Steps[i]);
            int adjusted = target;
            foreach (var i in sel) if (i < target) adjusted--;
            for (int i = sel.Count - 1; i >= 0; i--) config.Steps.RemoveAt(sel[i]);
            adjusted = Math.Max(0, Math.Min(config.Steps.Count, adjusted));
            config.Steps.InsertRange(adjusted, moving);
            SaveSteps("已移动选中喵步");
            currentStep = -1; SetOverlayVisible(false); UpdatePanel(true);
        }
        catch (Exception ex) { Log.Write("批量移动失败：" + ex); }
    }
    void BatchEditStepTimes(List<int> list)
    {
        if (BlockedByRecording()) return;
        if (config == null || list == null || list.Count == 0) return;
        var sel = new List<int>();
        foreach (var i in list) if (i >= 0 && i < config.Steps.Count && !sel.Contains(i)) sel.Add(i);
        sel.Sort();
        if (sel.Count == 0) return;

        using (var dlg = new BatchTimeForm(sel.Count))
        {
            if (dlg.ShowDialog(Panel) != DialogResult.OK) return;
            if (!dlg.ApplyAt && !dlg.ApplyDuration)
            {
                Panel.ShowToast("没有选择要修改的项目");
                return;
            }
            StopPlaybackIfRunning();
            foreach (var i in sel)
            {
                var s = config.Steps[i];
                if (dlg.ApplyAt)
                {
                    s.At = Math.Max(0, dlg.UniformAt ? dlg.AtValue : s.At + dlg.AtValue);
                    s.AtExplicit = true;
                }
                if (dlg.ApplyDuration) s.Duration = Math.Max(1, dlg.DurationValue);
            }
            SaveStepsKeepingAt("已批量修改喵步时间");
            currentStep = -1;
            SetOverlayVisible(false);
            UpdatePanel(true);
            Panel.ShowToast("已修改 " + sel.Count + " 个喵步的时间");
        }
    }

    void BatchDeleteSteps(List<int> list)
    {        if (BlockedByRecording()) return;
        StopPlaybackIfRunning();
        if (list == null || list.Count == 0) return;
        if (MessageBox.Show(Panel, "删除选中的 " + list.Count + " 个喵步？", "确认批量删除", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        var uniq = new List<int>(); foreach (var i in list) if (i >= 0 && i < config.Steps.Count && !uniq.Contains(i)) uniq.Add(i);
        uniq.Sort(); for (int i = uniq.Count - 1; i >= 0; i--) config.Steps.RemoveAt(uniq[i]);
        currentStep = -1; SaveSteps("已批量删除喵步"); SetOverlayVisible(false); UpdatePanel(true);
        Panel.ShowToast("已删除 " + uniq.Count + " 个喵步");
    }
    void CopyTimeline(string name)
    {
        try
        {
            string src = Path.Combine(LibraryDir, name + ".json");
            if (!File.Exists(src)) { Panel.ShowLibraryToast("找不到要复制的足迹文件"); return; }
            string baseName = name + " 副本";
            string dst = Path.Combine(LibraryDir, baseName + ".json");
            int i = 2;
            while (File.Exists(dst)) { dst = Path.Combine(LibraryDir, baseName + i + ".json"); i++; }
            File.Copy(src, dst);
            string newName = Path.GetFileNameWithoutExtension(dst);
            try { NoteNewFootprint(newName, File.ReadAllText(dst)); } catch { }
            OpenTimeline(dst);
            try { string cover = Path.Combine(CoversDir, name + ".png"); if (File.Exists(cover)) File.Copy(cover, Path.Combine(CoversDir, newName + ".png"), true); } catch { }
            RefreshLibrary();
            Panel.ShowLibraryToast("已复制为「" + newName + "」");
        }
        catch (Exception ex) { MessageBox.Show(Panel, "复制失败：" + ex.Message, "跟喵走", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }
    void PinTimelineSave()
    {
        try { EnsureLibrary(); File.WriteAllLines(Path.Combine(LibraryDir, "pinned.txt"), pinned); } catch { }
    }
    void RenameTimelineTo(string oldName, string newName)
    {
        try
        {
            if (string.IsNullOrEmpty(oldName) || string.IsNullOrEmpty(newName)) return;
            string oldPath = Path.Combine(LibraryDir, oldName + ".json");
            string newPath = Path.Combine(LibraryDir, newName + ".json");
            if (!File.Exists(oldPath)) { RefreshLibrary(); return; }
            if (File.Exists(newPath))
            {
                int i = 2; string baseName = newName;
                while (File.Exists(Path.Combine(LibraryDir, baseName + i + ".json"))) i++;
                newName = baseName + i;
                newPath = Path.Combine(LibraryDir, newName + ".json");
            }
            File.Move(oldPath, newPath);
            try { string oc = Path.Combine(CoversDir, oldName + ".png"); if (File.Exists(oc)) File.Move(oc, Path.Combine(CoversDir, newName + ".png")); } catch { }
            if (pinned.Remove(oldName)) pinned.Add(newName);
            PinTimelineSave();
            if (string.Equals(configPath, oldPath, StringComparison.OrdinalIgnoreCase)) configPath = newPath;
            Panel.RenameLibraryItemInPlace(oldName, newName);
            NoteRename(oldName, newName);
            if (configPath.Length > 0) Panel.SetTimelineName(Path.GetFileNameWithoutExtension(configPath));
            Panel.ShowLibraryToast("已重命名为「" + newName + "」");
        }
        catch (Exception ex) { MessageBox.Show(Panel, "重命名失败：" + ex.Message, "跟喵走", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }
    void PinTimeline(string name)
    {
        if (string.IsNullOrEmpty(name)) return;
        if (pinned.Contains(name)) pinned.Remove(name); else pinned.Add(name);
        try
        {
            EnsureLibrary();
            File.WriteAllLines(Path.Combine(LibraryDir, "pinned.txt"), pinned);
        }
        catch { }
        RefreshLibrary();
        Panel.ShowLibraryToast(pinned.Contains(name) ? "已置顶" : "已取消置顶");
    }
    void DeleteTimelinePrompt(string name)
    {
        BatchDeleteFootprints(new List<string> { name });
    }

    void SetCoverFromFile(string name)
    {
        using (var dlg = new OpenFileDialog())
        {
            dlg.Title = "选择封面图片";
            dlg.Filter = "图片|*.png;*.jpg;*.jpeg;*.bmp;*.gif";
            if (dlg.ShowDialog(Panel) != DialogResult.OK) return;
            try
            {
                EnsureLibrary();
                using (var src = Image.FromFile(dlg.FileName))
                using (var bmp = new Bitmap(320, 180))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        float scale = Math.Max(bmp.Width / (float)src.Width, bmp.Height / (float)src.Height);
                        int w = (int)(src.Width * scale), h = (int)(src.Height * scale);
                        g.DrawImage(src, (bmp.Width - w) / 2, (bmp.Height - h) / 2, w, h);
                    }
                    bmp.Save(Path.Combine(CoversDir, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                }
                RefreshLibrary();
                Panel.ShowLibraryToast("封面已更新");
            }
            catch (Exception ex) { MessageBox.Show(Panel, "设置封面失败：" + ex.Message, "跟喵走", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }
    }

    void ResetCoverToDefault(string name)
    {
        try
        {
            EnsureLibrary();
            string cover = Path.Combine(CoversDir, name + ".png");
            if (File.Exists(cover)) File.Delete(cover);
            RefreshLibrary();
            Panel.ShowLibraryToast("已恢复默认封面");
        }
        catch (Exception ex) { MessageBox.Show(Panel, "重置封面失败：" + ex.Message, "跟喵走", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    void SetCoverFromScreen(string name)
    {
        bool wasVisible = Panel.Visible;
        if (wasVisible) Panel.Hide();
        Application.DoEvents();
        try
        {
            using (var dlg = new CoverSelectForm())
            {
                if (dlg.ShowDialog() != DialogResult.OK || dlg.Cover == null) return;
                EnsureLibrary();
                using (var bmp = new Bitmap(320, 180))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        float scale = Math.Min(bmp.Width / (float)dlg.Cover.Width, bmp.Height / (float)dlg.Cover.Height);
                        int w = Math.Max(1, (int)(dlg.Cover.Width * scale));
                        int h = Math.Max(1, (int)(dlg.Cover.Height * scale));
                        g.DrawImage(dlg.Cover, (bmp.Width - w) / 2, (bmp.Height - h) / 2, w, h);
                    }
                    bmp.Save(Path.Combine(CoversDir, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                }
                dlg.Cover.Dispose();
                Panel.ShowLibraryToast("已截取局部作为封面");
            }
            RefreshLibrary();
        }
        catch (Exception ex) { MessageBox.Show(Panel, "截屏失败：" + ex.Message, "跟喵走", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        finally
        {
            if (wasVisible) { Panel.Show(); Panel.BringToFront(); }
        }
    }

    void StartRecording() { StartRecording(true); }

    void StartRecording(bool confirm)
    {
        if (recording) return;
        HidePlaybackExit();
        if (Program.ModalEscHandler != null) { Panel.ShowToast("请先关闭选框再录制"); return; }
        try { if (recPrevTimer != null) recPrevTimer.Stop(); } catch { }
        if (confirm && MessageBox.Show(Panel, "录制只更新每步出现时刻，其他设置不变。\r\n\r\n" +
            "播放教程视频，每出现一个操作按一次 F7 记点。\r\n" +
            "不要点击鼠标；按 Esc 或点录制条结束。", "录制时间线",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        recording = true;
        try { Panel.SetRecordingActive(true); } catch { }
        Log.Write("StartRecording: 关闭面板，创建录制窗口");
        paused = true;
        SetOverlayVisible(false);
        Panel.Hide();
        RegisterRecordingMarkHotkey();
        var rf = new RecordingForm();
        recordingForm = rf;
        rf.StopRequested += delegate (List<RecClick> clicks)
        {
            UnregisterRecordingMarkHotkey();
            recording = false;
            recordingForm = null;
            BuildStepsFromRecording(clicks);
        };
        rf.Aborted += delegate
        {
            UnregisterRecordingMarkHotkey();
            recording = false;
            recordingForm = null;
            try { Panel.SetRecordingActive(false); } catch { }
            Panel.Show();
            Panel.BringToFront();
            Panel.ShowToast("检测到鼠标点击，已退出录制（未生成时间线）");
            Log.Write("录制：鼠标点击触发退出（未生成时间线）");
        };
        rf.Show();
        rf.BringToFront();
        rf.Activate();
        Log.Write("StartRecording: 录制窗口 Show 完成");
        Log.Write("开始录制时间线");
    }

    void StartRecordPreview(int count)
    {
        try
        {
            if (recPrevTimer != null) { recPrevTimer.Stop(); recPrevTimer.Dispose(); }
            if (count <= 0) return;
            currentStep = 0;
            UpdatePanel(true);
            int i = 0;
            recPrevTimer = new System.Windows.Forms.Timer();
            recPrevTimer.Interval = 550;
            recPrevTimer.Tick += (s2, e2) =>
            {
                i++;
                if (i >= count) { recPrevTimer.Stop(); return; }
                currentStep = i;
                UpdatePanel(true);
            };
            recPrevTimer.Start();
        }
        catch { }
    }
    void BuildStepsFromRecording(List<RecClick> clicks)
    {
        UnregisterRecordingMarkHotkey();
        try { Panel.SetRecordingActive(false); } catch { }
        Panel.Show();
        Panel.BringToFront();
        Log.Write("录制结束，点击次数=" + (clicks == null ? 0 : clicks.Count));
        if (clicks == null || clicks.Count == 0)
        {
            MessageBox.Show("没有录到任何点击，喵步保持不变。", "录制时间线", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (config == null || config.Steps.Count == 0)
        {
            MessageBox.Show("当前足迹还没有喵步。请先新建至少一个喵步，再录制出现时刻。", "录制时间线",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        // 只更新每步的出现时刻；形状、文字、显示时长、间隔等全部保持原样。
        // 录制时间从时间线开头计，去掉 StartDelay 后写入 At，使列表中的出现时刻与录制时间一致。
        int updateCount = Math.Min(clicks.Count, config.Steps.Count);
        for (int i = 0; i < updateCount; i++)
        {
            var s = config.Steps[i];
            s.At = Math.Max(0, (int)Math.Round(clicks[i].Ms - config.StartDelay));
            s.AtExplicit = true;
        }

        // 录制点比现有喵步多时，复制最后一步的全部设置，仅给它新的出现时刻
        var template = config.Steps[config.Steps.Count - 1];
        int created = 0;
        for (int i = config.Steps.Count; i < clicks.Count; i++)
        {
            var extra = CloneStep(template);
            extra.Id = "rec-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            extra.At = Math.Max(0, (int)Math.Round(clicks[i].Ms - config.StartDelay));
            extra.AtExplicit = true;
            config.Steps.Add(extra);
            created++;
        }

        SaveStepsKeepingAt("录制更新了 " + updateCount + " 个出现时刻");
        PreviewStep(0);
        MessageBox.Show("已按录制时间更新 " + updateCount + " 个喵步的出现时刻"
            + (created > 0 ? "，并新增 " + created + " 个喵步" : "")
            + "。\r\n其他设置保持不变。", "录制完成",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    // 录制专用保存：保留显式 At，不按 gap 重排，也不改任何显示/间隔设置
    void SaveStepsKeepingAt(string message)
    {
        try
        {
            if (config == null) return;
            if (string.IsNullOrEmpty(configPath))
            {
                string np = CreateBlankTimeline(NextFootprintName());
                if (np == null) return;
                configPath = np;
            }
            int latest = 0;
            foreach (var s in config.Steps)
            {
                if (s.At < 0) s.At = 0;
                latest = Math.Max(latest, s.At + s.Duration);
            }
            config.TotalDuration = config.StartDelay + latest;
            ConfigWriter.Save(config, configPath);
            Rebuild();
            try { PushHistory(File.ReadAllText(configPath)); } catch { }
            Log.Write("录制保存：" + message + "，共 " + config.Steps.Count + " 步");
            try { Panel.ShowToast(message); } catch { }
            Panel.Show();
            Panel.BringToFront();
        }
        catch (Exception ex)
        {
            MessageBox.Show("保存录制结果失败：\r\n" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Log.Write("保存录制结果失败：" + ex);
        }
    }

    void ShowSavedPath(string message)
    {
        string path = configPath ?? "";
        try
        {
            string root = Program.ExeDir() + Path.DirectorySeparatorChar;
            if (path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) path = path.Substring(root.Length);
        }
        catch { }
        Panel.ShowToast(string.IsNullOrEmpty(path) ? message : message + "：" + path);
    }

    void SaveSteps(string message, bool recordHistory = true)
    {
        try
        {
            if (string.IsNullOrEmpty(configPath))
            {
                string np = CreateBlankTimeline(NextFootprintName());
                if (np == null) return;
                configPath = np;
            }
            // 按「出现时刻 = 上一步出现时刻 + 上一步间隔」重排时间线
            int cursor = 0;
            foreach (var s in config.Steps)
            {
                s.AtExplicit = false;
                if (s.Gap < 0) s.Gap = 0;
                // 显示时长不能大于间隔：超过时自动把显示时长收缩到间隔
                if (s.Gap > 0 && s.Duration > s.Gap) s.Duration = s.Gap;
                else if (s.Gap == 0 && s.Duration > 0) s.Gap = s.Duration; // 旧配置 gap=0 保留原显示时长
                s.At = cursor;
                cursor = s.At + s.Gap;
            }
            int latest = 0;
            foreach (var s in config.Steps) latest = Math.Max(latest, s.At + s.Duration);
            config.TotalDuration = config.StartDelay + latest;

            ConfigWriter.Save(config, configPath);
            Rebuild();
            if (recordHistory) { try { PushHistoryIfChanged(File.ReadAllText(configPath)); } catch { } }
            Log.Write("配置已保存：" + message + "，共 " + config.Steps.Count + " 步");
            try { ShowSavedPath(message); } catch { }
            Panel.Show();
            Panel.BringToFront();
        }
        catch (Exception ex)
        {
            MessageBox.Show("保存失败：\r\n" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Log.Write("保存失败：" + ex);
        }
    }

    void Quit()
    {
        try { Panel.CommitPendingEdits(); } catch { }
        try { SaveCurrentDataRows(); } catch { }
        try { if (recPrevTimer != null) recPrevTimer.Stop(); } catch { }
        try { if (recordingForm != null) recordingForm.StopNow(); } catch { }
        UnregisterRecordingMarkHotkey();
        Program.UninstallEscHook();
        try { if (Panel != null && Panel.IsHandleCreated) Program.UnregisterHotKey(Panel.Handle, HK_ESC); } catch { }
        timer.Stop();
        escWatchOn = false;
        if (escWatch != null) { try { escWatch.Dispose(); } catch { } escWatch = null; }
        DisposeTray();
        Panel.SetQuitting();
        Cleanup();
        Application.Exit();
    }

    void Cleanup()
    {
        escWatchOn = false;
        if (escWatch != null) { try { escWatch.Dispose(); } catch { } escWatch = null; }
        DisposePlaybackExit();
        DisposeTray();
        foreach (var w in windows) { try { w.Dispose(); } catch { } }
        windows.Clear();
    }

    void ScheduleTrayPromotion()
    {
        if (trayPromoteTimer != null) return;
        trayPromoteTries = 0;
        trayPromoteTimer = new System.Windows.Forms.Timer();
        trayPromoteTimer.Interval = 1200;
        trayPromoteTimer.Tick += (s, e) =>
        {
            trayPromoteTries++;
            if (trayPromoteTries == 1 && tray != null)
            {
                // 某些 Windows 11 资源管理器首次注册托盘图标会漏掉，刷新一次
                try { tray.Visible = false; Application.DoEvents(); tray.Visible = true; } catch { }
            }
            if (TryPromoteTrayIcon() || trayPromoteTries >= 8)
            {
                trayPromoteTimer.Stop();
                trayPromoteTimer.Dispose();
                trayPromoteTimer = null;
            }
        };
        trayPromoteTimer.Start();
    }

    bool TryPromoteTrayIcon()
    {
        try
        {
            const string rootPath = @"Control Panel\NotifyIconSettings";
            string exe = Path.GetFullPath(Application.ExecutablePath);
            using (var root = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(rootPath))
            {
                if (root == null) return false;
                foreach (string sub in root.GetSubKeyNames())
                {
                    using (var k = root.OpenSubKey(sub, true))
                    {
                        if (k == null) continue;
                        string p = k.GetValue("ExecutablePath") as string;
                        if (string.IsNullOrEmpty(p)) continue;
                        try
                        {
                            if (!string.Equals(Path.GetFullPath(p), exe, StringComparison.OrdinalIgnoreCase)) continue;
                        }
                        catch { continue; }
                        k.SetValue("IsPromoted", 1, Microsoft.Win32.RegistryValueKind.DWord);
                        Log.Write("托盘图标已尝试设为常驻（IsPromoted=1）");
                        return true;
                    }
                }
            }
        }
        catch (Exception ex) { Log.Write("设置托盘常驻失败：" + ex.Message); }
        return false;
    }

    void DisposeTray()
    {
        if (trayClickTimer != null)
        {
            try { trayClickTimer.Stop(); trayClickTimer.Dispose(); } catch { }
            trayClickTimer = null;
        }
        if (trayPromoteTimer != null)
        {
            try { trayPromoteTimer.Stop(); trayPromoteTimer.Dispose(); } catch { }
            trayPromoteTimer = null;
        }
        var t = tray;
        tray = null;
        trayOverlayItem = null; trayPauseItem = null; trayStartupItem = null;
        if (t != null)
        {
            try
            {
                // 刷新一次托盘再销毁，避免 Windows 左下角残留幽灵图标
                t.Visible = true;
                Application.DoEvents();
                t.Visible = false;
                Application.DoEvents();
            }
            catch { }
            try { t.ContextMenuStrip = null; } catch { }
            try { t.Visible = false; } catch { }
            try { t.Dispose(); } catch { }
        }
        if (trayIcon != null)
        {
            try { trayIcon.Dispose(); } catch { }
            trayIcon = null;
        }
    }

    void EnsureTrayVisible()
    {
        try
        {
            if (tray == null) { BuildTray(); return; }
            if (!tray.Visible) tray.Visible = true;
        }
        catch { }
    }

    void EscWatchTick(object state)
    {
        if (!escWatchOn) return;
        try
        {
            bool down = (Program.GetAsyncKeyState(0x1B) & 0x8000) != 0;
            if (down)
            {
                if (System.Threading.Interlocked.Exchange(ref escWatchDown, 1) == 0)
                    Program.HandleEscape();
            }
            else System.Threading.Interlocked.Exchange(ref escWatchDown, 0);
        }
        catch { }
    }

    bool updateChecking;

    void CheckForUpdates()
    {
        if (updateChecking) return;
        updateChecking = true;
        try { Panel.ShowToast("正在检查更新…"); } catch { }
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                string json;
                using (var wc = new WebClient())
                {
                    wc.Encoding = Encoding.UTF8;
                    wc.Headers[HttpRequestHeader.UserAgent] = "FollowMomo/" + AppVersion;
                    json = wc.DownloadString("https://api.github.com/repos/Kairos277/follow-momo/releases/latest");
                }
                var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
                var dto = ser.Deserialize<Dictionary<string, object>>(json);
                string tag = dto.ContainsKey("tag_name") ? Convert.ToString(dto["tag_name"]) : "";
                string body = dto.ContainsKey("body") ? Convert.ToString(dto["body"]) : "";
                string page = dto.ContainsKey("html_url") ? Convert.ToString(dto["html_url"]) : "";
                string zipUrl = "";
                object assetsObj;
                if (dto.TryGetValue("assets", out assetsObj))
                {
                    var assets = assetsObj as System.Collections.IEnumerable;
                    if (assets != null) foreach (var item in assets)
                    {
                        var a = item as Dictionary<string, object>;
                        if (a == null) continue;
                        string name = a.ContainsKey("name") ? Convert.ToString(a["name"]) : "";
                        if (!name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
                        zipUrl = a.ContainsKey("browser_download_url") ? Convert.ToString(a["browser_download_url"]) : "";
                        if (!string.IsNullOrEmpty(zipUrl)) break;
                    }
                }
                Panel.BeginInvoke((Action)delegate
                {
                    updateChecking = false;
                    if (!IsNewerVersion(tag))
                    {
                        MessageBox.Show(Panel, "当前已是最新版本 v" + AppVersion + "。", "检查更新",
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    if (string.IsNullOrEmpty(zipUrl))
                    {
                        if (!string.IsNullOrEmpty(page)) Process.Start(page);
                        return;
                    }
                    string notes = body == null ? "" : body.Trim();
                    if (notes.Length > 1400) notes = notes.Substring(0, 1400) + "…";
                    string msg = "发现新版本 " + tag + "。\n\n" + notes + "\n\n是否下载并更新？";
                    if (MessageBox.Show(Panel, msg, "发现新版本", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                        return;
                    DownloadAndUpdate(zipUrl, page, tag);
                });
            }
            catch (Exception ex)
            {
                try
                {
                    Panel.BeginInvoke((Action)delegate
                    {
                        updateChecking = false;
                        MessageBox.Show(Panel, "检查更新失败：\n" + ex.Message, "检查更新",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    });
                }
                catch { }
            }
        });
    }

    static bool IsNewerVersion(string tag)
    {
        string t = (tag ?? "").Trim().TrimStart('v', 'V');
        Version current, latest;
        if (Version.TryParse(t, out latest) && Version.TryParse(Controller.AppVersion, out current))
            return latest > current;
        return !string.Equals((tag ?? "").Trim(), "v" + Controller.AppVersion, StringComparison.OrdinalIgnoreCase);
    }

    void DownloadAndUpdate(string zipUrl, string page, string tag)
    {
        try { Panel.ShowToast("正在下载 " + tag + "…"); } catch { }
        ThreadPool.QueueUserWorkItem(delegate
        {
            string zip = Path.Combine(Path.GetTempPath(), "FollowMomo-" + tag + ".zip");
            try
            {
                using (var wc = new WebClient())
                {
                    wc.Headers[HttpRequestHeader.UserAgent] = "FollowMomo/" + AppVersion;
                    wc.DownloadFile(zipUrl, zip);
                }
                Panel.BeginInvoke((Action)delegate
                {
                    if (MessageBox.Show(Panel, "新版本已下载完成。\n现在关闭程序并自动替换、重启吗？", "更新",
                            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    {
                        try { if (!string.IsNullOrEmpty(page)) Process.Start(page); } catch { }
                        return;
                    }
                    try { StartSelfUpdate(zip); }
                    catch (Exception ex)
                    {
                        MessageBox.Show(Panel, "启动更新失败：\n" + ex.Message + "\n\n可以手动解压下载好的 zip。\n" + zip,
                            "更新失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                });
            }
            catch (Exception ex)
            {
                try
                {
                    Panel.BeginInvoke((Action)delegate
                    {
                        MessageBox.Show(Panel, "下载更新失败：\n" + ex.Message, "检查更新",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    });
                }
                catch { }
            }
        });
    }

    void StartSelfUpdate(string zip)
    {
        string appDir = Program.ExeDir();
        string exe = Application.ExecutablePath;
        string script = Path.Combine(Path.GetTempPath(), "FollowMomo-update-" + Guid.NewGuid().ToString("N") + ".ps1");
        string ps = @"
param([string]$zip, [string]$app, [string]$exe)
Start-Sleep -Seconds 2
Get-Process FollowMomo -ErrorAction SilentlyContinue | Stop-Process -Force
$stage = Join-Path $env:TEMP ('FollowMomo-stage-' + [guid]::NewGuid().ToString('N'))
Expand-Archive -LiteralPath $zip -DestinationPath $stage -Force
Get-ChildItem -LiteralPath $stage -Force | Where-Object { $_.Name -ne 'config' } | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $app -Recurse -Force
}
Start-Process -FilePath $exe -WorkingDirectory $app
Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath $zip -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath $PSCommandPath -Force -ErrorAction SilentlyContinue
";
        File.WriteAllText(script, ps, new UTF8Encoding(false));
        var psi = new ProcessStartInfo("powershell.exe",
            "-NoProfile -ExecutionPolicy Bypass -File \"" + script + "\" -zip \"" + zip + "\" -app \"" + appDir + "\" -exe \"" + exe + "\"");
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        Process.Start(psi);
        Quit();
    }

    void BuildTray()
    {
        try
        {
            tray = new NotifyIcon();
            string icoPath = Path.Combine(Program.ExeDir(), "catpaw.ico");
            try
            {
                if (File.Exists(icoPath)) trayIcon = new Icon(icoPath, SystemInformation.SmallIconSize);
            }
            catch { }
            if (trayIcon == null)
            {
                try { trayIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { trayIcon = MakeIcon(); }
            }
            tray.Icon = trayIcon;
            tray.Text = "跟喵走";
            tray.Visible = true;

            // 尝试走 NotifyIcon 的内部 SetVisibleCore，让图标尽早常驻通知区域
            try
            {
                var mi = typeof(NotifyIcon).GetMethod("SetVisibleCore",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                if (mi != null) mi.Invoke(tray, new object[] { true });
            }
            catch { }

            var menu = new ContextMenuStrip();
            trayOverlayItem = new ToolStripMenuItem("显示/隐藏蒙层");
            trayOverlayItem.Click += (s, e) => ToggleOverlayFromTray();
            menu.Items.Add(trayOverlayItem);

            trayPauseItem = new ToolStripMenuItem("暂停");
            trayPauseItem.Click += (s, e) => TogglePlay();
            menu.Items.Add(trayPauseItem);
            menu.Items.Add("退出播放", null, (s, e) => StopPlayback());

            menu.Items.Add("打开主面板", null, (s, e) => OpenPanel());
            trayStartupItem = new ToolStripMenuItem("开机自启动");
            trayStartupItem.Click += (s, e) =>
            {
                Program.SetStartupRegistered(!Program.IsStartupRegistered());
                UpdateTrayMenu(true);
            };
            menu.Items.Add(trayStartupItem);
            menu.Items.Add("检查更新", null, (s, e) => CheckForUpdates());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, (s, e) => Quit());
            menu.Opening += (s, e) => UpdateTrayMenu(true);
            tray.ContextMenuStrip = menu;

            tray.MouseClick += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                if (trayClickTimer == null)
                {
                    trayClickTimer = new System.Windows.Forms.Timer();
                    trayClickTimer.Interval = 260;
                    trayClickTimer.Tick += (s2, e2) => { trayClickTimer.Stop(); ToggleOverlayFromTray(); };
                }
                trayClickTimer.Stop();
                trayClickTimer.Start();
            };
            tray.DoubleClick += (s, e) =>
            {
                if (trayClickTimer != null) trayClickTimer.Stop();
                OpenPanel();
            };

            UpdateTrayMenu(true);
            ScheduleTrayPromotion();
            Log.Write("托盘创建成功");
        }
        catch (Exception ex)
        {
            Log.Write("托盘创建失败：" + ex.Message);
        }
    }

    void ToggleOverlayFromTray()
    {
        SetOverlayVisible(!overlayVisible);
        UpdatePanel(true);
        UpdateTrayMenu(false);
    }

    void OpenPanel()
    {
        if (Panel == null) return;
        EnsureTrayVisible();
        if (!Panel.Visible) Panel.Show();
        Panel.BringToFront();
        Panel.Activate();
        UpdatePanel(true);
    }

    void UpdateTrayMenu(bool includeStartup = false)
    {
        if (tray == null) return;
        if (trayOverlayItem != null) trayOverlayItem.Checked = overlayVisible;
        if (trayPauseItem != null) trayPauseItem.Text = paused ? "继续" : "暂停";
        if (includeStartup && trayStartupItem != null)
            trayStartupItem.Checked = Program.IsStartupRegistered();
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool DestroyIcon(IntPtr hIcon);

    static Icon MakeIcon()
    {
        using (var bmp = new Bitmap(32, 32))
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using (var bg = new SolidBrush(Color.FromArgb(255, 13, 20, 31)))
                g.FillEllipse(bg, 0, 0, 31, 31);
            using (var pen = new Pen(Color.FromArgb(255, 78, 225, 160), 3f))
                g.DrawEllipse(pen, 4, 4, 23, 23);
            using (var dot = new SolidBrush(Color.FromArgb(255, 78, 225, 160)))
                g.FillEllipse(dot, 13, 13, 6, 6);
            // 重要：GetHicon 得到的图标句柄归调用方所有，Icon.FromHandle 不会接管；
            // 必须先 Clone 成独立 Icon，再销毁句柄，否则 tray 图标会变成空白（之前就是这个 bug）
            IntPtr h = bmp.GetHicon();
            try
            {
                var icon = Icon.FromHandle(h);
                return (Icon)icon.Clone();
            }
            finally
            {
                DestroyIcon(h);
            }
        }
    }
}

/// <summary>自检：把渲染结果存成 PNG，方便没有屏幕/锁屏时验收画面</summary>
public static class SelfTest
{
    public static void Run(string outDir)
    {
        Program.EnableDpi();
        if (!Path.IsPathRooted(outDir)) outDir = Path.Combine(Program.ExeDir(), outDir);
        Directory.CreateDirectory(outDir);
        string cfgPath = Path.Combine(Program.ExeDir(), "config", "spotlight.json");
        var config = DefaultConfig.Build();   // 自检固定用默认配置，输出稳定可对比
        if (!string.IsNullOrEmpty(config.Error))
        {
            Console.WriteLine("配置错误：" + config.Error);
            Environment.ExitCode = 1;
            return;
        }
        var timeline = new Timeline(config);
        var screen = new Rectangle(0, 0, 1280, 720);
        int[] times = new int[] { 1500, 5000, 10600, 13500 };
        string[] names = new string[] { "step1", "step2", "step3-preset2", "step4" };
        using (var demo = DemoBackdrop(screen.Width, screen.Height))
        {
            for (int i = 0; i < times.Length; i++)
            {
                using (var frame = new Bitmap(screen.Width, screen.Height, PixelFormat.Format32bppPArgb))
                using (var bmp = new Bitmap(screen.Width, screen.Height, PixelFormat.Format32bppPArgb))
                {
                    var states = timeline.StatesAt(times[i]);
                    Draw.RenderFrame(frame, screen, states, false);
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.DrawImage(demo, 0, 0);
                        g.DrawImage(frame, 0, 0);
                    }
                    string path = Path.Combine(outDir, "preview-" + names[i] + ".png");
                    bmp.Save(path, ImageFormat.Png);
                    Console.WriteLine("saved " + path + "  states=" + states.Count);
                }
            }
        }

        // 面板（带示例足迹库，展示真实完整控制台）
        using (var panel = new PanelForm())
        {
            panel.Show();
            var libraryItems = new List<LibItem>();
            libraryItems.Add(new LibItem { Name = "示例足迹", Info = config.Steps.Count + " 步" });
            panel.OpenLibrary(libraryItems);
            panel.RefreshLibrary(libraryItems, "示例足迹");
            var st = new ControllerState();
            st.Total = config.TotalDuration;
            st.Time = 4300;
            st.Steps = new List<StepRow>();
            foreach (var s in config.Steps)
            {
                var row = new StepRow();
                row.Text = config.PreviewOf(s);
                row.At = config.StartDelay + s.At;
                row.Duration = s.Duration;
                row.Gap = Math.Max(0, s.Gap);
                st.Steps.Add(row);
            }
            st.Current = 1;
            st.StepText = st.Steps[1].Text;
            st.Info = "示例足迹 · " + config.Steps.Count + " 步";
            panel.SetTimelineName("示例足迹");
            panel.UpdateState(st);
            Application.DoEvents();
            using (var bmp = new Bitmap(panel.ClientSize.Width, panel.ClientSize.Height))
            {
                panel.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                string path = Path.Combine(outDir, "panel-console.png");
                bmp.Save(path, ImageFormat.Png);
                Console.WriteLine("saved " + path);
            }
            panel.Hide();
            panel.SetQuitting();
            panel.Close();
        }

        // 截屏封面选区（只验证能构造）
        try
        {
            using (var cs = new CoverSelectForm())
            {
                cs.Show();
                Application.DoEvents();
                cs.Hide();
                cs.Close();
            }
            Console.WriteLine("cover-select ok");
        }
        catch (Exception ex)
        {
            Console.WriteLine("cover-select FAIL: " + ex.Message);
        }

        // 全屏选框（只验证能构造，不保存截图，避免把桌面内容写进 docs）
        try
        {
            using (var sp = new StepPickerForm(config.Steps[0], config))
            {
                sp.Show();
                Application.DoEvents();
                using (var tb = sp.CaptureToolbar())
                {
                    Console.WriteLine("picker-toolbar capture ok " + tb.Width + "x" + tb.Height);
                }
                sp.Hide();
                sp.Close();
            }
            Console.WriteLine("step-picker ok");
        }
        catch (Exception ex)
        {
            Console.WriteLine("step-picker FAIL: " + ex.Message);
        }

        // 取色器
        using (var picker = new ColorPickerForm(Color.FromArgb(78, 225, 160)))
        {
            picker.Show();
            using (var bmp = new Bitmap(picker.ClientSize.Width, picker.ClientSize.Height))
            {
                picker.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                string path = Path.Combine(outDir, "color-picker.png");
                bmp.Save(path, ImageFormat.Png);
                Console.WriteLine("saved " + path);
            }
            picker.Hide();
            picker.Close();
        }
    }

    // 自检预览用的中性演示背景：不包含任何真实桌面/个人内容
    static Bitmap DemoBackdrop(int w, int h)
    {
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bg = new LinearGradientBrush(new Rectangle(0, 0, w, h),
                Color.FromArgb(65, 76, 118), Color.FromArgb(164, 120, 145), LinearGradientMode.ForwardDiagonal))
                g.FillRectangle(bg, 0, 0, w, h);

            var win = new Rectangle(148, 66, 984, 588);
            using (var shadow = new SolidBrush(Color.FromArgb(55, 0, 0, 0)))
            using (var sp = GlassUI.Round(new RectangleF(win.X + 8, win.Y + 10, win.Width, win.Height), 24))
                g.FillPath(shadow, sp);
            using (var wp = GlassUI.Round(win, 24))
            {
                using (var b = new SolidBrush(Color.FromArgb(248, 250, 253))) g.FillPath(b, wp);
                using (var pen = new Pen(Color.FromArgb(210, 220, 230), 1.2f)) g.DrawPath(pen, wp);
            }

            using (var bar = new SolidBrush(Color.FromArgb(238, 241, 247)))
                g.FillRectangle(bar, win.X, win.Y, win.Width, 46);
            using (var titleFont = new Font("Microsoft YaHei", 12f, FontStyle.Bold))
                TextRenderer.DrawText(g, "示例窗口 · 公开演示背景", titleFont,
                    new Rectangle(win.X + 22, win.Y + 12, 360, 24), Color.FromArgb(45, 52, 70));

            // 右上角设置按钮（对应第 1 步的挖孔）
            using (var gear = new SolidBrush(Color.FromArgb(242, 168, 204)))
                g.FillEllipse(gear, 1168, 16, 44, 44);
            using (var gf = new Font("Microsoft YaHei", 10f, FontStyle.Bold))
                TextRenderer.DrawText(g, "⚙", gf, new Rectangle(1178, 23, 24, 24), Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            // 左侧通知面板（对应第 2 步的实际挖孔位置）
            var side = new Rectangle(18, 198, 306, 196);
            using (var shadow = new SolidBrush(Color.FromArgb(45, 0, 0, 0)))
            using (var sp = GlassUI.Round(new RectangleF(side.X + 5, side.Y + 7, side.Width, side.Height), 18))
                g.FillPath(shadow, sp);
            using (var sidePath = GlassUI.Round(side, 18))
            {
                using (var b = new SolidBrush(Color.FromArgb(250, 248, 251))) g.FillPath(b, sidePath);
                using (var pen = new Pen(Color.FromArgb(226, 214, 222), 1f)) g.DrawPath(pen, sidePath);
            }
            using (var sideTitle = new Font("Microsoft YaHei", 10f, FontStyle.Bold))
                TextRenderer.DrawText(g, "通知中心", sideTitle, new Rectangle(40, 212, 180, 24),
                    Color.FromArgb(70, 70, 88));
            using (var selected = new SolidBrush(Color.FromArgb(250, 226, 238)))
                g.FillRectangle(selected, 38, 259, 243, 54);
            using (var navFont = new Font("Microsoft YaHei", 11f))
            {
                TextRenderer.DrawText(g, "通知", navFont, new Rectangle(58, 274, 120, 26),
                    Color.FromArgb(90, 70, 84));
                TextRenderer.DrawText(g, "专注模式", navFont, new Rectangle(58, 330, 120, 26),
                    Color.FromArgb(120, 112, 124));
            }

            // 中间开关（对应第 3 步）
            using (var toggle = new SolidBrush(Color.FromArgb(242, 168, 204)))
            using (var tp = GlassUI.Round(new RectangleF(560, 226, 90, 36), 18)) g.FillPath(toggle, tp);
            using (var knob = new SolidBrush(Color.White))
                g.FillEllipse(knob, 618, 231, 26, 26);
            using (var body = new Font("Microsoft YaHei", 11f))
                TextRenderer.DrawText(g, "打开专注模式", body, new Rectangle(560, 276, 220, 28),
                    Color.FromArgb(90, 90, 106));

            // 底部主按钮（对应第 4 步）
            using (var btn = new SolidBrush(Color.FromArgb(242, 168, 204)))
            using (var bp = GlassUI.Round(new RectangleF(920, 574, 170, 46), 23)) g.FillPath(btn, bp);
            using (var bf = new Font("Microsoft YaHei", 10f, FontStyle.Bold))
                TextRenderer.DrawText(g, "开始演示", bf, new Rectangle(920, 586, 170, 24),
                    Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            using (var faint = new SolidBrush(Color.FromArgb(70, 255, 255, 255)))
                g.DrawString("preview · clean demo backdrop", new Font("Segoe UI", 8f), faint, 152, 668);
        }
        return bmp;
    }
}
















