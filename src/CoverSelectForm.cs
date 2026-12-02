// 截屏封面：全屏选区 + 拖动/缩放 + 形状（矩形/圆角/椭圆）
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

public class CoverSelectForm : Form
{
    public Bitmap Cover;
    public bool Ok;

    Bitmap shot;
    Rectangle screenRect;
    Rectangle sel;
    bool hasSel;
    bool dragging, moving;
    int handle = -1;
    Point startPoint;
    Rectangle startRect;
    int shape;   // 0 矩形 1 圆角 2 椭圆
    const int HS = 8;

    Rectangle btnRect, btnRound, btnEllipse, btnOk, btnCancel;

    public CoverSelectForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        screenRect = SystemInformation.VirtualScreen;
        Bounds = screenRect;
        TopMost = true;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        Cursor = Cursors.Cross;
        KeyPreview = true;

        shot = new Bitmap(screenRect.Width, screenRect.Height);
        using (var g = Graphics.FromImage(shot))
            g.CopyFromScreen(screenRect.Left, screenRect.Top, 0, 0, new Size(screenRect.Width, screenRect.Height));

        int w = 420, x = (ClientSize.Width - w) / 2;
        btnRect = new Rectangle(x, 20, 90, 34);
        btnRound = new Rectangle(x + 100, 20, 90, 34);
        btnEllipse = new Rectangle(x + 200, 20, 90, 34);
        btnOk = new Rectangle(x + 320, 16, 46, 42);
        btnCancel = new Rectangle(x + 374, 16, 46, 42);

