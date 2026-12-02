// iOS 磨砂玻璃风格公共绘制工具 + iOS 开关
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

public static class GlassUI
{
    public static readonly Color Mint = Color.FromArgb(242, 168, 204);
    public static readonly Color MintDeep = Color.FromArgb(232, 127, 174);
    public static readonly Color Ink = Color.FromArgb(34, 38, 46);
    public static readonly Color Muted = Color.FromArgb(118, 124, 134);
    public static readonly Color Dim = Color.FromArgb(150, 156, 166);

    public static GraphicsPath Round(RectangleF r, float radius)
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

    // 柔和的"毛玻璃卡片"：半透明白底 + 细白描边 + 顶部高光
    public static void DrawGlassCard(Graphics g, RectangleF r, float radius, int fillAlpha, bool mint)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = Round(r, radius))
        {
            using (var b = new SolidBrush(Color.FromArgb(fillAlpha, 255, 255, 255)))
                g.FillPath(b, path);
            if (mint)
            {
                using (var b = new SolidBrush(Color.FromArgb(26, Mint)))
                    g.FillPath(b, path);
            }
            using (var pen = new Pen(Color.FromArgb(56, 255, 255, 255), 1.1f))
                g.DrawPath(pen, path);
            // 顶部内高光
            var hi = new RectangleF(r.X + radius * 0.6f, r.Y + 0.6f, r.Width - radius * 1.2f, r.Height * 0.5f);
            using (var b = new LinearGradientBrush(hi, Color.FromArgb(22, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical))
                g.FillRectangle(b, hi);
        }
    }

    public static void DrawSoftShadow(Graphics g, RectangleF r, float radius)
    {
        for (int i = 8; i >= 1; i--)
        {
            var rr = RectangleF.Inflate(r, i * 2.2f, i * 2.6f);
            using (var path = Round(rr, radius + i * 1.2f))
            using (var b = new SolidBrush(Color.FromArgb(7, 0, 0, 0)))
                g.FillPath(b, path);
        }
    }

    // 快速模糊：缩小 → 放大若干次
    public static Bitmap Blur(Bitmap src, int scale)
    {
        if (src == null) return null;
        int w = Math.Max(1, src.Width / scale), h = Math.Max(1, src.Height / scale);
        using (var small = new Bitmap(w, h))
        {
            using (var g = Graphics.FromImage(small))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.DrawImage(src, new Rectangle(0, 0, w, h));
            }
            var back = new Bitmap(src.Width, src.Height);
            using (var g = Graphics.FromImage(back))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(small, new Rectangle(0, 0, src.Width, src.Height));
            }
            return back;
        }
    }
}

/// <summary>iOS 风格开关</summary>
public class ToggleSwitch : Control
{
    bool on;
    bool hover;
    public event Action Changed;

    public ToggleSwitch()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        Size = new Size(46, 26);
    }

    public bool Checked
    {
        get { return on; }
        set { if (on == value) return; on = value; Invalidate(); if (Changed != null) Changed(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var track = new RectangleF(1, 1, Width - 3, Height - 3);
        using (var path = GlassUI.Round(track, track.Height / 2))
        {
            using (var b = new SolidBrush(on ? Color.FromArgb(200, GlassUI.MintDeep) : Color.FromArgb(hover ? 230 : 180, 255, 255, 255)))
                g.FillPath(b, path);
            using (var pen = new Pen(Color.FromArgb(60, 90, 100, 112), 1f))
                g.DrawPath(pen, path);
        }
        float kx = on ? track.Right - track.Height + 3 : track.X + 3;
        using (var kb = new SolidBrush(Color.White))
            g.FillEllipse(kb, kx, track.Y + 3, track.Height - 6, track.Height - 6);
        using (var pen = new Pen(Color.FromArgb(40, 0, 0, 0), 1f))
            g.DrawEllipse(pen, kx, track.Y + 3, track.Height - 6, track.Height - 6);
    }

    protected override void OnClick(EventArgs e) { Checked = !Checked; base.OnClick(e); }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
}

/// <summary>透明玻璃面板：画大圆角磨砂底 + 细白描边</summary>
public class GlassPanel : Panel
{
    public float Radius = 18f;
    public int FillAlpha = 20;
    public GlassPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        GlassUI.DrawGlassCard(g, r, Radius, FillAlpha, false);
    }
}

/// <summary>玻璃文字按钮（圆角胶囊）</summary>
public class GlassTextButton : Control
{
    public string Label = "";
    bool hover;
    public GlassTextButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        Font = new Font("Microsoft YaHei", 8.5f);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (var path = GlassUI.Round(r, Height * 0.42f))
        {
            using (var b = new SolidBrush(Color.FromArgb(hover ? 40 : 22, 255, 255, 255)))
                g.FillPath(b, path);
            using (var pen = new Pen(Color.FromArgb(hover ? 120 : 70, 255, 255, 255), 1f))
                g.DrawPath(pen, path);
        }
        TextRenderer.DrawText(g, Label, Font, ClientRectangle, GlassUI.Ink,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
}





