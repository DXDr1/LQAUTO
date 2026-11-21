using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using Avalonia.Threading;
using LQAUTO.Core;
using LQAUTO.Modules.CauCa;
using LQAUTO.FiveMServices;

namespace LQAUTO.Modules.MayTinh;

public partial class MayTinhView : UserControl
{
    private const int TypedWordRetryDelayMs = 500;

    private readonly MayTinhOcrService _ocrService = new();
    private readonly object _stateLock = new();

    private MayTinhSettings _settings;
    private bool _isModuleOn;
    private bool _inputClickedThisRound;
    private string _lastTypedWord = string.Empty;
    private DateTime _lastUiOcrUtc = DateTime.MinValue;
    private bool _cachedGameRunning;
    private bool _cachedFailedOrDone;
    private DateTime _lastWordOcrUtc = DateTime.MinValue;
    private Rectangle? _lastTypedWordBox;
    private DateTime _lastTypedAtUtc = DateTime.MinValue;
    private string _lastStatusText = string.Empty;
    private DateTime _lastStatusUpdateUtc = DateTime.MinValue;
    private CancellationTokenSource? _runCts;
    private Task? _runTask;
    private volatile bool _testOcrBusy;
    private MayTinhHighlightOverlayWindow? _highlightOverlay;
    private bool _isLoadingUi;

    public MayTinhView()
    {
        InitializeComponent();

        _settings = MayTinhSettings.Load();
        OverlayHubService.OverlaysEnabledChanged += OnOverlayHubChanged;

        LoadSettingsToUi();
        BindAutoSaveEvents();
    }

    public void SetModuleStatus(bool isOn)
    {
        if (isOn)
        {
            StartWorker();
            return;
        }

        StopWorker();
    }

    public bool StartModule()
    {
        return StartWorker();
    }

    public void StopAndDispose()
    {
        StopWorker();
        _ocrService.Dispose();
    }

    public void ShutdownOverlay()
    {
        CloseHighlightOverlay();
    }

    private bool StartWorker()
    {
        if (_isModuleOn)
        {
            return true;
        }

        SaveSettings();

        if (_settings.UiRegion == null)
        {
            StatusText.Text = "TẮT | Chưa chọn vùng UI";
            return false;
        }

        if (_settings.WordRegion == null)
        {
            StatusText.Text = "TẮT | Chưa chọn vùng chữ rơi";
            return false;
        }

        if (_settings.InputRegion == null)
        {
            StatusText.Text = "TẮT | Chưa chọn vùng ô nhập";
            return false;
        }

        _isModuleOn = true;
        _inputClickedThisRound = false;
        _lastTypedWord = string.Empty;
        _lastUiOcrUtc = DateTime.MinValue;
        _cachedGameRunning = false;
        MinigameActivityState.SetActive("MAYTINH", false);
        _cachedFailedOrDone = false;
        _lastWordOcrUtc = DateTime.MinValue;
        _lastTypedWordBox = null;
        _lastTypedAtUtc = DateTime.MinValue;
        _lastStatusText = string.Empty;
        _lastStatusUpdateUtc = DateTime.MinValue;

        EnsureHighlightOverlay();
        PrepareHighlightOverlay();

        _runCts = new CancellationTokenSource();
        _runTask = Task.Run(() => RunLoopAsync(_runCts.Token));
        _ = Task.Run(() => _ocrService.WarmUp());

        StatusText.Text = "BẬT | Đang chạy";
        return true;
    }

    private void StopWorker()
    {
        if (!_isModuleOn && _runCts == null)
        {
            StatusText.Text = "TẮT | Chờ";
            CloseHighlightOverlay();
            return;
        }

        _isModuleOn = false;

        try
        {
            _runCts?.Cancel();
        }
        catch
        {
        }

        _runCts?.Dispose();
        _runCts = null;
        _runTask = null;
        _inputClickedThisRound = false;
        _lastTypedWord = string.Empty;
        _lastUiOcrUtc = DateTime.MinValue;
        _cachedGameRunning = false;
        _cachedFailedOrDone = false;
        _lastWordOcrUtc = DateTime.MinValue;
        _lastTypedWordBox = null;
        _lastTypedAtUtc = DateTime.MinValue;
        _lastStatusText = string.Empty;
        _lastStatusUpdateUtc = DateTime.MinValue;
        MinigameActivityState.SetActive("MAYTINH", false);

        CloseHighlightOverlay();
        StatusText.Text = "TẮT | Chờ";
    }

