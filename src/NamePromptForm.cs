// 简单名称输入弹窗（重命名足迹）
using System;
using System.Drawing;
using System.Windows.Forms;

public class NamePromptForm : Form
{
    public string Value = "";
    readonly TextBox tb;

    public NamePromptForm(string title, string initial)
    {
        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(360, 150);
        BackColor = Color.FromArgb(11, 16, 23);
        ForeColor = Color.FromArgb(230, 237, 246);
        Font = new Font("Microsoft YaHei", 9f);
        AutoScaleMode = AutoScaleMode.None;
        TopMost = true;
        KeyPreview = true;

        var lbl = new Label();
        lbl.SetBounds(20, 18, 320, 20);
        lbl.ForeColor = Color.FromArgb(139, 155, 176);
        lbl.Text = "请输入名称";
        Controls.Add(lbl);

        tb = new TextBox();
        tb.SetBounds(20, 44, 320, 28);
        tb.Text = initial ?? "";
        tb.BackColor = Color.FromArgb(18, 26, 37);
        tb.ForeColor = Color.FromArgb(230, 237, 246);
        tb.BorderStyle = BorderStyle.FixedSingle;
        Controls.Add(tb);

        var ok = new Button();
        ok.SetBounds(140, 96, 90, 32);
        ok.Text = "确定";
        Style(ok);
        ok.DialogResult = DialogResult.OK;
        ok.Click += (s, e) =>
        {
            string v = (tb.Text ?? "").Trim();
            if (v.Length == 0) { MessageBox.Show("名称不能为空。"); return; }
            Value = v;
        };
        Controls.Add(ok);

        var cancel = new Button();
        cancel.SetBounds(240, 96, 90, 32);
        cancel.Text = "取消";
        Style(cancel);
        cancel.DialogResult = DialogResult.Cancel;
        Controls.Add(cancel);

        AcceptButton = ok;
        CancelButton = cancel;
        Shown += (s, e) =>
        {
            Program.ModalEscHandler = () => { DialogResult = DialogResult.Cancel; Close(); };
            tb.Focus();
            tb.SelectAll();
        };
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        Program.ModalEscHandler = null;
        base.OnFormClosed(e);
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
