// 跟喵走 · 位图图标库（从 icons/ 目录加载 PNG）
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

public static class Icons
{
    static Dictionary<string, Bitmap> cache = new Dictionary<string, Bitmap>();
    static string iconDir;

    static Icons()
    {
        iconDir = Path.Combine(Application.StartupPath, "icons");
        if (!Directory.Exists(iconDir))
            iconDir = Application.StartupPath;
    }

    static Bitmap Load(string name)
    {
        if (cache.ContainsKey(name)) return cache[name];
        string path = Path.Combine(iconDir, name + ".png");
        if (!File.Exists(path)) { cache[name] = null; return null; }
        try { cache[name] = new Bitmap(path); }
        catch { cache[name] = null; }
        return cache[name];
    }

    // 以指定颜色渲染位图（保留 alpha）
    static Bitmap Tinted(Bitmap src, Color tint)
    {
        if (src == null) return null;
        var key = src.GetHashCode() + "_" + tint.ToArgb();
        if (cache.ContainsKey(key)) return cache[key];
        var bmp = new Bitmap(src.Width, src.Height);
        using (var g = Graphics.FromImage(bmp))
        using (var ia = new ImageAttributes())
        {
            float r = tint.R / 255f, gg = tint.G / 255f, b = tint.B / 255f;
            var cm = new ColorMatrix(new float[][] {
                new float[] { 0, 0, 0, 0, 0 },
                new float[] { 0, 0, 0, 0, 0 },
                new float[] { 0, 0, 0, 0, 0 },
                new float[] { 0, 0, 0, 1, 0 },
                new float[] { r, gg, b, 0, 1 }
            });
            ia.SetColorMatrix(cm);
            g.DrawImage(src, new Rectangle(0, 0, src.Width, src.Height),
                0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
        }
        cache[key] = bmp;
        return bmp;
    }

    static void DrawImage(Graphics g, string name, RectangleF r, Color tint)
    {
        var src = Load(name);
        if (src == null) return;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        // 如果调用方指定了非白色且不是自然色，尝试 tint；否则直接画
        if (tint == Color.White)
        {
            var tb = Tinted(src, Color.White);
            if (tb != null) g.DrawImage(tb, r);
        }
        else
        {
            g.DrawImage(src, r);
        }
    }

    static void Prep(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
    }

    // ═══════════════ 播放控制 ═══════════════

    public static void Play(Graphics g, RectangleF r, Color c)
    {
        Prep(g); DrawImage(g, "play", r, c);
    }

    public static void Pause(Graphics g, RectangleF r, Color c)
    {
        Prep(g); DrawImage(g, "pause", r, c);
    }

    public static void Loop(Graphics g, RectangleF r, Color c)
    {
        Prep(g); DrawImage(g, "loop", r, c);
    }

    public static void Reset(Graphics g, RectangleF r, Color c)
    {
        Prep(g); DrawImage(g, "reset", r, c);
    }

    public static void ResetDefault(Graphics g, RectangleF r, Color c)
    {
        Prep(g); DrawImage(g, "reset-default", r, c);
    }

    // ═══════════════ 通用操作 ═══════════════

    public static void Check(Graphics g, RectangleF r, Color c)
    {
        Prep(g); DrawImage(g, "check", r, c);
    }

    public static void Close(Graphics g, RectangleF r, Color c)
    {
        Prep(g); DrawImage(g, "close", r, c);
    }

    public static void Plus(Graphics g, RectangleF r, Color c)
    {
        Prep(g); DrawImage(g, "plus", r, c);
    }

    public static void Record(Graphics g, RectangleF r, Color c)
    {
        Prep(g); DrawImage(g, "record", r, c);
    }

    public static void RecordHollow(Graphics g, RectangleF r, Color c)
    {
        Prep(g); DrawImage(g, "record-hollow", r, c);
    }

    public static void List(Graphics g, RectangleF r, Color c)
    {
        Prep(g); DrawImage(g, "list", r, c);
    }

    public static void Save(Graphics g, RectangleF r, Color c)
    {
        Prep(g); DrawImage(g, "save", r, c);
    }

    public static void Undo(Graphics g, RectangleF r, Color c, bool redo)
    {
        Prep(g); DrawImage(g, redo ? "redo" : "undo", r, c);
    }

    public static void Chevron(Graphics g, RectangleF r, Color c, bool up)
    {
        Prep(g); DrawImage(g, up ? "chevron-up" : "chevron-down", r, c);
    }

    public static void Stop(Graphics g, RectangleF r, Color c)
    {
        Prep(g); DrawImage(g, "stop", r, c);
    }

    // ═══════════════ 行内操作 ═══════════════

    public static void Pin(Graphics g, RectangleF r, Color c)
    {
        Prep(g); DrawImage(g, "pin", r, c);
    }

    public static void Copy(Graphics g, RectangleF r, Color c)
    {
        Prep(g); DrawImage(g, "copy", r, c);
    }

    public static void Edit(Graphics g, RectangleF r, Color c)
    {
        Prep(g); DrawImage(g, "edit", r, c);
    }

    public static void Delete(Graphics g, RectangleF r, Color c)
    {
        Prep(g); DrawImage(g, "delete", r, c);
    }

    public static void Share(Graphics g, RectangleF r, Color c)
    {
        Prep(g);
        using (var pen = new Pen(c, Math.Max(1.4f, r.Width * 0.09f))) pen.StartCap = pen.EndCap = System.Drawing.Drawing2D.LineCap.Round;
        using (var pen = new Pen(c, Math.Max(1.4f, r.Width * 0.09f)))
        {
            float x = r.X, y = r.Y, w = r.Width, h = r.Height;
            g.DrawLine(pen, x + w * 0.12f, y + h * 0.52f, x + w * 0.82f, y + h * 0.52f);
            g.DrawLine(pen, x + w * 0.56f, y + h * 0.24f, x + w * 0.84f, y + h * 0.52f);
            g.DrawLine(pen, x + w * 0.56f, y + h * 0.80f, x + w * 0.84f, y + h * 0.52f);
            g.DrawArc(pen, x + w * 0.08f, y + h * 0.18f, w * 0.38f, h * 0.64f, 90f, 180f);
        }
    }

    public static void Import(Graphics g, RectangleF r, Color c)
    {
        Prep(g);
        using (var pen = new Pen(c, Math.Max(1.4f, r.Width * 0.09f)))
        {
            float x = r.X, y = r.Y, w = r.Width, h = r.Height;
            g.DrawLine(pen, x + w * 0.5f, y + h * 0.10f, x + w * 0.5f, y + h * 0.58f);
            g.DrawLine(pen, x + w * 0.28f, y + h * 0.38f, x + w * 0.5f, y + h * 0.60f);
            g.DrawLine(pen, x + w * 0.72f, y + h * 0.38f, x + w * 0.5f, y + h * 0.60f);
            g.DrawLine(pen, x + w * 0.18f, y + h * 0.72f, x + w * 0.18f, y + h * 0.90f);
            g.DrawLine(pen, x + w * 0.82f, y + h * 0.72f, x + w * 0.82f, y + h * 0.90f);
            g.DrawLine(pen, x + w * 0.18f, y + h * 0.90f, x + w * 0.82f, y + h * 0.90f);
        }
    }
    public static void Paw(Graphics g, RectangleF r, Color c)
    {
        Prep(g); DrawImage(g, "paw", r, c);
    }

    // ═══════════════ Picker ═══════════════

    public static void PickerShape(Graphics g, RectangleF r, Color c, string shape)
    {
        Prep(g); DrawImage(g, "picker-" + shape, r, c);
    }

    public static void PickerLine(Graphics g, RectangleF r, Color c, string style)
    {
        Prep(g); DrawImage(g, "picker-" + style, r, c);
    }
}