    private async Task RunLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                MayTinhSettings settingsSnapshot;

                lock (_stateLock)
                {
                    settingsSnapshot = _settings;
                }

                ScreenRegion? uiRegion = settingsSnapshot.UiRegion;
                ScreenRegion? wordRegion = settingsSnapshot.WordRegion;
                ScreenRegion? inputRegion = settingsSnapshot.InputRegion;

                if (uiRegion == null || wordRegion == null || inputRegion == null)
                {
                    await ClearHighlightAsync();
                    await UpdateStatusAsync("BẬT | Chưa chọn đủ 3 vùng");
                    await DelayBySettingsAsync(settingsSnapshot, token);
                    continue;
                }

                int scale = ParseInt(settingsSnapshot.OcrScale, 1, 1, 5);
                float minConfidence = ParseInt(settingsSnapshot.MinConfidence, 20, 0, 100);

                DateTime nowUtc = DateTime.UtcNow;
                int uiOcrIntervalMs = _cachedGameRunning ? 1800 : 700;

                if ((nowUtc - _lastUiOcrUtc).TotalMilliseconds >= uiOcrIntervalMs)
                {
                    using Bitmap uiCapture = ScreenCaptureService.CaptureRegion(uiRegion);
                    string uiText = _ocrService.ReadScreenText(uiCapture, scale).ToUpperInvariant();

                    _cachedFailedOrDone =
                        uiText.Contains("THAT BAI") ||
                        uiText.Contains("THẤT BẠI") ||
                        uiText.Contains("SUCCESS") ||
                        uiText.Contains("THANH CONG") ||
                        uiText.Contains("THÀNH CÔNG");

                    _cachedGameRunning =
                        uiText.Contains("WOUND") ||
                        uiText.Contains("DEBRIDEMENT");

                    _lastUiOcrUtc = nowUtc;
                }

                bool isFailedOrDone = _cachedFailedOrDone;
                bool isGameRunning = _cachedGameRunning;
                MinigameActivityState.SetActive("MAYTINH", isGameRunning, 2200);

                if (!isGameRunning)
                {
                    _inputClickedThisRound = false;
                    _lastTypedWord = string.Empty;
                    await ClearHighlightAsync();

                    if (isFailedOrDone)
                    {
                        await UpdateStatusAsync("BẬT | Lượt đã kết thúc");
                    }
                    else
                    {
                        await UpdateStatusAsync("BẬT | Chờ Wound Debridement");
                    }

                    await DelayBySettingsAsync(settingsSnapshot, token);
                    continue;
                }

                if (!_inputClickedThisRound)
                {
                    await Task.Delay(RandomRange(settingsSnapshot.ClickDelayMin, settingsSnapshot.ClickDelayMax, 40, 90), token);

                    ScreenRegion resolvedInputRegion = ScreenCaptureService.ResolveRegion(inputRegion);
                    int inputX = resolvedInputRegion.X + resolvedInputRegion.Width / 2 + Random.Shared.Next(-6, 7);
                    int inputY = resolvedInputRegion.Y + resolvedInputRegion.Height / 2 + Random.Shared.Next(-4, 5);

                    await MayTinhInputService.ClickAsync(inputX, inputY, token);
                    _inputClickedThisRound = true;
                    await UpdateStatusAsync("BẬT | Đã click ô nhập");
                }

                int wordOcrIntervalMs = Math.Max(50, ParseInt(settingsSnapshot.ScanInterval, 70, 40, 2000));
                int waitBeforeWordOcr = wordOcrIntervalMs - (int)(DateTime.UtcNow - _lastWordOcrUtc).TotalMilliseconds;

