using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// 喵数面板：标题点击编辑，参数点编辑图标展开编辑框；支持批量选择
public class DataPanel : Control
{
    public event Action<int> CopyRequested;
    public event Action<int> DeleteRequested;
    public event Action<int> SelectionChanged;

    public class DataRow
    {
        public string Title = "";
        public string Param = "";
    }

    List<DataRow> rows = new List<DataRow>();
    int scrollY, maxScroll;
    bool scrollHot, scrollDragging;
    int dragStartY, dragStartScroll;
    bool rowPressed, rowDragging, suppressClick;
    int rowDragFrom = -1, rowDragTo = -1, rowDragStartY;

    int RowAtY(int y)
    {
        if (y < 0 || y >= ViewportH) return -1;
        for (int i = 0; i < rows.Count; i++)
        {
            int ry = i * RowH - scrollY;
            if (y >= ry && y < ry + RowH) return i;
        }
        return -1;
    }

    void MoveRow(int from, int to)
    {
        if (from < 0 || from >= rows.Count) return;
        to = Math.Max(0, Math.Min(rows.Count - 1, to));
        if (from == to) return;
        Snapshot();
        var row = rows[from];
        rows.RemoveAt(from);
        if (to > from) to--;
        to = Math.Max(0, Math.Min(rows.Count, to));
        rows.Insert(to, row);
        active = -1;   // 排序后不自动选中被拖动的行
        userEdited = true;
        NotifyHistory();
        Invalidate();
        ShowToast("已调整喵数顺序");
    }

    int ViewportH { get { return Math.Min(Height, Math.Max(1, RowH) * 3); } }

    void UpdateScroll()
    {
        // 滚动位置按整行对齐；最多向前滚到只剩 3 行，
        // 避免滚到底时第一行从顶部被裁掉文字
        maxScroll = Math.Max(0, (Math.Max(0, rows.Count - 3)) * RowH);
        scrollY = (int)Math.Round((double)Math.Max(0, scrollY) / RowH) * RowH;
        if (scrollY > maxScroll) scrollY = maxScroll;
        if (scrollY < 0) scrollY = 0;
    }
    int hover = -1;
    int active = -1;
    bool userEdited;
    int RowH = 150;
    int sampleLen;
    static readonly Font paramFont = new Font("Consolas", 8.5f);

    int ParamRight { get { return Width - 42; } }
    int ParamWidth { get { return Math.Max(80, (Width - 42 - 10) - (14 + 32)); } }
    int WrapChars
    {
        get
        {
            int cw = Math.Max(4, TextRenderer.MeasureText("0000000000", paramFont).Width / 10);
            return Math.Max(12, ParamWidth / cw);
        }
    }

    void RecalcRowHeight()
    {
        // 恢复固定行高 150px；右侧三个 32px 图标纵向排列后仍不会压到下一行
        RowH = 150;
        UpdateScroll();
    }

    TextBox editBox;
    int editingIndex = -1;
    bool editingParam;
    string editOriginal;
    bool editDirtySnapshot;

    public bool BatchMode;
    readonly HashSet<int> multi = new HashSet<int>();
    public int SelectedCount { get { return multi.Count; } }
    public bool UserEdited { get { return userEdited; } }
    public bool IsEditingText { get { return editBox != null; } }
    public bool IsEditBox(IntPtr hwnd) { try { return editBox != null && (editBox.Handle == hwnd); } catch { return false; } }
    public void CommitEditPublic() { CommitEdit(); }
    public int ActiveIndex { get { return active; } }

    static string RowKey(DataRow r)
    {
        return (r == null ? "" : (r.Title ?? "") + "\u0001" + (r.Param ?? ""));
    }

    bool IsCopiedRow(int i)
    {
        return i >= 0 && i < rows.Count && CopiedMarks.Contains(RowKey(rows[i]));
    }

    public void ClearCopiedMarks()
    {
        Invalidate();
    }

