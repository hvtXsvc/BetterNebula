using BepInEx;
using BepInEx.Logging;
using System;
using System.IO;

namespace BetterNebula.Scripts.Component;

public static class BNLog
{
    private static readonly object Sync = new();
    private static readonly string? LogPath;
    private static readonly ManualLogSource? LogSource;

    static BNLog()
    {
        try
        {
            LogSource = BepInEx.Logging.Logger.CreateLogSource("BetterNebula");
        }
        catch
        {
        }

        try
        {
            string logStartedTime = DateTime.Now.ToString("yyyy/MM/d HH:mm:ss");
            LogPath = Path.Combine(Paths.GameRootPath, "BetterNebula.log");
            string started = $"[Log started at {logStartedTime}]";
            Write(started);
            var log = LogSource;
            if (log != null) log.LogInfo(started);
        }
        catch
        {
        }
    }

    public static void Init() { } // 激活静态构造函数

    private static void Write(string msg)
    {
        if (string.IsNullOrEmpty(LogPath)) return;

        try
        {
            lock (Sync)
            {
                File.AppendAllText(LogPath!, msg + Environment.NewLine);
            }
        }
        catch
        {
        }
    }

    private static string Format(string message, Exception? exception)
        => exception == null
            ? message
            : message + Environment.NewLine + exception;

    public static void Info(string message)
    {
        Write($"[Info | {DateTime.Now:HH:mm:ss}] {message}");
        var log = LogSource;
        if (log == null) return;

        try { log.LogInfo(message); } catch { }
    }

    public static void Warn(string message, Exception? exception = null)
    {
        Write($"[Warn | {DateTime.Now:HH:mm:ss}] {Format(message, exception)}");
        var log = LogSource;
        if (log == null) return;

        try { log.LogWarning(Format(message, exception)); } catch { }
    }

    public static void Error(string message, Exception? exception = null)
    {
        Write($"[Error | {DateTime.Now:HH:mm:ss}] {Format(message, exception)}");
        var log = LogSource;
        if (log == null) return;

        try { log.LogError(Format(message, exception)); } catch { }
    }

}
