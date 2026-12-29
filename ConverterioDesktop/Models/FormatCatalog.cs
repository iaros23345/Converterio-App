using System.IO;

namespace ConverterioDesktop.Models;

public enum MediaCategory
{
    Image,
    Video,
    Sticker,
    Audio,
    Unknown
}

public sealed record FormatDefinition(
    string Id,
    string DisplayName,
    string ShortLabel,
    string Extension,
    MediaCategory Category,
    string SwatchHex,
    string CodecInfo,
    string Description,
    bool SupportsAlpha = false,
    bool IsAnimated = false);

public static class FormatCatalog
{
    public static readonly IReadOnlyList<FormatDefinition> All =
    [
        // === Images ===
        new("png", "PNG (без потерь)", "PNG", ".png", MediaCategory.Image, "#3B82C4", "PNG Lossless", "Изображение без потерь с прозрачностью (альфа-канал)", SupportsAlpha: true),
        new("jpg", "JPEG (фото)", "JPG", ".jpg", MediaCategory.Image, "#E07A2B", "MJPEG / JPEG", "Сжатое изображение для фото и веба"),
        new("webp", "WebP (изображение)", "WEBP", ".webp", MediaCategory.Image, "#4FA64B", "libwebp", "Современный компактный формат с альфа-каналом", SupportsAlpha: true),
        new("bmp", "BMP (Bitmap)", "BMP", ".bmp", MediaCategory.Image, "#8C8C8C", "Windows DIB", "Несжатый растровый формат Windows"),
        new("tiff", "TIFF (печать)", "TIFF", ".tiff", MediaCategory.Image, "#6F7F99", "TIFF LZW", "Высокое качество для полиграфии и архивов", SupportsAlpha: true),
        new("ico", "ICO (иконка Windows)", "ICO", ".ico", MediaCategory.Image, "#3A9DA6", "Multi-size ICO", "Значок Windows с размерами до 256×256", SupportsAlpha: true),
        new("tga", "TGA (Targa)", "TGA", ".tga", MediaCategory.Image, "#A67C52", "Truevision TGA", "Классический графический формат 2000-х", SupportsAlpha: true),
        new("avif", "AVIF (сжатие AV1)", "AVIF", ".avif", MediaCategory.Image, "#7B5CA6", "libaom-av1", "Высокоэффективное сжатие изображений", SupportsAlpha: true),

        // === Video & Animation ===
        new("mp4_h264", "MP4 (H.264 / AVC)", "MP4", ".mp4", MediaCategory.Video, "#2E6FB8", "libx264 + AAC", "Универсальное видео H.264 для любых устройств"),
        new("mov_h264", "QuickTime MOV (H.264)", "MOV", ".mov", MediaCategory.Video, "#2980B9", "libx264 + AAC", "Контейнер QuickTime с кодеком H.264"),
        new("mp4_h265", "MP4 (H.265 / HEVC)", "HEVC", ".mp4", MediaCategory.Video, "#1D4E89", "libx265 + AAC", "Экономичный кодек H.265 для 1080p/4K"),
        new("mov_prores", "QuickTime ProRes 422", "ProRes", ".mov", MediaCategory.Video, "#536878", "prores_ks", "Монтажный кодек Apple ProRes 422"),
        new("webm_vp9", "WebM (VP9 + Alpha)", "WEBM", ".webm", MediaCategory.Video, "#3A8F4A", "libvpx-vp9 + Opus", "Веб-видео VP9 с поддержкой прозрачности", SupportsAlpha: true),
        new("webm_vp8", "WebM (VP8)", "VP8", ".webm", MediaCategory.Video, "#5CA858", "libvpx + Vorbis", "Совместимый WebM с кодеком VP8"),
        new("webm_tg", "WebM TG Видео-стикер", "TG-WM", ".webm", MediaCategory.Video, "#2AABEE", "VP9 512px ≤3s", "Готовый видео-стикер Telegram (VP9, 512×512, ≤3с, ≤256КБ)", SupportsAlpha: true, IsAnimated: true),
        new("gif", "GIF (анимация)", "GIF", ".gif", MediaCategory.Video, "#D99A26", "Palette GIF", "Анимированный GIF с оптимизированной палитрой", SupportsAlpha: true, IsAnimated: true),
        new("webp_anim", "WebP (анимация)", "aWEBP", ".webp", MediaCategory.Video, "#66B032", "libwebp_anim", "Анимированный WebP с прозрачностью", SupportsAlpha: true, IsAnimated: true),
        new("mkv", "MKV (Matroska H.264)", "MKV", ".mkv", MediaCategory.Video, "#4A4E69", "libx264 + AAC", "Универсальный контейнер Matroska"),
        new("avi", "AVI (MPEG-4 / Xvid)", "AVI", ".avi", MediaCategory.Video, "#7A6A58", "mpeg4 / mp3", "Классический Windows AVI видеофайл"),
        new("flv", "FLV (Flash Video)", "FLV", ".flv", MediaCategory.Video, "#C83737", "flv / mp3", "Ретро-формат Macromedia/Adobe Flash Video"),
        new("wmv", "WMV (Windows Media)", "WMV", ".wmv", MediaCategory.Video, "#4F7CAC", "wmv2 / wmav2", "Классический формат Windows Media Video"),

        // === Telegram / Vector Stickers ===
        new("tgs", "TGS (Telegram стикер)", "TGS", ".tgs", MediaCategory.Sticker, "#0088CC", "Lottie GZIP ≤64KB", "Векторный анимированный стикер Telegram (gzipped Lottie)", SupportsAlpha: true, IsAnimated: true),
        new("lottie_json", "JSON (Lottie вектор)", "JSON", ".json", MediaCategory.Sticker, "#E6B800", "Lottie 5.5.2", "Читаемый JSON-файл анимации Lottie", SupportsAlpha: true, IsAnimated: true),

        // === Audio ===
        new("mp3", "MP3 (320 kbps макс)", "MP3", ".mp3", MediaCategory.Audio, "#D94E4E", "libmp3lame", "Популярный сжатый аудиоформат"),
        new("wav", "WAV (PCM без потерь)", "WAV", ".wav", MediaCategory.Audio, "#5B7C99", "pcm_s16le", "Несжатый звук студийного качества"),
        new("flac", "FLAC (без потерь)", "FLAC", ".flac", MediaCategory.Audio, "#3D7A68", "flac", "Архивное аудиосжатие без потерь"),
        new("ogg", "OGG (Vorbis)", "OGG", ".ogg", MediaCategory.Audio, "#8F5A9C", "libvorbis", "Открытый формат Ogg Vorbis"),
        new("aac", "AAC (ADTS)", "AAC", ".aac", MediaCategory.Audio, "#B85D3B", "aac", "Эффективное сжатие AAC"),
        new("m4a", "M4A (Apple / AAC)", "M4A", ".m4a", MediaCategory.Audio, "#6E6E80", "aac (MP4)", "Аудиоконтейнер M4A для Apple и мобильных"),
        new("opus", "OGG/Opus (голос)", "OPUS", ".opus", MediaCategory.Audio, "#3F8E8B", "libopus", "Сверхэффективный кодек Opus"),
    ];

