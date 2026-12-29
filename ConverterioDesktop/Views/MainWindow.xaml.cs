using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using ConverterioDesktop.Models;
using ConverterioDesktop.Services;
using Microsoft.Win32;

namespace ConverterioDesktop.Views;

public partial class MainWindow : Window
{
    public ObservableCollection<ConversionJob> Jobs { get; } = [];

    private readonly ConversionSettings _settings = new();
    private readonly FfmpegService _ffmpeg;
    private readonly TgsConverterService _tgs;
    private readonly ConversionEngine _engine;

    private CancellationTokenSource? _cts;
    private bool _isConverting;
    private bool _suppressUiEvents = true;

    public MainWindow()
    {
        InitializeComponent();

        _ffmpeg = new FfmpegService();
        _tgs = new TgsConverterService(_ffmpeg);
        _engine = new ConversionEngine(_ffmpeg, _tgs);

        QueueList.ItemsSource = Jobs;

        if (_ffmpeg.IsAvailable)
        {
            FfmpegDot.Fill = new SolidColorBrush(Color.FromRgb(54, 161, 68));
            TxtFfmpegBadge.Text = "FFmpeg готов";
        }
        else
        {
            FfmpegDot.Fill = new SolidColorBrush(Color.FromRgb(209, 52, 56));
            TxtFfmpegBadge.Text = "Нет FFmpeg";
        }

        // Пресеты в меню и правой панели
        PresetList.ItemsSource = PresetCatalog.All;
        foreach (var preset in PresetCatalog.All)
        {
            var mi = new MenuItem { Header = preset.Title, Tag = preset.Id };
            mi.Click += PresetMenuItem_Click;
            MenuPresets.Items.Add(mi);
        }

        // Категории и форматы
        CmbFormatCategory.SelectedIndex = 0;
        RefreshFormatList(MediaCategory.Unknown, selectFormatId: "png");
        UpdateEmptyState();
        _suppressUiEvents = false;
    }

    // =========================================================================
    //  Добавление файлов и Drag & Drop
    // =========================================================================

