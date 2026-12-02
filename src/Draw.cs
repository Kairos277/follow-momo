// 绘制层：全屏半暗遮罩 + 挖洞 + 描边 + 文字气泡 + 闪烁灯
// relative 模式（shape.relative = true）下，所有尺寸按屏幕高度自动缩放，1080p 为基准
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

public static class Draw
{
    public static float UiScale(ShapeDef shape, Rectangle screen)
    {
        if (shape == null || !shape.Relative) return 1f;
        float k = screen.Height / 1080f;
        return Math.Max(0.75f, Math.Min(2.2f, k));
    }

    public static float PadOf(StepDef step, Rectangle screen)
    {
        return step.Padding * UiScale(step.Shape, screen);
    }

    public static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float rad = Math.Max(0, Math.Min(radius, Math.Min(r.Width, r.Height) / 2f));
        if (rad <= 0.1f) { p.AddRectangle(r); return p; }
        float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static float ScaleX(ShapeDef shape, float value, Rectangle screen)
    {
        return shape.Relative ? value * screen.Width : value;
    }

    public static float ScaleY(ShapeDef shape, float value, Rectangle screen)
    {
        return shape.Relative ? value * screen.Height : value;
    }

    public static RectangleF HoleRect(ShapeDef shape, Rectangle screen, float pad)
    {
        float x = ScaleX(shape, shape.X, screen) - pad;
        float y = ScaleY(shape, shape.Y, screen) - pad;
        float w = ScaleX(shape, shape.W, screen) + pad * 2;
        float h = ScaleY(shape, shape.H, screen) + pad * 2;
        return new RectangleF(x, y, w, h);
    }

    public static GraphicsPath ShapePath(ShapeDef shape, RectangleF r)
    {
        var p = new GraphicsPath();
        switch (shape.Type)
        {
            case ShapeType.Ellipse:
                p.AddEllipse(r);
                break;
            case ShapeType.RoundedRect:
                {
                    float rad;
                    if (shape.Relative)
                    {
                        // relative 模式下 r 是「占短边半径的比例」的平方根概念，直接按屏幕缩放
                        rad = shape.R * Math.Min(r.Width, r.Height);
                    }
                    else rad = shape.R;
                    if (rad <= 0) rad = Math.Min(r.Width, r.Height) / 2f;
                    p = RoundedRect(r, rad);
                    break;
                }
            case ShapeType.Polygon:
                p.AddPolygon(shape.Points);
                break;
            default:
                p.AddRectangle(r);
                break;
        }
        return p;
    }

    static GraphicsPath PolygonOnScreen(ShapeDef shape, Rectangle screen)
    {
        var pts = shape.Points;
        var off = new PointF[pts.Length];
        for (int i = 0; i < pts.Length; i++)
            off[i] = new PointF(ScaleX(shape, pts[i].X, screen), ScaleY(shape, pts[i].Y, screen));
        var p = new GraphicsPath();
        p.AddPolygon(off);
        return p;
    }

