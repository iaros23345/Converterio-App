using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace ConverterioDesktop.Models;

public enum OutputFolderMode
{
    SameAsSource,
    Subfolder,
    Custom
}

public enum OverwritePolicy
{
    Rename,
    Overwrite,
    Skip
}

public enum ResizeMode
{
    Original,
    Fit512,
    Fit1080,
    Fit720,
    Fit480,
    Custom
}

public sealed class ConversionSettings : INotifyPropertyChanged
{
    private OutputFolderMode _outputFolderMode = OutputFolderMode.Subfolder;
    private string _customOutputFolder = "";
    private string _outputSubfolderName = "converted";
    private OverwritePolicy _overwritePolicy = OverwritePolicy.Rename;
    private string _filenameSuffix = "";

    private int _quality = 88;
    private int _crf = 23;
    private ResizeMode _resizeMode = ResizeMode.Original;
    private int _customWidth = 1280;
    private int _customHeight = 720;
    private bool _keepAspect = true;
    private int _fps = 0;
    private int _videoBitrateKbps = 0;
    private int _audioBitrateKbps = 192;

    private bool _keepAlpha = true;
    private bool _stripAudio = false;
    private bool _loopGif = true;
    private bool _fastStartMp4 = true;
    private string _jpgBackgroundHex = "#FFFFFF";
    private double _trimStartSec = 0;
    private double _trimEndSec = 0;

    // TGS / Telegram vector sticker settings
    private int _tgsMaxColors = 8;
    private int _tgsDetail = 5;           // 1..10
    private int _tgsFps = 30;             // 30 or 60 (Telegram spec)
    private double _tgsMaxDuration = 3.0; // max 3.0s (Telegram spec)
    private int _tgsCanvasSize = 512;     // 512x512 (Telegram spec)
    private bool _tgsAutoOptimize64Kb = true;
    private int _tgsWorkResolution = 96;  // internal trace grid (48..140)
    private int _tgsFrameStep = 2;        // sample every Nth frame to keep <=64KB

    public OutputFolderMode OutputFolderMode { get => _outputFolderMode; set => SetField(ref _outputFolderMode, value); }
    public string CustomOutputFolder { get => _customOutputFolder; set => SetField(ref _customOutputFolder, value); }
    public string OutputSubfolderName { get => _outputSubfolderName; set => SetField(ref _outputSubfolderName, value); }
    public OverwritePolicy OverwritePolicy { get => _overwritePolicy; set => SetField(ref _overwritePolicy, value); }
    public string FilenameSuffix { get => _filenameSuffix; set => SetField(ref _filenameSuffix, value); }

    public int Quality { get => _quality; set => SetField(ref _quality, Math.Clamp(value, 1, 100)); }
    public int Crf { get => _crf; set => SetField(ref _crf, Math.Clamp(value, 12, 42)); }
    public ResizeMode ResizeMode { get => _resizeMode; set => SetField(ref _resizeMode, value); }
    public int CustomWidth { get => _customWidth; set => SetField(ref _customWidth, Math.Clamp(value, 16, 7680)); }
    public int CustomHeight { get => _customHeight; set => SetField(ref _customHeight, Math.Clamp(value, 16, 4320)); }
    public bool KeepAspect { get => _keepAspect; set => SetField(ref _keepAspect, value); }
    public int Fps { get => _fps; set => SetField(ref _fps, Math.Clamp(value, 0, 120)); }
    public int VideoBitrateKbps { get => _videoBitrateKbps; set => SetField(ref _videoBitrateKbps, Math.Max(0, value)); }
    public int AudioBitrateKbps { get => _audioBitrateKbps; set => SetField(ref _audioBitrateKbps, Math.Clamp(value, 32, 512)); }

    public bool KeepAlpha { get => _keepAlpha; set => SetField(ref _keepAlpha, value); }
    public bool StripAudio { get => _stripAudio; set => SetField(ref _stripAudio, value); }
    public bool LoopGif { get => _loopGif; set => SetField(ref _loopGif, value); }
    public bool FastStartMp4 { get => _fastStartMp4; set => SetField(ref _fastStartMp4, value); }
    public string JpgBackgroundHex { get => _jpgBackgroundHex; set => SetField(ref _jpgBackgroundHex, value); }
    public double TrimStartSec { get => _trimStartSec; set => SetField(ref _trimStartSec, Math.Max(0, value)); }
    public double TrimEndSec { get => _trimEndSec; set => SetField(ref _trimEndSec, Math.Max(0, value)); }

    public int TgsMaxColors { get => _tgsMaxColors; set => SetField(ref _tgsMaxColors, Math.Clamp(value, 2, 16)); }
    public int TgsDetail { get => _tgsDetail; set => SetField(ref _tgsDetail, Math.Clamp(value, 1, 10)); }
    public int TgsFps { get => _tgsFps; set => SetField(ref _tgsFps, value >= 45 ? 60 : 30); }
    public double TgsMaxDuration { get => _tgsMaxDuration; set => SetField(ref _tgsMaxDuration, Math.Clamp(value, 0.2, 3.0)); }
    public int TgsCanvasSize { get => _tgsCanvasSize; set => SetField(ref _tgsCanvasSize, Math.Clamp(value, 128, 512)); }
    public bool TgsAutoOptimize64Kb { get => _tgsAutoOptimize64Kb; set => SetField(ref _tgsAutoOptimize64Kb, value); }
    public int TgsWorkResolution { get => _tgsWorkResolution; set => SetField(ref _tgsWorkResolution, Math.Clamp(value, 32, 160)); }
    public int TgsFrameStep { get => _tgsFrameStep; set => SetField(ref _tgsFrameStep, Math.Clamp(value, 1, 6)); }

    public ConversionSettings Clone() => (ConversionSettings)MemberwiseClone();

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        return true;
    }
}
