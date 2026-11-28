using FinerNebula;
using FinerNebula.Scripts;
using FinerNebula.Scripts.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace FinerNebula.Scripts.Logging;

public class Logger : ILogger
{
    public static Logger Instance { get; } = new Logger();
    private readonly string _logFolderPath;
    private readonly object _lock = new object();
    private Logger()
    {
        string baseDir = AppDomain.CurrentDomain.BaseDirectory;
        _logFolderPath = Path.Combine(baseDir, "FinerNebulaLog");

        if (!Directory.Exists(_logFolderPath))
        {
            Directory.CreateDirectory(_logFolderPath);
        }
    }
    public void AppendLog(LogLevel level,string msg)
    {

        string fileName = $"FinerNebulaLog_{DateTime.Now:yyyy-MM-dd_HH:mm}.log";
        string filePath = Path.Combine(_logFolderPath, fileName);

        string levelStr = level.ToString().ToUpper();
        string finalMsg = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{levelStr}] {msg}";

        lock (_lock)
        {
            try
            {
                File.AppendAllText(filePath, finalMsg + Environment.NewLine);
            }
            catch
            {
            }
        }
    }
    public void Error(string message) => AppendLog(LogLevel.Error, message);
    public void Info(string message) => AppendLog(LogLevel.Info,message);

    public void Warn(string message) => AppendLog(LogLevel.Warn,message);
}
public enum LogLevel
{
    Info, 
    Warn, 
    Error
}
