using System.Windows;

namespace ConverterioDesktop.Views;

public partial class AboutWindow : Window
{
    public AboutWindow(string? ffmpegPath)
    {
        InitializeComponent();
        TxtFfmpegInfo.Text = string.IsNullOrEmpty(ffmpegPath)
            ? "FFmpeg: не найден (поместите tools\\ffmpeg.exe рядом с программой)"
            : $"FFmpeg: готов ({System.IO.Path.GetFileName(ffmpegPath)})";
    }

    private void Ok_Click(object sender, RoutedEventArgs e) => Close();
}
