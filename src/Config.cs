// 配置模型 + JSON 解析（.NET Framework 4.8，C# 5 语法）
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Web.Script.Serialization;

public enum ShapeType { Rect, RoundedRect, Ellipse, Polygon }

public class ShapeDef
{
    public ShapeType Type = ShapeType.Rect;
    public bool Relative = false;          // true 时 x/y/w/h 是 0~1 的屏幕比例
    public float X, Y, W, H, R;
    public PointF[] Points;                // polygon 用（相对坐标同样支持 Relative）
    public string RawType = "rect";
}

public class RingDef
{
    public bool Enabled = false;
    public Color Color = Color.FromArgb(253, 245, 200);
    public float Width = 2f;
    public float Glow = 12f;
    public float[] Dash = null;
    public bool Animated = true;
    public string Style = "solid";   // solid / dashed / dotted
}

public class TextDef
{
    public string Content = "";
    public string Position = "auto";       // auto / above / below / left / right
    public float Gap = 14f;
    public Color Color = Color.FromArgb(248, 250, 252);
    public Color Background = Color.FromArgb(242, 168, 204);
    public int BackgroundAlpha = 235;
    public Color Border = Color.FromArgb(70, 255, 255, 255);
    public float FontSize = 16f;
    public bool Bold = true;
    public string FontName = "Microsoft YaHei";
    public float PaddingX = 14f;
    public float PaddingY = 10f;
    public float MaxWidth = 460f;
    public float Radius = 10f;
    public string Align = "center";        // start / center / end（气泡相对高亮框的对齐方式）
}

public class BlinkDef
{
    public bool Enabled = true;
    public Color Color = Color.FromArgb(251, 191, 36);
    public int Period = 1100;
    public float MinAlpha = 0.28f;
    public float Radius = 5f;
    public string Position = "top-right";
    public float Halo = 2.4f;
}

public class SlideshowDef
{
    public List<string> Items = new List<string>();
    public int Interval = 1500;
}

public class FadeDef
{
    public float In = 260f;
    public float Out = 260f;
}

public class StepDef
{
    public string Id = "";
    public int At;
    public int Duration = 1000;
    public int Gap = 1000;                   // 与上一步之间的间隔（毫秒）；>=0 时 at 由它推算
    public bool AtExplicit;                // 配置文件里是否显式写了 at
    public string Screen = "all";          // all / primary / 0 / 1 / 2...
    public ShapeDef Shape = new ShapeDef();
    public float Padding = 8f;
    public int MaskAlpha = 168;
    public Color MaskColor = Color.FromArgb(6, 9, 15);
    public RingDef Ring = new RingDef();
    public TextDef Text = new TextDef();
    public BlinkDef Blink = new BlinkDef();
    public SlideshowDef Slideshow = new SlideshowDef();
    public FadeDef Fade = new FadeDef();
    public SoundDef Sound = null;          // null = 用全局 sound
}

public class Config
{
    public int StartDelay = 1000;
    public bool Loop = true;
    public SoundDef Sound = new SoundDef();
    public List<StepDef> Steps = new List<StepDef>();
    public List<DataPanel.DataRow> DataRows = new List<DataPanel.DataRow>();
    public bool HasDataRows = false;
    public int TotalDuration;
    public string Path = "";
    public string Error = "";

    public string PreviewOf(StepDef step)
    {
        if (step.Slideshow.Items.Count > 0) return step.Slideshow.Items[0];
        return step.Text.Content;
    }
}

