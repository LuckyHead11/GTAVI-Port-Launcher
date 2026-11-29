using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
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

    /// <summary>git is needed before a source checkout exists; install it instead of asking.</summary>
    public static async Task EnsureGitAsync(Action<string> log, CancellationToken ct)
    {
        if (Runs("git", "--version")) return;

        log("git is missing — installing it with winget…");
        await WingetAsync("--id Git.Git -e", log, ct);
        if (Runs("git", "--version"))
        {
            log("git is installed.");
            return;
        }

        throw new InvalidOperationException(
            "git could not be installed automatically. Install Git for Windows, then press Retry install.");
    }

    /// <summary>Rust is needed for source builds; install rustup instead of asking.</summary>
    public static async Task EnsureRustAsync(Action<string> log, CancellationToken ct)
    {
        if (Runs("cargo", "--version")) return;

        log("Rust is missing — installing rustup with winget…");
        await WingetAsync("--id Rustlang.Rustup -e", log, ct);
        Refresh();
        if (HasCargo)
        {
            log("Rust is installed.");
            await EnsureDefaultToolchainAsync(log, ct);
            return;
        }

        log("winget could not install Rust; downloading rustup directly…");
        await InstallRustupDirectAsync(log, ct);
        Refresh();
        if (HasCargo)
        {
            log("Rust is installed.");
            await EnsureDefaultToolchainAsync(log, ct);
            return;
        }

        throw new InvalidOperationException(
            "Rust could not be installed automatically. Install rustup from rustup.rs, then press Retry install.");
    }

    public static bool HasVcRuntime =>
        File.Exists(Path.Combine(Environment.SystemDirectory, "VCRUNTIME140.dll"));

    /// <summary>MSVC-built ports need the Microsoft C runtime; install it so a fresh PC can run them.</summary>
    public static async Task EnsureVcRuntimeAsync(Action<string> log, CancellationToken ct)
    {
        if (HasVcRuntime) return;

        log("The Visual C++ runtime is missing — installing it with winget…");
        await WingetAsync("--id Microsoft.VCRedist.2015+.x64 -e", log, ct);
        if (HasVcRuntime) log("Visual C++ runtime installed.");
    }

    private static async Task WingetAsync(string installArgs, Action<string> log, CancellationToken ct)
    {
        var args = $"install {installArgs} --accept-package-agreements --accept-source-agreements --disable-interactivity";

        try
        {
            var code = await Runner.RunAsync("winget", Path.GetTempPath(), args, null, log, ct);
            if (code == 0) return;
        }
        catch (Exception ex)
        {
            log("winget failed: " + ex.Message);
        }

        // Some installers are per-machine: retry once with the Windows elevation prompt.
        try
        {
            var psi = new ProcessStartInfo("winget", args)
            {
                UseShellExecute = true,
                Verb = "runas"
            };
            using var p = Process.Start(psi);
            if (p is not null) await p.WaitForExitAsync(ct);
        }
        catch (Exception ex)
        {
            log("winget could not be elevated: " + ex.Message);
        }
    }

    private static async Task InstallRustupDirectAsync(Action<string> log, CancellationToken ct)
    {
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), "ViceLauncher-tools");
            Directory.CreateDirectory(dir);
            var exe = Path.Combine(dir, "rustup-init.exe");

            using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) })
            {
                var bytes = await http.GetByteArrayAsync(
                    "https://static.rust-lang.org/rustup/dist/x86_64-pc-windows-msvc/rustup-init.exe", ct);
                await File.WriteAllBytesAsync(exe, bytes, ct);
            }

            var code = await Runner.RunAsync(exe, dir,
                "-y --default-toolchain stable --profile default --no-modify-path", null, log, ct);
            log("rustup-init exited with " + code + ".");
        }
        catch (Exception ex)
        {
            log("Direct rustup install failed: " + ex.Message);
        }
    }

    /// <summary>rustup on its own may have no toolchain selected; give it the stable one.</summary>
    private static async Task EnsureDefaultToolchainAsync(Action<string> log, CancellationToken ct)
    {
        try
        {
            var list = RunCapture("rustup", "toolchain list");
            if (list.Contains("stable", StringComparison.OrdinalIgnoreCase)) return;

            log("Installing Rust's stable toolchain (about 200 MB, once)…");
            await Runner.RunAsync("rustup", Path.GetTempPath(),
                "toolchain install stable --profile minimal", null, log, ct);
        }
        catch (Exception ex)
        {
            log("Could not install the stable toolchain: " + ex.Message);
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
