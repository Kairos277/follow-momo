// 时间线列表：每行右侧带「编辑 / 删除」图标，支持拖动排序
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

public class TimelinePanel : Panel
{
    public event Action<int> StepClicked;
    public event Action<List<int>> BatchDeleteRequested;
    public event Action<List<int>, int> BatchMoveRequested;
    public event Action<int> SelectionChanged;
    public bool BatchMode;
    public int SelectedCount { get { return multi.Count; } }
    public bool HasSelection { get { return current >= 0 || multi.Count > 0; } }
    int batchAnchor = -1;
    int batchLast = -1;
    public event Action SelectionDismissed;
    int canceledAt;
    public bool IsRowSelected(int i) { return multi.Contains(i); }
    public List<int> GetSelectedIndices()
    {
        var list = new List<int>();
        foreach (var i in multi) if (i >= 0 && i < rows.Count) list.Add(i);
        list.Sort();
        return list;
    }
    public int Count { get { return rows.Count; } }
    public void TriggerBatchDelete()
    {
        var list = new List<int>();
        foreach (var i in multi) if (i >= 0 && i < rows.Count) list.Add(i);
        list.Sort();
        if (list.Count > 0) { if (BatchDeleteRequested != null) BatchDeleteRequested(list); multi.Clear(); SetBatchMode(false); }
    }
    public bool IsRowAt(Point p) { int idx = HitRow(p.Y); return idx >= 0 && idx < rows.Count; }

    public void SetBatchMode(bool on)
    {
        BatchMode = on; if (!on) { multi.Clear(); batchAnchor = -1; batchLast = -1; } Invalidate();
        if (SelectionChanged != null) SelectionChanged(multi.Count);
    }
    public bool CanSelectRange { get { return batchAnchor >= 0 && batchLast >= 0; } }
    public void SelectAll()
    {
        multi.Clear();
        for (int i = 0; i < rows.Count; i++) multi.Add(i);
        batchAnchor = rows.Count > 0 ? 0 : -1;
        batchLast = rows.Count > 0 ? rows.Count - 1 : -1;
        Invalidate();
        if (SelectionChanged != null) SelectionChanged(multi.Count);
    }
    public void SelectRangeToLast()
    {
        if (batchAnchor < 0 || batchLast < 0) return;
        int a = Math.Min(batchAnchor, batchLast);
        int b = Math.Max(batchAnchor, batchLast);
        multi.Clear();
        for (int i = a; i <= b && i < rows.Count; i++) multi.Add(i);
        Invalidate();
        if (SelectionChanged != null) SelectionChanged(multi.Count);
    }
    readonly HashSet<int> multi = new HashSet<int>();
    public event Action<int> EditRequested;
    public event Action<int> DeleteRequested;
    public event Action<int, int> ReorderRequested;
    public event Action<int> TimeEditRequested;
    public event Action<int> CopyRequested;
    public event Action<int, string> TextEdited;

    const int RowHeight = 48;
    const int RowGap = 6;

    List<StepRow> rows = new List<StepRow>();
    int current = -1;
    int hover = -1;
    int dragFrom = -1;
    int dragTo = -1;
    bool pressed;
    bool dragging;
    bool suppressNextClick;

    public void ClearHighlight() { current = -1; multi.Clear(); Invalidate(); }
    public void SuppressNextClick() { suppressNextClick = true; }
    int pressedY;
    int pressedIndex = -1;

    static readonly Color Card = Color.FromArgb(110, 255, 255, 255);
    static readonly Color CardHover = Color.FromArgb(170, 255, 255, 255);
    static readonly Color Line = Color.FromArgb(55, 255, 255, 255);
    static readonly Color Accent = GlassUI.Mint;
    static readonly Color Ink = Color.FromArgb(40, 44, 54);
    static readonly Color Muted = GlassUI.Muted;

