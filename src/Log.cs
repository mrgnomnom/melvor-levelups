using System;
using System.IO;

namespace MelvorLevelUps;

/// <summary>Plain text log. The app has no window, so this file is the only place to see what it
/// did. It is appended to, because a test post can run while a watcher is already logging.</summary>
internal static class Log
{
    private const long StartOverAboveBytes = 1024 * 1024;

    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MelvorLevelUps");

    private static string LogPath => Path.Combine(Folder, "log.txt");

    public static void Start()
    {
        Directory.CreateDirectory(Folder);
        var log = new FileInfo(LogPath);
        if (log.Exists && log.Length > StartOverAboveBytes)
        {
            log.Delete();
        }
    }

    public static void Write(string message)
    {
        try
        {
            File.AppendAllText(LogPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
        }
        catch (IOException)
        {
            // Logging must never take the watcher down.
        }
    }
}
