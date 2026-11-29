using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using ViceLauncher.Model;
using ViceLauncher.Services;
using Forms = System.Windows.Forms;

namespace ViceLauncher;

public partial class SettingsWindow : Window
{
    private static readonly (string Label, int Minutes)[] Intervals =
    {
        ("Never", 0), ("15 min", 15), ("30 min", 30), ("1 h", 60), ("3 h", 180), ("6 h", 360)
    };

    private readonly Settings _settings;
    private readonly Rig _rig;
    private readonly Action<string> _setGameFolder;
    private readonly Action<string> _setPortsFolder;
    private GameFolderScan? _scan;
    private bool _ready;

    public Action<bool>? ThemeChanged { get; set; }
    public Func<Task>? CheckNow { get; set; }

    public SettingsWindow(Settings settings, Rig rig, GameFolderScan? scan,
                          Action<string> setGameFolder, Action<string> setPortsFolder)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => WindowChrome.Apply(this);

        _settings = settings;
        _rig = rig;
        _scan = scan;
        _setGameFolder = setGameFolder;
        _setPortsFolder = setPortsFolder;

        if (string.Equals(settings.Theme, "light", StringComparison.OrdinalIgnoreCase)) LightRadio.IsChecked = true;
        else DarkRadio.IsChecked = true;

        BuildIntervals();
        StartCheck.IsChecked = settings.CheckOnStart;
        AutoPorts.IsChecked = settings.AutoUpdatePorts;
        AutoApp.IsChecked = settings.AutoUpdateApp;
        MinimiseCheck.IsChecked = settings.MinimiseOnLaunch;
        ConsoleCheck.IsChecked = settings.ShowConsole;
        NotifyCheck.IsChecked = settings.NotifyNewPorts;

        RefreshFolders();
        RigText.Text = rig.Summary;
        VersionText.Text = "ViceLauncher " + AppUpdater.Current.ToString(3) + " · " + AppContext.BaseDirectory;
        UpdateLastCheck();

        _ready = true;
    }

    private void BuildIntervals()
    {
        foreach (var (label, minutes) in Intervals)
        {
            var button = new RadioButton
            {
                Style = (Style)FindResource("Segment"),
                Content = label,
                GroupName = "interval",
                Tag = minutes,
                Padding = new Thickness(10, 5, 10, 5),
                IsChecked = _settings.CheckIntervalMinutes == minutes
            };
            button.Checked += (_, _) =>
            {
                if (!_ready) return;
                _settings.CheckIntervalMinutes = minutes;
                PortStore.SaveSettings(_settings);
            };
            IntervalPanel.Children.Add(button);
        }
    }

    private void RefreshFolders()
    {
        GameFolderText.Text = string.IsNullOrWhiteSpace(_settings.GameFolder) ? "not set" : _settings.GameFolder;
        PortsFolderText.Text = PathService.Workspace(_settings);
        LogsText.Text = DebugLog.Folder;

        ScanText.Text = _scan is null
            ? ""
            : _scan.LooksLikeGame ? "found " + _scan.Summary : "no game files found in that folder";
    }

    private void UpdateLastCheck()
    {
        LastCheckText.Text = string.IsNullOrWhiteSpace(_settings.LastCheckUtc)
            ? "never checked"
            : "last checked " + MainWindow.Ago(DateTime.Parse(_settings.LastCheckUtc).ToUniversalTime());
    }

    private void Theme_Checked(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        var dark = DarkRadio.IsChecked == true;
        _settings.Theme = dark ? "dark" : "light";
        PortStore.SaveSettings(_settings);
        ThemeChanged?.Invoke(dark);
    }

    private async void ChangeFolder_Click(object sender, RoutedEventArgs e)
    {
        var folder = PickFolder("Select the folder that holds your GTA VI install. It is only ever read.", _settings.GameFolder);
        if (folder is null) return;

        _setGameFolder(folder);
        _scan = null;
        ScanText.Text = "Counting game files…";
        _scan = await Task.Run(() => SystemInfo.Scan(folder));
        RefreshFolders();
    }

    private void ChangePorts_Click(object sender, RoutedEventArgs e)
    {
        var folder = PickFolder("Select the folder where ports should install.", PathService.Workspace(_settings));
        if (folder is null) return;

        _setPortsFolder(folder);
        RefreshFolders();
    }

    private void OpenPorts_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var path = PathService.Workspace(_settings);
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch { }
    }

    private void OpenLogs_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(DebugLog.Folder);
            Process.Start(new ProcessStartInfo(DebugLog.Folder) { UseShellExecute = true });
        }
        catch { }
    }

    private void StartCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        _settings.CheckOnStart = StartCheck.IsChecked == true;
        PortStore.SaveSettings(_settings);
    }

    private void AutoPorts_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        _settings.AutoUpdatePorts = AutoPorts.IsChecked == true;
        PortStore.SaveSettings(_settings);
    }

    private void AutoApp_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        _settings.AutoUpdateApp = AutoApp.IsChecked == true;
        PortStore.SaveSettings(_settings);
    }

    private void Minimise_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        _settings.MinimiseOnLaunch = MinimiseCheck.IsChecked == true;
        PortStore.SaveSettings(_settings);
    }

    private void Console_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        _settings.ShowConsole = ConsoleCheck.IsChecked == true;
        PortStore.SaveSettings(_settings);
    }

    private void Notify_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        _settings.NotifyNewPorts = NotifyCheck.IsChecked == true;
        PortStore.SaveSettings(_settings);
    }

    private async void CheckNow_Click(object sender, RoutedEventArgs e)
    {
        if (CheckNow is null) return;
        CheckNowButton.IsEnabled = false;
        CheckNowButton.Content = "Checking…";
        try
        {
            await CheckNow();
            UpdateLastCheck();
        }
        finally
        {
            CheckNowButton.Content = "Check now";
            CheckNowButton.IsEnabled = true;
        }
    }

    private static string? PickFolder(string description, string? current)
    {
        using var dialog = new Forms.FolderBrowserDialog
        {
            Description = description,
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true
        };

        if (!string.IsNullOrWhiteSpace(current) && Directory.Exists(current))
            dialog.SelectedPath = current;

        return dialog.ShowDialog() == Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.SelectedPath)
            ? dialog.SelectedPath
            : null;
    }

    private void Done_Click(object sender, RoutedEventArgs e) => Close();
}
