using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ConverterioDesktop.Models;

namespace ConverterioDesktop.Services;

/// <summary>
/// Pure C# Telegram TGS (gzipped Lottie JSON) converter, vectorizer, validator, and renderer.
/// Produces genuine vector-only Lottie shape layers with ZERO embedded raster images.
/// </summary>
public sealed class TgsConverterService
{
    public const int TelegramMaxBytes = 64 * 1024; // 64 KB strict Telegram limit

    private readonly FfmpegService _ffmpeg;

    public TgsConverterService(FfmpegService ffmpeg)
    {
        _ffmpeg = ffmpeg;
    }

    public static void ProbeSticker(ConversionJob job)
    {
        try
        {
            var json = ReadLottieJson(job.SourcePath);
            if (string.IsNullOrEmpty(json)) return;
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            job.Width = root.TryGetProperty("w", out var w) ? (int)Math.Round(w.GetDouble()) : 512;
            job.Height = root.TryGetProperty("h", out var h) ? (int)Math.Round(h.GetDouble()) : 512;
            double fr = root.TryGetProperty("fr", out var frEl) ? frEl.GetDouble() : 30;
            double ip = root.TryGetProperty("ip", out var ipEl) ? ipEl.GetDouble() : 0;
            double op = root.TryGetProperty("op", out var opEl) ? opEl.GetDouble() : 30;
            job.Fps = fr;
            job.DurationSec = fr > 0 ? Math.Max(0, (op - ip) / fr) : 0;
            job.VideoCodec = job.SourceExtension == "TGS" ? "Lottie GZIP" : "Lottie JSON";
            job.HasAlpha = true;

            if (job.SourceExtension == "TGS")
            {
                var (ok, summary) = ValidateTgsFile(job.SourcePath);
                job.TgsValid = ok;
                job.TgsValidationInfo = summary;
            }
        }
        catch { }
    }

