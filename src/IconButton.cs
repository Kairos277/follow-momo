// 图标按钮：用 GDI+ 画简单的矢量图标（撤销/重做/恢复默认/吸色笔/喇叭）
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

public enum IconKind { Undo, Redo, Reset, Save, Export, Import, Eyedropper, Speaker, Palette, Clear }

public class IconButton : Control
{
    public IconKind Kind = IconKind.Undo;
    public string Tip = "";
    bool hover;
    readonly ToolTip tip = new ToolTip();

    public IconButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        Size = new Size(34, 30);
    }

    public void SetTip(string text)
    {
        Tip = text;
        tip.SetToolTip(this, text);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bool on = Enabled;
        // 无白底，只画图标本身（hover 时轻微提亮）
        var c = on ? (hover ? GlassUI.Ink : GlassUI.Muted) : Color.FromArgb(165, 172, 182);
        var ir = new RectangleF(Width / 2f - 10f, Height / 2f - 10f, 20f, 20f);
        string pn = Kind == IconKind.Save ? "save" : Kind == IconKind.Undo ? "undo" : Kind == IconKind.Redo ? "redo" : Kind == IconKind.Reset ? "reset-default" : Kind == IconKind.Export ? "export" : Kind == IconKind.Import ? "import" : Kind == IconKind.Clear ? "delete" : null;
        if (pn != null && IconBank.Load(pn) != null) { IconBank.Draw(g, pn, new RectangleF(Width / 2f - 13f, Height / 2f - 13f, 26f, 26f), on ? 1f : 0.28f); return; }
        switch (Kind)
        {
            case IconKind.Save: Icons.Save(g, ir, c); break;
            case IconKind.Undo: Icons.Undo(g, ir, c, false); break;
            case IconKind.Redo: Icons.Undo(g, ir, c, true); break;
            case IconKind.Reset: Icons.ResetDefault(g, ir, c); break;
            case IconKind.Clear: Icons.Delete(g, ir, c); break;
            case IconKind.Eyedropper: DrawEyedropper(g, c); break;
            case IconKind.Speaker: DrawSpeaker(g, c); break;
            case IconKind.Palette: DrawPalette(g); break;
        }
    }

    void DrawPalette(Graphics g)
    {
        g.TranslateTransform(Width / 2f, Height / 2f);
        float r = 9f;
        Color[] cols = new[] { Color.FromArgb(239, 68, 68), Color.FromArgb(245, 158, 11), Color.FromArgb(250, 204, 21), Color.FromArgb(34, 197, 94), Color.FromArgb(59, 130, 246), Color.FromArgb(168, 85, 247) };
        for (int i = 0; i < 6; i++)
        {
            using (var b = new SolidBrush(cols[i]))
                g.FillPie(b, -r, -r, r * 2, r * 2, i * 60 - 90, 60);
        }
        using (var b = new SolidBrush(Color.FromArgb(18, 26, 37)))
            g.FillEllipse(b, -3.4f, -3.4f, 6.8f, 6.8f);
    }

    void DrawEyedropper(Graphics g, Color c)
    {
        g.TranslateTransform(Width / 2f, Height / 2f);
        using (var pen = new Pen(c, 1.7f))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            g.DrawLine(pen, -6, 7, 5, -4);
            using (var b = new SolidBrush(c))
            {
                g.FillEllipse(b, 3f, -8f, 7f, 7f);
                var tri = new[] { new PointF(6.2f, -2.6f), new PointF(9.4f, 0.4f), new PointF(3.8f, 6f) };
                g.FillPolygon(b, tri);
            }
        }
    }

    void DrawSpeaker(Graphics g, Color c)
    {
        g.TranslateTransform(Width / 2f, Height / 2f);
        using (var pen = new Pen(c, 1.7f))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            using (var b = new SolidBrush(c))
            {
                g.FillPolygon(b, new[] { new PointF(-9f, -3f), new PointF(-5f, -3f), new PointF(-1f, -7f), new PointF(-1f, 7f), new PointF(-5f, 3f), new PointF(-9f, 3f) });
            }
            g.DrawArc(pen, -2f, -5f, 9f, 10f, -55, 110);
            g.DrawArc(pen, -1f, -7f, 13f, 14f, -50, 100);
        }
    }

    static GraphicsPath Rounded(Rectangle r, float radius)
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