        Shown += (s, e) => { Program.ModalEscHandler = Cancel; Activate(); Focus(); };
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Cancel(); };
    }

    void Cancel()
    {
        Ok = false;
        Program.ModalEscHandler = null;
        DialogResult = DialogResult.Cancel;
        Close();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Cancel(); return true; }
        if (keyData == Keys.Enter) { Confirm(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    void Confirm()
    {
        if (!hasSel || sel.Width < 8 || sel.Height < 8) return;
        try
        {
            var crop = new Bitmap(sel.Width, sel.Height);
            using (var g = Graphics.FromImage(crop))
            {
                g.DrawImage(shot, new Rectangle(0, 0, sel.Width, sel.Height),
                    new Rectangle(sel.X, sel.Y, sel.Width, sel.Height), GraphicsUnit.Pixel);
            }
            GraphicsPath path;
            if (shape == 2) { path = new GraphicsPath(); path.AddEllipse(0, 0, crop.Width - 1, crop.Height - 1); }
            else if (shape == 1) path = Round(new RectangleF(0, 0, crop.Width - 1, crop.Height - 1), Math.Min(crop.Width, crop.Height) * 0.18f);
            else path = Round(new RectangleF(0, 0, crop.Width - 1, crop.Height - 1), 1f);

            var outBmp = new Bitmap(crop.Width, crop.Height);
            using (var g = Graphics.FromImage(outBmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.SetClip(path);
                g.DrawImage(crop, 0, 0);
                g.ResetClip();
            }
            Cover = outBmp;
            Ok = true;
            Program.ModalEscHandler = null;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch { }
    }

    static GraphicsPath Round(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Max(0.1f, Math.Min(radius, Math.Min(r.Width, r.Height) / 2)) * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    Rectangle[] Handles(Rectangle r)
    {
        int s = HS, cx = r.X + r.Width / 2 - s / 2, cy = r.Y + r.Height / 2 - s / 2;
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
        var hs = Handles(sel);
        for (int i = 0; i < hs.Length; i++) { var h = hs[i]; h.Inflate(4, 4); if (h.Contains(p)) return i; }
        return sel.Contains(p) ? 8 : -1;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        if (btnRect.Contains(e.Location)) { shape = 0; Invalidate(); return; }
        if (btnRound.Contains(e.Location)) { shape = 1; Invalidate(); return; }
        if (btnEllipse.Contains(e.Location)) { shape = 2; Invalidate(); return; }
        if (btnOk.Contains(e.Location)) { Confirm(); return; }
        if (btnCancel.Contains(e.Location)) { Cancel(); return; }
        handle = HitHandle(e.Location);
        startPoint = e.Location;
        startRect = hasSel ? sel : Rectangle.Empty;
        if (handle == -1)
        {
            dragging = true;
            hasSel = false;
            sel = new Rectangle(e.X, e.Y, 0, 0);
        }
        else if (handle == 8) moving = true;
        else dragging = true;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && (dragging || moving))
        {
            if (dragging && handle == -1)
            {
                sel = Rect(startPoint, e.Location);
                hasSel = sel.Width > 2 && sel.Height > 2;
            }
            else if (moving)
            {
                int dx = e.X - startPoint.X, dy = e.Y - startPoint.Y;
                int x = Math.Max(0, Math.Min(ClientSize.Width - startRect.Width, startRect.X + dx));
                int y = Math.Max(0, Math.Min(ClientSize.Height - startRect.Height, startRect.Y + dy));
                sel = new Rectangle(x, y, startRect.Width, startRect.Height);
            }
            else
            {
                var r = startRect;
                int dx = e.X - startPoint.X, dy = e.Y - startPoint.Y;
                switch (handle)
                {
                    case 0: r = Rectangle.FromLTRB(r.Left + dx, r.Top + dy, r.Right, r.Bottom); break;
                    case 1: r = Rectangle.FromLTRB(r.Left, r.Top + dy, r.Right + dx, r.Bottom); break;
                    case 2: r = Rectangle.FromLTRB(r.Left + dx, r.Top, r.Right, r.Bottom + dy); break;
                    case 3: r = Rectangle.FromLTRB(r.Left, r.Top, r.Right + dx, r.Bottom + dy); break;
                    case 4: r = Rectangle.FromLTRB(r.Left, r.Top + dy, r.Right, r.Bottom); break;
                    case 5: r = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom + dy); break;
                    case 6: r = Rectangle.FromLTRB(r.Left + dx, r.Top, r.Right, r.Bottom); break;
                    case 7: r = Rectangle.FromLTRB(r.Left, r.Top, r.Right + dx, r.Bottom); break;
                }
                sel = r;
            }
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (dragging && handle == -1) sel = Rect(startPoint, e.Location);
        hasSel = hasSel && sel.Width > 6 && sel.Height > 6;
        if (!hasSel) hasSel = false;
        dragging = moving = false;
        handle = -1;
        Invalidate();
    }

    static Rectangle Rect(Point a, Point b)
    {
        return Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.DrawImage(shot, 0, 0);

        if (hasSel && sel.Width > 2)
        {
            var st = g.Save();
            var hole = shape == 2 ? EllipsePath(sel) : Round(new RectangleF(sel.X, sel.Y, sel.Width, sel.Height), shape == 1 ? Math.Min(sel.Width, sel.Height) * 0.18f : 1f);
            g.SetClip(hole, CombineMode.Exclude);
            using (var b = new SolidBrush(Color.FromArgb(120, 8, 12, 18)))
                g.FillRectangle(b, ClientRectangle);
            g.Restore(st);
            using (var pen = new Pen(GlassUI.MintDeep, 2f)) g.DrawPath(pen, hole);
            foreach (var h in Handles(sel))
            {
                using (var b = new SolidBrush(GlassUI.Mint)) g.FillRectangle(b, h);
            }
        }
        else
        {
            using (var b = new SolidBrush(Color.FromArgb(120, 8, 12, 18)))
                g.FillRectangle(b, ClientRectangle);
        }

        // 顶部操作条
        DrawBtn(g, btnRect, "矩形", shape == 0);
        DrawBtn(g, btnRound, "圆角", shape == 1);
        DrawBtn(g, btnEllipse, "椭圆", shape == 2);
        DrawCircleBtn(g, btnOk, "✓", true);
        DrawCircleBtn(g, btnCancel, "✕", false);

        using (var f = new Font("Microsoft YaHei", 9.5f))
        using (var b = new SolidBrush(Color.White))
            g.DrawString("拖拽选取封面区域 · 拖动边角调整大小 · Enter/✓ 确认 · Esc/✕ 取消", f, b, 20, ClientSize.Height - 44);
    }

    static GraphicsPath EllipsePath(Rectangle r) { var p = new GraphicsPath(); p.AddEllipse(r); return p; }

    void DrawBtn(Graphics g, Rectangle r, string text, bool sel)
    {
        using (var path = GlassUI.Round(r, 10))
        {
            using (var b = new SolidBrush(sel ? Color.FromArgb(230, GlassUI.Mint) : Color.FromArgb(210, 255, 255, 255)))
                g.FillPath(b, path);
            using (var pen = new Pen(Color.FromArgb(120, 120, 128, 140), 1f))
                g.DrawPath(pen, path);
        }
        using (var f = new Font("Microsoft YaHei", 9f, FontStyle.Bold))
            TextRenderer.DrawText(g, text, f, r, GlassUI.Ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    void DrawCircleBtn(Graphics g, Rectangle r, string glyph, bool ok)
    {
        using (var b = new SolidBrush(ok ? GlassUI.Mint : Color.FromArgb(240, 255, 120, 120)))
            g.FillEllipse(b, r);
        using (var f = new Font("Segoe UI", 13f, FontStyle.Bold))
            TextRenderer.DrawText(g, glyph, f, r, ok ? GlassUI.Ink : Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        Program.ModalEscHandler = null;
        if (shot != null) { shot.Dispose(); shot = null; }
        base.OnFormClosed(e);
    }
}
