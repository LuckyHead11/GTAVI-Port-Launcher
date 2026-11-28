using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ViceLauncher.Model;
using ViceLauncher.Services;

namespace ViceLauncher;

public partial class MainWindow : Window
{
    private readonly Settings _settings = PortStore.LoadSettings();
    private readonly ObservableCollection<PortRow> _rows = new();
    private readonly StringBuilder _log = new();
    private readonly List<FlagOption> _flags = new();
    private readonly DispatcherTimer _checkTimer = new() { Interval = TimeSpan.FromHours(1) };
    private readonly DispatcherTimer _clockTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private readonly DispatcherTimer _logTimer = new() { Interval = TimeSpan.FromMilliseconds(120) };

    private Rig _rig = Rig.Unknown;
    private GameFolderScan? _scan;
    private Notifier? _notifier;
    private AppRelease? _appRelease;

    private Dictionary<string, string> _options = new();
    private Effort? _effort;
    private PortRow? _row;
    private Recipe? _recipe;
    private PortState _state = new();
    private CancellationTokenSource? _installCts;
    private CancellationTokenSource? _runCts;
    private bool _busy;
    private bool _running;
    private bool _restoring;
    private string? _installingId;
    private Effort? _launchOwner;
    private System.Diagnostics.Process? _currentProcess;

    private ProgressBar? _bar;
    private TextBlock? _phaseText;
    private Button? _primary;
    private Button? _cancel;
    private Button? _uninstall;
    private TextBox? _logBox;
    private Button? _logToggle;
    private Button? _copyLog;
    private bool _logVisible;
    private StackPanel? _optionsHost;

    public MainWindow()
    {
        InitializeComponent();
        PortList.ItemsSource = _rows;

        if (string.Equals(_settings.Theme, "light", StringComparison.OrdinalIgnoreCase)) ApplyTheme(false);
        else ApplyTheme(true);

        SourceInitialized += (_, _) => ApplyWindowTheme();
        _logTimer.Tick += (_, _) => { _logTimer.Stop(); RefreshLogBox(); };
        _checkTimer.Tick += async (_, _) => await LoadPortsAsync(true, notify: true);
        _clockTimer.Tick += (_, _) => UpdateCheckText();

        Closing += (_, _) =>
        {
            OnClosingCleanup();
            _notifier?.Dispose();
        };

        Loaded += async (_, _) =>
        {
            await Task.Run(() => { _rig = SystemInfo.Detect(); });
            if (!string.IsNullOrWhiteSpace(_settings.GameFolder))
            {
                var folder = _settings.GameFolder!;
                _scan = await Task.Run(() => SystemInfo.Scan(folder));
            }
            if (_settings.AutoCheckHourly) _checkTimer.Start();
            _clockTimer.Start();
            TrackerText.Text = "";
            await LoadPortsAsync(true, notify: true);
        };
    }

    // ---------------------------------------------------------------- tracker

    private async Task LoadPortsAsync(bool force, bool notify)
    {
        ShowCheck(true, force ? "Checking the tracker…" : "Loading…");
        try
        {
            var result = await TrackerClient.LoadAsync(force);

            foreach (var effort in result.Top) effort.Fit = Score.Fit(effort, _rig);

            var ordered = result.Top
                .Where(e => e.Fps > 0 || PortStore.PortExists(_settings, e.Id))
                .OrderByDescending(e => e.Fit)
                .ThenByDescending(e => e.Percent)
                .ToList();
            for (var i = 0; i < ordered.Count; i++) ordered[i].Rank = i + 1;

            var selectedId = (_effort?.Id) ?? _settings.SelectedPort;
            _restoring = true;
            _rows.Clear();
            for (var i = 0; i < ordered.Count; i++)
                _rows.Add(new PortRow(ordered[i], PortStore.LoadState(_settings, ordered[i].Id), i == 0 && ordered[i].Fit > 0));
            _restoring = false;

            PortCountText.Text = ordered.Count + " playable";

            var now = result.FetchedAt ?? DateTime.UtcNow;
            _settings.LastCheckUtc = now.ToString("o");
            var fresh = DetectNewPorts(ordered);
            PortStore.SaveSettings(_settings);

            TrackerText.Text = result.Offline
                ? $"offline · last data {Ago(now)}"
                : $"checked {Ago(now)}";

            StatusText.Text = result.Top.Count == 0
                ? $"Could not read the tracker: {result.Error}"
                : $"{ordered.Count} public ports · best for your rig: {ordered.FirstOrDefault()?.Name ?? "none"}";

            var pick = _rows.FirstOrDefault(r => r.Effort.Id == selectedId) ?? _rows.FirstOrDefault();
            if (pick is not null) PortList.SelectedItem = pick;
            else BuildDetail();

            _ = CheckPortUpdatesAsync();
            _ = CheckAppUpdateAsync();

            if (notify) NotifyNewPorts(fresh);
        }
        catch (Exception ex)
        {
            StatusText.Text = "Tracker failed: " + ex.Message;
        }
        finally
        {
            ShowCheck(false, null);
        }
    }

    private List<Effort> DetectNewPorts(List<Effort> ordered)
    {
        var ids = ordered.Select(e => e.Id).ToList();
        var known = _settings.KnownPorts;

        // First run: everything is new, but nothing is "news".
        if (known.Count == 0)
        {
            _settings.KnownPorts = ids;
            return new List<Effort>();
        }

        var fresh = ordered.Where(e => !known.Contains(e.Id)).ToList();
        foreach (var id in ids)
            if (!known.Contains(id)) known.Add(id);

        return fresh;
    }

    private void NotifyNewPorts(List<Effort> fresh)
    {
        if (!_settings.NotifyNewPorts) return;

        var interesting = fresh.Where(e => e.Fit >= 70).OrderByDescending(e => e.Fit).Take(3).ToList();
        if (interesting.Count == 0) return;

        var title = interesting.Count == 1 ? "New GTA VI port" : $"{interesting.Count} new GTA VI ports";
        var body = string.Join("\n", interesting.Select(e => $"{e.Name} — fit {e.Fit}/100, {e.Fps:0} fps ({(e.Gpu.Length > 0 ? string.Join("/", e.Gpu) : "any GPU")})"));
        try
        {
            _notifier ??= new Notifier();
            _notifier.Notify(title, body);
        }
        catch
        {
            // no tray, no Explorer, no notification: never let that break a check
        }
    }

    private void ShowCheck(bool checking, string? label)
    {
        if (checking)
        {
            CheckBar.Visibility = Visibility.Visible;
            CheckBar.IsIndeterminate = true;
            CheckText.Text = label ?? "Checking…";
            CheckText.Foreground = Brush("TextBrush");
        }
        else
        {
            CheckBar.Visibility = Visibility.Collapsed;
            CheckBar.IsIndeterminate = false;
            UpdateCheckText();
        }
    }

    private void UpdateCheckText()
    {
        if (CheckBar.Visibility == Visibility.Visible) return;
        if (string.IsNullOrWhiteSpace(_settings.LastCheckUtc) ||
            !DateTime.TryParse(_settings.LastCheckUtc, null, System.Globalization.DateTimeStyles.RoundtripKind, out var last))
        {
            CheckText.Text = "not checked yet";
            CheckText.Foreground = Brush("MutedBrush");
            return;
        }
        CheckText.Text = "checked " + Ago(last);
        CheckText.Foreground = Brush("MutedBrush");
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        RefreshButton.IsEnabled = false;
        SettingsButton.IsEnabled = false;
        await LoadPortsAsync(true, notify: true);
        RefreshButton.IsEnabled = true;
        SettingsButton.IsEnabled = true;
    }

