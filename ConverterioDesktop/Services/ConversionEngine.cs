using System.IO;
using ConverterioDesktop.Models;

namespace ConverterioDesktop.Services;

public sealed class ConversionEngine
{
    public FfmpegService Ffmpeg { get; }
    public TgsConverterService Tgs { get; }

    public ConversionEngine(FfmpegService ffmpeg, TgsConverterService tgs)
    {
        Ffmpeg = ffmpeg;
        Tgs = tgs;
    }

    public string ResolveOutputPath(ConversionJob job, ConversionSettings settings)
    {
        var fmt = FormatCatalog.GetById(job.TargetFormatId);
        var srcDir = Path.GetDirectoryName(job.SourcePath) ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        string outDir = settings.OutputFolderMode switch
        {
            OutputFolderMode.SameAsSource => srcDir,
            OutputFolderMode.Custom when !string.IsNullOrWhiteSpace(settings.CustomOutputFolder) => settings.CustomOutputFolder,
            _ => Path.Combine(srcDir, string.IsNullOrWhiteSpace(settings.OutputSubfolderName) ? "converted" : settings.OutputSubfolderName.Trim())
        };

        Directory.CreateDirectory(outDir);

        var baseName = Path.GetFileNameWithoutExtension(job.SourcePath);
        var suffix = string.IsNullOrEmpty(settings.FilenameSuffix) ? "" : settings.FilenameSuffix;
        var candidate = Path.Combine(outDir, baseName + suffix + fmt.Extension);

        if (settings.OverwritePolicy == OverwritePolicy.Rename)
        {
            // Avoid overwriting source or existing files
            if (File.Exists(candidate) || string.Equals(Path.GetFullPath(candidate), Path.GetFullPath(job.SourcePath), StringComparison.OrdinalIgnoreCase))
            {
                int i = 1;
                while (true)
                {
                    var next = Path.Combine(outDir, $"{baseName}{suffix}_{i}{fmt.Extension}");
                    if (!File.Exists(next) && !string.Equals(Path.GetFullPath(next), Path.GetFullPath(job.SourcePath), StringComparison.OrdinalIgnoreCase))
                    {
                        candidate = next;
                        break;
                    }
                    i++;
                }
            }
        }
        return candidate;
    }

