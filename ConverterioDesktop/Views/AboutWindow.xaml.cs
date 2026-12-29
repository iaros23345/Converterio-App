using System.Windows;
using ConverterioDesktop.Services;

namespace ConverterioDesktop.Views;

public partial class AboutWindow : Window
{
    public AboutWindow(string? ffmpegPath)
    {
        InitializeComponent();
        var loc = LocalizationService.Instance;
        Title = loc["about_title"];
        TxtSubtitle.Text = loc["about_subtitle"];
        TxtVersion.Text = loc.Format("about_version", AppInfo.Version, AppInfo.PreviousVersion);
        TxtDesc.Text = loc["about_desc"];
        TxtFfmpegInfo.Text = string.IsNullOrEmpty(ffmpegPath)
            ? loc["about_ffmpeg_missing"]
            : loc.Format("about_ffmpeg_ok", System.IO.Path.GetFileName(ffmpegPath));
    }

    private void Ok_Click(object sender, RoutedEventArgs e) => Close();
}
