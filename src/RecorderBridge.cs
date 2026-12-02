// 录制"读秒"桥：调用 input-interval-recorder 的 capture --machine 机器接口，
// 由该工具的全局低级钩子提供精确到亚毫秒的标记点时间戳（mark / stop 事件，JSONL）。
// Python 或脚本不可用时，RecordingForm 会回退到内置轮询计时，保证程序仍可用。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

public class RecorderMark
{
    public int Index;
    public double Ms;
}

public class RecorderBridge : IDisposable
{
    Process proc;
    Thread reader;
    Thread errReader;
    volatile bool running;
    int stopNotified;
    readonly ManualResetEvent readyGate = new ManualResetEvent(false);
    readonly JavaScriptSerializer json = new JavaScriptSerializer();
    string scriptPath = "";
    string markKey = "F7";
    string stopKey = "ESC";
    string lastError = "";

    // 标记点到达（后台线程触发，宿主需自行切回 UI 线程）
    public event Action<RecorderMark> Mark;
    // 采集结束（reason: hotkey / stdin / stdin-eof / eof / ctrl_c / timeout）
    public event Action<string> BridgeStopped;
    // 诊断日志
    public event Action<string> BridgeLog;

    public string ScriptPath { get { return scriptPath; } }
    public string LastError { get { return lastError; } }

    public RecorderBridge() { }

    public RecorderBridge(string markKeyName, string stopKeyName)
    {
        markKey = SanitizeKey(markKeyName, "F7");
        stopKey = SanitizeKey(stopKeyName, "ESC");
    }

    public static string SanitizeKey(string value, string fallback)
    {
        if (string.IsNullOrEmpty(value)) return fallback;
        string v = value.Trim().ToUpperInvariant();
        for (int i = 0; i < v.Length; i++)
        {
            char c = v[i];
            if (!(char.IsLetterOrDigit(c) || c == '_')) return fallback;
        }
        return v;
    }

    /// <summary>
    /// 查找 input_interval_recorder.py：
    /// 环境变量 FOLLOW_MOMO_RECORDER → exe 同目录 → exe/recorder/ → 同级 input-interval-recorder/。
    /// </summary>
    public static string ResolveScript()
    {
        string env = Environment.GetEnvironmentVariable("FOLLOW_MOMO_RECORDER");
        if (!string.IsNullOrEmpty(env) && File.Exists(env)) return Path.GetFullPath(env);
        string exeDir = AppDomain.CurrentDomain.BaseDirectory;
        string[] candidates = new string[]
        {
            Path.Combine(exeDir, "input_interval_recorder.py"),
            Path.Combine(exeDir, "recorder", "input_interval_recorder.py"),
            Path.GetFullPath(Path.Combine(exeDir, "..", "input-interval-recorder", "input_interval_recorder.py")),
            Path.GetFullPath(Path.Combine(exeDir, "..", "..", "input-interval-recorder", "input_interval_recorder.py")),
        };
        for (int i = 0; i < candidates.Length; i++)
        {
            if (File.Exists(candidates[i])) return candidates[i];
        }
        return "";
    }

    public static string ResolvePython()
    {
        string env = Environment.GetEnvironmentVariable("FOLLOW_MOMO_PYTHON");
        if (!string.IsNullOrEmpty(env) && File.Exists(env)) return Path.GetFullPath(env);
        return "python"; // 交给 PATH 解析
    }

