// 全屏步骤编辑器：选框 + 实时预览 + 形状/边框/颜色/文字/描边闪烁，全部在选框附近操作
// 勾 = 确定（同 Enter），叉 = 取消（同 Esc）
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

public class StepPickerForm : Form
{
    public StepDef Result;
    public bool Ok;

    readonly StepDef source;
    readonly Config config;
    Bitmap shot;
    Rectangle screenRect;
    Rectangle sel;
    bool hasSel;
    bool dragging;
    bool moving;
    int handle = -1;
    Point startPoint;
    Rectangle startRect;
    const int HandleSize = 8;
    const int SnapDistance = 10;
    Rectangle[] snapRects = new Rectangle[0];
    Rectangle snapLine = Rectangle.Empty;

    // 工具条
    Panel toolbar;
    ComboBox cbShape, cbStyle;
    Button btnColor;
    Button btnTextBg;
    Color textBgColor;
    TextBox tbText, tbWidth;
    ToggleSwitch tglBlink;
    Label lblBlink;
    GlassTextButton btnMore;
    Panel coordsPanel;
    CheckBox chkRelative;
    TextBox tbX, tbY, tbW, tbH, tbR;
    CircleButton btnOk, btnCancel;
    bool coordsOpen;
    bool toolbarRegionSet, coordsRegionSet;
    bool hintHidden;
    RectangleF hintBox = RectangleF.Empty;
    float blinkAlpha = 1f;
    Timer blinkTimer;

