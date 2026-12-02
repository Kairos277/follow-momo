// 提示音：用 winmm 的 PlaySound（对 WAV 最稳），失败时退回系统提示音
using System;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;

public class SoundDef
{
    public bool Enabled = true;
    public string File = "";
    public float Freq = 880f;
    public int DurationMs = 120;
    public int Volume = 45;
}

public static class SoundCue
{
    const uint SND_ASYNC = 0x0001;
    const uint SND_NODEFAULT = 0x0002;
    const uint SND_MEMORY = 0x0004;
    const uint SND_FILENAME = 0x00020000;

    [DllImport("winmm.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool PlaySound(string sound, IntPtr hmod, uint flags);

    [DllImport("winmm.dll", SetLastError = true)]
    static extern bool PlaySound(byte[] sound, IntPtr hmod, uint flags);

    static byte[] lastTone;   // 保住引用，异步播放时不能被 GC

    public static SoundDef Pick(Config config, StepDef step)
    {
        if (step != null && step.Sound != null) return step.Sound;
        if (config != null && config.Sound != null) return config.Sound;
        return new SoundDef();
    }

    public static bool Play(Config config, StepDef step)
    {
        var def = Pick(config, step);
        if (def == null || !def.Enabled) return false;
        try
        {
            string file = ResolveFile(def.File);
            if (!string.IsNullOrEmpty(file) && File.Exists(file))
            {
                bool ok = PlaySound(file, IntPtr.Zero, SND_FILENAME | SND_ASYNC | SND_NODEFAULT);
                Log.Write("播放提示音（文件）：" + file + " ok=" + ok);
                if (ok) return true;
            }
            lastTone = BuildTone(def.Freq, def.DurationMs, def.Volume);
            bool played = PlaySound(lastTone, IntPtr.Zero, SND_MEMORY | SND_ASYNC | SND_NODEFAULT);
            Log.Write("播放内置提示音 freq=" + def.Freq + " ok=" + played);
            if (played) return true;
        }
        catch (Exception ex)
        {
            Log.Write("播放提示音异常：" + ex.Message);
        }
        try
        {
            SystemSounds.Asterisk.Play();
            return true;
        }
        catch { return false; }
    }

    static string ResolveFile(string file)
    {
        if (string.IsNullOrEmpty(file)) return "";
        if (Path.IsPathRooted(file)) return file;
        return Path.Combine(Program.ExeDir(), file);
    }

    static byte[] BuildTone(float freq, int durationMs, int volume)
    {
        int sampleRate = 44100;
        int ms = Math.Max(30, Math.Min(2000, durationMs));
        int samples = sampleRate * ms / 1000;
        double amp = Math.Max(0.03, Math.Min(0.9, volume / 100.0));
        using (var ms2 = new MemoryStream())
        using (var bw = new BinaryWriter(ms2))
        {
            int dataSize = samples * 2;
            bw.Write(new[] { 'R', 'I', 'F', 'F' });
            bw.Write(36 + dataSize);
            bw.Write(new[] { 'W', 'A', 'V', 'E' });
            bw.Write(new[] { 'f', 'm', 't', ' ' });
            bw.Write(16);
            bw.Write((short)1);
            bw.Write((short)1);
            bw.Write(sampleRate);
            bw.Write(sampleRate * 2);
            bw.Write((short)2);
            bw.Write((short)16);
            bw.Write(new[] { 'd', 'a', 't', 'a' });
            bw.Write(dataSize);
            for (int i = 0; i < samples; i++)
            {
                double t = (double)i / sampleRate;
                double env = 1.0;
                int fade = sampleRate / 100;
                if (i < fade) env = (double)i / fade;
                else if (i > samples - fade) env = (double)(samples - i) / fade;
                double v = Math.Sin(2 * Math.PI * freq * t) * amp * env;
                bw.Write((short)(v * short.MaxValue * 0.85));
            }
            bw.Flush();
            return ms2.ToArray();
        }
    }
}
