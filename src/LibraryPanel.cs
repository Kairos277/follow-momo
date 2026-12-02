// 时间线库侧栏：卡片网格，支持封面（本地图片/截屏）
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

public class LibItem
{
    public string Name = "";
    public string Path = "";
    public string Cover = "";
    public string Info = "";
    public bool Pinned;
    public DateTime Timestamp;   // 修改时间
    public DateTime Created;     // 创建时间
}

public class LibraryPanel : Control
{
    public event Action<string> OpenRequested;
    public event Action DeselectedRequested;   // 取消选中（点击空白或同一张卡片）
    public event Action<string> ExportRequested;
    public event Action ImportRequested;
    public event Action<string> PinRequested;
    public event Action<string> CopyRequested;
    public event Action<List<string>> BatchDeleteRequested;
    public event Action<string, string> RenameTextRequested;
    TextBox nameEditor;
    ContextMenuStrip nameMenu;
    bool nameAdjusting;
    string editingName;
    readonly HashSet<int> multi = new HashSet<int>();
    public event Action NewRequested;
    public event Action<string> DeleteRequested;
    public event Action<string> SetCoverFileRequested;
    public event Action<string> SetCoverScreenRequested;
    public event Action<string> ResetCoverRequested;
    public event Action CloseRequested;

    List<LibItem> items = new List<LibItem>();
    List<LibItem> rawItems = new List<LibItem>();
    public enum SortMode { NameAsc, NameDesc, ModifiedNewest, ModifiedOldest }
    SortMode sort = SortMode.ModifiedNewest;
    public SortMode CurrentSort { get { return sort; } }
    public event Action<SortMode> SortModeChanged;

    public void SetSortMode(SortMode mode)
    {
        string keepName = selected >= 0 && selected < items.Count ? items[selected].Name : null;
        sort = mode;
        ApplySort();
        if (keepName != null)
        {
            selected = -1;
            for (int i = 0; i < items.Count; i++) if (string.Equals(items[i].Name, keepName, StringComparison.OrdinalIgnoreCase)) { selected = i; break; }
        }
        CalcCardHeight();
        ClampScroll();
        Invalidate();
    }

    void ApplySort()
    {
        var list = new List<LibItem>(rawItems);
        Comparison<LibItem> cmp = null;
        switch (sort)
        {
            case SortMode.NameAsc: cmp = (a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); break;
            case SortMode.NameDesc: cmp = (a, b) => string.Compare(b.Name, a.Name, StringComparison.OrdinalIgnoreCase); break;
            case SortMode.ModifiedNewest: cmp = (a, b) => b.Timestamp.CompareTo(a.Timestamp); break;
            case SortMode.ModifiedOldest: cmp = (a, b) => a.Timestamp.CompareTo(b.Timestamp); break;
        }
        list.Sort((a, b) =>
        {
            int pa = a.Pinned ? 0 : 1, pb = b.Pinned ? 0 : 1;
            int c = pa.CompareTo(pb);
            return c != 0 ? c : cmp(a, b);
        });
        items = list;
    }
    readonly List<int> cardHeights = new List<int>();
    int GetCardHeight(int i)
    {
        if (i >= 0 && i < cardHeights.Count) return cardHeights[i];
        return 150;
    }
    int RowTop(int row)
    {
        int y = GridTop;
        for (int r = 0; r < row; r++)
        {
            int maxH = 0;
            for (int c = 0; c < columns; c++)
            {
                int idx = r * columns + c;
                if (idx < items.Count) maxH = Math.Max(maxH, GetCardHeight(idx));
            }
            y += maxH + Gap;
        }
        return y;
    }
    int RowHeight(int row)
    {
        int maxH = 0;
        for (int c = 0; c < columns; c++)
        {
            int idx = row * columns + c;
            if (idx < items.Count) maxH = Math.Max(maxH, GetCardHeight(idx));
        }
        return maxH;
    }
    int TotalContentHeight()
    {
        int rows = (items.Count + columns - 1) / columns;
        int h = 0;
        for (int r = 0; r < rows; r++) h += RowHeight(r) + Gap;
        return h - Gap;
    }
    readonly Dictionary<string, Image> cache = new Dictionary<string, Image>();
    readonly Dictionary<string, Bitmap> thumbs = new Dictionary<string, Bitmap>();
    readonly ToolTip tips = new ToolTip();
    readonly ToolTip hoverTip = new ToolTip();
    string lastHoverTip;
    ToastStack libToast;
    int selected = -1;
    int hover = -1;
    int scrollRow;
    bool libScrollHot, libScrollDragging;
    int libDragY, libDragStartRow;
    int libDragPx, lastLibDragPaint;
    int RenderScrollPx { get { return ScrollPx + (libScrollDragging ? libDragPx : 0); } }
    int ScrollMaxRow { get { return Math.Max(0, RowCountForItems() - VisibleRows); } }
    int ScrollTrackH { get { return Math.Max(1, GridBottom - GridTop); } }

    int ScrollPx
    {
        get
        {
            int y = 0;
            for (int r = 0; r < scrollRow && r < RowCountForItems(); r++) y += RowHeight(r) + Gap;
            return y;
        }
    }
    int columns = 2;
    const int Gap = 8;
    const int GridTop = 60;       // 滚动区顶部（标题在 y=8，不重叠）
    // 有任意两行标题卡片时显示 3 行=6 张；全部单行标题时显示 4 行=8 张
    const int VisibleRows = 3;
    const int ViewportCardH = 140;
    int RowCountForItems() { return (items.Count + columns - 1) / columns; }

    // 卡片宽度：正好容纳一行 8 个汉字
    int CardWidthCalc()
    {
        using (var f = new Font("Microsoft YaHei", 11f, FontStyle.Bold))
        {
            int w = TextRenderer.MeasureText(new string('喵', 8), f, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPrefix).Width;
            return w + 16;
        }
    }

    int GridLeftCalc(int cw)
    {
        int total = columns * cw + (columns - 1) * Gap;
        return Math.Max(0, (Width - total) / 2);
    }


    int GridBottom { get { return GridTop + VisibleRows * ViewportCardH + (VisibleRows - 1) * Gap; } }