                if (waitBeforeWordOcr > 0)
                {
                    await Task.Delay(waitBeforeWordOcr, token);
                }

                using Bitmap wordCapture = ScreenCaptureService.CaptureRegion(wordRegion);
                Rectangle? bottomBox = _ocrService.FindBottomTextBox(wordCapture);

                if (bottomBox == null)
                {
                    _lastWordOcrUtc = DateTime.UtcNow;
                    await ClearHighlightAsync();
                    await UpdateStatusAsync("BẬT | Đang quét vùng chữ rơi");
                    continue;
                }

                if (_lastTypedWordBox.HasValue &&
                    (DateTime.UtcNow - _lastTypedAtUtc).TotalMilliseconds < TypedWordRetryDelayMs &&
                    IsSameMovingBox(bottomBox.Value, _lastTypedWordBox.Value))
                {
                    _lastWordOcrUtc = DateTime.UtcNow;
                    await UpdateStatusAsync($"BẬT | Chờ từ vừa nhập biến mất: {_lastTypedWord}");
                    await Task.Delay(20, token);
                    continue;
                }

                MayTinhWordDetection? target = _ocrService.DetectBottomWord(wordCapture, scale, minConfidence, bottomBox);
                _lastWordOcrUtc = DateTime.UtcNow;

                if (target != null && !IsLikelyFallingWord(target))
                {
                    target = null;
                }

                if (target != null && !string.IsNullOrWhiteSpace(_lastTypedWord) && !IsSameWord(target.Text, _lastTypedWord))
                {
                    _lastTypedWord = string.Empty;
                    _lastTypedWordBox = null;
                }

                if (target == null)
                {
                    await ClearHighlightAsync();

                    if (target == null)
                    {
                        await UpdateStatusAsync("BẬT | Đang quét vùng chữ rơi");
                    }
                    else
                    {
                        _lastTypedWordBox = new Rectangle(target.X, target.Y, target.Width, target.Height);
                        _lastTypedAtUtc = DateTime.UtcNow;
                        await UpdateStatusAsync($"BẬT | Chờ từ vừa nhập biến mất: {_lastTypedWord}");
                    }

                    continue;
                }

                if (IsSameWord(target.Text, _lastTypedWord))
                {
                    _lastTypedWordBox = new Rectangle(target.X, target.Y, target.Width, target.Height);

                    if ((DateTime.UtcNow - _lastTypedAtUtc).TotalMilliseconds < TypedWordRetryDelayMs)
                    {
                        await ClearHighlightAsync();
                        await UpdateStatusAsync($"BAT | Cho tu vua nhap bien mat: {_lastTypedWord}");
                        await Task.Delay(20, token);
                        continue;
                    }

                    await RetryTypedWordAsync(inputRegion, _lastTypedWord, settingsSnapshot, token);
                    continue;
                }

                await ShowHighlightAsync(wordRegion, target, settingsSnapshot);
                await UpdateLastWordAsync(target);
                await UpdateStatusAsync($"BẬT | Nhận diện: {target.Text} ({target.Confidence:0}%)");

                await Task.Delay(Random.Shared.Next(5, 21), token);

                string typedWord = target.Text;
                await FocusAndClearInputAsync(inputRegion, token);
                await Task.Delay(Random.Shared.Next(20, 46), token);
                await MayTinhInputService.TypeTextAsync(
                    typedWord,
                    ParseInt(settingsSnapshot.TypeDelayMin, 2, 0, 200),
                    ParseInt(settingsSnapshot.TypeDelayMax, 8, 0, 300),
                    token);

                _lastTypedWord = typedWord;
                _lastTypedWordBox = new Rectangle(target.X, target.Y, target.Width, target.Height);
                _lastTypedAtUtc = DateTime.UtcNow;

