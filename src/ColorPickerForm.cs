// 取色器：色盘 + 亮度 + 十六进制 + 吸色笔（可从屏幕任意位置取色）
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

public class ColorPickerForm : Form
{
    public Color SelectedColor = Color.White;

    Bitmap wheel;
    int wheelSize = 208;
    float hue;      // 0..360
    float sat;      // 0..1
    float val = 1f; // 0..1
    bool draggingWheel;
    TextBox hex;
    TrackBar bright;
    Panel preview;
    bool updating;

    static readonly Color Bg = Color.FromArgb(11, 16, 23);
    static readonly Color Ink = Color.FromArgb(230, 237, 246);
    static readonly Color Muted = Color.FromArgb(139, 155, 176);

    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
    [DllImport("gdi32.dll")] static extern uint GetPixel(IntPtr hdc, int x, int y);

    public ColorPickerForm(Color initial)
    {
        Text = "选择颜色";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(356, 470);
        BackColor = Bg;
        ForeColor = Ink;
        Font = new Font("Microsoft YaHei", 9f);
        AutoScaleMode = AutoScaleMode.None;
        TopMost = true;

        SelectedColor = initial;
        ColorToHsv(initial, out hue, out sat, out val);
        RebuildWheel();

        var wheelBox = new PictureBox();
        wheelBox.SetBounds(74, 16, wheelSize, wheelSize);
        wheelBox.BackColor = Bg;
        wheelBox.Image = wheel;
        wheelBox.Cursor = Cursors.Cross;
        wheelBox.MouseDown += (s, e) => { draggingWheel = true; PickWheel(e.Location); };
        wheelBox.MouseMove += (s, e) => { if (draggingWheel) PickWheel(e.Location); };
        wheelBox.MouseUp += (s, e) => { draggingWheel = false; };
        Controls.Add(wheelBox);

        var lblBright = new Label();
        lblBright.SetBounds(36, 240, 60, 20);
        lblBright.ForeColor = Muted;
        lblBright.Text = "亮度";
        Controls.Add(lblBright);

        bright = new TrackBar();
        bright.SetBounds(94, 232, 226, 32);
        bright.Minimum = 10;
        bright.Maximum = 100;
        bright.Value = Math.Max(10, (int)Math.Round(val * 100));
        bright.TickStyle = TickStyle.None;
        bright.BackColor = Bg;
        bright.ValueChanged += (s, e) => { val = bright.Value / 100f; RebuildWheel(); UpdateFromHsv(); };
        Controls.Add(bright);

        preview = new Panel();
        preview.SetBounds(16, 292, 52, 34);
        preview.BorderStyle = BorderStyle.FixedSingle;
        preview.BackColor = SelectedColor;
        Controls.Add(preview);

        var lblHex = new Label();
        lblHex.SetBounds(78, 296, 40, 20);
        lblHex.ForeColor = Muted;
        lblHex.Text = "#";
        Controls.Add(lblHex);

        hex = new TextBox();
        hex.SetBounds(104, 292, 96, 26);
        hex.BackColor = Color.FromArgb(18, 26, 37);
        hex.ForeColor = Ink;
        hex.BorderStyle = BorderStyle.FixedSingle;
        hex.MaxLength = 6;
        hex.Text = HexOf(SelectedColor);
        hex.TextChanged += (s, e) =>
        {
            if (updating) return;
            var c = ConfigLoader.ParseColor("#" + hex.Text, Color.Empty);
            if (c != Color.Empty)
            {
                SelectedColor = c;
                ColorToHsv(c, out hue, out sat, out val);
                preview.BackColor = c;
                updating = true;
                bright.Value = Math.Max(10, (int)Math.Round(val * 100));
                updating = false;
                RebuildWheel();
            }
        };
        Controls.Add(hex);

        var btnPick = new IconButton();
        btnPick.Kind = IconKind.Eyedropper;
        btnPick.SetTip("吸色笔：从屏幕任意位置取色");
        btnPick.SetBounds(300, 290, 36, 30);
        btnPick.Click += (s, e) => StartEyedropper();
        Controls.Add(btnPick);

        var btnOk = new Button();
        btnOk.SetBounds(150, 420, 90, 34);
        btnOk.Text = "确定";
        StyleButton(btnOk);
        btnOk.DialogResult = DialogResult.OK;
        btnOk.Click += (s, e) => { ResultColor = SelectedColor; };
        Controls.Add(btnOk);

        var btnCancel = new Button();
        btnCancel.SetBounds(250, 420, 90, 34);
        btnCancel.Text = "取消";
        StyleButton(btnCancel);
        btnCancel.DialogResult = DialogResult.Cancel;
        Controls.Add(btnCancel);

        CancelButton = btnCancel;
        AcceptButton = btnOk;
        KeyPreview = true;
        var tip = new Label();
        tip.SetBounds(16, 336, 324, 60);
        tip.ForeColor = Muted;
        tip.Font = new Font("Microsoft YaHei", 7.5f);
        tip.Text = "拖动色盘选颜色，右边滑杆调亮度；\r\n点「吸色笔」后屏幕变暗，点哪里取哪里的颜色；\r\n也可以直接输入 #RRGGBB。";
        Controls.Add(tip);
    }

    public Color ResultColor { get; private set; }

    void StyleButton(Button b)
    {
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderColor = Color.FromArgb(34, 48, 68);
        b.BackColor = Color.FromArgb(18, 26, 37);
        b.ForeColor = Color.FromArgb(203, 213, 225);
        b.Cursor = Cursors.Hand;
    }

