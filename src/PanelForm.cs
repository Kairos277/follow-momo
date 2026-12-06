// 蒙层控制台：iOS 磨砂玻璃拟态风格（大圆角、半透明、细白描边、柔和阴影、薄荷绿强调）
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

public class StepRow
{
    public string Text = "";
    public int At;
    public int Duration;
    public int Gap;
    public bool IsCurrent;
}

public class ControllerState
{
    public bool Paused;
    public bool Stopped;
    public bool OverlayVisible = true;
    public bool Loop = true;
    public bool Interactive;
    public bool Preview;
    public string StepText = "等待播放";
    public double Time;
    public double Total;
    public int Current = -1;
    public List<StepRow> Steps = new List<StepRow>();
    public string Info = "";
    public string Error = "";
}

public class PanelForm : Form
{
    public event Action<string> Command;
    public event Action<int> StepClicked;
    public event Action<int> EditRequested;
    public event Action<int> DeleteRequested;
    public event Action<int, int> ReorderRequested;
    public event Action AddRequested;
    public event Action<int, string> TextEdited;
    public event Action<int> TimeEditRequested;
    public event Action<int> CopyRequested;
    public event Action<int> HotkeyPressed;
    public event Action UndoRequested;
    public event Action RedoRequested;
    public event Action ResetRequested;
    public event Action SaveRequested;
    public event Action RecordRequested;
    public event Action StopRecordingRequested;
    bool recActive;
    public void SetRecordingActive(bool on) { recActive = on; if (btnRec != null) { btnRec.Ring = on; btnRec.Invalidate(); } }
    public event Action LibraryRequested;
    public event Action LibraryNewRequested;
    public event Action<string> LibraryOpenRequested;
    public event Action<LibraryPanel.SortMode> LibrarySortChanged;
    public event Action LibraryUndoRequested;
    public event Action LibraryRedoRequested;
    public event Action AutoSaveRequested;
    public event Action HistoryResetRequested;
    public event Action DataRowsSaveRequested;
    public event Action DataRowsManualSaveRequested;
    public event Action DataRowsReloadRequested;
    public event Action<string> FootprintExportRequested;
    public event Action FootprintImportRequested;
    public event Action<string> LibraryDeleteRequested;
    public event Action<string> LibraryPinRequested;
    public event Action<string> LibraryCopyRequested;
    public event Action<List<string>> LibraryBatchDeleteRequested;
    public event Action<string, string> LibraryRenameTextRequested;
    public event Action<List<int>> StepBatchDeleteRequested;
    public event Action<List<int>> StepBatchTimeRequested;
    public event Action<List<int>, int> StepBatchMoveRequested;
    public event Action<string> LibraryCoverFileRequested;
    public event Action<string> LibraryCoverScreenRequested;
    public event Action<string> LibraryResetCoverRequested;
    public event Action QuitRequested;

    Label lblStatus, lblStep, lblTime, lblError, lblEmpty, lblTimeline;
    ProgressBarPanel bar;
    TimelinePanel timeline;
    TriangleButton btnPrev, btnNext;
    CircleButton btnPlay, btnReplay, btnLoop, btnRec, btnClose;
    IconButton btnUndo, btnRedo, btnReset, btnSave, btnClear;
    PinkIconCircle btnAdd;
    // btnClose 无底色粉色 X
    PinkIconCircle btnLibrary;
    BatchSelectButton btnStepBatch;
    FloatingActionButton btnBatchDelete;
    FloatingActionButton btnBatchTime;
    FloatingActionButton btnBatchRange;
    FloatingActionButton btnSelectAll;
    LibraryPanel lib;
    DataPanel dataPanel;
    bool showDataView;
    bool loadingDataRows;
    bool libraryOpen;
    bool previewActive;
    bool playing;
    bool suppressPlayToggle;
    int selectedStep = -1;
    enum EditContext { None, Library, Timeline, Data }
    EditContext editCtx = EditContext.None;
    public event Action LibraryCopyShortcutRequested;
    public event Action LibraryCutShortcutRequested;
    public event Action LibraryPasteShortcutRequested;
    public event Action<int> StepCopyShortcutRequested;
    public event Action<int> StepCutShortcutRequested;
    public event Action StepPasteShortcutRequested;

    public string SelectedLibraryName { get { return lib == null ? null : lib.SelectedName; } }
    public bool HasSelectedFootprint { get { return !string.IsNullOrEmpty(SelectedLibraryName); } }

    bool footprintClipAvailable;
    bool stepClipAvailable;
    public void SetFootprintClipboardAvailable(bool on) { footprintClipAvailable = on; }
    public void SetStepClipboardAvailable(bool on) { stepClipAvailable = on; }

    public bool AllowWhenNoFootprint(Point pt, Control c)
    {
        if (lib != null && lib.Visible && lib.Bounds.Contains(pt)) return true;
        if (btnClose != null && btnClose.Bounds.Contains(pt)) return true;
        if (btnLibrary != null && btnLibrary.Bounds.Contains(pt)) return true;
        var pill = new Rectangle(mainOff + 10, 22, 92, 26);
        if (pill.Contains(pt)) return true;
        if (pt.Y < 60 && c == this) return true; // 顶部拖动窗口
        return false;
    }

    EditContext ContextAt(Point pt)
    {
        if (lib != null && lib.Visible && pt.X < lib.Right) return EditContext.Library;
        return showDataView ? EditContext.Data : EditContext.Timeline;
    }
    ClickAwayFilter clickFilter;
    int mainOff;
    string timelineName = "未选择大喵足迹";
    List<string> dataRows = new List<string>();
    Icon appIcon;
    ToastStack lblToast;
    Label compactLabel;
    bool compact;
    Size compactPrev;
    bool compactLib;
    System.Collections.Generic.Dictionary<Control, bool> compactVis;
    ToolTip tips;
    bool quitting;
    Bitmap backdrop;
    bool startupReady;

    const int Pad = 0;
    const int Radius = 36;

    public PanelForm()
    {
        Text = "跟喵走";
        TopMost = true;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = true;
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(456, 648);
        var wa = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(wa.Left + (wa.Width - ClientSize.Width) / 2, wa.Top + (wa.Height - ClientSize.Height) / 2);
        BackColor = Color.FromArgb(244, 246, 250);

        try
        {
            string ico = System.IO.Path.Combine(Application.StartupPath, "catpaw.ico");
            appIcon = System.IO.File.Exists(ico) ? new Icon(ico) : Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (appIcon != null) Icon = appIcon;
        }
        catch { }
        ForeColor = GlassUI.Ink;
        Font = new Font("Microsoft YaHei", 9f);
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        BackColor = Color.White;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);

        int cardW = ClientSize.Width - Pad * 2;
        int left = Pad + 28;
        int right = ClientSize.Width - Pad - 28;

        // 标题行：「喵步」靠左、粉色圆角底；右侧「大喵足迹」名称无背景，两组文字并排
        lblStatus = new Label();
        lblStatus.SetBounds(left + 74, 24, 228, 22);
        lblStatus.Font = new Font("Microsoft YaHei", 12f, FontStyle.Bold);
        lblStatus.TextAlign = ContentAlignment.MiddleLeft;
        lblStatus.ForeColor = GlassUI.Ink;
        lblStatus.BackColor = Color.Transparent;
        lblStatus.AutoEllipsis = true;
        lblStatus.Text = "未选择大喵足迹";

        lblStep = new Label();
        lblStep.SetBounds(left, Pad + 52, right - left, 26);
        lblStep.ForeColor = GlassUI.Ink;
        lblStep.BackColor = Color.Transparent;
        lblStep.Text = "—";

        bar = new ProgressBarPanel();
        bar.SetBounds(left, Pad + 72, right - left, 5);
        bar.BackColor = Color.Transparent;

        lblTime = new Label();
        lblTime.SetBounds(right - 130, Pad + 56, 130, 16);
        lblTime.Font = new Font("Microsoft YaHei", 9f);
        lblTime.TextAlign = ContentAlignment.MiddleRight;
        lblTime.ForeColor = GlassUI.Dim;
        lblTime.BackColor = Color.Transparent;
        lblTime.Text = "0.0s / 0.0s";

        // 播放控制：左侧一列上下三角，右侧播放/循环圆按钮
        btnPrev = new TriangleButton();
        btnPrev.Up = true;
        btnPrev.SetBounds(right - 38, Pad + 84, 32, 32);

        btnNext = new TriangleButton();
        btnNext.Up = false;
        btnNext.SetBounds(right - 38, Pad + 122, 32, 32);

        btnPlay = MakeCircle(CircleButton.IconKind2.Play, mainOff + 20, 100, true);
        btnReplay = new CircleButton();
        btnReplay.Icon = CircleButton.IconKind2.Restart;
        btnReplay.Accent = false;
        btnReplay.Flat = true;
        btnReplay.SetBounds(70, Pad + 102, 40, 40);
        Controls.Add(btnReplay);
        btnLoop = new CircleButton();
        btnLoop.Icon = CircleButton.IconKind2.Loop;
        btnLoop.Accent = false;
        btnLoop.Flat = true;
        btnLoop.SetBounds(166, Pad + 102, 40, 40);
        Controls.Add(btnLoop);
        btnRec = new CircleButton();
        btnRec.Icon = CircleButton.IconKind2.Record;
        btnRec.Flat = true;
        btnRec.Accent = false;
        btnRec.SetBounds(118, Pad + 102, 40, 40);
        Controls.Add(btnRec);

