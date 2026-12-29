namespace ConverterioDesktop.Models;

public sealed record PresetDefinition(
    string Id,
    string Title,
    string Subtitle,
    string TargetFormatId,
    string SwatchHex,
    Action<ConversionSettings> ApplySettings);

public static class PresetCatalog
{
    public static readonly IReadOnlyList<PresetDefinition> All =
    [
        new("jpg_to_png", "JPG → PNG (без потерь)", "Четкий экспорт PNG с сохранением размера", "png", "#3B82C4",
            s => { s.ResizeMode = ResizeMode.Original; s.KeepAlpha = true; }),

        new("png_to_jpg", "PNG → JPG (88%)", "Компактное фото на белом фоне", "jpg", "#E07A2B",
            s => { s.Quality = 88; s.JpgBackgroundHex = "#FFFFFF"; s.ResizeMode = ResizeMode.Original; }),

        new("mov_to_mp4", "MOV / QuickTime → H.264", "MP4 (libx264, faststart, yuv420p)", "mp4_h264", "#2E6FB8",
            s => { s.Crf = 21; s.Fps = 0; s.StripAudio = false; s.FastStartMp4 = true; s.ResizeMode = ResizeMode.Original; s.AudioBitrateKbps = 192; }),

        new("qt_to_h264_720", "QuickTime → H.264 720p", "Оптимизированный веб-экспорт 720p", "mp4_h264", "#1F6FA8",
            s => { s.Crf = 23; s.ResizeMode = ResizeMode.Fit720; s.FastStartMp4 = true; s.AudioBitrateKbps = 160; }),

        new("gif_to_webm", "GIF → WebM (VP9 + Alpha)", "Прозрачность и размер в 5–10× меньше", "webm_vp9", "#3A8F4A",
            s => { s.Crf = 28; s.KeepAlpha = true; s.StripAudio = true; s.ResizeMode = ResizeMode.Original; }),

        new("webm_to_tgs", "WebM → TGS (Telegram ≤64КБ)", "Векторизация в Lottie GZIP для стикеров", "tgs", "#0088CC",
            s => {
                s.TgsMaxColors = 8; s.TgsDetail = 5; s.TgsFps = 30; s.TgsMaxDuration = 3.0;
                s.TgsCanvasSize = 512; s.TgsAutoOptimize64Kb = true; s.TgsWorkResolution = 96; s.TgsFrameStep = 2;
                s.StripAudio = true; s.KeepAlpha = true;
            }),

        new("tg_video_sticker", "Telegram Видео-стикер (WebM)", "VP9 Alpha, 512×512, 30 fps, ≤3 сек", "webm_tg", "#2AABEE",
            s => { s.ResizeMode = ResizeMode.Fit512; s.Fps = 30; s.StripAudio = true; s.KeepAlpha = true; s.Crf = 32; s.TrimStartSec = 0; s.TrimEndSec = 3.0; }),

        new("video_to_gif", "Видео → GIF анимация (HQ)", "Оптимизированная палитра, 15 fps", "gif", "#D99A26",
            s => { s.Fps = 15; s.ResizeMode = ResizeMode.Fit480; s.LoopGif = true; s.StripAudio = true; }),

        new("img_to_webp", "Изображение → WebP (85%)", "Баланс качества и веса для веба", "webp", "#4FA64B",
            s => { s.Quality = 85; s.KeepAlpha = true; }),

        new("img_to_ico", "Изображение → ICO (256px)", "Значок Windows с прозрачностью", "ico", "#3A9DA6",
            s => { s.ResizeMode = ResizeMode.Original; s.KeepAlpha = true; }),

        new("video_to_hevc", "Видео → H.265 (HEVC)", "Максимальное сжатие в MP4", "mp4_h265", "#1D4E89",
            s => { s.Crf = 25; s.FastStartMp4 = true; s.StripAudio = false; }),

        new("video_to_flv", "Ретро: Flash Video (FLV)", "Классический формат Macromedia Flash", "flv", "#C83737",
            s => { s.Crf = 24; s.AudioBitrateKbps = 128; s.StripAudio = false; }),

        new("tgs_to_webm", "TGS → WebM (VP9 Alpha)", "Растеризация стикера в видео", "webm_vp9", "#28916A",
            s => { s.KeepAlpha = true; s.StripAudio = true; s.Fps = 30; s.Crf = 26; }),

        new("tgs_to_json", "TGS → Lottie JSON", "Распаковка стикера для редактирования", "lottie_json", "#E6B800",
            _ => { }),

        new("audio_mp3_320", "Аудио/Видео → MP3 320k", "Максимальное качество MP3", "mp3", "#D94E4E",
            s => { s.AudioBitrateKbps = 320; }),

        new("audio_flac", "Аудио → FLAC (без потерь)", "Архивный формат без сжатия потерь", "flac", "#3D7A68",
            _ => { }),
    ];
}