public static class ConfigLoader
{
    public static Config Load(string path)
    {
        var cfg = new Config();
        cfg.Path = path;
        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (Exception ex)
        {
            cfg.Error = "读不到配置文件：" + ex.Message;
            return cfg;
        }

        text = StripLineComments(text);
        Dictionary<string, object> root;
        try
        {
            var ser = new JavaScriptSerializer();
            root = ser.Deserialize<Dictionary<string, object>>(text);
        }
        catch (Exception ex)
        {
            cfg.Error = "JSON 格式有错：" + ex.Message;
            return cfg;
        }
        if (root == null) { cfg.Error = "配置文件是空的"; return cfg; }

        try
        {
            cfg.StartDelay = GetInt(root, "startDelay", 1000);
            cfg.Loop = GetBool(root, "loop", true);
            var rootSound = GetDict(root, "sound");
            if (rootSound != null) cfg.Sound = ParseSound(rootSound, cfg.Sound);

            object stepsObj;
            if (!root.TryGetValue("steps", out stepsObj) || stepsObj == null)
            {
                cfg.Error = "缺少 steps 数组";
                return cfg;
            }
            // 注意：JavaScriptSerializer 把 JSON 数组解析成 ArrayList，不是 object[]
            var steps = stepsObj as System.Collections.IList;
            if (steps == null) { cfg.Error = "steps 必须是数组"; return cfg; }
            int index = 0;
            foreach (var item in steps)
            {
                var d = item as Dictionary<string, object>;
                if (d == null) { index++; continue; }
                cfg.Steps.Add(ParseStep(d, index));
                index++;
            }
            // 允许 0 步（用户删光喵步后保存/重新打开是合法状态）
        if (cfg.Steps == null) cfg.Steps = new List<StepDef>();

            // 喵数参数与卡片保存在同一个配置文件里，不再产生额外 .params 文件
            object dataObj;
            if (root.TryGetValue("dataRows", out dataObj) && dataObj != null)
            {
                var dataList = dataObj as System.Collections.IList;
                if (dataList != null)
                {
                    cfg.HasDataRows = true;
                    foreach (var item in dataList)
                    {
                        var d = item as Dictionary<string, object>;
                        if (d == null) continue;
                        var row = new DataPanel.DataRow();
                        row.Title = GetString(d, "title", "");
                        row.Param = GetString(d, "param", "");
                        cfg.DataRows.Add(row);
                    }
                }
            }

            // 没有写 at 的步骤：出现时刻 = 上一步出现时刻 + 上一步间隔
            int cursor = 0;
            foreach (var s in cfg.Steps)
            {
                // 新规则：显示时长不能大于间隔；录制固定出现时刻的步骤保持原设置不动
                if (!s.AtExplicit)
                {
                    if (s.Gap > 0 && s.Duration > s.Gap) s.Duration = s.Gap;
                    else if (s.Gap == 0 && s.Duration > 0) s.Gap = s.Duration; // 旧配置 gap=0 保留原显示时长
                }
                if (!s.AtExplicit) s.At = cursor;
                cursor = s.At + (s.Gap >= 0 ? s.Gap : s.Duration);
            }
        }
        catch (Exception ex)
        {
            cfg.Error = "配置内容有错：" + ex.Message;
            return cfg;
        }

        cfg.Steps.Sort(delegate (StepDef a, StepDef b) { return a.At.CompareTo(b.At); });
        int latest = 0;
        foreach (var s in cfg.Steps) latest = Math.Max(latest, s.At + s.Duration);
        cfg.TotalDuration = cfg.StartDelay + latest;
        return cfg;
    }