    private void AddFiles_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Выберите файлы для конвертации",
            Filter = FormatCatalog.FileDialogFilter,
            Multiselect = true
        };
        if (dlg.ShowDialog(this) == true)
            _ = AddPathsAsync(dlg.FileNames);
    }

    private void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Выберите папку с файлами" };
        if (dlg.ShowDialog(this) == true && Directory.Exists(dlg.FolderName))
        {
            var files = Directory.EnumerateFiles(dlg.FolderName, "*.*", SearchOption.TopDirectoryOnly)
                .Where(FormatCatalog.IsSupportedInput)
                .ToArray();
            if (files.Length == 0)
            {
                MessageBox.Show(this, "В выбранной папке не найдено поддерживаемых файлов.", "Converterio Desktop", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            _ = AddPathsAsync(files);
        }
    }

    public async Task AddPathsAsync(IEnumerable<string> paths, string? forceTargetFormatId = null)
    {
        var added = new List<ConversionJob>();
        foreach (var rawPath in paths)
        {
            if (Directory.Exists(rawPath))
            {
                foreach (var f in Directory.EnumerateFiles(rawPath, "*.*", SearchOption.TopDirectoryOnly))
                {
                    if (FormatCatalog.IsSupportedInput(f))
                        TryEnqueue(f, forceTargetFormatId, added);
                }
            }
            else if (File.Exists(rawPath))
            {
                TryEnqueue(rawPath, forceTargetFormatId, added);
            }
        }

        if (added.Count == 0) return;

        UpdateEmptyState();
        QueueList.SelectedItem = added[0];
        SetStatus($"Добавлено файлов: {added.Count}. Чтение параметров...");

        foreach (var job in added)
        {
            await _ffmpeg.ProbeAsync(job);
            if (QueueList.SelectedItem == job)
                RefreshSelectionPreview(job);
        }
        SetStatus($"Готов к конвертации. Файлов в списке: {Jobs.Count}.");
    }

    private void TryEnqueue(string path, string? forceTargetId, List<ConversionJob> added)
    {
        if (Jobs.Any(j => string.Equals(j.SourcePath, path, StringComparison.OrdinalIgnoreCase)))
            return;
        var target = forceTargetId ?? FormatCatalog.SuggestDefaultTarget(path);
        var job = new ConversionJob(path, target);
        Jobs.Add(job);
        added.Add(job);
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            DropOverlay.Visibility = Visibility.Visible;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        DropOverlay.Visibility = Visibility.Collapsed;
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            _ = AddPathsAsync(files);
        }
    }

    protected override void OnDragLeave(DragEventArgs e)
    {
        base.OnDragLeave(e);
        DropOverlay.Visibility = Visibility.Collapsed;
    }

    // =========================================================================
    //  Выбор файла и предпросмотр
    // =========================================================================

    private ConversionJob? SelectedJob => QueueList.SelectedItem as ConversionJob;

    private void QueueList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var job = SelectedJob;
        RefreshSelectionPreview(job);

        if (job != null)
        {
            _suppressUiEvents = true;
            CmbTargetFormat.SelectedValue = job.TargetFormatId;
            _suppressUiEvents = false;
            TxtLog.Text = job.LogText;
            UpdateTgsValidationUi(job);
        }
    }

    private void RefreshSelectionPreview(ConversionJob? job)
    {
        if (job == null)
        {
            PreviewImage.Source = null;
            TxtNoPreview.Text = "Файл не выбран";
            TxtNoPreview.Visibility = Visibility.Visible;
            PreviewPairBadge.Visibility = Visibility.Collapsed;
            TxtPreviewName.Text = "—";
            TxtPreviewInfo.Text = "Выберите файл в списке слева";
            BtnConvertOne.IsEnabled = false;
            BtnOpenResultFile.Visibility = Visibility.Collapsed;
            return;
        }

        TxtPreviewName.Text = job.FileName;
        TxtPreviewInfo.Text = job.InfoLine + (string.IsNullOrEmpty(job.TgsValidationInfo) ? "" : "\n" + job.TgsValidationInfo);
        PreviewPairBadge.Visibility = Visibility.Visible;
        PreviewPairBadge.Background = new SolidColorBrush(ParseColor(job.TargetFormat.SwatchHex));
        TxtPreviewPair.Text = job.ConversionPairLabel;
        BtnConvertOne.IsEnabled = !_isConverting;
        BtnOpenResultFile.Visibility = job.Status == JobStatus.Done && !string.IsNullOrEmpty(job.OutputPath)
            ? Visibility.Visible : Visibility.Collapsed;

        if (job.Thumbnail != null)
        {
            PreviewImage.Source = job.Thumbnail;
            TxtNoPreview.Visibility = Visibility.Collapsed;
        }
        else if (job.SourceCategory == MediaCategory.Audio)
        {
            PreviewImage.Source = null;
            TxtNoPreview.Text = "Аудиофайл ♪";
            TxtNoPreview.Visibility = Visibility.Visible;
        }
        else
        {
            PreviewImage.Source = null;
            TxtNoPreview.Text = "Нет предпросмотра";
            TxtNoPreview.Visibility = Visibility.Visible;
        }

        UpdateTgsValidationUi(job);
    }

    private void UpdateTgsValidationUi(ConversionJob? job)
    {
        if (job != null && !string.IsNullOrEmpty(job.TgsValidationInfo))
        {
            TxtTgsValidation.Text = job.TgsValidationInfo;
            TxtTgsValidation.Foreground = job.TgsValid
                ? new SolidColorBrush(Color.FromRgb(25, 118, 45))
                : new SolidColorBrush(Color.FromRgb(180, 95, 15));
            if (job.OutputSizeBytes > 0)
                TgsSizeBar.Value = Math.Min(64, job.OutputSizeBytes / 1024.0);
        }
        else
        {
            TxtTgsValidation.Text = "Создаёт чистый векторный Lottie TGS без встроенных растровых картинок.";
            TxtTgsValidation.Foreground = new SolidColorBrush(Color.FromRgb(68, 68, 68));
            TgsSizeBar.Value = 0;
        }
    }

    private void ToggleChecker_Click(object sender, RoutedEventArgs e)
    {
        PreviewHost.Background = ChkPreviewAlpha.IsChecked == true
            ? (Brush)FindResource("CheckerboardBrush")
            : Brushes.White;
    }

    private void UpdateEmptyState()
    {
        EmptyStatePanel.Visibility = Jobs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // =========================================================================
    //  Выбор формата и пресетов
    // =========================================================================

    private void FormatCategory_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents || CmbTargetFormat == null || CmbFormatCategory.SelectedItem is not ComboBoxItem item) return;
        var tag = item.Tag?.ToString() ?? "All";
        MediaCategory cat = tag switch
        {
            "Image" => MediaCategory.Image,
            "Video" => MediaCategory.Video,
            "Sticker" => MediaCategory.Sticker,
            "Audio" => MediaCategory.Audio,
            _ => MediaCategory.Unknown
        };
        RefreshFormatList(cat, SelectedJob?.TargetFormatId);
    }

    private void RefreshFormatList(MediaCategory filter, string? selectFormatId)
    {
        var items = filter == MediaCategory.Unknown
            ? FormatCatalog.All
            : FormatCatalog.ByCategory(filter);

        _suppressUiEvents = true;
        CmbTargetFormat.ItemsSource = items;
        if (!string.IsNullOrEmpty(selectFormatId) && items.Any(f => f.Id == selectFormatId))
            CmbTargetFormat.SelectedValue = selectFormatId;
        else if (items.Count > 0)
            CmbTargetFormat.SelectedIndex = 0;
        _suppressUiEvents = false;
    }

    private void TargetFormat_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents || CmbTargetFormat.SelectedValue is not string formatId) return;
        ApplyTargetFormat(formatId);
    }

    private void ApplyTargetFormat(string formatId)
    {
        var job = SelectedJob;
        if (job != null)
        {
            job.TargetFormatId = formatId;
            if (job.Status == JobStatus.Done) { job.Status = JobStatus.Waiting; job.Progress = 0; job.StatusMessage = "Готов"; }
            RefreshSelectionPreview(job);
        }
        else if (Jobs.Count > 0)
        {
            foreach (var j in Jobs) j.TargetFormatId = formatId;
        }

        if (formatId == "tgs")
            SettingsTabs.SelectedIndex = 2;
    }

    private void ApplyFormatToAll_Click(object sender, RoutedEventArgs e)
    {
        if (CmbTargetFormat.SelectedValue is not string formatId || Jobs.Count == 0) return;
        foreach (var j in Jobs)
        {
            j.TargetFormatId = formatId;
            if (j.Status == JobStatus.Done) { j.Status = JobStatus.Waiting; j.Progress = 0; j.StatusMessage = "Готов"; }
        }
        if (SelectedJob != null) RefreshSelectionPreview(SelectedJob);
        SetStatus($"Формат {FormatCatalog.GetById(formatId).ShortLabel} применён ко всем файлам ({Jobs.Count}).");
    }

    private void PresetItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string id) ApplyPreset(id);
    }

    private void PresetMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.Tag is string id) ApplyPreset(id);
    }

    private void ApplyPreset(string presetId)
    {
        var preset = PresetCatalog.All.FirstOrDefault(p => p.Id == presetId);
        if (preset == null) return;

        preset.ApplySettings(_settings);
        SyncUiFromSettings();

        _suppressUiEvents = true;
        CmbFormatCategory.SelectedIndex = 0;
        RefreshFormatList(MediaCategory.Unknown, preset.TargetFormatId);
        _suppressUiEvents = false;

        ApplyTargetFormat(preset.TargetFormatId);
        SetStatus($"Применён пресет: {preset.Title}");
    }

    // =========================================================================
    //  Запуск конвертации
    // =========================================================================

    private async void ConvertAll_Click(object sender, RoutedEventArgs e)
    {
        if (_isConverting) return;
        if (Jobs.Count == 0)
        {
            AddFiles_Click(sender, e);
            return;
        }
        var toRun = Jobs.Where(j => j.Status != JobStatus.Done).ToList();
        if (toRun.Count == 0) toRun = Jobs.ToList();
        await RunBatchAsync(toRun);
    }

    private async void ConvertSelected_Click(object sender, RoutedEventArgs e)
    {
        if (_isConverting || SelectedJob == null) return;
        await RunBatchAsync([SelectedJob]);
    }

    private async Task RunBatchAsync(IReadOnlyList<ConversionJob> batch)
    {
        _isConverting = true;
        _cts = new CancellationTokenSource();
        BtnConvertAll.IsEnabled = false;
        BtnConvertOne.IsEnabled = false;
        OverallProgress.Value = 0;
        TxtOverallPct.Text = "0%";
        var snapshotSettings = _settings.Clone();
        int done = 0, errors = 0;

        try
        {
            for (int i = 0; i < batch.Count; i++)
            {
                _cts.Token.ThrowIfCancellationRequested();
                var job = batch[i];
                QueueList.SelectedItem = job;
                SetStatus($"[{i + 1}/{batch.Count}] {job.FileName} ({job.ConversionPairLabel})...");

                void OnProgressUpdate(object? _, System.ComponentModel.PropertyChangedEventArgs args)
                {
                    if (args.PropertyName is nameof(ConversionJob.Progress) or nameof(ConversionJob.StatusMessage))
                    {
                        Dispatcher.InvokeAsync(() =>
                        {
                            double overall = (i * 100.0 + job.Progress) / batch.Count;
                            OverallProgress.Value = overall;
                            TxtOverallPct.Text = $"{overall:0}%";
                            SetStatus($"[{i + 1}/{batch.Count}] {job.FileName} — {job.StatusMessage}");
                        });
                    }
                }

                job.PropertyChanged += OnProgressUpdate;
                try
                {
                    await _engine.ConvertJobAsync(job, snapshotSettings, _cts.Token);
                }
                finally
                {
                    job.PropertyChanged -= OnProgressUpdate;
                }

                if (job.Status == JobStatus.Done) done++;
                else if (job.Status == JobStatus.Error) errors++;

                if (SelectedJob == job)
                {
                    TxtLog.Text = job.LogText;
                    RefreshSelectionPreview(job);
                }
            }

            OverallProgress.Value = 100;
            TxtOverallPct.Text = "100%";
            SetStatus($"Готово! Успешно: {done}" + (errors > 0 ? $", ошибок: {errors}" : "."));
        }
        catch (OperationCanceledException)
        {
            SetStatus("Конвертация остановлена.");
        }
        finally
        {
            _isConverting = false;
            BtnConvertAll.IsEnabled = true;
            BtnConvertOne.IsEnabled = SelectedJob != null;
            _cts?.Dispose();
            _cts = null;
        }
    }

    private void CancelConversion_Click(object sender, RoutedEventArgs e)
    {
        if (_isConverting) _cts?.Cancel();
    }

    public void SetBatchCompletedUi(int done, int total)
    {
        OverallProgress.Value = total > 0 ? done * 100.0 / total : 0;
        TxtOverallPct.Text = $"{OverallProgress.Value:0}%";
        SetStatus($"Готово! Успешно: {done}/{total}.");
        UpdateEmptyState();
    }

    // =========================================================================
    //  Управление очередью и папками
    // =========================================================================

    private void RemoveSelected_Click(object sender, RoutedEventArgs e)
    {
        var job = SelectedJob;
        if (job == null || job.IsActive) return;
        int idx = Jobs.IndexOf(job);
        Jobs.Remove(job);
        UpdateEmptyState();
        if (Jobs.Count > 0)
            QueueList.SelectedIndex = Math.Clamp(idx, 0, Jobs.Count - 1);
        else
            RefreshSelectionPreview(null);
    }

    private void ClearQueue_Click(object sender, RoutedEventArgs e)
    {
        if (_isConverting) return;
        Jobs.Clear();
        UpdateEmptyState();
        RefreshSelectionPreview(null);
        OverallProgress.Value = 0;
        TxtOverallPct.Text = "0%";
        SetStatus("Список очищен.");
    }

    private void ResetStatuses_Click(object sender, RoutedEventArgs e)
    {
        foreach (var j in Jobs)
        {
            if (j.IsActive) continue;
            j.Status = JobStatus.Waiting;
            j.Progress = 0;
            j.StatusMessage = "Готов";
        }
    }

    private void OpenOutputFolder_Click(object sender, RoutedEventArgs e)
    {
        string? folder = null;
        if (SelectedJob?.OutputPath is string op && File.Exists(op))
            folder = Path.GetDirectoryName(op);
        else if (Jobs.FirstOrDefault(j => !string.IsNullOrEmpty(j.OutputPath))?.OutputPath is string anyOp)
            folder = Path.GetDirectoryName(anyOp);
        else if (_settings.OutputFolderMode == OutputFolderMode.Custom && Directory.Exists(_settings.CustomOutputFolder))
            folder = _settings.CustomOutputFolder;
        else if (SelectedJob != null)
            folder = Path.GetDirectoryName(_engine.ResolveOutputPath(SelectedJob, _settings));

        if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
        else
            SetStatus("Папка результата ещё не создана — сначала сконвертируйте файл.");
    }

    private void OpenSelectedResult_Click(object sender, RoutedEventArgs e)
    {
        var op = SelectedJob?.OutputPath;
        if (!string.IsNullOrEmpty(op) && File.Exists(op))
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{op}\"") { UseShellExecute = true });
    }

    private void BrowseOutputFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Выберите папку сохранения результатов" };
        if (dlg.ShowDialog(this) == true)
        {
            _settings.OutputFolderMode = OutputFolderMode.Custom;
            _settings.CustomOutputFolder = dlg.FolderName;
            _suppressUiEvents = true;
            CmbOutputMode.SelectedIndex = 2;
            TxtOutputPath.Text = dlg.FolderName;
            TxtOutputPath.IsEnabled = true;
            _suppressUiEvents = false;
        }
    }

    private void ValidateSelectedTgs_Click(object sender, RoutedEventArgs e)
    {
        var job = SelectedJob;
        string? target = null;
        if (job?.OutputPath?.EndsWith(".tgs", StringComparison.OrdinalIgnoreCase) == true && File.Exists(job.OutputPath))
            target = job.OutputPath;
        else if (job?.SourcePath.EndsWith(".tgs", StringComparison.OrdinalIgnoreCase) == true)
            target = job.SourcePath;

        if (target == null)
        {
            MessageBox.Show(this, "Выберите .TGS файл или файл, уже сконвертированный в .TGS.", "Проверка Telegram TGS", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var (ok, summary) = TgsConverterService.ValidateTgsFile(target);
        if (job != null) { job.TgsValid = ok; job.TgsValidationInfo = summary; UpdateTgsValidationUi(job); }
        SettingsTabs.SelectedIndex = 2;
        MessageBox.Show(this, summary, ok ? "Telegram TGS — OK!" : "Telegram TGS — Есть замечания", MessageBoxButton.OK,
            ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    // =========================================================================
    //  Синхронизация настроек
    // =========================================================================

    private void SyncUiFromSettings()
    {
        _suppressUiEvents = true;
        SldQuality.Value = _settings.Quality;
        TxtQualityVal.Text = $"{_settings.Quality}%";
        SldCrf.Value = _settings.Crf;
        TxtCrfVal.Text = _settings.Crf.ToString();
        CmbResize.SelectedIndex = (int)_settings.ResizeMode;
        CustomSizeRow.IsEnabled = _settings.ResizeMode == ConverterioDesktop.Models.ResizeMode.Custom;
        ChkKeepAlpha.IsChecked = _settings.KeepAlpha;
        ChkKeepAspect.IsChecked = _settings.KeepAspect;
        ChkStripAudio.IsChecked = _settings.StripAudio;
        ChkLoopGif.IsChecked = _settings.LoopGif;
        ChkFastStart.IsChecked = _settings.FastStartMp4;
        TxtTrimStart.Text = _settings.TrimStartSec.ToString("0.#", CultureInfo.InvariantCulture);
        TxtTrimEnd.Text = _settings.TrimEndSec.ToString("0.#", CultureInfo.InvariantCulture);
        SldTgsColors.Value = _settings.TgsMaxColors;
        TxtTgsColorsVal.Text = _settings.TgsMaxColors.ToString();
        SldTgsDetail.Value = _settings.TgsDetail;
        TxtTgsDetailVal.Text = _settings.TgsDetail.ToString();
        SldTgsGrid.Value = _settings.TgsWorkResolution;
        TxtTgsGridVal.Text = $"{_settings.TgsWorkResolution}px";
        CmbTgsFps.SelectedIndex = _settings.TgsFps >= 45 ? 1 : 0;
        CmbTgsFrameStep.SelectedIndex = Math.Clamp(_settings.TgsFrameStep - 1, 0, 3);
        ChkTgsAuto64.IsChecked = _settings.TgsAutoOptimize64Kb;
        _suppressUiEvents = false;
    }

    private void OutputMode_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents || TxtOutputPath == null) return;
        _settings.OutputFolderMode = CmbOutputMode.SelectedIndex switch
        {
            1 => OutputFolderMode.SameAsSource,
            2 => OutputFolderMode.Custom,
            _ => OutputFolderMode.Subfolder
        };
        _suppressUiEvents = true;
        TxtOutputPath.Text = _settings.OutputFolderMode switch
        {
            OutputFolderMode.Subfolder => _settings.OutputSubfolderName,
            OutputFolderMode.Custom => _settings.CustomOutputFolder,
            _ => "(рядом с исходным файлом)"
        };
        TxtOutputPath.IsEnabled = _settings.OutputFolderMode != OutputFolderMode.SameAsSource;
        _suppressUiEvents = false;
    }

    private void TxtOutputPath_Changed(object sender, TextChangedEventArgs e)
    {
        if (_suppressUiEvents) return;
        if (_settings.OutputFolderMode == OutputFolderMode.Subfolder)
            _settings.OutputSubfolderName = TxtOutputPath.Text.Trim();
        else if (_settings.OutputFolderMode == OutputFolderMode.Custom)
            _settings.CustomOutputFolder = TxtOutputPath.Text.Trim();
    }

    private void Overwrite_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents) return;
        _settings.OverwritePolicy = (OverwritePolicy)Math.Clamp(CmbOverwrite.SelectedIndex, 0, 2);
    }

    private void TxtSuffix_Changed(object sender, TextChangedEventArgs e)
    {
        if (!_suppressUiEvents) _settings.FilenameSuffix = TxtSuffix.Text;
    }

    private void ResizeMode_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents || CustomSizeRow == null) return;
        _settings.ResizeMode = (ConverterioDesktop.Models.ResizeMode)Math.Clamp(CmbResize.SelectedIndex, 0, 5);
        CustomSizeRow.IsEnabled = _settings.ResizeMode == ConverterioDesktop.Models.ResizeMode.Custom;
    }

    private void CustomDim_Changed(object sender, TextChangedEventArgs e)
    {
        if (_suppressUiEvents || TxtWidth == null || TxtHeight == null) return;
        if (int.TryParse(TxtWidth.Text, out var w)) _settings.CustomWidth = w;
        if (int.TryParse(TxtHeight.Text, out var h)) _settings.CustomHeight = h;
    }

    private void SldQuality_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressUiEvents || TxtQualityVal == null) return;
        _settings.Quality = (int)Math.Round(SldQuality.Value);
        TxtQualityVal.Text = $"{_settings.Quality}%";
    }

    private void JpgBg_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents || CmbJpgBg.SelectedItem is not ComboBoxItem item) return;
        _settings.JpgBackgroundHex = item.Tag?.ToString() ?? "#FFFFFF";
    }

    private void SldCrf_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressUiEvents || TxtCrfVal == null) return;
        _settings.Crf = (int)Math.Round(SldCrf.Value);
        TxtCrfVal.Text = _settings.Crf.ToString();
    }

    private void Fps_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents || CmbFps.SelectedItem is not ComboBoxItem item) return;
        if (int.TryParse(item.Tag?.ToString(), out var fps)) _settings.Fps = fps;
    }

    private void VideoBitrate_Changed(object sender, TextChangedEventArgs e)
    {
        if (_suppressUiEvents) return;
        if (int.TryParse(TxtVideoBitrate.Text, out var br)) _settings.VideoBitrateKbps = br;
    }

    private void AudioBitrate_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents || CmbAudioBitrate.SelectedItem is not ComboBoxItem item) return;
        if (int.TryParse(item.Tag?.ToString(), out var br)) _settings.AudioBitrateKbps = br;
    }

    private void Trim_Changed(object sender, TextChangedEventArgs e)
    {
        if (_suppressUiEvents || TxtTrimStart == null || TxtTrimEnd == null) return;
        if (double.TryParse(TxtTrimStart.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var ts)) _settings.TrimStartSec = ts;
        if (double.TryParse(TxtTrimEnd.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var te)) _settings.TrimEndSec = te;
    }

    private void SettingsCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressUiEvents) return;
        _settings.KeepAlpha = ChkKeepAlpha.IsChecked == true;
        _settings.KeepAspect = ChkKeepAspect.IsChecked == true;
        _settings.StripAudio = ChkStripAudio.IsChecked == true;
        _settings.LoopGif = ChkLoopGif.IsChecked == true;
        _settings.FastStartMp4 = ChkFastStart.IsChecked == true;
        _settings.TgsAutoOptimize64Kb = ChkTgsAuto64.IsChecked == true;
    }

    private void TgsSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressUiEvents || TxtTgsColorsVal == null) return;
        _settings.TgsMaxColors = (int)Math.Round(SldTgsColors.Value);
        _settings.TgsDetail = (int)Math.Round(SldTgsDetail.Value);
        _settings.TgsWorkResolution = (int)Math.Round(SldTgsGrid.Value);
        TxtTgsColorsVal.Text = _settings.TgsMaxColors.ToString();
        TxtTgsDetailVal.Text = _settings.TgsDetail.ToString();
        TxtTgsGridVal.Text = $"{_settings.TgsWorkResolution}px";
    }

    private void TgsCombo_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents) return;
        if (CmbTgsFps.SelectedItem is ComboBoxItem fpsItem && int.TryParse(fpsItem.Tag?.ToString(), out var fps))
            _settings.TgsFps = fps;
        if (CmbTgsFrameStep.SelectedItem is ComboBoxItem stepItem && int.TryParse(stepItem.Tag?.ToString(), out var step))
            _settings.TgsFrameStep = step;
    }

    private void CopyLog_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(TxtLog.Text)) Clipboard.SetText(TxtLog.Text);
    }

    private void ClearLog_Click(object sender, RoutedEventArgs e) => TxtLog.Clear();

    private void About_Click(object sender, RoutedEventArgs e)
    {
        var about = new AboutWindow(_ffmpeg.FfmpegPath) { Owner = this };
        about.ShowDialog();
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.O && Keyboard.Modifiers == ModifierKeys.Control)
        {
            AddFiles_Click(sender, e); e.Handled = true;
        }
        else if (e.Key == Key.Return && Keyboard.Modifiers == ModifierKeys.Control)
        {
            ConvertAll_Click(sender, e); e.Handled = true;
        }
        else if (e.Key == Key.Escape && _isConverting)
        {
            CancelConversion_Click(sender, e); e.Handled = true;
        }
        else if (e.Key == Key.Delete && Keyboard.FocusedElement is not TextBox)
        {
            RemoveSelected_Click(sender, e); e.Handled = true;
        }
    }

    private void SetStatus(string text) => TxtStatusBar.Text = text;

    private static Color ParseColor(string hex)
    {
        try { return (Color)ColorConverter.ConvertFromString(hex); }
        catch { return Color.FromRgb(46, 111, 184); }
    }
}

public sealed class HexToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string hex)
        {
            try { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); }
            catch { }
        }
        return new SolidColorBrush(Color.FromRgb(100, 140, 180));
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}

public sealed class StatusToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is JobStatus status)
        {
            return status switch
            {
                JobStatus.Done => new SolidColorBrush(Color.FromRgb(28, 128, 45)),
                JobStatus.Error => new SolidColorBrush(Color.FromRgb(190, 32, 36)),
                JobStatus.Converting => new SolidColorBrush(Color.FromRgb(25, 102, 190)),
                JobStatus.Cancelled => new SolidColorBrush(Color.FromRgb(120, 120, 120)),
                _ => new SolidColorBrush(Color.FromRgb(70, 70, 70))
            };
        }
        return Brushes.Black;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}
