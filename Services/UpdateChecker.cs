using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ViceLauncher.Model;

namespace ViceLauncher.Services;

public sealed record UpdateStatus(bool Available, string? InstalledRef, string? LatestRef, string Url);

/// <summary>Asks the project's own repository whether the installed copy is behind.</summary>
public static class UpdateChecker
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ViceLauncher/1.4");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static async Task<UpdateStatus?> CheckAsync(Effort effort, Recipe recipe, PortState state, string portDir, CancellationToken ct)
    {
        if (!state.IsReady && !state.CanLaunch) return null;
        if (string.IsNullOrWhiteSpace(recipe.Repo)) return null;

        try
        {
            if (recipe.Source.Type == "release")
            {
                var json = await Http.GetStringAsync(
                    $"https://api.github.com/repos/{recipe.Repo}/releases/latest", ct);
                using var doc = JsonDocument.Parse(json);
                var tag = doc.RootElement.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
                if (tag.Length == 0) return null;

                var installed = state.InstalledRef;
                bool behind;
                if (installed is null)
                {
                    // Installed before this check existed: compare the release date with the install date.
                    var published = doc.RootElement.TryGetProperty("published_at", out var p)
                                    && DateTime.TryParse(p.GetString(), out var when)
                        ? when.ToUniversalTime()
                        : DateTime.MinValue;
                    behind = state.InstalledAt is null || published > state.InstalledAt.Value.ToUniversalTime().AddMinutes(-5);
                }
                else
                {
                    behind = !string.Equals(tag, installed, StringComparison.OrdinalIgnoreCase);
                }

                return new UpdateStatus(behind, installed ?? "unknown", tag,
                    $"https://github.com/{recipe.Repo}/releases");
            }

            var commitJson = await Http.GetStringAsync(
                $"https://api.github.com/repos/{recipe.Repo}/commits/{recipe.Branch}", ct);
            using var commit = JsonDocument.Parse(commitJson);
            var sha = commit.RootElement.TryGetProperty("sha", out var s) ? s.GetString() ?? "" : "";
            if (sha.Length == 0) return null;

            var current = state.InstalledRef
                          ?? Runner.RunCapture("git", Path.Combine(portDir, "app"), "rev-parse HEAD");
            if (string.IsNullOrWhiteSpace(current)) return null;

            var isBehind = !sha.StartsWith(current, StringComparison.OrdinalIgnoreCase) &&
                           !current.StartsWith(sha, StringComparison.OrdinalIgnoreCase);

            return new UpdateStatus(isBehind, current, sha,
                $"https://github.com/{recipe.Repo}/commits/{recipe.Branch}");
        }
        catch
        {
            return null;
        }
    }

    public static string Short(string? value) =>
        string.IsNullOrEmpty(value) ? "unknown" : value.Length <= 7 ? value : value[..7];
}
