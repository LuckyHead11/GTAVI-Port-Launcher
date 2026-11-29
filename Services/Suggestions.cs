using System;

namespace ViceLauncher.Services;

/// <summary>
/// The link the "Suggest" button opens: GitHub's new-issue form with the title, the description and
/// the suggestion label already filled in. Nothing is posted from here; the user submits it.
/// </summary>
public static class Suggestions
{
    public const string Repo = "LuckyHead11/ViceLauncher";
    public const string Label = "suggestion";

    /// <summary>Browsers and GitHub both get unhappy with very long query strings.</summary>
    public const int BodyLimit = 4000;

    public static string Url(string title, string body, string version, string os)
    {
        var text = (body ?? "").Trim();
        if (text.Length > BodyLimit) text = text[..BodyLimit].TrimEnd() + "...";
        var footer = $"\n\n---\nViceLauncher {version} on {os}";
        return $"https://github.com/{Repo}/issues/new?labels={Label}" +
               "&title=" + Uri.EscapeDataString((title ?? "").Trim()) +
               "&body=" + Uri.EscapeDataString(text + footer);
    }
}