        lblTimeline = new Label();
        lblTimeline.SetBounds(left, Pad + 186, 160, 20);
        lblTimeline.Font = new Font("Microsoft YaHei", 10.5f, FontStyle.Bold);
        lblTimeline.ForeColor = GlassUI.Muted;
        lblTimeline.BackColor = Color.Transparent;
        lblTimeline.Text = "喵步";
        lblTimeline.Visible = false;
        btnStepBatch = new BatchSelectButton();
        btnStepBatch.SetBounds(right - 82, Pad + 102, 28, 28);
        Controls.Add(btnStepBatch);

        btnBatchDelete = new FloatingActionButton();
        btnBatchDelete.Visible = false;
        Controls.Add(btnBatchDelete);
        btnBatchDelete.BringToFront();
        btnBatchDelete.Click += (s, e) => {
            if (showDataView) {
                var toDel = dataPanel.GetSelectedIndices();
                toDel.Sort(); toDel.Reverse();
                foreach (var i in toDel) dataPanel.DeleteRow(i);
                dataPanel.SetBatchMode(false);
            } else {
                timeline.TriggerBatchDelete();
            }
            SyncBatchDeleteBtn();
        };

        btnBatchTime = new FloatingActionButton();
        btnBatchTime.Visible = false;
        Controls.Add(btnBatchTime);
        btnBatchTime.BringToFront();
        btnBatchTime.Click += (s, e) =>
        {
            var selected = timeline != null ? timeline.GetSelectedIndices() : new List<int>();
            if (selected.Count > 0 && StepBatchTimeRequested != null) StepBatchTimeRequested(selected);
        };

        btnBatchRange = new FloatingActionButton();
        btnBatchRange.Visible = false;
        Controls.Add(btnBatchRange);
        btnBatchRange.BringToFront();
        btnBatchRange.Click += (s, e) =>
        {
            if (showDataView) { if (dataPanel != null) dataPanel.SelectRangeToLast(); }
            else if (timeline != null) timeline.SelectRangeToLast();
            SyncBatchDeleteBtn();
        };

        btnSelectAll = new FloatingActionButton();
        btnSelectAll.Visible = false;
        Controls.Add(btnSelectAll);
        btnSelectAll.BringToFront();
        btnSelectAll.Click += (s, e) =>
        {
            if (showDataView) { if (dataPanel != null) dataPanel.SelectAll(); }
            else if (timeline != null) timeline.SelectAll();
            SyncBatchDeleteBtn();
        };

        btnLibrary = new PinkIconCircle();
        btnLibrary.IconName = "list";
        btnLibrary.SetBounds(mainOff + 16, ClientSize.Height - 62, 44, 44);
        Controls.Add(btnLibrary);
        btnLibrary.Click += (s, e) => { if (LibraryRequested != null) LibraryRequested(); };

        lib = new LibraryPanel();
        lib.Visible = false;
        Controls.Add(lib);
        lib.PreferredHeightChanged += (h) => ApplyPreferredHeight(h);
        lib.NewRequested += () => { if (LibraryNewRequested != null) LibraryNewRequested(); };
        lib.OpenRequested += (n) => { if (LibraryOpenRequested != null) LibraryOpenRequested(n); };
        lib.DeselectedRequested += () =>
        {
            // 取消选中：回到刚启动时"未选择大喵足迹"的空白初始状态
            timelineName = "未选择大喵足迹";
            lblStatus.Text = timelineName;
            previewActive = false;
            selectedStep = -1;
            // 切回喵步视图（初始默认视图）
            if (showDataView)
            {
                showDataView = false;
                if (timeline != null) timeline.Visible = true;
                if (dataPanel != null) dataPanel.Visible = false;
                if (btnPlay != null) btnPlay.Visible = true;
                if (btnReplay != null) btnReplay.Visible = true;
                if (btnRec != null) btnRec.Visible = true;
                if (btnLoop != null) btnLoop.Visible = true;
                if (bar != null) bar.Visible = true;
                if (lblTime != null) lblTime.Visible = true;
                if (btnPrev != null) btnPrev.Visible = true;
                if (btnNext != null) btnNext.Visible = true;
            }
            if (timeline != null)
            {
                timeline.SetBatchMode(false);
                timeline.SetRows(new List<StepRow>(), -1);
            }
            if (dataPanel != null)
            {
                dataPanel.SetBatchMode(false);
                dataPanel.ResetForNewContext();
            }
            if (btnStepBatch != null) { btnStepBatch.Active = false; btnStepBatch.Invalidate(); }
            SyncBatchDeleteBtn();
            lblEmpty.Visible = true;
            Emit("clear-footprint");
            Invalidate();
        };
        lib.DeleteRequested += (n) => { if (LibraryDeleteRequested != null) LibraryDeleteRequested(n); };
        lib.PinRequested += (n) => { if (LibraryPinRequested != null) LibraryPinRequested(n); };
        lib.CopyRequested += (n) => { if (LibraryCopyRequested != null) LibraryCopyRequested(n); };
        lib.BatchDeleteRequested += (n) => { if (LibraryBatchDeleteRequested != null) LibraryBatchDeleteRequested(n); };
        lib.RenameTextRequested += (o, n) => { if (LibraryRenameTextRequested != null) LibraryRenameTextRequested(o, n); };
        lib.RenameTextRequested += (o, n) => { if (LibraryRenameTextRequested != null) LibraryRenameTextRequested(o, n); };
        lib.SetCoverFileRequested += (n) => { if (LibraryCoverFileRequested != null) LibraryCoverFileRequested(n); };
        lib.SetCoverScreenRequested += (n) => { if (LibraryCoverScreenRequested != null) LibraryCoverScreenRequested(n); };
        lib.ResetCoverRequested += (n) => { if (LibraryResetCoverRequested != null) LibraryResetCoverRequested(n); };
        lib.CloseRequested += () => CloseLibrary();
        lib.ExportRequested += (n) => { if (FootprintExportRequested != null) FootprintExportRequested(n); };
        lib.ImportRequested += () => { if (FootprintImportRequested != null) FootprintImportRequested(); };
        lib.LibraryUndoRequested += () => { if (LibraryUndoRequested != null) LibraryUndoRequested(); };
        lib.SortModeChanged += (m) => { if (LibrarySortChanged != null) LibrarySortChanged(m); };
        lib.LibraryRedoRequested += () => { if (LibraryRedoRequested != null) LibraryRedoRequested(); };


        btnAdd = new PinkIconCircle();
        btnAdd.IconName = "plus";
        btnAdd.SetBounds(mainOff + 456 - 16 - 44, ClientSize.Height - 62, 44, 44);
        btnAdd.Visible = true;
        btnAdd.BringToFront();

        timeline = new TimelinePanel();
        timeline.SetBounds(Pad + 18, 166, cardW - 18 - 2, Math.Max(140, ClientSize.Height - 166 - 62));
        timeline.BackColor = Color.Transparent;

        dataPanel = new DataPanel();
        dataPanel.SetBounds(timeline.Left, 58, timeline.Width, ClientSize.Height - 58 - 62);
        dataPanel.Visible = false;
        dataPanel.SelectionChanged += (c) => { SyncBatchDeleteBtn(); };
        dataPanel.HistoryChanged += () =>
        {
            ApplyHistoryVisibility();
            RequestDataRowsSave();
        };
        dataPanel.DataChanged += () => { RequestDataRowsSave(); };
        dataPanel.CopyRequested += (i) => { dataPanel.CopyRow(i); };
        dataPanel.DeleteRequested += (i) => { dataPanel.DeleteRow(i); };


        btnUndo = new IconButton();
        btnUndo.Kind = IconKind.Undo;
        btnSave = new IconButton();
        btnSave.Kind = IconKind.Save;
        int barY = ClientSize.Height - 53;
        int barW = 5 * 30 + 4 * 10;  // 190px total for 5 icons
        // 在右面板区域内居中（两个粉色圆按钮之间）
        int panelLeft = mainOff + 44 + 16;
        int panelRight = mainOff + 456 - 16 - 44;
        int barX = panelLeft + ((panelRight - panelLeft) - barW) / 2;
        btnSave.SetBounds(barX, barY, 30, 30);
        Controls.Add(btnSave);

        btnUndo.SetBounds(barX + 40, barY, 30, 30);

        btnRedo = new IconButton();
        btnRedo.Kind = IconKind.Redo;
        btnRedo.SetBounds(barX + 80, barY, 30, 30);

        btnReset = new IconButton();
        btnReset.Kind = IconKind.Reset;
        btnReset.SetBounds(barX + 120, barY, 30, 30);

        btnClear = new IconButton();
        btnClear.Kind = IconKind.Clear;
        btnClear.Visible = false;
        btnClear.SetBounds(barX + 160, barY, 30, 30);

        btnClose = new CircleButton();
        btnClose.Icon = CircleButton.IconKind2.Close;
        btnClose.Accent = false;
        btnClose.Flat = true;
        btnClose.SetBounds(mainOff + 456 - 38, 22, 28, 28);
        btnClose.Click += (s, e) => { if (QuitRequested != null) QuitRequested(); };

        lblToast = new ToastStack();
        lblToast.SetBounds(mainOff + 26, ClientSize.Height - 162, 420, 92);
        Controls.Add(lblToast);
        compactLabel = new Label();
        compactLabel.BackColor = Color.White;
        compactLabel.ForeColor = GlassUI.Ink;
        compactLabel.Font = new Font("Microsoft YaHei", 11f, FontStyle.Bold);
        compactLabel.TextAlign = ContentAlignment.MiddleLeft;
        compactLabel.Visible = false;
        Controls.Add(compactLabel);

