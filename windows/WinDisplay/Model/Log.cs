using System;
using System.Collections.Generic;
using System.IO;

namespace WinDisplay.Model;

/// <summary>Log dell'applicazione: in memoria (finestra Log) e su file in %APPDATA%\WinDisplay\log.txt.</summary>
public static class Log
{
    static readonly object Lock = new();
    static readonly LinkedList<string> Lines = new();
    public static event Action<string>? Added;

    public static void Write(string msg)
    {
        var line = $"{DateTime.Now:HH:mm:ss}  {msg}";
        lock (Lock)
        {
            Lines.AddLast(line);
            while (Lines.Count > 500) Lines.RemoveFirst();
            try
            {
                Directory.CreateDirectory(AppConfig.Folder);
                var path = Path.Combine(AppConfig.Folder, "log.txt");
                if (File.Exists(path) && new FileInfo(path).Length > 1_000_000) File.Delete(path);
                File.AppendAllText(path, line + Environment.NewLine);
            }
            catch { }
        }
        Added?.Invoke(line);
    }

    public static List<string> Snapshot()
    {
        lock (Lock) return new List<string>(Lines);
    }
}
