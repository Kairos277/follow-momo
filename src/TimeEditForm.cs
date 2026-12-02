// 行内编辑时长/间隔的小弹窗（双击时间线行的第二行文字触发）
using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

public class TimeEditForm : Form
{
    public int DurationMs;
    public int GapMs;
    public int StartDelayMs;

    TextBox tbStartS, tbStartMs, tbDurS, tbDurMs, tbGapS, tbGapMs;
    bool syncing;
    readonly bool showStart;
    static readonly Color Bg = Color.FromArgb(11, 16, 23);
    static readonly Color Ink = Color.FromArgb(230, 237, 246);
    static readonly Color Muted = Color.FromArgb(139, 155, 176);

    public TimeEditForm(int duration, int gap, int index, int startDelay = 0, bool showStart = false)
    {
        this.showStart = showStart;
        DurationMs = duration;
        GapMs = gap;
        StartDelayMs = Math.Max(0, startDelay);

        Text = "第 " + (index + 1) + " 步：时间设置";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(520, showStart ? 292 : 254);
        BackColor = Bg;
        ForeColor = Ink;
        Font = new Font("Microsoft YaHei", 9f);
        AutoScaleMode = AutoScaleMode.None;
        TopMost = true;
        KeyPreview = true;

        int y = 16;
        if (showStart)
        {
            AddTimeRow("首次出现时刻", y, StartDelayMs, out tbStartS, out tbStartMs, false);
            y += 40;
        }
        AddTimeRow("显示时长", y, DurationMs, out tbDurS, out tbDurMs, false);
        y += 40;
        AddTimeRow("播放间隔", y, GapMs, out tbGapS, out tbGapMs, false);
        y += 34;

        var hint = new Label();
        hint.SetBounds(16, y, 488, 38);
        hint.ForeColor = Muted;
        hint.Text = "自动换算两种单位：改秒或改毫秒，另一格会自动更新。\r\n出现时刻＝上一步出现时刻＋上一步间隔；显示时长不能大于播放间隔。";
        Controls.Add(hint);

        var ok = new Button();
        ok.SetBounds(190, ClientSize.Height - 50, 100, 32);
        ok.Text = "确定";
        Style(ok);
        ok.DialogResult = DialogResult.OK;
        ok.Click += (s, e) =>
        {
            int d, g, st;
            if (!ReadMs(tbDurS, tbDurMs, 100, "显示时长", out d)) return;
            if (!ReadMs(tbGapS, tbGapMs, 0, "播放间隔", out g)) return;
            if (d > g)
            {
                // 显示时长不能超过间隔：自动把显示时长收缩到间隔时长并提示
                int adjusted = Math.Max(100, g);
                d = adjusted;
                g = adjusted;
                SetBoth(tbDurS, tbDurMs, d);
                SetBoth(tbGapS, tbGapMs, g);
                MessageBox.Show("显示时长不能大于播放间隔，已自动把显示时长调整为 "
                    + (d / 1000.0).ToString("0.###", CultureInfo.InvariantCulture) + " 秒。");
            }
            st = StartDelayMs;
            if (showStart && !ReadMs(tbStartS, tbStartMs, 0, "首次出现时刻", out st)) return;
            DurationMs = d;
            GapMs = g;
            StartDelayMs = Math.Max(0, st);
        };
        Controls.Add(ok);

        var cancel = new Button();
        cancel.SetBounds(310, ClientSize.Height - 50, 100, 32);
        cancel.Text = "取消";
        Style(cancel);
        cancel.DialogResult = DialogResult.Cancel;
        Controls.Add(cancel);

        AcceptButton = ok;
        CancelButton = cancel;
        Shown += (s, e) =>
        {
            Program.ModalEscHandler = () => { DialogResult = DialogResult.Cancel; Close(); };
            // 打开后默认先编辑「播放间隔」的毫秒输入框
            BeginInvoke(new Action(() =>
            {
                var box = tbGapMs;
                if (box != null && !box.IsDisposed) { box.Focus(); box.SelectAll(); }
            }));
        };
    }

    void AddTimeRow(string label, int y, int ms, out TextBox tbS, out TextBox tbMs, bool unused)
    {
        var l = new Label();
        l.SetBounds(16, y + 3, 110, 20);
        l.ForeColor = Muted;
        l.Text = label;
        Controls.Add(l);

        tbS = MakeBox(128, y, 92, (ms / 1000.0).ToString("0.0##", CultureInfo.InvariantCulture));
        var unitS = new Label();
        unitS.SetBounds(224, y + 3, 24, 20);
        unitS.ForeColor = Muted;
        unitS.Text = "秒";
        Controls.Add(unitS);

        tbMs = MakeBox(262, y, 100, ms.ToString());
        var unitMs = new Label();
        unitMs.SetBounds(366, y + 3, 42, 20);
        unitMs.ForeColor = Muted;
        unitMs.Text = "毫秒";
        Controls.Add(unitMs);

        var boxS = tbS;
        var boxMs = tbMs;
        boxS.TextChanged += (s, e) =>
        {
            if (syncing) return;
            double v;
            if (!double.TryParse(boxS.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return;
            syncing = true;
            try { boxMs.Text = ((int)Math.Round(v * 1000.0)).ToString(); }
            finally { syncing = false; }
        };
        boxMs.TextChanged += (s, e) =>
        {
            if (syncing) return;
            int v;
            if (!int.TryParse(boxMs.Text.Trim(), out v)) return;
            syncing = true;
            try { boxS.Text = (v / 1000.0).ToString("0.0##", CultureInfo.InvariantCulture); }
            finally { syncing = false; }
        };
    }

    void SetBoth(TextBox boxS, TextBox boxMs, int ms)
    {
        syncing = true;
        try
        {
            boxS.Text = (ms / 1000.0).ToString("0.0##", CultureInfo.InvariantCulture);
            boxMs.Text = ms.ToString();
        }
        finally { syncing = false; }
    }

    bool ReadMs(TextBox boxS, TextBox boxMs, int minMs, string name, out int ms)
    {
        ms = 0;
        int v;
        if (!int.TryParse(boxMs.Text.Trim(), out v))
        {
            MessageBox.Show(name + "请填写不小于 " + minMs + " 的毫秒数。");
            return false;
        }
        if (v < minMs)
        {
            MessageBox.Show(name + "不能小于 " + minMs + " 毫秒。");
            return false;
        }
        ms = v;
        return true;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        Program.ModalEscHandler = null;
        base.OnFormClosed(e);
    }

    TextBox MakeBox(int x, int y, int w, string text)
    {
        var tb = new TextBox();
        tb.SetBounds(x, y, w, 26);
        tb.Text = text;
        tb.BackColor = Color.FromArgb(18, 26, 37);
        tb.ForeColor = Ink;
        tb.BorderStyle = BorderStyle.FixedSingle;
        Controls.Add(tb);
        return tb;
    }

    void Style(Button b)
    {
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderColor = Color.FromArgb(34, 48, 68);
        b.BackColor = Color.FromArgb(18, 26, 37);
        b.ForeColor = Color.FromArgb(203, 213, 225);
        b.Cursor = Cursors.Hand;
    }
}