        lblEmpty = new Label();
        lblEmpty.SetBounds(timeline.Left + 10, timeline.Top + 80, timeline.Width - 20, 64);
        lblEmpty.TextAlign = ContentAlignment.MiddleCenter;
        lblEmpty.ForeColor = GlassUI.Muted;
        lblEmpty.BackColor = Color.Transparent;
        lblEmpty.Font = new Font("Microsoft YaHei", 11f);
        lblEmpty.Text = "还没有选择喵步\r\n先在右侧选一条，或点「＋ 新建足迹」";
        lblEmpty.Visible = false;
        Controls.Add(lblEmpty);

        lblError = new Label();
        lblError.SetBounds(left, Pad + 506, right - left, 28);
        lblError.Font = new Font("Microsoft YaHei", 7.5f);
        lblError.ForeColor = Color.FromArgb(255, 163, 163);
        lblError.BackColor = Color.Transparent;
        lblError.Visible = false;


        Controls.Add(lblStatus);
        Controls.Add(lblStep);
        Controls.Add(bar);
        Controls.Add(lblTime);
        Controls.Add(btnPrev);
        Controls.Add(btnPlay);
        Controls.Add(btnNext);
        Controls.Add(lblTimeline);
        Controls.Add(btnAdd);
        Controls.Add(timeline);
        Controls.Add(dataPanel);
        Controls.Add(btnUndo);
        Controls.Add(btnRedo);
        Controls.Add(btnReset);
        Controls.Add(btnClear);
        Controls.Add(btnClose);
        Controls.Add(lblError);

        btnPrev.Click += (s, e) => Emit("prev");
        btnPlay.Click += (s, e) => { if (suppressPlayToggle) { suppressPlayToggle = false; return; } Emit("toggle-play"); };
        btnNext.Click += (s, e) => Emit("next");
        btnUndo.Click += (s, e) => { if (showDataView) { dataPanel.Undo(); return; } if (UndoRequested != null) UndoRequested(); };
        btnRedo.Click += (s, e) => { if (showDataView) { dataPanel.Redo(); return; } if (RedoRequested != null) RedoRequested(); };
        btnReset.Click += (s, e) => { if (showDataView) { dataPanel.Reset(); return; } if (ResetRequested != null) ResetRequested(); };
        btnClear.Click += (s, e) => { if (showDataView && dataPanel != null) dataPanel.Clear(); };
        btnSave.Click += (s, e) =>
        {
            if (showDataView)
            {
                dataPanel.Save();
                if (DataRowsManualSaveRequested != null) DataRowsManualSaveRequested();
                return;
            }
            if (SaveRequested != null) SaveRequested();
        };
        btnAdd.Click += (s, e) => {
            if (showDataView) { dataPanel.AddRow(); return; }
            if (AddRequested != null) AddRequested();
        };
        btnReplay.Click += (s, e) => Emit("restart");
        btnRec.Click += (s, e) =>
        {
            if (recActive) { if (StopRecordingRequested != null) StopRecordingRequested(); }
            else if (RecordRequested != null) RecordRequested();
        };
        btnLoop.Click += (s, e) =>
        {
            bool now = !btnLoop.Accent;
            btnLoop.Accent = now;
            btnLoop.Invalidate();
            Emit(now ? "loop-on" : "loop-off");
        };

        timeline.StepClicked += delegate (int i) { if (StepClicked != null) StepClicked(i); };
        timeline.SelectionDismissed += delegate
        {
            selectedStep = -1;
            previewActive = false;
            Emit("clear-selection");
        };
        btnStepBatch.Click += (s, e) => {
            if (showDataView) {
                bool next = !dataPanel.BatchMode;
                dataPanel.SetBatchMode(next);
                btnStepBatch.Active = next;
                btnStepBatch.Invalidate();
                SyncBatchDeleteBtn();
            } else {
                timeline.SetBatchMode(!timeline.BatchMode);
                UpdateStepBatchUi();
            }
        };
        timeline.SelectionChanged += (c) => UpdateStepBatchUi();
        timeline.BatchDeleteRequested += (list) => { if (StepBatchDeleteRequested != null) StepBatchDeleteRequested(list); timeline.SetBatchMode(false); UpdateStepBatchUi(); };
        timeline.BatchMoveRequested += (list, to) => { if (StepBatchMoveRequested != null) StepBatchMoveRequested(list, to); };
        timeline.EditRequested += delegate (int i) { if (EditRequested != null) EditRequested(i); };
        timeline.DeleteRequested += delegate (int i) { if (DeleteRequested != null) DeleteRequested(i); };
        timeline.ReorderRequested += delegate (int a, int b) { if (ReorderRequested != null) ReorderRequested(a, b); };
        timeline.TextEdited += delegate (int i, string t) { if (TextEdited != null) TextEdited(i, t); };
        timeline.TimeEditRequested += delegate (int i) { if (TimeEditRequested != null) TimeEditRequested(i); };
        timeline.CopyRequested += delegate (int i) { if (CopyRequested != null) CopyRequested(i); };

        tips = new ToolTip();
        SetTipText(btnStepBatch, "批量选择喵步");
        SetTipText(btnLibrary, "大喵足迹");
        tips.AutoPopDelay = 4000;
        tips.InitialDelay = 300;
        SetTipText(btnPrev, "上一步");
        SetTipText(btnPlay, "播放");
        if (btnBatchDelete != null) SetTipText(btnBatchDelete, "删除选中的行");
        SetTipText(btnReplay, "重播");
        SetTipText(btnRec, "录制（F7 记点）");
        SetTipText(btnNext, "下一步");
        SetTipText(btnClose, "退出程序");
        SetTipText(btnAdd, "新增一步");
        SetTipText(btnLoop, "循环");
        SetTipText(btnSave, "保存（Ctrl+S）");
        SetTipText(btnUndo, "撤销（Ctrl+Z）");
        SetTipText(btnRedo, "重做（Ctrl+Y）");
        SetTipText(btnReset, "恢复");
        SetTipText(btnClear, "清空喵数");
        SetTipText(btnReset, "恢复默认设置");


        // 拖动窗口：标题区域和空白处
        MouseDown += (s, e) =>
        {
            if (e.Button == MouseButtons.Left && !(e is MouseEventArgs) == false) { }
            StartDrag();
            bool overChild = false;
            foreach (Control c in Controls) if (c.Visible && c.Bounds.Contains(e.Location) && c != this) { overChild = true; break; }
            if (!overChild) Emit("clear-selection");
        };
        lblStatus.MouseDown += (s, e) => StartDrag();
        lblStep.MouseDown += (s, e) => StartDrag();
        lblTime.MouseDown += (s, e) => StartDrag();
        btnStepBatch.BringToFront();
        HookStepBatchExit();
        clickFilter = new ClickAwayFilter(this);
        Application.AddMessageFilter(clickFilter);
        Deactivate += (s, e) => { editCtx = EditContext.None; ExitTransientStates(); };

