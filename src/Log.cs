// 运行日志：出问题时有据可查（不需要用户懂命令行）
using System;
using System.IO;

public static class Log
{
    public static string Path = "";

    public static void Init()
    {
        try
        {
            Path = System.IO.Path.Combine(Program.ExeDir(), "运行日志.txt");
            File.WriteAllText(Path, "=== 跟喵走启动 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ===\r\n");
        }
        catch { Path = ""; }
    }

    public static void Write(string message)
    {
        if (string.IsNullOrEmpty(Path)) return;
        try
        {
            File.AppendAllText(Path, DateTime.Now.ToString("HH:mm:ss") + "  " + message + "\r\n");
        }
        catch { }
    }
}

