using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// 足迹参数代码框：导出时展示可复制的代码，导入时提供粘贴输入框
public class PresetCodeForm : Form
{
    readonly TextBox txt;
    readonly Label tip;
    readonly bool exportMode;

    public PresetCodeForm(bool exportMode, string title)
    {
        this.exportMode = exportMode;
        Text = title;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        ClientSize = new Size(580, 500);
        BackColor = Color.White;
        Font = new Font("Microsoft YaHei", 9f);

        using (var path = GlassUI.Round(new Rectangle(0, 0, 580, 500), 20))
            Region = new Region(path);

        var lblTitle = new Label();
        lblTitle.Text = title;
        lblTitle.Font = new Font("Microsoft YaHei", 13f, FontStyle.Bold);
        lblTitle.ForeColor = Color.FromArgb(232, 127, 174);
        lblTitle.SetBounds(20, 16, 380, 26);
        Controls.Add(lblTitle);

        // 右上角：关闭按钮
        var btnClose = new CircleIconButton();
        btnClose.Icon = CircleIconButton.IconKind.Close;
        btnClose.SetBounds(526, 18, 28, 28);
        btnClose.ToolTipText = "关闭";
        btnClose.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
        Controls.Add(btnClose);

        tip = new Label();
        tip.Text = exportMode
            ? "已压缩成短分享码（不含封面），点右上角粉色复制按钮后发送给朋友。"
            : "粘贴朋友发来的足迹分享码（也兼容旧版 JSON 代码），点右上角粉色对勾按钮导入。";
        tip.ForeColor = Color.FromArgb(118, 124, 134);
        tip.SetBounds(20, 46, 480, 20);
        Controls.Add(tip);

        txt = new TextBox();
        txt.Multiline = true;
        txt.ScrollBars = ScrollBars.Both;
        txt.WordWrap = false;
        txt.Font = new Font("Consolas", 9f);
        txt.SetBounds(20, 74, 540, 400);
        txt.ReadOnly = exportMode;
        txt.BackColor = exportMode ? Color.FromArgb(250, 250, 252) : Color.White;
        txt.BorderStyle = BorderStyle.FixedSingle;
        Controls.Add(txt);

        // 右上角粉色圆形按钮（关闭按钮左侧）
        if (exportMode)
        {
            var btnCopy = new FloatingCircleButton();
            btnCopy.Mode = FloatingCircleButton.ButtonMode.Copy;
            btnCopy.SetBounds(486, 14, 36, 36);
            btnCopy.ToolTipText = "复制代码";
            btnCopy.Click += (s, e) =>
            {
                try
                {
                    if (txt.TextLength > 0) Clipboard.SetText(txt.Text);
                    tip.Text = "已复制到剪贴板，可直接粘贴发送。";
                    tip.ForeColor = Color.FromArgb(214, 90, 140);
                }
                catch (Exception ex) { MessageBox.Show(this, "复制失败：" + ex.Message, Text); }
            };
            Controls.Add(btnCopy);
            btnCopy.BringToFront();
            txt.Select(0, 0);
        }
        else
        {
            var btnImport = new FloatingCircleButton();
            btnImport.Mode = FloatingCircleButton.ButtonMode.Check;
            btnImport.SetBounds(486, 14, 36, 36);
            btnImport.ToolTipText = "导入";
            btnImport.Click += (s, e) =>
            {
                if (string.IsNullOrEmpty(txt.Text.Trim()))
                {
                    MessageBox.Show(this, "请先粘贴足迹参数代码。", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(btnImport);
            btnImport.BringToFront();
        }
    }

    public string Code
    {
        get { return txt.Text; }
        set { txt.Text = value ?? ""; }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using (var pen = new Pen(Color.FromArgb(215, 220, 230), 1f))
        using (var path = GlassUI.Round(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 20))
            e.Graphics.DrawPath(pen, path);
    }
}

// 右上角圆形图标按钮（灰色圆底 + 图标）
public class CircleIconButton : Control
{
    public enum IconKind { Close, Copy }
    public IconKind Icon = IconKind.Close;
    public string ToolTipText = "";
    bool hover;
    readonly ToolTip tip = new ToolTip();

    public CircleIconButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        Size = new Size(28, 28);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        hover = true;
        tip.SetToolTip(this, ToolTipText);
        Invalidate();
        base.OnMouseEnter(e);
    }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(1.5f, 1.5f, 25f, 25f);
        Color bg = hover ? Color.FromArgb(225, 229, 236) : Color.FromArgb(238, 242, 246);
        using (var b = new SolidBrush(bg))
            g.FillEllipse(b, r);

        Color ic = Color.FromArgb(120, 126, 138);
        switch (Icon)
        {
            case IconKind.Close:
                // 灰色 X
                using (var p = new Pen(ic, 1.6f))
                {
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    g.DrawLine(p, 10, 10, 18, 18);
                    g.DrawLine(p, 18, 10, 10, 18);
                }
                break;
            case IconKind.Copy:
                IconBank.Draw(g, "copy", new RectangleF(7, 7, 14, 14));
                break;
        }
    }
}

// 粉色主按钮
public class AccentButton : Control
{
    bool hover, down;
    public AccentButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        Size = new Size(120, 36);
    }
    public new string Text = "";
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color fill = Color.FromArgb(232, 127, 174);
        if (hover) fill = Color.FromArgb(240, 150, 190);
        if (down) fill = Color.FromArgb(210, 100, 155);
        var r = new RectangleF(0, 0, Width, Height);
        using (var path = GlassUI.Round(r, 18))
        using (var b = new SolidBrush(fill))
            g.FillPath(b, path);
        TextRenderer.DrawText(g, Text, new Font("Microsoft YaHei", 10f, FontStyle.Bold),
            ClientRectangle, Color.White,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

// 粉色圆形悬浮按钮（白色对勾）
public class FloatingCircleButton : Control
{
    public enum ButtonMode { Check, Copy }
    public ButtonMode Mode = ButtonMode.Check;
    bool hover, down;
    public string ToolTipText = "";
    readonly ToolTip tip = new ToolTip();

    public FloatingCircleButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        Size = new Size(44, 44);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        hover = true;
        tip.SetToolTip(this, ToolTipText);
        Invalidate(); base.OnMouseEnter(e);
    }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color fill = Color.FromArgb(242, 168, 204);
        if (hover) fill = Color.FromArgb(248, 185, 215);
        if (down) fill = Color.FromArgb(220, 145, 190);
        g.FillEllipse(new SolidBrush(fill), 0, 0, Width, Height);

        if (Mode == ButtonMode.Check)
        {
            // 白色对勾
            using (var p = new Pen(Color.White, 3f))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                g.DrawLines(p, new[] {
                    new PointF(Width * 0.28f, Height * 0.52f),
                    new PointF(Width * 0.44f, Height * 0.68f),
                    new PointF(Width * 0.72f, Height * 0.34f),
                });
            }
        }
        else
        {
            // 白色复制图标（两层矩形）
            using (var b = new SolidBrush(Color.White))
            {
                // 后层矩形
                g.FillRectangle(b, Width * 0.42f, Height * 0.28f, Width * 0.34f, Height * 0.34f);
                // 前层矩形（粉色填充露出白边）
                g.FillRectangle(b, Width * 0.28f, Height * 0.42f, Width * 0.34f, Height * 0.34f);
                // 用粉色覆盖前层内部
                using (var b2 = new SolidBrush(fill))
                    g.FillRectangle(b2, Width * 0.32f, Height * 0.46f, Width * 0.26f, Height * 0.26f);
            }
        }
    }
}

public class RoundButton : Button
{
    bool hover;
    public RoundButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        Font = new Font("Microsoft YaHei", 10f, FontStyle.Bold);
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
        Color fill = BackColor;
        if (hover)
        {
            int r0 = Math.Min(255, fill.R + 10), g0 = Math.Min(255, fill.G + 10), b0 = Math.Min(255, fill.B + 10);
            fill = Color.FromArgb(fill.A, r0, g0, b0);
        }
        using (var path = GlassUI.Round(r, 18))
        using (var b = new SolidBrush(fill))
            g.FillPath(b, path);
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, ForeColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}


