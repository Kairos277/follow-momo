using System;
using System.Drawing;
using System.Windows.Forms;

// 批量修改喵步时间：出现时刻支持整体偏移/统一设为，显示时长统一设为
public class BatchTimeForm : Form
{
    readonly CheckBox chkAt;
    readonly ComboBox cbAtMode;
    readonly NumericUpDown numAt;
    readonly CheckBox chkDuration;
    readonly NumericUpDown numDuration;

    public bool ApplyAt { get { return chkAt.Checked; } }
    public bool UniformAt { get { return cbAtMode.SelectedIndex == 1; } }
    public int AtValue { get { return (int)numAt.Value; } }
    public bool ApplyDuration { get { return chkDuration.Checked; } }
    public int DurationValue { get { return (int)numDuration.Value; } }

    public BatchTimeForm(int count)
    {
        Text = "批量修改喵步时间";
        TopMost = true;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.FromArgb(248, 250, 253);
        ClientSize = new Size(430, 250);
        KeyPreview = true;

        var title = new Label();
        title.Text = "已选中 " + count + " 个喵步";
        title.Font = new Font("Microsoft YaHei", 11f, FontStyle.Bold);
        title.ForeColor = Color.FromArgb(55, 61, 76);
        title.SetBounds(22, 16, 380, 26);
        Controls.Add(title);

        chkAt = new CheckBox();
        chkAt.Text = "修改出现时刻";
        chkAt.Font = new Font("Microsoft YaHei", 10f);
        chkAt.SetBounds(22, 58, 150, 26);
        Controls.Add(chkAt);

        cbAtMode = new ComboBox();
        cbAtMode.DropDownStyle = ComboBoxStyle.DropDownList;
        cbAtMode.Items.AddRange(new object[] { "整体偏移", "统一设为" });
        cbAtMode.SelectedIndex = 0;
        cbAtMode.SetBounds(176, 58, 100, 26);
        Controls.Add(cbAtMode);

        numAt = new NumericUpDown();
        numAt.Minimum = -600000;
        numAt.Maximum = 600000;
        numAt.Increment = 100;
        numAt.Value = 0;
        numAt.ThousandsSeparator = true;
        numAt.SetBounds(284, 58, 118, 26);
        Controls.Add(numAt);
        var atUnit = new Label();
        atUnit.Text = "ms";
        atUnit.SetBounds(406, 61, 20, 20);
        Controls.Add(atUnit);

        chkDuration = new CheckBox();
        chkDuration.Text = "修改显示时长（统一设为）";
        chkDuration.Font = new Font("Microsoft YaHei", 10f);
        chkDuration.SetBounds(22, 104, 230, 26);
        Controls.Add(chkDuration);

        numDuration = new NumericUpDown();
        numDuration.Minimum = 1;
        numDuration.Maximum = 600000;
        numDuration.Increment = 100;
        numDuration.Value = 1000;
        numDuration.ThousandsSeparator = true;
        numDuration.SetBounds(284, 104, 118, 26);
        Controls.Add(numDuration);
        var durUnit = new Label();
        durUnit.Text = "ms";
        durUnit.SetBounds(406, 107, 20, 20);
        Controls.Add(durUnit);

        var hint = new Label();
        hint.Text = "留空的项不会修改；“统一设为”会让所有选中喵步同时出现。";
        hint.ForeColor = Color.FromArgb(120, 126, 138);
        hint.Font = new Font("Microsoft YaHei", 8.5f);
        hint.SetBounds(22, 150, 390, 24);
        Controls.Add(hint);

        var ok = new Button();
        ok.Text = "确定";
        ok.DialogResult = DialogResult.OK;
        ok.SetBounds(238, 196, 76, 30);
        Controls.Add(ok);

        var cancel = new Button();
        cancel.Text = "取消";
        cancel.DialogResult = DialogResult.Cancel;
        cancel.SetBounds(326, 196, 76, 30);
        Controls.Add(cancel);

        AcceptButton = ok;
        CancelButton = cancel;
        chkAt.Checked = true;
        chkDuration.Checked = true;
        chkAt.CheckedChanged += (s, e) => UpdateEnabled();
        chkDuration.CheckedChanged += (s, e) => UpdateEnabled();
        UpdateEnabled();

        KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
        };
    }

    void UpdateEnabled()
    {
        cbAtMode.Enabled = chkAt.Checked;
        numAt.Enabled = chkAt.Checked;
        numDuration.Enabled = chkDuration.Checked;
    }
}