    public void CopyRow(int index)
    {
        if (index < 0 || index >= rows.Count) { ShowToast("请先选择一条喵数参数"); return; }
        string key = RowKey(rows[index]);
        if (CopiedMarks.Contains(key))
        {
            if (MessageBox.Show("已复制过，继续复制？", "跟喵走", MessageBoxButtons.OKCancel,
                    MessageBoxIcon.Question) != DialogResult.OK)
            {
                ShowToast("已取消复制");
                return;
            }
        }
        try
        {
            Clipboard.SetText(rows[index].Param ?? "");
        }
        catch
        {
            ShowToast("复制失败，请重试");
            return;
        }
        clipRow = new DataRow { Title = rows[index].Title, Param = rows[index].Param };
        active = index;
        CopiedMarks.Add(key);
        Invalidate();
        ShowToast("已复制喵数参数");
    }
    DataRow clipRow;
    List<DataRow> initialRows;
    string dataContextKey = "";
    class ContextHistory
    {
        public List<string> Undo = new List<string>();
        public List<string> Redo = new List<string>();
    }
    readonly Dictionary<string, ContextHistory> contextHistories =
        new Dictionary<string, ContextHistory>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, HashSet<string>> copiedMarksByContext =
        new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

    public void SetDataContextKey(string key)
    {
        string k = key ?? "";
        if (string.Equals(k, dataContextKey, StringComparison.OrdinalIgnoreCase)) return;

        // 按卡片分别保存撤销/重做栈：切换足迹后再切回来，历史仍在
        if (!string.IsNullOrEmpty(dataContextKey))
        {
            var old = new ContextHistory();
            foreach (var s in undoStack) old.Undo.Add(s);
            foreach (var s in redoStack) old.Redo.Add(s);
            contextHistories[dataContextKey] = old;
        }
        dataContextKey = k;
        undoStack.Clear();
        redoStack.Clear();
        ContextHistory history;
        if (contextHistories.TryGetValue(k, out history))
        {
            for (int i = history.Undo.Count - 1; i >= 0; i--) undoStack.Push(history.Undo[i]);
            for (int i = history.Redo.Count - 1; i >= 0; i--) redoStack.Push(history.Redo[i]);
        }
        Invalidate();
    }

    HashSet<string> CopiedMarks
    {
        get
        {
            HashSet<string> set;
            if (!copiedMarksByContext.TryGetValue(dataContextKey, out set))
            {
                set = new HashSet<string>();
                copiedMarksByContext[dataContextKey] = set;
            }
            return set;
        }
    }
    public void CopySelected()
    {
        if (active < 0 || active >= rows.Count) { ShowToast("请先选择一条喵数参数"); return; }
        CopyRow(active);
    }
    public void CutSelected()
    {
        if (active < 0 || active >= rows.Count) { ShowToast("请先选择一条喵数参数"); return; }
        Snapshot();
        clipRow = new DataRow { Title = rows[active].Title, Param = rows[active].Param };
        rows.RemoveAt(active); userEdited = true;
        if (active >= rows.Count) active = rows.Count - 1;
        NotifyHistory(); Invalidate(); ShowToast("已剪切喵数参数");
    }
    public void PasteRow()
    {
        if (clipRow == null) { ShowToast("没有可粘贴的喵数参数"); return; }
        Snapshot();
        int idx = active >= 0 && active < rows.Count ? active + 1 : rows.Count;
        rows.Insert(idx, new DataRow { Title = clipRow.Title, Param = clipRow.Param });
        active = idx; userEdited = true; NotifyHistory(); Invalidate(); ShowToast("已粘贴喵数参数");
    }
    public void SetActive(int idx) { active = idx; Invalidate(); }
    public void ExitBatch() { BatchMode = false; multi.Clear(); Invalidate(); }

