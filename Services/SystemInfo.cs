using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using ViceLauncher.Model;

namespace ViceLauncher.Services;

public static class SystemInfo
{
    private const string DisplayClass = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

    public static Rig Detect()
    {
        var rig = new Rig();
        var (name, vram) = BestGpu();
        rig.GpuName = name;
        rig.VramGb = vram;
        rig.GpuVendor = Vendor(name);
        rig.Cpu = ReadString(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString")?.Trim()
                  ?? Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER")
                  ?? "Unknown CPU";
        rig.RamGb = (int)Math.Round(TotalRamGb());
        rig.Os = ReadString(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductName") ?? "Windows";
        if (rig.Os.StartsWith("Windows 10", StringComparison.OrdinalIgnoreCase) &&
            Environment.OSVersion.Version.Build >= 22000)
            rig.Os = rig.Os.Replace("Windows 10", "Windows 11");
        return rig;
    }

    public static GameFolderScan Scan(string folder)
    {
        var scan = new GameFolderScan { Folder = folder };
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return scan;

        // One unreadable subfolder must not throw out of here: callers treat this as a summary.
        try
        {
            scan.HasConfig = File.Exists(Path.Combine(folder, "MicrosoftGame.config"))
                             || Directory.EnumerateFiles(folder, "MicrosoftGame.config", SearchOption.AllDirectories).Any();

            var known = new[] { "game_scarlett_master.exe", "GTA6.exe", "Default.exe" };
            scan.Exe = known
                .Select(n => Directory.EnumerateFiles(folder, n, SearchOption.AllDirectories).FirstOrDefault())
                .FirstOrDefault(p => p is not null);

            scan.Exe ??= Directory.EnumerateFiles(folder, "*.exe", SearchOption.AllDirectories)
                .Select(f => new FileInfo(f))
                .OrderByDescending(f => f.Length)
                .FirstOrDefault()?.FullName;
        }
        catch
        {
            // keep whatever was found; the exe/config probes are only a hint
        }

        try
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                scan.FileCount++;
                try
                {
                    var info = new FileInfo(file);
                    scan.TotalBytes += info.Length;
                    if (info.Extension.Equals(".rpf", StringComparison.OrdinalIgnoreCase)) scan.RpfCount++;
                }
                catch
                {
                    // a file changing under us is not a reason to fail the scan
                }
            }
        }
        catch
        {
            // a locked subfolder leaves the count partial, which is fine for a summary line
        }

        return scan;
    }

    private static (string Name, int VramGb) BestGpu()
    {
        // The active adapter is the one Windows lists first; the class key keeps cards that were
        // replaced, so scanning it for "the biggest" hands back the wrong GPU on an upgraded machine.
        var active = ActiveAdapter();
        if (active.Name is not null) return (active.Name, active.VramGb);

        var bestName = "Unknown GPU";
        long bestBytes = 0;

        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(DisplayClass);
            if (key is null) return (bestName, 0);

            foreach (var sub in key.GetSubKeyNames())
            {
                if (!sub.All(char.IsDigit)) continue;

                try
                {
                    using var gpu = key.OpenSubKey(sub);
                    if (gpu is null) continue;

                    var name = (gpu.GetValue("DriverDesc") as string)?.Trim();
                    if (string.IsNullOrWhiteSpace(name) || name.Contains("Basic Display", StringComparison.OrdinalIgnoreCase))
                        continue;

                    long bytes = 0;
                    if (gpu.GetValue("HardwareInformation.qwMemorySize") is long qw) bytes = qw;
                    else if (gpu.GetValue("HardwareInformation.MemorySize") is byte[] raw && raw.Length >= 8)
                        bytes = BitConverter.ToInt64(raw, 0);

                    var weight = bytes > 0 ? bytes : 1;
                    if (weight <= bestBytes) continue;

                    bestBytes = weight;
                    bestName = name;
                }
                catch
                {
                    // one unreadable subkey should not cost us the whole scan
                }
            }
        }
        catch
        {
            // fall through with what we have
        }

        return (bestName, bestBytes > 1 ? (int)Math.Round(bestBytes / 1024.0 / 1024 / 1024) : 0);
    }

    private static (string? Name, int VramGb) ActiveAdapter()
    {
        try
        {
            using var map = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DEVICEMAP\VIDEO");
            if (map?.GetValue(@"\Device\Video0") is not string path) return (null, 0);

            const string prefix = @"\Registry\Machine\";
            if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return (null, 0);

            using var key = Registry.LocalMachine.OpenSubKey(path.Substring(prefix.Length));
            var name = (key?.GetValue("DriverDesc") as string)?.Trim();
            if (string.IsNullOrWhiteSpace(name)) return (null, 0);

            long bytes = 0;
            if (key!.GetValue("HardwareInformation.qwMemorySize") is long qw) bytes = qw;
            else if (key.GetValue("HardwareInformation.MemorySize") is byte[] raw && raw.Length >= 8)
                bytes = BitConverter.ToInt64(raw, 0);

            return (name, bytes > 1 ? (int)Math.Round(bytes / 1024.0 / 1024 / 1024) : 0);
        }
        catch
        {
            return (null, 0);
        }
    }

    private static string Vendor(string gpu)
    {
        if (gpu.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)) return "NVIDIA";
        if (gpu.Contains("Radeon", StringComparison.OrdinalIgnoreCase) || gpu.Contains("AMD", StringComparison.OrdinalIgnoreCase)) return "AMD";
        if (gpu.Contains("Intel", StringComparison.OrdinalIgnoreCase)) return "Intel";
        return "Unknown";
    }

    private static string? ReadString(string path, string name)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(path);
            return key?.GetValue(name) as string;
        }
        catch
        {
            return null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    /// <summary>Free physical memory right now, or -1 when it cannot be read.</summary>
    public static double FreeRamGb()
    {
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        return GlobalMemoryStatusEx(ref status) ? status.AvailPhys / 1024.0 / 1024 / 1024 : -1;
    }

    private static double TotalRamGb()
    {
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        return GlobalMemoryStatusEx(ref status) ? status.TotalPhys / 1024.0 / 1024 / 1024 : 0;
    }
}
