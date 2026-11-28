using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using ViceLauncher.Model;

namespace ViceLauncher.Services;

public sealed record LinkResult(int Linked, int Copied, int Total);

public static class Hardlinker
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateHardLinkW")]
    private static extern bool CreateHardLinkW(string newLink, string existing, IntPtr security);

    public static LinkResult Link(string srcRoot, string dstRoot, IReadOnlyList<string> copyGlobs,
                                  IProgress<int>? progress, CancellationToken ct)
    {
        var srcPath = Path.GetFullPath(srcRoot);
        var dstPath = Path.GetFullPath(dstRoot);
        if (!string.Equals(Path.GetPathRoot(srcPath), Path.GetPathRoot(dstPath), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"The workspace has to sit on the game's volume ({Path.GetPathRoot(srcPath)}), not {Path.GetPathRoot(dstPath)}.");

        var files = Directory.EnumerateFiles(srcPath, "*", SearchOption.AllDirectories).ToList();
        var linked = 0;
        var copied = 0;
        var done = 0;

        foreach (var src in files)
        {
            ct.ThrowIfCancellationRequested();
            var rel = Path.GetRelativePath(srcPath, src);
            var dst = Path.Combine(dstRoot, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);

            if (File.Exists(dst))
            {
                done++;
                continue;
            }

            var copy = copyGlobs.Any(g => GlobMatch(rel, g));
            try
            {
                if (!copy && CreateHardLinkW(dst, src, IntPtr.Zero))
                {
                    linked++;
                }
                else
                {
                    File.Copy(src, dst, false);
                    copied++;
                }
            }
            catch (IOException) when (File.Exists(dst))
            {
                // raced with a resume; the file is there either way
            }

            done++;
            if (done % 20 == 0) progress?.Report(done);
        }

        progress?.Report(done);
        return new LinkResult(linked, copied, files.Count);
    }

    public static List<FileStamp> Snapshot(string dir)
    {
        var list = new List<FileStamp>();
        if (!Directory.Exists(dir)) return list;
        foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
        {
            var info = new FileInfo(f);
            list.Add(new FileStamp
            {
                Rel = Path.GetRelativePath(dir, f),
                Size = info.Length,
                Mtime = info.LastWriteTimeUtc.Ticks
            });
        }
        return list;
    }

    public static List<string> Verify(string dir, List<FileStamp> snapshot)
    {
        var changed = new List<string>();
        foreach (var stamp in snapshot)
        {
            var path = Path.Combine(dir, stamp.Rel);
            var info = new FileInfo(path);
            if (!info.Exists || info.Length != stamp.Size || info.LastWriteTimeUtc.Ticks != stamp.Mtime)
                changed.Add(stamp.Rel);
        }
        return changed;
    }

    public static bool GlobMatch(string relPath, string pattern)
    {
        var rel = relPath.Replace('\\', '/');
        var pat = pattern.Replace('\\', '/');

        if (pat.EndsWith("/**"))
            return rel.StartsWith(pat[..^3] + "/", StringComparison.OrdinalIgnoreCase);

        var rx = "^" + Regex.Escape(pat)
            .Replace(@"\*\*", ".*")
            .Replace(@"\*", @"[^/]*")
            .Replace(@"\?", ".") + "$";

        return Regex.IsMatch(rel, rx, RegexOptions.IgnoreCase)
               || Regex.IsMatch(Path.GetFileName(rel), rx, RegexOptions.IgnoreCase);
    }
}
