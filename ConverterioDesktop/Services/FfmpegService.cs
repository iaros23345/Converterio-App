using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;
using ConverterioDesktop.Models;

namespace ConverterioDesktop.Services;

public sealed partial class FfmpegService
{
    public string? FfmpegPath { get; }
    public bool IsAvailable => !string.IsNullOrEmpty(FfmpegPath) && File.Exists(FfmpegPath);

    public FfmpegService()
    {
        FfmpegPath = LocateFfmpeg();
    }

    private static string? LocateFfmpeg()
    {
        var baseDir = AppContext.BaseDirectory;
        string[] candidates =
        [
            Path.Combine(baseDir, "tools", "ffmpeg.exe"),
            Path.Combine(baseDir, "ffmpeg.exe"),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "tools", "ffmpeg.exe")),
            Path.GetFullPath(Path.Combine(baseDir, "..", "tools", "ffmpeg.exe"))
        ];

        foreach (var c in candidates)
        {
            if (File.Exists(c)) return c;
        }

        // Check PATH
        var pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrEmpty(pathEnv))
        {
            foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                var p = Path.Combine(dir.Trim(), "ffmpeg.exe");
                if (File.Exists(p)) return p;
            }
        }
        return null;
    }

    public async Task ProbeAsync(ConversionJob job, CancellationToken ct = default)
    {
        try
        {
            if (job.SourceCategory == MediaCategory.Sticker)
            {
                TgsConverterService.ProbeSticker(job);
                job.IsProbed = true;
                return;
            }

            if (job.SourceCategory == MediaCategory.Image && !job.SourcePath.EndsWith(".avif", StringComparison.OrdinalIgnoreCase) && !job.SourcePath.EndsWith(".tga", StringComparison.OrdinalIgnoreCase))
            {
                await Task.Run(() =>
                {
                    try
                    {
                        using var fs = new FileStream(job.SourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        var decoder = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                        if (decoder.Frames.Count > 0)
                        {
                            var f = decoder.Frames[0];
                            job.Width = f.PixelWidth;
                            job.Height = f.PixelHeight;
                            job.VideoCodec = job.SourceExtension;
                            job.HasAlpha = f.Format.ToString().Contains("A", StringComparison.Ordinal) ||
                                           job.SourceExtension is "PNG" or "WEBP" or "ICO" or "TIFF";
                            job.IsProbed = true;
                        }
                    }
                    catch { /* fallback to ffmpeg below */ }
                }, ct);

                if (job.IsProbed)
                {
                    job.Thumbnail = await ExtractThumbnailAsync(job, ct);
                    return;
                }
            }

            if (!IsAvailable) return;

            var infoText = await CaptureStderrAsync($"-hide_banner -i \"{job.SourcePath}\"", ct);
            ParseFfmpegProbe(infoText, job);
            job.IsProbed = true;
            job.Thumbnail = await ExtractThumbnailAsync(job, ct);
        }
        catch
        {
            // Leave gracefully unprobed on corrupt files
        }
    }

    private static void ParseFfmpegProbe(string text, ConversionJob job)
    {
        var durMatch = DurationRegex().Match(text);
        if (durMatch.Success)
        {
            int hh = int.Parse(durMatch.Groups[1].Value, CultureInfo.InvariantCulture);
            int mm = int.Parse(durMatch.Groups[2].Value, CultureInfo.InvariantCulture);
            double ss = double.Parse(durMatch.Groups[3].Value, CultureInfo.InvariantCulture);
            job.DurationSec = hh * 3600 + mm * 60 + ss;
        }

        var vMatch = VideoStreamRegex().Match(text);
        if (vMatch.Success)
        {
            job.VideoCodec = vMatch.Groups[1].Value.Trim();
            var rest = vMatch.Groups[2].Value;
            var resMatch = ResolutionRegex().Match(rest);
            if (resMatch.Success)
            {
                job.Width = int.Parse(resMatch.Groups[1].Value, CultureInfo.InvariantCulture);
                job.Height = int.Parse(resMatch.Groups[2].Value, CultureInfo.InvariantCulture);
            }
            var fpsMatch = FpsRegex().Match(rest);
            if (fpsMatch.Success)
            {
                job.Fps = double.Parse(fpsMatch.Groups[1].Value, CultureInfo.InvariantCulture);
            }
            job.HasAlpha = rest.Contains("yuva", StringComparison.OrdinalIgnoreCase) ||
                           rest.Contains("rgba", StringComparison.OrdinalIgnoreCase) ||
                           rest.Contains("bgra", StringComparison.OrdinalIgnoreCase) ||
                           rest.Contains("argb", StringComparison.OrdinalIgnoreCase) ||
                           rest.Contains("ya8", StringComparison.OrdinalIgnoreCase);
        }

        var aMatch = AudioStreamRegex().Match(text);
        if (aMatch.Success)
        {
            job.AudioCodec = aMatch.Groups[1].Value.Trim();
        }
    }

    public async Task<BitmapSource?> ExtractThumbnailAsync(ConversionJob job, CancellationToken ct = default, double atSec = 0)
    {
        try
        {
            if (job.SourceCategory == MediaCategory.Audio) return null;

            if (job.SourceCategory == MediaCategory.Sticker)
            {
                return await Task.Run(() => TgsConverterService.RenderPreviewFrame(job.SourcePath, atSec, 480), ct);
            }

            if (job.SourceCategory == MediaCategory.Image && !job.SourcePath.EndsWith(".avif", StringComparison.OrdinalIgnoreCase) && !job.SourcePath.EndsWith(".tga", StringComparison.OrdinalIgnoreCase) && !job.SourcePath.EndsWith(".webp", StringComparison.OrdinalIgnoreCase))
            {
                return await Task.Run(() => LoadBitmapNoLock(job.SourcePath, 960), ct);
            }

            if (!IsAvailable) return null;

            var tmp = Path.Combine(Path.GetTempPath(), $"cv_thumb_{Guid.NewGuid():N}.png");
            try
            {
                var seek = atSec > 0.05 ? $"-ss {atSec.ToString("0.###", CultureInfo.InvariantCulture)} " : (job.DurationSec > 1.0 ? "-ss 0.25 " : "");
                var vpxDec = job.SourcePath.EndsWith(".webm", StringComparison.OrdinalIgnoreCase) && job.HasAlpha ? "-c:v libvpx-vp9 " : "";
                var args = $"-y -hide_banner -loglevel error {seek}{vpxDec}-i \"{job.SourcePath}\" -frames:v 1 -vf \"scale='min(960,iw)':'min(960,ih)':force_original_aspect_ratio=decrease\" \"{tmp}\"";
                var code = await RunSimpleAsync(args, ct);
                if (code == 0 && File.Exists(tmp))
                {
                    return await Task.Run(() => LoadBitmapNoLock(tmp, 960), ct);
                }

                // Fallback from t=0 if seek missed (short clips / single-frame)
                if (!string.IsNullOrEmpty(seek))
                {
                    args = $"-y -hide_banner -loglevel error {vpxDec}-i \"{job.SourcePath}\" -frames:v 1 -vf \"scale='min(960,iw)':'min(960,ih)':force_original_aspect_ratio=decrease\" \"{tmp}\"";
                    code = await RunSimpleAsync(args, ct);
                    if (code == 0 && File.Exists(tmp))
                        return await Task.Run(() => LoadBitmapNoLock(tmp, 960), ct);
                }
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }
        catch { }
        return null;
    }

    public static BitmapSource? LoadBitmapNoLock(string filePath, int decodePixelWidth = 0)
    {
        try
        {
            var bytes = File.ReadAllBytes(filePath);
            using var ms = new MemoryStream(bytes);
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.StreamSource = ms;
            if (decodePixelWidth > 0)
                bi.DecodePixelWidth = decodePixelWidth;
            bi.EndInit();
            bi.Freeze();
            return bi;
        }
        catch
        {
            return null;
        }
    }

    public async Task<(bool Ok, string Log, string Error)> RunSimpleWithLogAsync(string arguments, CancellationToken ct)
    {
        if (!IsAvailable) return (false, "", "FFmpeg не найден (tools\\ffmpeg.exe).");
        var psi = CreateStartInfo(arguments);
        var sb = new StringBuilder();
        using var proc = new Process { StartInfo = psi };
        proc.Start();

        var errTask = proc.StandardError.ReadToEndAsync(ct);
        var outTask = proc.StandardOutput.ReadToEndAsync(ct);

        await using var reg = ct.Register(() => { try { if (!proc.HasExited) proc.Kill(true); } catch { } });
        await proc.WaitForExitAsync(ct);
        var err = await errTask;
        var stdout = await outTask;
        if (!string.IsNullOrWhiteSpace(stdout)) sb.AppendLine(stdout);
        if (!string.IsNullOrWhiteSpace(err)) sb.AppendLine(err);

        var ok = proc.ExitCode == 0;
        return (ok, sb.ToString(), ok ? "" : ExtractErrorLine(err));
    }

    public async Task<int> RunSimpleAsync(string arguments, CancellationToken ct = default)
    {
        if (!IsAvailable) return -1;
        var psi = CreateStartInfo(arguments);
        using var proc = new Process { StartInfo = psi };
        proc.Start();
        var errDrain = proc.StandardError.ReadToEndAsync(ct);
        var outDrain = proc.StandardOutput.ReadToEndAsync(ct);
        await using var reg = ct.Register(() => { try { if (!proc.HasExited) proc.Kill(true); } catch { } });
        await proc.WaitForExitAsync(ct);
        try { await Task.WhenAll(errDrain, outDrain); } catch { }
        return proc.ExitCode;
    }

    public async Task<(bool Ok, string Log, string Error)> ConvertWithProgressAsync(
        string arguments,
        double totalDurationSec,
        Action<double, string>? onProgress,
        CancellationToken ct)
    {
        if (!IsAvailable) return (false, "", "FFmpeg не найден.");

        var fullArgs = $"-y -hide_banner -progress pipe:1 -nostats {arguments}";
        var psi = CreateStartInfo(fullArgs);
        var log = new StringBuilder();
        log.AppendLine($"> ffmpeg {arguments}");
        log.AppendLine();

        using var proc = new Process { StartInfo = psi };
        proc.Start();

        await using var reg = ct.Register(() => { try { if (!proc.HasExited) proc.Kill(true); } catch { } });

        var errBuilder = new StringBuilder();
        var errTask = Task.Run(async () =>
        {
            while (await proc.StandardError.ReadLineAsync() is { } line)
            {
                lock (errBuilder) errBuilder.AppendLine(line);
            }
        }, CancellationToken.None);

        while (await proc.StandardOutput.ReadLineAsync(ct) is { } line)
        {
            if (line.StartsWith("out_time_us=", StringComparison.Ordinal) ||
                line.StartsWith("out_time_ms=", StringComparison.Ordinal))
            {
                var eq = line.IndexOf('=');
                if (eq > 0 && long.TryParse(line[(eq + 1)..], out var us) && totalDurationSec > 0.05)
                {
                    var sec = us / 1_000_000.0;
                    var pct = Math.Clamp(sec / totalDurationSec * 100.0, 1, 99);
                    onProgress?.Invoke(pct, $"Кодирование: {sec:0.0}с / {totalDurationSec:0.0}с");
                }
            }
            else if (line == "progress=end")
            {
                onProgress?.Invoke(100, "Завершено");
            }
        }

        await proc.WaitForExitAsync(ct);
        await errTask;

        string errText;
        lock (errBuilder) errText = errBuilder.ToString();
        log.AppendLine(errText);

        var ok = proc.ExitCode == 0;
        return (ok, log.ToString(), ok ? "" : ExtractErrorLine(errText));
    }

    public string BuildConvertArguments(ConversionJob job, string outputPath, ConversionSettings s)
    {
        var fmt = FormatCatalog.GetById(job.TargetFormatId);
        var parts = new List<string>();

        // Trim input if requested (for video/audio)
        if (fmt.Category is MediaCategory.Video or MediaCategory.Audio)
        {
            if (s.TrimStartSec > 0.01)
                parts.Add($"-ss {s.TrimStartSec.ToString("0.###", CultureInfo.InvariantCulture)}");
        }

        parts.Add($"-i \"{job.SourcePath}\"");

        if (fmt.Category is MediaCategory.Video or MediaCategory.Audio)
        {
            if (fmt.Id == "webm_tg")
            {
                var maxDur = s.TrimEndSec > s.TrimStartSec ? Math.Min(3.0, s.TrimEndSec - s.TrimStartSec) : 3.0;
                parts.Add($"-t {maxDur.ToString("0.###", CultureInfo.InvariantCulture)}");
            }
            else if (s.TrimEndSec > s.TrimStartSec + 0.05)
            {
                parts.Add($"-t {(s.TrimEndSec - s.TrimStartSec).ToString("0.###", CultureInfo.InvariantCulture)}");
            }
        }

        // Build video filter chain
        string? scaleFilter = BuildScaleFilter(s, requireEven: fmt.Id is "mp4_h264" or "mp4_h265" or "mov_h264" or "mkv" or "avi" or "flv" or "wmv", forceTg512: fmt.Id == "webm_tg");

        switch (fmt.Id)
        {
            // === Images ===
            case "png":
                if (scaleFilter != null) parts.Add($"-vf \"{scaleFilter}\"");
                parts.Add("-frames:v 1 -compression_level 6");
                break;

            case "jpg":
                {
                    var q = MapQualityToJpegQ(s.Quality);
                    var bg = NormalizeHexForFfmpeg(s.JpgBackgroundHex);
                    var chain = new List<string>();
                    if (scaleFilter != null) chain.Add(scaleFilter);
                    // Composite transparency onto matte background color
                    parts.Add($"-filter_complex \"[0:v]{(chain.Count > 0 ? string.Join(",", chain) + "," : "")}format=rgba,split=2[fg][bgsrc];[bgsrc]drawbox=color={bg}@1:t=fill[bg];[bg][fg]overlay=format=auto,format=yuvj420p[out]\" -map \"[out]\"");
                    parts.Add($"-frames:v 1 -q:v {q}");
                    break;
                }

            case "webp":
                if (scaleFilter != null) parts.Add($"-vf \"{scaleFilter}\"");
                parts.Add($"-frames:v 1 -c:v libwebp -q:v {s.Quality} -preset default {(s.Quality >= 100 ? "-lossless 1" : "")}");
                break;

            case "bmp":
                if (scaleFilter != null) parts.Add($"-vf \"{scaleFilter}\"");
                parts.Add("-frames:v 1 -c:v bmp");
                break;

            case "tiff":
                if (scaleFilter != null) parts.Add($"-vf \"{scaleFilter}\"");
                parts.Add("-frames:v 1 -c:v tiff -compression_algo lzw");
                break;

            case "tga":
                if (scaleFilter != null) parts.Add($"-vf \"{scaleFilter}\"");
                parts.Add("-frames:v 1 -c:v targa");
                break;

            case "avif":
                if (scaleFilter != null) parts.Add($"-vf \"{scaleFilter}\"");
                var avifCrf = Math.Clamp((int)Math.Round((100 - s.Quality) * 0.63), 0, 63);
                parts.Add($"-frames:v 1 -c:v libaom-av1 -crf {avifCrf} -still-picture 1 -cpu-used 6");
                break;

            // === Video ===
            case "mp4_h264":
            case "mov_h264":
            case "mkv":
                {
                    var filters = new List<string>();
                    if (scaleFilter != null) filters.Add(scaleFilter);
                    else filters.Add("scale='trunc(iw/2)*2':'trunc(ih/2)*2'");
                    if (s.Fps > 0) filters.Add($"fps={s.Fps}");
                    parts.Add($"-vf \"{string.Join(",", filters)}\"");
                    parts.Add($"-c:v libx264 -preset medium -crf {s.Crf} -pix_fmt yuv420p");
                    if (s.VideoBitrateKbps > 0) parts.Add($"-b:v {s.VideoBitrateKbps}k");
                    AddAudioArgs(parts, s, "aac", job.SourceCategory == MediaCategory.Video && job.SourceExtension != "GIF");
                    if (s.FastStartMp4 && fmt.Id is "mp4_h264" or "mov_h264")
                        parts.Add("-movflags +faststart");
                    break;
                }

            case "mp4_h265":
                {
                    var filters = new List<string>();
                    if (scaleFilter != null) filters.Add(scaleFilter);
                    else filters.Add("scale='trunc(iw/2)*2':'trunc(ih/2)*2'");
                    if (s.Fps > 0) filters.Add($"fps={s.Fps}");
                    parts.Add($"-vf \"{string.Join(",", filters)}\"");
                    parts.Add($"-c:v libx265 -preset medium -crf {s.Crf} -tag:v hvc1 -pix_fmt yuv420p");
                    AddAudioArgs(parts, s, "aac", job.SourceExtension != "GIF");
                    if (s.FastStartMp4) parts.Add("-movflags +faststart");
                    break;
                }

            case "mov_prores":
                {
                    var filters = new List<string>();
                    if (scaleFilter != null) filters.Add(scaleFilter);
                    if (s.Fps > 0) filters.Add($"fps={s.Fps}");
                    if (filters.Count > 0) parts.Add($"-vf \"{string.Join(",", filters)}\"");
                    parts.Add("-c:v prores_ks -profile:v 2 -pix_fmt yuv422p10le");
                    AddAudioArgs(parts, s, "pcm_s16le", job.SourceExtension != "GIF");
                    break;
                }

            case "webm_vp9":
                {
                    var filters = new List<string>();
                    if (scaleFilter != null) filters.Add(scaleFilter);
                    if (s.Fps > 0) filters.Add($"fps={s.Fps}");
                    if (filters.Count > 0) parts.Add($"-vf \"{string.Join(",", filters)}\"");
                    var pix = s.KeepAlpha ? "yuva420p" : "yuv420p";
                    parts.Add($"-c:v libvpx-vp9 -crf {Math.Clamp(s.Crf + 4, 15, 50)} -b:v {(s.VideoBitrateKbps > 0 ? $"{s.VideoBitrateKbps}k" : "0")} -pix_fmt {pix} -auto-alt-ref 0 -row-mt 1 -deadline good -cpu-used 2");
                    AddAudioArgs(parts, s, "libopus", job.SourceExtension != "GIF");
                    break;
                }

            case "webm_tg":
                {
                    // Telegram Video Sticker spec: VP9, 512px max side, <=30 fps, <=3.0s, no audio, alpha OK
                    var vf = "scale='if(gte(iw,ih),512,-2)':'if(gte(iw,ih),-2,512)':flags=lanczos,fps=30,format=yuva420p";
                    parts.Add($"-vf \"{vf}\"");
                    parts.Add("-c:v libvpx-vp9 -b:v 450k -maxrate 600k -bufsize 900k -crf 32 -pix_fmt yuva420p -auto-alt-ref 0 -an -deadline good -cpu-used 1");
                    break;
                }

            case "webm_vp8":
                {
                    var filters = new List<string>();
                    if (scaleFilter != null) filters.Add(scaleFilter);
                    if (s.Fps > 0) filters.Add($"fps={s.Fps}");
                    if (filters.Count > 0) parts.Add($"-vf \"{string.Join(",", filters)}\"");
                    parts.Add($"-c:v libvpx -crf {Math.Clamp(s.Crf, 10, 50)} -b:v {(s.VideoBitrateKbps > 0 ? $"{s.VideoBitrateKbps}k" : "1200k")} -pix_fmt yuv420p");
                    AddAudioArgs(parts, s, "libvorbis", job.SourceExtension != "GIF");
                    break;
                }

            case "gif":
                {
                    var fps = s.Fps > 0 ? Math.Min(s.Fps, 30) : 15;
                    var sc = scaleFilter != null ? $",{scaleFilter}:flags=lanczos" : "";
                    var loop = s.LoopGif ? "0" : "-1";
                    parts.Add($"-vf \"fps={fps}{sc},split[s0][s1];[s0]palettegen=reserve_transparent=on:transparency_color=ffffff[p];[s1][p]paletteuse=dither=bayer:bayer_scale=3\"");
                    parts.Add($"-loop {loop} -an");
                    break;
                }

            case "webp_anim":
                {
                    var fps = s.Fps > 0 ? Math.Min(s.Fps, 30) : 15;
                    var filters = new List<string> { $"fps={fps}" };
                    if (scaleFilter != null) filters.Add(scaleFilter);
                    parts.Add($"-vf \"{string.Join(",", filters)}\"");
                    parts.Add($"-c:v libwebp_anim -q:v {s.Quality} -loop {(s.LoopGif ? "0" : "1")} -an");
                    break;
                }

            case "avi":
                {
                    var filters = new List<string>();
                    if (scaleFilter != null) filters.Add(scaleFilter);
                    else filters.Add("scale='trunc(iw/2)*2':'trunc(ih/2)*2'");
                    if (s.Fps > 0) filters.Add($"fps={s.Fps}");
                    parts.Add($"-vf \"{string.Join(",", filters)}\"");
                    parts.Add($"-c:v mpeg4 -q:v {Math.Clamp(s.Crf / 3, 2, 15)} -vtag XVID");
                    AddAudioArgs(parts, s, "libmp3lame", job.SourceExtension != "GIF");
                    break;
                }

            case "flv":
                {
                    var filters = new List<string>();
                    if (scaleFilter != null) filters.Add(scaleFilter);
                    else filters.Add("scale='trunc(iw/2)*2':'trunc(ih/2)*2'");
                    if (s.Fps > 0) filters.Add($"fps={s.Fps}");
                    parts.Add($"-vf \"{string.Join(",", filters)}\"");
                    parts.Add($"-c:v flv -q:v {Math.Clamp(s.Crf / 3, 2, 15)}");
                    AddAudioArgs(parts, s, "libmp3lame", job.SourceExtension != "GIF", sampleRate: 44100);
                    break;
                }

            case "wmv":
                {
                    var filters = new List<string>();
                    if (scaleFilter != null) filters.Add(scaleFilter);
                    else filters.Add("scale='trunc(iw/2)*2':'trunc(ih/2)*2'");
                    if (s.Fps > 0) filters.Add($"fps={s.Fps}");
                    parts.Add($"-vf \"{string.Join(",", filters)}\"");
                    parts.Add($"-c:v wmv2 -q:v {Math.Clamp(s.Crf / 3, 2, 15)}");
                    AddAudioArgs(parts, s, "wmav2", job.SourceExtension != "GIF");
                    break;
                }

            // === Audio ===
            case "mp3":
                parts.Add($"-vn -c:a libmp3lame -b:a {s.AudioBitrateKbps}k");
                break;
            case "wav":
                parts.Add("-vn -c:a pcm_s16le -ar 44100");
                break;
            case "flac":
                parts.Add("-vn -c:a flac -compression_level 5");
                break;
            case "ogg":
                parts.Add($"-vn -c:a libvorbis -b:a {s.AudioBitrateKbps}k");
                break;
            case "aac":
                parts.Add($"-vn -c:a aac -b:a {s.AudioBitrateKbps}k");
                break;
            case "m4a":
                parts.Add($"-vn -c:a aac -b:a {s.AudioBitrateKbps}k -movflags +faststart");
                break;
            case "opus":
                parts.Add($"-vn -c:a libopus -b:a {Math.Min(s.AudioBitrateKbps, 256)}k");
                break;
        }

        // Fix gif filter_complex / scale syntax if needed
        if (fmt.Id == "gif")
        {
            var idx = parts.FindIndex(p => p.StartsWith("-vf \""));
            if (idx >= 0) parts[idx] = parts[idx].Replace(":flags=lanczos:flags=lanczos", ":flags=lanczos");
        }

        parts.Add($"\"{outputPath}\"");
        return string.Join(" ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
    }

    private static void AddAudioArgs(List<string> parts, ConversionSettings s, string codec, bool includeByDefault, int sampleRate = 0)
    {
        if (s.StripAudio || !includeByDefault)
        {
            parts.Add("-an");
            return;
        }
        parts.Add($"-c:a {codec}");
        if (codec != "pcm_s16le")
            parts.Add($"-b:a {s.AudioBitrateKbps}k");
        if (sampleRate > 0)
            parts.Add($"-ar {sampleRate}");
    }

    private static string? BuildScaleFilter(ConversionSettings s, bool requireEven, bool forceTg512)
    {
        if (forceTg512) return null;
        string? raw = s.ResizeMode switch
        {
            ResizeMode.Fit512 => requireEven ? "scale='if(gte(iw,ih),512,-2)':'if(gte(iw,ih),-2,512)'" : "scale='min(512,iw)':'min(512,ih)':force_original_aspect_ratio=decrease",
            ResizeMode.Fit1080 => requireEven ? "scale='min(1920,iw)':'min(1080,ih)':force_original_aspect_ratio=decrease,scale='trunc(iw/2)*2':'trunc(ih/2)*2'" : "scale='min(1920,iw)':'min(1080,ih)':force_original_aspect_ratio=decrease",
            ResizeMode.Fit720 => requireEven ? "scale='min(1280,iw)':'min(720,ih)':force_original_aspect_ratio=decrease,scale='trunc(iw/2)*2':'trunc(ih/2)*2'" : "scale='min(1280,iw)':'min(720,ih)':force_original_aspect_ratio=decrease",
            ResizeMode.Fit480 => requireEven ? "scale='min(854,iw)':'min(480,ih)':force_original_aspect_ratio=decrease,scale='trunc(iw/2)*2':'trunc(ih/2)*2'" : "scale='min(854,iw)':'min(480,ih)':force_original_aspect_ratio=decrease",
            ResizeMode.Custom => s.KeepAspect
                ? (requireEven ? $"scale={s.CustomWidth}:{s.CustomHeight}:force_original_aspect_ratio=decrease,scale='trunc(iw/2)*2':'trunc(ih/2)*2'" : $"scale={s.CustomWidth}:{s.CustomHeight}:force_original_aspect_ratio=decrease")
                : $"scale={(requireEven ? s.CustomWidth / 2 * 2 : s.CustomWidth)}:{(requireEven ? s.CustomHeight / 2 * 2 : s.CustomHeight)}",
            _ => null
        };
        return raw;
    }

    private static int MapQualityToJpegQ(int quality)
        => Math.Clamp((int)Math.Round(31 - (quality - 1) * (29.0 / 99.0)), 2, 31);

    private static string NormalizeHexForFfmpeg(string hex)
    {
        var clean = hex.Trim().TrimStart('#');
        if (clean.Length == 6) return "0x" + clean;
        return "0xFFFFFF";
    }

    private ProcessStartInfo CreateStartInfo(string arguments) => new()
    {
        FileName = FfmpegPath!,
        Arguments = arguments,
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        StandardOutputEncoding = Encoding.UTF8,
        StandardErrorEncoding = Encoding.UTF8
    };

    private async Task<string> CaptureStderrAsync(string args, CancellationToken ct)
    {
        var psi = CreateStartInfo(args);
        using var proc = new Process { StartInfo = psi };
        proc.Start();
        var errTask = proc.StandardError.ReadToEndAsync(ct);
        var outTask = proc.StandardOutput.ReadToEndAsync(ct);
        await using var reg = ct.Register(() => { try { if (!proc.HasExited) proc.Kill(true); } catch { } });
        await proc.WaitForExitAsync(ct);
        try { await outTask; } catch { }
        return await errTask;
    }

    private static string ExtractErrorLine(string stderr)
    {
        var lines = stderr.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        for (int i = lines.Length - 1; i >= 0; i--)
        {
            var l = lines[i].Trim();
            if (l.Contains("Error", StringComparison.OrdinalIgnoreCase) ||
                l.Contains("Invalid", StringComparison.OrdinalIgnoreCase) ||
                l.Contains("No such", StringComparison.OrdinalIgnoreCase) ||
                l.Contains("failed", StringComparison.OrdinalIgnoreCase) ||
                l.Contains("not found", StringComparison.OrdinalIgnoreCase))
                return l;
        }
        return lines.Length > 0 ? lines[^1].Trim() : "Неизвестная ошибка FFmpeg";
    }

    [GeneratedRegex(@"Duration:\s*(\d+):(\d+):(\d+(?:\.\d+)?)")]
    private static partial Regex DurationRegex();

    [GeneratedRegex(@"Stream\s+#\d+:\d+.*?Video:\s*([^,\s]+)(.*)")]
    private static partial Regex VideoStreamRegex();

    [GeneratedRegex(@"Stream\s+#\d+:\d+.*?Audio:\s*([^,\s]+)")]
    private static partial Regex AudioStreamRegex();

    [GeneratedRegex(@"\b(\d{2,5})x(\d{2,5})\b")]
    private static partial Regex ResolutionRegex();

    [GeneratedRegex(@"(\d+(?:\.\d+)?)\s*fps")]
    private static partial Regex FpsRegex();
}
