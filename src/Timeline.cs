// 时间线调度：纯计算，不碰界面
using System;
using System.Collections.Generic;

public class ActiveState
{
    public StepDef Step;
    public int Index;
    public double Elapsed;
    public float Alpha;
    public float BlinkAlpha;
    public float Pulse;
    public string Text;
}

public class Timeline
{
    public Config Config;
    public int TotalDuration { get { return Config.TotalDuration; } }
    public List<StepDef> Steps { get { return Config.Steps; } }

    public Timeline(Config config)
    {
        Config = config;
    }

    public List<ActiveState> StatesAt(double t)
    {
        var result = new List<ActiveState>();
        double rel = t - Config.StartDelay;
        if (rel < 0) return result;
        for (int i = 0; i < Config.Steps.Count; i++)
        {
            var step = Config.Steps[i];
            double elapsed = rel - step.At;
            if (elapsed < 0 || elapsed >= step.Duration) continue;
            var state = new ActiveState();
            state.Step = step;
            state.Index = i;
            state.Elapsed = elapsed;
            state.Alpha = FadeAlpha(step, elapsed);
            state.BlinkAlpha = BlinkValue(step.Blink, elapsed);
            state.Pulse = PulseValue(step.Blink, elapsed);
            state.Text = TextValue(step, elapsed);
            result.Add(state);
        }
        return result;
    }

    public double Wrap(double t)
    {
        if (!Config.Loop || TotalDuration <= 0) return Math.Max(0, t);
        double r = t % TotalDuration;
        if (r < 0) r += TotalDuration;
        return r;
    }

    public int StepIndexAt(double t)
    {
        double rel = t - Config.StartDelay;
        int found = -1;
        for (int i = 0; i < Config.Steps.Count; i++)
            if (rel >= Config.Steps[i].At) found = i;
        return found;
    }

    public double StartOfStep(int index)
    {
        if (index < 0 || index >= Config.Steps.Count) return Config.StartDelay;
        return Config.StartDelay + Config.Steps[index].At;
    }

    static float FadeAlpha(StepDef step, double elapsed)
    {
        double fin = step.Fade.In;
        double fout = step.Fade.Out;
        double duration = step.Duration;
        if (fin + fout > duration)
        {
            double k = duration / (fin + fout);
            fin *= k;
            fout *= k;
        }
        if (fin > 0 && elapsed < fin) return EaseOut((float)(elapsed / fin));
        double remain = duration - elapsed;
        if (fout > 0 && remain < fout) return EaseOut((float)(Math.Max(0, remain) / fout));
        return 1f;
    }

    static float BlinkValue(BlinkDef blink, double elapsed)
    {
        if (!blink.Enabled) return 1f;
        double phase = (elapsed % blink.Period) / blink.Period;
        double k = 0.5 - 0.5 * Math.Cos(phase * Math.PI * 2);
        return (float)(blink.MinAlpha + (1 - blink.MinAlpha) * k);
    }

    static float PulseValue(BlinkDef blink, double elapsed)
    {
        return (float)((elapsed % blink.Period) / blink.Period);
    }

    static string TextValue(StepDef step, double elapsed)
    {
        // 文字轮播功能已移除：始终显示固定文案
        return step.Text.Content;
    }

    static float EaseOut(float p)
    {
        if (p < 0) p = 0;
        if (p > 1) p = 1;
        float inv = 1 - p;
        return 1 - inv * inv * inv;
    }
}