        // 启动时先完全透明，等磨砂背景抓取和首帧绘制完成后再显示，
        // 避免窗口创建过程中闪出未上色的黑边框。
        Opacity = 0;
    }

    CircleButton MakeCircle(CircleButton.IconKind2 icon, int x, int y, bool accent)
    {
        var b = new CircleButton();
        b.Icon = icon;
        b.Accent = accent;
        b.SetBounds(x, y, 44, 44);
        return b;
    }

    void StartDrag()
    {
        NativeMethods.ReleaseCapture();
        NativeMethods.SendMessage(Handle, 0xA1, (IntPtr)0x2, IntPtr.Zero);
    }

    void UpdateAddButton(Point mouse)
    {
        bool nearTimeline = mouse.X >= timeline.Left - 10 && mouse.X <= timeline.Right + 10 &&
                            mouse.Y >= timeline.Top - 16 && mouse.Y <= timeline.Bottom + 30;
        if (!nearTimeline && !btnAdd.Bounds.Contains(mouse)) { btnAdd.Visible = false; return; }
        int y = timeline.Top + timeline.RowsBottomPx + 2;
        y = Math.Max(timeline.Top + 2, Math.Min(timeline.Bottom - 28, y));
        btnAdd.SetBounds(timeline.Left + (timeline.Width - 26) / 2, y, 26, 26);
        btnAdd.Visible = true;
        btnAdd.BringToFront();
        btnAdd.BringToFront();
    }
    void Emit(string cmd)
    {
        if (Command != null) Command(cmd);
    }

    // 快捷键：Ctrl+S 保存 / Ctrl+Z 撤销 / Ctrl+Y 重做
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // 文字编辑中：快捷键交给 TextBox（Ctrl+C/V/X/Z/Y、Delete 均操作文字）
        if (lib != null && lib.IsEditingName) return base.ProcessCmdKey(ref msg, keyData);
        if (timeline != null && timeline.IsEditingText) return base.ProcessCmdKey(ref msg, keyData);
        if (dataPanel != null && dataPanel.IsEditingText) return base.ProcessCmdKey(ref msg, keyData);

        var ctx = editCtx;
        if (ctx == EditContext.None)
            ctx = ContextAt(PointToClient(MousePosition));
        if (ctx == EditContext.None)
            ctx = showDataView ? EditContext.Data : EditContext.Timeline;

        // 足迹剪贴板有内容时，Ctrl+V 即使当前没选中卡片也能粘贴；避免复制后选区丢失导致无反应
        if ((keyData & Keys.Control) == Keys.Control
            && (keyData & Keys.KeyCode) == Keys.V
            && footprintClipAvailable
            && (ctx == EditContext.Library || selectedStep < 0 || !stepClipAvailable))
        {
            if (LibraryPasteShortcutRequested != null) LibraryPasteShortcutRequested();
            return true;
        }

        if ((keyData & Keys.Control) == Keys.Control)
        {
            if (!HasSelectedFootprint)
            {
                ShowToast("请先选中一张足迹卡片");
                return true;
            }
            Keys k = keyData & Keys.KeyCode;
            if (ctx == EditContext.Library)
            {
                if (k == Keys.C) { if (LibraryCopyShortcutRequested != null) LibraryCopyShortcutRequested(); return true; }
                if (k == Keys.X) { if (LibraryCutShortcutRequested != null) LibraryCutShortcutRequested(); return true; }
                if (k == Keys.V) { if (LibraryPasteShortcutRequested != null) LibraryPasteShortcutRequested(); return true; }
                if (k == Keys.Z) { if (LibraryUndoRequested != null) LibraryUndoRequested(); return true; }
                if (k == Keys.Y) { if (LibraryRedoRequested != null) LibraryRedoRequested(); return true; }
                if (k == Keys.S) { ShowLibraryToast("大喵足迹状态已保存"); return true; }
            }
            else if (ctx == EditContext.Timeline)
            {
                if (k == Keys.C)
                {
                    if (selectedStep >= 0) { if (StepCopyShortcutRequested != null) StepCopyShortcutRequested(selectedStep); }
                    else ShowToast("请先选中一个喵步");
                    return true;
                }
                if (k == Keys.X)
                {
                    if (selectedStep >= 0) { if (StepCutShortcutRequested != null) StepCutShortcutRequested(selectedStep); }
                    else ShowToast("请先选中一个喵步");
                    return true;
                }
                if (k == Keys.V) { if (StepPasteShortcutRequested != null) StepPasteShortcutRequested(); return true; }
                if (k == Keys.Z) { if (UndoRequested != null) UndoRequested(); return true; }
                if (k == Keys.Y) { if (RedoRequested != null) RedoRequested(); return true; }
                if (k == Keys.S) { if (SaveRequested != null) SaveRequested(); return true; }
            }
            else if (ctx == EditContext.Data && dataPanel != null)
            {
                if (k == Keys.C) { dataPanel.CopySelected(); return true; }
                if (k == Keys.X) { dataPanel.CutSelected(); return true; }
                if (k == Keys.V) { dataPanel.PasteRow(); return true; }
                if (k == Keys.Z) { dataPanel.Undo(); return true; }
                if (k == Keys.Y) { dataPanel.Redo(); return true; }
                if (k == Keys.S)
                {
                    dataPanel.Save();
                    if (DataRowsManualSaveRequested != null) DataRowsManualSaveRequested();
                    return true;
                }
            }
            return false;
        }

        if (keyData == Keys.Delete)
        {
            if (ctx == EditContext.Library && !string.IsNullOrEmpty(SelectedLibraryName))
            {
                if (LibraryDeleteRequested != null) LibraryDeleteRequested(SelectedLibraryName);
                else ShowLibraryToast("请先选中一张足迹卡片");
                return true;
            }
            if (ctx == EditContext.Data && dataPanel != null)
            {
                int idx = dataPanel.ActiveIndex;
                if (idx >= 0) dataPanel.DeleteRow(idx);
                else dataPanel.ShowToast("请先选择一条喵数参数");
                return true;
            }
            if (ctx == EditContext.Timeline && selectedStep < 0)
            {
                ShowToast("请先选中一个喵步");
                return true;
            }
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ClassStyle |= 0x20000;   // CS_DROPSHADOW：系统柔和外阴影
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            if (appIcon != null)
            {
                NativeMethods.SendMessage(Handle, 0x80, (IntPtr)1, appIcon.Handle);
                NativeMethods.SendMessage(Handle, 0x80, (IntPtr)0, appIcon.Handle);
            }
        }
        catch { }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ApplyRegion();
        if (timeline != null) LayoutForHeight();
    }
    public void SetQuitting() { quitting = true; }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        try { if (clickFilter != null) Application.RemoveMessageFilter(clickFilter); } catch { }
        if (!quitting)
        {
            e.Cancel = true;
            if (QuitRequested != null) QuitRequested();
            return;
        }
        base.OnFormClosing(e);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (startupReady) return;
        var t = new Timer();
        t.Interval = 700;
        t.Tick += (s2, e2) =>
        {
            t.Stop(); t.Dispose();
            if (startupReady) return;
            startupReady = true;
            Invalidate();
            try { Update(); } catch { }
            Opacity = 1;
        };
        t.Start();
    }

    // 抓一张面板背后的画面，模糊后当作磨砂底
    void CaptureBackdrop()
    {
        double old = Opacity;
        bool relaxed = false;
        try
        {
            var r = new Rectangle(Left + Pad, Top + Pad, ClientSize.Width - Pad * 2, ClientSize.Height - Pad * 2);
            Opacity = 0; relaxed = true;
            Application.DoEvents();
            Bitmap tmp = new Bitmap(Math.Max(1, r.Width), Math.Max(1, r.Height));
            using (var g = Graphics.FromImage(tmp))
                g.CopyFromScreen(r.Left, r.Top, 0, 0, new Size(r.Width, r.Height));
            if (backdrop != null) backdrop.Dispose();
            backdrop = GlassUI.Blur(tmp, 26);
            ApplyMist(backdrop);
            tmp.Dispose();
        }
        catch { }
        finally
        {
            if (!startupReady)
            {
                startupReady = true;
                Invalidate();
                try { Update(); } catch { }   // 先在透明状态下完成首帧
                Opacity = 1;
            }
            else if (relaxed) Opacity = old;
            Invalidate();
        }
    }
    // 雾感处理：降低饱和度 + 轻度冷调/雾白
    static void ApplyMist(Bitmap bmp)
    {
        if (bmp == null) return;
        using (var g = Graphics.FromImage(bmp))
        {
            var cm = new System.Drawing.Imaging.ColorMatrix(new float[][]
            {
                new float[] { 0.55f, 0.22f, 0.22f, 0f, 0f },
                new float[] { 0.18f, 0.60f, 0.18f, 0f, 0f },
                new float[] { 0.18f, 0.22f, 0.66f, 0f, 0f },
                new float[] { 0f, 0f, 0f, 1f, 0f },
                new float[] { 0.05f, 0.06f, 0.08f, 0f, 1f }
            });
            using (var ia = new System.Drawing.Imaging.ImageAttributes())
            {
                ia.SetColorMatrix(cm);
                g.DrawImage(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height), 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, ia);
            }
        }
    }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // 透明窗体：背景完全由 OnPaint 绘制
    }

    // 把 backdrop 模糊图贴到指定圆角矩形内，叠加半透明白色 + 淡粉顶部高光
    void DrawFrostedPanel(Graphics g, RectangleF r, float radius, int whiteAlpha, bool pinkTint)
    {
        using (var path = GlassUI.Round(r, radius))
        {
            var st = g.Save();
            g.SetClip(path);

            if (backdrop != null)
            {
                // backdrop 是按 ClientSize 抓的，拉伸到当前区域
                g.DrawImage(backdrop, new RectangleF(r.X, r.Y, r.Width, r.Height));
            }
            else
            {
                using (var b = new SolidBrush(Color.FromArgb(235, 248, 240, 245)))
                    g.FillRectangle(b, r);
            }

            // 半透明白色蒙层（磨砂感）
            using (var b = new SolidBrush(Color.FromArgb(whiteAlpha, 255, 255, 255)))
                g.FillRectangle(b, r);

            // 顶部淡粉色调
            if (pinkTint)
            {
                var top = new RectangleF(r.X, r.Y, r.Width, r.Height * 0.55f);
                using (var b = new LinearGradientBrush(top,
                    Color.FromArgb(36, GlassUI.Mint),
                    Color.FromArgb(0, GlassUI.Mint),
                    LinearGradientMode.Vertical))
                    g.FillRectangle(b, top);
            }

            // 顶部白色高光（玻璃反光）
            var hi = new RectangleF(r.X + radius * 0.5f, r.Y + 1, r.Width - radius * 1f, r.Height * 0.42f);
            using (var b = new LinearGradientBrush(hi,
                Color.FromArgb(46, 255, 255, 255),
                Color.FromArgb(0, 255, 255, 255),
                LinearGradientMode.Vertical))
                g.FillRectangle(b, hi);

            using (var solid = new SolidBrush(Color.White)) g.FillRectangle(solid, r);
            g.Restore(st);

            // 清晰中灰描边
            using (var pen = new Pen(Color.FromArgb(160, 190, 196, 206), 1.2f))
                g.DrawPath(pen, path);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int W = ClientSize.Width, H = ClientSize.Height;
        // 绘制区域内缩 0.5px，让 1px 边框完整落在 Region 内
        float inset = 0.5f;
        if (libraryOpen)
        {
            // 左面板：0..348，右面板：364..W
            var lr = new RectangleF(inset, inset, 348 - inset * 2, H - inset * 2);
            DrawGlass(g, lr, 24f, false);
            var card = new RectangleF(364 + inset, inset, W - 364 - inset * 2, H - inset * 2);
            DrawGlass(g, card, 24f, true);
        }
        else
        {
            var card = new RectangleF(inset, inset, W - inset * 2, H - inset * 2);
            DrawGlass(g, card, 24f, true);
        }


        // 标题行：momo图标 + 「喵步/喵数」粉色圆角底（靠左），「大喵足迹」名称在右侧、不加背景
        IconBank.Draw(g, showDataView ? "momo-number" : "momo-step",
            new RectangleF(mainOff + 10, 23, 24, 24));
        var titlePill = new RectangleF(mainOff + 40, 22, 62, 26);
        using (var cp = GlassUI.Round(titlePill, 13))
        using (var cb = new SolidBrush(Color.FromArgb(232, 127, 174)))
            g.FillPath(cb, cp);
        using (var f = new Font("Microsoft YaHei", 10.5f, FontStyle.Bold))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        using (var tb = new SolidBrush(Color.White))
            g.DrawString(showDataView ? "喵数" : "喵步", f, tb, titlePill, sf);
    }

    void SetTipText(Control c, string text)
    {
        if (tips == null || c == null || c.IsDisposed) return;
        if (tips.GetToolTip(c) == text) return;   // 相同文字不重复设置，避免 ToolTip 闪烁
        tips.SetToolTip(c, text);
    }

    void SyncBatchDeleteBtn()
    {
        if (btnBatchDelete == null) return;
        bool inBatch = showDataView ? (dataPanel != null && dataPanel.BatchMode) : (timeline != null && timeline.BatchMode);
        int cnt = showDataView ? (dataPanel == null ? 0 : dataPanel.SelectedCount) : (timeline == null ? 0 : timeline.SelectedCount);
        bool show = inBatch;
        btnBatchDelete.Visible = show;
        if (show)
        {
            var r = BatchDeleteBtnRect;
            btnBatchDelete.Text = "删除选中(" + cnt + ")";
            btnBatchDelete.SetBounds((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height);
            btnBatchDelete.BringToFront();
            if (btnBatchDelete.Parent != null) btnBatchDelete.Parent.Controls.SetChildIndex(btnBatchDelete, 0);
            btnBatchDelete.Invalidate();
        }
        if (btnBatchTime != null)
        {
            bool showTime = show && !showDataView;
            btnBatchTime.Visible = showTime;
            if (showTime)
            {
                var r = BatchTimeBtnRect;
                btnBatchTime.Text = "批量改时间";
                btnBatchTime.SetBounds((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height);
                btnBatchTime.BringToFront();
                if (btnBatchTime.Parent != null) btnBatchTime.Parent.Controls.SetChildIndex(btnBatchTime, 0);
                btnBatchTime.Invalidate();
            }
        }
        if (btnSelectAll != null)
        {
            btnSelectAll.Visible = show;
            if (show)
            {
                var r = BatchSelectAllBtnRect;
                btnSelectAll.Text = "全选";
                btnSelectAll.SetBounds((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height);
                btnSelectAll.BringToFront();
                if (btnSelectAll.Parent != null) btnSelectAll.Parent.Controls.SetChildIndex(btnSelectAll, 0);
                btnSelectAll.Invalidate();
            }
        }
        if (btnBatchRange != null) btnBatchRange.Visible = false;
    }

    // 记录批量删除按钮位置供点击检测
    public RectangleF BatchDeleteBtnRect
    {
        get
        {
            string txt = "删除选中(N)";
            using (var f = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold))
            {
                var sz = TextRenderer.MeasureText(CreateGraphics(), txt, f);
                int top = timeline != null ? timeline.Top - 30 : 120;
                return new RectangleF(mainOff + 16, top, sz.Width + 24, sz.Height + 8);
            }
        }
    }

    public RectangleF BatchTimeBtnRect
    {
        get
        {
            var d = BatchDeleteBtnRect;
            using (var f = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold))
            {
                var sz = TextRenderer.MeasureText(CreateGraphics(), "批量改时间", f);
                return new RectangleF(d.Right + 8, d.Y, sz.Width + 24, d.Height);
            }
        }
    }

    public RectangleF BatchSelectAllBtnRect
    {
        get
        {
            var d = BatchTimeBtnRect;
            using (var f = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold))
            {
                var sz = TextRenderer.MeasureText(CreateGraphics(), "全选", f);
                return new RectangleF(d.Right + 8, d.Y, sz.Width + 24, d.Height);
            }
        }
    }

    public RectangleF BatchRangeBtnRect
    {
        get
        {
            var d = showDataView ? BatchDeleteBtnRect : BatchTimeBtnRect;
            using (var f = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold))
            {
                var sz = TextRenderer.MeasureText(CreateGraphics(), "选择到这里", f);
                return new RectangleF(d.Right + 8, d.Y, sz.Width + 24, d.Height);
            }
        }
    }

    static Rectangle UnionBounds(params Control[] cs)
    {
        Rectangle r = Rectangle.Empty;
        foreach (var c in cs)
        {
            if (c == null) continue;
            if (r.IsEmpty) r = c.Bounds; else r = Rectangle.Union(r, c.Bounds);
        }
        return r;
    }

    static RectangleF InflateRect(Rectangle r, float x, float y)
    {
        return new RectangleF(r.X - x, r.Y - y, r.Width + x * 2, r.Height + y * 2);
    }
    void DrawIsland(Graphics g, RectangleF r, float radius)
    {
        for (int i = 3; i >= 1; i--)
            using (var sb = new SolidBrush(Color.FromArgb(7, 0, 0, 0)))
                using (var sp = GlassUI.Round(new RectangleF(r.X - i, r.Y - i + 2, r.Width + i * 2, r.Height + i * 2), radius + i))
                    g.FillPath(sb, sp);
        using (var path = GlassUI.Round(r, radius))
        {
            using (var b = new SolidBrush(Color.White)) g.FillPath(b, path);
            using (var pen = new Pen(Color.FromArgb(232, 234, 240), 1f)) g.DrawPath(pen, path);
        }
    }
    void DrawGlass(Graphics g, RectangleF r, float radius, bool main)
    {
        // 先填略大的圆角白底覆盖锯齿，再画边框
        var fillR = new RectangleF(r.X - 5, r.Y - 5, r.Width + 10, r.Height + 10);
        using (var fillPath = GlassUI.Round(fillR, radius + 3))
        using (var b = new SolidBrush(Color.White))
            g.FillPath(b, fillPath);
        using (var path = GlassUI.Round(r, radius))
        using (var pen = new Pen(Color.FromArgb(215, 220, 230), 1f))
            g.DrawPath(pen, path);
    }
    public bool LibraryOpen { get { return libraryOpen; } }
    public void CloseLibraryPublic() { CloseLibrary(); }

    public void OpenLibrary(List<LibItem> items)
    {
        if (!libraryOpen) SetLibraryMode(true);
        lib.SetItems(items);
        lib.Visible = true;
        lib.BringToFront();
        Invalidate();
    }

    public void RefreshLibrary(List<LibItem> items) { lib.SetItems(items); }
    public void RefreshLibrary(List<LibItem> items, string selectedName) { lib.SetItems(items, selectedName); }

    bool resizingForCards;

    void ApplyPreferredHeight(int h)
    {
        if (!libraryOpen || resizingForCards) return;
        h = Math.Max(420, Math.Min(900, h));
        if (ClientSize.Height == h) return;
        resizingForCards = true;
        try
        {
            ClientSize = new Size(ClientSize.Width, h);
            LayoutForHeight();
        }
        finally { resizingForCards = false; }
    }

    // 卡片行数变化时：同步调整两个面板高度/可见的喵步、喵数行数
    void LayoutForHeight()
    {
        int H = ClientSize.Height;
        if (timeline != null) timeline.Height = Math.Max(120, H - timeline.Top - 62);
        if (dataPanel != null) dataPanel.Height = Math.Max(120, H - 58 - 62);
        if (btnSave != null) btnSave.Top = H - 53;
        if (btnUndo != null) btnUndo.Top = H - 53;
        if (btnRedo != null) btnRedo.Top = H - 53;
        if (btnReset != null) btnReset.Top = H - 53;
        if (btnLibrary != null) btnLibrary.Top = H - 62;
        if (btnAdd != null) btnAdd.Top = H - 64;
        if (lblToast != null) lblToast.SetBounds(mainOff + 26, H - 162, 420, 92);
        if (lib != null && libraryOpen) lib.SetBounds(1, 1, 345, H - 2);
        if (timeline != null) Invalidate();
    }

    void SetLibraryMode(bool open)
    {
        int target = open ? 364 : 0;
        int delta = target - mainOff;
        if (delta != 0)
        {
            foreach (Control c in Controls) if (c != lib) c.Left += delta;
            mainOff = target;
        }
        libraryOpen = open;
        int mainW = 456, libW = 348, gap = 16;
        int targetH = lib.PreferredHeight;
        targetH = Math.Max(420, Math.Min(900, targetH));
        ClientSize = new Size(open ? libW + gap + mainW : mainW, targetH);
        if (delta != 0) Left -= delta;
        if (open)
        {
            var wa = Screen.FromControl(this).WorkingArea;
            if (Left + ClientSize.Width > wa.Right) Left = Math.Max(wa.Left, wa.Right - ClientSize.Width);
            lib.SetBounds(1, 1, libW - 3, ClientSize.Height - 2);
        }
        lib.Visible = open;
        lib.BringToFront();
        ClearToasts();
        LayoutForHeight();
        ApplyRegion();
        Invalidate();
        BeginInvoke(new Action(() => CaptureBackdrop()));
    }

    void CloseLibrary()
    {
        if (!libraryOpen) return;
        SetLibraryMode(false);
    }

    void ApplyRegion()
    {
        try
        {
            int W = ClientSize.Width, H = ClientSize.Height;
            if (libraryOpen)
            {
                // 两个独立圆角矩形，中间留空隙
                int libW = 348, gap = 16;
                var rLeft = GlassUI.Round(new RectangleF(0, 0, libW, H), 24);
                var rRight = GlassUI.Round(new RectangleF(libW + gap, 0, W - libW - gap, H), 24);
                var reg = new Region(rLeft);
                reg.Union(rRight);
                Region = reg;
            }
            else
            {
                var r1 = GlassUI.Round(new RectangleF(0, 0, W, H), 24);
                Region = new Region(r1);
            }
        }
        catch { }
    }

    public void BeginLibraryNameEdit(string name)
    {
        if (lib != null) lib.BeginNameEdit(name);
    }

    void UpdateStepBatchUi()
    {
        if (lblTimeline == null || timeline == null) return;
        lblTimeline.Text = timeline.BatchMode ? "喵步 · 已选 " + timeline.SelectedCount : "喵步";
        btnStepBatch.Active = timeline.BatchMode;
        btnStepBatch.Invalidate();
        if (tips != null) SetTipText(btnStepBatch, timeline.BatchMode ? "退出批量选择" : "批量选择喵步");
        SyncBatchDeleteBtn();
    }

    public void ClearRowSelection()
    {
        selectedStep = -1;
        previewActive = false;
        Emit("clear-selection");
    }

    public void ClearPreview()
    {
        if (!previewActive) return;
        previewActive = false;
        Emit("clear-selection");
    }

    class ClickAwayFilter : IMessageFilter
    {
        readonly PanelForm f;
        public ClickAwayFilter(PanelForm form) { f = form; }
        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x0201 && m.Msg != 0x0203 && m.Msg != 0x0204 && m.Msg != 0x020A) return false;
            var c = Control.FromHandle(m.HWnd);
            if (c == null || c.FindForm() != f) return false;
            Point pt = f.PointToClient(Control.MousePosition);
            f.editCtx = f.ContextAt(pt);

            // 未选大喵足迹：主界面只允许展开足迹/切换喵步喵数/关闭/拖动窗口
            if (!f.HasSelectedFootprint && !f.AllowWhenNoFootprint(pt, c))
            {
                if (m.Msg == 0x0201) f.ShowToast("请先选中一张足迹卡片");
                return true;
            }

            // 播放中：除播放键外，点击任何地方都退出播放
            bool onPlay = c == f.btnPlay || (f.btnPlay != null && f.btnPlay.Bounds.Contains(pt));
            if (f.playing)
            {
                f.playing = false;
                if (onPlay) f.suppressPlayToggle = true;
                f.Emit("stop");
            }

            // 点击喵步名称编辑框以外的任意区域：提交编辑，并取消该行选中状态
            if (f.timeline != null && f.timeline.IsEditingText && !f.timeline.IsEditBox(m.HWnd))
            {
                f.timeline.CommitTextEdit();
                f.timeline.ClearHighlight();
                var tc = Control.FromHandle(m.HWnd);
                if (tc == f.timeline || (f.timeline != null && f.timeline.Bounds.Contains(pt))) f.timeline.SuppressNextClick();
                f.ClearRowSelection();
            }
            if (f.dataPanel != null && f.dataPanel.IsEditingText && !f.dataPanel.IsEditBox(m.HWnd))
                f.dataPanel.CommitEditPublic();
            if (f.lib != null && f.lib.IsEditingName && !f.lib.IsNameBox(m.HWnd))
                f.lib.CommitNameEditPublic();

            // 喵步行选中后的“下一次点击取消”由 TimelinePanel.OnMouseDown 自己处理；
            // 这里只处理“点击发生在时间线之外”的情况：清掉喵步选中，再让这次点击正常执行。
            bool editingRowTitle = f.timeline != null && f.timeline.IsEditingText;
            bool clickInsideTimeline = f.timeline != null &&
                (c == f.timeline || f.timeline.Bounds.Contains(pt));
            bool onBatchControl = c == f.btnBatchDelete || c == f.btnBatchTime || c == f.btnSelectAll || c == f.btnBatchRange
                || (f.btnBatchDelete != null && f.btnBatchDelete.Visible && f.btnBatchDelete.Bounds.Contains(pt))
                || (f.btnBatchTime != null && f.btnBatchTime.Visible && f.btnBatchTime.Bounds.Contains(pt))
                || (f.btnSelectAll != null && f.btnSelectAll.Visible && f.btnSelectAll.Bounds.Contains(pt));
            bool rowSelected = f.previewActive || f.selectedStep >= 0
                || (f.timeline != null && f.timeline.HasSelection);
            if ((m.Msg == 0x0201 || m.Msg == 0x0203 || m.Msg == 0x0204)
                && rowSelected && !editingRowTitle && !clickInsideTimeline && !onBatchControl)
            {
                f.ClearRowSelection();
                if (f.timeline != null) f.timeline.ClearHighlight();
            }
            if (f.dataPanel != null && f.dataPanel.ActiveIndex >= 0)
            {
                var dp0 = new Point(pt.X - f.dataPanel.Left, pt.Y - f.dataPanel.Top);
                if (!f.dataPanel.IsRowAt(dp0)) f.dataPanel.SetActive(-1);
            }

            // 批量选择：点击列表/卡片以外区域自动退出
            // 批量模式只通过批量选择按钮退出；点击空白处不退出，避免按钮点击被误判
            // 大喵足迹的取消选中由 LibraryPanel.OnMouseDown 内部精确处理
            // （仅点击卡片网格空白区才取消），全局钩子不再代为 ClearSelection。
            if (m.Msg != 0x020A && f.lib != null && f.lib.BatchMode)
            {
                var lp = f.lib.PointToClient(Control.MousePosition);
                if (!f.lib.IsBatchKeepPoint(lp)) f.lib.ExitBatch();
            }
            return false;
        }
    }

    public void CommitPendingEdits()
    {
        try { if (timeline != null) timeline.CommitInlineEdit(); } catch { }
        try { if (dataPanel != null) dataPanel.CommitEditPublic(); } catch { }
        try { if (lib != null) lib.CommitNameEditPublic(); } catch { }
    }

    public List<DataPanel.DataRow> ExportDataRows()
    {
        return dataPanel == null ? null : dataPanel.ExportRows();
    }

    public void SetDataContextKey(string key)
    {
        if (dataPanel != null) dataPanel.SetDataContextKey(key);
    }

    public void LoadDataRows(List<DataPanel.DataRow> rows)
    {
        if (dataPanel == null || rows == null) return;
        loadingDataRows = true;
        try { dataPanel.LoadRows(rows); }
        finally { loadingDataRows = false; }
        ApplyHistoryVisibility();
    }

    void RequestDataRowsSave()
    {
        if (loadingDataRows || dataPanel == null || !dataPanel.UserEdited) return;
        if (DataRowsSaveRequested != null) DataRowsSaveRequested();
    }

    public void BeforeContextSwitch()
    {
        try { if (timeline != null) timeline.CommitInlineEdit(); } catch { }
        try { if (dataPanel != null && dataPanel.IsEditingText) dataPanel.CommitEditPublic(); } catch { }
        try
        {
            if (dataPanel != null && dataPanel.IsEditingText) dataPanel.CommitEditPublic();
            RequestDataRowsSave();
            if (showDataView) { if (dataPanel != null) dataPanel.Save(); }
            else if (AutoSaveRequested != null) AutoSaveRequested();
        }
        catch { }
    }

    public void AfterContextSwitch()
    {
        ClearToasts();
        try { if (dataPanel != null) dataPanel.ResetForNewContext(); } catch { }
        try { if (HistoryResetRequested != null) HistoryResetRequested(); } catch { }
        try { if (DataRowsReloadRequested != null) DataRowsReloadRequested(); } catch { }
        ApplyHistoryVisibility();
    }

    // 喵数/喵步视图切换：保留当前喵数内容和撤销/重做历史，不重新读文件
    public void AfterViewSwitch()
    {
        ClearToasts();
        ApplyHistoryVisibility();
    }

    public void ExitTransientStates()
    {
        if (playing) { playing = false; Emit("stop"); }
        try { if (timeline != null) timeline.CommitInlineEdit(); } catch { }
        try { if (dataPanel != null && dataPanel.IsEditingText) dataPanel.CommitEditPublic(); } catch { }
        ClearPreview();
        try { if (timeline != null && timeline.BatchMode) { timeline.SetBatchMode(false); UpdateStepBatchUi(); } } catch { }
        try { if (dataPanel != null && dataPanel.BatchMode) { dataPanel.SetBatchMode(false); SyncBatchDeleteBtn(); } } catch { }
        try { if (lib != null && lib.BatchMode) lib.ExitBatch(); } catch { }
        try { if (lib != null) lib.CommitNameEditPublic(); } catch { }
        try { if (dataPanel != null) dataPanel.SetActive(-1); } catch { }
        selectedStep = -1;
        if (btnStepBatch != null) { btnStepBatch.Active = false; btnStepBatch.Invalidate(); }
    }

    public void EndTextEdit()
    {
        if (timeline != null) timeline.CommitInlineEdit();
    }

    public void SetTimelineName(string name)
    {
        timelineName = string.IsNullOrEmpty(name) ? "未选择大喵足迹" : name;
        if (lblStatus != null) SetText(lblStatus, timelineName);
        Invalidate();
    }

    public void ShowToast(string text)
    {
        if (showDataView && dataPanel != null) { dataPanel.ShowToast(text); return; }
        if (lblToast == null) return;
        lblToast.SetBounds(mainOff + 26, ClientSize.Height - 162, 420, 92);
        lblToast.Push(text);
    }

    public void ClearToasts()
    {
        if (lblToast != null) lblToast.Clear();
        if (dataPanel != null) dataPanel.ClearToasts();
        if (lib != null) lib.ClearToasts();
    }

    public void EditTextAt(int index)
    {
        if (timeline != null) timeline.BeginTextEdit(index);
    }
    public void EnterCompact(string text)
    {
        if (compact) return;
        compact = true;
        compactPrev = ClientSize;
        compactLib = libraryOpen;
        compactVis = new System.Collections.Generic.Dictionary<Control, bool>();
        foreach (Control c in Controls)
        {
            if (c == compactLabel) continue;
            compactVis[c] = c.Visible;
            c.Visible = false;
        }
        compactLabel.Text = "📍  " + text;
        compactLabel.SetBounds(mainOff + 24, 30, 364, 70);
        compactLabel.Visible = true;
        compactLabel.BringToFront();
        ClientSize = new Size(456, 128);
        ApplyRegion();
        Invalidate();
    }

    public void ExitCompact()
    {
        if (!compact) return;
        compact = false;
        compactLabel.Visible = false;
        if (compactVis != null) foreach (var kv in compactVis) { try { kv.Key.Visible = kv.Value; } catch { } }
        compactVis = null;
        ClientSize = new Size(compactLib ? 820 : 456, 648);
        ApplyRegion();
        Invalidate();
    }
    void HookStepBatchExit()
    {
        foreach (Control c in Controls)
        {
            if (c == timeline || c == btnStepBatch || c == btnBatchDelete || c == btnBatchTime || c == btnBatchRange || c == btnSelectAll) continue;
            c.MouseDown += (s, e) =>
            {
                if (timeline != null && timeline.BatchMode)
                {
                    timeline.SetBatchMode(false);
                    UpdateStepBatchUi();
                    ShowToast("已退出批量选择");
                }
            };
        }
    }
    bool histUndo, histRedo;

    public void SetHistoryState(bool canUndo, bool canRedo)
    {
        histUndo = canUndo; histRedo = canRedo;
        ApplyHistoryVisibility();
    }

    void ApplyHistoryVisibility()
    {
        bool u = histUndo, r = histRedo;
        if (showDataView && dataPanel != null) { u = dataPanel.CanUndo; r = dataPanel.CanRedo; }
        if (btnUndo != null) { btnUndo.Enabled = u; btnUndo.Visible = u; }
        if (btnRedo != null) { btnRedo.Enabled = r; btnRedo.Visible = r; }
    }

    public void RenameLibraryItemInPlace(string oldName, string newName) { if (lib != null) lib.RenameItemInPlace(oldName, newName); }
    public void SetLibraryHistoryState(bool canUndo, bool canRedo) { if (lib != null) lib.SetLibraryHistoryState(canUndo, canRedo); }
    public void ShowLibraryToast(string text) { if (lib != null) lib.ShowToast(text); }
    public void SetLibrarySort(LibraryPanel.SortMode mode) { if (lib != null) lib.SetSortMode(mode); }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312)
        {
            if (HotkeyPressed != null) HotkeyPressed(m.WParam.ToInt32());
            return;
        }
        base.WndProc(ref m);
    }

    static void SetText(Label label, string text)
    {
        if (label.Text != text) label.Text = text;
    }

    public void UpdateState(ControllerState st)
    {
        if (lblStep != null) lblStep.Visible = false;
        previewActive = st.Preview;
        playing = !st.Paused && st.OverlayVisible;
        SetText(lblTime, (st.Time / 1000.0).ToString("0.0") + "s / " + (st.Total / 1000.0).ToString("0.0") + "s");
        bar.Value = st.Total > 0 ? (float)(st.Time / st.Total) : 0f;
        CircleButton.IconKind2 playIcon = st.Paused ? CircleButton.IconKind2.Play : CircleButton.IconKind2.Pause;
        if (btnPlay.Icon != playIcon) { btnPlay.Icon = playIcon; btnPlay.Invalidate(); }
        if (tips != null) SetTipText(btnPlay, st.Paused ? "继续播放" : "暂停");

        // 未选中任何大喵足迹时：无论 Controller 传来什么，都强制清空喵步/喵数，
        // 避免切换喵步/喵数按钮时把上一次的卡片数据"恢复"出来。
        if (!HasSelectedFootprint)
        {
            timeline.SetRows(new List<StepRow>(), -1);
            if (dataPanel != null) dataPanel.SetRows(new List<DataPanel.DataRow>());
            selectedStep = -1;
            if (lblEmpty != null) lblEmpty.Visible = true;
            Invalidate();
            return;
        }

        timeline.SetRows(st.Steps, st.Current);
        selectedStep = st.Current;

        // 填充喵数参数行
        string sampleParam = "3OCLoZU0D+G6WHgn2yWhd8X6T8vYId78gLX1C2iVDMxi1uOrY4ttINJNXL7uD+x4FVahWafZKHCcuv5koo2V2nmRVA8oFfchR/0dSXwixkt0yz2OLT1vzFFGeg/gz7B90j0VaFn6E2rPoFzEkYwMh6SP9DtWW3mIegmv8tT5sGXM8kuOKLeAVipJ9rlCcGLlwI1kbXTces979PlwaBe2aVyiRadNGXeoRsTstZLTpUnwLmtNGhnOkrM0v2XIl+61JGPKp1S3bNcuv78jBmaLww==";
        if (dataPanel != null && !dataPanel.UserEdited && dataPanel.Count != st.Steps.Count)
            dataPanel.SetSampleParams(st.Steps.Count, sampleParam);
        if (lblEmpty != null) lblEmpty.Visible = st.Steps.Count == 0;
        if (btnLoop.Accent != st.Loop) { btnLoop.Accent = st.Loop; btnLoop.Invalidate(); }
        SetTipText(btnLoop, st.Loop ? "循环：开" : "循环：关");

        if (!string.IsNullOrEmpty(st.Error))
        {
            lblError.Text = "⚠ " + st.Error;
            lblError.Visible = true;
        }
        else lblError.Visible = false;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            var pill = new Rectangle(mainOff + 10, 22, 92, 26);
            if (pill.Contains(e.Location))
            {
                BeforeContextSwitch();
                ClearToasts();
                showDataView = !showDataView;
                timeline.Visible = !showDataView;
                dataPanel.Visible = showDataView;
                if (btnClear != null) btnClear.Visible = showDataView;
                SetTipText(btnReset, showDataView ? "恢复初始喵数" : "恢复默认设置");
                ApplyHistoryVisibility();
                // 喵数视图下隐藏播放器和进度条
                btnPlay.Visible = !showDataView;
                btnReplay.Visible = !showDataView;
                btnRec.Visible = !showDataView;
                btnLoop.Visible = !showDataView;
                bar.Visible = !showDataView;
                lblTime.Visible = !showDataView;
                btnPrev.Visible = !showDataView;
                btnNext.Visible = !showDataView;
                // 批量按钮移到关闭按钮左侧，大小与关闭一致 28x28，y=22
                btnStepBatch.SetBounds(mainOff + 456 - 72, 22, 28, 28);
                if (showDataView) dataPanel.BringToFront();
                else timeline.BringToFront();
                AfterViewSwitch();
                Invalidate();
                return;
            }

            // 批量删除按钮点击
            bool inBatch = showDataView ? dataPanel.BatchMode : timeline.BatchMode;
            int selCount = showDataView ? dataPanel.SelectedCount : timeline.SelectedCount;
            if (inBatch && selCount > 0 && BatchDeleteBtnRect.Contains(e.Location))
            {
                if (showDataView)
                {
                    var toDel = dataPanel.GetSelectedIndices();
                    toDel.Sort(); toDel.Reverse();
                    foreach (var i in toDel) dataPanel.DeleteRow(i);
                    dataPanel.SetBatchMode(false);
                    btnStepBatch.Active = false;
                    btnStepBatch.Invalidate();
                    SyncBatchDeleteBtn();
                }
                else
                {
                    timeline.TriggerBatchDelete();
                    UpdateStepBatchUi();
                }
                Invalidate();
                return;
            }

            // 批量模式只通过批量选择按钮退出；点击列表外不退出
        }
        base.OnMouseDown(e);
    }
}