    // ---------------------------------------------------------------- selection

    private void PortList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PortList.SelectedItem is not PortRow row) return;

        try
        {
            _row = row;
            _effort = row.Effort;
            if (!_restoring)
            {
                _settings.SelectedPort = _effort.Id;
                PortStore.SaveSettings(_settings);
            }

            _state = PortStore.LoadState(_settings, _effort.Id);
            _recipe = RecipeStore.Load(_effort.Id);
            if (string.IsNullOrWhiteSpace(_recipe.Repo)) _recipe.Repo = _effort.Repo;

            RefreshStatePaths(_effort, _recipe, _state);

            LoadFlags();
            BuildDetail();
        }
        catch (Exception ex)
        {
            StatusText.Text = "Could not open " + row.Name + ": " + ex.Message;
        }
    }

    /// <summary>
    /// The recipe decides where a port lives. A workspace rename (or a new version) leaves the
    /// stored absolute path stale, which would hide the Launch button even though the port is there.
    /// </summary>
    private void RefreshStatePaths(Effort effort, Recipe recipe, PortState state)
    {
        var exe = InstallEngine.ResolvePath(_settings, effort.Id, recipe.Run.Exe);
        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe)) return;

        var work = InstallEngine.ResolvePath(_settings, effort.Id, recipe.Run.WorkingDir) ?? state.WorkDir;
        var changed = !string.Equals(state.Exe, exe, StringComparison.OrdinalIgnoreCase)
                      || !string.Equals(state.WorkDir, work, StringComparison.OrdinalIgnoreCase);

        state.Exe = exe;
        state.WorkDir = work;
        if (changed) PortStore.SaveState(_settings, effort.Id, state);
    }

    private void LoadFlags()
    {
        if (_effort is null || _recipe is null) return;

        _flags.Clear();
        var cached = PortStore.LoadFlagCache(_settings, _effort.Id);
        _flags.AddRange(FlagScanner.Merge(_recipe.Flags, cached));

        _options = PortStore.LoadOptions(_settings, _effort.Id);
        foreach (var flag in _flags)
        {
            var on = _options.TryGetValue(flag.Key, out var stored)
                ? stored == "1"
                : string.Equals(flag.Default, "1", StringComparison.Ordinal);
            var value = _options.TryGetValue(flag.Key + ":value", out var storedValue)
                ? storedValue
                : flag.Default;

            flag.IsChecked = on;
            flag.Value = flag.Kind == FlagKind.Switch ? null : value;
        }

        // An install from an older build may predate the current scanner: fill the gap once.
        if (_state.IsReady && !PortStore.FlagCacheExists(_settings, _effort.Id)) _ = RescanFlagsAsync();
    }

    // ---------------------------------------------------------------- detail

    private void BuildDetail()
    {
        DetailPanel.Children.Clear();
        _bar = null;
        _phaseText = null;
        _primary = null;
        _cancel = null;
        _uninstall = null;
        _logBox = null;
        _logToggle = null;
        _copyLog = null;
        _optionsHost = null;

        if (_effort is null || _recipe is null)
        {
            DetailPanel.Children.Add(Muted("Choose a port on the left."));
            return;
        }

        var e = _effort;

        var head = new DockPanel { LastChildFill = true };
        var title = new TextBlock { Text = e.Name, Style = (Style)FindResource("H1") };
        DockPanel.SetDock(title, Dock.Left);
        head.Children.Add(title);

        var rank = new TextBlock
        {
            Text = $"{e.Rank:00}",
            Style = (Style)FindResource("Mono"),
            Foreground = Brush("MutedBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            FontSize = 12
        };
        head.Children.Add(rank);
        DetailPanel.Children.Add(head);

        var badges = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        badges.Children.Add(Chip(e.Gpu.Length > 0 ? string.Join(" / ", e.Gpu) : "any GPU"));
        if (!string.IsNullOrWhiteSpace(e.Approach)) badges.Children.Add(Chip(e.Approach));
        badges.Children.Add(Chip($"{e.Stars} ★"));
        badges.Children.Add(Chip(e.Repo));
        DetailPanel.Children.Add(badges);

        DetailPanel.Children.Add(VerdictCard(e));

        DetailPanel.Children.Add(new TextBlock
        {
            Text = e.Summary,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 660,
            Margin = new Thickness(0, 16, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left
        });

        Section("PROS", e.Highlights.Take(4).ToArray(), Brush("TextBrush"));
        Section("CONS", e.Blockers.Take(4).ToArray(), Brush("MutedBrush"));

        DetailPanel.Children.Add(new Border { Style = (Style)FindResource("Divider") });

        BuildSetupBlock();
        DetailPanel.Children.Add(new Border { Style = (Style)FindResource("Divider") });
        BuildOptionsBlock();

        if (!string.IsNullOrWhiteSpace(_recipe.Notes))
        {
            DetailPanel.Children.Add(new TextBlock
            {
                Text = _recipe.Notes,
                Style = (Style)FindResource("Meta"),
                MaxWidth = 660,
                Margin = new Thickness(0, 14, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left
            });
        }

        UpdateActions();
        UpdateProgress(null);
        RefreshLogBox();
    }

    private UIElement VerdictCard(Effort e)
    {
        var card = new Border
        {
            Background = Brush("PanelBrush"),
            BorderBrush = Brush("LineBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(16, 14, 16, 14),
            Margin = new Thickness(0, 16, 0, 0),
            MaxWidth = 660,
            HorizontalAlignment = HorizontalAlignment.Left
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        var hasBuild = e.Fps > 0;

        left.Children.Add(new TextBlock
        {
            Text = hasBuild ? e.Fit.ToString() : "–",
            FontSize = 30,
            FontWeight = FontWeights.SemiBold,
            Foreground = hasBuild ? Brush("AccentBrush") : Brush("MutedBrush"),
            LineHeight = 32
        });
        left.Children.Add(new TextBlock
        {
            Text = hasBuild ? "fit / 100" : "no build",
            Style = (Style)FindResource("Meta"),
            FontSize = 10,
            Margin = new Thickness(0, -2, 0, 0)
        });
        left.Children.Add(new TextBlock
        {
            Text = Score.FitLabel(e.Fit),
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = hasBuild ? Brush("TextBrush") : Brush("MutedBrush"),
            Margin = new Thickness(0, 5, 0, 0),
            MaxWidth = 92,
            TextWrapping = TextWrapping.Wrap
        });
        grid.Children.Add(left);

        var right = new StackPanel();
        Grid.SetColumn(right, 2);
        right.Children.Add(new TextBlock
        {
            Text = "ON YOUR RIG",
            Style = (Style)FindResource("H2"),
            Margin = new Thickness(0, 0, 0, 3)
        });
        right.Children.Add(new TextBlock
        {
            Text = Score.FitReason(e, _rig, e.Fit),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
            MaxWidth = 470,
            HorizontalAlignment = HorizontalAlignment.Left
        });

        var bar = new ProgressBar
        {
            Style = (Style)FindResource("Bar"),
            Height = 5,
            Minimum = 0,
            Maximum = 100,
            Value = e.Percent,
            Margin = new Thickness(0, 12, 0, 0),
            MaxWidth = 470,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        right.Children.Add(bar);

        var facts = new List<string> { $"{e.Percent:0.#}% to a finished port" };
        if (e.Fps > 0) facts.Add($"{e.Fps:0} fps");
        facts.Add(Score.RenderLabel(e.Render).ToLowerInvariant());
        if (e.Story > 0) facts.Add(Score.StoryLabel(e.Story).ToLowerInvariant());

        right.Children.Add(new TextBlock
        {
            Text = string.Join(" · ", facts),
            Style = (Style)FindResource("Meta"),
            FontSize = 11,
            Margin = new Thickness(0, 6, 0, 0),
            MaxWidth = 470,
            HorizontalAlignment = HorizontalAlignment.Left
        });

        grid.Children.Add(right);
        card.Child = grid;
        return card;
    }

    private void Section(string header, string[] lines, Brush foreground)
    {
        if (lines.Length == 0) return;

        var host = new StackPanel
        {
            Margin = new Thickness(0, 16, 0, 0),
            MaxWidth = 660,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        host.Children.Add(new TextBlock { Text = header, Style = (Style)FindResource("H2") });

        foreach (var line in lines)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            grid.Children.Add(new TextBlock
            {
                Text = "–",
                Foreground = ReferenceEquals(foreground, Brush("MutedBrush")) ? Brush("MutedBrush") : Brush("AccentBrush"),
                FontSize = 12
            });

            var body = new TextBlock
            {
                Text = line,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12.5,
                Foreground = foreground
            };
            Grid.SetColumn(body, 1);
            grid.Children.Add(body);
            host.Children.Add(grid);
        }

        DetailPanel.Children.Add(host);
    }

    private void BuildSetupBlock()
    {
        DetailPanel.Children.Add(new TextBlock
        {
            Text = _state.IsReady ? "SETUP · INSTALLED" : "SETUP",
            Style = (Style)FindResource("H2")
        });

        var folder = _settings.GameFolder;
        var path = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(folder) ? "No game folder yet — open Settings and point it at your GTA VI folder." : folder,
            Style = (Style)FindResource("Mono"),
            Foreground = Brush(string.IsNullOrWhiteSpace(folder) ? "WarnBrush" : "MutedBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 660,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 4)
        };
        DetailPanel.Children.Add(path);

        if (_scan is not null && _scan.LooksLikeGame)
        {
            DetailPanel.Children.Add(new TextBlock
            {
                Text = "found " + _scan.Summary,
                Style = (Style)FindResource("Meta"),
                FontSize = 11,
                Margin = new Thickness(0, 0, 0, 10)
            });
        }
        else
        {
            path.Margin = new Thickness(0, 0, 0, 12);
        }

        if (_row is { NeedsUpdate: true })
        {
            var box = new Border
            {
                Background = Brush("PanelBrush"),
                BorderBrush = Brush("WarnBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 2, 0, 12),
                MaxWidth = 660,
                HorizontalAlignment = HorizontalAlignment.Left
            };

            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = "Update available",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold
            });
            stack.Children.Add(new TextBlock
            {
                Text = "installed "
                       + (string.IsNullOrWhiteSpace(_state.InstalledRef) ? "an older release" : UpdateChecker.Short(_state.InstalledRef))
                       + " · latest " + UpdateChecker.Short(_row.LatestRef),
                Style = (Style)FindResource("Meta"),
                FontSize = 11.5,
                Margin = new Thickness(0, 3, 0, 8)
            });

            var updateButtons = new StackPanel { Orientation = Orientation.Horizontal };
            var openRelease = new Button
            {
                Style = (Style)FindResource("Secondary"),
                Content = "Open release",
                Margin = new Thickness(0, 0, 8, 0)
            };
            openRelease.Click += (_, _) => OpenPath(_row?.UpdateUrl ?? "https://github.com/" + _effort?.Repo);
            updateButtons.Children.Add(openRelease);

            var go = new Button
            {
                Style = (Style)FindResource("Primary"),
                Content = "Update now",
                Padding = new Thickness(16, 6, 16, 6)
            };
            go.Click += UpdateNow_Click;
            updateButtons.Children.Add(go);

            stack.Children.Add(updateButtons);
            box.Child = stack;
            DetailPanel.Children.Add(box);
        }

        var toolchain = _recipe is not null && _recipe.Prep.Type is "cargo" or "setup-cmd"
            ? Toolchain.MissingReason(true)
            : null;
        if (toolchain is not null)
        {
            var warn = new Border
            {
                Background = Brush("PanelBrush"),
                BorderBrush = Brush("WarnBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 2, 0, 12),
                MaxWidth = 660,
                HorizontalAlignment = HorizontalAlignment.Left
            };

            var warnStack = new StackPanel();
            warnStack.Children.Add(new TextBlock
            {
                Text = "This port builds from source, and this PC is missing part of the toolchain.",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap
            });
            warnStack.Children.Add(new TextBlock
            {
                Text = toolchain,
                Style = (Style)FindResource("Meta"),
                FontSize = 11.5,
                Margin = new Thickness(0, 4, 0, 8),
                MaxWidth = 620,
                HorizontalAlignment = HorizontalAlignment.Left
            });

            var fix = new Button
            {
                Style = (Style)FindResource("Secondary"),
                Content = Toolchain.HasCargo ? "Install C++ build tools" : "Install Rust",
                HorizontalAlignment = HorizontalAlignment.Left
            };
            fix.Click += InstallToolchain_Click;
            warnStack.Children.Add(fix);

            warn.Child = warnStack;
            DetailPanel.Children.Add(warn);
        }
        else if (_recipe is not null && _recipe.Prep.Type is "cargo" or "setup-cmd" && Toolchain.UsesGnu)
        {
            DetailPanel.Children.Add(new TextBlock
            {
                Text = "No C++ workload found, so this builds with Rust's GNU toolchain instead — no admin needed. The first build downloads it once.",
                Style = (Style)FindResource("Meta"),
                FontSize = 11,
                MaxWidth = 640,
                Margin = new Thickness(0, 0, 0, 12),
                HorizontalAlignment = HorizontalAlignment.Left
            });
        }

        _bar = new ProgressBar
        {
            Style = (Style)FindResource("Bar"),
            Height = 6,
            Visibility = Visibility.Collapsed
        };
        DetailPanel.Children.Add(new Border
        {
            Child = _bar,
            MaxWidth = 660,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0, 2, 0, 0)
        });

        _phaseText = new TextBlock
        {
            Style = (Style)FindResource("Meta"),
            Margin = new Thickness(0, 7, 0, 0),
            MaxWidth = 660,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        DetailPanel.Children.Add(_phaseText);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 14, 0, 0)
        };

        _primary = new Button { Style = (Style)FindResource("Primary") };
        _primary.Click += Primary_Click;
        buttons.Children.Add(_primary);

        _cancel = new Button
        {
            Style = (Style)FindResource("Secondary"),
            Content = "Cancel",
            Margin = new Thickness(8, 0, 0, 0),
            Visibility = Visibility.Collapsed
        };
        _cancel.Click += (_, _) => _installCts?.Cancel();
        buttons.Children.Add(_cancel);

        var open = new Button
        {
            Style = (Style)FindResource("Secondary"),
            Content = "Open folder",
            Margin = new Thickness(8, 0, 0, 0)
        };
        open.Click += (_, _) => OpenPath(PathService.PortDir(_settings, _effort!.Id));
        buttons.Children.Add(open);

        _uninstall = new Button
        {
            Style = (Style)FindResource("Ghost"),
            Content = "Uninstall",
            Margin = new Thickness(8, 0, 0, 0),
            Visibility = PortStore.PortExists(_settings, _effort!.Id) ? Visibility.Visible : Visibility.Collapsed
        };
        _uninstall.Click += Uninstall_Click;
        buttons.Children.Add(_uninstall);

        var repo = new Button
        {
            Style = (Style)FindResource("Ghost"),
            Content = "Repository",
            Margin = new Thickness(8, 0, 0, 0)
        };
        repo.Click += (_, _) => OpenPath("https://github.com/" + (_effort?.Repo ?? ""));
        buttons.Children.Add(repo);

        _logToggle = new Button
        {
            Style = (Style)FindResource("Ghost"),
            Content = "Log",
            Margin = new Thickness(8, 0, 0, 0),
            IsEnabled = false
        };
        _logToggle.Click += (_, _) =>
        {
            _logVisible = !_logVisible;
            RefreshLogBox();
        };
        buttons.Children.Add(_logToggle);

        DetailPanel.Children.Add(buttons);

        _logBox = new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            FontSize = 11,
            Height = 168,
            Margin = new Thickness(0, 14, 0, 0),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Visibility = Visibility.Collapsed,
            MaxWidth = 660,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        DetailPanel.Children.Add(_logBox);
    }

    private void BuildOptionsBlock()
    {
        var header = new DockPanel { LastChildFill = false };
        header.Children.Add(new TextBlock
        {
            Text = "OPTIONS · APPLIED AT LAUNCH",
            Style = (Style)FindResource("H2"),
            Margin = new Thickness(0)
        });

        var copyLog = new Button
        {
            Style = (Style)FindResource("Ghost"),
            Content = "Copy log",
            HorizontalAlignment = HorizontalAlignment.Right,
            IsEnabled = _log.Length > 0
        };
        copyLog.Click += (_, _) =>
        {
            if (_log.Length == 0) return;
            try { Clipboard.SetText(_log.ToString()); } catch { }
        };
        _copyLog = copyLog;
        DockPanel.SetDock(copyLog, Dock.Right);
        header.Children.Add(copyLog);
        DetailPanel.Children.Add(header);

        _optionsHost = new StackPanel { Margin = new Thickness(0, 4, 0, 0), MaxWidth = 660, HorizontalAlignment = HorizontalAlignment.Left };
        DetailPanel.Children.Add(_optionsHost);

        if (_flags.Count == 0)
        {
            _optionsHost.Children.Add(Muted("No documented flags found for this build."));
            return;
        }

        foreach (var flag in _flags)
            _optionsHost.Children.Add(FlagRow(flag, _effort!));
    }

    private UIElement FlagRow(FlagOption flag, Effort effort)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };

        var line = new DockPanel { LastChildFill = true };
        var box = new CheckBox
        {
            Style = (Style)FindResource("Check"),
            IsChecked = flag.IsChecked,
            Content = new TextBlock
            {
                Text = flag.Label,
                FontFamily = new FontFamily("Cascadia Mono, Consolas"),
                FontSize = 12
            },
            Margin = new Thickness(0)
        };

        if (!string.IsNullOrWhiteSpace(flag.Desc))
            box.ToolTip = flag.Desc;

        box.Checked += (_, _) => SaveFlag(flag, effort, true);
        box.Unchecked += (_, _) => SaveFlag(flag, effort, false);
        DockPanel.SetDock(box, Dock.Left);
        line.Children.Add(box);

        if (flag.Kind != FlagKind.Switch)
        {
            var valueBox = new TextBox
            {
                Text = flag.Value ?? "",
                Width = 150,
                HorizontalAlignment = HorizontalAlignment.Right,
                IsEnabled = flag.IsChecked
            };
            valueBox.TextChanged += (_, _) =>
            {
                flag.Value = valueBox.Text;
                _options[flag.Key + ":value"] = valueBox.Text;
                PortStore.SaveOptions(_settings, effort.Id, _options);
            };
            box.Checked += (_, _) => valueBox.IsEnabled = true;
            box.Unchecked += (_, _) => valueBox.IsEnabled = false;
            DockPanel.SetDock(valueBox, Dock.Right);
            line.Children.Add(valueBox);
        }

        stack.Children.Add(line);

        if (!string.IsNullOrWhiteSpace(flag.Desc))
        {
            stack.Children.Add(new TextBlock
            {
                Text = flag.Desc,
                Style = (Style)FindResource("Meta"),
                FontSize = 11.5,
                Margin = new Thickness(24, 3, 0, 0),
                MaxWidth = 620,
                HorizontalAlignment = HorizontalAlignment.Left
            });
        }

        return stack;
    }

    private void SaveFlag(FlagOption flag, Effort effort, bool on)
    {
        flag.IsChecked = on;
        _options[flag.Key] = on ? "1" : "0";
        PortStore.SaveOptions(_settings, effort.Id, _options);
    }

    // ---------------------------------------------------------------- actions

    private async void Primary_Click(object sender, RoutedEventArgs e)
    {
        if (_effort is null || _recipe is null) return;

        if (_running)
        {
            _runCts?.Cancel();
            // Cancel stops the wait; killing the tree here makes Stop immediate and total even if the
            // child ignores the token (or the launcher is closing at the same time).
            try { _currentProcess?.Kill(true); } catch { }
            return;
        }

        if (_busy) return;

        if (!_state.IsReady && !_state.CanLaunch || (_state.Phase is "Failed" or "Cancelled" or "NotInstalled"))
        {
            await InstallAsync();
            return;
        }

        await LaunchAsync();
    }

    private async Task InstallAsync()
    {
        var effort = _effort;
        var recipe = _recipe;
        var row = _row;
        if (effort is null || recipe is null) return;
        if (string.IsNullOrWhiteSpace(_settings.GameFolder) || !Directory.Exists(_settings.GameFolder))
        {
            StatusText.Text = "Set your GTA VI folder in Settings first.";
            return;
        }

        // Work on a copy of the state: the user may select another port while this runs.
        var state = PortStore.LoadState(_settings, effort.Id);
        state.Phase = "Fetching";
        PortStore.SaveState(_settings, effort.Id, state);

        _busy = true;
        _installingId = effort.Id;
        _installCts = new CancellationTokenSource();
        _log.Clear();
        _logVisible = false;
        AppendLog("Installing " + effort.Name + " from " + effort.Repo);
        UpdateActions();

        var engine = new InstallEngine(_settings, effort, recipe);
        var progress = new Progress<InstallProgress>(p =>
        {
            if (!ReferenceEquals(_effort, effort)) return;
            UpdateProgress(p);
            row?.SetPhase(p.Phase.ToString());
        });

        var log = new Action<string>(line => Dispatcher.BeginInvoke(new Action(() => AppendLog(line))));

        try
        {
            state = await Task.Run(() => engine.InstallAsync(state, progress, log, _installCts.Token));
            PortStore.SaveState(_settings, effort.Id, state);
            row?.Update(state, effort);

            if (ReferenceEquals(_effort, effort))
            {
                _state = state;
                _ = RescanFlagsAsync();
                UpdateProgress(new InstallProgress(Phase.Ready, 100, "Installed · " + Ago(state.InstalledAt ?? DateTime.UtcNow)));
                StatusText.Text = effort.Name + " is installed.";
                if (_uninstall is not null) _uninstall.Visibility = Visibility.Visible;
                row?.SetUpdate(false, null, null);
                _ = CheckPortUpdatesAsync();
            }
            else
            {
                StatusText.Text = effort.Name + " finished installing.";
            }
        }
        catch (OperationCanceledException)
        {
            state.Phase = "Cancelled";
            state.LastError = "Cancelled.";
            PortStore.SaveState(_settings, effort.Id, state);
            row?.Update(state, effort);
            _logVisible = true;
            AppendLog("Cancelled.");
            if (ReferenceEquals(_effort, effort))
            {
                _state = state;
                UpdateProgress(new InstallProgress(Phase.Cancelled, null, "Cancelled."));
            }
        }
        catch (Exception ex)
        {
            state.Phase = "Failed";
            state.LastError = ex.Message;
            PortStore.SaveState(_settings, effort.Id, state);
            row?.Update(state, effort);
            _logVisible = true;
            AppendLog("FAILED: " + ex.Message);
            if (ReferenceEquals(_effort, effort))
            {
                _state = state;
                UpdateProgress(new InstallProgress(Phase.Failed, null, ex.Message));
                StatusText.Text = "Install failed: " + ex.Message;
            }
        }
        finally
        {
            _busy = false;
            _installingId = null;
            _installCts?.Dispose();
            _installCts = null;
            SaveInstallLog(effort);
            if (ReferenceEquals(_effort, effort)) UpdateActions();
        }
    }

    private async Task CheckPortUpdatesAsync()
    {
        using var gate = new System.Threading.SemaphoreSlim(3);
        var rows = _rows.ToList();

        var checks = rows.Select(async row =>
        {
            await gate.WaitAsync();
            try
            {
                var state = PortStore.LoadState(_settings, row.Effort.Id);
                if (!state.IsReady)
                {
                    await Dispatcher.InvokeAsync(() => row.SetUpdate(false, null, null));
                    return;
                }

                var recipe = RecipeStore.Load(row.Effort.Id);
                if (string.IsNullOrWhiteSpace(recipe.Repo)) return;

                var status = await UpdateChecker.CheckAsync(row.Effort, recipe, state,
                    PathService.PortDir(_settings, row.Effort.Id), CancellationToken.None);
                if (status is null) return;

                await Dispatcher.InvokeAsync(() =>
                {
                    row.SetUpdate(status.Available, status.Url, status.LatestRef);
                    if (ReferenceEquals(_effort, row.Effort)) BuildDetail();
                });
            }
            catch
            {
                // an update check is allowed to fail quietly
            }
            finally
            {
                gate.Release();
            }
        });

        await Task.WhenAll(checks);
    }

    private async Task CheckAppUpdateAsync()
    {
        if (_appRelease is not null) return;

        try
        {
            var release = await AppUpdater.LatestAsync(CancellationToken.None);
            if (release is null) return;

            _appRelease = release;
            Dispatcher.Invoke(() =>
            {
                AppUpdateButton.Content = "Update · " + release.Tag;
                AppUpdateButton.Visibility = Visibility.Visible;
                StatusText.Text = "ViceLauncher " + release.Tag + " is available.";
            });
        }
        catch
        {
            // no update feed reachable: the app still works
        }
    }

    private void AppUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_appRelease is null) return;

        var dialog = new AppUpdateWindow(_appRelease) { Owner = this };
        dialog.ShowDialog();
        if (dialog.Updated)
        {
            AppendLog("Updating to " + _appRelease.Tag + " and restarting…");
            Application.Current.Shutdown();
        }
    }

    private async void UpdateNow_Click(object sender, RoutedEventArgs e)
    {
        await InstallAsync();
    }

    private void SaveInstallLog(Effort effort)
    {
        try
        {
            var dir = PathService.LogsDir(_settings, effort.Id);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, $"install-{DateTime.Now:yyyyMMdd-HHmmss}.log"), _log.ToString());
        }
        catch
        {
            // the install result matters more than the log file
        }
    }

    private void InstallToolchain_Click(object sender, RoutedEventArgs e)
    {
        var args = Toolchain.HasCargo
            ? Toolchain.BuildToolsWinget
            : "install --id Rustlang.Rustup -e --accept-package-agreements --accept-source-agreements";

        try
        {
            Process.Start(new ProcessStartInfo("winget", args)
            {
                UseShellExecute = true,
                Verb = "runas"
            });
            AppendLog("Started the installer. Approve the Windows prompt, then press Retry install.");
            StatusText.Text = "Installer started — approve the Windows prompt, then press Retry install.";
            AppendLog("Command: winget " + args);
        }
        catch (Exception ex)
        {
            StatusText.Text = "Could not start the installer: " + ex.Message;
            AppendLog("Fix manually: winget " + args);
        }
    }

    private void Uninstall_Click(object sender, RoutedEventArgs e)
    {
        if (_effort is null) return;

        var answer = MessageBox.Show(this,
            $"Remove {_effort.Name} from this PC?\n\nThis deletes its workspace (the port's files, its downloaded release and its saves) but never your GTA VI folder.",
            "ViceLauncher", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (answer != MessageBoxResult.OK) return;

        try
        {
            var dir = PathService.PortDir(_settings, _effort.Id);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);

            _state = new PortState();
            PortStore.SaveState(_settings, _effort.Id, _state);
            _row?.Update(_state, _effort);
            _log.Clear();
            _logVisible = false;
            StatusText.Text = _effort.Name + " uninstalled.";
            BuildDetail();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not remove it: " + ex.Message, "ViceLauncher",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task RescanFlagsAsync()
    {
        var effort = _effort;
        var recipe = _recipe;
        var state = _state;
        if (effort is null || recipe is null) return;

        try
        {
            var readme = await FlagScanner.FetchReadmeAsync(recipe, CancellationToken.None);
            var exe = state.Exe is not null && File.Exists(state.Exe) ? state.Exe : null;
            var scanned = await FlagScanner.ScanAsync(recipe, readme, exe, CancellationToken.None);

            if (!ReferenceEquals(_effort, effort) || !ReferenceEquals(_recipe, recipe)) return;

            // No README and no exe output: keep the list we already had rather than shrink to the recipe.
            if (string.IsNullOrWhiteSpace(readme) && exe is null)
            {
                if (!PortStore.FlagCacheExists(_settings, effort.Id))
                    PortStore.SaveFlagCache(_settings, effort.Id, recipe.Flags);
                return;
            }

            // Only the recipe and a fresh scan: merging the old cache back in would keep retired flags forever.
            var merged = FlagScanner.Merge(recipe.Flags, scanned);
            _flags.Clear();
            _flags.AddRange(merged);

            foreach (var flag in _flags)
            {
                var on = _options.TryGetValue(flag.Key, out var stored)
                    ? stored == "1"
                    : string.Equals(flag.Default, "1", StringComparison.Ordinal);
                flag.IsChecked = on;
                if (flag.Kind != FlagKind.Switch && string.IsNullOrWhiteSpace(flag.Value))
                    flag.Value = flag.Default;
            }

            PortStore.SaveFlagCache(_settings, effort.Id, _flags);
            if (_optionsHost is not null)
            {
                _optionsHost.Children.Clear();
                foreach (var flag in _flags) _optionsHost.Children.Add(FlagRow(flag, effort));
            }
        }
        catch
        {
            // the recipe list is still usable
        }
    }

    private async Task LaunchAsync()
    {
        var effort = _effort;
        var recipe = _recipe;
        var state = _state;
        if (effort is null || recipe is null) return;

        // The recipe is the source of truth: an install made by an older build keeps a stale path.
        var exe = InstallEngine.ResolvePath(_settings, effort.Id, recipe.Run.Exe);
        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe)) exe = state.Exe;
        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
        {
            // A release can rename or move its binary between versions; find the real one instead of failing.
            var discovered = FindPortExecutable(effort);
            if (discovered is not null)
            {
                exe = discovered;
                AppendLog("Auto-fix: the recipe path was missing, using " + Path.GetFileName(discovered) + " from the port folder.");
            }
        }
        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
        {
            StatusText.Text = "No executable for this port yet. Install it first.";
            return;
        }

        var work = InstallEngine.ResolvePath(_settings, effort.Id, recipe.Run.WorkingDir)
                   ?? state.WorkDir
                   ?? PathService.PortDir(_settings, effort.Id);

        string args;
        try
        {
            args = Runner.BuildArgs(recipe, _flags, PathService.GameDir(_settings, effort.Id),
                InstallEngine.FindGameExe(PathService.GameDir(_settings, effort.Id)));
        }
        catch (Exception ex)
        {
            StatusText.Text = ex.Message;
            AppendLog("Cannot launch: " + ex.Message);
            return;
        }

        var env = Runner.BuildEnv(_flags);

        _running = true;
        _launchOwner = effort;
        _runCts = new CancellationTokenSource();
        UpdateActions();
        SetLaunchStatus("Starting…");

        LaunchAttempt? attempt = null;
        try
        {
            attempt = await RunOnceAsync(exe, work, args, env);

            // A fast failure with a command-line complaint: these packages often ship a launcher and a
            // separate engine binary. Retry once against the engine, which is what runs a title.
            if (attempt.ExitCode != 0 && attempt.Elapsed < TimeSpan.FromSeconds(25))
            {
                var retry = FindEngineFallback(effort, attempt.Output, exe);
                if (retry is not null)
                {
                    AppendLog("Auto-fix: that command was rejected, so this build runs its engine directly. Starting "
                              + Path.GetFileName(retry.Value.Exe) + " run …");
                    attempt = await RunOnceAsync(retry.Value.Exe, work, retry.Value.Args, env);
                }
            }

            // Some builds want the game executable on the command line unless they sit inside the game folder.
            if (attempt.ExitCode != 0 && attempt.Elapsed < TimeSpan.FromSeconds(25) &&
                attempt.Output.Contains("beside this program", StringComparison.OrdinalIgnoreCase))
            {
                var gameExe = InstallEngine.FindGameExe(PathService.GameDir(_settings, effort.Id));
                if (gameExe is not null)
                {
                    AppendLog("Auto-fix: this build needs the game executable as an argument. Retrying with it.");
                    attempt = await RunOnceAsync(exe, work, $"play \"{gameExe}\"", env);
                }
            }

            state.Phase = "Stopped";
            if (attempt.Window is not null)
            {
                SetLaunchStatus("Running · " + attempt.Window);
                StatusText.Text = "Game window: " + attempt.Window;
            }
            else if (attempt.ExitCode == 0)
            {
                SetLaunchStatus("Closed");
            }
            else
            {
                SetLaunchStatus($"Exited after {attempt.Elapsed.TotalSeconds:0}s (code {attempt.ExitCode})");
                ExplainFailure(attempt.Output);
            }
        }
        catch (OperationCanceledException)
        {
            AppendLog("Stopped.");
            state.Phase = "Stopped";
        }
        catch (Exception ex)
        {
            AppendLog("Could not start: " + ex.Message);
            _logVisible = true;
            RefreshLogBox();
            StatusText.Text = "Launch failed: " + ex.Message;
            ExplainFailure(ex.Message);
        }
        finally
        {
            _running = false;
            _launchOwner = null;
            _currentProcess = null;
            _runCts?.Dispose();
            _runCts = null;

            var changed = InstallEngine.VerifyGameFolder(state);
            if (changed.Count > 0)
            {
                var names = string.Join(", ", changed.Take(3));
                AppendLog($"WARNING: {changed.Count} game file(s) changed since the last check: {names}");
                StatusText.Text = $"{changed.Count} game file(s) changed — the port wrote through a link.";
                if (!string.IsNullOrWhiteSpace(state.GameRoot))
                    state.Snapshot = Hardlinker.Snapshot(state.GameRoot!);
            }

            if (attempt is not null && attempt.Window is null && attempt.ExitCode != 0)
                _logVisible = true;

            SaveLaunchLog(effort);
            PortStore.SaveState(_settings, effort.Id, state);

            if (ReferenceEquals(_effort, effort))
            {
                _state = state;
                _row?.Update(state, effort);
                UpdateActions();
                RefreshLogBox();
            }
        }
    }

    private sealed record LaunchAttempt(int ExitCode, TimeSpan Elapsed, string? Window, string Output);

    private async Task<LaunchAttempt> RunOnceAsync(string exe, string work, string args, Dictionary<string, string> env)
    {
        var mark = _log.Length;
        var started = DateTime.UtcNow;
        string? window = null;
        AppendLog("> " + exe + (args.Length > 0 ? " " + args : ""));

        var code = await Task.Run(() => Runner.RunAsync(exe, work, args, env,
            line => Dispatcher.BeginInvoke(new Action(() => AppendLog(line))),
            _runCts!.Token,
            proc =>
            {
                _currentProcess = proc;
                _ = WatchWindowAsync(proc, title => window = title);
            },
            _recipe?.Run.Stdin));

        var output = _log.Length > mark ? _log.ToString(mark, _log.Length - mark) : "";
        return new LaunchAttempt(code, DateTime.UtcNow - started, window, output);
    }

    private async Task WatchWindowAsync(System.Diagnostics.Process process, Action<string> onWindow)
    {
        var warnedAboutInput = false;

        for (var i = 0; i < 300; i++)
        {
            await Task.Delay(1000);
            if (process.HasExited) return;

            string title;
            try { title = process.MainWindowTitle; } catch { return; }
            if (!string.IsNullOrWhiteSpace(title))
            {
                onWindow(title);
                await Dispatcher.InvokeAsync(() =>
                {
                    AppendLog("Game window: " + title);
                    SetLaunchStatus("Running · " + title);
                });
                return;
            }

            // No window after half a minute, and the last output looks like a question: say so.
            if (!warnedAboutInput && i >= 30)
            {
                warnedAboutInput = true;
                var tail = _log.Length > 600 ? _log.ToString(_log.Length - 600, 600) : _log.ToString();
                var asks = System.Text.RegularExpressions.Regex.IsMatch(tail,
                    @"\[[Yy]/[Nn]\]|\([yYnN]/[yYnN]\)|press any key|continue\?",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);

                if (asks)
                {
                    await Dispatcher.InvokeAsync(() =>
                    {
                        AppendLog("This build is asking a question. The launcher already closed its input, so it is using the default answer.");
                        AppendLog("If it stays here, add a \"stdin\" answer to the recipe for this port.");
                        AppendLog("Log: " + Path.Combine(PathService.LogsDir(_settings, _effort?.Id ?? "port"),
                            "latest launch file in this folder"));
                    });
                }
            }
        }
    }

    private string? FindPortExecutable(Effort effort)
    {
        var port = PathService.PortDir(_settings, effort.Id);
        if (!Directory.Exists(port)) return null;

        var noise = new[] { "unins", "vcredist", "vc_redist", "unitycrash", "crashreport", "dxsetup", "dotnet" };

        return Directory.EnumerateFiles(port, "*.exe", SearchOption.AllDirectories)
            .Where(f => !noise.Any(n => Path.GetFileName(f).Contains(n, StringComparison.OrdinalIgnoreCase)))
            .Select(f => new FileInfo(f))
            .OrderByDescending(f => Guess(f.Name))
            .ThenByDescending(f => f.Length)
            .FirstOrDefault()?.FullName;

        static int Guess(string name)
        {
            var n = name.ToLowerInvariant();
            var score = 0;
            if (n.Contains("engine")) score += 4;
            if (n.Contains("play")) score += 3;
            if (n.Contains("victory") || n.Contains("kelvar") || n.Contains("dexnom")) score += 2;
            if (n is "kelvaroq.exe" or "setup.exe") score -= 3;
            return score;
        }
    }

    private (string Exe, string Args)? FindEngineFallback(Effort effort, string log, string currentExe)
    {
        var rejected = log.Contains("unrecognized subcommand", StringComparison.OrdinalIgnoreCase)
                       || log.Contains("Usage:", StringComparison.OrdinalIgnoreCase)
                       || log.Contains("unknown command", StringComparison.OrdinalIgnoreCase);
        if (!rejected) return null;

        var gameExe = InstallEngine.FindGameExe(PathService.GameDir(_settings, effort.Id));
        if (gameExe is null) return null;

        var app = PathService.AppDir(_settings, effort.Id);
        if (Directory.Exists(app))
        {
            var engine = Directory.EnumerateFiles(app, "*engine*.exe", SearchOption.AllDirectories)
                .FirstOrDefault(f => !Path.GetFileName(f).Contains("desktop", StringComparison.OrdinalIgnoreCase));
            if (engine is not null) return (engine, $"run \"{gameExe}\" --execute");
        }

        // No separate engine: this binary is the engine, it just has no play subcommand.
        return (currentExe, $"run \"{gameExe}\" --execute");
    }

    private void ExplainFailure(string text)
    {
        if (text.Contains("VCRUNTIME140", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("MSVCP140", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("0xc000007b", StringComparison.OrdinalIgnoreCase))
            AppendLog("Fix: install the Microsoft Visual C++ x64 redistributable, then launch again: https://aka.ms/vs/17/release/vc_redist.x64.exe");

        if (text.Contains("not on PATH", StringComparison.OrdinalIgnoreCase) ||
            (text.Contains("cargo", StringComparison.OrdinalIgnoreCase) && text.Contains("not found", StringComparison.OrdinalIgnoreCase)))
            AppendLog("Fix: install Rust from rustup.rs with the MSVC toolchain, then press Retry install.");

        if (text.Contains("no such file", StringComparison.OrdinalIgnoreCase) &&
            text.Contains("game_scarlett_master", StringComparison.OrdinalIgnoreCase))
            AppendLog("Fix: the folder in Settings does not hold the game executable. Point it at the folder that does.");

        if (text.Contains("storage", StringComparison.OrdinalIgnoreCase) &&
            text.Contains("denied", StringComparison.OrdinalIgnoreCase))
            AppendLog("Fix: a port could not write its cache. Check that " + PathService.LocalRoot + " is writable.");
    }

    private void SaveLaunchLog(Effort effort)
    {
        try
        {
            var dir = PathService.LogsDir(_settings, effort.Id);
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, $"launch-{DateTime.Now:yyyyMMdd-HHmmss}.log");
            File.WriteAllText(path, _log.ToString());
            AppendLog("Log saved: " + path);
        }
        catch
        {
            // a log that cannot be written is not worth failing the launch for
        }
    }

    private void SetLaunchStatus(string text)
    {
        if (!ReferenceEquals(_effort, _launchOwner)) return;
        StatusText.Text = text;
        if (_phaseText is not null)
        {
            _phaseText.Text = text;
            _phaseText.Foreground = Brush("MutedBrush");
        }
        if (_bar is not null)
        {
            _bar.Visibility = Visibility.Collapsed;
            _bar.IsIndeterminate = false;
        }
    }
    private void UpdateActions()
    {
        if (_primary is null) return;

        var thisPortBusy = _busy && string.Equals(_installingId, _effort?.Id, StringComparison.Ordinal);

        _primary.IsEnabled = true;
        _cancel!.Visibility = thisPortBusy ? Visibility.Visible : Visibility.Collapsed;

        if (_uninstall is not null && _effort is not null)
            _uninstall.Visibility = PortStore.PortExists(_settings, _effort.Id) ? Visibility.Visible : Visibility.Collapsed;

        if (thisPortBusy)
        {
            _primary.Content = "Working…";
            _primary.IsEnabled = false;
            return;
        }

        if (_busy)
        {
            _primary.Content = "Installing another port…";
            _primary.IsEnabled = false;
            return;
        }

        if (_running)
        {
            _primary.Content = "Stop";
            return;
        }

        if (_state.CanLaunch)
        {
            _primary.Content = "Launch";
            return;
        }

        if (_state.IsReady)
        {
            _primary.Content = "Installed";
            _primary.IsEnabled = false;
            return;
        }

        if (string.IsNullOrWhiteSpace(_settings.GameFolder))
        {
            _primary.Content = "Install";
            _primary.IsEnabled = false;
            return;
        }

        _primary.Content = _state.Phase is "Failed" or "Cancelled" ? "Retry install" : "Install";
    }

    private void UpdateProgress(InstallProgress? p)
    {
        if (_bar is null || _phaseText is null) return;

        if (p is null)
        {
            if (_state.Phase is "Failed" or "Cancelled")
            {
                _bar.Visibility = Visibility.Visible;
                _bar.IsIndeterminate = false;
                _bar.Value = 0;
                _phaseText!.Text = _state.LastError ?? "";
                _phaseText.Foreground = Brush("DangerBrush");
            }
            else if (_state.IsReady)
            {
                _bar.Visibility = Visibility.Visible;
                _bar.IsIndeterminate = false;
                _bar.Value = 100;
                _phaseText!.Text = "Installed" + (_state.InstalledAt is null ? "" : " · " + Ago(_state.InstalledAt.Value));
                _phaseText.Foreground = Brush("MutedBrush");
            }
            else
            {
                _bar.Visibility = Visibility.Collapsed;
                _phaseText!.Text = "";
            }
            return;
        }

        _bar.Visibility = Visibility.Visible;
        _bar.IsIndeterminate = p.Percent is null && p.Phase is not (Phase.Failed or Phase.Cancelled);
        _bar.Value = p.Percent ?? 0;
        _phaseText!.Text = p.Detail;
        _phaseText.Foreground = p.Phase is Phase.Failed or Phase.Cancelled ? Brush("DangerBrush") : Brush("MutedBrush");
    }

    // ---------------------------------------------------------------- settings

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dialog = new SettingsWindow(_settings, _rig, _scan, ApplyGameFolder)
            {
                Owner = this
            };
        dialog.ThemeChanged = dark =>
        {
            ApplyTheme(dark);
            ApplyWindowTheme();
            if (_effort is not null) BuildDetail();
        };
        dialog.CheckNow = async () => await LoadPortsAsync(true, notify: true);

        dialog.ShowDialog();

            PortStore.SaveSettings(_settings);
            if (_settings.AutoCheckHourly) _checkTimer.Start(); else _checkTimer.Stop();
            UpdateCheckText();
            if (_effort is not null) BuildDetail();
            PortList.Items.Refresh();
        }
        catch (Exception ex)
        {
            StatusText.Text = "Settings failed: " + ex.Message;
            try
            {
                PathService.EnsureLocal();
                File.AppendAllText(Path.Combine(PathService.LocalRoot, "crash.log"),
                    DateTime.Now + " settings: " + ex + Environment.NewLine);
            }
            catch { }
        }
    }

    private async void ApplyGameFolder(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return;
        if (!Directory.Exists(folder))
        {
            StatusText.Text = "That folder does not exist.";
            return;
        }

        if (IsDriveRoot(folder))
        {
            MessageBox.Show(this,
                "Pick the folder that holds the game files, not the drive itself — the workspace would end up inside it.",
                "ViceLauncher", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _settings.GameFolder = folder;
        _settings.WorkspaceRoot = null;
        PortStore.SaveSettings(_settings);

        StatusText.Text = "Scanning " + folder + "…";
        _scan = await Task.Run(() => SystemInfo.Scan(folder));
        StatusText.Text = _scan.LooksLikeGame
            ? "Game folder: found " + _scan.Summary
            : "No GTA VI files found in that folder.";

        // Every stored state holds absolute paths from the old folder: an install no longer matches.
        foreach (var row in _rows)
        {
            var st = PortStore.LoadState(_settings, row.Effort.Id);
            if (!string.Equals(st.GameRoot, folder, StringComparison.OrdinalIgnoreCase))
            {
                st.Phase = "NotInstalled";
                st.LastError = null;
                st.Exe = null;
                st.WorkDir = null;
                st.GameRoot = null;
                st.Snapshot.Clear();
                PortStore.SaveState(_settings, row.Effort.Id, st);
            }
            row.Update(st, row.Effort);
        }

        if (_effort is not null)
        {
            _state = PortStore.LoadState(_settings, _effort.Id);
            BuildDetail();
        }
    }

    private static bool IsDriveRoot(string folder) =>
        string.Equals(Path.GetFullPath(folder).TrimEnd('\\'),
                      (Path.GetPathRoot(Path.GetFullPath(folder)) ?? "").TrimEnd('\\'),
                      StringComparison.OrdinalIgnoreCase);

    // ---------------------------------------------------------------- chrome

    private void ApplyTheme(bool dark)
    {
        if (App.Current is App app) app.ApplyTheme(dark);
        _settings.Theme = dark ? "dark" : "light";
        PortStore.SaveSettings(_settings);
    }

    private void Theme_Checked(object sender, RoutedEventArgs e) { }

    private void ApplyWindowTheme()
    {
        var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;

        var dark = App.DarkTheme ? 1 : 0;
        DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
        DwmSetWindowAttribute(handle, 19, ref dark, sizeof(int));

        var caption = App.DarkTheme ? 0x001E1A17 : 0x00FFFFFF;
        DwmSetWindowAttribute(handle, 35, ref caption, sizeof(int));
        var border = App.DarkTheme ? 0x00362F2A : 0x00DDE2E2;
        DwmSetWindowAttribute(handle, 34, ref border, sizeof(int));
        var text = App.DarkTheme ? 0x00EAE8E6 : 0x001A1614;
        DwmSetWindowAttribute(handle, 36, ref text, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    private void OnClosingCleanup()
    {
        _runCts?.Cancel();
        if (!_busy) return;

        _installCts?.Cancel();
        var id = _installingId;
        if (id is null) return;

        var state = PortStore.LoadState(_settings, id);
        state.Phase = "Failed";
        state.LastError = "interrupted";
        PortStore.SaveState(_settings, id, state);
    }

    // ---------------------------------------------------------------- helpers

    private void AppendLog(string line)
    {
        var text = line.Length > 400 ? line[..400] : line;
        _log.AppendLine(text);
        if (_log.Length > 200_000) _log.Remove(0, _log.Length - 150_000);
        if (_logVisible)
        {
            if (!_logTimer.IsEnabled) _logTimer.Start();
        }
        else
        {
            if (_logToggle is not null) _logToggle.IsEnabled = true;
            if (_copyLog is not null) _copyLog.IsEnabled = true;
        }
    }

    private void RefreshLogBox()
    {
        var hasLog = _log.Length > 0;
        if (_logToggle is not null)
        {
            _logToggle.IsEnabled = hasLog;
            _logToggle.Content = _logVisible ? "Hide log" : "Log";
        }
        if (_copyLog is not null) _copyLog.IsEnabled = hasLog;
        if (_logBox is null) return;

        var show = hasLog && _logVisible;
        _logBox.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) return;

        _logBox.Text = _log.ToString();
        _logBox.ScrollToEnd();
    }

    private UIElement Chip(string text)
    {
        return new Border
        {
            Style = (Style)FindResource("Chip"),
            Child = new TextBlock
            {
                Text = text,
                FontFamily = new FontFamily("Cascadia Mono, Consolas"),
                FontSize = 10.5,
                Foreground = Brush("MutedBrush")
            }
        };
    }

    private static TextBlock Muted(string text) => new()
    {
        Text = text,
        Foreground = (Brush)Application.Current.FindResource("MutedBrush"),
        TextWrapping = TextWrapping.Wrap
    };

    private static SolidColorBrush Brush(string key) =>
        (SolidColorBrush)Application.Current.FindResource(key);

    private void OpenPath(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            StatusText.Text = "Could not open: " + ex.Message;
        }
    }

    public static string Shorten(string value, int max) =>
        value.Length <= max ? value : "…" + value[^Math.Max(0, max - 1)..];

    public static string Ago(DateTime utc)
    {
        var span = DateTime.UtcNow - utc;
        if (span.TotalSeconds < 45) return "just now";
        if (span.TotalMinutes < 60) return $"{(int)span.TotalMinutes} min ago";
        if (span.TotalHours < 24) return $"{(int)span.TotalHours} h ago";
        return $"{(int)span.TotalDays} d ago";
    }
}

public sealed class PortRow : INotifyPropertyChanged
{
    private string _phase;
    private bool _needsUpdate;

    public PortRow(Effort effort, PortState state, bool isBest)
    {
        Effort = effort;
        _phase = state.Phase;
        IsBest = isBest;
    }

    public Effort Effort { get; }
    public bool IsBest { get; }
    public bool NeedsUpdate => _needsUpdate;
    public string? UpdateUrl { get; private set; }
    public string? LatestRef { get; private set; }
    public string Rank => Effort.Rank.ToString("00");
    public string Name => Effort.Name;

    public string Meta
    {
        get
        {
            if (Effort.Fps <= 0 && Effort.Playable < 1)
                return $"no build · {Effort.Percent:0.#}%";
            return $"fit {Effort.Fit} · {Effort.Fps:0} fps · {Effort.Percent:0.#}%";
        }
    }

    public Brush DotBrush => _needsUpdate
        ? (Brush)Application.Current.FindResource("WarnBrush")
        : _phase switch
        {
            "Ready" or "Running" or "Stopped" => (Brush)Application.Current.FindResource("SuccessBrush"),
            "Failed" or "Cancelled" => (Brush)Application.Current.FindResource("DangerBrush"),
            _ => Brushes.Transparent
        };

    public void SetUpdate(bool needsUpdate, string? url, string? latest)
    {
        _needsUpdate = needsUpdate;
        UpdateUrl = url;
        LatestRef = latest;
        OnPropertyChanged(nameof(NeedsUpdate));
        OnPropertyChanged(nameof(DotBrush));
    }

    public void SetPhase(string phase)
    {
        _phase = phase;
        OnPropertyChanged(nameof(DotBrush));
    }

    public void Update(PortState state, Effort effort)
    {
        _phase = state.Phase;
        OnPropertyChanged(nameof(DotBrush));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