    static readonly Color PanelBg = Color.FromArgb(246, 247, 251);
    static readonly Color Line = Color.FromArgb(120, 128, 140);
    static readonly Color Ink = Color.FromArgb(34, 38, 46);
    static readonly Color Muted = Color.FromArgb(102, 110, 122);
    static readonly Color Accent = GlassUI.Mint;
    static readonly Color SelectionColor = Color.FromArgb(252, 241, 170);   // 选框：淡黄色

    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc cb, IntPtr l);
    delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

    public StepPickerForm(StepDef step, Config cfg)
    {
        source = step;
        textBgColor = source.Text != null ? source.Text.Background : Color.FromArgb(242, 168, 204);
        if (textBgColor.R == 15 && textBgColor.G == 23 && textBgColor.B == 42) textBgColor = Color.FromArgb(253, 245, 200);
        if (textBgColor.R == 244 && textBgColor.G == 181 && textBgColor.B == 212) textBgColor = Color.FromArgb(242, 168, 204);
        if (textBgColor.R == 253 && textBgColor.G == 245 && textBgColor.B == 200) textBgColor = Color.FromArgb(242, 168, 204);
        config = cfg;
        screenRect = SystemInformation.VirtualScreen;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = screenRect;
        TopMost = true;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        Cursor = Cursors.Cross;
        KeyPreview = true;

        shot = new Bitmap(Math.Max(1, screenRect.Width), Math.Max(1, screenRect.Height));
        using (var g = Graphics.FromImage(shot))
            g.CopyFromScreen(screenRect.Left, screenRect.Top, 0, 0, new Size(screenRect.Width, screenRect.Height));

        BuildSnapCandidates();
        BuildToolbar();
        InitSelectionFromStep();

        blinkTimer = new Timer();
        blinkTimer.Interval = 550;
        blinkTimer.Tick += (s, e) =>
        {
            blinkAlpha = blinkAlpha > 0.9f ? 0.3f : 1f;
            Invalidate();
        };
        if (source.Blink.Enabled) blinkTimer.Start();

        Shown += (s, e) =>
        {
            Program.ModalEscHandler = CancelAll;
            Activate();
            BringToFront();
            Focus();
        };
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) CancelAll(); };
    }

    void CancelAll()
    {
        Ok = false;
        blinkTimer.Stop();
        DialogResult = DialogResult.Cancel;
        Close();
    }

    void ConfirmAll()
    {
        if (!hasSel || sel.Width < 6 || sel.Height < 6) return;
        var copy = new StepDef();
        copy.Id = source.Id;
        copy.At = source.At;
        copy.AtExplicit = false;
        copy.Gap = source.Gap;
        copy.Duration = source.Duration;
        copy.Screen = source.Screen;
        copy.Padding = source.Padding;
        copy.MaskAlpha = source.MaskAlpha;
        copy.MaskColor = source.MaskColor;
        copy.Fade = source.Fade;
        copy.Sound = source.Sound;
        copy.Blink = source.Blink;
        copy.Blink.Enabled = tglBlink.Checked;

        var shape = new ShapeDef();
        shape.Relative = chkRelative.Checked;
        var scr = Screen.FromPoint(new Point(sel.X + screenRect.Left + sel.Width / 2, sel.Y + screenRect.Top + sel.Height / 2));
        var b = scr.Bounds;
        if (shape.Relative)
        {
            shape.X = (sel.X + screenRect.Left - b.Left) / (float)b.Width;
            shape.Y = (sel.Y + screenRect.Top - b.Top) / (float)b.Height;
            shape.W = sel.Width / (float)b.Width;
            shape.H = sel.Height / (float)b.Height;
        }
        else
        {
            shape.X = sel.X + screenRect.Left - b.Left;
            shape.Y = sel.Y + screenRect.Top - b.Top;
            shape.W = sel.Width;
            shape.H = sel.Height;
        }
        if (cbShape.SelectedIndex == 0)
        {
            shape.Type = ShapeType.Ellipse;
            shape.RawType = Math.Abs(sel.Width - sel.Height) <= 6 ? "circle" : "ellipse";
            shape.R = 0;
        }
        else if (roundPx > 1f)
        {
            shape.Type = ShapeType.RoundedRect;
            shape.RawType = "rounded-rect";
            shape.R = roundPx / Math.Max(1f, Math.Min(sel.Width, sel.Height));
        }
        else
        {
            shape.Type = ShapeType.Rect;
            shape.RawType = "rect";
            shape.R = 0;
        }
        copy.Shape = shape;

        copy.Ring = new RingDef();
        copy.Ring.Enabled = true;
        copy.Ring.Color = btnColor.BackColor;
        copy.Ring.Width = Math.Max(0, ParseFloat(tbWidth, source.Ring.Width));
        copy.Ring.Glow = source.Ring.Glow;
        copy.Ring.Animated = true;
        copy.Ring.Style = StyleValue();
        copy.Ring.Dash = copy.Ring.Style == "dashed" ? new float[] { 7f, 5f }
                        : copy.Ring.Style == "dotted" ? new float[] { 1.5f, 4f } : null;

        copy.Text = source.Text;
        copy.Text.Content = tbText.Text.Trim();
        copy.Text.Background = textBgColor;
        copy.Text.BackgroundAlpha = Math.Max(120, source.Text.BackgroundAlpha);
        copy.Slideshow = new SlideshowDef();

        Result = copy;
        Ok = true;
        blinkTimer.Stop();
        DialogResult = DialogResult.OK;
        Close();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { CancelAll(); return true; }
        if (keyData == Keys.Enter) { ConfirmAll(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    static float ParseFloat(TextBox tb, float fallback)
    {
        float v;
        if (tb != null && float.TryParse(tb.Text.Trim(), out v)) return v;
        return fallback;
    }

    string StyleValue()
    {
        if (cbStyle.SelectedIndex == 1) return "dashed";
        if (cbStyle.SelectedIndex == 2) return "dotted";
        return "solid";
    }

    int StyleIndex(string style)
    {
        if (style == "dashed") return 1;
        if (style == "dotted") return 2;
        return 0;
    }

    public Bitmap CaptureToolbar()
    {
        var bmp = new Bitmap(toolbar.Width, toolbar.Height);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            // 工具栏本身是透明控件；直接 DrawToBitmap 会把背后的桌面也画进来，
            // 这里只绘制工具栏背景和它自己的子控件。
            PaintGlassBar(toolbar, new PaintEventArgs(g, new Rectangle(0, 0, bmp.Width, bmp.Height)));
            foreach (Control c in toolbar.Controls)
            {
                if (!c.Visible || c.Width <= 0 || c.Height <= 0) continue;
                using (var cb = new Bitmap(c.Width, c.Height))
                {
                    c.DrawToBitmap(cb, new Rectangle(0, 0, cb.Width, cb.Height));
                    g.DrawImage(cb, c.Left, c.Top);
                }
            }
        }
        return bmp;
    }

    List<ShapeIconButton> shapeIcons = new List<ShapeIconButton>();
    List<StyleIconButton> styleIcons = new List<StyleIconButton>();
    WidthSlider widthSlider;
    int shapeIndex, styleIndex;
    float roundPx;
    ToolTip tips;
    bool draggingRadius;
    int grabbedCorner;
    Rectangle hoverCandidate = Rectangle.Empty;
    Point mouseDownPos;
    int candShape = 1;
    float candRadius = 0f;
    Rectangle lastAdaptRect = Rectangle.Empty;
    List<Rectangle> uiaCacheList = new List<Rectangle>();
    Point uiaCachePoint = new Point(-999, -999);
    int uiaCacheTick;

    void BuildToolbar()
    {
        toolbar = new DoubleBufferedPanel();
        toolbar.BackColor = Color.Transparent;
        toolbar.Paint += PaintGlassBar;
        Controls.Add(toolbar);

        tips = new ToolTip();
        tips.AutoPopDelay = 4000;
        tips.InitialDelay = 300;

        // 隐藏的取值控件：保持原有取值/保存逻辑不变
        cbShape = new ComboBox();
        cbShape.Items.AddRange(new[] { "椭圆", "矩形" });
        shapeIndex = ShapeIndex(source.Shape);
        cbShape.SelectedIndex = shapeIndex;
        cbStyle = new ComboBox();
        cbStyle.Items.AddRange(new[] { "实线", "虚线", "点线" });
        styleIndex = StyleIndex(source.Ring.Style);
        cbStyle.SelectedIndex = styleIndex;
        tbText = new TextBox();
        tbText.Text = source.Text.Content;
        tbWidth = new TextBox();
        tbWidth.Text = source.Ring.Width.ToString("0.#");

        // 两种形状：椭圆 / 矩形
        shapeIcons = new List<ShapeIconButton>();
        int[] kinds = new[] { 0, 2 };
        string[] shapeTips = new[] { "椭圆（可拖右把手改半径）", "矩形（可拖上边把手改圆角）" };
        for (int i = 0; i < 2; i++)
        {
            int k = i;
            var b = new ShapeIconButton();
            b.Kind = kinds[i];
            b.Selected = i == shapeIndex;
            b.Click += (s, e) => { shapeIndex = k; cbShape.SelectedIndex = k; RefreshShapes(); Invalidate(); };
            tips.SetToolTip(b, shapeTips[i]);
            toolbar.Controls.Add(b);
            shapeIcons.Add(b);
        }

        // 边框样式三个图标
        styleIcons = new List<StyleIconButton>();
        string[] styleTips = new[] { "实线边框", "虚线边框", "点线边框" };
        for (int i = 0; i < 3; i++)
        {
            int k = i;
            var b = new StyleIconButton();
            b.Kind = i;
            b.Selected = i == styleIndex;
            b.Click += (s, e) => { styleIndex = k; cbStyle.SelectedIndex = k; RefreshStyles(); Invalidate(); };
            tips.SetToolTip(b, styleTips[i]);
            toolbar.Controls.Add(b);
            styleIcons.Add(b);
        }

        btnColor = new Button();
        btnColor.BackColor = source.Ring.Color;
        btnColor.FlatStyle = FlatStyle.Flat;
        btnColor.FlatAppearance.BorderColor = Color.FromArgb(120, 128, 140);
        btnColor.Cursor = Cursors.Hand;
        btnColor.Click += (s, e) => PickColor();
        tips.SetToolTip(btnColor, "描边颜色（打开色盘）");
        toolbar.Controls.Add(btnColor);

        btnTextBg = new Button();
        btnTextBg.BackColor = textBgColor;
        btnTextBg.FlatStyle = FlatStyle.Flat;
        btnTextBg.FlatAppearance.BorderColor = Color.FromArgb(120, 128, 140);
        btnTextBg.Cursor = Cursors.Hand;
        btnTextBg.Click += (s, e) => PickTextBgColor();
        tips.SetToolTip(btnTextBg, "提示文字的背景颜色");
        toolbar.Controls.Add(btnTextBg);

        widthSlider = new WidthSlider();
        widthSlider.Horizontal = true;
        widthSlider.Value = source.Ring.Width;
        widthSlider.Changed += () => { tbWidth.Text = widthSlider.Value.ToString("0.#"); Invalidate(); };
        tips.SetToolTip(widthSlider, "左右拖动调整描边粗细");
        toolbar.Controls.Add(widthSlider);

        tglBlink = new ToggleSwitch();
        tglBlink.SetBounds(0, 0, 40, 22);
        tglBlink.Checked = source.Blink.Enabled;
        tglBlink.Changed += () =>
        {
            if (tglBlink.Checked) blinkTimer.Start(); else { blinkTimer.Stop(); blinkAlpha = 1f; }
            Invalidate();
        };
        tips.SetToolTip(tglBlink, "描边是否闪烁");
        toolbar.Controls.Add(tglBlink);

        lblBlink = new Label();
        lblBlink.Text = "闪烁";
        lblBlink.ForeColor = Ink;
        lblBlink.BackColor = Color.Transparent;
        lblBlink.Font = new Font("Microsoft YaHei", 8.5f);
        toolbar.Controls.Add(lblBlink);

        btnMore = new GlassTextButton();
        btnMore.Label = "位置";
        btnMore.Click += (s, e) => { coordsOpen = !coordsOpen; LayoutToolbar(); };
        tips.SetToolTip(btnMore, "展开详细坐标");
        toolbar.Controls.Add(btnMore);

        btnOk = new CircleButton();
        btnOk.Icon = CircleButton.IconKind2.Check;
        btnOk.Accent = true;
        btnOk.Click += (s, e) => ConfirmAll();
        tips.SetToolTip(btnOk, "确定（Enter）");
        toolbar.Controls.Add(btnOk);

        btnCancel = new CircleButton();
        btnCancel.Icon = CircleButton.IconKind2.Close;
        btnCancel.Accent = false;
        btnCancel.Click += (s, e) => CancelAll();
        tips.SetToolTip(btnCancel, "取消（Esc）");
        toolbar.Controls.Add(btnCancel);

        coordsPanel = new DoubleBufferedPanel();
        coordsPanel.BackColor = Color.Transparent;
        coordsPanel.Paint += PaintGlassBar;
        coordsPanel.Visible = false;
        Controls.Add(coordsPanel);

        chkRelative = new CheckBox();
        chkRelative.Text = "使用屏幕比例";
        chkRelative.ForeColor = Ink;
        chkRelative.FlatStyle = FlatStyle.Flat;
        chkRelative.BackColor = PanelBg;
        chkRelative.Checked = source.Shape.Relative;
        chkRelative.SetBounds(12, 10, 240, 22);
        coordsPanel.Controls.Add(chkRelative);

        tbX = AddCoord("左边 x", 12, 44, 150);
        tbY = AddCoord("上边 y", 12, 76, 150);
        tbW = AddCoord("宽度 w", 12, 108, 150);
        tbH = AddCoord("高度 h", 12, 140, 150);
        tbR = AddCoord("圆角 r", 12, 172, 150);

        // 圆角初始值：配置里的 r 是相对最小边的比例
        roundPx = Math.Max(0, source.Shape.R * Math.Min(sel.Width, sel.Height));

        LayoutToolbar();
        UpdateCoordBoxesFromSel();
    }
    void RefreshShapes()
    {
        for (int i = 0; i < shapeIcons.Count; i++) { shapeIcons[i].Selected = i == shapeIndex; shapeIcons[i].Invalidate(); }
    }

    void RefreshStyles()
    {
        for (int i = 0; i < styleIcons.Count; i++) { styleIcons[i].Selected = i == styleIndex; styleIcons[i].Invalidate(); }
    }
    TextBox AddCoord(string label, int x, int y, int width)
    {
        AddLabel(coordsPanel, label, x, y);
        var tb = AddText(coordsPanel, x + 78, y - 2, width, 24, "0");
        tb.TextChanged += (s, e) => Invalidate();
        return tb;
    }
    void PaintGlassBar(object sender, PaintEventArgs e)
    {
        var c = (Control)sender;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0.5f, 0.5f, c.Width - 1.5f, c.Height - 1.5f);
        using (var path = GlassUI.Round(r, 18f))
        {
            using (var b = new LinearGradientBrush(r, Color.FromArgb(240, 255, 255, 255), Color.FromArgb(180, 255, 255, 255), LinearGradientMode.Vertical))
                g.FillPath(b, path);
            using (var pen = new Pen(Color.FromArgb(90, 0, 0, 0), 1.1f))
                g.DrawPath(pen, path);
        }
    }
    void HideEditingBarsDuringDrag()
    {
        if (toolbar != null) toolbar.Visible = false;
        if (coordsPanel != null) coordsPanel.Visible = false;
    }

    void RestoreEditingBarsAfterDrag()
    {
        if (toolbar == null) return;
        toolbar.Visible = true;
        if (coordsPanel != null) coordsPanel.Visible = coordsOpen;
        LayoutToolbar();
    }

    void LayoutToolbar()
    {
        if (toolbar == null) return;
        // 拖动期间编辑栏临时隐藏，避免跟随选框移动造成遮挡和闪烁
        if (!toolbar.Visible) return;
        int pad = 8, y = 6, x = pad;
        foreach (var b in shapeIcons) { b.SetBounds(x, y, 30, 30); x += 34; }
        x += 6;
        foreach (var b in styleIcons) { b.SetBounds(x, y, 30, 30); x += 34; }
        x += 6;
        btnColor.SetBounds(x, y, 32, 30); x += 34;
        btnTextBg.SetBounds(x, y, 26, 30); x += 32;
        widthSlider.SetBounds(x, y + 2, 130, 26); x += 138;
        tglBlink.SetBounds(x, y + 9, 40, 22);
        lblBlink.SetBounds(x + 46, y + 8, 32, 20);
        x += 82;
        btnMore.SetBounds(x, y, 44, 30); x += 50;
        int w = x + 80;
        btnOk.SetBounds(w - 74, 8, 30, 30);
        btnCancel.SetBounds(w - 40, 8, 30, 30);
        int h = 46;
        // 编辑框优先放在“提示文字”气泡的正下方，保证能实时看到标签变化
        RectangleF tbr = RectangleF.Empty;
        if (hasSel && !string.IsNullOrEmpty(tbText.Text.Trim()))
        {
            try { using (var gg = CreateGraphics()) tbr = TextBubbleRect(gg, sel); } catch { }
        }
        // 编辑栏必须避开选框本体：文字气泡在选框上方时，
        // 不能把“气泡下方”当作编辑栏位置，否则会压在选框上。
        int belowY = (int)Math.Round(Math.Max(sel.Bottom, tbr.Height > 0 ? tbr.Bottom : sel.Bottom) + 10);
        int aboveY = (int)Math.Round(Math.Min(sel.Top, tbr.Height > 0 ? tbr.Y : sel.Top) - h - 10);
        float centerX = tbr.Height > 0 ? tbr.X + tbr.Width / 2f : sel.X + sel.Width / 2f;
        int left = (int)Math.Round(centerX - w / 2f);
        left = Math.Max(8, Math.Min(ClientSize.Width - w - 8, left));
        int top;
        if (belowY + h <= ClientSize.Height - 8) top = belowY;
        else if (aboveY >= 8) top = aboveY;
        else top = 8;
        toolbar.SetBounds(left, top, w, h);
        toolbar.BringToFront();
        // Region 只创建一次；每帧 new Region 会累积 GDI 句柄并造成卡顿
        if (!toolbarRegionSet)
        {
            using (var tp = GlassUI.Round(new RectangleF(0, 0, w, h), 18f))
                toolbar.Region = new Region(tp);
            toolbarRegionSet = true;
        }
        if (coordsOpen)
        {
            int cy = top + h + 6;
            if (cy + 216 > ClientSize.Height) cy = Math.Max(8, top - 222);
            coordsPanel.SetBounds(left, cy, 280, 216);
            if (!coordsRegionSet)
            {
                using (var cp = GlassUI.Round(new RectangleF(0, 0, 280, 216), 18f))
                    coordsPanel.Region = new Region(cp);
                coordsRegionSet = true;
            }
        }
        coordsPanel.Visible = coordsOpen;
        coordsPanel.BringToFront();
        UpdateCoordBoxesFromSel();
    }
    // 自动识别：选取鼠标位置/选区中心下最小的窗口或控件，并按外形猜形状
    void IdentifyGeometry()
    {
        Point screenPoint = Cursor.Position;
        if (hasSel) screenPoint = new Point(sel.X + screenRect.Left + sel.Width / 2, sel.Y + screenRect.Top + sel.Height / 2);
        Rectangle best = Rectangle.Empty;
        bool found = false;
        foreach (var c in snapRects)
        {
            if (!c.Contains(screenPoint)) continue;
            if (!found || c.Width * c.Height < best.Width * best.Height) { best = c; found = true; }
        }
        if (!found)
        {
            // 找最近的候选（距离选择中心 80px 内）
            double bestDist = 80;
            foreach (var c in snapRects)
            {
                double dx = Math.Max(0, Math.Max(c.Left - screenPoint.X, screenPoint.X - c.Right));
                double dy = Math.Max(0, Math.Max(c.Top - screenPoint.Y, screenPoint.Y - c.Bottom));
                double dist = Math.Sqrt(dx * dx + dy * dy);
                if (dist < bestDist && c.Width > 8 && c.Height > 8) { bestDist = dist; best = c; found = true; }
            }
        }
        if (!found) return;
        var local = new Rectangle(best.X - screenRect.Left, best.Y - screenRect.Top, best.Width, best.Height);
        sel = Clamp(local);
        hasSel = true;
        // 形状猜测：接近正方形 + 四角颜色和中心差异明显 → 圆形
        double aspect = sel.Width / (double)Math.Max(1, sel.Height);
        int shapeIdx = 3;
        if (aspect > 0.75 && aspect < 1.35 && LooksRound(sel)) shapeIdx = 0;
        else if (aspect > 0.75 && aspect < 1.35) shapeIdx = 2;
        cbShape.SelectedIndex = shapeIdx;
        chkRelative.Checked = true;
        UpdateCoordBoxesFromSel();
        LayoutToolbar();
        Invalidate();
        Log.Write("识别图形：" + best + "，形状索引=" + shapeIdx);
    }

    bool LooksRound(Rectangle r)
    {
        if (shot == null) return false;
        try
        {
            int pad = Math.Max(2, Math.Min(r.Width, r.Height) / 10);
            var c = shot.GetPixel(Math.Max(0, Math.Min(shot.Width - 1, r.X + r.Width / 2)),
                                  Math.Max(0, Math.Min(shot.Height - 1, r.Y + r.Height / 2)));
            var corner = shot.GetPixel(Math.Max(0, Math.Min(shot.Width - 1, r.X + pad)),
                                       Math.Max(0, Math.Min(shot.Height - 1, r.Y + pad)));
            int diff = Math.Abs(c.R - corner.R) + Math.Abs(c.G - corner.G) + Math.Abs(c.B - corner.B);
            return diff > 90;
        }
        catch { return false; }
    }

    void UpdateCoordBoxesFromSel()
    {
        if (!hasSel) return;
        var scr = Screen.FromPoint(new Point(sel.X + screenRect.Left + sel.Width / 2, sel.Y + screenRect.Top + sel.Height / 2));
        var b = scr.Bounds;
        if (chkRelative.Checked)
        {
            tbX.Text = ((sel.X + screenRect.Left - b.Left) / (double)b.Width).ToString("0.####");
            tbY.Text = ((sel.Y + screenRect.Top - b.Top) / (double)b.Height).ToString("0.####");
            tbW.Text = (sel.Width / (double)b.Width).ToString("0.####");
            tbH.Text = (sel.Height / (double)b.Height).ToString("0.####");
        }
        else
        {
            tbX.Text = (sel.X + screenRect.Left - b.Left).ToString();
            tbY.Text = (sel.Y + screenRect.Top - b.Top).ToString();
            tbW.Text = sel.Width.ToString();
            tbH.Text = sel.Height.ToString();
        }
    }

    void InitSelectionFromStep()
    {
        var b = Screen.PrimaryScreen.Bounds;
        Rectangle r;
        if (source.Shape.Relative)
        {
            r = new Rectangle(
                b.Left + (int)Math.Round(source.Shape.X * b.Width) - screenRect.Left,
                b.Top + (int)Math.Round(source.Shape.Y * b.Height) - screenRect.Top,
                Math.Max(6, (int)Math.Round(source.Shape.W * b.Width)),
                Math.Max(6, (int)Math.Round(source.Shape.H * b.Height)));
        }
        else
        {
            r = new Rectangle((int)source.Shape.X, (int)source.Shape.Y, Math.Max(6, (int)source.Shape.W), Math.Max(6, (int)source.Shape.H));
        }
        r = new Rectangle(Math.Max(0, Math.Min(r.X, ClientSize.Width - 6)), Math.Max(0, Math.Min(r.Y, ClientSize.Height - 6)),
                          Math.Min(r.Width, ClientSize.Width), Math.Min(r.Height, ClientSize.Height));
        sel = r;
        hasSel = true;
        tbR.Text = source.Shape.R.ToString("0.###");
        UpdateCoordBoxesFromSel();
        LayoutToolbar();
    }

    Label AddLabel(Control parent, string text, int x, int y)
    {
        var l = new Label();
        l.SetBounds(x, y + 3, 60, 20);
        l.ForeColor = Muted;
        l.Text = text;
        parent.Controls.Add(l);
        return l;
    }

    ComboBox AddCombo(Control parent, int x, int y, int width, string[] items, int selected)
    {
        var cb = new ComboBox();
        cb.DropDownStyle = ComboBoxStyle.DropDownList;
        cb.SetBounds(x, y, width, 24);
        cb.Items.AddRange(items);
        cb.SelectedIndex = Math.Max(0, Math.Min(items.Length - 1, selected));
        cb.BackColor = Color.White;
        cb.ForeColor = Ink;
        cb.FlatStyle = FlatStyle.Flat;
        cb.SelectedIndexChanged += (s, e) => Invalidate();
        parent.Controls.Add(cb);
        return cb;
    }

    TextBox AddText(Control parent, int x, int y, int width, int height, string text)
    {
        var tb = new TextBox();
        tb.SetBounds(x, y, width, height);
        tb.Text = text;
        tb.BackColor = Color.White;
        tb.ForeColor = Ink;
        tb.BorderStyle = BorderStyle.FixedSingle;
        parent.Controls.Add(tb);
        return tb;
    }

    void StyleButton(Button b)
    {
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderColor = Line;
        b.BackColor = Color.FromArgb(236, 238, 244);
        b.ForeColor = Color.FromArgb(203, 213, 225);
        b.Cursor = Cursors.Hand;
        b.Font = new Font("Microsoft YaHei", 8.5f);
    }

    void PickTextBgColor()
    {
        using (var cp = new ColorPickerForm(textBgColor))
        {
            if (cp.ShowDialog(this) != DialogResult.OK) return;
            textBgColor = cp.SelectedColor;
            btnTextBg.BackColor = textBgColor;
            Invalidate();
            LayoutToolbar();
        }
    }

    void PickColor()
    {
        using (var cp = new ColorPickerForm(btnColor.BackColor))
        {
            if (cp.ShowDialog(this) != DialogResult.OK) return;
            btnColor.BackColor = cp.SelectedColor;
            Invalidate();
        }
    }

    int ShapeIndex(ShapeDef s)
    {
        switch (s.Type)
        {
            case ShapeType.Ellipse: return 0;
            default: return 1;
        }
    }

    // ---------- 几何与吸附 ----------
    void BuildSnapCandidates()
    {
        var list = new List<Rectangle>();
        uint myPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        EnumWindowsProc cb = delegate (IntPtr h, IntPtr l)
        {
            if (!IsWindowVisible(h)) return true;
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            if (pid == myPid) return true;
            RECT r;
            if (!GetWindowRect(h, out r)) return true;
            var rect = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            if (rect.Width < 20 || rect.Height < 16 || rect.Width > 4000 || rect.Height > 3000) return true;
            list.Add(rect);
            return list.Count < 4000;
        };
        EnumWindows(cb, IntPtr.Zero);
        EnumWindowsProc childCb = delegate (IntPtr h, IntPtr l)
        {
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            if (pid == myPid) return true;
            RECT r;
            if (!GetWindowRect(h, out r)) return true;
            var rect = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            if (rect.Width < 10 || rect.Height < 10) return true;
            list.Add(rect);
            return list.Count < 6000;
        };
        EnumWindowsProc eachWindow = delegate (IntPtr h, IntPtr l)
        {
            EnumChildWindows(h, childCb, IntPtr.Zero);
            return true;
        };
        EnumWindows(eachWindow, IntPtr.Zero);
        snapRects = list.ToArray();
    }

    Rectangle Snap(Rectangle r)
    {
        if (snapRects.Length == 0) return r;
        int bestL = SnapDistance + 1, bestR = SnapDistance + 1, bestT = SnapDistance + 1, bestB = SnapDistance + 1;
        int snapL = r.Left, snapR = r.Right, snapT = r.Top, snapB = r.Bottom;
        foreach (var c in snapRects)
        {
            int d;
            d = Math.Abs(r.Left - c.Left); if (d < bestL) { bestL = d; snapL = c.Left; }
            d = Math.Abs(r.Left - c.Right); if (d < bestL) { bestL = d; snapL = c.Right; }
            d = Math.Abs(r.Right - c.Left); if (d < bestR) { bestR = d; snapR = c.Left; }
            d = Math.Abs(r.Right - c.Right); if (d < bestR) { bestR = d; snapR = c.Right; }
            d = Math.Abs(r.Top - c.Top); if (d < bestT) { bestT = d; snapT = c.Top; }
            d = Math.Abs(r.Top - c.Bottom); if (d < bestT) { bestT = d; snapT = c.Bottom; }
            d = Math.Abs(r.Bottom - c.Top); if (d < bestB) { bestB = d; snapB = c.Top; }
            d = Math.Abs(r.Bottom - c.Bottom); if (d < bestB) { bestB = d; snapB = c.Bottom; }
        }
        if (bestL > SnapDistance) snapL = r.Left;
        if (bestR > SnapDistance) snapR = r.Right;
        if (bestT > SnapDistance) snapT = r.Top;
        if (bestB > SnapDistance) snapB = r.Bottom;
        var snapped = Rectangle.FromLTRB(snapL, snapT, Math.Max(snapL + 4, snapR), Math.Max(snapT + 4, snapB));
        snapLine = snapped != r ? snapped : Rectangle.Empty;
        return snapped;
    }

    Rectangle Clamp(Rectangle r)
    {
        // 分别夹取四条边：向左/向上拖动时 Left/Top 可能变成负数，
        // 若仍按“左上角 + 原宽度”处理，会把右/下边界推错，导致选框显示不全。
        int left = Math.Max(0, Math.Min(r.Left, ClientSize.Width - 1));
        int top = Math.Max(0, Math.Min(r.Top, ClientSize.Height - 1));
        int right = Math.Max(left + 4, Math.Min(ClientSize.Width, r.Right));
        int bottom = Math.Max(top + 4, Math.Min(ClientSize.Height, r.Bottom));
        return Rectangle.FromLTRB(left, top, right, bottom);
    }

    static Rectangle RectFrom(Point a, Point b)
    {
        return new Rectangle(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
    }

    Rectangle[] Handles(Rectangle r)
    {
        int s = HandleSize;
        int cx = r.X + r.Width / 2 - s / 2;
        int cy = r.Y + r.Height / 2 - s / 2;
        return new[]
        {
            new Rectangle(r.X - s/2, r.Y - s/2, s, s),
            new Rectangle(r.Right - s/2, r.Y - s/2, s, s),
            new Rectangle(r.X - s/2, r.Bottom - s/2, s, s),
            new Rectangle(r.Right - s/2, r.Bottom - s/2, s, s),
            new Rectangle(cx, r.Y - s/2, s, s),
            new Rectangle(cx, r.Bottom - s/2, s, s),
            new Rectangle(r.X - s/2, cy, s, s),
            new Rectangle(r.Right - s/2, cy, s, s)
        };
    }

    int HitHandle(Point p)
    {
        if (!hasSel) return -1;
        foreach (var h in Handles(sel))
        {
            var hr = h;
            hr.Inflate(3, 3);
            if (hr.Contains(p)) return 0;
        }
        return sel.Contains(p) ? 8 : -1;
    }

    List<Rectangle> RadiusHandleRects()
    {
        var list = new List<Rectangle>();
        if (!hasSel) return list;
        if (cbShape.SelectedIndex == 0)
        {
            list.Add(new Rectangle(sel.Right - 5, sel.Y + sel.Height / 2 - 5, 10, 10));
            return list;
        }
        int px = Math.Max(0, (int)Math.Round(roundPx));
        int inset = Math.Max(4, px);
        list.Add(new Rectangle(sel.X + inset - 5, sel.Y + inset - 5, 10, 10));
        list.Add(new Rectangle(sel.Right - inset - 5, sel.Y + inset - 5, 10, 10));
        list.Add(new Rectangle(sel.X + inset - 5, sel.Bottom - inset - 5, 10, 10));
        list.Add(new Rectangle(sel.Right - inset - 5, sel.Bottom - inset - 5, 10, 10));
        return list;
    }
    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
    }

    Rectangle CandidateUnder(Point p)
    {
        Point sp = new Point(p.X + screenRect.Left, p.Y + screenRect.Top);
        int screenArea = Math.Max(1, screenRect.Width * screenRect.Height);
        var pool = new List<Rectangle>();

        // 1) UI Automation：最精确（按钮/输入框/文字块等）
        foreach (var r in UiaRects(sp))
            if (r.Width >= 8 && r.Height >= 8) pool.Add(r);

        // 2) 窗口/子控件枚举
        Rectangle os = Rectangle.Empty;
        foreach (var c in snapRects)
        {
            if (!c.Contains(sp)) continue;
            if (os == Rectangle.Empty || c.Width * c.Height < os.Width * os.Height) os = c;
        }
        if (os != Rectangle.Empty)
            pool.Add(new Rectangle(os.X - screenRect.Left, os.Y - screenRect.Top, os.Width, os.Height));

        // 3) 截图边缘兜底（只在很小时用来抠图标/按钮）
        var img = ImageCandidate(p);

        // 过滤掉"整个屏幕"这类过大候选（除非只有它）
        var small = new List<Rectangle>();
        foreach (var r in pool)
        {
            if (r.Width * r.Height < screenArea * 0.9) small.Add(r);
        }
        var use = small.Count > 0 ? small : pool;
        if (use.Count == 0 && img == Rectangle.Empty) return Rectangle.Empty;

        Rectangle best = Rectangle.Empty;
        foreach (var r in use)
            if (best == Rectangle.Empty || r.Width * r.Height < best.Width * best.Height) best = r;

        // 大窗口里的按钮/图标：UIA 可能只给到窗口容器，此时优先用更小的截图候选
        if (img != Rectangle.Empty && img.Width >= 12 && img.Height >= 10 && img.Width * img.Height < screenArea * 0.5)
        {
            bool imgSmaller = best == Rectangle.Empty || img.Width * img.Height < best.Width * best.Height * 0.55;
            if (imgSmaller) best = img;
        }
        if (best == Rectangle.Empty) return Rectangle.Empty;

        AdaptShape(best);
        return best;
    }

    List<Rectangle> UiaRects(Point screenPt)
    {
        var result = new List<Rectangle>();
        int now = Environment.TickCount;
        if (Math.Abs(screenPt.X - uiaCachePoint.X) <= 2 && Math.Abs(screenPt.Y - uiaCachePoint.Y) <= 2 && now - uiaCacheTick < 200)
        {
            result.AddRange(uiaCacheList);
            return result;
        }
        try
        {
            var pt = new System.Windows.Point(screenPt.X, screenPt.Y);
            var el = System.Windows.Automation.AutomationElement.FromPoint(pt);
            int guard = 0;
            var walker = System.Windows.Automation.TreeWalker.ControlViewWalker;
            while (el != null && guard++ < 8)
            {
                try
                {
                    var r = el.Current.BoundingRectangle;
                    if (!r.IsEmpty && r.Width >= 8 && r.Height >= 8 && r.Width < 6000 && r.Height < 4000)
                    {
                        var rr = new Rectangle((int)Math.Round(r.X), (int)Math.Round(r.Y), (int)Math.Round(r.Width), (int)Math.Round(r.Height));
                        if (rr.Contains(screenPt))
                        {
                            if (rr.Width * rr.Height < screenRect.Width * screenRect.Height * 0.9)
                                result.Add(new Rectangle(rr.X - screenRect.Left, rr.Y - screenRect.Top, rr.Width, rr.Height));
                        }
                    }
                }
                catch { }
                try { el = walker.GetParent(el); } catch { break; }
            }
        }
        catch { }
        uiaCachePoint = screenPt;
        uiaCacheTick = now;
        uiaCacheList.Clear();
        uiaCacheList.AddRange(result);
        return result;
    }

    void AdaptShape(Rectangle local)
    {
        if (local == lastAdaptRect) return;
        lastAdaptRect = local;
        candShape = 1;
        candRadius = 0f;
        if (shot == null) return;
        var r = Rectangle.Intersect(local, new Rectangle(0, 0, shot.Width, shot.Height));
        if (r.Width < 8 || r.Height < 8) return;
        // 大选区一律按矩形处理（避免整屏/大窗口被判成椭圆）
        long area = (long)r.Width * r.Height;
        if (r.Width > 380 || r.Height > 380 || area > 150000)
        {
            candShape = 1;
            candRadius = 0;
            return;
        }
        Color bg = SampleBackground(r);
        int ringHits = 0, ringTotal = 0;
        for (int k = 0; k <= 10; k++)
        {
            int xx = r.Left + 2 + (int)Math.Round((r.Width - 5) * k / 10.0);
            int yy = r.Top + 2 + (int)Math.Round((r.Height - 5) * k / 10.0);
            if (Diff(shot.GetPixel(xx, r.Top + 2), bg) > 40) ringHits++;
            ringTotal++;
            if (Diff(shot.GetPixel(xx, r.Bottom - 3), bg) > 40) ringHits++;
            ringTotal++;
            if (Diff(shot.GetPixel(r.Left + 2, yy), bg) > 40) ringHits++;
            ringTotal++;
            if (Diff(shot.GetPixel(r.Right - 3, yy), bg) > 40) ringHits++;
            ringTotal++;
        }
        int midHits = 0;
        if (Diff(shot.GetPixel(r.Left + r.Width / 2, r.Top + 2), bg) > 35) midHits++;
        if (Diff(shot.GetPixel(r.Left + r.Width / 2, r.Bottom - 3), bg) > 35) midHits++;
        if (Diff(shot.GetPixel(r.Left + 2, r.Top + r.Height / 2), bg) > 35) midHits++;
        if (Diff(shot.GetPixel(r.Right - 3, r.Top + r.Height / 2), bg) > 35) midHits++;
        double ringRatio = ringTotal == 0 ? 1 : (double)ringHits / ringTotal;

        // 椭圆判定限制在“小尺寸、接近正方、四边中点都不在图形内”
        double aspect = r.Width / (double)Math.Max(1, r.Height);
        if (r.Width <= 320 && r.Height <= 320 && aspect > 0.65 && aspect < 1.55 && midHits <= 1 && ringRatio < 0.62)
        {
            candShape = 0;
            return;
        }

        // 圆角半径：沿对角方向找第一个"在图形内"的像素
        int maxInset = Math.Max(1, Math.Min(r.Width, r.Height) / 2);
        int inset = 0;
        for (int i = 1; i <= maxInset; i++)
        {
            if (r.X + i < shot.Width - 1 && r.Y + i < shot.Height - 1 && Diff(shot.GetPixel(r.X + i, r.Y + i), bg) > 40)
            { inset = i; break; }
        }
        float rad = inset <= 0 ? 0f : (float)(inset / (1.0 - Math.Sqrt(0.5)));
        candRadius = Math.Max(0f, Math.Min(rad, Math.Min(r.Width, r.Height) / 2f));
    }
    int Diff(Color a, Color b)
    {
        return Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
    }

    Rectangle ImageCandidate(Point p)
    {
        if (shot == null) return Rectangle.Empty;
        int x = Math.Max(1, Math.Min(shot.Width - 2, p.X));
        int y = Math.Max(1, Math.Min(shot.Height - 2, p.Y));
        int left = FindEdgeHorizontal(x, y, -1);
        int right = FindEdgeHorizontal(x, y, 1);
        int top = FindEdgeVertical(x, y, -1);
        int bottom = FindEdgeVertical(x, y, 1);
        if (left < 0 || right < 0 || top < 0 || bottom < 0) return Rectangle.Empty;
        var r = Rectangle.FromLTRB(left, top, right, bottom);
        if (r.Width < 10 || r.Height < 8 || r.Width > 2000 || r.Height > 1200) return Rectangle.Empty;
        if (!r.Contains(x, y)) return Rectangle.Empty;
        return r;
    }

    // 只在"连续很长的一段都是边缘"时才认为是控件边界，避免把文字笔画当成边界
    int FindEdgeHorizontal(int x, int y, int dir)
    {
        for (int i = 1; i < 1200; i++)
        {
            int nx = x + dir * i;
            if (nx < 1 || nx >= shot.Width - 1) return -1;
            int hits = 0, total = 0;
            for (int dy = -16; dy <= 16; dy += 2)
            {
                int yy = y + dy;
                if (yy < 1 || yy >= shot.Height - 1) continue;
                total++;
                if (Diff(shot.GetPixel(nx, yy), shot.GetPixel(nx - dir, yy)) > 40) hits++;
            }
            if (total >= 8 && hits * 10 >= total * 6) return nx;
        }
        return -1;
    }

    int FindEdgeVertical(int x, int y, int dir)
    {
        for (int i = 1; i < 900; i++)
        {
            int ny = y + dir * i;
            if (ny < 1 || ny >= shot.Height - 1) return -1;
            int hits = 0, total = 0;
            for (int dx = -16; dx <= 16; dx += 2)
            {
                int xx = x + dx;
                if (xx < 1 || xx >= shot.Width - 1) continue;
                total++;
                if (Diff(shot.GetPixel(xx, ny), shot.GetPixel(xx, ny - dir)) > 40) hits++;
            }
            if (total >= 8 && hits * 10 >= total * 6) return ny;
        }
        return -1;
    }

    // 根据截图内容猜形状/圆角：椭圆按填充率，矩形按角部凹陷估圆角
    Color SampleBackground(Rectangle r)
    {
        int pad = 3;
        long rs = 0, gs = 0, bs = 0; int n = 0;
        for (int x = Math.Max(0, r.Left); x < Math.Min(shot.Width, r.Right); x += Math.Max(1, r.Width / 8))
        {
            int y1 = Math.Max(0, r.Top - pad), y2 = Math.Min(shot.Height - 1, r.Bottom + pad);
            rs += shot.GetPixel(x, y1).R; gs += shot.GetPixel(x, y1).G; bs += shot.GetPixel(x, y1).B; n++;
            rs += shot.GetPixel(x, y2).R; gs += shot.GetPixel(x, y2).G; bs += shot.GetPixel(x, y2).B; n++;
        }
        for (int y = Math.Max(0, r.Top); y < Math.Min(shot.Height, r.Bottom); y += Math.Max(1, r.Height / 8))
        {
            int x1 = Math.Max(0, r.Left - pad), x2 = Math.Min(shot.Width - 1, r.Right + pad);
            rs += shot.GetPixel(x1, y).R; gs += shot.GetPixel(x1, y).G; bs += shot.GetPixel(x1, y).B; n++;
            rs += shot.GetPixel(x2, y).R; gs += shot.GetPixel(x2, y).G; bs += shot.GetPixel(x2, y).B; n++;
        }
        if (n == 0) return Color.Black;
        return Color.FromArgb((int)(rs / n), (int)(gs / n), (int)(bs / n));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        if (toolbar != null && toolbar.Bounds.Contains(e.Location)) return;
        if (e.Button == MouseButtons.Right)
        {
            hasSel = false;
            hoverCandidate = CandidateUnder(e.Location);
            Invalidate();
            return;
        }
        mouseDownPos = e.Location;
        startPoint = e.Location;
        startRect = hasSel ? sel : Rectangle.Empty;
        var radRects = RadiusHandleRects();
        for (int i = 0; i < radRects.Count; i++)
        {
            var rrh = radRects[i];
            rrh.Inflate(4, 4);
            if (rrh.Contains(e.Location))
            {
                draggingRadius = true; grabbedCorner = i; Capture = true;
                HideEditingBarsDuringDrag();
                return;
            }
        }
        handle = HitHandle(e.Location);
        if (handle == -1)
        {
            hasSel = true;
            sel = new Rectangle(e.X, e.Y, 0, 0);
            dragging = true;
        }
        else if (handle == 8) moving = true;
        else dragging = true;
        // 捕获鼠标：拖到编辑栏上方时也继续由主窗体处理鼠标移动，
        // 避免编辑栏抢走 MouseMove 导致选框停止更新、编辑栏闪烁。
        Capture = true;
        HideEditingBarsDuringDrag();
        Invalidate();
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        UpdateHintHover(e.Location);
        if (e.Button == MouseButtons.Left && draggingRadius)
        {
            if (cbShape.SelectedIndex == 0)
            {
                int cx = sel.X + sel.Width / 2, cy = sel.Y + sel.Height / 2;
                int rx = Math.Max(8, Math.Abs(e.X - cx));
                int ry = Math.Max(8, Math.Abs(e.Y - cy));
                sel = Clamp(new Rectangle(cx - rx, cy - ry, rx * 2, ry * 2));
                tbR.Text = "0";
            }
            else
            {
                float maxR = Math.Min(sel.Width, sel.Height) / 2f;
                float v;
                switch (grabbedCorner)
                {
                    case 1: v = Math.Min(sel.Right - e.X, e.Y - sel.Y); break;
                    case 2: v = Math.Min(e.X - sel.X, sel.Bottom - e.Y); break;
                    case 3: v = Math.Min(sel.Right - e.X, sel.Bottom - e.Y); break;
                    default: v = Math.Min(e.X - sel.X, e.Y - sel.Y); break;
                }
                roundPx = Math.Max(0f, Math.Min(maxR, v));
                tbR.Text = (roundPx / Math.Max(1f, Math.Min(sel.Width, sel.Height))).ToString("0.###");
            }
            UpdateCoordBoxesFromSel();
            LayoutToolbar();
            Invalidate();
            base.OnMouseMove(e);
            return;
        }
        if (e.Button == MouseButtons.None)
        {
            var cand = CandidateUnder(e.Location);
            if (cand != hoverCandidate) { hoverCandidate = cand; Invalidate(); }
        }
        if (e.Button == MouseButtons.Left && (dragging || moving))
        {
            Rectangle oldSel = sel;
            if (dragging && handle == -1) sel = Clamp(RectFrom(startPoint, e.Location));
            else if (moving)
            {
                int dx = e.X - startPoint.X, dy = e.Y - startPoint.Y;
                sel = new Rectangle(startRect.X + dx, startRect.Y + dy, startRect.Width, startRect.Height);
                sel = Snap(Clamp(sel));
            }
            else if (dragging)
            {
                var r = startRect;
                int dx = e.X - startPoint.X, dy = e.Y - startPoint.Y;
                switch (handle)
                {
                    case 0: r = new Rectangle(r.X + dx, r.Y + dy, r.Width - dx, r.Height - dy); break;
                    case 8: break;
                    default: break;
                }
                if (r.Width < 6) r.Width = 6;
                if (r.Height < 6) r.Height = 6;
                sel = Snap(Clamp(RectFrom(new Point(r.X, r.Y), new Point(r.Right, r.Bottom))));
            }
            UpdateCoordBoxesFromSel();
            LayoutToolbar();
            InvalidateSelection(oldSel);
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        Rectangle oldSel = sel;
        if (dragging && handle == -1)
        {
            int moved = Math.Abs(e.X - mouseDownPos.X) + Math.Abs(e.Y - mouseDownPos.Y);
            sel = Snap(Clamp(RectFrom(startPoint, e.Location)));
            if (moved < 5 && hoverCandidate != Rectangle.Empty)
            {
                sel = Clamp(hoverCandidate);
                hasSel = true;
                if (candShape == 0) { shapeIndex = 0; cbShape.SelectedIndex = 0; }
                else { shapeIndex = 1; cbShape.SelectedIndex = 1; roundPx = Math.Max(0f, Math.Min(candRadius, Math.Min(sel.Width, sel.Height) / 2f)); tbR.Text = (roundPx / Math.Max(1f, Math.Min(sel.Width, sel.Height))).ToString("0.###"); }
                RefreshShapes();
            }
            else if (sel.Width < 6 || sel.Height < 6) hasSel = false;
            UpdateCoordBoxesFromSel();
            LayoutToolbar();
        }
        dragging = false;
        moving = false;
        draggingRadius = false;
        handle = -1;
        Capture = false;
        InvalidateSelection(oldSel);
        // 编辑栏延后一帧恢复，避免和选框最终重绘挤在同一帧造成卡顿
        try { BeginInvoke(new Action(() => { try { RestoreEditingBarsAfterDrag(); } catch { } })); }
        catch { RestoreEditingBarsAfterDrag(); }
        base.OnMouseUp(e);
    }


    void UpdateHintHover(Point p)
    {
        bool inside = hintBox.Width > 0 && hintBox.Contains(p);
        if (inside && !hintHidden)
        {
            hintHidden = true;
            Invalidate();
        }
        else if (!inside && hintHidden)
        {
            hintHidden = false;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (hintHidden)
        {
            hintHidden = false;
            Invalidate();
        }
        base.OnMouseLeave(e);
    }

    void InvalidateSelection(Rectangle oldSel)
    {
        // 只重绘选区旧/新位置附近，避免每次拖动都整屏重绘导致卡顿
        var r = Rectangle.Union(oldSel, sel);
        r.Inflate(24, 24);
        r.Intersect(ClientRectangle);
        if (r.Width > 0 && r.Height > 0) Invalidate(r);
        else Invalidate();
    }

    // ---------- 绘制：截图 + 遮罩/挖洞/描边/文字实时预览 ----------
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.DrawImage(shot, 0, 0);


        if (hasSel && sel.Width > 2 && sel.Height > 2)
        {
            using (var hole = ShapePathForPreview(sel))
            {
                var st = g.Save();
                g.SetClip(hole, CombineMode.Replace);
                g.DrawImage(shot, 0, 0);
                g.Restore(st);

                int alpha = (int)Math.Round(255 * blinkAlpha);
                using (var pen = new Pen(Color.FromArgb(alpha, btnColor.BackColor), Math.Max(1f, ParseFloat(tbWidth, 2f))))
                {
                    pen.LineJoin = LineJoin.Round;
                    string style = StyleValue();
                    if (style == "dashed") pen.DashPattern = new float[] { 7f, 5f };
                    else if (style == "dotted") pen.DashPattern = new float[] { 1.5f, 4f };
                    if (source.Ring.Glow > 0)
                    {
                        for (int i = 2; i >= 1; i--)
                        {
                            using (var gp = new Pen(Color.FromArgb(alpha / 10 * i, btnColor.BackColor), 2 + source.Ring.Glow * i / 2f))
                                g.DrawPath(gp, hole);
                        }
                    }
                    g.DrawPath(pen, hole);
                }
            }

            // 悬停候选
            if (!dragging && hoverCandidate != Rectangle.Empty && (!hasSel || hoverCandidate != sel))
            {
                var hr = Clamp(hoverCandidate);
                using (var hp = Round(new RectangleF(hr.X, hr.Y, hr.Width, hr.Height), 6))
                {
                    using (var b = new SolidBrush(Color.FromArgb(26, Color.FromArgb(252, 241, 170)))) g.FillPath(b, hp);
                    using (var pen = new Pen(Color.FromArgb(200, Color.FromArgb(252, 241, 170)), 1.4f)) { pen.DashStyle = DashStyle.Dash; g.DrawPath(pen, hp); }
                }
            }

            // 选中框（淡黄色）+ 把手
            using (var pen = new Pen(SelectionColor, 1.6f)) { pen.DashStyle = DashStyle.Dot; g.DrawRectangle(pen, sel); }
            foreach (var h in Handles(sel))
            {
                using (var b = new SolidBrush(SelectionColor)) g.FillRectangle(b, h);
                using (var pen = new Pen(Color.FromArgb(120, 60, 60, 60), 1f)) g.DrawRectangle(pen, h);
            }
            foreach (var rh2 in RadiusHandleRects())
            {
                using (var b = new SolidBrush(Color.FromArgb(251, 191, 36))) g.FillEllipse(b, rh2);
            }

            DrawTextPreview(g, sel);
        }

        // 提示：鼠标移动到提示条上时暂时隐藏，移开后恢复
        if (!hintHidden)
        {
            string hint = "鼠标悬停自动识别 • 左键锁定选区 • 右键清除 • 拖动自定义 • ✓确定 / ✕取消";
            using (var f = new Font("Microsoft YaHei UI", 9.5f))
            using (var b = new SolidBrush(Color.FromArgb(235, 30, 34, 40)))
            {
                var sz = g.MeasureString(hint, f);
                var box = new RectangleF((ClientSize.Width - sz.Width) / 2f - 16, 12, sz.Width + 32, sz.Height + 14);
                hintBox = box;
                using (var path = Round(box, 10)) g.FillPath(b, path);
                using (var tb = new SolidBrush(Color.White))
                    g.DrawString(hint, f, tb, box.X + 16, box.Y + 7);
            }
        }
    }

    RectangleF TextBubbleRect(Graphics g, Rectangle selection)
    {
        string text = tbText.Text.Trim();
        if (string.IsNullOrEmpty(text)) return RectangleF.Empty;
        using (var f = new Font(source.Text.FontName, source.Text.FontSize * (screenRect.Height / 1080f), FontStyle.Bold, GraphicsUnit.Pixel))
        {
            float maxW = Math.Min(source.Text.MaxWidth, ClientSize.Width - 40);
            var lines = Wrap(g, text, f, maxW - 28);
            float lh = f.Size * 1.45f;
            float w = 0;
            foreach (var l in lines) w = Math.Max(w, g.MeasureString(l, f).Width);
            float boxW = w + 28, boxH = lines.Count * lh + 20;
            float xx = selection.X + (selection.Width - boxW) / 2;
            float yy = selection.Bottom + 16;
            if (yy + boxH > ClientSize.Height - 100) yy = selection.Y - boxH - 16;
            return new RectangleF(xx, yy, boxW, boxH);
        }
    }

    void DrawTextPreview(Graphics g, Rectangle selection)
    {
        string text = tbText.Text.Trim();
        if (string.IsNullOrEmpty(text)) return;
        var rect = TextBubbleRect(g, selection);
        using (var f = new Font(source.Text.FontName, source.Text.FontSize * (screenRect.Height / 1080f), FontStyle.Bold, GraphicsUnit.Pixel))
        using (var b = new SolidBrush(Color.FromArgb(255, source.Text.Color)))
        using (var bg = new SolidBrush(Color.FromArgb((int)Math.Round((double)source.Text.BackgroundAlpha), textBgColor)))
        {
            float lh = f.Size * 1.45f;
            using (var path = Round(rect, 10))
            {
                g.FillPath(bg, path);
                using (var pen = new Pen(Color.FromArgb(80, 255, 255, 255), 1f)) g.DrawPath(pen, path);
            }
            float maxW = Math.Min(source.Text.MaxWidth, ClientSize.Width - 40);
            int line = 0;
            foreach (var l in Wrap(g, text, f, maxW - 28))
            {
                g.DrawString(l, f, b, rect.X + 14, rect.Y + 10 + line * lh);
                line++;
            }
        }
    }

    List<string> Wrap(Graphics g, string text, Font font, float maxWidth)
    {
        var lines = new List<string>();
        var tokens = System.Text.RegularExpressions.Regex.Split(text, "(\\s+)");
        string line = "";
        foreach (var token in tokens)
        {
            if (token.Length == 0) continue;
            if (System.Text.RegularExpressions.Regex.IsMatch(token, "^\\s+$")) { if (line.Length > 0) line += " "; continue; }
            var cand = line + token;
            if (g.MeasureString(cand, font).Width <= maxWidth) { line = cand; continue; }
            if (line.Length > 0) { lines.Add(line.TrimEnd()); line = ""; }
            if (g.MeasureString(token, font).Width <= maxWidth) { line = token; continue; }
            foreach (char ch in token)
            {
                var c2 = line + ch;
                if (line.Length > 0 && g.MeasureString(c2, font).Width > maxWidth) { lines.Add(line); line = ""; c2 = ch.ToString(); }
                line = c2;
            }
        }
        if (line.Length > 0) lines.Add(line.TrimEnd());
        if (lines.Count == 0) lines.Add(text);
        return lines;
    }

    GraphicsPath ShapePathForPreview(Rectangle r)
    {
        var p = new GraphicsPath();
        if (cbShape.SelectedIndex == 0)
        {
            p.AddEllipse(r);
        }
        else if (roundPx > 0.5f)
        {
            float rad = Math.Min(roundPx, Math.Min(r.Width, r.Height) / 2f);
            p = Round(new RectangleF(r.X, r.Y, r.Width, r.Height), rad);
        }
        else
        {
            p.AddRectangle(r);
        }
        return p;
    }

    static GraphicsPath Round(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float rad = Math.Max(0, Math.Min(radius, Math.Min(r.Width, r.Height) / 2));
        float d = rad * 2;
        if (d <= 0.2f) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        Program.ModalEscHandler = null;
        if (blinkTimer != null) blinkTimer.Stop();
        if (shot != null) { shot.Dispose(); shot = null; }
        base.OnFormClosed(e);
    }
}

/// <summary>玻璃圆形按钮（无文字图标，统一矢量绘制）</summary>
public class CircleButton : Control
{
    public enum IconKind2 { Play, Pause, Loop, Check, Close, Restart, List, Record, Stop }
    public IconKind2 Icon = IconKind2.Play;
    public bool UseIcon;
    public bool Flat;
    public bool Ring;
    public string Glyph = "";
    public bool Accent = true;
    public Color FillColor = Color.Empty;
    bool hover;
    public CircleButton()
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
        string png = Icon == IconKind2.Pause ? "pause" : Icon == IconKind2.Loop ? "loop" : Icon == IconKind2.Check ? "check" : Icon == IconKind2.Restart ? "reset" : Icon == IconKind2.Close ? "close" : Icon == IconKind2.List ? "list" : Icon == IconKind2.Record ? (Ring ? "record-hollow" : "record") : Icon == IconKind2.Stop ? "stop" : "play";
        if (Icon == IconKind2.Loop)
        {
            var loopIr = RectangleF.Inflate(rect, -rect.Width * 0.16f, -rect.Height * 0.16f);
            if (Accent)
            {
                // 循环开启：粉色实心圆 + 白色循环图标
                using (var b = new SolidBrush(hover ? Color.FromArgb(238, 148, 190) : Color.FromArgb(242, 168, 204)))
                    g.FillEllipse(b, rect);
                IconBank.DrawWhite(g, "loop", loopIr);
            }
            else
            {
                // 循环关闭：无底色 + 较淡图标，与开启态区分
                IconBank.Draw(g, "loop", loopIr, hover ? 0.75f : 0.45f);
            }
            return;
        }
        if (Icon == IconKind2.Record)
        {
            IconBank.Draw(g, png, RectangleF.Inflate(rect, -rect.Width * 0.18f, -rect.Height * 0.18f), 1f);
            return;
        }
        if (Icon == IconKind2.Close)
        {
            using (var b = new SolidBrush(hover ? Color.FromArgb(230, 234, 240) : Color.FromArgb(240, 244, 248)))
                g.FillEllipse(b, rect);
            Icons.Close(g, RectangleF.Inflate(rect, -rect.Width * 0.28f, -rect.Height * 0.28f), Color.FromArgb(130, 136, 148));
            return;
        }
        if (Accent)
        {
            using (var b = new SolidBrush(hover ? Color.FromArgb(238, 148, 190) : Color.FromArgb(242, 168, 204))) g.FillEllipse(b, rect);
            IconBank.DrawWhite(g, png, RectangleF.Inflate(rect, -rect.Width * 0.12f, -rect.Height * 0.12f));
            return;
        }
        if (IconBank.Load(png) != null)
        {
            IconBank.Draw(g, png, RectangleF.Inflate(rect, -3, -3), 1f);
            return;
        }
        var ir = RectangleF.Inflate(rect, -rect.Width * 0.22f, -rect.Height * 0.22f);
        switch (Icon)
        {
            case IconKind2.Pause: Icons.Pause(g, ir, GlassUI.Mint); break;
            case IconKind2.Loop: Icons.Loop(g, ir, GlassUI.Mint); break;
            case IconKind2.Check: Icons.Check(g, ir, GlassUI.Mint); break;
            case IconKind2.Restart: Icons.Reset(g, ir, GlassUI.Mint); break;
            case IconKind2.Close: Icons.Close(g, ir, GlassUI.Mint); break;
            case IconKind2.List: Icons.List(g, ir, GlassUI.Mint); break;
            case IconKind2.Record: Icons.Record(g, ir, GlassUI.Mint); break;
            case IconKind2.Stop: Icons.Stop(g, ir, GlassUI.Mint); break;
            default: Icons.Play(g, ir, GlassUI.Mint); break;
        }
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
}























class DoubleBufferedPanel : Panel
{
    public DoubleBufferedPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
    }
}










