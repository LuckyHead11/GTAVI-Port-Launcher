using System;
using System.Diagnostics;
using System.Windows;
using ViceLauncher.Services;

namespace ViceLauncher;

public partial class ErrorReportWindow : Window
{
    private readonly string _title;
    private readonly string _body;
    private readonly string? _externalUrl;

    public ErrorReportWindow(string title, string body, string subtitle,
                             bool offerIssue = true,
                             string? externalUrl = null,
                             string header = "Something went wrong")
    {
        InitializeComponent();
        SourceInitialized += (_, _) => WindowChrome.Apply(this);
        _title = title;
        _body = body;
        _externalUrl = offerIssue ? null : externalUrl;

        HeaderText.Text = header;
        SubtitleText.Text = subtitle;
        DetailsBox.Text = body;

        if (offerIssue) return;

        // Not our bug: keep the details and the log, drop the invitation to report it to us.
        Title = header;
        DetailsLabel.Text = "DETAILS";
        ExportNote.Visibility = Visibility.Collapsed;

        if (string.IsNullOrWhiteSpace(externalUrl)) IssueButton.Visibility = Visibility.Collapsed;
        else IssueButton.Content = "Open port page";
    }

    private void Issue_Click(object sender, RoutedEventArgs e)
    {
        if (_externalUrl is not null)
        {
            try
            {
                Process.Start(new ProcessStartInfo(_externalUrl) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                StatusText.Text = "Could not open the browser: " + ex.Message;
            }

            return;
        }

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