    // 当前滚动位置下，实际要裁剪到的底部（保证正好显示完整的 VisibleRows 行）
    int ViewBottom
    {
        get
        {
            int rows = Math.Min(VisibleRows, Math.Max(0, RowCountForItems() - scrollRow));
            if (rows <= 0) return GridTop;
            int y = GridTop;
            for (int r = scrollRow; r < scrollRow + rows; r++) y += RowHeight(r) + Gap;
            y -= Gap;
            return Math.Min(GridBottom, y);
        }
    }

    public event Action<int> PreferredHeightChanged;

    // 固定展示 3 行 = 6 张卡片
    public int PreferredHeight { get { return 550; } }
    Rectangle btnNew, btnClose, btnBatch, btnImport, btnBatchDelete;
    Rectangle btnLibUndo, btnLibRedo;
    bool libCanUndo, libCanRedo;
    public event Action LibraryUndoRequested;
    public event Action LibraryRedoRequested;
    public void SetLibraryHistoryState(bool canUndo, bool canRedo) { libCanUndo = canUndo; libCanRedo = canRedo; Invalidate(); }
    bool batchMode;
    public bool BatchMode { get { return batchMode; } }
    public void ExitBatch() { batchMode = false; multi.Clear(); Invalidate(); }
    public void ClearSelection() { if (selected >= 0) { selected = -1; Invalidate(); if (DeselectedRequested != null) DeselectedRequested(); } }
    public void RenameItemInPlace(string oldName, string newName)
    {
        for (int i = 0; i < items.Count; i++)
        {
            if (!string.Equals(items[i].Name, oldName, StringComparison.OrdinalIgnoreCase)) continue;
            items[i].Name = newName;
            try
            {
                string dir = Path.GetDirectoryName(items[i].Cover);
                if (!string.IsNullOrEmpty(dir)) items[i].Cover = Path.Combine(dir, newName + ".png");
            }
            catch { }
            CalcCardHeight();
            if (PreferredHeightChanged != null) PreferredHeightChanged(PreferredHeight);
            Invalidate(); return;
        }
    }
    public bool IsEditingName { get { return nameEditor != null && !nameEditor.IsDisposed; } }
    public bool IsNameBox(IntPtr h) { try { return nameEditor != null && !nameEditor.IsDisposed && nameEditor.Handle == h; } catch { return false; } }
    public void CommitNameEditPublic() { CommitNameEdit(); }
    public bool IsCardAt(Point p) { return HitCard(p) >= 0; }
    static double TitleWeight(char c)
    {
        if (c >= 0x2E80 && c <= 0x9FFF) return 1.0;
        if (c >= 0xFF00 && c <= 0xFFEF) return 1.0;
        if (char.IsDigit(c)) return 16.0 / 28.0;
        if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z')) return 16.0 / 30.0;
        return 16.0 / 30.0;
    }

    static double TitleWeight(string text)
    {
        double w = 0; foreach (char c in text) w += TitleWeight(c); return w;
    }

    // 按字符宽度硬换行统计行数，保证长串数字/符号也能被识别为超限
    static int CharWrapLines(string text, int width, Font font)
    {
        if (string.IsNullOrEmpty(text)) return 1;
        int lines = 1, x = 0;
        foreach (char ch in text)
        {
            int cw = TextRenderer.MeasureText(ch.ToString(), font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Width;
            if (cw > width) cw = width;
            if (x > 0 && x + cw > width) { lines++; x = 0; }
            x += cw;
        }
        return lines;
    }

    // 卡片标题按像素宽度强制折行，保证纯数字/英文/混合内容也能显示成两行
    static string WrapTitleForCard(string text, int width, Font font)
    {
        if (string.IsNullOrEmpty(text)) return text;
        text = text.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ");
        Func<string, int> w = delegate (string s) {
            return TextRenderer.MeasureText(s, font, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width;
        };
        if (w(text) <= width) return text;
        int lo = 1, hi = text.Length, best = 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            if (w(text.Substring(0, Math.Min(mid, text.Length))) <= width) { best = Math.Min(mid, text.Length); lo = mid + 1; }
            else hi = mid - 1;
        }
        string line1 = text.Substring(0, Math.Max(1, best)).TrimEnd();
        string rest = text.Substring(line1.Length).TrimStart();
        if (rest.Length == 0) return line1;
        if (w(rest) > width)
        {
            lo = 1; hi = rest.Length; int best2 = 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                if (w(rest.Substring(0, Math.Min(mid, rest.Length))) <= width) { best2 = Math.Min(mid, rest.Length); lo = mid + 1; }
                else hi = mid - 1;
            }
            rest = rest.Substring(0, Math.Max(1, best2)).TrimEnd();
            if (rest.Length < text.Length - line1.Length) rest += "…";
        }
        return line1 + "\n" + rest;
    }