    // 允许整行以 // 开头的注释（方便新手加说明），其它内容保持原样
    static string StripLineComments(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var kept = new System.Text.StringBuilder();
        foreach (var line in lines)
        {
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("//")) continue;
            kept.AppendLine(line);
        }
        return kept.ToString();
    }

    static StepDef ParseStep(Dictionary<string, object> d, int index)
    {
        var step = new StepDef();
        step.Id = GetString(d, "id", "step-" + (index + 1));
        step.AtExplicit = d.ContainsKey("at");
        step.At = GetInt(d, "at", 0);
        step.Gap = GetInt(d, "gap", -1);
        step.Duration = Math.Max(1, GetInt(d, "duration", 1000));
        step.Screen = GetString(d, "screen", "all");
        step.Padding = GetFloat(d, "padding", 8f);
        step.MaskAlpha = (int)Math.Round(255 * GetFloat(d, "maskAlpha", 0.66f));
        step.MaskColor = GetColor(d, "maskColor", Color.FromArgb(6, 9, 15));
        var stepSound = GetDict(d, "sound");
        if (stepSound != null) step.Sound = ParseSound(stepSound, null);

        var shape = GetDict(d, "shape");
        if (shape != null)
        {
            step.Shape.RawType = GetString(shape, "type", "rect");
            step.Shape.Relative = GetBool(shape, "relative", false);
            step.Shape.X = GetFloat(shape, "x", 0f);
            step.Shape.Y = GetFloat(shape, "y", 0f);
            step.Shape.W = GetFloat(shape, "w", 100f);
            step.Shape.H = GetFloat(shape, "h", 100f);
            step.Shape.R = GetFloat(shape, "r", Math.Min(step.Shape.W, step.Shape.H) / 2f);
            switch (step.Shape.RawType.ToLowerInvariant())
            {
                case "circle": step.Shape.Type = ShapeType.Ellipse; break;
                case "ellipse": step.Shape.Type = ShapeType.Ellipse; break;
                case "rounded-rect": step.Shape.Type = ShapeType.RoundedRect; break;
                case "polygon": step.Shape.Type = ShapeType.Polygon; break;
                default: step.Shape.Type = ShapeType.Rect; break;
            }
            var pts = GetList(shape, "points");
            if (pts != null && pts.Count >= 3)
            {
                var list = new List<PointF>();
                foreach (var p in pts)
                {
                    var arr = p as System.Collections.IList;
                    if (arr != null && arr.Count >= 2)
                        list.Add(new PointF(ToFloat(arr[0]), ToFloat(arr[1])));
                }
                if (list.Count >= 3) { step.Shape.Points = list.ToArray(); step.Shape.Type = ShapeType.Polygon; }
            }
            if (step.Shape.Type == ShapeType.Polygon && (step.Shape.Points == null || step.Shape.Points.Length < 3))
                throw new Exception("第 " + (index + 1) + " 步的 polygon 需要至少 3 个 points");
        }

        var ring = GetDict(d, "ring");
        if (ring != null)
        {
            step.Ring.Enabled = GetBool(ring, "enabled", true);
            step.Ring.Color = GetColor(ring, "color", step.Ring.Color);
            step.Ring.Width = GetFloat(ring, "width", 2f);
            step.Ring.Glow = GetFloat(ring, "glow", 12f);
            step.Ring.Animated = GetBool(ring, "animated", true);
            step.Ring.Style = GetString(ring, "style", "").ToLowerInvariant();
            if (step.Ring.Style == "dashed") step.Ring.Dash = new float[] { 7f, 5f };
            else if (step.Ring.Style == "dotted") step.Ring.Dash = new float[] { 1.5f, 4f };
            else if (step.Ring.Style == "solid") step.Ring.Dash = null;
            else
            {
                step.Ring.Style = "solid";
                var dash = GetList(ring, "dash");
                if (dash != null && dash.Count > 0)
                {
                    var d2 = new List<float>();
                    foreach (var v in dash) d2.Add(ToFloat(v));
                    step.Ring.Dash = d2.ToArray();
                    step.Ring.Style = "custom";
                }
            }
        }
        else step.Ring.Enabled = false;

        var text = GetDict(d, "text");
        if (text != null)
        {
            step.Text.Content = GetString(text, "content", "");
            step.Text.Position = GetString(text, "position", "auto");
            step.Text.Gap = GetFloat(text, "gap", 14f);
            step.Text.Color = GetColor(text, "color", step.Text.Color);
            step.Text.Background = GetColor(text, "background", step.Text.Background);
            step.Text.BackgroundAlpha = (int)Math.Round(255 * GetFloat(text, "backgroundAlpha", 0.92f));
            step.Text.FontSize = GetFloat(text, "fontSize", 16f);
            step.Text.Bold = GetBool(text, "bold", true);
            step.Text.FontName = GetString(text, "fontName", "Microsoft YaHei");
            step.Text.PaddingX = GetFloat(text, "paddingX", 14f);
            step.Text.PaddingY = GetFloat(text, "paddingY", 10f);
            step.Text.MaxWidth = GetFloat(text, "maxWidth", 460f);
            step.Text.Radius = GetFloat(text, "radius", 10f);
            step.Text.Align = GetString(text, "align", "center");
        }

        var blink = GetDict(d, "blink");
        if (blink != null)
        {
            step.Blink.Enabled = GetBool(blink, "enabled", true);
            step.Blink.Color = GetColor(blink, "color", step.Blink.Color);
            step.Blink.Period = Math.Max(160, GetInt(blink, "period", 1100));
            step.Blink.MinAlpha = GetFloat(blink, "minAlpha", 0.28f);
            step.Blink.Radius = GetFloat(blink, "radius", 5f);
            step.Blink.Position = GetString(blink, "position", "top-right");
        }

        var slideshow = GetDict(d, "slideshow");
        if (slideshow != null)
        {
            var items = GetList(slideshow, "items");
            if (items != null)
                foreach (var it in items)
                    if (it != null) step.Slideshow.Items.Add(Convert.ToString(it));
            step.Slideshow.Interval = Math.Max(240, GetInt(slideshow, "interval", 1500));
        }

        var fade = GetDict(d, "fade");
        if (fade != null)
        {
            step.Fade.In = GetFloat(fade, "in", 260f);
            step.Fade.Out = GetFloat(fade, "out", 260f);
        }

        if (step.Text.Content.Length == 0 && step.Slideshow.Items.Count == 0)
            throw new Exception("第 " + (index + 1) + " 步既没有 text.content 也没有 slideshow.items，用户会看不到任何提示");

        return step;
    }

    static Dictionary<string, object> GetDict(Dictionary<string, object> d, string key)
    {
        object v;
        if (d != null && d.TryGetValue(key, out v)) return v as Dictionary<string, object>;
        return null;
    }

    static System.Collections.IList GetList(Dictionary<string, object> d, string key)
    {
        object v;
        if (d != null && d.TryGetValue(key, out v)) return v as System.Collections.IList;
        return null;
    }

    static string GetString(Dictionary<string, object> d, string key, string fallback)
    {
        object v;
        if (d != null && d.TryGetValue(key, out v) && v != null) return Convert.ToString(v);
        return fallback;
    }

    static float GetFloat(Dictionary<string, object> d, string key, float fallback)
    {
        object v;
        if (d != null && d.TryGetValue(key, out v) && v != null) return ToFloat(v);
        return fallback;
    }

    static int GetInt(Dictionary<string, object> d, string key, int fallback)
    {
        object v;
        if (d != null && d.TryGetValue(key, out v) && v != null) return (int)Math.Round(ToDouble(v));
        return fallback;
    }

    static bool GetBool(Dictionary<string, object> d, string key, bool fallback)
    {
        object v;
        if (d != null && d.TryGetValue(key, out v) && v != null)
        {
            if (v is bool) return (bool)v;
            return Convert.ToString(v).ToLowerInvariant() == "true";
        }
        return fallback;
    }

    static float ToFloat(object v)
    {
        return (float)ToDouble(v);
    }

    static double ToDouble(object v)
    {
        if (v is double) return (double)v;
        if (v is int) return (int)v;
        if (v is decimal) return (double)(decimal)v;
        if (v is long) return (long)v;
        double d;
        if (double.TryParse(Convert.ToString(v), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
        return 0;
    }

    static SoundDef ParseSound(Dictionary<string, object> d, SoundDef baseDef)
    {
        var s = new SoundDef();
        if (baseDef != null)
        {
            s.Enabled = baseDef.Enabled;
            s.File = baseDef.File;
            s.Freq = baseDef.Freq;
            s.DurationMs = baseDef.DurationMs;
            s.Volume = baseDef.Volume;
        }
        if (d == null) return s;
        s.Enabled = GetBool(d, "enabled", s.Enabled);
        s.File = GetString(d, "file", s.File);
        s.Freq = GetFloat(d, "freq", s.Freq);
        s.DurationMs = GetInt(d, "durationMs", s.DurationMs);
        s.Volume = GetInt(d, "volume", s.Volume);
        return s;
    }

    static Color GetColor(Dictionary<string, object> d, string key, Color fallback)
    {
        object v;
        if (d == null || !d.TryGetValue(key, out v) || v == null) return fallback;
        return ParseColor(Convert.ToString(v), fallback);
    }

    public static Color ParseColor(string s, Color fallback)
    {
        if (string.IsNullOrEmpty(s)) return fallback;
        s = s.Trim();
        if (s.StartsWith("#")) s = s.Substring(1);
        if (s.Length == 3)
            s = new string(new[] { s[0], s[0], s[1], s[1], s[2], s[2] });
        if (s.Length != 6) return fallback;
        int r, g, b;
        if (!int.TryParse(s.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r)) return fallback;
        if (!int.TryParse(s.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g)) return fallback;
        if (!int.TryParse(s.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b)) return fallback;
        return Color.FromArgb(r, g, b);
    }
}












