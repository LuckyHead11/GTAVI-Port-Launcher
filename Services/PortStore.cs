using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ViceLauncher.Model;

namespace ViceLauncher.Services;

public static class PortStore
{
    private static readonly JsonSerializerOptions Opts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static Settings LoadSettings()
    {
        try
        {
            if (File.Exists(PathService.SettingsFile))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(PathService.SettingsFile), Opts) ?? new Settings();
        }
        catch { }
        return new Settings();
    }

    public static void SaveSettings(Settings s)
    {
        PathService.EnsureLocal();
        File.WriteAllText(PathService.SettingsFile, JsonSerializer.Serialize(s, Opts));
    }

    public static PortState LoadState(Settings s, string id)
    {
        var path = Path.Combine(PathService.PortDir(s, id), "state.json");
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<PortState>(File.ReadAllText(path), Opts) ?? new PortState();
        }
        catch { }
        return new PortState();
    }

    public static void SaveState(Settings s, string id, PortState state)
    {
        var dir = PathService.PortDir(s, id);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "state.json"), JsonSerializer.Serialize(state, Opts));
    }

    public static Dictionary<string, string> LoadOptions(Settings s, string id)
    {
        var path = Path.Combine(PathService.PortDir(s, id), "options.json");
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path), Opts)
                       ?? new Dictionary<string, string>();
        }
        catch { }
        return new Dictionary<string, string>();
    }

    public static void SaveOptions(Settings s, string id, Dictionary<string, string> options)
    {
        var dir = PathService.PortDir(s, id);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "options.json"), JsonSerializer.Serialize(options, Opts));
    }

    public static List<FlagOption> LoadFlagCache(Settings s, string id)
    {
        var path = Path.Combine(PathService.PortDir(s, id), "flags.json");        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<List<FlagOption>>(File.ReadAllText(path), Opts) ?? new List<FlagOption>();
        }
        catch { }
        return new List<FlagOption>();
    }

    public static void SaveFlagCache(Settings s, string id, List<FlagOption> flags)
    {
        var dir = PathService.PortDir(s, id);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "flags.json"), JsonSerializer.Serialize(flags, Opts));
    }

    public static bool FlagCacheExists(Settings s, string id) =>
        File.Exists(Path.Combine(PathService.PortDir(s, id), "flags.json"));

    public static bool PortExists(Settings s, string id) =>
        Directory.Exists(PathService.PortDir(s, id));
}
