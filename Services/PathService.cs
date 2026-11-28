using System;
using System.IO;
using VIPorts.Model;

namespace VIPorts.Services;

public static class PathService
{
    public static string LocalRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VIPorts");

    public static string TrackerCache => Path.Combine(LocalRoot, "cache", "tracker.json");
    public static string SettingsFile => Path.Combine(LocalRoot, "settings.json");
    public static string SelfTestLog => Path.Combine(LocalRoot, "selftest.log");

    // The workspace has to live on the game's volume: hardlinks cannot cross volumes.
    public static string Workspace(Settings s)
    {
        if (!string.IsNullOrWhiteSpace(s.WorkspaceRoot)) return s.WorkspaceRoot!;
        var root = GameVolume(s.GameFolder);
        return root is null
            ? Path.Combine(LocalRoot, "ports")
            : Path.Combine(root, "VIPorts", "ports");
    }

    public static string? GameVolume(string? gameFolder)
    {
        if (string.IsNullOrWhiteSpace(gameFolder)) return null;
        try { return Path.GetPathRoot(Path.GetFullPath(gameFolder)); }
        catch { return null; }
    }

    public static string PortDir(Settings s, string id) => Path.Combine(Workspace(s), id);

    public static string AppDir(Settings s, string id) => Path.Combine(PortDir(s, id), "app");
    public static string GameDir(Settings s, string id) => Path.Combine(PortDir(s, id), "game");
    public static string ArchiveDir(Settings s, string id) => Path.Combine(PortDir(s, id), "archive");
    public static string LogsDir(Settings s, string id) => Path.Combine(PortDir(s, id), "logs");

    public static string[] EnsurePortDirs(Settings s, string id)
    {
        var dirs = new[] { AppDir(s, id), GameDir(s, id), ArchiveDir(s, id), LogsDir(s, id) };
        foreach (var d in dirs) Directory.CreateDirectory(d);
        return dirs;
    }

    public static string EnsureLocal()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!);
        Directory.CreateDirectory(Path.GetDirectoryName(TrackerCache)!);
        return LocalRoot;
    }
}