    public static void RenderFrame(Bitmap frame, Rectangle screen, List<ActiveState> states, bool interactive)
    {
        using (var g = Graphics.FromImage(frame))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            if (states.Count > 0)
            {
                // 1) 遮罩：整屏矩形（向外多画 4px，避免边缘抗锯齿露出桌面）+ 每步一个孔
                float strength = 0f;
                Color maskColor = Color.FromArgb(6, 9, 15);
                foreach (var s in states)
                {
                    float a = (s.Step.MaskAlpha / 255f) * s.Alpha;
                    if (a > strength) { strength = a; maskColor = s.Step.MaskColor; }
                }
                if (strength > 0.001f)
                {
                    var maskPath = new GraphicsPath(FillMode.Alternate);
                    maskPath.AddRectangle(new RectangleF(-4, -4, frame.Width + 8, frame.Height + 8));
                    foreach (var s in states)
                    {
                        if (s.Step.Shape.Type == ShapeType.Polygon)
                        {
                            maskPath.AddPath(PolygonOnScreen(s.Step.Shape, screen), false);
                        }
                        else
                        {
                            var hole = HoleRect(s.Step.Shape, screen, PadOf(s.Step, screen));
                            maskPath.AddPath(ShapePath(s.Step.Shape, hole), false);
                        }
                    }
                    using (var brush = new SolidBrush(Color.FromArgb((int)Math.Round(strength * 255), maskColor)))
                        g.FillPath(brush, maskPath);
                    maskPath.Dispose();
                }

                // 2) 描边（含发光/蚂蚁线）
                foreach (var s in states) DrawRing(g, s, screen);

                // 3) 文字气泡（闪烁灯已改为描边闪烁，不再画小灯）
                foreach (var s in states) DrawLabel(g, s, screen);
            }

            if (interactive) DrawInteractiveHint(g, frame.Width, frame.Height);
        }
    }

    static GraphicsPath RingPath(ActiveState s, Rectangle screen)
    {
        if (s.Step.Shape.Type == ShapeType.Polygon) return PolygonOnScreen(s.Step.Shape, screen);
        return ShapePath(s.Step.Shape, HoleRect(s.Step.Shape, screen, PadOf(s.Step, screen)));
    }

    static void DrawRing(Graphics g, ActiveState s, Rectangle screen)
    {
        var ring = s.Step.Ring;
        if (!ring.Enabled || ring.Width <= 0) return;
        float k = UiScale(s.Step.Shape, screen);
        float pad = PadOf(s.Step, screen);
        using (var holePath = ShapePath(s.Step.Shape, HoleRect(s.Step.Shape, screen, pad)))
        {
            // 描边向外偏移半个线宽：贴边但不侵占孔洞内部，孔里才是真的干净透明
            var ringPath = s.Step.Shape.Type == ShapeType.Polygon
                ? PolygonOnScreen(s.Step.Shape, screen)
                : ShapePath(s.Step.Shape, HoleRect(s.Step.Shape, screen, pad + ring.Width * k / 2f));

            int alpha = (int)Math.Round(255 * s.Alpha * (s.Step.Blink.Enabled ? s.BlinkAlpha : 1f));
            if (ring.Glow > 0)
            {
                // 发光只画在孔外：用 Exclude 剪掉孔洞区域，避免把孔内染绿
                g.SetClip(holePath, CombineMode.Exclude);
                for (int i = 3; i >= 1; i--)
                {
                    int a = (int)(alpha * (0.055f * i));
                    using (var glowPen = new Pen(Color.FromArgb(a, ring.Color), (ring.Width + ring.Glow * 2f * i / 3f) * k))
                    {
                        glowPen.LineJoin = LineJoin.Round;
                        g.DrawPath(glowPen, ringPath);
                    }
                }
                g.ResetClip();
            }
            using (var pen = new Pen(Color.FromArgb(alpha, ring.Color), ring.Width * k))
            {
                pen.LineJoin = LineJoin.Round;
                if (ring.Dash != null && ring.Dash.Length > 0)
                {
                    pen.DashPattern = ring.Dash;
                    if (ring.Animated) pen.DashOffset = (float)((-s.Elapsed / 1000.0) * 40.0) % 1000f;
                }
                g.DrawPath(pen, ringPath);
            }
        }
    }

    static void DrawBlink(Graphics g, ActiveState s, Rectangle screen)
    {
        var blink = s.Step.Blink;
        if (!blink.Enabled) return;
        float k = UiScale(s.Step.Shape, screen);
        var rect = HoleRect(s.Step.Shape, screen, PadOf(s.Step, screen));
        float cx, cy;
        switch (blink.Position)
        {
            case "top-left": cx = rect.X; cy = rect.Y; break;
            case "bottom-right": cx = rect.Right; cy = rect.Bottom; break;
            case "bottom-left": cx = rect.X; cy = rect.Bottom; break;
            case "center": cx = rect.X + rect.Width / 2; cy = rect.Y + rect.Height / 2; break;
            default: cx = rect.Right; cy = rect.Y; break;
        }
        float radius = blink.Radius * k;
        float pad = radius + 6 * k;
        cx = Math.Min(Math.Max(cx, pad), screen.Width - pad);
        cy = Math.Min(Math.Max(cy, pad), screen.Height - pad);

        float alpha = s.Alpha;
        float haloR = radius * (1 + blink.Halo * s.Pulse);
        using (var b = new SolidBrush(Color.FromArgb((int)Math.Round(255 * alpha * (1 - s.Pulse) * 0.55f), blink.Color)))
            g.FillEllipse(b, cx - haloR, cy - haloR, haloR * 2, haloR * 2);
        float r = radius * 1.6f;
        using (var b = new SolidBrush(Color.FromArgb((int)Math.Round(255 * alpha * s.BlinkAlpha), blink.Color)))
            g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2);
        float r2 = radius * 0.55f;
        using (var b = new SolidBrush(Color.FromArgb((int)Math.Round(255 * alpha * s.BlinkAlpha * 0.9f), Color.White)))
            g.FillEllipse(b, cx - r2 - 1, cy - r2 - 1, r2 * 2, r2 * 2);
    }

    static void DrawLabel(Graphics g, ActiveState s, Rectangle screen)
    {
        var t = s.Step.Text;
        string content = s.Text;
        if (string.IsNullOrEmpty(content)) return;
        float k = UiScale(s.Step.Shape, screen);
        float fontSize = t.FontSize * k;
        float padX = t.PaddingX * k;
        float padY = t.PaddingY * k;
        float maxWidth = t.MaxWidth * k;

        using (var font = new Font(t.FontName, fontSize, t.Bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
        {
            float maxContent = Math.Max(40, maxWidth - padX * 2);
            var lines = WrapLines(g, content, font, maxContent);
            float lineHeight = fontSize * 1.45f;
            float measuredWidth = 0;
            foreach (var line in lines) measuredWidth = Math.Max(measuredWidth, g.MeasureString(line, font).Width);
            float boxW = Math.Min((float)Math.Ceiling(measuredWidth) + padX * 2, maxWidth);
            float boxH = (float)Math.Ceiling(lines.Count * lineHeight) + padY * 2;

            var rect = HoleRect(s.Step.Shape, screen, PadOf(s.Step, screen));
            var bounds = new RectangleF(0, 0, screen.Width, screen.Height);
            var box = LayoutBox(rect, boxW, boxH, t, bounds, k);

            int alpha = (int)Math.Round(255 * s.Alpha);
            using (var path = RoundedRect(box, t.Radius * k))
            {
                using (var bg = new SolidBrush(Color.FromArgb((int)Math.Round(t.BackgroundAlpha * s.Alpha), t.Background)))
                    g.FillPath(bg, path);
                using (var pen = new Pen(Color.FromArgb((int)Math.Round(60 * s.Alpha), t.Border.R, t.Border.G, t.Border.B), 1f * k))
                    g.DrawPath(pen, path);
            }
            using (var brush = new SolidBrush(Color.FromArgb(alpha, t.Color)))
            {
                float x = box.X + padX;
                float y = box.Y + padY;
                for (int i = 0; i < lines.Count; i++)
                    g.DrawString(lines[i], font, brush, x, y + i * lineHeight);
            }
        }
    }

    static RectangleF LayoutBox(RectangleF anchor, float w, float h, TextDef t, RectangleF bounds, float k)
    {
        float gap = t.Gap * k;
        float margin = 8f * k;
        var order = t.Position == "auto" ? new[] { "below", "above", "right", "left" } : new[] { t.Position };
        RectangleF result = RectangleF.Empty;
        bool found = false;
        foreach (var pos in order)
        {
            float x, y;
            string place = pos == "auto" ? "below" : pos;
            if (place == "below") { x = anchor.X + (anchor.Width - w) / 2f; y = anchor.Bottom + gap; }
            else if (place == "above") { x = anchor.X + (anchor.Width - w) / 2f; y = anchor.Y - gap - h; }
            else if (place == "right") { x = anchor.Right + gap; y = anchor.Y + (anchor.Height - h) / 2f; }
            else { x = anchor.X - gap - w; y = anchor.Y + (anchor.Height - h) / 2f; }

            if (t.Align == "start") x = anchor.X;
            else if (t.Align == "end") x = anchor.Right - w;

            if (x >= margin && y >= margin && x + w <= bounds.Width - margin && y + h <= bounds.Height - margin)
            {
                result = new RectangleF(x, y, w, h);
                found = true;
                break;
            }
            if (!found) result = new RectangleF(x, y, w, h);
        }
        float cx = Math.Min(Math.Max(result.X, margin), Math.Max(margin, bounds.Width - w - margin));
        float cy = Math.Min(Math.Max(result.Y, margin), Math.Max(margin, bounds.Height - h - margin));
        return new RectangleF(cx, cy, w, h);
    }

    static List<string> WrapLines(Graphics g, string text, Font font, float maxWidth)
    {
        var lines = new List<string>();
        if (string.IsNullOrEmpty(text)) return lines;
        var tokens = System.Text.RegularExpressions.Regex.Split(text, "(\\s+)");
        string line = "";
        foreach (var token in tokens)
        {
            if (token.Length == 0) continue;
            if (System.Text.RegularExpressions.Regex.IsMatch(token, "^\\s+$"))
            {
                if (line.Length > 0) line += " ";
                continue;
            }
            string candidate = line + token;
            if (g.MeasureString(candidate, font).Width <= maxWidth) { line = candidate; continue; }
            if (line.Length > 0) { lines.Add(line.TrimEnd()); line = ""; }
            if (g.MeasureString(token, font).Width <= maxWidth) { line = token; continue; }
            foreach (char ch in token)
            {
                string cand = line + ch;
                if (line.Length > 0 && g.MeasureString(cand, font).Width > maxWidth)
                {
                    lines.Add(line);
                    line = "";
                    cand = ch.ToString();
                }
                line = cand;
            }
        }
        if (line.Length > 0) lines.Add(line.TrimEnd());
        if (lines.Count == 0) lines.Add(text);
        return lines;
    }

    static void DrawInteractiveHint(Graphics g, int width, int height)
    {
        string message = "交互模式：按 Esc 退出 · Ctrl+Shift+Alt+R 重新播放";
        using (var font = new Font("Microsoft YaHei", 13f, FontStyle.Regular, GraphicsUnit.Pixel))
        {
            var size = g.MeasureString(message, font);
            float w = size.Width + 28, h = 34;
            float x = (width - w) / 2f, y = height - h - 28;
            using (var path = RoundedRect(new RectangleF(x, y, w, h), h / 2))
            {
                using (var bg = new SolidBrush(Color.FromArgb(235, 15, 23, 42))) g.FillPath(bg, path);
                using (var pen = new Pen(Color.FromArgb(90, 148, 163, 184), 1f)) g.DrawPath(pen, path);
            }
            using (var brush = new SolidBrush(Color.FromArgb(226, 232, 240)))
                g.DrawString(message, font, brush, x + 14, y + 8);
        }
    }
}

