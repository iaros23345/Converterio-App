using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ConverterioDesktop.Models;
using ConverterioDesktop.Services;
using ConverterioDesktop.Views;

namespace ConverterioDesktop;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Optional command-line visual capture & conversion test mode
        var args = e.Args;
        if (args.Length >= 2 && args[0] == "--verify")
        {
            var outDir = args[1];
            Directory.CreateDirectory(outDir);
            var win = new MainWindow();
            win.Show();

            // Wait for layout to complete
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await Task.Delay(250);

            // Capture empty Flash-style stage screenshot
            SaveWindowPng(win, Path.Combine(outDir, "ui_empty.png"));

            // If test files exist, load them and run real conversions + capture populated screenshot
            var sampleDir = args.Length >= 3 ? args[2] : "";
            var reportLines = new List<string>();
            if (!string.IsNullOrEmpty(sampleDir) && Directory.Exists(sampleDir))
            {
                var jpg = Path.Combine(sampleDir, "test.jpg");
                var mov = Path.Combine(sampleDir, "test.mov");
                var gif = Path.Combine(sampleDir, "test.gif");
                var webm = Path.Combine(sampleDir, "test.webm");

                var jobs = new List<ConversionJob>();
                if (File.Exists(jpg)) { await win.AddPathsAsync([jpg], "png"); jobs.Add(win.Jobs[^1]); }
                if (File.Exists(mov)) { await win.AddPathsAsync([mov], "mp4_h264"); jobs.Add(win.Jobs[^1]); }
                if (File.Exists(gif)) { await win.AddPathsAsync([gif], "webm_vp9"); jobs.Add(win.Jobs[^1]); }
                if (File.Exists(webm)) { await win.AddPathsAsync([webm], "tgs"); jobs.Add(win.Jobs[^1]); }
                if (File.Exists(jpg)) { var ico = new ConversionJob(jpg, "ico"); win.Jobs.Add(ico); jobs.Add(ico); }

                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                await Task.Delay(300);

                var ffmpeg = new FfmpegService();
                var tgs = new TgsConverterService(ffmpeg);
                var engine = new ConversionEngine(ffmpeg, tgs);
                var settings = new ConversionSettings
                {
                    OutputFolderMode = OutputFolderMode.Custom,
                    CustomOutputFolder = Path.Combine(outDir, "converted"),
                    OverwritePolicy = OverwritePolicy.Overwrite,
                    TgsAutoOptimize64Kb = true,
                    TgsMaxColors = 6,
                    TgsDetail = 5,
                    TgsWorkResolution = 80,
                    TgsFrameStep = 2,
                    TgsFps = 30
                };

                foreach (var j in jobs)
                {
                    await engine.ConvertJobAsync(j, settings, CancellationToken.None);
                    reportLines.Add($"{j.ConversionPairLabel,-14} | {j.Status,-8} | {j.OutputSizeLabel,-10} | {j.StatusMessage} | {j.TgsValidationInfo}");
                }

                // Also test round-trip TGS -> PNG if TGS was produced
                var tgsJob = jobs.FirstOrDefault(x => x.TargetFormatId == "tgs" && x.Status == JobStatus.Done && x.OutputPath != null);
                if (tgsJob?.OutputPath != null)
                {
                    var backPng = new ConversionJob(tgsJob.OutputPath, "png");
                    await engine.ConvertJobAsync(backPng, settings, CancellationToken.None);
                    reportLines.Add($"TGS → PNG      | {backPng.Status,-8} | {backPng.OutputSizeLabel,-10} | {backPng.StatusMessage}");
                }

                // Capture populated UI showing done queue + preview + progress!
                win.SetBatchCompletedUi(jobs.Count(x => x.Status == JobStatus.Done), jobs.Count);
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                await Task.Delay(250);
                SaveWindowPng(win, Path.Combine(outDir, "ui_loaded.png"));
            }

            await File.WriteAllLinesAsync(Path.Combine(outDir, "report.txt"), reportLines);
            Shutdown(0);
            return;
        }

        // Normal launch (also supports files passed on command line / drag onto exe)
        var main = new MainWindow();
        main.Show();
        if (args.Length > 0)
        {
            var existing = args.Where(p => File.Exists(p) || Directory.Exists(p)).ToArray();
            if (existing.Length > 0) _ = main.AddPathsAsync(existing);
        }
    }

    private static void SaveWindowPng(Window win, string path)
    {
        var width = (int)Math.Ceiling(win.ActualWidth);
        var height = (int)Math.Ceiling(win.ActualHeight);
        if (width <= 0 || height <= 0) { width = 1280; height = 780; }
        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(win);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(path);
        enc.Save(fs);
    }
}
