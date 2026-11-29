using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ViceLauncher.Model;

namespace ViceLauncher.Services;

public static class RecipeStore
{
    private static readonly JsonSerializerOptions Opts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private static string Dir => Path.Combine(AppContext.BaseDirectory, "Recipes");

    /// <summary>True only when this build ships a recipe of its own, not the generic fallback.</summary>
    public static bool HasRecipe(string id) =>
        RunnerCatalog.Has(id) || ShippedExists(id);

    public static bool ShippedExists(string id) => File.Exists(Path.Combine(Dir, id + ".json"));

    public static Recipe Load(string id)
    {
        var runner = RunnerCatalog.TryRecipe(id);
        if (runner is not null) return runner;

        var path = Path.Combine(Dir, id + ".json");
        if (!File.Exists(path))
        {
            var generic = Path.Combine(Dir, "_generic.json");
            if (File.Exists(generic))
            {
                var g = Read(generic);
                g.Id = id;
                return g;
            }
            return new Recipe { Id = id, Source = { Type = "manual" } };
        }
        return Read(path);
    }

    private static Recipe Read(string path)
    {
        var recipe = JsonSerializer.Deserialize<Recipe>(File.ReadAllText(path), Opts) ?? new Recipe();
        foreach (var f in recipe.Flags)
        {
            f.IsChecked = string.Equals(f.Default, "1", StringComparison.Ordinal) ||
                          string.Equals(f.Default, "true", StringComparison.OrdinalIgnoreCase);
            f.Value = f.Kind == FlagKind.Switch ? null : f.Default;
        }
        return recipe;
    }
}