    public async Task ConvertJobAsync(ConversionJob job, ConversionSettings settings, CancellationToken ct)
    {
        var fmt = FormatCatalog.GetById(job.TargetFormatId);
        var outputPath = ResolveOutputPath(job, settings);

        if (settings.OverwritePolicy == OverwritePolicy.Skip && File.Exists(outputPath))
        {
            job.Status = JobStatus.Done;
            job.Progress = 100;
            job.OutputPath = outputPath;
            job.OutputSizeBytes = new FileInfo(outputPath).Length;
            job.StatusMessage = "Пропущено (файл существует)";
            return;
        }

        job.Status = JobStatus.Converting;
        job.Progress = 2;
        job.ErrorMessage = "";
        job.TgsValidationInfo = "";
        job.TgsValid = false;
        job.StatusMessage = $"Запуск ({job.ConversionPairLabel})...";

        try
        {
            // 1. To TGS (Telegram Vector Sticker)
            if (fmt.Id == "tgs")
            {
                var (ok, log, err, valid, validation) = await Tgs.ConvertToTgsAsync(job, outputPath, settings, (p, m) =>
                {
                    job.Progress = p;
                    job.StatusMessage = m;
                }, ct);
                job.LogText = log;
                job.TgsValid = valid;
                job.TgsValidationInfo = validation;
                FinishJob(job, outputPath, ok, err);
                return;
            }

            // 2. To Lottie JSON
            if (fmt.Id == "lottie_json")
            {
                var (ok, log, err) = await Tgs.ConvertToJsonAsync(job, outputPath, ct);
                job.LogText = log;
                FinishJob(job, outputPath, ok, err);
                return;
            }

            // 3. From TGS/Lottie JSON -> Image/Video/GIF
            if (job.SourceCategory == MediaCategory.Sticker)
            {
                var (ok, log, err) = await Tgs.ConvertStickerToMediaAsync(job, outputPath, settings, (p, m) =>
                {
                    job.Progress = p;
                    job.StatusMessage = m;
                }, ct);
                job.LogText = log;
                FinishJob(job, outputPath, ok, err);
                return;
            }

            // 4. To Windows ICO (multi-size pure C#)
            if (fmt.Id == "ico")
            {
                job.Progress = 30;
                job.StatusMessage = "Сборка multi-size ICO (256..16px)...";
                await Task.Run(async () =>
                {
                    var src = job.SourcePath;
                    string? tempPng = null;
                    try
                    {
                        if (job.SourceCategory != MediaCategory.Image ||
                            src.EndsWith(".webp", StringComparison.OrdinalIgnoreCase) ||
                            src.EndsWith(".avif", StringComparison.OrdinalIgnoreCase) ||
                            src.EndsWith(".tga", StringComparison.OrdinalIgnoreCase))
                        {
                            tempPng = Path.Combine(Path.GetTempPath(), $"cv_ico_{Guid.NewGuid():N}.png");
                            await Ffmpeg.RunSimpleAsync($"-y -hide_banner -loglevel error -i \"{src}\" -frames:v 1 \"{tempPng}\"", ct);
                            src = tempPng;
                        }
                        IcoWriter.ConvertToIco(src, outputPath, settings.KeepAspect);
                    }
                    finally
                    {
                        if (tempPng != null && File.Exists(tempPng)) try { File.Delete(tempPng); } catch { }
                    }
                }, ct);
                job.LogText = $"Создана multi-size иконка Windows (256, 128, 64, 48, 32, 16px): {outputPath}";
                FinishJob(job, outputPath, File.Exists(outputPath), "Не удалось создать ICO.");
                return;
            }

            // 5. All other Image / Video / Animation / Audio conversions via bundled FFmpeg
            if (!Ffmpeg.IsAvailable)
            {
                FinishJob(job, outputPath, false, "FFmpeg не найден. Убедитесь, что tools\\ffmpeg.exe существует.");
                return;
            }

            var args = Ffmpeg.BuildConvertArguments(job, outputPath, settings);
            double dur = fmt.Id == "webm_tg"
                ? Math.Min(3.0, job.DurationSec > 0 ? job.DurationSec : 3.0)
                : (settings.TrimEndSec > settings.TrimStartSec ? settings.TrimEndSec - settings.TrimStartSec : job.DurationSec);

            var (ffOk, ffLog, ffErr) = await Ffmpeg.ConvertWithProgressAsync(args, dur, (p, m) =>
            {
                job.Progress = p;
                job.StatusMessage = m;
            }, ct);

            job.LogText = ffLog;

            // For Telegram Video Sticker check 256 KB guideline
            if (ffOk && fmt.Id == "webm_tg" && File.Exists(outputPath))
            {
                var sz = new FileInfo(outputPath).Length;
                job.TgsValid = sz <= 256 * 1024;
                job.TgsValidationInfo = sz <= 256 * 1024
                    ? $"TG Видео-стикер OK • {sz / 1024.0:0.0} / 256 КБ"
                    : $"Размер {sz / 1024.0:0.0} КБ > 256 КБ (попробуйте уменьшить длительность или повысить CRF)";
            }

            FinishJob(job, outputPath, ffOk, ffErr);
        }
        catch (OperationCanceledException)
        {
            job.Status = JobStatus.Cancelled;
            job.StatusMessage = "Отменено пользователем";
            TryDeletePartial(outputPath);
        }
        catch (Exception ex)
        {
            job.LogText += "\n" + ex;
            FinishJob(job, outputPath, false, ex.Message);
        }
    }

    private static void FinishJob(ConversionJob job, string outputPath, bool ok, string error)
    {
        if (ok && File.Exists(outputPath))
        {
            job.OutputPath = outputPath;
            job.OutputSizeBytes = new FileInfo(outputPath).Length;
            job.Progress = 100;
            job.Status = JobStatus.Done;
            job.StatusMessage = $"Готово: {job.OutputSizeLabel}" + (string.IsNullOrEmpty(job.CompressionSummary) ? "" : $" ({job.CompressionSummary})");
        }
        else
        {
            job.Status = JobStatus.Error;
            job.ErrorMessage = string.IsNullOrWhiteSpace(error) ? "Ошибка конвертации" : error;
            job.StatusMessage = "Ошибка: " + job.ErrorMessage;
        }
    }

    private static void TryDeletePartial(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
