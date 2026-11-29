using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using ViceLauncher.Model;
using ViceLauncher.Services;

namespace ViceLauncher;

/// <summary>Adds or edits a runner that is not on the tracker.</summary>
public partial class RunnerWindow : Window
{
    private readonly Action _saved;
    private readonly string _originalId = "";
    private readonly Settings? _settings;
    private readonly List<string> _taken;

    public RunnerWindow(Action saved, RunnerEntry? existing = null,
                        IEnumerable<string>? takenIds = null, Settings? settings = null)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => WindowChrome.Apply(this);

        _saved = saved;
        _settings = settings;
        _taken = takenIds?.ToList() ?? new List<string>();
        RemoveButton.Visibility = Visibility.Collapsed;

        if (existing is not null)
        {
            _originalId = existing.Id;
            Title = "Edit runner";
            HeadingText.Text = "Edit runner";
            BlurbText.Text = "Change how this custom runner installs and starts. It is stored on this PC only.";
            RemoveButton.Visibility = Visibility.Visible;
            NameBox.Text = existing.Name;
            RepoBox.Text = existing.Recipe.Repo.Length > 0 ? existing.Recipe.Repo : existing.Repo;
            BranchBox.Text = existing.Recipe.Branch;
            ExeBox.Text = existing.Recipe.Run.Exe;
            ArgsBox.Text = existing.Recipe.Run.Args;
            WorkBox.Text = existing.Recipe.Run.WorkingDir;
            NotesBox.Text = existing.Notes;
            GpuBox.Text = string.Join(", ", existing.Gpu);
            AssetBox.Text = existing.Recipe.Source.Asset;

            SourceBox.SelectedIndex = existing.Recipe.Source.Type switch
            {
                "release" => 1,
                "setup-cmd" => 2,
                _ => 0
            };

            DestBox.SelectedIndex = string.Equals(existing.Recipe.Source.Dest, "game",
                StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        }

        UpdateHint();
        UpdateSourceState();
    }

    private void Name_Changed(object sender, TextChangedEventArgs e)
    {
        UpdateHint();
        UpdateSourceState();
    }

    private void Source_Changed(object sender, SelectionChangedEventArgs e) => UpdateSourceState();

    private void UpdateSourceState()
    {
        if (AssetBox is null) return;

        var release = SourceBox.SelectedIndex == 1;
        AssetBox.IsEnabled = release;
        DestBox.IsEnabled = SourceBox.SelectedIndex != 0;
    }

    private void UpdateHint()
    {
        if (HintText is null) return;

        var id = Slug(NameBox.Text);
        HintText.Text = id.Length == 0
            ? "The name becomes the runner's id."
            : "Saved as “" + id + "”. It joins the table with the other ports.";
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        var repo = RepoBox.Text.Trim();
        var exe = ExeBox.Text.Trim();

        if (name.Length == 0 || repo.Length == 0 || exe.Length == 0)
        {
            StatusText.Text = "A name, a repository and an executable are required.";
            return;
        }

        var id = _originalId.Length > 0 ? _originalId : Slug(name);
        if (id.Length == 0)
        {
            StatusText.Text = "That name has no letters or digits to make an id from.";
            return;
        }

        var collides = RecipeStore.ShippedExists(id) && !RunnerCatalog.IsUserEntry(id);
        var duplicate = _taken.Any(t => t.Equals(id, StringComparison.OrdinalIgnoreCase)) &&
                        !id.Equals(_originalId, StringComparison.OrdinalIgnoreCase);

        if (collides || duplicate)
        {
            StatusText.Text = "That id is already used by a port in the list; pick a different name.";
            return;
        }

        var entry = new RunnerEntry
        {
            Id = id,
            Name = name,
            Repo = repo,
            Branch = string.IsNullOrWhiteSpace(BranchBox.Text) ? "main" : BranchBox.Text.Trim(),
            Approach = "Custom runner",
            Gpu = GpuBox.Text.Split(new[] { ',', '/' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(g => g.Trim().ToUpperInvariant()).ToArray(),
            Notes = NotesBox.Text.Trim(),
            Recipe = new Recipe
            {
                Id = id,
                Repo = repo,
                Branch = string.IsNullOrWhiteSpace(BranchBox.Text) ? "main" : BranchBox.Text.Trim(),
                Source = new SourceSpec
                {
                    Type = SourceBox.SelectedIndex switch
                    {
                        1 => "release",
                        2 => "git",
                        _ => "git"
                    },
                    Asset = string.IsNullOrWhiteSpace(AssetBox.Text) ? "*.zip" : AssetBox.Text.Trim(),
                    Dest = DestBox.SelectedIndex == 1 ? "game" : "app"
                },
                Prep = new PrepSpec
                {
                    Type = SourceBox.SelectedIndex == 2 ? "setup-cmd" : "none"
                },
                Run = new RunSpec
                {
                    Exe = exe,
                    Args = ArgsBox.Text.Trim(),
                    WorkingDir = WorkBox.Text.Trim()
                },
                Notes = NotesBox.Text.Trim()
            }
        };

        try
        {
            RunnerCatalog.SaveUserEntry(entry);
            _saved();
            Close();
        }
        catch (Exception ex)
        {
            StatusText.Text = "Could not save: " + ex.Message;
        }
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        var id = _originalId.Length > 0 ? _originalId : Slug(NameBox.Text);

        if (!RunnerCatalog.IsUserEntry(id))
        {
            StatusText.Text = "Nothing to remove: that runner was not added here.";
            return;
        }

        var answer = MessageBox.Show(this,
            "Remove “" + id + "” from the list? Its install folder stays on disk.",
            "ViceLauncher", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (answer != MessageBoxResult.OK) return;

        RunnerCatalog.RemoveUserEntry(id);

        if (_settings is not null && PortStore.PortExists(_settings, id))
        {
            var dir = PathService.PortDir(_settings, id);
            var delete = MessageBox.Show(this,
                "Also delete the port's folder?\n\n" + dir +
                "\n\nThis removes its files, links and downloads. Your GTA VI folder is not touched.",
                "ViceLauncher", MessageBoxButton.YesNo, MessageBoxImage.Question);

            if (delete == MessageBoxResult.Yes)
            {
                try { FsUtil.DeleteTree(dir); }
                catch (Exception ex) { StatusText.Text = "The folder could not be removed: " + ex.Message; }
            }
        }

        _saved();
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    private static string Slug(string name)
    {
        var chars = name.Trim().ToLowerInvariant()
            .Select(c => char.IsLetterOrDigit(c) ? c : '-')
            .ToArray();

        var slug = new string(chars);
        while (slug.Contains("--")) slug = slug.Replace("--", "-");
        return slug.Trim('-');
    }
}
