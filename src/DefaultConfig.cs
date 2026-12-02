// 恢复默认设置：内置一份干净的 4 步示例（不依赖磁盘上的文件）
using System.Drawing;
using System.IO;

public static class DefaultConfig
{
    public static Config Build()
    {
        // 以用户当前编辑保存的 spotlight.json 作为默认配置；无效时回退到内置示例
        try
        {
            string snapshot = Path.Combine(Program.ExeDir(), "config", "spotlight.json");
            if (File.Exists(snapshot))
            {
                var saved = ConfigLoader.Load(snapshot);
                if (saved != null && saved.Steps != null && saved.Steps.Count > 0 && string.IsNullOrEmpty(saved.Error))
                    return saved;
            }
        }
        catch { }

        var cfg = new Config();
        cfg.StartDelay = 1000;
        cfg.Loop = true;
        cfg.Sound = new SoundDef { Enabled = true, File = "", Freq = 880, DurationMs = 120, Volume = 45 };

        cfg.Steps.Add(MakeStep("open-settings", 0, 3400,
            new ShapeDef { Relative = true, Type = ShapeType.Rect, RawType = "rect", X = 0.925f, Y = 0.035f, W = 0.036f, H = 0.064f },
            8, 0.66f, Color.FromArgb(6, 9, 15), Color.FromArgb(242, 168, 204), 0.5f, 16f,
            "① 点击右上角齿轮，打开「偏好设置」", "auto", 16f, true, 0f,
            null, false, Color.FromArgb(251, 191, 36), 1200));

        cfg.Steps.Add(MakeStep("switch-tab", 0, 3200,
            new ShapeDef { Relative = true, Type = ShapeType.Rect, RawType = "rect", X = 0.03f, Y = 0.36f, W = 0.19f, H = 0.075f },
            8, 0.58f, Color.FromArgb(6, 9, 15), Color.FromArgb(232, 137, 190), 0.5f, 12f,
            "② 切换到「通知」标签页", "below", 18f, false, 0f,
            null, false, Color.Empty, 1100));

        cfg.Steps.Add(MakeStep("enable-focus", 0, 4400,
            new ShapeDef { Relative = true, Type = ShapeType.Rect, RawType = "rect", X = 0.43f, Y = 0.29f, W = 0.15f, H = 0.11f },
            12, 0.7f, Color.FromArgb(9, 7, 20), Color.FromArgb(247, 185, 212), 0.5f, 18f,
            "③ 打开「专注模式」开关", "above", 18f, true, 0f,
            null, false, Color.FromArgb(251, 191, 36), 1000));

        cfg.Steps.Add(MakeStep("start-demo", 0, 3600,
            new ShapeDef { Relative = true, Type = ShapeType.Rect, RawType = "rect", X = 0.72f, Y = 0.79f, W = 0.2f, H = 0.1f },
            8, 0.66f, Color.FromArgb(6, 9, 15), Color.FromArgb(217, 107, 166), 0.5f, 16f,
            "④ 点击「开始演示」，跟着高亮走一遍", "above", 16f, true, 0f,
            null, false, Color.FromArgb(217, 107, 166), 900));

        int cursor = 0;
        int latest = 0;
        foreach (var s in cfg.Steps)
        {
            if (s.Gap > 0 && s.Duration > s.Gap) s.Duration = s.Gap;
            else if (s.Gap == 0 && s.Duration > 0) s.Gap = s.Duration;
            s.At = cursor;
            cursor = s.At + (s.Gap < 0 ? s.Duration : s.Gap);
            latest = System.Math.Max(latest, s.At + s.Duration);
        }
        cfg.TotalDuration = cfg.StartDelay + latest;
        return cfg;
    }

    static StepDef MakeStep(string id, int gap, int duration, ShapeDef shape, float padding, float maskAlpha,
        Color maskColor, Color ringColor, float ringWidth, float glow,
        string text, string position, float textGap, bool blink, float blinkMin,
        float[] dash, bool blinkOn, Color blinkColor, int blinkPeriod)
    {
        var s = new StepDef();
        s.Id = id;
        s.Gap = gap;
        s.Duration = duration;
        s.AtExplicit = false;
        s.Shape = shape;
        s.Padding = padding;
        s.MaskAlpha = (int)System.Math.Round(255 * maskAlpha);
        s.MaskColor = maskColor;
        s.Ring = new RingDef
        {
            Enabled = true,
            Color = ringColor,
            Width = ringWidth,
            Glow = glow,
            Dash = dash,
            Style = "solid",
            Animated = true
        };
        s.Text = new TextDef
        {
            Content = text,
            Position = position,
            Gap = textGap,
            Color = Color.FromArgb(248, 250, 252),
            Background = Color.FromArgb(242, 168, 204),
            BackgroundAlpha = 235,
            FontSize = 16f,
            Bold = true,
            MaxWidth = 460f,
            Align = "center"
        };
        s.Blink = new BlinkDef
        {
            Enabled = blink,
            Color = blinkColor,
            Period = blinkPeriod,
            MinAlpha = 0.28f,
            Radius = 5f,
            Position = "top-right"
        };
        s.Slideshow = new SlideshowDef();

        s.Fade = new FadeDef { In = 240f, Out = 260f };
        return s;
    }
}










