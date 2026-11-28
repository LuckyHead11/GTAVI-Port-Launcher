using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ViceLauncher.Services;

/// <summary>What a source build needs before it can work at all, and how to get it.</summary>
public static class Toolchain
{
    private static bool? _hasCargo;
    private static bool? _hasLinker;

    public const string BuildToolsWinget =
        "install --id Microsoft.VisualStudio.2022.BuildTools -e --accept-package-agreements --accept-source-agreements " +
        "--override \"--quiet --wait --norestart --add Microsoft.VisualStudio.Workload.VCTools --includeRecommended\"";

    public static bool HasCargo
    {
        get
        {
            if (_hasCargo is null) _hasCargo = Runs("cargo", "--version");
            return _hasCargo.Value;
        }
    }

    public static bool HasMsvcLinker
    {
        get
        {
            if (_hasLinker is null) _hasLinker = FindLinker() is not null;
            return _hasLinker.Value;
        }
    }

    public static bool Ready => HasCargo && HasMsvcLinker;

    public static string? FindLinker()
    {
        // On PATH (a developer prompt, or a machine-wide setup).
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in path.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(dir.Trim(), "link.exe");
                if (File.Exists(candidate)) return candidate;
            }
            catch { }
        }

        // Any Visual Studio install that has the C++ toolset.
        try
        {
            var vswhere = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                "Microsoft Visual Studio", "Installer", "vswhere.exe");
            if (!File.Exists(vswhere)) return null;

            var psi = new ProcessStartInfo(vswhere,
                "-latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p is null) return null;
            var root = p.StandardOutput.ReadToEnd().Trim();
            p.WaitForExit(5000);
            if (root.Length == 0) return null;

            var tools = Path.Combine(root, "VC", "Tools", "MSVC");
            if (!Directory.Exists(tools)) return null;

            return Directory.EnumerateFiles(tools, "link.exe", SearchOption.AllDirectories).FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    /// <summary>The message shown next to a port whose build cannot start on this PC.</summary>
    public static string? MissingReason(bool needsBuild)
    {
        if (!needsBuild) return null;
        if (!HasCargo) return "Rust is not installed. The build needs cargo from rustup.rs.";
        // cargo without the MSVC linker is handled: the build switches to Rust's GNU toolchain.
        return null;
    }

    /// <summary>True when builds will use Rust's GNU toolchain instead of MSVC.</summary>
    public static bool UsesGnu => HasCargo && !HasMsvcLinker;

    /// <summary>
    /// No C++ workload? Use Rust's GNU toolchain instead: it needs no administrator rights, only the
    /// MinGW linker, which we install per user if it is missing.
    /// </summary>
    public static async Task<(Dictionary<string, string> Env, bool Ok)> PrepareGnuAsync(Action<string> log, CancellationToken ct)
    {
        var env = new Dictionary<string, string>();

        var gcc = FindMingwGcc();
        if (gcc is null)
        {
            log("No C++ build tools and no MinGW found. Installing a portable MinGW (per user)…");
            try
            {
                await Runner.RunAsync("winget", Path.GetTempPath(),
                    "install --id BrechtSanders.WinLibs.POSIX.UCRT -e --accept-package-agreements --accept-source-agreements",
                    null, log, ct);
            }
            catch (Exception ex)
            {
                log("winget failed: " + ex.Message);
            }
            gcc = FindMingwGcc();
        }
        if (gcc is null) return (env, false);

        var toolchains = RunCapture("rustup", "toolchain list");
        if (!toolchains.Contains("x86_64-pc-windows-gnu", StringComparison.OrdinalIgnoreCase))
        {
            log("Installing Rust's GNU toolchain (no administrator rights needed)…");
            try
            {
                await Runner.RunAsync("rustup", Path.GetTempPath(),
                    "toolchain install stable-x86_64-pc-windows-gnu --profile minimal", null, log, ct);
            }
            catch (Exception ex)
            {
                log("rustup failed: " + ex.Message);
                return (env, false);
            }
        }

        var mingwBin = Path.GetDirectoryName(gcc)!;
        env["RUSTUP_TOOLCHAIN"] = "stable-x86_64-pc-windows-gnu";
        env["PATH"] = mingwBin + ";" + (Environment.GetEnvironmentVariable("PATH") ?? "");
        env["CARGO_TARGET_X86_64_PC_WINDOWS_GNU_LINKER"] = gcc;
        log("Building with Rust's GNU toolchain via " + Path.GetFileName(gcc) + ".");
        return (env, true);
    }

    public static string? FindMingwGcc()
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in path.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(dir.Trim(), "x86_64-w64-mingw32-gcc.exe");
                if (File.Exists(candidate)) return candidate;
            }
            catch { }
        }

        var roots = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Packages"),
            @"C:\msys64\mingw64\bin",
            @"C:\mingw64\bin"
        };

        foreach (var root in roots)
        {
            try
            {
                if (!Directory.Exists(root)) continue;
                foreach (var package in Directory.EnumerateDirectories(root))
                {
                    var direct = Path.Combine(package, "mingw64", "bin", "x86_64-w64-mingw32-gcc.exe");
                    if (File.Exists(direct)) return direct;
                }

                var inRoot = Path.Combine(root, "x86_64-w64-mingw32-gcc.exe");
                if (File.Exists(inRoot)) return inRoot;
            }
            catch { }
        }

        return null;
    }

    private static string RunCapture(string exe, string args)
    {
        try
        {
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p is null) return "";
            var text = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            p.WaitForExit(10000);
            return text;
        }
        catch
        {
            return "";
        }
    }

    private static bool Runs(string exe, string args)
    {
        try
        {
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p is null) return false;
            p.WaitForExit(5000);
            return p.HasExited && p.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    public static void Refresh()
    {
        _hasCargo = null;
        _hasLinker = null;
    }
}