    public TimelinePanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
    }

    public void SetRows(List<StepRow> list, int currentIndex)
    {
        if (list == null) list = new List<StepRow>();
        bool changed = rows.Count != list.Count;
        if (!changed)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (!ReferenceEquals(rows[i], list[i])) { changed = true; break; }
            }
        }
        bool currentChanged = current != currentIndex;
        rows = list;
        current = currentIndex;
        if (changed) ClampScroll();
        if (currentIndex >= 0) EnsureVisible(currentIndex);
        if (changed || currentChanged)
        {
            for (int i = 0; i < rows.Count; i++) rows[i].IsCurrent = i == currentIndex;
            Invalidate();
        }
    }

    int scrollOffset;
    bool scrollHot;
    int lastScrollPaint;
    bool scrollDrag;
    int scrollDragY;
    int scrollDragOffset;

    bool NeedScroll { get { return ContentHeight > ClientSize.Height; } }
    public int RowsBottomPx { get { return 2 + rows.Count * (RowHeight + RowGap) - scrollOffset - RowGap; } }
    Rectangle ScrollBarRect { get { return new Rectangle(Width - 4, 0, 4, Height); } }

    Rectangle ScrollThumbRect()
    {
        int w = scrollHot ? 10 : 4;
        int x = Width - w - (scrollHot ? 2 : 4);
        int trackH = Height;
        int thumbH = Math.Max(24, (int)Math.Round(trackH * (double)ClientSize.Height / Math.Max(1, ContentHeight)));
        int maxScroll = Math.Max(1, ContentHeight - ClientSize.Height);
        int y = (int)Math.Round((trackH - thumbH) * (double)scrollOffset / maxScroll);
        return new Rectangle(x, y, w, thumbH);
    }

    int ContentHeight { get { return rows.Count * (RowHeight + RowGap) + 4; } }

    void EnsureVisible(int index)
    {
        int top = index * (RowHeight + RowGap) + 2;
        int bottom = top + RowHeight;
        int old = scrollOffset;
        if (top < scrollOffset) scrollOffset = top;
        else if (bottom > scrollOffset + ClientSize.Height) scrollOffset = bottom - ClientSize.Height;
        ClampScroll();
        if (scrollOffset != old) Invalidate();
    }

    void ClampScroll()
    {
        int max = Math.Max(0, ContentHeight - ClientSize.Height);
        if (scrollOffset > max) scrollOffset = max;
        if (scrollOffset < 0) scrollOffset = 0;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Delete && BatchDeleteRequested != null)
        {
            var list = new List<int>();
            if (multi.Count > 0) { foreach (var i in multi) if (!list.Contains(i) && i >= 0 && i < rows.Count) list.Add(i); }
            else if (current >= 0) list.Add(current);
            if (list.Count > 0) { BatchDeleteRequested(list); multi.Clear(); SetBatchMode(false); }
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        int max = Math.Max(0, ContentHeight - ClientSize.Height);
        if (max <= 0) return;
        scrollOffset = Math.Max(0, Math.Min(max, scrollOffset - Math.Sign(e.Delta) * (RowHeight + RowGap)));
        Invalidate();
        base.OnMouseWheel(e);
    }

    int RowTop(int index)
    {
        return 2 + index * (RowHeight + RowGap) - scrollOffset;
    }

    int HitRow(int y)
    {
        int local = y + scrollOffset - 2;
        if (local < 0) return -1;
        int idx = local / (RowHeight + RowGap);
        int inside = local % (RowHeight + RowGap);
        if (idx < 0 || idx >= rows.Count || inside > RowHeight) return -1;
        return idx;
    }

    Rectangle RowRect(int index)
    {
        int w = Math.Max(10, ClientSize.Width - (rows.Count > 0 ? 12 : 2));
        return new Rectangle(0, RowTop(index), w, RowHeight);
    }

    Rectangle CopyRect(int index)
    {
        var r = RowRect(index);
        return new Rectangle(r.Right - 88, r.Top + (r.Height - 22) / 2, 22, 22);
    }

    Rectangle EditRect(int index)
    {
        var r = RowRect(index);
        return new Rectangle(r.Right - 62, r.Top + (r.Height - 22) / 2, 22, 22);
    }

    Rectangle DeleteRect(int index)
    {
        var r = RowRect(index);
        return new Rectangle(r.Right - 36, r.Top + (r.Height - 22) / 2, 22, 22);
    }

    Rectangle BatchRangeRect(int index)
    {
        var r = RowRect(index);
        return new Rectangle(r.Right - 168, r.Top + (r.Height - 22) / 2, 74, 22);
    }

    int LastVisibleRow()
    {
        int last = -1;
        for (int i = 0; i < rows.Count; i++)
        {
            var r = RowRect(i);
            if (r.Bottom <= 0 || r.Top >= ClientSize.Height) continue;
            last = i;
        }
        return last;
    }

    void DrawPenIcon(Graphics g, Rectangle r, Color c)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        // 笔身：从左下到右上的倾斜矩形
        var pts = new PointF[] {
            new PointF(r.X + 3, r.Bottom - 3),
            new PointF(r.X + 6, r.Bottom - 6),
            new PointF(r.Right - 4, r.Top + 4),
            new PointF(r.Right - 2, r.Top + 2),
            new PointF(r.Right - 4, r.Top + 1),
            new PointF(r.X + 4, r.Bottom - 2),
        };
        using (var b = new SolidBrush(c))
            g.FillPolygon(b, pts);
        // 笔尖小三角
        using (var b = new SolidBrush(c))
            g.FillPolygon(b, new PointF[] {
                new PointF(r.X + 2, r.Bottom - 2),
                new PointF(r.X + 5, r.Bottom - 5),
                new PointF(r.X + 1, r.Bottom - 5),
            });
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        for (int i = 0; i < rows.Count; i++)
        {
            var r = RowRect(i);
            if (r.Bottom < 0 || r.Top > ClientSize.Height) continue;
            bool isCurrent = i == current;
            bool isMulti = multi.Contains(i);
            bool isHover = i == hover && !dragging;
            bool isSel = isCurrent || isMulti;
            if (isSel)
            {
                var selRect = new Rectangle(r.X + 2, r.Y + 2, Math.Max(40, r.Right - 88 - (r.X + 2)), r.Height - 4);
                using (var path = Rounded(selRect, 16))
                using (var b = new SolidBrush(Color.FromArgb(253, 232, 240)))
                    e.Graphics.FillPath(b, path);
                using (var b = new SolidBrush(Color.FromArgb(232, 127, 174)))
                    e.Graphics.FillRectangle(b, new Rectangle(selRect.X + 1, selRect.Y + 10, 3, selRect.Height - 20));
            }
            else
            {
                Color back = isHover ? CardHover : Card;
                using (var path = Rounded(r, 16))
                using (var b = new SolidBrush(back))
                    e.Graphics.FillPath(b, path);
                using (var pen = new Pen(Line, 1.1f))
                using (var path2 = Rounded(r, 16))
                    e.Graphics.DrawPath(pen, path2);
            }

            // 序号：粉色圆角底 + 白色数字（居中）
            var badge = new Rectangle(r.X + 8, r.Y + (RowHeight - 22) / 2, 22, 22);
            using (var b = new SolidBrush(Color.FromArgb(242, 168, 204)))
            using (var path = Rounded(badge, 8))
                e.Graphics.FillPath(b, path);
            var numRect = new Rectangle(badge.X, badge.Y + 1, badge.Width, badge.Height);
            TextRenderer.DrawText(e.Graphics, (i + 1).ToString("00"), new Font("Microsoft YaHei", 9f, FontStyle.Bold),
                numRect, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            int textLeft = r.X + 36;
            int textRight = r.Right - 88;
            var titleRect = new Rectangle(textLeft, r.Y + 6, Math.Max(20, textRight - textLeft), 20);
            TextRenderer.DrawText(e.Graphics, rows[i].Text, new Font("Microsoft YaHei", 11f), titleRect,
                GlassUI.Ink,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            var subRect = new Rectangle(textLeft, r.Y + 27, Math.Max(20, textRight - textLeft), 16);
            TextRenderer.DrawText(e.Graphics, "出现：" + (rows[i].At / 1000.0).ToString("0.0") + "s  ·  显示：" + (rows[i].Duration / 1000.0).ToString("0.0") + "s  ·  间隔：" + (rows[i].Gap / 1000.0).ToString("0.0") + "s",
                new Font("Microsoft YaHei", 9f), subRect, GlassUI.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            // 复制 / 编辑 / 删除图标
            float alpha = hover == i ? 1f : 0.5f;
            IconBank.Draw(e.Graphics, "copy", CopyRect(i), alpha);
            IconBank.Draw(e.Graphics, "edit", EditRect(i), alpha);
            IconBank.Draw(e.Graphics, "delete", DeleteRect(i), alpha);

            // 只在当前显示的最后一个喵步上提供“选择到这里”
            if (BatchMode && batchAnchor >= 0 && i == LastVisibleRow() && i != batchAnchor)
            {
                var rr = BatchRangeRect(i);
                using (var rp = Rounded(rr, 11))
                {
                    using (var b = new SolidBrush(Color.FromArgb(250, 225, 237))) e.Graphics.FillPath(b, rp);
                    using (var pen = new Pen(Color.FromArgb(232, 127, 174), 1f)) e.Graphics.DrawPath(pen, rp);
                }
                using (var f = new Font("Microsoft YaHei", 8.5f, FontStyle.Bold))
                    TextRenderer.DrawText(e.Graphics, "选择到这里", f, rr, Color.FromArgb(180, 80, 125),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        // 滚动条
        if (NeedScroll)
        {
            int sw = scrollHot ? 10 : 4;
            int sx = Width - sw - (scrollHot ? 2 : 4);
            using (var b = new SolidBrush(Color.FromArgb(50, 90, 100, 112)))
            using (var tp = GlassUI.Round(new RectangleF(sx, 0, sw, Height), sw / 2f))
                e.Graphics.FillPath(b, tp);
            using (var b = new SolidBrush(Color.FromArgb(scrollHot ? 150 : 110, 90, 100, 112)))
            using (var tp = GlassUI.Round(new RectangleF(ScrollThumbRect().X, ScrollThumbRect().Y, ScrollThumbRect().Width, ScrollThumbRect().Height), sw / 2f))
                e.Graphics.FillPath(b, tp);
        }

        // 拖动插入线
        if (dragging && dragTo >= 0)
        {
            int y = 2 + dragTo * (RowHeight + RowGap) - 3 - scrollOffset;
            using (var pen = new Pen(Accent, 2f))
                e.Graphics.DrawLine(pen, 0, y, ClientSize.Width, y);
        }
    }

    void DrawGlyph(Graphics g, Rectangle r, string glyph, bool hot)
    {
        using (var f = new Font("Segoe UI", 10f))
        {
            var color = hot ? Color.FromArgb(40, 44, 52) : Color.FromArgb(140, 148, 160);
            TextRenderer.DrawText(g, glyph, f, r, color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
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

    readonly ToolTip rowTip = new ToolTip();
    string lastRowTipText;

    void UpdateRowTip(int idx, Point p)
    {
        string t = "";
        if (idx >= 0)
        {
            var r = RowRect(idx);
            if (CopyRect(idx).Contains(p)) t = "复制这一步";
            else if (EditRect(idx).Contains(p)) t = "编辑这一步的文字";
            else if (DeleteRect(idx).Contains(p)) t = "删除这一步";
            else t = "单击预览 · 双击编辑";
        }
        if (t != lastRowTipText) { lastRowTipText = t; rowTip.SetToolTip(this, t); }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        bool hot = NeedScroll && e.X >= Width - 14;
        if (hot != scrollHot) { scrollHot = hot; Invalidate(); }
        if (scrollDrag)
        {
            int trackH = Height - 4;
            int thumbH = Math.Max(24, (int)Math.Round(trackH * (double)ClientSize.Height / Math.Max(1, ContentHeight)));
            int maxScroll = Math.Max(0, ContentHeight - ClientSize.Height);
            int range = Math.Max(1, trackH - thumbH);
            int offset = scrollDragOffset + (int)Math.Round((e.Y - scrollDragY) * (double)maxScroll / range);
            scrollOffset = Math.Max(0, Math.Min(maxScroll, offset));
            if (Environment.TickCount - lastScrollPaint > 15) { lastScrollPaint = Environment.TickCount; Invalidate(); }
            return;
        }
        int idx = HitRow(e.Y);
        if (idx != hover) { hover = idx; Invalidate(); }
        UpdateRowTip(idx, e.Location);
        if (pressed && pressedIndex >= 0)
        {
            if (!dragging && Math.Abs(e.Y - pressedY) > 6) dragging = true;
            if (dragging)
            {
                int target = HitRow(e.Y);
                if (target < 0) target = e.Y < 0 ? 0 : rows.Count - 1;
                if (target != dragTo) { dragTo = target; Invalidate(); }
            }
        }
        base.OnMouseMove(e);
    }

    public void CommitInlineEdit() { CommitInline(false); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (suppressNextClick) { suppressNextClick = false; base.OnMouseDown(e); return; }

        // 已选中某行后：下一次点击只负责取消选中/高亮/预览，并消费这次点击
        if (!BatchMode && HasSelection && e.Button == MouseButtons.Left)
        {
            current = -1;
            multi.Clear();
            canceledAt = Environment.TickCount;
            // 清掉按下/拖动状态，防止紧接着的 MouseUp 再次触发 StepClicked
            pressed = false;
            pressedIndex = -1;
            dragging = false;
            dragFrom = -1;
            dragTo = -1;
            Invalidate();
            if (SelectionDismissed != null) SelectionDismissed();
            return;
        }
        if (e.Button == MouseButtons.Right)
        {
            int ri = HitRow(e.Y);
            if (ri >= 0)
            {
                if (!multi.Contains(ri)) { multi.Clear(); multi.Add(ri); }
                Invalidate();
                var list = new List<int>(); foreach (var mi in multi) list.Add(mi); list.Sort();
                var menu = new ContextMenuStrip();
                menu.Items.Add("删除选中的 " + list.Count + " 个喵步", null, (s2, a2) => { if (BatchDeleteRequested != null) BatchDeleteRequested(list); multi.Clear(); SetBatchMode(false); });
                menu.Items.Add("取消多选", null, (s2, a2) => { multi.Clear(); Invalidate(); });
                menu.Show(this, e.Location);
            }
            return;
        }
        if (NeedScroll && e.X >= Width - 12)
        {
            scrollDrag = true;
            scrollDragY = e.Y;
            scrollDragOffset = scrollOffset;
            Capture = true;
            return;
        }
        Focus();
        int idx = HitRow(e.Y);
        if (idx >= 0 && idx < rows.Count)
        {
            if (BatchMode && batchAnchor >= 0 && idx == LastVisibleRow() && idx != batchAnchor && BatchRangeRect(idx).Contains(e.Location))
            {
                batchLast = idx;
                SelectRangeToLast();
                return;
            }
            if (BatchMode && (CopyRect(idx).Contains(e.Location) || EditRect(idx).Contains(e.Location) || DeleteRect(idx).Contains(e.Location)))
                SetBatchMode(false);
            if (CopyRect(idx).Contains(e.Location)) { if (CopyRequested != null) CopyRequested(idx); return; }
            if (EditRect(idx).Contains(e.Location)) { if (EditRequested != null) EditRequested(idx); return; }
            if (DeleteRect(idx).Contains(e.Location)) { if (DeleteRequested != null) DeleteRequested(idx); return; }
            if (BatchMode || (ModifierKeys & Keys.Control) == Keys.Control)
            {
                batchLast = idx;
                if (batchAnchor < 0) batchAnchor = idx;
                if (multi.Contains(idx)) multi.Remove(idx); else multi.Add(idx);
                if (multi.Count == 0) batchAnchor = -1;
                Focus(); Invalidate();
                if (SelectionChanged != null) SelectionChanged(multi.Count);
                return;
            }
            multi.Clear();
            pressed = true;
            pressedY = e.Y;
            pressedIndex = idx;
            dragFrom = idx;
            dragTo = idx;
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (pressed && pressedIndex >= 0)
        {
            if (dragging)
            {
                if (dragTo >= 0 && dragTo != dragFrom)
                {
                    if (multi.Count > 1 && multi.Contains(dragFrom) && BatchMoveRequested != null)
                    {
                        var list = new List<int>(multi); list.Sort();
                        BatchMoveRequested(list, dragTo);
                        multi.Clear();
                    }
                    else if (ReorderRequested != null) ReorderRequested(dragFrom, dragTo);
                }
            }
            else if (StepClicked != null) StepClicked(pressedIndex);
        }
        if (scrollDrag) { scrollDrag = false; Capture = false; }
        pressed = false;
        dragging = false;
        dragFrom = -1;
        dragTo = -1;
        pressedIndex = -1;
        Invalidate();
        base.OnMouseUp(e);
    }

    TextBox inline;
    int editingIndex = -1;
    bool closingInline;

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        if (suppressNextClick) { suppressNextClick = false; base.OnMouseDoubleClick(e); return; }

        // 双击不参与“单击自动退出”规则：保留原有的双击编辑文字/改时长功能
        int idx = HitRow(e.Y);
        if (idx < 0 || idx >= rows.Count) { base.OnMouseDoubleClick(e); return; }
        var r = RowRect(idx);
        if (e.Y <= r.Top + 24) StartTextEdit(idx);
        else if (TimeEditRequested != null) TimeEditRequested(idx);
        base.OnMouseDoubleClick(e);
    }

    public bool IsEditingText { get { return inline != null; } }

    public bool IsEditBox(IntPtr hwnd)
    {
        try { return inline != null && (inline.Handle == hwnd || inline.Contains(Control.FromHandle(hwnd))); } catch { return false; }
    }

    public void CommitTextEdit() { CommitInline(true); }

    public void BeginTextEdit(int idx)
    {
        if (idx < 0 || idx >= rows.Count) return;
        EnsureVisible(idx);
        StartTextEdit(idx);
    }

    void StartTextEdit(int idx)
    {
        CommitInline(false);
        var r = RowRect(idx);
        inline = new TextBox();
        inline.SetBounds(r.X + 36, r.Top + 3, Math.Max(80, r.Width - 36 - 104), 26);
        inline.Text = rows[idx].Text;
        inline.Font = new Font("Microsoft YaHei", 9.5f);
        inline.BackColor = Color.FromArgb(30, 42, 58);
        inline.ForeColor = Color.White;
        inline.BorderStyle = BorderStyle.FixedSingle;
        editingIndex = idx;
        Controls.Add(inline);
        inline.BringToFront();
        inline.Focus();
        inline.SelectAll();
        inline.KeyDown += delegate (object s2, KeyEventArgs e2)
        {
            if (e2.KeyCode == Keys.Enter) { e2.SuppressKeyPress = true; CommitInline(true); }
            else if (e2.KeyCode == Keys.Escape) { e2.SuppressKeyPress = true; CommitInline(false); }
        };
        inline.LostFocus += delegate { if (!closingInline) CommitInline(true); };
    }

    void CommitInline(bool save)
    {
        if (inline == null) return;
        closingInline = true;
        string text = inline.Text.Trim();
        int idx = editingIndex;
        var box = inline;
        inline = null;
        editingIndex = -1;
        Controls.Remove(box);
        box.Dispose();
        closingInline = false;
        if (save && idx >= 0 && text.Length > 0 && TextEdited != null) TextEdited(idx, text);
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hover = -1; scrollHot = false;
        Invalidate();
        base.OnMouseLeave(e);
    }
}









































