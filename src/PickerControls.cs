// 选框竖排工具条用的小控件：形状图标、边框样式图标、描边粗细拖动条
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

public class ShapeIconButton : Control
{
    public int Kind;          // 0圆 1椭圆 2圆角矩形 3矩形 4多边形
    public bool Selected;
    bool hover;

    public ShapeIconButton()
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

        // 选中/悬停背景
        var bg = new RectangleF(1, 1, Width - 3, Height - 3);
        using (var path = GlassUI.Round(bg, 8))
        {
            if (Selected)
                using (var b = new SolidBrush(Color.FromArgb(70, GlassUI.Mint)))
                    g.FillPath(b, path);
            else if (hover)
                using (var b = new SolidBrush(Color.FromArgb(50, 255, 255, 255)))
                    g.FillPath(b, path);
            if (Selected)
                using (var pen = new Pen(Color.FromArgb(160, GlassUI.MintDeep), 1f))
                    g.DrawPath(pen, path);
        }

        var c = Selected ? GlassUI.MintDeep : (hover ? GlassUI.Mint : Color.FromArgb(90, 96, 106));
        using (var pen = new Pen(c, 1.6f))
        {
            pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
            var r = new Rectangle(Width / 2 - 10, Height / 2 - 7, 20, 14);
            switch (Kind)
            {
                case 0: g.DrawEllipse(pen, r); break;
                case 1: g.DrawEllipse(pen, new Rectangle(r.X, r.Y + 2, r.Width, r.Height - 4)); break;
                case 2: using (var p = Round(r, 4)) g.DrawPath(pen, p); break;
                case 3: g.DrawRectangle(pen, r); break;
                default:
                    g.DrawPolygon(pen, new[] {
                        new PointF(r.X + r.Width / 2f, r.Y),
                        new PointF(r.Right - 3, r.Y + r.Height / 2f),
                        new PointF(r.X + r.Width / 2f, r.Bottom),
                        new PointF(r.X + 3, r.Y + r.Height / 2f)
                    });
                    break;
            }
        }
    }

    static GraphicsPath Round(Rectangle r, float radius)
    {
        var p = new GraphicsPath();
        float d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
}

public class StyleIconButton : Control
{
    public int Kind;          // 0实线 1虚线 2点线
    public bool Selected;
    bool hover;

    public StyleIconButton()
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

        var bg = new RectangleF(1, 1, Width - 3, Height - 3);
        using (var path = GlassUI.Round(bg, 8))
        {
            if (Selected)
                using (var b = new SolidBrush(Color.FromArgb(70, GlassUI.Mint)))
                    g.FillPath(b, path);
            else if (hover)
                using (var b = new SolidBrush(Color.FromArgb(50, 255, 255, 255)))
                    g.FillPath(b, path);
            if (Selected)
                using (var pen = new Pen(Color.FromArgb(160, GlassUI.MintDeep), 1f))
                    g.DrawPath(pen, path);
        }

        var c = Selected ? GlassUI.MintDeep : (hover ? GlassUI.Mint : Color.FromArgb(90, 96, 106));
        using (var pen = new Pen(c, Selected ? 2.4f : 1.8f))
        {
            pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
            if (Kind == 1) pen.DashPattern = new[] { 4f, 3f };
            else if (Kind == 2) pen.DashPattern = new[] { 1f, 3f };
            g.DrawLine(pen, 8, Height / 2, Width - 9, Height / 2);
        }
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
}

/// <summary>竖着的描边粗细拖动条（毛玻璃轨道 + 粉色填充 + 白色圆形手柄）</summary>
public class WidthSlider : Control
{
    public event Action Changed;
    public bool Horizontal;
    float value = 2f;
    bool dragging;
    const float Min = 0.5f, Max = 14f;

    public WidthSlider()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.SizeNS;
    }

    public float Value
    {
        get { return value; }
        set
        {
            float v = Math.Max(Min, Math.Min(Max, value));
            if (Math.Abs(v - this.value) < 0.01f) return;
            this.value = v;
            Invalidate();
            if (Changed != null) Changed();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (Horizontal) { PaintHorizontal(g); return; }
        int trackX = Width / 2;
        int top = 18, bottom = Height - 26;
        // 轨道
        using (var track = new Pen(Color.FromArgb(50, 255, 255, 255), 6f))
        {
            track.StartCap = LineCap.Round;
            track.EndCap = LineCap.Round;
            g.DrawLine(track, trackX, top, trackX, bottom);
        }
        float t = (value - Min) / (Max - Min);
        int y = bottom - (int)Math.Round(t * (bottom - top));
        // 粉色填充
        using (var fill = new Pen(Color.FromArgb(200, GlassUI.Mint), 6f))
        {
            fill.StartCap = LineCap.Round;
            fill.EndCap = LineCap.Round;
            g.DrawLine(fill, trackX, bottom, trackX, y);
        }
        // 白色圆形手柄 + 阴影
        g.FillEllipse(new SolidBrush(Color.FromArgb(20, 0, 0, 0)), trackX - 6, y - 5, 14, 14);
        g.FillEllipse(new SolidBrush(Color.White), trackX - 7, y - 7, 14, 14);
        using (var pen = new Pen(Color.FromArgb(100, GlassUI.Mint), 1.2f))
            g.DrawEllipse(pen, trackX - 7, y - 7, 14, 14);
        // 数值
        using (var f = new Font("Consolas", 8.5f))
        using (var b = new SolidBrush(Color.FromArgb(110, 118, 130)))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center })
            g.DrawString(value.ToString("0.#"), f, b, new RectangleF(0, bottom + 6, Width, 16), sf);
    }

    void PaintHorizontal(Graphics g)
    {
        int left = 14, right = Width - 14;
        int y = Height / 2 - 6;
        using (var track = new Pen(Color.FromArgb(50, 255, 255, 255), 6f))
        {
            track.StartCap = LineCap.Round;
            track.EndCap = LineCap.Round;
            g.DrawLine(track, left, y, right, y);
        }
        float t = (value - Min) / (Max - Min);
        int x = left + (int)Math.Round(t * (right - left));
        using (var fill = new Pen(Color.FromArgb(200, GlassUI.Mint), 6f))
        {
            fill.StartCap = LineCap.Round;
            fill.EndCap = LineCap.Round;
            g.DrawLine(fill, left, y, x, y);
        }
        g.FillEllipse(new SolidBrush(Color.FromArgb(20, 0, 0, 0)), x - 6, y - 5, 14, 14);
        g.FillEllipse(new SolidBrush(Color.White), x - 7, y - 7, 14, 14);
        using (var pen = new Pen(Color.FromArgb(100, GlassUI.Mint), 1.2f))
            g.DrawEllipse(pen, x - 7, y - 7, 14, 14);
    }

    void SetFromY(int y)
    {
        int top = 18, bottom = Height - 26;
        float t = (float)(bottom - y) / Math.Max(1, bottom - top);
        Value = Min + Math.Max(0, Math.Min(1, t)) * (Max - Min);
    }

    void SetFromX(int x)
    {
        int left = 14, right = Width - 14;
        float t = (float)(x - left) / Math.Max(1, right - left);
        Value = Min + Math.Max(0, Math.Min(1, t)) * (Max - Min);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) { dragging = true; if (Horizontal) SetFromX(e.X); else SetFromY(e.Y); Capture = true; }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragging) { if (Horizontal) SetFromX(e.X); else SetFromY(e.Y); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        dragging = false;
        Capture = false;
        base.OnMouseUp(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        Value += Math.Sign(e.Delta) * 0.5f;
        base.OnMouseWheel(e);
    }
}
