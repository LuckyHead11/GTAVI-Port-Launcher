using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using ViceLauncher.Model;
using ViceLauncher.Services;
using Forms = System.Windows.Forms;

namespace ViceLauncher;

public partial class SettingsWindow : Window
{
    private readonly Settings _settings;
    private readonly Rig _rig;
    private readonly Action<string> _setGameFolder;
    private GameFolderScan? _scan;
    private bool _ready;

    public Action<bool>? ThemeChanged { get; set; }
    public Func<Task>? CheckNow { get; set; }

    public SettingsWindow(Settings settings, Rig rig, GameFolderScan? scan, Action<string> setGameFolder)
    {
        InitializeComponent();

        _settings = settings;
        _rig = rig;
        _scan = scan;
        _setGameFolder = setGameFolder;

        if (string.Equals(settings.Theme, "light", StringComparison.OrdinalIgnoreCase)) LightRadio.IsChecked = true;
        else DarkRadio.IsChecked = true;

        GameFolderText.Text = string.IsNullOrWhiteSpace(settings.GameFolder)
            ? "not set — the launcher cannot install anything until you pick it"
            : settings.GameFolder;
        WorkspaceText.Text = PathService.Workspace(settings);
        HourlyCheck.IsChecked = settings.AutoCheckHourly;
        NotifyCheck.IsChecked = settings.NotifyNewPorts;
        RigText.Text = rig.Summary;
        VersionText.Text = "ViceLauncher " + AppUpdater.Current.ToString(3) + " · " + AppContext.BaseDirectory;
        UpdateScanText();
        UpdateLastCheck();

        _ready = true;
    }

    private void UpdateScanText()
    {
        if (string.IsNullOrWhiteSpace(_settings.GameFolder))
        {
            ScanText.Text = "";
            return;
        }
        ScanText.Text = _scan is null
            ? "not scanned yet"
            : _scan.LooksLikeGame ? "found " + _scan.Summary : "no game files found in that folder";
    }

    private void UpdateLastCheck()
    {
        LastCheckText.Text = string.IsNullOrWhiteSpace(_settings.LastCheckUtc)
            ? "never"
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

    private void ChangeFolder_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new Forms.FolderBrowserDialog
        {
            Description = "Select the folder that holds your GTA VI Xbox install. It is only ever read.",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false
        };

        if (!string.IsNullOrWhiteSpace(_settings.GameFolder)) dialog.SelectedPath = _settings.GameFolder;
        if (dialog.ShowDialog() != Forms.DialogResult.OK || string.IsNullOrWhiteSpace(dialog.SelectedPath)) return;

        var folder = dialog.SelectedPath;
        _setGameFolder(folder);
        GameFolderText.Text = _settings.GameFolder ?? folder;
        WorkspaceText.Text = PathService.Workspace(_settings);
        _scan = SystemInfo.Scan(folder);
        UpdateScanText();
    }

    private void OpenWorkspace_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var path = PathService.Workspace(_settings);
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch { }
    }

    private void Hourly_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        _settings.AutoCheckHourly = HourlyCheck.IsChecked == true;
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

    private void Done_Click(object sender, RoutedEventArgs e) => Close();
}
