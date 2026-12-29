using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media.Imaging;

namespace ConverterioDesktop.Models;

public enum JobStatus
{
    Waiting,
    Converting,
    Done,
    Error,
    Cancelled
}

public sealed class ConversionJob : INotifyPropertyChanged
{
    private string _targetFormatId = "png";
    private JobStatus _status = JobStatus.Waiting;
    private double _progress = 0;
    private string _statusMessage = "Готов";
    private string? _outputPath;
    private long _outputSizeBytes;
    private string _errorMessage = "";
    private string _tgsValidationInfo = "";
    private bool _tgsValid = false;

    private int _width;
    private int _height;
    private double _durationSec;
    private double _fps;
    private string _videoCodec = "";
    private string _audioCodec = "";
    private bool _hasAlpha;
    private bool _isProbed;
    private BitmapSource? _thumbnail;
    private string _logText = "";

    public Guid Id { get; } = Guid.NewGuid();
    public string SourcePath { get; }
    public string FileName => Path.GetFileName(SourcePath);
    public string SourceExtension => Path.GetExtension(SourcePath).TrimStart('.').ToUpperInvariant();
    public long SourceSizeBytes { get; }
    public MediaCategory SourceCategory { get; }

    public string TargetFormatId
    {
        get => _targetFormatId;
        set
        {
            if (SetField(ref _targetFormatId, value))
            {
                OnPropertyChanged(nameof(TargetFormat));
                OnPropertyChanged(nameof(TargetLabel));
                OnPropertyChanged(nameof(ConversionPairLabel));
            }
        }
    }

    public FormatDefinition TargetFormat => FormatCatalog.GetById(_targetFormatId);
    public string TargetLabel => TargetFormat.ShortLabel;
    public string ConversionPairLabel => $"{SourceExtension} → {TargetLabel}";

    public JobStatus Status
    {
        get => _status;
        set
        {
            if (SetField(ref _status, value))
            {
                OnPropertyChanged(nameof(StatusLabel));
                OnPropertyChanged(nameof(IsActive));
            }
        }
    }

    public bool IsActive => _status == JobStatus.Converting;

    public string StatusLabel => _status switch
    {
        JobStatus.Waiting => "Ожидает",
        JobStatus.Converting => $"{_progress:0}%",
        JobStatus.Done => "Готово",
        JobStatus.Error => "Ошибка",
        JobStatus.Cancelled => "Отменено",
        _ => ""
    };

    public double Progress
    {
        get => _progress;
        set
        {
            var clamped = Math.Clamp(value, 0, 100);
            if (SetField(ref _progress, clamped))
                OnPropertyChanged(nameof(StatusLabel));
        }
    }

    public string StatusMessage { get => _statusMessage; set => SetField(ref _statusMessage, value); }
    public string? OutputPath { get => _outputPath; set => SetField(ref _outputPath, value); }

    public long OutputSizeBytes
    {
        get => _outputSizeBytes;
        set
        {
            if (SetField(ref _outputSizeBytes, value))
            {
                OnPropertyChanged(nameof(OutputSizeLabel));
                OnPropertyChanged(nameof(CompressionSummary));
            }
        }
    }

    public string SourceSizeLabel => FormatBytes(SourceSizeBytes);
    public string OutputSizeLabel => _outputSizeBytes > 0 ? FormatBytes(_outputSizeBytes) : "—";

    public string CompressionSummary
    {
        get
        {
            if (_outputSizeBytes <= 0 || SourceSizeBytes <= 0) return "";
            var pct = (1.0 - (double)_outputSizeBytes / SourceSizeBytes) * 100.0;
            return pct >= 0 ? $"−{pct:0}%" : $"+{-pct:0}%";
        }
    }

    public string ErrorMessage { get => _errorMessage; set => SetField(ref _errorMessage, value); }
    public string TgsValidationInfo { get => _tgsValidationInfo; set => SetField(ref _tgsValidationInfo, value); }
    public bool TgsValid { get => _tgsValid; set => SetField(ref _tgsValid, value); }

    public int Width { get => _width; set { if (SetField(ref _width, value)) OnPropertyChanged(nameof(DimensionsLabel)); } }
    public int Height { get => _height; set { if (SetField(ref _height, value)) OnPropertyChanged(nameof(DimensionsLabel)); } }
    public double DurationSec { get => _durationSec; set { if (SetField(ref _durationSec, value)) OnPropertyChanged(nameof(DurationLabel)); } }
    public double Fps { get => _fps; set => SetField(ref _fps, value); }
    public string VideoCodec { get => _videoCodec; set => SetField(ref _videoCodec, value); }
    public string AudioCodec { get => _audioCodec; set => SetField(ref _audioCodec, value); }
    public bool HasAlpha { get => _hasAlpha; set => SetField(ref _hasAlpha, value); }
    public bool IsProbed { get => _isProbed; set => SetField(ref _isProbed, value); }
    public BitmapSource? Thumbnail { get => _thumbnail; set => SetField(ref _thumbnail, value); }
    public string LogText { get => _logText; set => SetField(ref _logText, value); }

    public string DimensionsLabel => (_width > 0 && _height > 0) ? $"{_width}×{_height}" : "—";
    public string DurationLabel => _durationSec > 0 ? TimeSpan.FromSeconds(_durationSec).ToString(_durationSec >= 3600 ? @"hh\:mm\:ss" : @"mm\:ss\.f") : "—";

    public string InfoLine => SourceCategory switch
    {
        MediaCategory.Audio => $"{SourceExtension} • {(string.IsNullOrEmpty(AudioCodec) ? "audio" : AudioCodec)} • {DurationLabel} • {SourceSizeLabel}",
        MediaCategory.Sticker => $"{SourceExtension} • {DimensionsLabel} • {(_fps > 0 ? $"{_fps:0.#} fps • " : "")}{DurationLabel} • {SourceSizeLabel}",
        MediaCategory.Image => $"{SourceExtension} • {DimensionsLabel} • {SourceSizeLabel}",
        _ => $"{SourceExtension} • {DimensionsLabel} • {(_fps > 0 ? $"{_fps:0.#} fps • " : "")}{DurationLabel} • {SourceSizeLabel}"
    };

    public ConversionJob(string sourcePath, string targetFormatId)
    {
        SourcePath = sourcePath;
        _targetFormatId = targetFormatId;
        SourceCategory = FormatCatalog.DetectCategory(sourcePath);
        try
        {
            var fi = new FileInfo(sourcePath);
            SourceSizeBytes = fi.Exists ? fi.Length : 0;
        }
        catch
        {
            SourceSizeBytes = 0;
        }
    }

    public static string FormatBytes(long bytes)
    {
        string[] units = ["Б", "КБ", "МБ", "ГБ"];
        double val = bytes;
        int idx = 0;
        while (val >= 1024 && idx < units.Length - 1)
        {
            val /= 1024;
            idx++;
        }
        return idx == 0 ? $"{val:0} {units[idx]}" : $"{val:0.0} {units[idx]}";
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
