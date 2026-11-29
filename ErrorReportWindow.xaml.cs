using System;
using System.Windows;
using ViceLauncher.Services;

namespace ViceLauncher;

public partial class ErrorReportWindow : Window
{
    private readonly string _title;
    private readonly string _body;

    public ErrorReportWindow(string title, string body, string subtitle)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => WindowChrome.Apply(this);
        _title = title;
        _body = body;

        SubtitleText.Text = subtitle;
        DetailsBox.Text = body;
    }

    private void Issue_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ErrorReporter.OpenIssue(_title, _body);
            StatusText.Text = "Opened in your browser. Review it, then submit.";
            IssueButton.IsEnabled = false;
        }
        catch (Exception ex)
        {
            StatusText.Text = "Could not open the browser: " + ex.Message;
        }
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_body);
            StatusText.Text = "Details copied.";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Could not copy: " + ex.Message;
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