    public static FormatDefinition GetById(string id)
        => All.FirstOrDefault(f => string.Equals(f.Id, id, StringComparison.OrdinalIgnoreCase)) ?? All[0];

    public static IReadOnlyList<FormatDefinition> ByCategory(MediaCategory category)
        => All.Where(f => f.Category == category).ToList();

    private static readonly HashSet<string> ImageExts = new(StringComparer.OrdinalIgnoreCase)
        { ".jpg", ".jpeg", ".jpe", ".png", ".bmp", ".dib", ".tif", ".tiff", ".webp", ".ico", ".tga", ".avif", ".jfif", ".ppm", ".pgm" };

    private static readonly HashSet<string> VideoExts = new(StringComparer.OrdinalIgnoreCase)
        { ".mp4", ".m4v", ".mov", ".qt", ".webm", ".mkv", ".avi", ".flv", ".f4v", ".wmv", ".asf", ".mpg", ".mpeg", ".ts", ".m2ts", ".3gp", ".ogv", ".gif" };

    private static readonly HashSet<string> AudioExts = new(StringComparer.OrdinalIgnoreCase)
        { ".mp3", ".wav", ".flac", ".ogg", ".oga", ".aac", ".m4a", ".wma", ".opus", ".aiff", ".aif", ".alac", ".amr" };

    private static readonly HashSet<string> StickerExts = new(StringComparer.OrdinalIgnoreCase)
        { ".tgs", ".json" };

    public static MediaCategory DetectCategory(string filePath)
    {
        var ext = Path.GetExtension(filePath);
        if (string.IsNullOrEmpty(ext)) return MediaCategory.Unknown;
        if (StickerExts.Contains(ext)) return MediaCategory.Sticker;
        if (ImageExts.Contains(ext)) return MediaCategory.Image;
        if (VideoExts.Contains(ext)) return MediaCategory.Video;
        if (AudioExts.Contains(ext)) return MediaCategory.Audio;
        return MediaCategory.Unknown;
    }

    public static bool IsSupportedInput(string filePath)
        => DetectCategory(filePath) != MediaCategory.Unknown;

    public static string SuggestDefaultTarget(string filePath)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        return ext switch
        {
            ".jpg" or ".jpeg" or ".jfif" => "png",
            ".png" => "jpg",
            ".bmp" or ".tga" or ".tif" or ".tiff" => "png",
            ".webp" => "png",
            ".ico" => "png",
            ".avif" => "png",
            ".mov" or ".qt" => "mp4_h264",
            ".gif" => "webm_vp9",
            ".webm" => "mp4_h264",
            ".mp4" or ".m4v" => "webm_vp9",
            ".mkv" or ".avi" or ".flv" or ".wmv" or ".mpg" or ".mpeg" or ".ts" => "mp4_h264",
            ".tgs" => "webm_vp9",
            ".json" => "tgs",
            ".wav" or ".flac" or ".ogg" or ".aac" or ".m4a" or ".wma" or ".opus" or ".aiff" => "mp3",
            ".mp3" => "flac",
            _ => "png"
        };
    }

    public static string FileDialogFilter =>
        "Все поддерживаемые медиа|*.jpg;*.jpeg;*.png;*.webp;*.bmp;*.tif;*.tiff;*.ico;*.tga;*.avif;*.gif;*.mp4;*.m4v;*.mov;*.qt;*.webm;*.mkv;*.avi;*.flv;*.wmv;*.mpg;*.mpeg;*.ts;*.3gp;*.tgs;*.json;*.mp3;*.wav;*.flac;*.ogg;*.aac;*.m4a;*.wma;*.opus|" +
        "Изображения|*.jpg;*.jpeg;*.png;*.webp;*.bmp;*.tif;*.tiff;*.ico;*.tga;*.avif|" +
        "Видео и анимация|*.mp4;*.m4v;*.mov;*.qt;*.webm;*.mkv;*.avi;*.flv;*.wmv;*.mpg;*.mpeg;*.ts;*.3gp;*.gif|" +
        "Стикеры (TGS / Lottie)|*.tgs;*.json|" +
        "Аудио|*.mp3;*.wav;*.flac;*.ogg;*.aac;*.m4a;*.wma;*.opus;*.aiff|" +
        "Все файлы|*.*";
}
