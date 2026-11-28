using System;
using System.Collections.Generic;

namespace ViceLauncher.Model;

public sealed class Settings
{
    public string? GameFolder { get; set; }
    public string? WorkspaceRoot { get; set; }
    public string Theme { get; set; } = "dark";
    public string? SelectedPort { get; set; }

    /// <summary>Re-check the tracker every hour while the window is open.</summary>
    public bool AutoCheckHourly { get; set; } = true;

    /// <summary>Desktop notification when a newly listed port looks strong on this machine.</summary>
    public bool NotifyNewPorts { get; set; } = true;

    /// <summary>Ids seen at the last check, so a "new port" really is new.</summary>
    public System.Collections.Generic.List<string> KnownPorts { get; set; } = new();

    public string LastCheckUtc { get; set; } = "";
}

public sealed class FileStamp
{
    public string Rel { get; set; } = "";
    public long Size { get; set; }
    public long Mtime { get; set; }
}

public sealed class PortState
{
    public string Phase { get; set; } = "NotInstalled";
    public string? LastError { get; set; }
    public DateTime? InstalledAt { get; set; }
    public string? GameRoot { get; set; }
    public string? Exe { get; set; }
    public string? WorkDir { get; set; }

    /// <summary>What was installed: a git commit sha, or a release tag.</summary>
    public string? InstalledRef { get; set; }
    public string RefKind { get; set; } = "";

    public List<FileStamp> Snapshot { get; set; } = new();

    public bool IsReady => Phase is "Ready" or "Running" or "Stopped";
    public bool CanLaunch => IsReady && !string.IsNullOrEmpty(Exe) && System.IO.File.Exists(Exe);
}
