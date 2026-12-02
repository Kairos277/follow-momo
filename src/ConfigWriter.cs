// 把配置写回 JSON（面板编辑器保存时用，写之前会备份原文件为 .bak）
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;

public static class ConfigWriter
{
    public static void Save(Config config, string path)
    {
        string text = Build(config);
        if (File.Exists(path))
        {
            try { File.Copy(path, path + ".bak", true); } catch { }
        }
        File.WriteAllText(path, text, new UTF8Encoding(true));
    }

    static string Num(float v)
    {
        return v.ToString("0.###", CultureInfo.InvariantCulture);
    }

    static string Q(string s)
    {
        if (s == null) s = "";
        var sb = new StringBuilder();
        sb.Append('"');
        foreach (char c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 32) sb.Append("\\u" + ((int)c).ToString("x4"));
                    else sb.Append(c);
                    break;
            }
        }
        sb.Append('"');
        return sb.ToString();
    }

    static string ColorHex(Color c)
    {
        return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
    }

    static string Build(Config c)
    {
        var sb = new StringBuilder();
        sb.AppendLine("// 本文件由「跟喵走」面板自动保存；原文件已备份为 spotlight.json.bak");
        sb.AppendLine("// 也可以直接用记事本改：以 // 开头的整行会被忽略。");
        sb.AppendLine("{");
        sb.AppendLine("  \"startDelay\": " + c.StartDelay + ",");
        sb.AppendLine("  \"loop\": " + (c.Loop ? "true" : "false") + ",");
        if (c.Sound != null) sb.AppendLine("  \"sound\": " + Sound(c.Sound, "  ") + ",");
        sb.AppendLine("  \"steps\": [");
        for (int i = 0; i < c.Steps.Count; i++)
        {
            var s = c.Steps[i];
            sb.AppendLine("    {");
            sb.AppendLine("      \"id\": " + Q(s.Id) + ",");
            if (s.Gap >= 0) sb.AppendLine("      \"gap\": " + s.Gap + ",");
            // 录制等场景会显式固定每个喵步的出现时刻，避免被 gap 重排覆盖
            if (s.AtExplicit || s.Gap < 0) sb.AppendLine("      \"at\": " + s.At + ",");
            sb.AppendLine("      \"duration\": " + s.Duration + ",");
            if (!string.IsNullOrEmpty(s.Screen) && s.Screen != "all") sb.AppendLine("      \"screen\": " + Q(s.Screen) + ",");
            sb.AppendLine("      \"shape\": " + Shape(s.Shape) + ",");
            sb.AppendLine("      \"padding\": " + Num(s.Padding) + ",");
            sb.AppendLine("      \"maskAlpha\": " + Num(s.MaskAlpha / 255f) + ",");
            sb.AppendLine("      \"maskColor\": " + Q(ColorHex(s.MaskColor)) + ",");
            sb.AppendLine("      \"ring\": " + Ring(s.Ring) + ",");
            sb.AppendLine("      \"text\": " + Text(s.Text) + ",");
            sb.AppendLine("      \"blink\": " + Blink(s.Blink) + ",");
            sb.AppendLine("      \"slideshow\": " + Slideshow(s.Slideshow) + ",");
            if (s.Sound != null) sb.AppendLine("      \"sound\": " + Sound(s.Sound, "      ") + ",");
            sb.AppendLine("      \"fade\": { \"in\": " + Num(s.Fade.In) + ", \"out\": " + Num(s.Fade.Out) + " }");
            sb.AppendLine("    }" + (i < c.Steps.Count - 1 ? "," : ""));
        }
        sb.AppendLine("  ],");
        sb.AppendLine("  \"dataRows\": [");
        if (c.DataRows != null)
        {
            for (int i = 0; i < c.DataRows.Count; i++)
            {
                var r = c.DataRows[i];
                sb.AppendLine("    { \"title\": " + Q(r.Title) + ", \"param\": " + Q(r.Param) + " }" +
                    (i < c.DataRows.Count - 1 ? "," : ""));
            }
        }
        sb.AppendLine("  ]");
        sb.AppendLine("}");
        return sb.ToString();
    }

    static string Sound(SoundDef s, string indent)
    {
        return "{ \"enabled\": " + (s.Enabled ? "true" : "false") + ", \"file\": " + Q(s.File) +
               ", \"freq\": " + Num(s.Freq) + ", \"durationMs\": " + s.DurationMs + ", \"volume\": " + s.Volume + " }";
    }

    static string Shape(ShapeDef s)
    {
        string type = s.RawType;
        if (string.IsNullOrEmpty(type)) type = s.Type == ShapeType.Ellipse ? "circle" : (s.Type == ShapeType.RoundedRect ? "rounded-rect" : "rect");
        var sb = new StringBuilder();
        sb.Append("{ \"type\": " + Q(type) + ", \"relative\": " + (s.Relative ? "true" : "false"));
        if (s.Type == ShapeType.Polygon && s.Points != null && s.Points.Length >= 3)
        {
            sb.Append(", \"points\": [");
            for (int i = 0; i < s.Points.Length; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append("[" + Num(s.Points[i].X) + ", " + Num(s.Points[i].Y) + "]");
            }
            sb.Append("]");
        }
        else
        {
            sb.Append(", \"x\": " + Num(s.X) + ", \"y\": " + Num(s.Y));
            sb.Append(", \"w\": " + Num(s.W) + ", \"h\": " + Num(s.H));
            if (s.Type == ShapeType.RoundedRect) sb.Append(", \"r\": " + Num(s.R));
        }
        sb.Append(" }");
        return sb.ToString();
    }

    static string Ring(RingDef r)
    {
        var sb = new StringBuilder();
        sb.Append("{ \"enabled\": " + (r.Enabled ? "true" : "false"));
        sb.Append(", \"color\": " + Q(ColorHex(r.Color)));
        sb.Append(", \"width\": " + Num(r.Width) + ", \"glow\": " + Num(r.Glow));
        sb.Append(", \"style\": " + Q(string.IsNullOrEmpty(r.Style) ? "solid" : r.Style));
        sb.Append(" }");
        return sb.ToString();
    }

    static string Text(TextDef t)
    {
        return "{ \"content\": " + Q(t.Content) + ", \"position\": " + Q(t.Position) +
               ", \"gap\": " + Num(t.Gap) + ", \"fontSize\": " + Num(t.FontSize) +
               ", \"color\": " + Q(ColorHex(t.Color)) + ", \"background\": " + Q(ColorHex(t.Background)) +
               ", \"backgroundAlpha\": " + Num(t.BackgroundAlpha / 255f) +
               ", \"maxWidth\": " + Num(t.MaxWidth) + ", \"align\": " + Q(t.Align) + " }";
    }

    static string Blink(BlinkDef b)
    {
        return "{ \"enabled\": " + (b.Enabled ? "true" : "false") + ", \"color\": " + Q(ColorHex(b.Color)) +
               ", \"period\": " + b.Period + ", \"minAlpha\": " + Num(b.MinAlpha) + ", \"radius\": " + Num(b.Radius) +
               ", \"position\": " + Q(b.Position) + " }";
    }

    static string Slideshow(SlideshowDef s)
    {
        var sb = new StringBuilder();
        sb.Append("{ \"items\": [");
        for (int i = 0; i < s.Items.Count; i++)
        {
            if (i > 0) sb.Append(", ");
            sb.Append(Q(s.Items[i]));
        }
        sb.Append("], \"interval\": " + s.Interval + " }");
        return sb.ToString();
    }
}