/// <summary>批量选择按钮：默认白底，选中批量模式时粉底，图标为列表+勾</summary>
public class BatchSelectButton : Control
{
    public bool Active;
    bool hover;
    public BatchSelectButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(1, 1, Width - 2, Height - 2);
        using (var b = new SolidBrush(Active ? Color.FromArgb(242, 168, 204) : (hover ? Color.FromArgb(240, 242, 246) : Color.FromArgb(246, 247, 250))))
            g.FillEllipse(b, r);
        using (var pen = new Pen(Color.FromArgb(220, Active ? 255 : 226, Active ? 255 : 229, Active ? 255 : 236), 1.1f))
            g.DrawEllipse(pen, r);
        var c = Active ? Color.White : Color.FromArgb(236, 118, 165);
        Icons.List(g, new RectangleF(4, 6, 16, 14), c);
        Icons.Check(g, new RectangleF(12, 13, 11, 11), c);
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
}
/// <summary>右下角悬浮圆形按钮（粉底白色矢量图标）</summary>
public class PinkIconCircle : Control
{
    public string IconName = "list";
    bool hover;
    public PinkIconCircle()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(1, 1, Width - 2, Height - 2);
        using (var b = new SolidBrush(hover ? Color.FromArgb(238, 148, 190) : Color.FromArgb(242, 168, 204)))
            g.FillEllipse(b, rect);
        var ir = RectangleF.Inflate(rect, -rect.Width * 0.28f, -rect.Height * 0.28f);
        if (IconName == "list") Icons.List(g, ir, Color.White);
        else Icons.Plus(g, ir, Color.White);
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
}
/// <summary>细进度条（玻璃轨道 + 薄荷绿填充）</summary>
public class ProgressBarPanel : Panel
{
    float value;
    public ProgressBarPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }
    public float Value
    {
        get { return value; }
        set { float v = Math.Max(0f, Math.Min(1f, value)); if (Math.Abs(v - this.value) < 0.001f) return; this.value = v; Invalidate(); }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var track = new RectangleF(0, 0, Width - 1, Height - 1);
        using (var b = new SolidBrush(Color.FromArgb(90, 255, 255, 255)))
            using (var p = GlassUI.Round(track, Height / 2f)) g.FillPath(b, p);
        using (var pen = new Pen(Color.FromArgb(60, 120, 128, 142), 1f))
            using (var p = GlassUI.Round(track, Height / 2f)) g.DrawPath(pen, p);
        float w = (Width - 1) * value;
        if (w > 2)
        {
            var fill = new RectangleF(0, 0, w, Height - 1);
            using (var b = new LinearGradientBrush(new RectangleF(0, 0, Math.Max(2, w), Height), Color.FromArgb(230, GlassUI.Mint), Color.FromArgb(230, GlassUI.MintDeep), LinearGradientMode.Horizontal))
                using (var p = GlassUI.Round(fill, Height / 2f)) g.FillPath(b, p);
            using (var pen = new Pen(Color.FromArgb(90, GlassUI.Mint), 3f))
                using (var p = GlassUI.Round(new RectangleF(1, 1, w - 2, Height - 3), Height / 2f)) g.DrawPath(pen, p);
        }
    }
}

