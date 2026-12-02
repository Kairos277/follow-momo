// PNG 图标库：从 exe 同目录 icons 文件夹加载
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

public static class IconBank
{
    static readonly Dictionary<string, Bitmap> cache = new Dictionary<string, Bitmap>();

    public static string Dir
    {
        get
        {
            string d = Path.Combine(Application.StartupPath, "icons");
            if (Directory.Exists(d)) return d;
            return Path.Combine(Application.StartupPath, "src", "icons");
        }
    }

    public static Bitmap Load(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        Bitmap bmp;
        if (cache.TryGetValue(name, out bmp)) return bmp;
        try
        {
            string f = Path.Combine(Dir, name + ".png");
            if (!File.Exists(f)) return null;
            bmp = new Bitmap(f);
            cache[name] = bmp;
            return bmp;
        }
        catch { return null; }
    }

    public static void Draw(Graphics g, string name, RectangleF r)
    {
        var bmp = Load(name);
        if (bmp == null) return;
        var old = g.InterpolationMode;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(bmp, r);
        g.InterpolationMode = old;
    }

    public static void Draw(Graphics g, string name, int x, int y, int w, int h)
    {
        Draw(g, name, new RectangleF(x, y, w, h));
    }

    public static void DrawWhite(Graphics g, string name, RectangleF r)
    {
        var bmp = Load(name);
        if (bmp == null) return;
        var cm = new System.Drawing.Imaging.ColorMatrix(new float[][]
        {
            new float[] { 0, 0, 0, 0, 0 },
            new float[] { 0, 0, 0, 0, 0 },
            new float[] { 0, 0, 0, 0, 0 },
            new float[] { 0, 0, 0, 1, 0 },
            new float[] { 1, 1, 1, 0, 1 }
        });
        using (var ia = new System.Drawing.Imaging.ImageAttributes())
        {
            ia.SetColorMatrix(cm, System.Drawing.Imaging.ColorMatrixFlag.Default, System.Drawing.Imaging.ColorAdjustType.Bitmap);
            g.DrawImage(bmp, new Rectangle((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height), 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, ia);
        }
    }
    public static void Draw(Graphics g, string name, RectangleF r, float opacity)
    {
        var bmp = Load(name);
        if (bmp == null) return;
        var old = g.InterpolationMode;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        if (opacity >= 1f)
        {
            g.DrawImage(bmp, r);
        }
        else
        {
            var cm = new System.Drawing.Imaging.ColorMatrix();
            cm.Matrix33 = opacity;
            using (var ia = new System.Drawing.Imaging.ImageAttributes())
            {
                ia.SetColorMatrix(cm, System.Drawing.Imaging.ColorMatrixFlag.Default, System.Drawing.Imaging.ColorAdjustType.Bitmap);
                g.DrawImage(bmp, new Rectangle((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height),
                    0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, ia);
            }
        }
        g.InterpolationMode = old;
    }
}

