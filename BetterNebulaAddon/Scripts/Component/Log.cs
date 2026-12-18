using BepInEx;
using System;
using System.IO;

namespace BetterNebula.Scripts.Component;

public static class BNLog
{
    private static readonly object Sync = new();
    private static readonly string? LogPath;

    static BNLog()
    {
        try
        {
            string logStartedTime = DateTime.Now.ToString("yyyy/MM/d HH:mm:ss");
            LogPath = Path.Combine(Paths.GameRootPath, "BetterNebula.log");
            Write($"[Log started at {logStartedTime}]");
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

    public static void Info(string message) => Write($"[Info | {DateTime.Now:HH:mm:ss}] {message}");
    public static void Warn(string message, Exception? exception = null) => Write($"[Warn | {DateTime.Now:HH:mm:ss}] {Format(message, exception)}");
    public static void Error(string message, Exception? exception = null) => Write($"[Error | {DateTime.Now:HH:mm:ss}] {Format(message, exception)}");

}
