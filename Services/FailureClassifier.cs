using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace ViceLauncher.Services;

public enum FailureKind
{
    /// <summary>Inside the port: a crash, a panic, a missing shader, a self-exit.</summary>
    Port,

    /// <summary>Missing runtime or a damaged file: fixable here, never a launcher report.</summary>
    Environment,

    /// <summary>We do not know, so the issue dialog stays available.</summary>
    Unknown
}

public sealed record FailureInfo(FailureKind Kind, string Reason, string Explanation, string Advice)
{
    public bool OfferIssue => Kind == FailureKind.Unknown;
}

/// <summary>
/// Reads a process exit code the way a support engineer would: 0xC0000005 is the game dying,
/// not the launcher failing. Those cases must not send the user to the launcher's issue tracker.
/// </summary>
public static class FailureClassifier
{
    private static readonly Regex Ansi = new(@"\x1B\[[0-9;?]*[A-Za-z]", RegexOptions.Compiled);

    public static string Strip(string text) => Ansi.Replace(text, "");

    public static FailureInfo Classify(int exitCode, string output)
    {
        var code = unchecked((uint)exitCode);
        var text = Strip(output);

        // A Rust panic is the port explaining itself; Windows then reports fail-fast (0xC0000409),
        // which reads like a security error but is just how an aborted Rust process ends.
        if (code != 0 &&
            (text.Contains("panicked at", StringComparison.OrdinalIgnoreCase) ||
             text.Contains("RUST_BACKTRACE=1", StringComparison.OrdinalIgnoreCase)))
        {
            return Port("the port panicked and aborted",
                "The port's own Rust code hit a panic — an unexpected value, a failed check, or memory it " +
                "could not allocate — and aborted the process. Windows records an abort as 0xC0000409 " +
                "(\"fail fast\"), which is why the exit code looks like a security error. It is a bug in the port.",
                "Try a newer build of the port. The line just above the RUST_BACKTRACE note names the panic, " +
                "and that port's own issue tracker is the right place to send it.");
        }

        var info = code switch
        {
            0xC0000005 => Port("the game crashed with an access violation",
                "The port read or wrote memory it does not own. This happens inside the game: a missing " +
                "shader, a renderer path, or running out of video memory. The launcher only starts the " +
                "process and reads its output, so it cannot prevent or catch this.",
                "Look for a newer build of the port, and try a different port if it happens again."),

            0xC000001D => Port("the game used a CPU instruction this PC cannot run",
                "The port was built for a newer instruction set than this processor provides.",
                "Use another build of the port; nothing on the launcher side can change this."),

            0xC0000094 => Port("the game divided by zero",
                "A calculation inside the port failed. That is a bug in the port.",
                "Try a newer build of the port."),

            0xC00000FD => Port("the game ran out of stack",
                "The port recursed until Windows stopped it. That is a bug in the port.",
                "Try a newer build of the port."),

            0xC0000374 => Port("the game corrupted its own heap",
                "The port damaged its memory bookkeeping and Windows terminated it.",
                "Try a newer build of the port; this is not something the launcher causes."),

            0xC0000409 => Port("the game aborted itself",
                "Windows stopped the port with a fail-fast abort — the same exit code a Rust panic " +
                "produces. Something inside the port decided it could not continue.",
                "Try a newer build of the port; its log has the line that stopped it."),

            0xC000041D => Port("the game threw an exception in a callback and was stopped",
                "The port reported a fatal error to Windows itself.",
                "Try a newer build of the port."),

            0xC000007B => Port("the game binary has the wrong architecture",
                "The port is a 32-bit or otherwise incompatible binary for this system.",
                "Use another build of the port."),

            0xC0000135 => Environment("a DLL the port needs is missing",
                "Windows could not find a library the port links against, usually the Microsoft " +
                "Visual C++ x64 runtime.",
                "Install the Visual C++ x64 redistributable from aka.ms/vs/17/release/vc_redist.x64.exe, then launch again."),

            0xC0000142 => Environment("a DLL failed to start",
                "A library the port loads could not initialise.",
                "Install the Visual C++ x64 redistributable and reboot if it repeats."),

            0xC0000006 => Environment("a file could not be read from disk",
                "Windows hit an I/O error while the game was reading its files.",
                "Check the drive for errors and verify the game folder."),

            0xFFFFFFFF => Environment("the port stopped with -1",
                "The port reported a failure of its own.",
                "Check the port's log in its folder for the first error line."),

            _ => Unknown(exitCode, text)
        };

        return info;
    }

    private static FailureInfo Unknown(int exitCode, string text)
    {
        if (text.Contains("panicked at", StringComparison.OrdinalIgnoreCase))
            return Port("the port panicked",
                "The port's own code hit a panic and stopped itself. Panics are bugs in the port.",
                "Try a newer build of the port.");

        var code = unchecked((uint)exitCode);
        if (code is > 0 and <= 0xFFFF)
            return Port($"the game stopped itself with code {code}",
                "The process ended on its own with a normal exit code; the launcher did not stop it. " +
                "Ports use this for missing files, bad settings or an unhandled error.",
                "Open the port's log in its folder and read the first error, then try another build.");

        return new FailureInfo(FailureKind.Unknown, $"exit code {exitCode} (0x{code:X8})",
            "The launcher does not recognise this exit code, so it may be its own fault.",
            "A report with the log below is the fastest way to find out.");
    }

    private static FailureInfo Port(string reason, string explanation, string advice) =>
        new(FailureKind.Port, reason, explanation, advice);

    private static FailureInfo Environment(string reason, string explanation, string advice) =>
        new(FailureKind.Environment, reason, explanation, advice);

    /// <summary>Last few meaningful lines, with terminal colour codes removed.</summary>
    public static string Tail(string output, int lines = 20) =>
        string.Join("\n", Strip(output)
            .Split('\n')
            .Select(l => l.TrimEnd())
            .Where(l => l.Trim().Length > 0)
            .TakeLast(lines));
}
