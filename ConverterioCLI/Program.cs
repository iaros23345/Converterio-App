using System.IO;
using System.Text;
using ConverterioDesktop.Models;
using ConverterioDesktop.Services;

namespace ConverterioCLI;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.InputEncoding = Encoding.UTF8;

        // Parse global --lang first
        var list = args.ToList();
        var langIdx = list.FindIndex(a => a is "--lang" or "-l");
        if (langIdx >= 0 && langIdx + 1 < list.Count)
        {
            LocalizationService.Instance.SetLanguage(list[langIdx + 1], persist: false);
            list.RemoveRange(langIdx, 2);
        }

        var ffmpeg = new FfmpegService();
        var tgs = new TgsConverterService(ffmpeg);
        var engine = new ConversionEngine(ffmpeg, tgs);

        if (list.Count == 0 || list[0] is "help" or "--help" or "-h" or "/?")
        {
            PrintHelp(ffmpeg);
            return 0;
        }

        var cmd = list[0].ToLowerInvariant();
        var rest = list.Skip(1).ToList();

        return cmd switch
        {
            "version" or "--version" or "-v" => PrintVersion(ffmpeg),
            "formats" => PrintFormats(),
            "presets" => PrintPresets(),
            "probe" => RunProbe(ffmpeg, rest).GetAwaiter().GetResult(),
            "validate-tgs" => RunValidateTgs(rest),
            "convert" => RunConvert(engine, ffmpeg, rest).GetAwaiter().GetResult(),
            _ => HandleUnknown(cmd, ffmpeg)
        };
    }

    private static int HandleUnknown(string cmd, FfmpegService ffmpeg)
    {
        WriteColored($"[ERR] Unknown command: {cmd}\n", ConsoleColor.Red);
        PrintHelp(ffmpeg);
        return 1;
    }

    private static void PrintBanner()
    {
        WriteColored("╔══════════════════════════════════════════════════════════════╗\n", ConsoleColor.Cyan);
        WriteColored($"║  CONVERTERIO CLI v{AppInfo.Version}  (prev: {AppInfo.PreviousVersion})  •  .NET 10 Terminal   ║\n", ConsoleColor.White);
        WriteColored("╚══════════════════════════════════════════════════════════════╝\n", ConsoleColor.Cyan);
    }

    private static int PrintVersion(FfmpegService ffmpeg)
    {
        PrintBanner();
        Console.WriteLine($"Version:  {AppInfo.Version} (previous: {AppInfo.PreviousVersion})");
        Console.WriteLine($"Language: {LocalizationService.Instance.CurrentCode.ToUpperInvariant()} (ru, en, es, fr, hi, pt)");
        Console.WriteLine($"FFmpeg:   {(ffmpeg.IsAvailable ? ffmpeg.FfmpegPath : "NOT FOUND")}");
        return 0;
    }

    private static void PrintHelp(FfmpegService ffmpeg)
    {
        PrintBanner();
        var code = LocalizationService.Instance.CurrentCode;
        var desc = code switch
        {
            "ru" => "Консольный конвертер изображений, видео, анимации, аудио и стикеров TGS.",
            "es" => "Conversor de terminal para imágenes, video, audio y stickers TGS.",
            "fr" => "Convertisseur terminal pour images, vidéo, audio et stickers TGS.",
            "hi" => "छवियों, वीडियो, ऑडियो और TGS स्टिकर के लिए टर्मिनल कन्वर्टर।",
            "pt" => "Conversor de terminal para imagens, vídeo, áudio e stickers TGS.",
            _ => "Terminal converter for images, video, animations, audio, and Telegram TGS stickers."
        };
        Console.WriteLine(desc);
        Console.WriteLine($"FFmpeg: {(ffmpeg.IsAvailable ? "OK" : "MISSING")}");
        Console.WriteLine();
        WriteColored("USAGE:\n", ConsoleColor.Yellow);
        Console.WriteLine("  ConverterioCLI <command> [options] [--lang ru|en|es|fr|hi|pt]");
        Console.WriteLine();
        WriteColored("COMMANDS:\n", ConsoleColor.Yellow);
        Console.WriteLine("  convert <files|folders|*.ext> --to <format_id> [options]");
        Console.WriteLine("  convert <files|folders|*.ext> --preset <preset_id> [options]");
        Console.WriteLine("  formats                  List all output format IDs");
        Console.WriteLine("  presets                  List all 16 built-in preset IDs");
        Console.WriteLine("  probe <file>             Inspect codec, size, FPS, duration, alpha");
        Console.WriteLine("  validate-tgs <file.tgs>  Validate Telegram TGS sticker limits");
        Console.WriteLine("  version                  Show version and FFmpeg path");
        Console.WriteLine("  help                     Show this help message");
        Console.WriteLine();
        WriteColored("CONVERT OPTIONS:\n", ConsoleColor.Yellow);
        Console.WriteLine("  --to <id>                Target format ID (png, jpg, mp4_h264, webm_vp9, tgs, ...)");
        Console.WriteLine("  --preset <id>            Preset ID (mov_to_mp4, gif_to_webm, webm_to_tgs, ...)");
        Console.WriteLine("  -o, --out <dir>          Output directory");
        Console.WriteLine("  -s, --suffix <text>      Filename suffix before extension");
        Console.WriteLine("  -q, --quality <10..100>  Image/WebP/AVIF quality (default: 88)");
        Console.WriteLine("  --crf <14..40>           Video CRF quality (default: 23)");
        Console.WriteLine("  --fps <num>              Target FPS (0 = keep source)");
        Console.WriteLine("  --resize <mode>          orig | 512 | 1080 | 720 | 480");
        Console.WriteLine("  --no-alpha               Disable alpha channel");
        Console.WriteLine("  --no-audio               Strip audio track (-an)");
        Console.WriteLine("  --overwrite | --skip     Conflict handling (default: rename _1)");
        Console.WriteLine("  --tgs-colors <2..16>     TGS palette colors (default: 8)");
        Console.WriteLine("  --tgs-detail <1..10>     TGS contour detail (default: 5)");
        Console.WriteLine("  --tgs-grid <48..128>     TGS trace grid px (default: 96)");
        Console.WriteLine("  --tgs-fps <30|60>        TGS frame rate (default: 30)");
        Console.WriteLine("  --tgs-step <1..4>        TGS frame step (default: 2)");
        Console.WriteLine("  -l, --lang <code>        UI/CLI language: ru | en | es | fr | hi | pt");
        Console.WriteLine();
        WriteColored("EXAMPLES:\n", ConsoleColor.Yellow);
        Console.WriteLine("  ConverterioCLI convert photo.jpg --to png");
        Console.WriteLine("  ConverterioCLI convert clip.mov --preset mov_to_mp4 -o out");
        Console.WriteLine("  ConverterioCLI convert anim.gif --to webm_vp9 --no-audio");
        Console.WriteLine("  ConverterioCLI convert sticker.webm --to tgs --tgs-colors 8 --tgs-detail 6");
        Console.WriteLine("  ConverterioCLI convert *.jpg --to webp -q 85 --lang en");
        Console.WriteLine("  ConverterioCLI validate-tgs sticker.tgs");
    }

    private static int PrintFormats()
    {
        PrintBanner();
        WriteColored($"{"ID",-14} {"EXT",-7} {"CAT",-9} {"ALPHA",-6} NAME\n", ConsoleColor.Yellow);
        Console.WriteLine(new string('─', 72));
        foreach (var f in FormatCatalog.All)
        {
            Console.WriteLine($"{f.Id,-14} {f.Extension,-7} {f.Category,-9} {(f.SupportsAlpha ? "yes" : "no"),-6} {f.DisplayName}");
        }
        return 0;
    }

    private static int PrintPresets()
    {
        PrintBanner();
        WriteColored($"{"ID",-18} {"TARGET",-13} TITLE\n", ConsoleColor.Yellow);
        Console.WriteLine(new string('─', 72));
        foreach (var p in PresetCatalog.All)
        {
            Console.WriteLine($"{p.Id,-18} {p.TargetFormatId,-13} {p.Title}");
        }
        return 0;
    }

    private static async Task<int> RunProbe(FfmpegService ffmpeg, List<string> args)
    {
        if (args.Count == 0)
        {
            WriteColored("[ERR] Missing file path. Usage: ConverterioCLI probe <file>\n", ConsoleColor.Red);
            return 1;
        }
        var path = Path.GetFullPath(args[0]);
        if (!File.Exists(path))
        {
            WriteColored($"[ERR] File not found: {path}\n", ConsoleColor.Red);
            return 1;
        }

        var job = new ConversionJob(path, FormatCatalog.SuggestDefaultTarget(path));
        await ffmpeg.ProbeAsync(job);
        Console.WriteLine($"File:       {job.FileName}");
        Console.WriteLine($"Category:   {job.SourceCategory}");
        Console.WriteLine($"Size:       {job.SourceSizeLabel}");
        Console.WriteLine($"Dimensions: {job.DimensionsLabel}");
        Console.WriteLine($"Duration:   {job.DurationLabel}");
        Console.WriteLine($"FPS:        {(job.Fps > 0 ? job.Fps.ToString("0.##") : "—")}");
        Console.WriteLine($"Video:      {(string.IsNullOrEmpty(job.VideoCodec) ? "—" : job.VideoCodec)}");
        Console.WriteLine($"Audio:      {(string.IsNullOrEmpty(job.AudioCodec) ? "—" : job.AudioCodec)}");
        Console.WriteLine($"Alpha:      {(job.HasAlpha ? "yes" : "no")}");
        if (!string.IsNullOrEmpty(job.TgsValidationInfo))
            Console.WriteLine($"TGS check:  {job.TgsValidationInfo}");
        return 0;
    }

    private static int RunValidateTgs(List<string> args)
    {
        if (args.Count == 0)
        {
            WriteColored("[ERR] Missing .tgs path. Usage: ConverterioCLI validate-tgs <file.tgs>\n", ConsoleColor.Red);
            return 1;
        }
        var path = Path.GetFullPath(args[0]);
        var (ok, summary) = TgsConverterService.ValidateTgsFile(path);
        WriteColored(ok ? $"[OK] {summary}\n" : $"[WARN] {summary}\n", ok ? ConsoleColor.Green : ConsoleColor.Yellow);
        return ok ? 0 : 1;
    }

    private static async Task<int> RunConvert(ConversionEngine engine, FfmpegService ffmpeg, List<string> args)
    {
        var inputs = new List<string>();
        var settings = new ConversionSettings();
        string? targetFormatId = null;
        string? presetId = null;

        for (int i = 0; i < args.Count; i++)
        {
            var a = args[i];
            string? Next() => i + 1 < args.Count ? args[++i] : null;

            switch (a.ToLowerInvariant())
            {
                case "--to":
                case "-t":
                    targetFormatId = Next();
                    break;
                case "--preset":
                case "-p":
                    presetId = Next();
                    break;
                case "--out":
                case "-o":
                    var outDir = Next();
                    if (!string.IsNullOrWhiteSpace(outDir))
                    {
                        settings.OutputFolderMode = OutputFolderMode.Custom;
                        settings.CustomOutputFolder = Path.GetFullPath(outDir);
                    }
                    break;
                case "--suffix":
                case "-s":
                    settings.FilenameSuffix = Next() ?? "";
                    break;
                case "--quality":
                case "-q":
                    if (int.TryParse(Next(), out var q)) settings.Quality = q;
                    break;
                case "--crf":
                    if (int.TryParse(Next(), out var crf)) settings.Crf = crf;
                    break;
                case "--fps":
                    if (int.TryParse(Next(), out var fps)) settings.Fps = fps;
                    break;
                case "--resize":
                    settings.ResizeMode = (Next()?.ToLowerInvariant()) switch
                    {
                        "512" => ResizeMode.Fit512,
                        "1080" or "1080p" => ResizeMode.Fit1080,
                        "720" or "720p" => ResizeMode.Fit720,
                        "480" or "480p" => ResizeMode.Fit480,
                        _ => ResizeMode.Original
                    };
                    break;
                case "--no-alpha":
                    settings.KeepAlpha = false;
                    break;
                case "--no-audio":
                    settings.StripAudio = true;
                    break;
                case "--overwrite":
                    settings.OverwritePolicy = OverwritePolicy.Overwrite;
                    break;
                case "--skip":
                    settings.OverwritePolicy = OverwritePolicy.Skip;
                    break;
                case "--tgs-colors":
                    if (int.TryParse(Next(), out var tc)) settings.TgsMaxColors = tc;
                    break;
                case "--tgs-detail":
                    if (int.TryParse(Next(), out var td)) settings.TgsDetail = td;
                    break;
                case "--tgs-grid":
                    if (int.TryParse(Next(), out var tg)) settings.TgsWorkResolution = tg;
                    break;
                case "--tgs-fps":
                    if (int.TryParse(Next(), out var tf)) settings.TgsFps = tf;
                    break;
                case "--tgs-step":
                    if (int.TryParse(Next(), out var ts)) settings.TgsFrameStep = ts;
                    break;
                default:
                    inputs.Add(a);
                    break;
            }
        }

        if (!string.IsNullOrWhiteSpace(presetId))
        {
            var preset = PresetCatalog.All.FirstOrDefault(p => string.Equals(p.Id, presetId, StringComparison.OrdinalIgnoreCase));
            if (preset == null)
            {
                WriteColored($"[ERR] Unknown preset: {presetId}. Run 'ConverterioCLI presets'.\n", ConsoleColor.Red);
                return 1;
            }
            preset.ApplySettings(settings);
            targetFormatId ??= preset.TargetFormatId;
        }

        if (string.IsNullOrWhiteSpace(targetFormatId))
        {
            WriteColored("[ERR] Specify --to <format_id> or --preset <preset_id>.\n", ConsoleColor.Red);
            return 1;
        }

        var fmt = FormatCatalog.All.FirstOrDefault(f =>
            string.Equals(f.Id, targetFormatId, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(f.ShortLabel, targetFormatId, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(f.Extension.TrimStart('.'), targetFormatId, StringComparison.OrdinalIgnoreCase));
        if (fmt == null)
        {
            WriteColored($"[ERR] Unknown format: {targetFormatId}. Run 'ConverterioCLI formats'.\n", ConsoleColor.Red);
            return 1;
        }

        var files = ExpandInputs(inputs);
        if (files.Count == 0)
        {
            WriteColored("[ERR] No input files matched.\n", ConsoleColor.Red);
            return 1;
        }

        PrintBanner();
        Console.WriteLine($"Target: {fmt.DisplayName} ({fmt.Id})  |  Files: {files.Count}\n");

        int okCount = 0, errCount = 0;
        for (int i = 0; i < files.Count; i++)
        {
            var job = new ConversionJob(files[i], fmt.Id);
            await ffmpeg.ProbeAsync(job);

            Console.Write($"[{i + 1}/{files.Count}] {job.FileName} ({job.ConversionPairLabel}) ... ");
            await engine.ConvertJobAsync(job, settings, CancellationToken.None);

            if (job.Status == JobStatus.Done)
            {
                okCount++;
                WriteColored($"OK ({job.OutputSizeLabel}", ConsoleColor.Green);
                if (!string.IsNullOrEmpty(job.CompressionSummary))
                    WriteColored($", {job.CompressionSummary}", ConsoleColor.Green);
                WriteColored(")\n", ConsoleColor.Green);
                Console.WriteLine($"      -> {job.OutputPath}");
                if (!string.IsNullOrEmpty(job.TgsValidationInfo))
                    WriteColored($"      [TGS] {job.TgsValidationInfo}\n", job.TgsValid ? ConsoleColor.Cyan : ConsoleColor.Yellow);
            }
            else
            {
                errCount++;
                WriteColored($"ERROR: {job.ErrorMessage}\n", ConsoleColor.Red);
            }
        }

        Console.WriteLine();
        WriteColored($"Done: {okCount} succeeded", okCount > 0 ? ConsoleColor.Green : ConsoleColor.Gray);
        if (errCount > 0) WriteColored($", {errCount} failed", ConsoleColor.Red);
        Console.WriteLine(".");
        return errCount == 0 ? 0 : 1;
    }

    private static List<string> ExpandInputs(List<string> raw)
    {
        var result = new List<string>();
        foreach (var item in raw)
        {
            if (Directory.Exists(item))
            {
                result.AddRange(Directory.EnumerateFiles(item, "*.*", SearchOption.TopDirectoryOnly)
                    .Where(FormatCatalog.IsSupportedInput));
            }
            else if (item.Contains('*') || item.Contains('?'))
            {
                var dir = Path.GetDirectoryName(item);
                var pattern = Path.GetFileName(item);
                var searchDir = string.IsNullOrEmpty(dir) ? Environment.CurrentDirectory : dir;
                if (Directory.Exists(searchDir))
                    result.AddRange(Directory.EnumerateFiles(searchDir, pattern, SearchOption.TopDirectoryOnly));
            }
            else if (File.Exists(item))
            {
                result.Add(Path.GetFullPath(item));
            }
        }
        return result.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static void WriteColored(string text, ConsoleColor color)
    {
        var prev = Console.ForegroundColor;
        Console.ForegroundColor = color;
        Console.Write(text);
        Console.ForegroundColor = prev;
    }
}