    public bool Start()
    {
        if (proc != null) return true;
        scriptPath = ResolveScript();
        if (string.IsNullOrEmpty(scriptPath))
        {
            lastError = "未找到 input_interval_recorder.py（可设置 FOLLOW_MOMO_RECORDER 指定路径）";
            return false;
        }
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = ResolvePython();
            psi.Arguments = "\"" + scriptPath + "\" capture --machine --mark-key " + markKey + " --stop-key " + stopKey + " --max-seconds 3600";
            psi.WorkingDirectory = Path.GetDirectoryName(scriptPath);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.RedirectStandardInput = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;

            Process p = new Process();
            p.StartInfo = psi;
            p.Start();
            proc = p;
            running = true;

            reader = new Thread(ReadLoop);
            reader.IsBackground = true;
            reader.Name = "recorder-bridge-stdout";
            reader.Start();

            errReader = new Thread(ReadErrLoop);
            errReader.IsBackground = true;
            errReader.Name = "recorder-bridge-stderr";
            errReader.Start();
            return true;
        }
        catch (Exception ex)
        {
            lastError = "启动精确计时进程失败：" + ex.Message;
            CleanupProc();
            return false;
        }
    }

    /// <summary>等待 hello 事件（采集器就绪）；超时返回 false。</summary>
    public bool WaitReady(int timeoutMs)
    {
        if (proc == null) return false;
        if (!readyGate.WaitOne(timeoutMs))
        {
            lastError = "精确计时进程未在 " + timeoutMs + "ms 内就绪";
            return false;
        }
        return true;
    }

    void ReadLoop()
    {
        try
        {
            StreamReader output = proc.StandardOutput;
            while (true)
            {
                string line = output.ReadLine();
                if (line == null) break;
                if (line.Trim().Length == 0) continue;
                HandleLine(line);
            }
        }
        catch (Exception ex)
        {
            if (running) Log("读取精确计时输出失败：" + ex.Message);
        }
        finally
        {
            running = false;
            readyGate.Set();
            Log("桥接：采集器 stdout 结束（EOF）");
            NotifyStopped("eof");
        }
    }

    void ReadErrLoop()
    {
        try
        {
            StreamReader error = proc.StandardError;
            string line = error.ReadLine();
            while (line != null)
            {
                if (line.Trim().Length > 0) Log("采集器：" + line.Trim());
                line = error.ReadLine();
            }
        }
        catch
        {
            // 诊断输出失败不影响主流程
        }
    }

    void HandleLine(string line)
    {
        Dictionary<string, object> obj = null;
        try { obj = json.DeserializeObject(line) as Dictionary<string, object>; }
        catch { return; }
        if (obj == null) return;

        string kind = obj.ContainsKey("event") ? Convert.ToString(obj["event"], CultureInfo.InvariantCulture) : "";
        if (kind == "hello")
        {
            readyGate.Set();
            Log("精确计时已就绪：" + scriptPath + " pid=" + (proc != null ? proc.Id.ToString() : "?"));
        }
        else if (kind == "mark")
        {
            RecorderMark mark = new RecorderMark();
            mark.Index = (int)ToDouble(obj, "index");
            mark.Ms = ToDouble(obj, "t_ms");
            Log("桥接：收到标记 #" + mark.Index + " t_ms=" + mark.Ms.ToString("0.0"));
            if (Mark != null) Mark(mark);
        }
        else if (kind == "stop")
        {
            string reason = obj.ContainsKey("reason") ? Convert.ToString(obj["reason"], CultureInfo.InvariantCulture) : "";
            NotifyStopped(reason);
        }
    }

    void NotifyStopped(string reason)
    {
        // 采集器会先发 stop 事件、再退出（EOF）；只向宿主上报一次。
        if (Interlocked.Exchange(ref stopNotified, 1) != 0) return;
        if (BridgeStopped != null) BridgeStopped(reason == null ? "" : reason);
    }

    static double ToDouble(Dictionary<string, object> obj, string key)
    {
        if (!obj.ContainsKey(key)) return 0;
        object value = obj[key];
        if (value == null) return 0;
        try { return Convert.ToDouble(value, CultureInfo.InvariantCulture); }
        catch { return 0; }
    }

    void Log(string message)
    {
        if (BridgeLog != null) BridgeLog(message);
    }

    /// <summary>优雅停止采集器（写 stdin "stop"），由采集器自己收尾并退出。</summary>
    public void Stop()
    {
        try
        {
            if (proc != null && !proc.HasExited)
            {
                try
                {
                    proc.StandardInput.WriteLine("stop");
                    proc.StandardInput.Flush();
                }
                catch
                {
                    // 管道已断开时忽略
                }
            }
        }
        catch
        {
        }
    }

    void CleanupProc()
    {
        running = false;
        if (proc != null)
        {
            try { proc.Dispose(); } catch { }
            proc = null;
        }
    }

    public void Dispose()
    {
        Stop();
        running = false;
        try
        {
            if (proc != null && !proc.HasExited)
            {
                if (!proc.WaitForExit(1500))
                {
                    try { proc.Kill(); } catch { }
                }
            }
        }
        catch
        {
        }
        if (reader != null)
        {
            try { reader.Join(1500); } catch { }
            reader = null;
        }
        if (errReader != null)
        {
            try { errReader.Join(500); } catch { }
            errReader = null;
        }
        CleanupProc();
        try { readyGate.Close(); } catch { }
    }
}
