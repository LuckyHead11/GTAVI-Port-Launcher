using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ViceLauncher.Model;

namespace ViceLauncher.Services;

/// <summary>What the board says about one port, for the view inside the launcher.</summary>
public sealed record BoardPort(
    string Id, string Name, string Gpu, int Playing, int Online,
    int Reviews, double? Verdict, int? Score, bool Verified);

public sealed record BoardSnapshot(
    int Online, int Playing, int Installs, int Reviews, double? MeanVerdict,
    IReadOnlyList<BoardPort> Ports);

public static partial class BoardClient
{
    /// <summary>The whole board in one call, as the page reads it.</summary>
    public static async Task<BoardSnapshot?> BoardAsync(Settings s, CancellationToken ct = default)
    {
        try
        {
            using var res = await Http.GetAsync(BaseUrl(s) + "/api/board", ct);
            if (!res.IsSuccessStatusCode) return null;

            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;

            var ports = new List<BoardPort>();
            if (root.TryGetProperty("ports", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var port in list.EnumerateArray())
                {
                    ports.Add(new BoardPort(
                        Str(port, "id"),
                        Str(port, "name"),
                        Str(port, "gpu"),
                        Int(port, "playing"),
                        Int(port, "online"),
                        Int(port, "reviews"),
                        Num(port, "verdict"),
                        IntOrNull(port, "score"),
                        port.TryGetProperty("verified", out var v) && v.ValueKind == JsonValueKind.True));
                }
            }

            var reviews = root.TryGetProperty("reviews", out var summary) ? summary : default;
            var total = reviews.ValueKind == JsonValueKind.Object ? Int(reviews, "total") : 0;

            double? mean = null;
            if (total > 0 && reviews.TryGetProperty("verdict", out var spread) && spread.ValueKind == JsonValueKind.Object)
            {
                double sum = 0;
                foreach (var entry in spread.EnumerateObject())
                    if (int.TryParse(entry.Name, out var score))
                        sum += score * entry.Value.GetInt32();
                mean = Math.Round(sum / total, 1);
            }

            return new BoardSnapshot(
                Int(root, "online"), Int(root, "playing"), Int(root, "installs"), total, mean, ports);
        }
        catch (Exception ex)
        {
            DebugLog.Write("board", "board view failed: " + ex.Message);
            return null;
        }
    }

    private static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static int Int(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : 0;

    private static int? IntOrNull(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : null;

    private static double? Num(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var n) ? n : null;
}
