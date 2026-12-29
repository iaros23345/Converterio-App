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
    private readonly LocalizationService _loc = LocalizationService.Instance;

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

        // Пресеты в меню и правой панели
        PresetList.ItemsSource = PresetCatalog.All;
        foreach (var preset in PresetCatalog.All)
        {
            var mi = new MenuItem { Header = preset.Title, Tag = preset.Id };
            mi.Click += PresetMenuItem_Click;
            MenuPresets.Items.Add(mi);
        }

        // Языки (6 языков: RU, EN, ES, FR, HI, PT)
        CmbLanguage.ItemsSource = LocalizationService.Languages;
        foreach (var lang in LocalizationService.Languages)
        {
            var lmi = new MenuItem { Header = $"{lang.ShortCode} — {lang.NativeName}", Tag = lang.Code, IsCheckable = true };
            lmi.Click += LanguageMenuItem_Click;
            MenuLanguage.Items.Add(lmi);
        }
        SelectLanguageInControls(_loc.CurrentCode);

        _loc.LanguageChanged += OnLanguageChanged;

        // Категории и форматы
        CmbFormatCategory.SelectedIndex = 0;
        RefreshFormatList(MediaCategory.Unknown, selectFormatId: "png");
        UpdateEmptyState();
        ApplyLocalization();
        _suppressUiEvents = false;
    }

    protected override void OnClosed(EventArgs e)
    {
        _loc.LanguageChanged -= OnLanguageChanged;
        base.OnClosed(e);
    }

    // =========================================================================
    //  Мультиязычность (RU / EN / ES / FR / HI / PT)
    // =========================================================================

    private void OnLanguageChanged()
    {
        _suppressUiEvents = true;
        SelectLanguageInControls(_loc.CurrentCode);
        ApplyLocalization();
        _suppressUiEvents = false;
    }

    private void SelectLanguageInControls(string code)
    {
        var idx = 0;
        for (int i = 0; i < LocalizationService.Languages.Count; i++)
            if (LocalizationService.Languages[i].Code == code) { idx = i; break; }
        CmbLanguage.SelectedIndex = idx;

        foreach (var item in MenuLanguage.Items)
        {
            if (item is MenuItem mi)
                mi.IsChecked = string.Equals(mi.Tag?.ToString(), code, StringComparison.OrdinalIgnoreCase);
        }
    }

    private void Language_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents || CmbLanguage.SelectedItem is not LanguageOption opt) return;
        _loc.SetLanguage(opt.Code);
    }

    private void LanguageMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.Tag is string code)
            _loc.SetLanguage(code);
    }

    private void ApplyLocalization()
    {
        Title = $"{AppInfo.Name} v{AppInfo.Version}";

        // Меню
        MenuFile.Header = _loc["menu_file"];
        MiAddFiles.Header = _loc["menu_add_files"];
        MiAddFolder.Header = _loc["menu_add_folder"];
        MiOpenOut.Header = _loc["menu_open_out"];
        MiChooseOut.Header = _loc["menu_choose_out"];
        MiExit.Header = _loc["menu_exit"];

        MenuEdit.Header = _loc["menu_edit"];
        MiApplyAll.Header = _loc["menu_apply_all"];
        MiResetStatus.Header = _loc["menu_reset_status"];
        MiRemove.Header = _loc["menu_remove"];
        MiClear.Header = _loc["menu_clear"];

        MenuConvert.Header = _loc["menu_convert"];
        MiConvertAll.Header = _loc["menu_convert_all"];
        MiConvertOne.Header = _loc["menu_convert_one"];
        MiStop.Header = _loc["menu_stop"];
        MiCheckTgs.Header = _loc["menu_check_tgs"];

        MenuPresets.Header = _loc["menu_presets"];
        MenuTools.Header = _loc["menu_tools"];
        MiOpenCli.Header = _loc["menu_open_cli"];
        MenuLanguage.Header = _loc["menu_language"];
        MenuHelp.Header = _loc["menu_help"];
        MiAbout.Header = _loc["menu_about"];

        // Тулбар
        TxtBtnAddFiles.Text = _loc["btn_add_files"];
        BtnFolder.Content = _loc["btn_folder"];
        BtnRemove.Content = _loc["btn_remove"];
        BtnClear.Content = _loc["btn_clear"];
        LblToolbarFormat.Text = _loc["lbl_format"];
        BtnApplyAll.Content = _loc["btn_apply_all"];
        BtnApplyAll.ToolTip = _loc["tip_apply_all"];

        if (_ffmpeg.IsAvailable)
        {
            FfmpegDot.Fill = new SolidColorBrush(Color.FromRgb(54, 161, 68));
            TxtFfmpegBadge.Text = _loc["ffmpeg_ready"];
        }
        else
        {
            FfmpegDot.Fill = new SolidColorBrush(Color.FromRgb(209, 52, 56));
            TxtFfmpegBadge.Text = _loc["ffmpeg_missing"];
        }

        // Категории
        CiCatAll.Content = _loc["cat_all"];
        CiCatImg.Content = _loc["cat_image"];
        CiCatVid.Content = _loc["cat_video"];
        CiCatStk.Content = _loc["cat_sticker"];
        CiCatAud.Content = _loc["cat_audio"];

        // Колонки
        ColFile.Header = _loc["col_file"];
        ColConversion.Header = _loc["col_conversion"];
        ColParams.Header = _loc["col_params"];
        ColSize.Header = _loc["col_size"];
        ColStatus.Header = _loc["col_status"];

        // Пустой экран
        TxtEmptyTitle.Text = _loc["empty_title"];
        TxtEmptySub.Text = _loc["empty_sub"];
        BtnPickFiles.Content = _loc["btn_pick_files"];
        TxtDropOverlay.Text = _loc["drop_overlay"];

        // Предпросмотр и пресеты
        TxtHdrPreview.Text = _loc["hdr_preview"];
        ChkPreviewAlpha.Content = _loc["chk_alpha"];
        BtnConvertOne.Content = _loc["btn_convert_one"];
        BtnOpenResultFile.Content = _loc["btn_show_file"];
        TxtHdrPresets.Text = _loc["hdr_presets"];

        // Вкладки
        TabGeneral.Header = _loc["tab_general"];
        TabVideoAudio.Header = _loc["tab_video_audio"];
        TabTgs.Header = _loc["tab_tgs"];
        TabLog.Header = _loc["tab_log"];

        // Основные
        LblSaveTo.Text = _loc["lbl_save_to"];
        CiOutSub.Content = _loc["out_subfolder"];
        CiOutSame.Content = _loc["out_same"];
        CiOutCustom.Content = _loc["out_custom"];
        LblFolderName.Text = _loc["lbl_folder_name"];
        BtnBrowse.Content = _loc["btn_browse"];
        LblConflict.Text = _loc["lbl_conflict"];
        CiOvRename.Content = _loc["ov_rename"];
        CiOvOverwrite.Content = _loc["ov_overwrite"];
        CiOvSkip.Content = _loc["ov_skip"];
        LblSuffix.Text = _loc["lbl_suffix"];
        LblResize.Text = _loc["lbl_resize"];
        CiRzOrig.Content = _loc["rz_orig"];
        CiRz512.Content = _loc["rz_512"];
        CiRz1080.Content = _loc["rz_1080"];
        CiRz720.Content = _loc["rz_720"];
        CiRz480.Content = _loc["rz_480"];
        CiRzCustom.Content = _loc["rz_custom"];
        LblWH.Text = _loc["lbl_wh"];
        ChkKeepAspect.Content = _loc["chk_aspect"];
        LblQuality.Text = _loc["lbl_quality"];
        ChkKeepAlpha.Content = _loc["chk_keep_alpha"];

        // Видео и аудио
        LblCrf.Text = _loc["lbl_crf"];
        LblFps.Text = _loc["lbl_fps"];
        CiFpsSrc.Content = _loc["fps_source"];
        LblVBitrate.Text = _loc["lbl_vbitrate"];
        LblABitrate.Text = _loc["lbl_abitrate"];
        ChkStripAudio.Content = _loc["chk_strip_audio"];
        ChkLoopGif.Content = _loc["chk_loop_gif"];
        ChkFastStart.Content = _loc["chk_faststart"];
        LblTrimStart.Text = _loc["lbl_trim_start"];
        LblTrimEnd.Text = _loc["lbl_trim_end"];
        LblJpgBg.Text = _loc["lbl_jpg_bg"];
        CiBgWhite.Content = _loc["bg_white"];
        CiBgBlack.Content = _loc["bg_black"];
        CiBgGray.Content = _loc["bg_gray"];

        // TGS
        LblTgsColors.Text = _loc["lbl_tgs_colors"];
        LblTgsDetail.Text = _loc["lbl_tgs_detail"];
        LblTgsGrid.Text = _loc["lbl_tgs_grid"];
        LblTgsFps.Text = _loc["lbl_tgs_fps"];
        CiTgs30.Content = _loc["tgs_fps_30"];
        CiTgs60.Content = _loc["tgs_fps_60"];
        LblTgsStep.Text = _loc["lbl_tgs_step"];
        CiStep1.Content = _loc["tgs_step_1"];
        CiStep2.Content = _loc["tgs_step_2"];
        CiStep3.Content = _loc["tgs_step_3"];
        CiStep4.Content = _loc["tgs_step_4"];
        ChkTgsAuto64.Content = _loc["chk_tgs_auto64"];
        LblTgsLimit.Text = _loc["lbl_tgs_limit"];

        // Лог и нижняя панель
        BtnCopyLog.Content = _loc["btn_copy"];
        BtnClearLog.Content = _loc["btn_clear"];
        BtnOpenFolder.Content = _loc["btn_open_folder"];
        BtnStop.Content = _loc["btn_stop"];
        BtnConvertAll.Content = _loc["btn_convert"];

        RefreshSelectionPreview(SelectedJob);
        if (!_isConverting && Jobs.Count == 0)
            SetStatus(_loc["status_ready"]);
    }

    // =========================================================================
    //  Запуск CLI-терминала
    // =========================================================================

    private void OpenCli_Click(object sender, RoutedEventArgs e)
    {
        var baseDir = AppContext.BaseDirectory;
        string[] candidates =
        [
            Path.Combine(baseDir, "ConverterioCLI.exe"),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "ConverterioCLI", "bin", "Release", "net10.0-windows", "ConverterioCLI.exe")),
        ];
        var cliExe = candidates.FirstOrDefault(File.Exists);
        if (cliExe == null)
        {
            MessageBox.Show(this, _loc["cli_missing"], AppInfo.CliName, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var args = $"/k \"\"{cliExe}\" --lang {_loc.CurrentCode} help\"";
        Process.Start(new ProcessStartInfo("cmd.exe", args)
        {
            WorkingDirectory = Path.GetDirectoryName(cliExe)!,
            UseShellExecute = true
        });
    }

    // =========================================================================
    //  Добавление файлов и Drag & Drop
    // =========================================================================

    private void AddFiles_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = _loc["dlg_open_files"],
            Filter = FormatCatalog.FileDialogFilter,
            Multiselect = true
        };
        if (dlg.ShowDialog(this) == true)
            _ = AddPathsAsync(dlg.FileNames);
    }

    private void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = _loc["dlg_open_folder"] };
        if (dlg.ShowDialog(this) == true && Directory.Exists(dlg.FolderName))
        {
            var files = Directory.EnumerateFiles(dlg.FolderName, "*.*", SearchOption.TopDirectoryOnly)
                .Where(FormatCatalog.IsSupportedInput)
                .ToArray();
            if (files.Length == 0)
            {
                MessageBox.Show(this, _loc["no_supported_files"], AppInfo.Name, MessageBoxButton.OK, MessageBoxImage.Information);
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
        SetStatus(_loc.Format("status_added_probing", added.Count));

        foreach (var job in added)
        {
            await _ffmpeg.ProbeAsync(job);
            if (QueueList.SelectedItem == job)
                RefreshSelectionPreview(job);
        }
        SetStatus(_loc.Format("status_ready_count", Jobs.Count));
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
            TxtNoPreview.Text = _loc["no_file_selected"];
            TxtNoPreview.Visibility = Visibility.Visible;
            PreviewPairBadge.Visibility = Visibility.Collapsed;
            TxtPreviewName.Text = "—";
            TxtPreviewInfo.Text = _loc["select_file_hint"];
            BtnConvertOne.IsEnabled = false;
            BtnOpenResultFile.Visibility = Visibility.Collapsed;
            UpdateTgsValidationUi(null);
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
            TxtNoPreview.Text = _loc["audio_file_label"];
            TxtNoPreview.Visibility = Visibility.Visible;
        }
        else
        {
            PreviewImage.Source = null;
            TxtNoPreview.Text = _loc["no_preview_label"];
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
            TxtTgsValidation.Text = _loc["tgs_hint_default"];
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
            if (job.Status == JobStatus.Done) { job.Status = JobStatus.Waiting; job.Progress = 0; job.StatusMessage = _loc["job_waiting"]; }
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
            if (j.Status == JobStatus.Done) { j.Status = JobStatus.Waiting; j.Progress = 0; j.StatusMessage = _loc["job_waiting"]; }
        }
        if (SelectedJob != null) RefreshSelectionPreview(SelectedJob);
        SetStatus(_loc.Format("status_applied_all", FormatCatalog.GetById(formatId).ShortLabel, Jobs.Count));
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
        SetStatus(_loc.Format("status_preset_applied", preset.Title));
    }

    // =========================================================================
    //  Конвертация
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
            var summary = _loc.Format("status_done_summary", done) + (errors > 0 ? _loc.Format("status_errors_suffix", errors) : ".");
            SetStatus(summary);
        }
        catch (OperationCanceledException)
        {
            SetStatus(_loc["status_stopped"]);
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
        SetStatus(_loc.Format("status_done_summary", $"{done}/{total}"));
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
        SetStatus(_loc["status_cleared"]);
    }

    private void ResetStatuses_Click(object sender, RoutedEventArgs e)
    {
        foreach (var j in Jobs)
        {
            if (j.IsActive) continue;
            j.Status = JobStatus.Waiting;
            j.Progress = 0;
            j.StatusMessage = _loc["job_waiting"];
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
            SetStatus(_loc["status_no_out_dir"]);
    }

    private void OpenSelectedResult_Click(object sender, RoutedEventArgs e)
    {
        var op = SelectedJob?.OutputPath;
        if (!string.IsNullOrEmpty(op) && File.Exists(op))
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{op}\"") { UseShellExecute = true });
    }

    private void BrowseOutputFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = _loc["dlg_save_folder"] };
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
            MessageBox.Show(this, _loc["tgs_select_hint"], "Telegram TGS", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var (ok, summary) = TgsConverterService.ValidateTgsFile(target);
        if (job != null) { job.TgsValid = ok; job.TgsValidationInfo = summary; UpdateTgsValidationUi(job); }
        SettingsTabs.SelectedIndex = 2;
        MessageBox.Show(this, summary, ok ? "Telegram TGS — OK!" : "Telegram TGS", MessageBoxButton.OK,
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
            _ => _loc["same_dir_placeholder"]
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