/// <summary>圆形毛玻璃按钮（新增一步的「+」）</summary>
public class RoundIconButton : Control
{
    public string Tip = "";
    bool hover;
    public RoundIconButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(1.5f, 1.5f, Width - 4, Height - 4);

        // 阴影
        for (int i = 3; i >= 1; i--)
            using (var b = new SolidBrush(Color.FromArgb(5, 0, 0, 0)))
                g.FillEllipse(b, RectangleF.Inflate(rect, i * 1.2f, i * 1.4f));

        // 毛玻璃圆底
        using (var b = new SolidBrush(Color.FromArgb(hover ? 200 : 150, 255, 255, 255)))
            g.FillEllipse(b, rect);
        using (var pen = new Pen(Color.FromArgb(hover ? 140 : 80, 255, 255, 255), 1.2f))
            g.DrawEllipse(pen, rect);

        // 顶部高光
        var hi = new RectangleF(rect.X + 2, rect.Y + 1.5f, rect.Width - 4, rect.Height * 0.5f);
        var st = g.Save();
        g.SetClip(rect);
        using (var b = new LinearGradientBrush(hi, Color.FromArgb(50, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical))
            g.FillEllipse(b, hi);
        g.Restore(st);

        // 矢量 +
        float cx = Width / 2f, cy = Height / 2f;
        float l = Math.Min(Width, Height) * 0.18f;
        using (var pen = new Pen(hover ? GlassUI.MintDeep : Color.FromArgb(200, GlassUI.Mint), 2f))
        {
            pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
            g.DrawLine(pen, cx - l, cy, cx + l, cy);
            g.DrawLine(pen, cx, cy - l, cx, cy + l);
        }
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
}

static class NativeMethods
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    public static extern bool ReleaseCapture();
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
}