    // 简单撤销/重做栈
    public event Action HistoryChanged;
    public event Action DataChanged;
    public bool CanUndo { get { return undoStack.Count > 0; } }
    public bool CanRedo { get { return redoStack.Count > 0; } }
    void NotifyHistory() { if (HistoryChanged != null) HistoryChanged(); }
    public void ResetHistory()
    {
        undoStack.Clear(); redoStack.Clear();
        if (!string.IsNullOrEmpty(dataContextKey)) contextHistories.Remove(dataContextKey);
        NotifyHistory();
    }
    public void ResetForNewContext()
    {
        // 只清空当前显示的数据；撤销/重做历史仍按上下文保留
        rows.Clear(); userEdited = false; active = -1; scrollY = 0;
        NotifyHistory(); Invalidate();
    }
    readonly Stack<string> undoStack = new Stack<string>();
    readonly Stack<string> redoStack = new Stack<string>();
    static readonly System.Web.Script.Serialization.JavaScriptSerializer ser = new System.Web.Script.Serialization.JavaScriptSerializer();
    void Snapshot()
    {
        try
        {
            var json = ser.Serialize(rows);
            undoStack.Push(json);
            if (undoStack.Count > 50) { var arr = undoStack.ToArray(); Array.Reverse(arr); undoStack.Clear(); for (int i = 0; i < 50; i++) undoStack.Push(arr[i]); }
            redoStack.Clear();
        }
        catch { }
        NotifyHistory();
    }
    void Restore(string json)
    {
        try
        {
            rows = ser.Deserialize<List<DataRow>>(json);
            Invalidate();
        }
        catch { }
    }
    public void Undo() { if (undoStack.Count == 0) { ShowToast("没有可撤销的喵数操作"); return; } redoStack.Push(ser.Serialize(rows)); Restore(undoStack.Pop()); NotifyHistory(); ShowToast("已撤销喵数修改"); }
    public void Redo() { if (redoStack.Count == 0) { ShowToast("没有可重做的喵数操作"); return; } undoStack.Push(ser.Serialize(rows)); Restore(redoStack.Pop()); NotifyHistory(); ShowToast("已重做喵数修改"); }
    public void Reset() { RestoreInitial(); }
    public void RestoreInitial()
    {
        if (initialRows == null) { ShowToast("没有可恢复的初始喵数"); return; }
        Snapshot();
        rows = CloneRows(initialRows);
        userEdited = true;
        active = -1;
        NotifyHistory();
        Invalidate();
        ShowToast("已恢复初始喵数");
    }
    public void Clear()
    {
        Snapshot();
        rows.Clear();
        userEdited = true;
        active = -1;
        NotifyHistory();
        Invalidate();
        ShowToast("已清空喵数参数");
    }
    public void Save() { CommitEdit(); Invalidate(); }   // 保存本身不应产生新的可撤销步骤
    static List<DataRow> CloneRows(List<DataRow> source)
    {
        var copy = new List<DataRow>();
        if (source == null) return copy;
        foreach (var r in source) copy.Add(new DataRow { Title = r.Title, Param = r.Param });
        return copy;
    }
    public bool IsRowAt(Point p)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            int ry = i * RowH - scrollY;
            if (p.Y >= ry && p.Y < ry + RowH) return true;
        }
        return false;
    }

    Rectangle BatchRangeRect(int index)
    {
        int ry = index * RowH - scrollY;
        return new Rectangle(Width - 190, ry + RowH - 32, 90, 22);
    }

    int LastVisibleRow()
    {
        int last = -1;
        for (int i = 0; i < rows.Count; i++)
        {
            int ry = i * RowH - scrollY;
            if (ry + RowH <= 0 || ry >= ViewportH) continue;
            last = i;
        }
        return last;
    }
    public bool IsBatchKeepPoint(Point p) { return ClientRectangle.Contains(p) || true; }

    public DataPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Color.White;
        InitRowTip();
        dataToast = new ToastStack();
        dataToast.SetBounds(8, Height - 100, Width - 16, 92);
        Controls.Add(dataToast);
    }

    ToastStack dataToast;

    public void ShowToast(string text)
    {
        if (dataToast == null) return;
        dataToast.SetBounds(8, Height - 100, Width - 16, 92);
        dataToast.Push(text);
    }

    public void ClearToasts() { if (dataToast != null) dataToast.Clear(); }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        RecalcRowHeight();
        Invalidate();
    }

    public void SetBatchMode(bool on)
    {
        BatchMode = on;
        if (!on) { multi.Clear(); batchAnchor = -1; batchLast = -1; }
        Invalidate();
    }
    int batchAnchor = -1;
    int batchLast = -1;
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

    public void SetRows(List<DataRow> dataRows)
    {
        CommitEdit();
        rows = dataRows ?? new List<DataRow>();
        initialRows = CloneRows(rows);
        undoStack.Clear(); redoStack.Clear(); NotifyHistory();
        scrollY = 0;
        UpdateScroll();
        Invalidate();
    }

    public void SetSampleParams(int count, string sampleParam)
    {
        CommitEdit();
        rows = new List<DataRow>();
        for (int i = 0; i < count; i++)
            rows.Add(new DataRow { Title = "参数 " + (i + 1), Param = sampleParam });
        initialRows = CloneRows(rows);
        scrollY = 0;
        userEdited = false;
        active = -1;
        sampleLen = string.IsNullOrEmpty(sampleParam) ? 0 : sampleParam.Length;
        undoStack.Clear(); redoStack.Clear(); NotifyHistory();
        RecalcRowHeight();
        Invalidate();
    }

    public List<DataRow> ExportRows()
    {
        var list = new List<DataRow>();
        foreach (var r in rows) list.Add(new DataRow { Title = r.Title, Param = r.Param });
        return list;
    }

    public void LoadRows(List<DataRow> list)
    {
        CommitEdit();
        rows = new List<DataRow>();
        if (list != null) foreach (var r in list) rows.Add(new DataRow { Title = r.Title, Param = r.Param });
        initialRows = CloneRows(rows);
        userEdited = true;
        active = -1;
        scrollY = 0;
        sampleLen = 0;
        foreach (var r in rows) sampleLen = Math.Max(sampleLen, string.IsNullOrEmpty(r.Param) ? 0 : r.Param.Length);
        NotifyHistory();
        RecalcRowHeight();
        UpdateScroll();
        Invalidate();
    }

    public DataRow GetRow(int i) { return (i >= 0 && i < rows.Count) ? rows[i] : null; }
    public int Count { get { return rows.Count; } }
    public bool IsRowSelected(int i) { return multi.Contains(i); }
    public List<int> GetSelectedIndices() { return new List<int>(multi); }

    public void AddRow()
    {
        Snapshot();
        rows.Add(new DataRow { Title = "预设" + (rows.Count + 1), Param = "请点击右端的编辑图标，把预设参数填写到此处" });
        userEdited = true;
        NotifyHistory();   // 新增即通知自动保存
        int newIdx = rows.Count - 1;
        active = newIdx;
        // 保证新增行出现在视口内，且始终只显示 3 行
        // 新增行滚到视口内，但保持整行对齐
        scrollY = Math.Max(0, (newIdx - 2) * RowH);
        UpdateScroll();
        Invalidate();
        Focus();
        ShowToast("已新增一条喵数参数");
    }

    public void DeleteRow(int i)
    {
        if (i >= 0 && i < rows.Count) { Snapshot(); rows.RemoveAt(i); userEdited = true; if (active == i) active = -1; else if (active > i) active--; NotifyHistory(); Invalidate(); ShowToast("已删除一条喵数参数"); }
    }

    readonly ToolTip rowTip = new ToolTip();
    string lastRowTipText;

    void InitRowTip()
    {
        rowTip.ShowAlways = true;
        rowTip.AutoPopDelay = 3000;
        rowTip.InitialDelay = 300;
        rowTip.ReshowDelay = 100;
    }

    void UpdateRowTip(int idx, Point p)
    {
        string t = "";
        if (idx >= 0)
        {
            int ry = idx * RowH - scrollY;
            int relY = p.Y - ry;
            if (p.X >= Width - 48)
            {
                if (relY >= 84 && relY < 116) t = "复制这一行参数";
                else if (relY >= 44 && relY < 76) t = "删除这一行参数";
                else if (relY >= 4 && relY < 36) t = "编辑参数内容";
            }
            else if (p.X < Width - 60)
            {
                // 只有标题文字那一小段提示“点标题编辑”，其余文字区域提示用右侧编辑按钮
                t = (relY >= 8 && relY < 28) ? "点击标题文字编辑" : "点击右侧编辑按钮编辑";
            }
        }
        if (t != lastRowTipText) { lastRowTipText = t; rowTip.SetToolTip(this, t); }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (rowPressed)
        {
            if (!rowDragging && Math.Abs(e.Y - rowDragStartY) > 6) { rowDragging = true; Capture = true; }
            if (rowDragging)
            {
                if (e.Y < 40 && scrollY > 0) { scrollY = Math.Max(0, scrollY - RowH); UpdateScroll(); }
                else if (e.Y > ViewportH - 40 && scrollY < maxScroll) { scrollY = Math.Min(maxScroll, scrollY + RowH); UpdateScroll(); }
                int t = RowAtY(Math.Max(0, Math.Min(ViewportH - 1, e.Y)));
                if (t < 0) t = rows.Count - 1;
                if (t != rowDragTo) { rowDragTo = t; Invalidate(); }
                return;
            }
        }
        bool hot = maxScroll > 0 && e.X >= Width - 14;
        if (hot != scrollHot) { scrollHot = hot; Invalidate(); }
        if (scrollDragging)
        {
            int track = Math.Max(1, ViewportH);
            int delta = (int)Math.Round((e.Y - dragStartY) * (double)maxScroll / track);
            scrollY = Math.Max(0, Math.Min(maxScroll, dragStartScroll + delta));
            // 拖动结束后吸附到行边界
            scrollY = (int)Math.Round((double)scrollY / RowH) * RowH;
            Invalidate();
            return;
        }
        int ny = -1;
        if (e.Y < ViewportH)
        for (int i = 0; i < rows.Count; i++)
        {
            int ry = i * RowH - scrollY;
            if (e.Y >= ry && e.Y < ry + RowH && e.X >= 0 && e.X <= Width) { ny = i; break; }
        }
        if (ny != hover) { hover = ny; Invalidate(); }
        UpdateRowTip(ny, e.Location);
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { hover = -1; scrollHot = false; base.OnMouseLeave(e); Invalidate(); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (maxScroll > 0 && e.X >= Width - 14)
        {
            scrollDragging = true; dragStartY = e.Y; dragStartScroll = scrollY; Capture = true; return;
        }
        int hit = RowAtY(e.Y);
        if (hit >= 0 && e.X < Width - 60)
        {
            rowPressed = true; rowDragging = false;
            rowDragFrom = hit; rowDragTo = hit; rowDragStartY = e.Y;
        }
        // 点击任意位置退出编辑
        if (editBox != null && !editBox.Bounds.Contains(e.Location))
            CommitEdit();
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (rowDragging)
        {
            MoveRow(rowDragFrom, rowDragTo);
            rowDragging = false; rowPressed = false; rowDragFrom = -1; rowDragTo = -1;
            suppressClick = true;
            Capture = false;
            Invalidate();
            base.OnMouseUp(e);
            return;
        }
        rowPressed = false; rowDragFrom = -1; rowDragTo = -1;
        scrollDragging = false; Capture = false;
        base.OnMouseUp(e);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (suppressClick) { suppressClick = false; return; }
        if (e.Y >= ViewportH) { base.OnMouseClick(e); return; }
        for (int i = 0; i < rows.Count; i++)
        {
            int ry = i * RowH - scrollY;
            if (e.Y >= ry && e.Y < ry + RowH)
            {
                // 单击任意行：切换单行高亮
                if (!BatchMode) { active = i; Invalidate(); }
                // 批量模式下点击最后一个可见行的“选择到这里”
                if (BatchMode && batchAnchor >= 0 && i == LastVisibleRow() && i != batchAnchor && BatchRangeRect(i).Contains(e.Location))
                {
                    batchLast = i;
                    SelectRangeToLast();
                    return;
                }
                // 批量模式下：点击行切换选中
                if (BatchMode)
                {
                    batchLast = i;
                    if (batchAnchor < 0) batchAnchor = i;
                    if (multi.Contains(i)) multi.Remove(i); else multi.Add(i);
                    if (multi.Count == 0) batchAnchor = -1;
                    if (SelectionChanged != null) SelectionChanged(multi.Count);
                    Invalidate();
                    return;
                }
                // 右侧竖排大图标：按 Y 坐标判定
                if (e.X >= Width - 48)
                {
                    if (e.Y >= ry + 4 && e.Y < ry + 36) { if (editBox == null) BeginEdit(i, true); return; }
                    if (e.Y >= ry + 44 && e.Y < ry + 76) { if (DeleteRequested != null) DeleteRequested(i); return; }
                    if (e.Y >= ry + 84 && e.Y < ry + 116) { if (CopyRequested != null) CopyRequested(i); return; }
                }
                // 点击标题区域（小范围）— 编辑标题
                if (e.Y >= ry + 8 && e.Y < ry + 28 && e.X < Width - 60)
                {
                    BeginEdit(i, false);
                    return;
                }
                break;
            }
        }
        base.OnMouseClick(e);
    }

    void BeginEdit(int index, bool editParam)
    {
        CommitEdit();
        if (index < 0 || index >= rows.Count) return;
        editingIndex = index;
        editingParam = editParam;
        editDirtySnapshot = false;
        var ry = index * RowH - scrollY;
        editBox = new TextBox();
        editBox.BorderStyle = BorderStyle.FixedSingle;
        editBox.BackColor = Color.FromArgb(250, 250, 252);
        if (editParam)
        {
            editBox.Multiline = true;
            editBox.Font = new Font("Consolas", 9.5f);
            editBox.SetBounds(46, ry + 30, Width - 60, 112);
            editBox.Text = rows[index].Param;
        editOriginal = editBox.Text;
            editBox.ScrollBars = ScrollBars.Vertical;
        }
        else
        {
            editBox.Font = new Font("Microsoft YaHei", 10f, FontStyle.Bold);
            editBox.SetBounds(46, ry + 6, 200, 26);
            editBox.Text = rows[index].Title;
            editOriginal = editBox.Text;
        }
        editBox.SelectAll();
        editBox.TextChanged += (s, ev) =>
        {
            if (editingIndex < 0 || editingIndex >= rows.Count) return;
            if (!editDirtySnapshot) { editDirtySnapshot = true; Snapshot(); }
            if (editingParam) rows[editingIndex].Param = editBox.Text;
            else rows[editingIndex].Title = editBox.Text;
            userEdited = true;
            if (DataChanged != null) DataChanged();   // 输入即自动保存，避免未提交就切换导致丢失
        };
        editBox.LostFocus += (s, ev) => CommitEdit();
        editBox.KeyDown += (s, ev) => {
            if (ev.KeyCode == Keys.Escape) { CommitEdit(); }
            if (ev.KeyCode == Keys.Enter && editParam && ev.Control) { CommitEdit(); ev.SuppressKeyPress = true; }
            else if (ev.KeyCode == Keys.Enter && !editParam) { CommitEdit(); ev.SuppressKeyPress = true; }
        };
        Controls.Add(editBox);
        editBox.BringToFront();
        editBox.Focus();
    }

    void CommitEdit()
    {
        if (editBox != null)
        {
            var box = editBox;
            bool changed = box.Text != editOriginal;
            if (!editDirtySnapshot && changed) Snapshot();
            editBox = null;
            if (editingIndex >= 0 && editingIndex < rows.Count)
            {
                if (editingParam) rows[editingIndex].Param = box.Text;
                else rows[editingIndex].Title = box.Text;
            }
            Controls.Remove(box);
            box.Dispose();
            editingIndex = -1;
            // 只是打开编辑框、没有实际改动时，不提示“已修改”，也不产生新的自动保存
            if (changed)
            {
                userEdited = true;
                NotifyHistory();   // 编辑完成即通知自动保存
                ShowToast("已修改喵数参数");
            }
            Invalidate();
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        // 按行滚动（吸附）
        int dir = e.Delta > 0 ? -1 : 1;
        scrollY += dir * RowH;
        scrollY = Math.Max(0, Math.Min(maxScroll, scrollY));
        Invalidate();
        base.OnMouseWheel(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        if (rows.Count == 0)
        {
            using (var f = new Font("Microsoft YaHei", 9f))
                TextRenderer.DrawText(g, "还没有喵数\n点右下角圆形「＋」新建", f,
                    new Rectangle(0, 80, Width, 60), GlassUI.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        g.SetClip(new Rectangle(0, 0, Width, ViewportH));
        for (int i = 0; i < rows.Count; i++)
        {
            int ry = i * RowH - scrollY;
            if (ry + RowH < 0 || ry >= ViewportH) continue;
            var rowRect = new Rectangle(0, ry, Width, RowH);

            bool isMulti = multi.Contains(i);
            // 高亮区域右边界停在图标左侧，不覆盖三个竖排图标
            int hlRight = Width - 47 - 8;
            if (isMulti)
            {
                var selRect = new Rectangle(4, ry + 2, hlRight - 4, RowH - 4);
                using (var path = GlassUI.Round(selRect, 16))
                using (var b = new SolidBrush(Color.FromArgb(253, 232, 240)))
                    g.FillPath(b, path);
                using (var b = new SolidBrush(Color.FromArgb(232, 127, 174)))
                    g.FillRectangle(b, new Rectangle(selRect.X + 1, selRect.Y + 10, 3, selRect.Height - 20));
            }
            else if (i == active)
            {
                var actRect = new Rectangle(4, ry + 2, hlRight - 4, RowH - 4);
                using (var path = GlassUI.Round(actRect, 16))
                {
                    using (var b = new SolidBrush(Color.FromArgb(253, 232, 240))) g.FillPath(b, path);
                    using (var pen = new Pen(Color.FromArgb(242, 168, 204), 1.4f)) g.DrawPath(pen, path);
                }
            }
            else if (i == hover)
            {
                var hovRect = new Rectangle(4, ry + 2, hlRight - 4, RowH - 4);
                using (var path = GlassUI.Round(hovRect, 16))
                using (var b = new SolidBrush(Color.FromArgb(250, 244, 247)))
                    g.FillPath(b, path);
            }

            // 序号徽章（对齐标题顶部）
            float badgeX = 14;
            var badge = new RectangleF(badgeX, ry + 8, 22, 22);
            using (var b = new SolidBrush(Color.FromArgb(242, 168, 204)))
            using (var path = GlassUI.Round(badge, 8))
                g.FillPath(b, path);
            TextRenderer.DrawText(g, (i + 1).ToString("00"),
                new Font("Microsoft YaHei", 9f, FontStyle.Bold),
                new Rectangle((int)badge.X, (int)badge.Y + 1, (int)badge.Width, (int)badge.Height),
                Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            // 标题
            int textLeft = (int)badgeX + 32 - 12;
            bool copied = IsCopiedRow(i);
            int titleRight = copied ? Math.Max(textLeft + 40, ParamRight - 70) : ParamRight - 10;
            TextRenderer.DrawText(g, rows[i].Title,
                new Font("Microsoft YaHei", 10f, FontStyle.Bold),
                new Rectangle(textLeft, ry + 8, Math.Max(60, titleRight - textLeft), 18),
                GlassUI.Ink, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            if (copied)
            {
                var tag = new RectangleF(Width - 52 - 54, ry + 8, 54, 18);
                using (var path = GlassUI.Round(tag, 9))
                using (var b = new SolidBrush(Color.FromArgb(232, 127, 174)))
                    g.FillPath(b, path);
                using (var f = new Font("Microsoft YaHei", 8f, FontStyle.Bold))
                    TextRenderer.DrawText(g, "已复制", f,
                        new Rectangle((int)tag.X, (int)tag.Y + 1, (int)tag.Width, (int)tag.Height),
                        Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }

            // 参数（手动折行显示，复制/编辑用原始文本）
            string param = rows[i].Param;
            bool isPlaceholder = param == "请点击右端的编辑图标，把预设参数填写到此处";
            string display = param;
            int wrap = WrapChars;
            if (!isPlaceholder && param.Length > wrap)
            {
                var sb = new System.Text.StringBuilder();
                for (int k = 0; k < param.Length; k++)
                {
                    sb.Append(param[k]);
                    if ((k + 1) % wrap == 0 && k < param.Length - 1) sb.Append('\n');
                }
                display = sb.ToString();
            }
            var paramRect = new Rectangle((int)badgeX + 32 - 12, ry + 30, ParamWidth + 12, RowH - 36);
            TextRenderer.DrawText(g, display,
                paramFont,
                paramRect,
                isPlaceholder ? Color.FromArgb(180, 186, 196) : GlassUI.Muted,
                TextFormatFlags.Left | TextFormatFlags.NoPrefix);

            // 右侧竖排三个大图标：编辑、删除、复制（带淡色底，保证一直看得见）
            float iconX = Width - 47;
            for (int k = 0; k < 3; k++)
            {
                var chip = new RectangleF(iconX, ry + 4 + k * 40, 32, 32);
                using (var cp = GlassUI.Round(chip, 9))
                using (var cb = new SolidBrush(Color.FromArgb(i == hover ? 255 : 246, 238, 244, 250)))
                    g.FillPath(cb, cp);
                if (i == hover)
                {
                    using (var pen = new Pen(Color.FromArgb(242, 168, 204), 1f))
                    using (var cp = GlassUI.Round(chip, 9)) g.DrawPath(pen, cp);
                }
            }
            IconBank.Draw(g, "edit",
                new RectangleF(iconX, ry + 4, 32, 32), 1f);
            IconBank.Draw(g, "delete",
                new RectangleF(iconX, ry + 44, 32, 32), 0.95f);
            IconBank.Draw(g, "copy",
                new RectangleF(iconX, ry + 84, 32, 32), 0.9f);

            if (BatchMode && batchAnchor >= 0 && i == LastVisibleRow() && i != batchAnchor)
            {
                var rr = BatchRangeRect(i);
                using (var rp = GlassUI.Round(rr, 11))
                {
                    using (var b = new SolidBrush(Color.FromArgb(250, 225, 237))) g.FillPath(b, rp);
                    using (var pen = new Pen(Color.FromArgb(232, 127, 174), 1f)) g.DrawPath(pen, rp);
                }
                using (var f = new Font("Microsoft YaHei", 8.5f, FontStyle.Bold))
                    TextRenderer.DrawText(g, "选择到这里", f, rr, Color.FromArgb(180, 80, 125),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        if (rowDragging && rowDragTo >= 0)
        {
            int ty = rowDragTo * RowH - scrollY;
            ty = Math.Max(0, Math.Min(ViewportH - 3, ty));
            using (var b = new SolidBrush(Color.FromArgb(242, 168, 204)))
                g.FillRectangle(b, new Rectangle(2, ty, Width - 12, 3));
        }

        // 滚动条：悬停时加粗，便于拖动
        if (maxScroll > 0)
        {
            int trackH = ViewportH;
            int thumbH = Math.Max(30, trackH * ViewportH / (Math.Max(1, rows.Count) * RowH));
            int thumbY = (int)((float)scrollY / maxScroll * (trackH - thumbH));
            int w = scrollHot ? 10 : 5;
            int x = Width - w - (scrollHot ? 2 : 4);
            using (var b = new SolidBrush(Color.FromArgb(scrollHot ? 235 : 230, 234, 240)))
            using (var tp = GlassUI.Round(new RectangleF(x, 0, w, trackH), w / 2f))
                g.FillPath(b, tp);
            using (var b = new SolidBrush(scrollHot ? Color.FromArgb(150, 160, 174) : Color.FromArgb(200, 206, 216)))
            using (var tp = GlassUI.Round(new RectangleF(x, thumbY, w, thumbH), w / 2f))
                g.FillPath(b, tp);
        }
    }
}
























