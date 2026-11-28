using System;
using System.IO;
using System.Linq;
using System.Windows;
using ViceLauncher.Services;

namespace ViceLauncher;

public partial class App : Application
{
    public static bool DarkTheme { get; private set; } = true;

    public void ApplyTheme(bool dark)
    {
        DarkTheme = dark;
        var source = new Uri(dark ? "Theme/Dark.xaml" : "Theme/Light.xaml", UriKind.Relative);
        var dict = (ResourceDictionary)LoadComponent(source);
        Resources.MergedDictionaries[0] = dict;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        PathService.MigrateLocal();

        if (e.Args.Any(a => string.Equals(a, "--selftest", StringComparison.OrdinalIgnoreCase)))
        {
            Shutdown(SelfTest.Run());
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            try
            {
                PathService.EnsureLocal();
                File.AppendAllText(Path.Combine(PathService.LocalRoot, "crash.log"),
                    DateTime.Now + " " + args.Exception + Environment.NewLine);
            }
            catch { }
            MessageBox.Show(args.Exception.Message, "VI Ports", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }
}