/// <summary>上下三角按钮（上一步 / 下一步）— 毛玻璃胶囊 + 矢量箭头</summary>
public class TriangleButton : Control
{
    public bool Up = true;
    bool hover;
    bool pressed;
    public TriangleButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float cx = Width / 2f, cy = Height / 2f;

        // 无白底，直接画箭头
        Color arrowColor = pressed ? GlassUI.MintDeep : (hover ? GlassUI.MintDeep : Color.FromArgb(200, GlassUI.MintDeep));
        using (var pen = new Pen(arrowColor, 2.2f))
        {
            pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
            if (Up)
            {
                g.DrawLines(pen, new[] {
                    new PointF(cx - 7, cy + 3),
                    new PointF(cx, cy - 4),
                    new PointF(cx + 7, cy + 3)
                });
            }
            else
            {
                g.DrawLines(pen, new[] {
                    new PointF(cx - 7, cy - 3),
                    new PointF(cx, cy + 4),
                    new PointF(cx + 7, cy - 3)
                });
            }
        }
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { pressed = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
}



















































































public class FloatingActionButton : Control
{
    Region pillRegion;

    public FloatingActionButton()
    {
        // 不用 OptimizedDoubleBuffer：透明控件配合父窗体 Region 裁剪时，
        // 双缓冲会先把 Transparent 背景铺成白色矩形，胶囊圆角外就会露出白底。
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        ForeColor = Color.White;
        Font = new Font("Microsoft YaHei", 9f, FontStyle.Bold);
        Cursor = Cursors.Hand;
        Size = new Size(96, 32);
    }

