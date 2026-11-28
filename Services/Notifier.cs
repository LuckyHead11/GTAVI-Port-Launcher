using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace VIPorts.Services;

/// <summary>A tray icon whose balloons are the desktop notification: no extra dependency, no toast package.</summary>
public sealed class Notifier : IDisposable
{
    private readonly NotifyIcon _icon;

    public Notifier()
    {
        _icon = new NotifyIcon
        {
            Text = "Port Watch VI Launcher",
            Visible = true,
            Icon = LoadIcon()
        };
    }

    public void Notify(string title, string body)
    {
        try
        {
            _icon.ShowBalloonTip(6000, title, body, ToolTipIcon.None);
        }
        catch
        {
            // a notification is not worth crashing a scan for
        }
    }

    private static Icon LoadIcon()
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "app.ico");
            if (File.Exists(path)) return new Icon(path);
        }
        catch { }
        try
        {
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe)) return Icon.ExtractAssociatedIcon(exe) ?? SystemIcons.Application;
        }
        catch { }
        return SystemIcons.Application;
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