    void PickWheel(Point p)
    {
        float cx = wheelSize / 2f, cy = wheelSize / 2f;
        float dx = p.X - cx, dy = p.Y - cy;
        float dist = (float)Math.Sqrt(dx * dx + dy * dy);
        float radius = wheelSize / 2f - 2;
        if (dist > radius) dist = radius;
        hue = (float)((Math.Atan2(dy, dx) * 180 / Math.PI + 360) % 360);
        sat = dist / radius;
        UpdateFromHsv();
    }

    void UpdateFromHsv()
    {
        var c = HsvToColor(hue, sat, val);
        SelectedColor = c;
        preview.BackColor = c;
        updating = true;
        hex.Text = HexOf(c);
        updating = false;
        Invalidate();
    }

    void RebuildWheel()
    {
        if (wheel != null) wheel.Dispose();
        wheel = new Bitmap(wheelSize, wheelSize);
        using (var g = Graphics.FromImage(wheel))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            float cx = wheelSize / 2f, cy = wheelSize / 2f;
            float radius = wheelSize / 2f - 2;
            for (int y = 0; y < wheelSize; y++)
            {
                for (int x = 0; x < wheelSize; x++)
                {
                    float dx = x - cx, dy = y - cy;
                    float dist = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (dist > radius) continue;
                    float h = (float)((Math.Atan2(dy, dx) * 180 / Math.PI + 360) % 360);
                    float s = dist / radius;
                    var c = HsvToColor(h, s, val);
                    wheel.SetPixel(x, y, Color.FromArgb(255, c));
                }
            }
            // 当前选点
            float px = cx + (float)Math.Cos(hue * Math.PI / 180) * sat * radius;
            float py = cy + (float)Math.Sin(hue * Math.PI / 180) * sat * radius;
            using (var pen = new Pen(Color.White, 2f)) g.DrawEllipse(pen, px - 5, py - 5, 10, 10);
            using (var pen = new Pen(Color.FromArgb(180, 0, 0, 0), 1f)) g.DrawEllipse(pen, px - 6, py - 6, 12, 12);
        }
        foreach (Control c in Controls)
        {
            var pb = c as PictureBox;
            if (pb != null) { pb.Image = wheel; break; }
        }
    }

    void StartEyedropper()
    {
        Hide();
        Color picked;
        using (var eye = new EyedropperForm())
        {
            var dr = eye.ShowDialog();
            picked = eye.Picked;
        }
        Show();
        Activate();
        if (picked != Color.Empty)
        {
            SelectedColor = picked;
            ColorToHsv(picked, out hue, out sat, out val);
            preview.BackColor = picked;
            updating = true;
            hex.Text = HexOf(picked);
            bright.Value = Math.Max(10, (int)Math.Round(val * 100));
            updating = false;
            RebuildWheel();
            Invalidate();
        }
    }

    static string HexOf(Color c)
    {
        return c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
    }

    public static Color HsvToColor(float h, float s, float v)
    {
        float c = v * s;
        float x = c * (1 - Math.Abs((h / 60f) % 2 - 1));
        float m = v - c;
        float r = 0, g = 0, b = 0;
        if (h < 60) { r = c; g = x; }
        else if (h < 120) { r = x; g = c; }
        else if (h < 180) { g = c; b = x; }
        else if (h < 240) { g = x; b = c; }
        else if (h < 300) { r = x; b = c; }
        else { r = c; b = x; }
        return Color.FromArgb(
            (int)Math.Round((r + m) * 255),
            (int)Math.Round((g + m) * 255),
            (int)Math.Round((b + m) * 255));
    }

    public static void ColorToHsv(Color c, out float h, out float s, out float v)
    {
        float r = c.R / 255f, g = c.G / 255f, b = c.B / 255f;
        float max = Math.Max(r, Math.Max(g, b));
        float min = Math.Min(r, Math.Min(g, b));
        float delta = max - min;
        v = max;
        s = max <= 0 ? 0 : delta / max;
        if (delta <= 0) { h = 0; return; }
        if (max == r) h = 60 * (((g - b) / delta) % 6);
        else if (max == g) h = 60 * (((b - r) / delta) + 2);
        else h = 60 * (((r - g) / delta) + 4);
        if (h < 0) h += 360;
    }
}

/// <summary>全屏吸色：几乎透明，点哪取哪</summary>
public class EyedropperForm : Form
{
    public Color Picked = Color.Empty;

    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
    [DllImport("gdi32.dll")] static extern uint GetPixel(IntPtr hdc, int x, int y);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);

    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X; public int Y; }

    public EyedropperForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = SystemInformation.VirtualScreen;
        TopMost = true;
        ShowInTaskbar = false;
        Opacity = 0.01;
        Cursor = Cursors.Cross;
        KeyPreview = true;

        MouseDown += (s, e) =>
        {
            POINT p;
            GetCursorPos(out p);
            Hide();
            try
            {
                IntPtr dc = GetDC(IntPtr.Zero);
                uint raw = GetPixel(dc, p.X, p.Y);
                ReleaseDC(IntPtr.Zero, dc);
                int r = (int)(raw & 0xFF);
                int g = (int)((raw >> 8) & 0xFF);
                int b = (int)((raw >> 16) & 0xFF);
                Picked = Color.FromArgb(r, g, b);
            }
            catch { }
            DialogResult = DialogResult.OK;
            Close();
        };
        KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
        };
    }
}