                await ClearHighlightAsync();
                await Task.Delay(30, token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                await ClearHighlightAsync();
                await UpdateStatusAsync($"BẬT | Lỗi: {ex.Message}");

                try
                {
                    await Task.Delay(200, token);
                }
                catch
                {
                    break;
                }
            }
        }
    }

    private async Task RetryTypedWordAsync(
        ScreenRegion inputRegion,
        string typedWord,
        MayTinhSettings settings,
        CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(typedWord))
        {
            return;
        }

        await ClearHighlightAsync();
        await UpdateStatusAsync($"BAT | Go lai: {typedWord}");

        await FocusAndClearInputAsync(inputRegion, token);
        await Task.Delay(Random.Shared.Next(20, 46), token);
        await MayTinhInputService.TypeTextAsync(
            typedWord,
            ParseInt(settings.TypeDelayMin, 2, 0, 200),
            ParseInt(settings.TypeDelayMax, 8, 0, 300),
            token);

        _lastTypedWord = typedWord;
        _lastTypedWordBox = null;
        _lastTypedAtUtc = DateTime.UtcNow;
    }

    private static async Task FocusAndClearInputAsync(ScreenRegion inputRegion, CancellationToken token)
    {
        ScreenRegion resolvedInputRegion = ScreenCaptureService.ResolveRegion(inputRegion);
        int inputX = resolvedInputRegion.X + resolvedInputRegion.Width / 2 + Random.Shared.Next(-6, 7);
        int inputY = resolvedInputRegion.Y + resolvedInputRegion.Height / 2 + Random.Shared.Next(-4, 5);

        await MayTinhInputService.ClickAsync(inputX, inputY, token);
        await Task.Delay(Random.Shared.Next(20, 46), token);
        await MayTinhInputService.SelectAllAndClearTextAsync(token);
    }


    private async Task WaitForTypedWordToDisappearAsync(
        ScreenRegion wordRegion,
        string typedWord,
        int scale,
        float minConfidence,
        CancellationToken token)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(1);

        while (DateTime.UtcNow < deadline)
        {
            token.ThrowIfCancellationRequested();

            await Task.Delay(50, token);

            using Bitmap wordCapture = ScreenCaptureService.CaptureRegion(wordRegion);
            List<MayTinhWordDetection> words = _ocrService.DetectWords(wordCapture, scale, minConfidence)
                .Where(IsLikelyFallingWord)
                .ToList();

            if (!ContainsWord(words, typedWord))
            {
                _lastTypedWord = string.Empty;
                return;
            }
        }
    }

    private static bool IsSameMovingBox(Rectangle current, Rectangle previous)
    {
        int currentCenterX = current.Left + current.Width / 2;
        int previousCenterX = previous.Left + previous.Width / 2;

        bool closeX = Math.Abs(currentCenterX - previousCenterX) <= Math.Max(24, previous.Width / 2);
        bool closeWidth = Math.Abs(current.Width - previous.Width) <= Math.Max(22, previous.Width / 2);
        bool belowOrNear = current.Top >= previous.Top - 18 && current.Top <= previous.Top + 70;

        return closeX && closeWidth && belowOrNear;
    }

    private static bool ContainsWord(IEnumerable<MayTinhWordDetection> words, string text)
    {
        return words.Any(word => IsSameWord(word.Text, text));
    }

    private static bool IsSameWord(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
        {
            return false;
        }

        return string.Equals(
            left.Trim(),
            right.Trim(),
            StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsLikelyFallingWord(MayTinhWordDetection word)
    {
        if (word.Text.Length < 2 || word.Text.Length > 24)
        {
            return false;
        }

        return word.Text.All(char.IsLetter);
    }


    private void OnOverlayHubChanged(bool enabled)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (enabled && OverlayHubService.MayTinhHighlightOverlayEnabled)
                PrepareHighlightOverlay();
            else
                CloseHighlightOverlay();
        });
    }

    private void EnsureHighlightOverlay()
    {
        if (!OverlayHubService.OverlaysEnabled || !OverlayHubService.MayTinhHighlightOverlayEnabled)
        {
            CloseHighlightOverlay();
            return;
        }

        if (_highlightOverlay == null)
        {
            _highlightOverlay = new MayTinhHighlightOverlayWindow();
        }

        _highlightOverlay.UpdateSettings(OverlayHubService.HideFromCapture);
    }

    private void PrepareHighlightOverlay()
    {
        if (!OverlayHubService.OverlaysEnabled || !OverlayHubService.MayTinhHighlightOverlayEnabled || _settings.WordRegion == null)
        {
            return;
        }

        EnsureHighlightOverlay();
        _highlightOverlay?.ShowEmpty(_settings.WordRegion);
    }

    private void CloseHighlightOverlay()
    {
        try
        {
            _highlightOverlay?.Close();
        }
        catch
        {
        }

        _highlightOverlay = null;
    }

    private async Task ShowHighlightAsync(ScreenRegion region, MayTinhWordDetection word, MayTinhSettings settings)
    {
        await ShowHighlightsAsync(region, new[] { word }, settings);
    }

    private async Task ShowHighlightsAsync(ScreenRegion region, IEnumerable<MayTinhWordDetection> words, MayTinhSettings settings)
    {
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (!OverlayHubService.OverlaysEnabled || !OverlayHubService.MayTinhHighlightOverlayEnabled)
            {
                CloseHighlightOverlay();
                return;
            }

            EnsureHighlightOverlay();
            _highlightOverlay?.ShowWords(region, words);
        });
    }

    private async Task ClearHighlightAsync()
    {
        await Dispatcher.UIThread.InvokeAsync(() => _highlightOverlay?.ClearHighlight());
    }

    private async Task UpdateStatusAsync(string text)
    {
        DateTime nowUtc = DateTime.UtcNow;

        if (text == _lastStatusText && (nowUtc - _lastStatusUpdateUtc).TotalMilliseconds < 300)
        {
            return;
        }

        _lastStatusText = text;
        _lastStatusUpdateUtc = nowUtc;
        await Dispatcher.UIThread.InvokeAsync(() => StatusText.Text = text);
    }

    private async Task UpdateLastWordAsync(MayTinhWordDetection word)
    {
        await Dispatcher.UIThread.InvokeAsync(() => LastWordText.Text = $"Từ cuối: {word.Text} | X={word.X}, Y={word.Y}, W={word.Width}, H={word.Height}");
    }

    private static async Task DelayBySettingsAsync(MayTinhSettings settings, CancellationToken token)
    {
        await Task.Delay(ParseInt(settings.ScanInterval, 70, 40, 2000), token);
    }

    private async void SelectUiRegion_Click(object? sender, RoutedEventArgs e)
    {
        await SelectRegionAsync(
            "UI",
            region => _settings.UiRegion = region,
            () => UiRegionText.Text = FormatRegionText("Vùng UI", _settings.UiRegion));
    }

    private async void SelectWordRegion_Click(object? sender, RoutedEventArgs e)
    {
        await SelectRegionAsync(
            "chữ rơi",
            region => _settings.WordRegion = region,
            () => WordRegionText.Text = FormatRegionText("Vùng chữ rơi", _settings.WordRegion));
    }

    private async void SelectInputRegion_Click(object? sender, RoutedEventArgs e)
    {
        await SelectRegionAsync(
            "ô nhập",
            region => _settings.InputRegion = region,
            () => InputRegionText.Text = FormatRegionText("Vùng ô nhập", _settings.InputRegion));
    }

    private async Task SelectRegionAsync(string label, Action<ScreenRegion> assignRegion, Action updateText)
    {
        SaveSettings();

        Window? mainWindow = GetMainWindow();

        if (mainWindow == null)
        {
            StatusText.Text = "Không tìm thấy cửa sổ chính";
            return;
        }

        RegionSelectorWindow? selectorWindow = null;

        try
        {
            StatusText.Text = $"Đang chọn vùng {label}...";

            selectorWindow = new RegionSelectorWindow();

            Task<ScreenRegion?> selectTask = selectorWindow.SelectRegionAsync();

            mainWindow.Hide();

            ScreenRegion? selectedRegion = await selectTask;

            mainWindow.Show();
            mainWindow.Activate();

            if (selectedRegion == null)
            {
                StatusText.Text = _isModuleOn
                    ? $"BẬT | Đã huỷ chọn vùng {label}"
                    : $"TẮT | Đã huỷ chọn vùng {label}";

                return;
            }

            assignRegion(selectedRegion);

            SaveSettings();
            updateText();

            StatusText.Text = _isModuleOn
                ? $"BẬT | Đã chọn và lưu vùng {label}"
                : $"TẮT | Đã chọn và lưu vùng {label}";
        }
        catch (Exception ex)
        {
            mainWindow.Show();
            mainWindow.Activate();

            StatusText.Text = $"Lỗi chọn vùng {label}: {ex.Message}";

            try
            {
                selectorWindow?.Close();
            }
            catch
            {
            }
        }
    }

    private void PreviewUiRegion_Click(object? sender, RoutedEventArgs e)
    {
        PreviewRegion(_settings.UiRegion, "vùng UI");
    }

    private void PreviewWordRegion_Click(object? sender, RoutedEventArgs e)
    {
        PreviewRegion(_settings.WordRegion, "vùng chữ rơi");
    }

    private void PreviewInputRegion_Click(object? sender, RoutedEventArgs e)
    {
        PreviewRegion(_settings.InputRegion, "vùng ô nhập");
    }

    private void PreviewRegion(ScreenRegion? region, string label)
    {
        SaveSettings();

        if (region == null)
        {
            StatusText.Text = $"Vui lòng chọn {label} trước";
            return;
        }

        RegionPreviewWindow preview = new RegionPreviewWindow(region);

        preview.Show();

        StatusText.Text = _isModuleOn
            ? $"BẬT | Đang hiển thị {label}"
            : $"TẮT | Đang hiển thị {label}";
    }

    private async void TestWordOcr_Click(object? sender, RoutedEventArgs e)
    {
        SaveSettings();

        if (_testOcrBusy)
        {
            StatusText.Text = "TẮT | Test OCR đang chạy, không chạy chồng";
            return;
        }

        if (_settings.WordRegion == null)
        {
            StatusText.Text = "TẮT | Chưa chọn vùng chữ rơi để test";
            return;
        }

        _testOcrBusy = true;

        try
        {
            StatusText.Text = "TẮT | Đang test OCR nhanh...";
            LastWordText.Text = "Từ cuối: Đang xử lý...";

            int scale = ParseInt(_settings.OcrScale, 1, 1, 5);
            float minConfidence = ParseInt(_settings.MinConfidence, 20, 0, 100);
            ScreenRegion wordRegion = _settings.WordRegion;
            Stopwatch stopwatch = Stopwatch.StartNew();

            MayTinhWordDetection? bottomWord = await Task.Run(() =>
            {
                using Bitmap wordCapture = ScreenCaptureService.CaptureRegion(wordRegion);
                return _ocrService.DetectBottomWord(wordCapture, scale, minConfidence);
            });

            stopwatch.Stop();

            if (bottomWord == null || !IsLikelyFallingWord(bottomWord))
            {
                await ClearHighlightAsync();
                LastWordText.Text = "Từ cuối: Không thấy chữ";
                StatusText.Text = $"TẮT | Test OCR nhanh: không thấy chữ ({stopwatch.ElapsedMilliseconds}ms)";
                return;
            }

            await ShowHighlightAsync(wordRegion, bottomWord, _settings);
            await UpdateLastWordAsync(bottomWord);

            StatusText.Text = $"TẮT | Test OCR nhanh: {bottomWord.Text} ({bottomWord.Confidence:0}%) | {stopwatch.ElapsedMilliseconds}ms";

            _ = Task.Run(async () =>
            {
                await Task.Delay(2000);
                await Dispatcher.UIThread.InvokeAsync(async () => await ClearHighlightAsync());
            });
        }
        catch (Exception ex)
        {
            await ClearHighlightAsync();
            StatusText.Text = $"TẮT | Lỗi test OCR: {ex.Message}";
        }
        finally
        {
            _testOcrBusy = false;
        }
    }

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        SaveSettings();

        StatusText.Text = _isModuleOn
            ? "BẬT | Đã lưu cấu hình"
            : "TẮT | Đã lưu cấu hình";
    }

    private void LoadSettingsToUi()
    {
        _isLoadingUi = true;

        try
        {
        UiRegionText.Text = FormatRegionText("Vùng UI", _settings.UiRegion);
        WordRegionText.Text = FormatRegionText("Vùng chữ rơi", _settings.WordRegion);
        InputRegionText.Text = FormatRegionText("Vùng ô nhập", _settings.InputRegion);

        ScanIntervalBox.Text = _settings.ScanInterval;
        OcrScaleBox.Text = _settings.OcrScale;
        MinConfidenceBox.Text = _settings.MinConfidence;
        ClickDelayMinBox.Text = _settings.ClickDelayMin;
        ClickDelayMaxBox.Text = _settings.ClickDelayMax;
        TypeDelayMinBox.Text = _settings.TypeDelayMin;
        TypeDelayMaxBox.Text = _settings.TypeDelayMax;
        }
        finally
        {
            _isLoadingUi = false;
        }

        OcrPathText.Text = "OCR sẵn sàng: PaddleOCR local";

        StatusText.Text = "TẮT | Chờ";
    }

    private void BindAutoSaveEvents()
    {
        TextBox[] boxes =
        [
            ScanIntervalBox,
            OcrScaleBox,
            MinConfidenceBox,
            ClickDelayMinBox,
            ClickDelayMaxBox,
            TypeDelayMinBox,
            TypeDelayMaxBox
        ];

        foreach (TextBox box in boxes)
        {
            box.PropertyChanged += AutoSaveTextBoxChanged;
        }
    }

    private void AutoSaveTextBoxChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (_isLoadingUi || e.Property.Name != nameof(TextBox.Text))
        {
            return;
        }

        SaveSettings();
    }

    private void SaveSettings()
    {
        _settings.ScanInterval = ScanIntervalBox.Text ?? "70";
        _settings.OcrScale = OcrScaleBox.Text ?? "4";
        _settings.MinConfidence = MinConfidenceBox.Text ?? "20";
        _settings.ClickDelayMin = ClickDelayMinBox.Text ?? "40";
        _settings.ClickDelayMax = ClickDelayMaxBox.Text ?? "90";
        _settings.TypeDelayMin = TypeDelayMinBox.Text ?? "2";
        _settings.TypeDelayMax = TypeDelayMaxBox.Text ?? "8";

        if (FiveMTargetService.IsFiveMAvailable())
        {
            if (_settings.UiRegion != null)
                _settings.UiRegion = FiveMTargetService.NormalizeRelativeRegion(_settings.UiRegion);
            if (_settings.WordRegion != null)
                _settings.WordRegion = FiveMTargetService.NormalizeRelativeRegion(_settings.WordRegion);
            if (_settings.InputRegion != null)
                _settings.InputRegion = FiveMTargetService.NormalizeRelativeRegion(_settings.InputRegion);
        }

        _settings.Save();

        if (_highlightOverlay != null)
        {
            _highlightOverlay.UpdateSettings(OverlayHubService.HideFromCapture);
        }

        OcrPathText.Text = "OCR sẵn sàng: PaddleOCR local";
    }

    private static string FormatRegionText(string label, ScreenRegion? region)
    {
        return region == null
            ? $"{label}: Chưa chọn"
            : $"{label}: {region}";
    }

    private static int ParseInt(string? value, int fallback, int min, int max)
    {
        if (!int.TryParse(value, out int parsed))
        {
            parsed = fallback;
        }

        return Math.Clamp(parsed, min, max);
    }

    private static int RandomRange(string? minText, string? maxText, int fallbackMin, int fallbackMax)
    {
        int min = ParseInt(minText, fallbackMin, 0, 5000);
        int max = ParseInt(maxText, fallbackMax, min, 5000);

        return min == max ? min : Random.Shared.Next(min, max + 1);
    }

    private static Window? GetMainWindow()
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            return desktop.MainWindow;
        }

        return null;
    }
}