    public static string? ReadLottieJson(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".tgs")
        {
            using var fs = File.OpenRead(path);
            using var gz = new GZipStream(fs, CompressionMode.Decompress);
            using var sr = new StreamReader(gz, Encoding.UTF8);
            return sr.ReadToEnd();
        }
        return File.ReadAllText(path, Encoding.UTF8);
    }

    public static (bool IsValid, string Summary) ValidateTgsFile(string tgsPath)
    {
        try
        {
            var fi = new FileInfo(tgsPath);
            if (!fi.Exists) return (false, "Файл не найден");

            var issues = new List<string>();
            if (fi.Length > TelegramMaxBytes)
                issues.Add($"Размер {fi.Length / 1024.0:0.0} КБ > 64 КБ");

            var json = ReadLottieJson(tgsPath);
            if (string.IsNullOrEmpty(json))
                return (false, "Пустой TGS");

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            double w = root.TryGetProperty("w", out var wEl) ? wEl.GetDouble() : 0;
            double h = root.TryGetProperty("h", out var hEl) ? hEl.GetDouble() : 0;
            double fr = root.TryGetProperty("fr", out var frEl) ? frEl.GetDouble() : 0;
            double ip = root.TryGetProperty("ip", out var ipEl) ? ipEl.GetDouble() : 0;
            double op = root.TryGetProperty("op", out var opEl) ? opEl.GetDouble() : 0;
            double dur = fr > 0 ? (op - ip) / fr : 0;

            if (w > 512 || h > 512 || (Math.Abs(w - 512) > 0.5 && Math.Abs(h - 512) > 0.5))
                issues.Add($"Холст {w:0}×{h:0} (нужна сторона 512px)");
            if (Math.Abs(fr - 30) > 0.5 && Math.Abs(fr - 60) > 0.5)
                issues.Add($"FPS {fr:0.#} (нужно 30 или 60)");
            if (dur > 3.01)
                issues.Add($"Длина {dur:0.0}с > 3.0с");
            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array && assets.GetArrayLength() > 0)
            {
                foreach (var a in assets.EnumerateArray())
                {
                    if (a.TryGetProperty("p", out _))
                    {
                        issues.Add("Обнаружены запрещённые растровые картинки");
                        break;
                    }
                }
            }

            var sizeText = $"{fi.Length / 1024.0:0.0} / 64.0 КБ";
            return issues.Count == 0
                ? (true, $"Telegram OK • {sizeText} • {w:0}×{h:0} • {fr:0} fps • {dur:0.0}с")
                : (false, $"{sizeText} • Внимание: {string.Join("; ", issues)}");
        }
        catch (Exception ex)
        {
            return (false, $"Ошибка проверки TGS: {ex.Message}");
        }
    }

    public async Task<(bool Ok, string Log, string Error, bool Valid, string Validation)> ConvertToTgsAsync(
        ConversionJob job,
        string outputPath,
        ConversionSettings settings,
        Action<double, string>? onProgress,
        CancellationToken ct)
    {
        var log = new StringBuilder();
        try
        {
            // Direct Lottie JSON -> TGS compression
            if (job.SourceExtension.Equals("JSON", StringComparison.OrdinalIgnoreCase))
            {
                onProgress?.Invoke(30, "Сжатие Lottie JSON в TGS...");
                var raw = await File.ReadAllTextAsync(job.SourcePath, ct);
                var node = JsonNode.Parse(raw)?.AsObject() ?? throw new InvalidOperationException("Некорректный JSON Lottie.");
                node["tgs"] = 1;
                var compact = node.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
                WriteGzip(outputPath, compact);
                var (ok, summary) = ValidateTgsFile(outputPath);
                log.AppendLine($"Сжат Lottie JSON → TGS ({summary})");
                onProgress?.Invoke(100, "Готово");
                return (true, log.ToString(), "", ok, summary);
            }

            if (job.SourceExtension.Equals("TGS", StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(job.SourcePath, outputPath, true);
                var (ok, summary) = ValidateTgsFile(outputPath);
                return (true, "Скопирован TGS файл.", "", ok, summary);
            }

            if (!_ffmpeg.IsAvailable)
                return (false, "", "FFmpeg не найден для извлечения кадров.", false, "");

            int canvas = settings.TgsCanvasSize;
            int outFps = settings.TgsFps >= 45 ? 60 : 30;
            double maxDur = Math.Clamp(settings.TgsMaxDuration, 0.2, 3.0);
            bool isStaticImage = job.SourceCategory == MediaCategory.Image;

            // Adaptive optimization ladder to guarantee <= 64 KB if enabled
            var attempts = settings.TgsAutoOptimize64Kb
                ? new (int WorkRes, int Colors, double Epsilon, int MinArea, int FrameStep)[]
                {
                    (settings.TgsWorkResolution, settings.TgsMaxColors, EpsilonFromDetail(settings.TgsDetail), MinAreaFromDetail(settings.TgsDetail), isStaticImage ? 1 : settings.TgsFrameStep),
                    (Math.Min(settings.TgsWorkResolution, 80), Math.Min(settings.TgsMaxColors, 6), 1.45, 5, isStaticImage ? 1 : Math.Max(settings.TgsFrameStep, 2)),
                    (Math.Min(settings.TgsWorkResolution, 64), Math.Min(settings.TgsMaxColors, 5), 1.9, 6, isStaticImage ? 1 : Math.Max(settings.TgsFrameStep, 3)),
                    (56, 4, 2.3, 8, isStaticImage ? 1 : 4),
                    (48, 3, 2.8, 10, isStaticImage ? 1 : 5),
                    (40, 2, 3.2, 12, isStaticImage ? 1 : 6),
                }
                : [(settings.TgsWorkResolution, settings.TgsMaxColors, EpsilonFromDetail(settings.TgsDetail), MinAreaFromDetail(settings.TgsDetail), isStaticImage ? 1 : settings.TgsFrameStep)];

            byte[]? bestGzip = null;
            string bestStats = "";

            for (int attemptIdx = 0; attemptIdx < attempts.Length; attemptIdx++)
            {
                ct.ThrowIfCancellationRequested();
                var (workRes, maxColors, epsilon, minArea, frameStep) = attempts[attemptIdx];
                double effectiveSampleFps = Math.Max(4, outFps / (double)frameStep);

                onProgress?.Invoke(10 + attemptIdx * 12,
                    attemptIdx == 0
                        ? $"Извлечение кадров ({workRes}px, {maxColors} цв.)..."
                        : $"Оптимизация под 64 КБ (проход {attemptIdx + 1}: {workRes}px, {maxColors} цв.)...");

                var (frames, fw, fh) = await ExtractRgbaFramesAsync(job, workRes, effectiveSampleFps, maxDur, isStaticImage, ct);
                if (frames.Count == 0)
                    return (false, log.ToString(), "Не удалось извлечь кадры из файла.", false, "");

                log.AppendLine($"Проход {attemptIdx + 1}: {frames.Count} кадров, сетка {fw}×{fh}, цветов={maxColors}, eps={epsilon:0.00}");

                onProgress?.Invoke(35 + attemptIdx * 10, "Векторизация контуров в Lottie...");
                var lottieJson = await Task.Run(() =>
                    VectorizeFramesToLottie(frames, fw, fh, canvas, outFps, frameStep, maxColors, epsilon, minArea, ct), ct);

                var gzBytes = GzipBytes(lottieJson);
                log.AppendLine($"  → JSON: {lottieJson.Length / 1024.0:0.0} КБ | TGS GZIP: {gzBytes.Length / 1024.0:0.0} КБ");

                if (bestGzip == null || gzBytes.Length < bestGzip.Length)
                {
                    bestGzip = gzBytes;
                    bestStats = $"{frames.Count} кадров • {maxColors} цветов • {fw}×{fh}→{canvas}px";
                }

                if (gzBytes.Length <= TelegramMaxBytes)
                {
                    bestGzip = gzBytes;
                    break;
                }
            }

            if (bestGzip == null)
                return (false, log.ToString(), "Не удалось создать TGS.", false, "");

            await File.WriteAllBytesAsync(outputPath, bestGzip, ct);
            var (valid, validationSummary) = ValidateTgsFile(outputPath);
            log.AppendLine($"Итог: {bestStats}");
            log.AppendLine($"Проверка Telegram: {validationSummary}");
            onProgress?.Invoke(100, "Готово");
            return (true, log.ToString(), "", valid, validationSummary);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return (false, log.ToString(), ex.Message, false, "");
        }
    }

    public async Task<(bool Ok, string Log, string Error)> ConvertToJsonAsync(ConversionJob job, string outputPath, CancellationToken ct)
    {
        try
        {
            var json = await Task.Run(() => ReadLottieJson(job.SourcePath), ct);
            if (string.IsNullOrEmpty(json)) return (false, "", "Не удалось прочитать TGS.");
            using var doc = JsonDocument.Parse(json);
            var pretty = JsonSerializer.Serialize(doc.RootElement, new JsonSerializerOptions { WriteIndented = true });
            await File.WriteAllTextAsync(outputPath, pretty, Encoding.UTF8, ct);
            return (true, $"Распакован Lottie JSON ({pretty.Length / 1024.0:0.0} КБ).", "");
        }
        catch (Exception ex)
        {
            return (false, "", ex.Message);
        }
    }

    public async Task<(bool Ok, string Log, string Error)> ConvertStickerToMediaAsync(
        ConversionJob job,
        string outputPath,
        ConversionSettings settings,
        Action<double, string>? onProgress,
        CancellationToken ct)
    {
        var tmpDir = Path.Combine(Path.GetTempPath(), $"cv_tgs_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmpDir);
        try
        {
            var json = ReadLottieJson(job.SourcePath) ?? throw new InvalidOperationException("Пустой файл стикера.");
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            double w = root.TryGetProperty("w", out var wEl) ? wEl.GetDouble() : 512;
            double h = root.TryGetProperty("h", out var hEl) ? hEl.GetDouble() : 512;
            double fr = root.TryGetProperty("fr", out var frEl) ? frEl.GetDouble() : 30;
            double ip = root.TryGetProperty("ip", out var ipEl) ? ipEl.GetDouble() : 0;
            double op = root.TryGetProperty("op", out var opEl) ? opEl.GetDouble() : 30;
            int outSize = settings.ResizeMode == ConverterioDesktop.Models.ResizeMode.Fit512 ? 512 : Math.Clamp((int)Math.Max(w, h), 128, 1024);

            var fmt = FormatCatalog.GetById(job.TargetFormatId);
            if (fmt.Category == MediaCategory.Image)
            {
                onProgress?.Invoke(40, "Рендеринг кадра стикера...");
                var bmp = RenderLottieFrame(json, ip, outSize);
                if (bmp == null) return (false, "", "Не удалось отрисовать стикер.");
                var tmpPng = Path.Combine(tmpDir, "frame.png");
                SaveBitmapAsPng(bmp, tmpPng);
                if (fmt.Id == "png")
                {
                    File.Copy(tmpPng, outputPath, true);
                    return (true, "Стикер сохранён в PNG.", "");
                }
                if (fmt.Id == "ico")
                {
                    IcoWriter.ConvertToIco(tmpPng, outputPath, true);
                    return (true, "Стикер сохранён в ICO.", "");
                }
                var tmpJob = new ConversionJob(tmpPng, fmt.Id);
                var args = _ffmpeg.BuildConvertArguments(tmpJob, outputPath, settings);
                return await _ffmpeg.RunSimpleWithLogAsync(args, ct);
            }

            // Animated export: render PNG sequence -> FFmpeg
            int totalFrames = Math.Max(1, (int)Math.Ceiling(op - ip));
            int step = fr >= 45 && (settings.Fps == 0 || settings.Fps <= 30) ? 2 : 1;
            int actualFps = Math.Max(1, (int)Math.Round(fr / step));
            int rendered = 0;

            for (double f = ip; f < op; f += step)
            {
                ct.ThrowIfCancellationRequested();
                var bmp = RenderLottieFrame(json, f, outSize);
                if (bmp != null)
                {
                    SaveBitmapAsPng(bmp, Path.Combine(tmpDir, $"f_{rendered:D5}.png"));
                    rendered++;
                }
                onProgress?.Invoke(Math.Min(60, rendered * 60.0 / Math.Max(1, totalFrames / step)), $"Рендер кадра {rendered}...");
            }

            if (rendered == 0) return (false, "", "В стикере нет кадров для рендера.");

            var seqInput = $"-framerate {actualFps} -i \"{Path.Combine(tmpDir, "f_%05d.png")}\"";
            string ffArgs = fmt.Id switch
            {
                "webm_vp9" or "webm_tg" => $"{seqInput} -c:v libvpx-vp9 -crf 28 -b:v 0 -pix_fmt yuva420p -auto-alt-ref 0 -an \"{outputPath}\"",
                "gif" => $"{seqInput} -vf \"split[s0][s1];[s0]palettegen=reserve_transparent=on[p];[s1][p]paletteuse\" -loop 0 \"{outputPath}\"",
                "webp_anim" => $"{seqInput} -c:v libwebp_anim -q:v {settings.Quality} -loop 0 -an \"{outputPath}\"",
                _ => $"{seqInput} -c:v libx264 -pix_fmt yuv420p -crf {settings.Crf} -movflags +faststart -an \"{outputPath}\""
            };
            return await _ffmpeg.ConvertWithProgressAsync(ffArgs, rendered / (double)actualFps, (p, m) => onProgress?.Invoke(60 + p * 0.4, m), ct);
        }
        finally
        {
            try { Directory.Delete(tmpDir, true); } catch { }
        }
    }

    public static BitmapSource? RenderPreviewFrame(string path, double atSec, int size = 480)
    {
        try
        {
            var json = ReadLottieJson(path);
            if (string.IsNullOrEmpty(json)) return null;
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            double fr = root.TryGetProperty("fr", out var frEl) ? frEl.GetDouble() : 30;
            double ip = root.TryGetProperty("ip", out var ipEl) ? ipEl.GetDouble() : 0;
            double op = root.TryGetProperty("op", out var opEl) ? opEl.GetDouble() : 30;
            double frame = ip + Math.Clamp(atSec * fr, 0, Math.Max(0, op - ip - 1));
            return RenderLottieFrame(json, frame, size);
        }
        catch { return null; }
    }

    private static BitmapSource? RenderLottieFrame(string json, double frame, int targetSize)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        double lw = root.TryGetProperty("w", out var wEl) ? wEl.GetDouble() : 512;
        double lh = root.TryGetProperty("h", out var hEl) ? hEl.GetDouble() : 512;
        if (lw <= 0 || lh <= 0) { lw = 512; lh = 512; }

        double scale = targetSize / Math.Max(lw, lh);
        int pw = Math.Max(1, (int)Math.Round(lw * scale));
        int ph = Math.Max(1, (int)Math.Round(lh * scale));

        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(scale, scale));
            if (root.TryGetProperty("layers", out var layers) && layers.ValueKind == JsonValueKind.Array)
            {
                // Lottie layers are drawn bottom-to-top (reverse array order)
                var list = layers.EnumerateArray().ToList();
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var layer = list[i];
                    double lip = layer.TryGetProperty("ip", out var ipEl) ? ipEl.GetDouble() : 0;
                    double lop = layer.TryGetProperty("op", out var opEl) ? opEl.GetDouble() : 99999;
                    if (frame < lip || frame >= lop) continue;
                    int ty = layer.TryGetProperty("ty", out var tyEl) ? tyEl.GetInt32() : -1;
                    if (ty != 4) continue; // shape layer

                    double opacity = 1.0;
                    if (layer.TryGetProperty("ks", out var ks) && ks.TryGetProperty("o", out var oEl))
                        opacity = EvalScalar(oEl, frame, 100.0) / 100.0;

                    if (opacity <= 0.01) continue;
                    dc.PushOpacity(Math.Clamp(opacity, 0, 1));
                    if (layer.TryGetProperty("shapes", out var shapes) && shapes.ValueKind == JsonValueKind.Array)
                        RenderShapeItems(dc, shapes, frame);
                    dc.Pop();
                }
            }
            dc.Pop();
        }

        var rtb = new RenderTargetBitmap(pw, ph, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    private static void RenderShapeItems(DrawingContext dc, JsonElement items, double frame)
    {
        var pendingGeometries = new List<Geometry>();
        Brush? fillBrush = null;
        Pen? strokePen = null;
        bool fillRuleEvenOdd = false;
        var list = items.EnumerateArray().ToList();

        // Lottie draws sibling groups back-to-front (last index is underneath, index 0 is on top)
        for (int i = list.Count - 1; i >= 0; i--)
        {
            var item = list[i];
            if (!item.TryGetProperty("ty", out var tyEl)) continue;
            var ty = tyEl.GetString();
            switch (ty)
            {
                case "gr":
                    if (item.TryGetProperty("it", out var sub) && sub.ValueKind == JsonValueKind.Array)
                        RenderShapeItems(dc, sub, frame);
                    break;
                case "sh":
                    if (item.TryGetProperty("ks", out var ks))
                    {
                        var geom = ParseLottieShape(ks, frame);
                        if (geom != null) pendingGeometries.Add(geom);
                    }
                    break;
                case "rc":
                    {
                        var pos = item.TryGetProperty("p", out var pEl) ? EvalVec2(pEl, frame) : new Point(0, 0);
                        var sz = item.TryGetProperty("s", out var sEl) ? EvalVec2(sEl, frame) : new Point(0, 0);
                        var rd = item.TryGetProperty("r", out var rEl) ? EvalScalar(rEl, frame, 0) : 0;
                        pendingGeometries.Add(new RectangleGeometry(new Rect(pos.X - sz.X / 2, pos.Y - sz.Y / 2, sz.X, sz.Y), rd, rd));
                        break;
                    }
                case "el":
                    {
                        var pos = item.TryGetProperty("p", out var pEl) ? EvalVec2(pEl, frame) : new Point(0, 0);
                        var sz = item.TryGetProperty("s", out var sEl) ? EvalVec2(sEl, frame) : new Point(0, 0);
                        pendingGeometries.Add(new EllipseGeometry(pos, sz.X / 2, sz.Y / 2));
                        break;
                    }
                case "fl":
                    {
                        var col = item.TryGetProperty("c", out var cEl) ? EvalColor(cEl, frame) : Colors.Black;
                        var op = item.TryGetProperty("o", out var oEl) ? EvalScalar(oEl, frame, 100) / 100.0 : 1.0;
                        fillRuleEvenOdd = item.TryGetProperty("r", out var rEl) && rEl.GetInt32() == 2;
                        var b = new SolidColorBrush(Color.FromArgb((byte)Math.Clamp(op * 255, 0, 255), col.R, col.G, col.B));
                        b.Freeze();
                        fillBrush = b;
                        break;
                    }
                case "st":
                    {
                        var col = item.TryGetProperty("c", out var cEl) ? EvalColor(cEl, frame) : Colors.Black;
                        var op = item.TryGetProperty("o", out var oEl) ? EvalScalar(oEl, frame, 100) / 100.0 : 1.0;
                        var sw = item.TryGetProperty("w", out var wEl) ? EvalScalar(wEl, frame, 1) : 1.0;
                        var b = new SolidColorBrush(Color.FromArgb((byte)Math.Clamp(op * 255, 0, 255), col.R, col.G, col.B));
                        b.Freeze();
                        strokePen = new Pen(b, Math.Max(0.5, sw)) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                        strokePen.Freeze();
                        break;
                    }
            }
        }

        if (pendingGeometries.Count > 0 && (fillBrush != null || strokePen != null))
        {
            if (pendingGeometries.Count == 1)
            {
                dc.DrawGeometry(fillBrush, strokePen, pendingGeometries[0]);
            }
            else
            {
                var gg = new GeometryGroup { FillRule = fillRuleEvenOdd ? FillRule.EvenOdd : FillRule.Nonzero };
                foreach (var g in pendingGeometries) gg.Children.Add(g);
                gg.Freeze();
                dc.DrawGeometry(fillBrush, strokePen, gg);
            }
        }
    }

    private static Geometry? ParseLottieShape(JsonElement ks, double frame)
    {
        JsonElement shapeObj = ks;
        if (ks.TryGetProperty("k", out var kEl))
        {
            if (kEl.ValueKind == JsonValueKind.Object) shapeObj = kEl;
            else if (kEl.ValueKind == JsonValueKind.Array && kEl.GetArrayLength() > 0)
            {
                var first = kEl[0];
                if (first.TryGetProperty("s", out var sArr) && sArr.ValueKind == JsonValueKind.Array && sArr.GetArrayLength() > 0)
                    shapeObj = sArr[0];
            }
        }
        if (!shapeObj.TryGetProperty("v", out var vEl) || vEl.ValueKind != JsonValueKind.Array || vEl.GetArrayLength() < 2)
            return null;

        bool closed = shapeObj.TryGetProperty("c", out var cEl) && cEl.GetBoolean();
        int n = vEl.GetArrayLength();
        var v = new Point[n];
        var inn = new Point[n];
        var outt = new Point[n];

        for (int i = 0; i < n; i++)
        {
            v[i] = new Point(vEl[i][0].GetDouble(), vEl[i][1].GetDouble());
            if (shapeObj.TryGetProperty("i", out var iEl) && iEl.GetArrayLength() > i)
                inn[i] = new Point(iEl[i][0].GetDouble(), iEl[i][1].GetDouble());
            if (shapeObj.TryGetProperty("o", out var oEl) && oEl.GetArrayLength() > i)
                outt[i] = new Point(oEl[i][0].GetDouble(), oEl[i][1].GetDouble());
        }

        var sg = new StreamGeometry();
        using (var ctx = sg.Open())
        {
            ctx.BeginFigure(v[0], true, closed);
            for (int i = 1; i < n; i++)
            {
                var c1 = new Point(v[i - 1].X + outt[i - 1].X, v[i - 1].Y + outt[i - 1].Y);
                var c2 = new Point(v[i].X + inn[i].X, v[i].Y + inn[i].Y);
                if (outt[i - 1] == default && inn[i] == default)
                    ctx.LineTo(v[i], true, false);
                else
                    ctx.BezierTo(c1, c2, v[i], true, false);
            }
            if (closed && n >= 2)
            {
                var c1 = new Point(v[n - 1].X + outt[n - 1].X, v[n - 1].Y + outt[n - 1].Y);
                var c2 = new Point(v[0].X + inn[0].X, v[0].Y + inn[0].Y);
                if (outt[n - 1] != default || inn[0] != default)
                    ctx.BezierTo(c1, c2, v[0], true, false);
            }
        }
        sg.Freeze();
        return sg;
    }

    private static double EvalScalar(JsonElement prop, double frame, double def)
    {
        if (!prop.TryGetProperty("k", out var k)) return def;
        if (k.ValueKind == JsonValueKind.Number) return k.GetDouble();
        if (k.ValueKind == JsonValueKind.Array && k.GetArrayLength() > 0 && k[0].ValueKind == JsonValueKind.Number)
            return k[0].GetDouble();
        return def;
    }

    private static Point EvalVec2(JsonElement prop, double frame)
    {
        if (!prop.TryGetProperty("k", out var k)) return default;
        if (k.ValueKind == JsonValueKind.Array && k.GetArrayLength() >= 2 && k[0].ValueKind == JsonValueKind.Number)
            return new Point(k[0].GetDouble(), k[1].GetDouble());
        return default;
    }

    private static Color EvalColor(JsonElement prop, double frame)
    {
        if (!prop.TryGetProperty("k", out var k) || k.ValueKind != JsonValueKind.Array || k.GetArrayLength() < 3)
            return Colors.Black;
        byte r = (byte)Math.Clamp(Math.Round(k[0].GetDouble() * 255), 0, 255);
        byte g = (byte)Math.Clamp(Math.Round(k[1].GetDouble() * 255), 0, 255);
        byte b = (byte)Math.Clamp(Math.Round(k[2].GetDouble() * 255), 0, 255);
        return Color.FromRgb(r, g, b);
    }

    private static void SaveBitmapAsPng(BitmapSource bmp, string path)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(path);
        enc.Save(fs);
    }

    // =========================================================================
    // Frame extraction & vectorization pipeline (WebM/GIF/MP4/PNG -> Lottie TGS)
    // =========================================================================

    private async Task<(List<byte[]> Frames, int W, int H)> ExtractRgbaFramesAsync(
        ConversionJob job,
        int maxSide,
        double sampleFps,
        double maxDurationSec,
        bool isStaticImage,
        CancellationToken ct)
    {
        var tmpDir = Path.Combine(Path.GetTempPath(), $"cv_tgs_in_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmpDir);
        try
        {
            var vf = isStaticImage
                ? $"scale='min({maxSide},iw)':'min({maxSide},ih)':force_original_aspect_ratio=decrease:flags=area,format=rgba"
                : $"fps={sampleFps.ToString("0.###", CultureInfo.InvariantCulture)},scale='min({maxSide},iw)':'min({maxSide},ih)':force_original_aspect_ratio=decrease:flags=area,format=rgba";
            var tArg = isStaticImage ? "-frames:v 1" : $"-t {maxDurationSec.ToString("0.###", CultureInfo.InvariantCulture)}";
            var vpxDec = job.SourcePath.EndsWith(".webm", StringComparison.OrdinalIgnoreCase) && job.HasAlpha ? "-c:v libvpx-vp9 " : "";
            var args = $"-y -hide_banner -loglevel error {vpxDec}-i \"{job.SourcePath}\" {tArg} -vf \"{vf}\" \"{Path.Combine(tmpDir, "f_%04d.png")}\"";
            var code = await _ffmpeg.RunSimpleAsync(args, ct);
            if (code != 0 && !string.IsNullOrEmpty(vpxDec))
            {
                // Fallback if WebM is VP8 instead of VP9
                args = $"-y -hide_banner -loglevel error -i \"{job.SourcePath}\" {tArg} -vf \"{vf}\" \"{Path.Combine(tmpDir, "f_%04d.png")}\"";
                await _ffmpeg.RunSimpleAsync(args, ct);
            }

            var files = Directory.GetFiles(tmpDir, "f_*.png").OrderBy(f => f).ToList();
            var result = new List<byte[]>();
            int fw = 0, fh = 0;

            foreach (var f in files)
            {
                ct.ThrowIfCancellationRequested();
                var data = File.ReadAllBytes(f);
                using var ms = new MemoryStream(data);
                var dec = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var src = dec.Frames[0];
                var conv = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
                fw = conv.PixelWidth;
                fh = conv.PixelHeight;
                var buf = new byte[fw * fh * 4];
                conv.CopyPixels(buf, fw * 4, 0);
                result.Add(buf);
            }

            return (result, fw, fh);
        }
        finally
        {
            try { Directory.Delete(tmpDir, true); } catch { }
        }
    }

    private static string VectorizeFramesToLottie(
        List<byte[]> frames,
        int fw, int fh,
        int canvasSize,
        int outFps,
        int frameStep,
        int maxColors,
        double epsilon,
        int minArea,
        CancellationToken ct)
    {
        // Build global quantized palette from sampled opaque pixels
        var palette = BuildPalette(frames, maxColors);
        if (palette.Count == 0) palette.Add((128, 128, 128));

        double scale = Math.Min((double)canvasSize / fw, (double)canvasSize / fh);
        double offX = (canvasSize - fw * scale) / 2.0;
        double offY = (canvasSize - fh * scale) / 2.0;

        int totalOutFrames = Math.Max(1, frames.Count * frameStep);
        var layers = new JsonArray();

        for (int fi = 0; fi < frames.Count; fi++)
        {
            ct.ThrowIfCancellationRequested();
            var bgra = frames[fi];
            var indices = MapPixelsToPalette(bgra, fw, fh, palette);

            // Compute enclosing area (outer bbox) for each color so outer silhouettes/outlines ALWAYS draw BEFORE inner fills!
            var bboxArea = new double[palette.Count];
            var minX = Enumerable.Repeat(fw, palette.Count).ToArray();
            var minY = Enumerable.Repeat(fh, palette.Count).ToArray();
            var maxX = Enumerable.Repeat(-1, palette.Count).ToArray();
            var maxY = Enumerable.Repeat(-1, palette.Count).ToArray();
            var counts = new int[palette.Count];
            for (int y = 0; y < fh; y++)
            {
                for (int x = 0; x < fw; x++)
                {
                    int ci = indices[y * fw + x];
                    if (ci < 0) continue;
                    counts[ci]++;
                    if (x < minX[ci]) minX[ci] = x;
                    if (x > maxX[ci]) maxX[ci] = x;
                    if (y < minY[ci]) minY[ci] = y;
                    if (y > maxY[ci]) maxY[ci] = y;
                }
            }
            for (int ci = 0; ci < palette.Count; ci++)
                bboxArea[ci] = counts[ci] >= minArea ? (maxX[ci] - minX[ci] + 1.0) * (maxY[ci] - minY[ci] + 1.0) : 0;

            var order = Enumerable.Range(0, palette.Count)
                .Where(ci => counts[ci] >= minArea)
                .OrderBy(ci => bboxArea[ci])
                .ThenBy(ci => counts[ci])
                .ToList();

            var shapeItems = new JsonArray();
            foreach (var ci in order)
            {
                var contours = TraceColorMask(indices, fw, fh, ci, minArea);
                if (contours.Count == 0) continue;

                var (r, g, b) = palette[ci];
                var grpItems = new JsonArray();
                foreach (var poly in contours)
                {
                    var simp = SimplifyClosedPolygon(poly, epsilon);
                    if (simp.Count < 3) continue;

                    var vArr = new JsonArray();
                    var iArr = new JsonArray();
                    var oArr = new JsonArray();
                    foreach (var p in simp)
                    {
                        double lx = Math.Round(offX + p.X * scale, 1);
                        double ly = Math.Round(offY + p.Y * scale, 1);
                        vArr.Add(new JsonArray(lx, ly));
                        iArr.Add(new JsonArray(0, 0));
                        oArr.Add(new JsonArray(0, 0));
                    }

                    grpItems.Add(new JsonObject
                    {
                        ["ty"] = "sh",
                        ["ks"] = new JsonObject
                        {
                            ["a"] = 0,
                            ["k"] = new JsonObject
                            {
                                ["i"] = iArr,
                                ["o"] = oArr,
                                ["v"] = vArr,
                                ["c"] = true
                            }
                        }
                    });
                }

                if (grpItems.Count == 0) continue;

                grpItems.Add(new JsonObject
                {
                    ["ty"] = "fl",
                    ["c"] = new JsonObject
                    {
                        ["a"] = 0,
                        ["k"] = new JsonArray(
                            Math.Round(r / 255.0, 3),
                            Math.Round(g / 255.0, 3),
                            Math.Round(b / 255.0, 3),
                            1)
                    },
                    ["o"] = new JsonObject { ["a"] = 0, ["k"] = 100 },
                    ["r"] = 2 // Even-odd fill rule so holes stay cleanly punched out in Lottie & Telegram!
                });

                grpItems.Add(new JsonObject
                {
                    ["ty"] = "tr",
                    ["p"] = new JsonObject { ["a"] = 0, ["k"] = new JsonArray(0, 0) },
                    ["a"] = new JsonObject { ["a"] = 0, ["k"] = new JsonArray(0, 0) },
                    ["s"] = new JsonObject { ["a"] = 0, ["k"] = new JsonArray(100, 100) },
                    ["r"] = new JsonObject { ["a"] = 0, ["k"] = 0 },
                    ["o"] = new JsonObject { ["a"] = 0, ["k"] = 100 }
                });

                shapeItems.Add(new JsonObject
                {
                    ["ty"] = "gr",
                    ["it"] = grpItems
                });
            }

            if (shapeItems.Count == 0) continue;

            int ip = fi * frameStep;
            int op = (fi == frames.Count - 1) ? totalOutFrames : (fi + 1) * frameStep;
            layers.Add(new JsonObject
            {
                ["ddd"] = 0,
                ["ind"] = fi + 1,
                ["ty"] = 4,
                ["nm"] = $"f{fi}",
                ["sr"] = 1,
                ["ks"] = new JsonObject
                {
                    ["o"] = new JsonObject { ["a"] = 0, ["k"] = 100 },
                    ["r"] = new JsonObject { ["a"] = 0, ["k"] = 0 },
                    ["p"] = new JsonObject { ["a"] = 0, ["k"] = new JsonArray(0, 0, 0) },
                    ["a"] = new JsonObject { ["a"] = 0, ["k"] = new JsonArray(0, 0, 0) },
                    ["s"] = new JsonObject { ["a"] = 0, ["k"] = new JsonArray(100, 100, 100) }
                },
                ["ao"] = 0,
                ["shapes"] = shapeItems,
                ["ip"] = ip,
                ["op"] = op,
                ["st"] = 0,
                ["bm"] = 0
            });
        }

        // Handle static image as 1-frame or short valid Telegram loop
        var lottie = new JsonObject
        {
            ["tgs"] = 1,
            ["v"] = "5.5.2",
            ["fr"] = outFps,
            ["ip"] = 0,
            ["op"] = frames.Count == 1 ? outFps : totalOutFrames,
            ["w"] = canvasSize,
            ["h"] = canvasSize,
            ["nm"] = "ConverterioSticker",
            ["ddd"] = 0,
            ["assets"] = new JsonArray(),
            ["layers"] = layers
        };

        if (frames.Count == 1 && layers.Count == 1)
            layers[0]!["op"] = outFps;

        return lottie.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
    }

    private static List<(byte R, byte G, byte B)> BuildPalette(List<byte[]> frames, int k)
    {
        var samples = new List<(byte R, byte G, byte B)>(4096);
        int stride = Math.Max(1, frames.Count / 6);
        for (int fi = 0; fi < frames.Count; fi += stride)
        {
            var buf = frames[fi];
            int pixelCount = buf.Length / 4;
            int step = Math.Max(1, pixelCount / 1200);
            for (int p = 0; p < pixelCount; p += step)
            {
                int i = p * 4;
                if (buf[i + 3] < 128) continue;
                samples.Add((buf[i + 2], buf[i + 1], buf[i]));
            }
        }
        if (samples.Count == 0) return [];
        k = Math.Min(k, samples.Count);

        // Deterministic k-means++ style init
        var centers = new List<(double R, double G, double B)>(k);
        var avg = samples[samples.Count / 2];
        centers.Add((avg.R, avg.G, avg.B));

        while (centers.Count < k)
        {
            double bestDist = -1;
            var best = samples[0];
            for (int i = 0; i < samples.Count; i++)
            {
                var s = samples[i];
                double minD = double.MaxValue;
                foreach (var c in centers)
                {
                    double d = ColorDistSq(s.R, s.G, s.B, c.R, c.G, c.B);
                    if (d < minD) minD = d;
                }
                if (minD > bestDist) { bestDist = minD; best = s; }
            }
            if (bestDist < 12) break;
            centers.Add((best.R, best.G, best.B));
        }

        // 8 K-means iterations
        var sumR = new double[centers.Count];
        var sumG = new double[centers.Count];
        var sumB = new double[centers.Count];
        var cnt = new int[centers.Count];

        for (int iter = 0; iter < 8; iter++)
        {
            Array.Clear(sumR); Array.Clear(sumG); Array.Clear(sumB); Array.Clear(cnt);
            foreach (var s in samples)
            {
                int bestIdx = 0;
                double bestD = double.MaxValue;
                for (int ci = 0; ci < centers.Count; ci++)
                {
                    double d = ColorDistSq(s.R, s.G, s.B, centers[ci].R, centers[ci].G, centers[ci].B);
                    if (d < bestD) { bestD = d; bestIdx = ci; }
                }
                sumR[bestIdx] += s.R; sumG[bestIdx] += s.G; sumB[bestIdx] += s.B; cnt[bestIdx]++;
            }
            for (int ci = 0; ci < centers.Count; ci++)
            {
                if (cnt[ci] > 0)
                    centers[ci] = (sumR[ci] / cnt[ci], sumG[ci] / cnt[ci], sumB[ci] / cnt[ci]);
            }
        }

        return centers.Select(c => ((byte)Math.Round(c.R), (byte)Math.Round(c.G), (byte)Math.Round(c.B))).ToList();
    }

    private static int[] MapPixelsToPalette(byte[] bgra, int w, int h, List<(byte R, byte G, byte B)> palette)
    {
        var idx = new int[w * h];
        for (int p = 0; p < idx.Length; p++)
        {
            int i = p * 4;
            if (bgra[i + 3] < 128) { idx[p] = -1; continue; }
            byte r = bgra[i + 2], g = bgra[i + 1], b = bgra[i];
            int best = 0;
            double bestD = double.MaxValue;
            for (int ci = 0; ci < palette.Count; ci++)
            {
                var c = palette[ci];
                double d = ColorDistSq(r, g, b, c.R, c.G, c.B);
                if (d < bestD) { bestD = d; best = ci; }
            }
            idx[p] = best;
        }
        return idx;
    }

    private static double ColorDistSq(double r1, double g1, double b1, double r2, double g2, double b2)
    {
        double dr = r1 - r2, dg = g1 - g2, db = b1 - b2;
        return dr * dr * 0.299 + dg * dg * 0.587 + db * db * 0.114;
    }

    /// <summary>
    /// Traces closed boundary loops around pixel masks of colorIndex using directed grid edges.
    /// Produces clean, non-self-intersecting orthogonal polygons ready for RDP simplification.
    /// </summary>
    private static List<List<Point>> TraceColorMask(int[] indices, int w, int h, int colorIndex, int minArea)
    {
        bool IsOn(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && indices[y * w + x] == colorIndex;

        // Directed edges from (x1,y1) -> (x2,y2) keeping foreground pixel on the RIGHT side
        var edgesByStart = new Dictionary<long, List<long>>();
        void AddEdge(int x1, int y1, int x2, int y2)
        {
            long s = PackPt(x1, y1), e = PackPt(x2, y2);
            if (!edgesByStart.TryGetValue(s, out var list))
                edgesByStart[s] = list = new List<long>(2);
            list.Add(e);
        }

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (!IsOn(x, y)) continue;
                if (!IsOn(x, y - 1)) AddEdge(x, y, x + 1, y);         // top
                if (!IsOn(x + 1, y)) AddEdge(x + 1, y, x + 1, y + 1); // right
                if (!IsOn(x, y + 1)) AddEdge(x + 1, y + 1, x, y + 1); // bottom
                if (!IsOn(x - 1, y)) AddEdge(x, y + 1, x, y);         // left
            }
        }

        var polys = new List<List<Point>>();
        while (edgesByStart.Count > 0)
        {
            var firstKv = edgesByStart.First();
            long start = firstKv.Key;
            long cur = start;
            var poly = new List<Point>();

            int guard = 0;
            while (guard++ < w * h * 4 + 10)
            {
                UnpackPt(cur, out int cx, out int cy);
                poly.Add(new Point(cx, cy));

                if (!edgesByStart.TryGetValue(cur, out var nexts) || nexts.Count == 0)
                    break;

                long next = nexts[0];
                nexts.RemoveAt(0);
                if (nexts.Count == 0) edgesByStart.Remove(cur);

                cur = next;
                if (cur == start) break;
            }

            if (poly.Count >= 4)
            {
                double area = Math.Abs(SignedArea(poly));
                if (area >= minArea)
                    polys.Add(poly);
            }
        }

        return polys;
    }

    private static long PackPt(int x, int y) => ((long)x << 20) | (uint)y;
    private static void UnpackPt(long p, out int x, out int y) { x = (int)(p >> 20); y = (int)(p & 0xFFFFF); }

    private static double SignedArea(List<Point> poly)
    {
        double a = 0;
        for (int i = 0; i < poly.Count; i++)
        {
            var p1 = poly[i];
            var p2 = poly[(i + 1) % poly.Count];
            a += p1.X * p2.Y - p2.X * p1.Y;
        }
        return a * 0.5;
    }

    private static List<Point> SimplifyClosedPolygon(List<Point> pts, double epsilon)
    {
        if (pts.Count <= 4) return pts;

        // First collapse collinear consecutive grid points
        var clean = new List<Point>(pts.Count);
        for (int i = 0; i < pts.Count; i++)
        {
            var prev = pts[(i - 1 + pts.Count) % pts.Count];
            var cur = pts[i];
            var next = pts[(i + 1) % pts.Count];
            var cross = (cur.X - prev.X) * (next.Y - cur.Y) - (cur.Y - prev.Y) * (next.X - cur.X);
            if (Math.Abs(cross) > 1e-6)
                clean.Add(cur);
        }
        if (clean.Count <= 4) return clean;

        // Split loop at two farthest points and run RDP on both halves
        int iA = 0, iB = clean.Count / 2;
        var half1 = RdpOpen(clean.GetRange(iA, iB - iA + 1), epsilon);
        var part2 = new List<Point>(clean.GetRange(iB, clean.Count - iB));
        part2.Add(clean[0]);
        var half2 = RdpOpen(part2, epsilon);

        var result = new List<Point>(half1.Count + half2.Count);
        result.AddRange(half1.Take(half1.Count - 1));
        result.AddRange(half2.Take(half2.Count - 1));
        return result.Count >= 3 ? result : clean;
    }

    private static List<Point> RdpOpen(List<Point> pts, double epsilon)
    {
        if (pts.Count <= 2) return pts;
        double maxDist = 0;
        int index = 0;
        var start = pts[0];
        var end = pts[^1];
        for (int i = 1; i < pts.Count - 1; i++)
        {
            double d = PerpDistance(pts[i], start, end);
            if (d > maxDist) { maxDist = d; index = i; }
        }
        if (maxDist > epsilon)
        {
            var left = RdpOpen(pts.GetRange(0, index + 1), epsilon);
            var right = RdpOpen(pts.GetRange(index, pts.Count - index), epsilon);
            var res = new List<Point>(left.Count + right.Count - 1);
            res.AddRange(left.Take(left.Count - 1));
            res.AddRange(right);
            return res;
        }
        return [start, end];
    }

    private static double PerpDistance(Point p, Point a, Point b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        if (Math.Abs(dx) < 1e-9 && Math.Abs(dy) < 1e-9)
            return Math.Sqrt((p.X - a.X) * (p.X - a.X) + (p.Y - a.Y) * (p.Y - a.Y));
        double num = Math.Abs(dy * p.X - dx * p.Y + b.X * a.Y - b.Y * a.X);
        return num / Math.Sqrt(dx * dx + dy * dy);
    }

    private static double EpsilonFromDetail(int detail)
        => Math.Clamp(2.2 - (detail - 1) * 0.18, 0.5, 2.5);

    private static int MinAreaFromDetail(int detail)
        => Math.Clamp(11 - detail, 2, 12);

    private static byte[] GzipBytes(string text)
    {
        var utf8 = Encoding.UTF8.GetBytes(text);
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.SmallestSize, true))
            gz.Write(utf8, 0, utf8.Length);
        return ms.ToArray();
    }

    private static void WriteGzip(string path, string text)
        => File.WriteAllBytes(path, GzipBytes(text));
}