    // 不画任何背景，避免白色矩形底
    protected override void OnPaintBackground(PaintEventArgs e) { }

    void UpdatePillRegion()
    {
        var old = pillRegion;
        using (var path = GlassUI.Round(new RectangleF(0.5f, 0.5f, Math.Max(1, Width - 1), Math.Max(1, Height - 1)), 14))
            pillRegion = new Region(path);
        Region = pillRegion;
        if (old != null) old.Dispose();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdatePillRegion();
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        UpdatePillRegion();
        Invalidate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdatePillRegion();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var path = GlassUI.Round(new RectangleF(0.5f, 0.5f, Math.Max(1, Width - 1), Math.Max(1, Height - 1)), 14))
        {
            using (var b = new SolidBrush(Color.FromArgb(242, 168, 204))) g.FillPath(b, path);
        }
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, Color.White,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && pillRegion != null) { pillRegion.Dispose(); pillRegion = null; }
        base.Dispose(disposing);
    }
}

public class ToastStack : Control
{
    class Item { public string Text; public long Expire; }
    readonly List<Item> items = new List<Item>();
    Timer timer;
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x20; return cp; } // WS_EX_TRANSPARENT：鼠标穿透
    }
    protected override void OnPaintBackground(PaintEventArgs e) { /* 不画任何背景，避免白色矩形 */ }

    public ToastStack()
    {
        // 不用 OptimizedDoubleBuffer：透明控件在父窗体 Region 裁剪下会被缓冲成黑色底
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Font = new Font("Microsoft YaHei", 9f, FontStyle.Bold);
        ForeColor = Color.FromArgb(214, 90, 140);
        Visible = false;
    }
    void UpdateRegion()
    {
        // 用 Region 把胶囊外的部分裁掉，杜绝黑色矩形
        if (items.Count == 0) { Region = null; return; }
        var paths = new System.Drawing.Drawing2D.GraphicsPath();
        int lineH = 26, gap = 3;
        for (int i = 0; i < items.Count; i++)
        {
            int y = Height - (items.Count - i) * (lineH + gap) + gap;
            if (y < 0) continue;
            string text = items[i].Text;
            int w = Math.Min(Width, TextRenderer.MeasureText(text, Font).Width + 26);
            int x = (Width - w) / 2;
            paths.AddPath(GlassUI.Round(new RectangleF(x, y, w, lineH), 12), false);
        }
        Region = new Region(paths);
    }
    public void Push(string text)
    {
        items.Add(new Item { Text = "✓ " + text, Expire = Environment.TickCount + 1800 });
        if (items.Count > 3) items.RemoveAt(0);
        Visible = true; BringToFront();
        UpdateRegion();
        if (timer == null)
        {
            timer = new Timer(); timer.Interval = 150;
            timer.Tick += (s, e) =>
            {
                long now = Environment.TickCount;
                int before = items.Count;
                items.RemoveAll(i => i.Expire < now);
                if (items.Count == 0)
                {
                    timer.Stop();
                    Visible = false;
                    Region = null;
                    Invalidate();
                }
                else if (items.Count != before)
                {
                    // 只有实际有条目消失时才改 Region/重绘，
                    // 不能每 150ms 都重设 Region，否则提示会持续闪烁
                    UpdateRegion();
                    Invalidate();
                }
            };
        }
        timer.Start(); Invalidate();
    }
    public void Clear()
    {
        items.Clear();
        if (timer != null) timer.Stop();
        Visible = false; Region = null; Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int lineH = 26, gap = 3;
        for (int i = 0; i < items.Count; i++)
        {
            int y = Height - (items.Count - i) * (lineH + gap) + gap;
            if (y < 0) continue;
            string text = items[i].Text;
            int w = Math.Min(Width, TextRenderer.MeasureText(text, Font).Width + 26);
            int x = (Width - w) / 2;
            var r = new RectangleF(x, y, w, lineH);
            // 粉色圆角胶囊：填充和边框，无白色底
            using (var path = GlassUI.Round(r, 12))
            {
                using (var b = new SolidBrush(Color.FromArgb(253, 232, 240))) g.FillPath(b, path);
                using (var pen = new Pen(Color.FromArgb(244, 205, 222), 1f)) g.DrawPath(pen, path);
            }
            TextRenderer.DrawText(g, text, Font, new Rectangle(x, y, w, lineH), ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}

public class ToastLabel : Control
{
    public ToastLabel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Font = new Font("Microsoft YaHei", 9f, FontStyle.Bold);
        ForeColor = Color.FromArgb(214, 90, 140);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdateRegion();
    }

    void UpdateRegion()
    {
        // 无背景，不需要 Region 裁剪
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        // 不画背景和边框，只绘制文字，让提示浮在列表上
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, ForeColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}


public class VectorButton : Control
{
    public bool ImportGlyph;
    bool hover;
    public VectorButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
        if (hover)
            using (var b = new SolidBrush(Color.FromArgb(36, 242, 168, 204))) g.FillEllipse(b, r);
        var ir = RectangleF.Inflate(r, -r.Width * 0.20f, -r.Height * 0.20f);
        Color c = hover ? Color.FromArgb(232, 127, 174) : Color.FromArgb(130, 136, 146);
        if (ImportGlyph) Icons.Import(g, ir, c); else Icons.Share(g, ir, c);
    }
}






















