    public static string FitTwoLines(string text, int width, Font font, out bool exceeded)
    {
        exceeded = false;
        if (string.IsNullOrEmpty(text)) return text;
        text = text.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ");
        int w = Math.Max(20, width);
        // 参考两行实测容量：汉字 18、数字 28、英文 30（统一预算 18）
        bool budgetOk = TitleWeight(text) <= 16.0;
        if (budgetOk) return text;
        exceeded = true;
        int lo = 1, hi = text.Length, best = 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            string part = text.Substring(0, Math.Min(mid, text.Length));
            if (TitleWeight(part) <= 16.0) { best = Math.Min(mid, text.Length); lo = mid + 1; }
            else hi = mid - 1;
        }
        string r = text.Substring(0, Math.Max(1, Math.Min(best, text.Length))).TrimEnd();
        if (r.Length > 0 && char.IsHighSurrogate(r[r.Length - 1])) r = r.Substring(0, r.Length - 1).TrimEnd();
        return r.Length == 0 ? text.Substring(0, 1) : r;
    }

    public bool IsBatchKeepPoint(Point p)
    {
        if (btnBatch.Contains(p) || btnBatchDelete.Contains(p)) return true;
        if (p.X >= Width - 14) return true;   // 滚动条区域不退出批量模式
        for (int i = 0; i < items.Count; i++) if (CardRect(i).Contains(p)) return true;
        return false;
    }

    public LibraryPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        libToast = new ToastStack();
        libToast.SetBounds(8, Height - 160, Width - 16, 92);
        Controls.Add(libToast);
    }

    public void ShowToast(string text)
    {
        if (libToast == null) return;
        libToast.SetBounds(8, Height - 160, Width - 16, 92);
        libToast.Push(text);
    }

    public void ClearToasts() { if (libToast != null) libToast.Clear(); }

    public string SelectedName
    {
        get { return selected >= 0 && selected < items.Count ? items[selected].Name : null; }
    }

    public void SetItems(List<LibItem> list) { SetItems(list, null); }

    void ClearCoverCaches()
    {
        foreach (var b in thumbs.Values) { try { b.Dispose(); } catch { } }
        thumbs.Clear();
        foreach (var img in cache.Values) { try { img.Dispose(); } catch { } }
        cache.Clear();
    }

    public void SetItems(List<LibItem> list, string selectedName)
    {
        // 封面文件可能刚被替换（路径不变），必须清掉旧缩略图缓存才能立即看到新图
        ClearCoverCaches();
        rawItems = list ?? new List<LibItem>();
        ApplySort();
        selected = -1;
        if (selectedName != null)
        {
            for (int i = 0; i < items.Count; i++)
                if (string.Equals(items[i].Name, selectedName, StringComparison.OrdinalIgnoreCase)) { selected = i; break; }
        }
        CalcCardHeight();
        if (PreferredHeightChanged != null) PreferredHeightChanged(PreferredHeight);
        ClampScroll();
        EnsureSelectedVisible();
        Invalidate();
    }

    void ClampScroll()
    {
        int maxRow = Math.Max(0, RowCountForItems() - VisibleRows);
        if (scrollRow > maxRow) scrollRow = maxRow;
        if (scrollRow < 0) scrollRow = 0;
    }

    void EnsureSelectedVisible()
    {
        if (selected < 0 || selected >= items.Count) return;
        int row = selected / columns;
        if (row < scrollRow) scrollRow = row;
        else if (row > scrollRow + VisibleRows - 1) scrollRow = row - (VisibleRows - 1);
        ClampScroll();
    }
    void CalcCardHeight()
    {
        int cw = CardWidthCalc();
        cardHeights.Clear();
        using (var f = new Font("Microsoft YaHei", 11f, FontStyle.Bold))
        {
            foreach (var it in items)
            {
                int nameW = TextRenderer.MeasureText(it.Name, f, new Size(int.MaxValue, int.MaxValue),
                    TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width;
                int lines = nameW > (cw - 16) ? 2 : 1;
                cardHeights.Add(118 + (lines - 1) * 22);
            }
        }
    }
    void LayoutButtons()
    {
        btnNew = new Rectangle(Width - 58, Height - 58, 44, 44);
        btnClose = new Rectangle(Width - 38, 22, 28, 28);
        btnBatch = new Rectangle(Width - 70, 22, 28, 28);
        btnImport = new Rectangle(Width - 104, 22, 28, 28);
        btnBatchDelete = new Rectangle(10, Height - 54, 96, 30);
        btnLibUndo = new Rectangle(Width - 166, 22, 28, 28);
        btnLibRedo = new Rectangle(Width - 138, 22, 28, 28);
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutButtons(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (btnNew.Width == 0) LayoutButtons();
        int gridTop = GridTop;
        int gridBottom = ViewBottom;
        int cw = CardWidthCalc();

        // 标题置于卡片之上（稍后绘制）

        var clipState = g.Save();
        g.SetClip(new Rectangle(0, gridTop, Width, gridBottom - gridTop));
        int totalRows = RowCountForItems();
        ClampScroll();

        for (int i = 0; i < items.Count; i++)
        {
            int col = i % columns;
            int row = i / columns;
            int h = GetCardHeight(i);
            int x = GridLeftCalc(cw) + col * (cw + Gap);
            int y = RowTop(row) - RenderScrollPx;
            if (y + h < gridTop || y > gridBottom) continue;
            var card = new Rectangle(x, y, cw, h);
            bool sel = batchMode ? multi.Contains(i) : (i == selected || multi.Contains(i));
            bool hot = i == hover;
            using (var path = GlassUI.Round(card, 16))
            {
                using (var b = new SolidBrush(sel ? Color.FromArgb(80, GlassUI.Mint) : (hot ? Color.FromArgb(190, 255, 255, 255) : Color.FromArgb(120, 255, 255, 255))))
                    g.FillPath(b, path);
                using (var pen = new Pen(sel ? GlassUI.MintDeep : Color.FromArgb(70, 255, 255, 255), sel ? 1.6f : 1f))
                    g.DrawPath(pen, path);
            }
            var thumb = new Rectangle(card.X + 6, card.Y + 6, card.Width - 12, 64);
            DrawCover(g, thumb, items[i]);
            // 卡片右上角：置顶 / 删除
            var pinR = PinRect(card); var copyR = CopyRect(card); var delR = DelRect(card); var expR = ExportRect(card);
            if (hot)
            {
                using (var b = new SolidBrush(Color.FromArgb(235, 255, 255, 255))) g.FillEllipse(b, pinR);
                using (var b = new SolidBrush(Color.FromArgb(235, 255, 255, 255))) g.FillEllipse(b, copyR);
                using (var b = new SolidBrush(Color.FromArgb(235, 255, 255, 255))) g.FillEllipse(b, delR);
                using (var b = new SolidBrush(Color.FromArgb(235, 255, 255, 255))) g.FillEllipse(b, expR);
                Icons.Pin(g, new RectangleF(pinR.X + 2, pinR.Y + 2, pinR.Width - 4, pinR.Height - 4), items[i].Pinned ? Color.FromArgb(242, 168, 204) : Color.FromArgb(130, 136, 146));
                IconBank.Draw(g, "copy", new RectangleF(copyR.X + 2, copyR.Y + 2, copyR.Width - 4, copyR.Height - 4));
                IconBank.Draw(g, "delete", new RectangleF(delR.X + 2, delR.Y + 2, delR.Width - 4, delR.Height - 4));
                IconBank.Draw(g, "export", new RectangleF(expR.X + 2, expR.Y + 2, expR.Width - 4, expR.Height - 4), 0.7f);
            }
            else if (items[i].Pinned)
            {
                Icons.Pin(g, new RectangleF(pinR.X + 2, pinR.Y + 2, pinR.Width - 4, pinR.Height - 4), Color.FromArgb(242, 168, 204));
            }
            using (var f = new Font("Microsoft YaHei", 11f, FontStyle.Bold))
            {
                string drawName = WrapTitleForCard(items[i].Name, card.Width - 16, f);
                TextRenderer.DrawText(g, drawName, f, new Rectangle(card.X + 8, card.Y + 74, card.Width - 16, 44),
                    GlassUI.Ink, TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                int titleLines = drawName.IndexOf('\n') >= 0 ? 2 : 1;
                int titleH = titleLines * 20;
                // 日期紧跟标题下方5px
                using (var f2 = new Font("Microsoft YaHei", 8.5f))
                    TextRenderer.DrawText(g, items[i].Info, f2, new Rectangle(card.X + 8, card.Y + 74 + titleH + 5, card.Width - 16, 18),
                        GlassUI.Muted, TextFormatFlags.Left | TextFormatFlags.NoPrefix);
            }
        }

        if (items.Count == 0)
        {
            using (var f = new Font("Microsoft YaHei", 9f))
                TextRenderer.DrawText(g, "还没有喵步\r\n点右下角圆形「＋」新建", f,
                    new Rectangle(8, gridTop + 40, Width - 16, 60), GlassUI.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.Top);
        }

        int maxRow = Math.Max(0, totalRows - VisibleRows);
        if (maxRow > 0)
        {
            int trackH = gridBottom - gridTop;
            int thumbH = Math.Max(24, (int)Math.Round(trackH * (double)VisibleRows / Math.Max(1, totalRows)));
            int maxPx = Math.Max(1, TotalContentHeight() - ScrollTrackH);
            int curPx = Math.Min(maxPx, Math.Max(0, ScrollPx + libDragPx));
            int ty = gridTop + (int)Math.Round((trackH - thumbH) * (double)curPx / maxPx);
            int sw = libScrollHot ? 10 : 4;
            int sx = Width - sw - (libScrollHot ? 2 : 4);
            using (var b = new SolidBrush(Color.FromArgb(232, 232, 236)))
            using (var tp = GlassUI.Round(new RectangleF(sx, gridTop, sw, trackH), sw / 2f))
                g.FillPath(b, tp);
            using (var b = new SolidBrush(libScrollHot ? Color.FromArgb(150, 160, 174) : Color.FromArgb(176, 180, 190)))
            using (var path = GlassUI.Round(new RectangleF(sx, ty, sw, thumbH), sw / 2f))
                g.FillPath(b, path);
        }


        g.Restore(clipState);
        using (var f = new Font("Microsoft YaHei", 13f, FontStyle.Bold))
        {
            g.DrawString("大喵足迹", f, new SolidBrush(Color.FromArgb(232, 127, 174)), 26, 26);
        }
        // 关闭按钮：浅灰圆形背景 + 灰色X（与CircleButton视觉一致）
        var closeEllipse = new RectangleF(btnClose.X + 1.5f, btnClose.Y + 1.5f, 25f, 25f);
        using (var b = new SolidBrush(Color.FromArgb(238, 242, 246, 250))) g.FillEllipse(b, closeEllipse);
        Icons.Close(g, new RectangleF(closeEllipse.X + 7, closeEllipse.Y + 7, 11, 11), Color.FromArgb(120, 126, 138));
        if (libCanUndo)
        {
            using (var b = new SolidBrush(Color.FromArgb(238, 242, 246, 250))) g.FillEllipse(b, btnLibUndo);
            Icons.Undo(g, new RectangleF(btnLibUndo.X + 6, btnLibUndo.Y + 6, 16, 16), Color.FromArgb(236, 118, 165), false);
        }
        if (libCanRedo)
        {
            using (var b = new SolidBrush(Color.FromArgb(238, 242, 246, 250))) g.FillEllipse(b, btnLibRedo);
            Icons.Undo(g, new RectangleF(btnLibRedo.X + 6, btnLibRedo.Y + 6, 16, 16), Color.FromArgb(236, 118, 165), true);
        }
        var batchEllipse = new RectangleF(btnBatch.X + 1.5f, btnBatch.Y + 1.5f, 25f, 25f);
        using (var b = new SolidBrush(batchMode ? Color.FromArgb(235, GlassUI.Mint) : Color.FromArgb(238, 242, 246, 250))) g.FillEllipse(b, batchEllipse);
        var batchColor = batchMode ? Color.White : Color.FromArgb(236, 118, 165);
        Icons.List(g, new RectangleF(batchEllipse.X + 5, batchEllipse.Y + 5, 15, 15), batchColor);
        Icons.Check(g, new RectangleF(batchEllipse.X + 13, batchEllipse.Y + 13, 9, 9), batchColor);
        // 导入按钮（批量按钮左侧）
        var importEllipse = new RectangleF(btnImport.X + 1.5f, btnImport.Y + 1.5f, 25f, 25f);
        using (var b = new SolidBrush(Color.FromArgb(238, 242, 246, 250))) g.FillEllipse(b, importEllipse);
        IconBank.Draw(g, "import", new RectangleF(importEllipse.X + 4, importEllipse.Y + 4, 17, 17), 0.7f);
        if (batchMode && multi.Count > 0)
        {
            using (var b = new SolidBrush(Color.FromArgb(242, 168, 204)))
            using (var path = GlassUI.Round(btnBatchDelete, 8))
                g.FillPath(b, path);
            using (var f2 = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold))
                TextRenderer.DrawText(g, "删除选中(" + multi.Count + ")", f2, btnBatchDelete, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        // 右下角浮动新建按钮（绘制在卡片之上）
        using (var b = new SolidBrush(Color.FromArgb(242, 168, 204))) g.FillEllipse(b, btnNew);
        Icons.Plus(g, new RectangleF(btnNew.X + 10, btnNew.Y + 10, btnNew.Width - 20, btnNew.Height - 20), Color.White);
        if (btnNew.Contains(PointToClient(MousePosition)))
        {
            using (var f = new Font("Microsoft YaHei", 9f))
            {
                var txt = "新建足迹";
                var sz = TextRenderer.MeasureText(txt, f);
                var pill = new RectangleF(btnNew.X + btnNew.Width / 2 - sz.Width / 2 - 10, btnNew.Y - 34, sz.Width + 20, 26);
                // 白色圆角胶囊 + 深色文字（与默认 ToolTip 风格一致）
                using (var path = GlassUI.Round(pill, 8))
                using (var b = new SolidBrush(Color.FromArgb(255, 255, 255)))
                using (var pen = new Pen(Color.FromArgb(220, 220, 220), 1f))
                {
                    g.FillPath(b, path);
                    g.DrawPath(pen, path);
                }
                TextRenderer.DrawText(g, txt, f, Rectangle.Round(pill), Color.FromArgb(60, 64, 72), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }
    }

    Bitmap GetThumb(string path, Image src, int w, int h)
    {
        if (src == null) return null;
        string key = path + "|" + w + "x" + h;
        Bitmap bmp;
        if (thumbs.TryGetValue(key, out bmp)) return bmp;
        try
        {
            bmp = new Bitmap(w, h);
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.Bilinear;
                float scale = Math.Max(w / (float)src.Width, h / (float)src.Height);
                int iw = (int)(src.Width * scale), ih = (int)(src.Height * scale);
                g.DrawImage(src, new Rectangle((w - iw) / 2, (h - ih) / 2, iw, ih));
            }
            thumbs[key] = bmp;
            return bmp;
        }
        catch { return null; }
    }
    void DrawCover(Graphics g, Rectangle r, LibItem it)
    {
        using (var path = GlassUI.Round(r, 8))
        {
            var st = g.Save();
            g.SetClip(path);
            using (var b = new SolidBrush(Color.FromArgb(40, GlassUI.Mint)))
                g.FillRectangle(b, r);
            Image img = LoadCover(it.Cover);
            if (img != null)
            {
                Bitmap thumb = GetThumb(it.Cover, img, r.Width, r.Height);
                if (thumb != null) g.DrawImage(thumb, r);
            }
            else
            {
                // 默认封面：使用增强版猫爪图
                DrawDefaultCover(g, r);
            }
            g.Restore(st);
            using (var pen = new Pen(Color.FromArgb(60, 255, 255, 255), 1f))
                g.DrawPath(pen, path);
        }
    }

    static Bitmap defaultCoverCache;

    void DrawDefaultCover(Graphics g, RectangleF r)
    {
        if (defaultCoverCache == null)
        {
            string path = Path.Combine(Application.StartupPath, "icons", "app-icon-enhanced.png");
            if (System.IO.File.Exists(path))
            {
                try { defaultCoverCache = new Bitmap(path); }
                catch { defaultCoverCache = null; }
            }
        }
        if (defaultCoverCache != null)
        {
            // 居中绘制，保持正方形比例，适配卡片高度
            float size = Math.Min(r.Width, r.Height) * 0.7f;
            float x = r.X + (r.Width - size) / 2;
            float y = r.Y + (r.Height - size) / 2;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(defaultCoverCache, x, y, size, size);
        }
        else
        {
            // 回退：矢量猫爪
            DrawPaw(g, new PointF(r.X + r.Width / 2f, r.Y + r.Height / 2f), 14f, GlassUI.MintDeep);
        }
    }

    // 矢量猫爪：1 枚掌垫 + 3 枚趾垫（与主图标一致）
    void DrawPaw(Graphics g, PointF center, float size, Color color)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var b = new SolidBrush(color))
        {
            // 掌垫（大椭圆，中下）
            float pw = size * 1.4f, ph = size * 1.1f;
            g.FillEllipse(b, center.X - pw / 2, center.Y - ph * 0.1f, pw, ph);
            // 三趾垫（弧形排列）
            float tr = size * 0.32f;
            // 左趾
            g.FillEllipse(b, center.X - size * 0.6f - tr / 2, center.Y - size * 0.7f - tr / 2, tr, tr);
            // 中趾（略大、略高）
            float mr = tr * 1.1f;
            g.FillEllipse(b, center.X - mr / 2, center.Y - size * 0.85f - mr / 2, mr, mr);
            // 右趾
            g.FillEllipse(b, center.X + size * 0.6f - tr / 2, center.Y - size * 0.7f - tr / 2, tr, tr);
        }
    }

    Image LoadCover(string path)
    {
        if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)) return null;
        if (cache.ContainsKey(path)) return cache[path];
        try
        {
            using (var fs = new System.IO.FileStream(path, System.IO.FileMode.Open, System.IO.FileAccess.Read))
            using (var tmp = Image.FromStream(fs))
                cache[path] = new Bitmap(tmp);
            return cache[path];
        }
        catch { return null; }
    }

    void DrawCircleBtn(Graphics g, Rectangle r, string glyph)
    {
        var c = new Rectangle(r.X + 2, r.Y + 1, 26, 26);
        using (var b = new SolidBrush(Color.FromArgb(165, 255, 255, 255)))
            g.FillEllipse(b, c);
        using (var pen = new Pen(Color.FromArgb(200, 255, 255, 255), 1.1f))
            g.DrawEllipse(pen, c);
        Icons.Close(g, new RectangleF(c.X + 6, c.Y + 6, c.Width - 12, c.Height - 12), Color.FromArgb(226, 118, 165));
    }
    void DrawPill(Graphics g, Rectangle r, string text, bool accent)
    {
        using (var path = GlassUI.Round(r, 10))
        {
            using (var b = new SolidBrush(accent ? Color.FromArgb(235, GlassUI.Mint) : Color.FromArgb(255, 245, 246, 250)))
                g.FillPath(b, path);
            using (var pen = new Pen(accent ? Color.FromArgb(220, GlassUI.MintDeep) : Color.FromArgb(255, 226, 229, 236), 1f))
                g.DrawPath(pen, path);
        }
        using (var f = new Font("Microsoft YaHei", 9.5f))
            TextRenderer.DrawText(g, text, f, r, accent ? GlassUI.Ink : Color.FromArgb(60, 64, 74),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    int HitCard(Point p)
    {
        int gridTop = GridTop, gridBottom = GridBottom;
        int cw = CardWidthCalc();
        if (p.Y < gridTop || p.Y > gridBottom) return -1;
        for (int i = 0; i < items.Count; i++)
        {
            int col = i % columns;
            int row = i / columns;
            int h = GetCardHeight(i);
            int x = GridLeftCalc(cw) + col * (cw + Gap);
            int y = RowTop(row) - RenderScrollPx;
            if (new Rectangle(x, y, cw, h).Contains(p)) return i;
        }
        return -1;
    }

    string IconTipAt(Point p)
    {
        if (btnBatch.Contains(p)) return "批量选择";
        if (btnImport.Contains(p)) return "导入足迹";
        if (btnClose.Contains(p)) return "关闭大喵足迹";
        if (libCanUndo && btnLibUndo.Contains(p)) return "撤销";
        if (libCanRedo && btnLibRedo.Contains(p)) return "恢复";
        if (batchMode && btnBatchDelete.Contains(p)) return "删除选中足迹";
        if (btnNew.Contains(p)) return null; // 已有手绘“新建足迹”提示
        int idx = HitCard(p);
        if (idx >= 0)
        {
            var card = CardRect(idx);
            if (ExportRect(card).Contains(p)) return "导出足迹参数代码";
            if (CopyRect(card).Contains(p)) return "复制足迹";
            if (DelRect(card).Contains(p)) return "删除足迹";
            if (PinRect(card).Contains(p)) return items[idx].Pinned ? "取消置顶" : "置顶";
            return null;
        }
        if (ScrollMaxRow > 0 && p.X >= Width - 14) return "拖动滚动";
        return null;
    }

    void UpdateIconTip(Point p)
    {
        if (nameEditor != null) return;
        string t = IconTipAt(p);
        if (t == lastHoverTip) return;
        lastHoverTip = t;
        try
        {
            if (string.IsNullOrEmpty(t)) hoverTip.Hide(this);
            else hoverTip.Show(t, this, p.X + 14, p.Y + 18, 4000);
        }
        catch { }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        bool hot = ScrollMaxRow > 0 && e.X >= Width - 14;
        if (hot != libScrollHot) { libScrollHot = hot; Invalidate(); }
        if (libScrollDragging)
        {
            int maxPx = Math.Max(1, TotalContentHeight() - ScrollTrackH);
            int raw = (int)Math.Round((e.Y - libDragY) * (double)maxPx / ScrollTrackH);
            int targetPx = Math.Max(0, Math.Min(maxPx, ScrollPx + raw));
            libDragPx = targetPx - ScrollPx;
            if (Environment.TickCount - lastLibDragPaint > 15) { lastLibDragPaint = Environment.TickCount; Invalidate(); }
            return;
        }
        else
        {
            int h = HitCard(e.Location);
            if (h != hover) { hover = h; Invalidate(); }
            UpdateIconTip(e.Location);
        }
        base.OnMouseMove(e);
    }

    Rectangle CardRect(int i)
    {
        int cw = CardWidthCalc();
        int col = i % columns, row = i / columns;
        int h = GetCardHeight(i);
        return new Rectangle(GridLeftCalc(cw) + col * (cw + Gap), RowTop(row) - ScrollPx, cw, h);
    }
    static Rectangle PinRect(Rectangle card) { return new Rectangle(card.Right - 29, card.Y + 6, 22, 22); }
    static Rectangle CopyRect(Rectangle card) { return new Rectangle(card.Right - 54, card.Y + 6, 22, 22); }
    static Rectangle DelRect(Rectangle card) { return new Rectangle(card.Right - 79, card.Y + 6, 22, 22); }
    static Rectangle ExportRect(Rectangle card) { return new Rectangle(card.Right - 104, card.Y + 6, 22, 22); }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        int idx = HitCard(e.Location);
        if (idx >= 0) BeginNameEdit(items[idx].Name);
        base.OnMouseDoubleClick(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (libScrollDragging)
        {
            int maxPx = Math.Max(1, TotalContentHeight() - ScrollTrackH);
            int targetPx = Math.Max(0, Math.Min(maxPx, ScrollPx + libDragPx));
            int row = 0, acc = 0;
            int total = RowCountForItems();
            for (int r = 0; r < total; r++)
            {
                int rh = RowHeight(r) + Gap;
                if (targetPx >= acc + rh / 2) row = r + 1;
                acc += rh;
            }
            scrollRow = Math.Max(0, Math.Min(ScrollMaxRow, row));
            libDragPx = 0;
            libScrollDragging = false; Capture = false; Invalidate();
        }
        base.OnMouseUp(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        libScrollHot = false; libScrollDragging = false;
        lastHoverTip = null;
        try { hoverTip.Hide(this); } catch { }
        Invalidate(); base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (nameEditor != null && !nameEditor.Bounds.Contains(e.Location)) CommitNameEdit();
        if (ScrollMaxRow > 0 && e.X >= Width - 14)
        {
            libScrollDragging = true;
            libDragY = e.Y;
            libDragStartRow = scrollRow;
            libDragPx = 0;
            Capture = true;
            Focus();
            Invalidate();
            return;
        }
        if (batchMode && !IsBatchKeepPoint(e.Location)) { ExitBatch(); return; }
        // 仅当点击卡片网格的空白区域时才取消选中；
        // 点击头部按钮（新建/关闭/导入/撤销/重做/排序/批量）、滚动条都不取消。
        if (!batchMode && selected >= 0 && HitCard(e.Location) < 0
            && !btnBatch.Contains(e.Location) && !btnBatchDelete.Contains(e.Location)
            && !btnNew.Contains(e.Location) && !btnClose.Contains(e.Location)
            && !btnImport.Contains(e.Location)
            && (!libCanUndo || !btnLibUndo.Contains(e.Location))
            && (!libCanRedo || !btnLibRedo.Contains(e.Location))
            && e.X < Width - 14)  // 滚动条区
        {
            selected = -1;
            Invalidate();
            if (DeselectedRequested != null) DeselectedRequested();
        }
        if (btnNew.Contains(e.Location)) { if (NewRequested != null) NewRequested(); return; }
        if (btnClose.Contains(e.Location)) { if (CloseRequested != null) CloseRequested(); return; }
        if (libCanUndo && btnLibUndo.Contains(e.Location)) { if (LibraryUndoRequested != null) LibraryUndoRequested(); return; }
        if (libCanRedo && btnLibRedo.Contains(e.Location)) { if (LibraryRedoRequested != null) LibraryRedoRequested(); return; }
        if (btnImport.Contains(e.Location))
        {
            if (ImportRequested != null) ImportRequested();
            return;
        }
        if (btnBatch.Contains(e.Location))
        {
            batchMode = !batchMode; if (!batchMode) multi.Clear(); Invalidate(); return;
        }
        if (btnBatchDelete.Contains(e.Location) && batchMode)
        {
            var names = new List<string>(); foreach (var mi in multi) if (mi >= 0 && mi < items.Count) names.Add(items[mi].Name);
            if (names.Count > 0 && BatchDeleteRequested != null) BatchDeleteRequested(names);
            batchMode = false; multi.Clear(); Invalidate();
            return;
        }
        int idx = HitCard(e.Location);
        if (e.Button == MouseButtons.Right)
        {
            if (idx < 0)
            {
                // 空白处右键：排序菜单（修改时间 / 名称两组，避免重复）
                var menu = new ContextMenuStrip();
                var sortNames = new[] { "修改时间：最新优先", "修改时间：最早优先", "名称：A → Z", "名称：Z → A" };
                var sortVals = new[] { SortMode.ModifiedNewest, SortMode.ModifiedOldest, SortMode.NameAsc, SortMode.NameDesc };
                for (int s = 0; s < sortNames.Length; s++)
                {
                    if (s == 2) menu.Items.Add(new ToolStripSeparator());
                    int sv = s;
                    bool cur = sort == sortVals[s];
                    menu.Items.Add((cur ? "✓ " : "") + sortNames[s], null, (s2, a2) =>
                    {
                        sort = sortVals[sv];
                        ApplySort();
                        CalcCardHeight();
                        ClampScroll();
                        Invalidate();
                        if (SortModeChanged != null) SortModeChanged(sort);
                    });
                }
                menu.Show(this, e.Location);
                return;
            }
            selected = idx; Invalidate();
            var cardMenu = new ContextMenuStrip();
            cardMenu.Items.Add("复制足迹", null, (s, a) => { if (CopyRequested != null) CopyRequested(items[selected].Name); });
            cardMenu.Items.Add(new ToolStripSeparator());
            cardMenu.Items.Add("选择本地图片…", null, (s, a) => { if (SetCoverFileRequested != null) SetCoverFileRequested(items[selected].Name); });
            cardMenu.Items.Add("截取当前屏幕", null, (s, a) => { if (SetCoverScreenRequested != null) SetCoverScreenRequested(items[selected].Name); });
            cardMenu.Items.Add("恢复默认封面", null, (s, a) => { if (ResetCoverRequested != null) ResetCoverRequested(items[selected].Name); });
            cardMenu.Items.Add(new ToolStripSeparator());
            cardMenu.Items.Add("复制足迹参数代码（导出）", null, (s, a) => { if (ExportRequested != null) ExportRequested(items[selected].Name); });
            cardMenu.Show(this, e.Location);
            return;
        }
        if (e.Button != MouseButtons.Left) { base.OnMouseDown(e); return; }
        if (idx >= 0)
        {
            var card = CardRect(idx);
            if (batchMode)
            {
                if (multi.Contains(idx))
                {
                    multi.Remove(idx);
                    if (selected == idx) selected = -1;
                }
                else multi.Add(idx);
                Invalidate(card);
                Invalidate(btnBatchDelete);
                return;
            }
            if (ExportRect(card).Contains(e.Location)) { if (ExportRequested != null) ExportRequested(items[idx].Name); return; }
            if (PinRect(card).Contains(e.Location)) { if (PinRequested != null) PinRequested(items[idx].Name); return; }
            if (CopyRect(card).Contains(e.Location)) { if (CopyRequested != null) CopyRequested(items[idx].Name); return; }
            if (DelRect(card).Contains(e.Location)) { if (DeleteRequested != null) DeleteRequested(items[idx].Name); return; }
            int oldIdx = selected;
            // 持久选中状态下，再次点击同一张卡片的非图标区域：取消选中
            if (!batchMode && selected == idx)
            {
                selected = -1;
                Invalidate();
                if (DeselectedRequested != null) DeselectedRequested();
                return;
            }
            selected = idx;
            if (oldIdx >= 0) Invalidate(CardRect(oldIdx));
            Invalidate(card);
            if (OpenRequested != null) OpenRequested(items[idx].Name);
            return;
        }
        base.OnMouseDown(e);
    }
    public void BeginNameEdit(string name)
    {
        if (string.IsNullOrEmpty(name)) return;
        int idx = -1;
        for (int i = 0; i < items.Count; i++) if (string.Equals(items[i].Name, name, StringComparison.OrdinalIgnoreCase)) { idx = i; break; }
        if (idx < 0) return;
        selected = idx;
        EnsureSelectedVisible();
        Invalidate();
        var card = CardRect(idx);
        int nameH = Math.Min(card.Height - 98, 44);
        EndNameEdit();
        nameEditor = new TextBox();
        nameEditor.Text = name;
        editingName = name;
        nameEditor.Font = new Font("Microsoft YaHei", 11f, FontStyle.Bold);
        nameEditor.SetBounds(card.X + 6, card.Y + 74, card.Width - 12, nameH);
        nameEditor.Multiline = true;
        nameEditor.BorderStyle = BorderStyle.FixedSingle;

        // 编辑框自己的文字右键菜单：仅操作文字，不影响卡片复制
        nameMenu = new ContextMenuStrip();
        nameMenu.Items.Add("复制", null, (s, e) => NameCopyText());
        nameMenu.Items.Add("剪切", null, (s, e) => NameCutText());
        nameMenu.Items.Add("粘贴", null, (s, e) => NamePasteText());
        nameMenu.Items.Add(new ToolStripSeparator());
        nameMenu.Items.Add("全选", null, (s, e) => { if (nameEditor != null && !nameEditor.IsDisposed) { nameEditor.Focus(); nameEditor.SelectAll(); } });
        nameEditor.ContextMenuStrip = nameMenu;

        nameEditor.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) CommitNameEdit(); };
        nameEditor.TextChanged += (s, e) =>
        {
            if (nameAdjusting) return;
            int cw = card.Width - 16;
            bool exceeded = false;
            string fitted = FitTwoLines(nameEditor.Text, cw, nameEditor.Font, out exceeded);
            if (exceeded)
            {
                nameAdjusting = true;
                int caret = Math.Min(fitted.Length, nameEditor.SelectionStart);
                nameEditor.Text = fitted;
                try { nameEditor.SelectionStart = caret; } catch { }
                nameAdjusting = false;
                try { if (!nameEditor.IsDisposed) tips.Show("文字字数超出显示限度，请调整", nameEditor, 0, nameEditor.Height + 4, 2000); } catch { }
            }
            else
            {
                try { if (!nameEditor.IsDisposed) tips.Hide(nameEditor); } catch { }
            }
        };
        nameEditor.LostFocus += (s, e) => { if (nameMenu != null && nameMenu.Visible) return; CommitNameEdit(); };
        Controls.Add(nameEditor);
        nameEditor.BringToFront();
        nameEditor.Focus();
        nameEditor.SelectAll();
        HookGlobalNameClick();
    }

    void HookGlobalNameClick()
    {
        MouseHook.LeftButtonDown -= GlobalNameClick;
        MouseHook.LeftButtonDown += GlobalNameClick;
        MouseHook.Install();
    }

    void UnhookGlobalNameClick()
    {
        try { MouseHook.LeftButtonDown -= GlobalNameClick; MouseHook.Uninstall(); } catch { }
    }

    void GlobalNameClick(Point screenPt)
    {
        if (nameEditor == null || nameEditor.IsDisposed || !nameEditor.IsHandleCreated) return;
        try
        {
            if (nameMenu != null && nameMenu.Visible)
            {
                var mr = nameMenu.RectangleToScreen(nameMenu.ClientRectangle);
                if (mr.Contains(screenPt)) return;
            }
            var r = nameEditor.RectangleToScreen(nameEditor.ClientRectangle);
            if (r.Contains(screenPt)) return;
            if (IsHandleCreated) BeginInvoke(new Action(() => { if (nameEditor != null) CommitNameEdit(); }));
        }
        catch { }
    }

    void EndNameEdit()
    {
        try { UnhookGlobalNameClick(); } catch { }
        try
        {
            if (nameMenu != null)
            {
                try { nameMenu.Close(); } catch { }
                try { nameMenu.Dispose(); } catch { }
                nameMenu = null;
            }
            if (nameEditor != null && !nameEditor.IsDisposed)
            {
                try { tips.Hide(nameEditor); } catch { }
                try { nameEditor.ContextMenuStrip = null; } catch { }
                Controls.Remove(nameEditor);
                nameEditor.Dispose();
            }
        }
        catch { }
        nameEditor = null;
    }

    void CommitNameEdit()
    {
        if (nameEditor == null || nameEditor.IsDisposed) return;
        string oldName = editingName;
        string newName = nameEditor.Text.Trim();
        bool exceeded = false;
        string fitted = FitTwoLines(newName, nameEditor.ClientSize.Width - 2, nameEditor.Font, out exceeded);
        if (exceeded)
        {
            newName = fitted;
            try { tips.Show("文字字数超出显示限度，请调整", this, PointToClient(MousePosition), 2600); } catch { }
        }
        EndNameEdit();
        Invalidate();
        if (!string.IsNullOrEmpty(newName) && !string.Equals(oldName, newName, StringComparison.OrdinalIgnoreCase) && RenameTextRequested != null)
            RenameTextRequested(oldName, newName);
    }
    void NameCopyText()
    {
        try
        {
            if (nameEditor == null || nameEditor.IsDisposed) return;
            string text = nameEditor.SelectionLength > 0 ? nameEditor.SelectedText : nameEditor.Text;
            if (!string.IsNullOrEmpty(text)) Clipboard.SetText(text);
            nameEditor.Focus();
        }
        catch { }
    }

    void NameCutText()
    {
        try
        {
            if (nameEditor == null || nameEditor.IsDisposed || nameEditor.SelectionLength <= 0) return;
            Clipboard.SetText(nameEditor.SelectedText);
            nameEditor.SelectedText = "";
            nameEditor.Focus();
        }
        catch { }
    }

    void NamePasteText()
    {
        try
        {
            if (nameEditor == null || nameEditor.IsDisposed) return;
            if (Clipboard.ContainsText()) nameEditor.Paste();
            nameEditor.Focus();
        }
        catch { }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // 编辑卡片文字时，Ctrl+C/V/X 操作文字；Delete 等交给 TextBox
        if (IsEditingName)
        {
            if ((keyData & Keys.Control) == Keys.Control)
            {
                Keys k = keyData & Keys.KeyCode;
                if (k == Keys.C) { NameCopyText(); return true; }
                if (k == Keys.V) { NamePasteText(); return true; }
                if (k == Keys.X) { NameCutText(); return true; }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
        if (keyData == Keys.Delete && BatchDeleteRequested != null)
        {
            var names = new List<string>();
            if (multi.Count > 0) { foreach (var i in multi) if (i >= 0 && i < items.Count) names.Add(items[i].Name); }
            else if (selected >= 0 && selected < items.Count) names.Add(items[selected].Name);
            if (names.Count > 0) BatchDeleteRequested(names);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        // 每次恰好滚动一行（2 张卡片），视口始终完整显示 3 行=6 张
        int dir = e.Delta > 0 ? -1 : 1;
        int maxRow = Math.Max(0, RowCountForItems() - VisibleRows);
        scrollRow = Math.Max(0, Math.Min(maxRow, scrollRow + dir));
        ClampScroll();
        Invalidate();
        base.OnMouseWheel(e);
    }
}























































































