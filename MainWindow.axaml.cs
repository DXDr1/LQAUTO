using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Input;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.Interactivity;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using LQAUTO.Core;
using LQAUTO.Core.Licensing;
using LQAUTO.FiveMServices;
using LQAUTO.Modules.Overlays;
using LQAUTO.Modules.RuaDa;
using DrawingIcon = System.Drawing.Icon;
using DrawingSystemIcons = System.Drawing.SystemIcons;
using FormsContextMenuStrip = System.Windows.Forms.ContextMenuStrip;
using FormsMouseEventArgs = System.Windows.Forms.MouseEventArgs;
using FormsMouseButtons = System.Windows.Forms.MouseButtons;
using FormsNotifyIcon = System.Windows.Forms.NotifyIcon;
using FormsToolStripMenuItem = System.Windows.Forms.ToolStripMenuItem;

namespace LQAUTO;

public partial class MainWindow : Window
{
    private const string HomeTag = "__HOME_CAPTURE__";

    private readonly List<IToolModule> _modules;
    private readonly Dictionary<IToolModule, Border> _moduleToggles = new();
    private readonly Dictionary<IToolModule, TextBlock> _moduleStateTexts = new();
    private readonly Dictionary<IToolModule, Border> _moduleStateDots = new();
    private readonly Dictionary<IToolModule, ListBoxItem> _moduleItems = new();
    private readonly Dictionary<IToolModule, string> _moduleAccentColors = new();
    private readonly Dictionary<Border, string> _toggleAccentColors = new();
    private readonly Dictionary<Border, DispatcherTimer> _toggleAnimationTimers = new();
    private CaptureTargetView? _captureTargetView;
    private readonly DispatcherTimer _fiveMMatchStatusTimer = new();
    private readonly DispatcherTimer _moduleStateRefreshTimer = new();
    private readonly Dictionary<IToolModule, RuaDaHotkeyService> _moduleHotkeyServices = new();
    private readonly Dictionary<IToolModule, TextBlock> _moduleHotkeyTexts = new();
    private readonly Dictionary<IToolModule, CheckBox> _moduleHotkeyChecks = new();
    private readonly Dictionary<IToolModule, Button> _moduleHotkeyRecordButtons = new();
    private readonly ModuleHotkeySettings _moduleHotkeySettings = ModuleHotkeySettings.Load();
    private readonly AppControlSettings _appControlSettings = AppControlSettings.Load();
    private IToolModule? _recordingHotkeyModule;
    private RuaDaHotkeyService? _overlayHotkeyService;
    private AppControlOverlayWindow? _appControlOverlayWindow;
    private FormsNotifyIcon? _trayIcon;
    private FormsContextMenuStrip? _trayMenu;
    private bool _lastFiveMAvailable;
    private bool _isSyncingToggle;

    public MainWindow()
    {
        InitializeComponent();
        ApplyLoggedInUsername();
        UiButtonClickSoundPlayer.SetAppVolume(_appControlSettings.AppVolume);
        ApplyAppVersionText();
        AddHandler(Button.ClickEvent, GlobalButton_Click, RoutingStrategies.Bubble);

        _modules = ModuleRegistry.GetModules();

        BuildModuleList();
        SetupFiveMMatchStatus();
        SetupModuleStateRefresh();
        SetupModuleHotkeys();
        RegisterOverlayHotkey();
        UpdateModuleStatusVisualState();
        ApplyLocalization();

        Opened += MainWindow_Opened;
        if (ModuleList.ItemCount > 0)
            ModuleList.SelectedIndex = 0;

        Closing += MainWindow_Closing;
    }

    private void ApplyLoggedInUsername()
    {
        AccountSession? session = new AccountSessionStore().Load();
        AccountUsernameTextBlock.Text = string.IsNullOrWhiteSpace(session?.Username)
            ? "USER"
            : session.Username.Trim().ToUpperInvariant();
    }


    private void ApplyAppVersionText()
    {
        string version = GetDisplayVersion();
        AppVersionTextBlock.Text = $"BẢN {version}";
    }

    private void ApplyLocalization()
    {
        UiLocalizationService.Apply(this);
        ApplyAppVersionText();
        UpdateFiveMMatchStatus();
        RefreshModuleStateVisuals();
    }

    private static string T(string value)
    {
        return UiLocalizationService.Translate(value);
    }

    private static string GetDisplayVersion()
    {
        try
        {
            string? infoVersion = Assembly
                .GetExecutingAssembly()
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                ?.InformationalVersion;

            infoVersion = CleanVersion(infoVersion);
            if (!string.IsNullOrWhiteSpace(infoVersion))
                return infoVersion;

            if (!string.IsNullOrWhiteSpace(Environment.ProcessPath))
            {
                string? productVersion = FileVersionInfo
                    .GetVersionInfo(Environment.ProcessPath)
                    .ProductVersion;

                productVersion = CleanVersion(productVersion);
                if (!string.IsNullOrWhiteSpace(productVersion))
                    return productVersion;
            }

            Version? assemblyVersion = Assembly.GetExecutingAssembly().GetName().Version;
            if (assemblyVersion is not null)
                return assemblyVersion.ToString(3);
        }
        catch
        {
        }

        return "Unknown";
    }

    private static string? CleanVersion(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
            return null;

        string cleaned = version.Trim();

        int plusIndex = cleaned.IndexOf('+');
        if (plusIndex >= 0)
            cleaned = cleaned[..plusIndex];

        return cleaned.Trim();
    }


    private void GlobalButton_Click(object? sender, RoutedEventArgs e)
    {
        if (e.Source is ToggleButton toggle)
        {
            if (!_isSyncingToggle)
                UiButtonClickSoundPlayer.PlaySwitch(toggle.IsChecked == true);

            return;
        }

        if (e.Source is Button)
            UiButtonClickSoundPlayer.Play();
    }


    private void SetupModuleHotkeys()
    {
        _moduleHotkeySettings.EnsureDefaults();
        _moduleHotkeySettings.Save();

        foreach (IToolModule module in _modules)
            RegisterModuleHotkey(module);
    }

    private void RegisterOverlayHotkey()
    {
        _overlayHotkeyService?.Dispose();
        _overlayHotkeyService = null;

        _appControlSettings.Normalize();

        try
        {
            RuaDaHotkeyService service = new();
            service.Pressed += ToggleAppControlOverlay;
            if (service.Register(_appControlSettings.OverlayHotkeyModifiers, _appControlSettings.OverlayHotkeyVirtualKey))
                _overlayHotkeyService = service;
            else
                service.Dispose();
        }
        catch
        {
        }
    }

    private void ToggleAppControlOverlay()
    {
        if (_appControlOverlayWindow is { IsVisible: true })
        {
            _appControlOverlayWindow.Close();
            _appControlOverlayWindow = null;
            return;
        }

        _appControlOverlayWindow = new AppControlOverlayWindow(_modules, _appControlSettings, ToggleModuleForOverlay);
        _appControlOverlayWindow.Closed += (_, _) => _appControlOverlayWindow = null;
        _appControlOverlayWindow.Show();
    }

    private void RegisterModuleHotkey(IToolModule module)
    {
        if (_moduleHotkeyServices.TryGetValue(module, out RuaDaHotkeyService? oldService))
        {
            oldService.Dispose();
            _moduleHotkeyServices.Remove(module);
        }

        ModuleHotkeyEntry entry = _moduleHotkeySettings.Get(module.Name);
        if (!entry.Enabled || entry.VirtualKey <= 0)
            return;

        if (IsHotkeyComboAlreadyUsed(module, entry))
            return;

        try
        {
            RuaDaHotkeyService service = new();
            service.Pressed += () => ToggleModuleFromHotkey(module);
            bool ok = service.Register(entry.Modifiers, entry.VirtualKey);
            if (ok)
                _moduleHotkeyServices[module] = service;
            else
                service.Dispose();
        }
        catch
        {
        }
    }


    private bool IsHotkeyComboAlreadyUsed(IToolModule currentModule, ModuleHotkeyEntry currentEntry)
    {
        foreach (IToolModule module in _modules)
        {
            if (ReferenceEquals(module, currentModule))
                break;

            ModuleHotkeyEntry entry = _moduleHotkeySettings.Get(module.Name);
            if (!entry.Enabled)
                continue;

            if (entry.VirtualKey == currentEntry.VirtualKey && entry.Modifiers == currentEntry.Modifiers)
                return true;
        }

        return false;
    }

    private void StopAllModuleHotkeys()
    {
        foreach (RuaDaHotkeyService service in _moduleHotkeyServices.Values)
            service.Dispose();

        _moduleHotkeyServices.Clear();
    }

    private void ToggleModuleFromHotkey(IToolModule module)
    {
        if (_recordingHotkeyModule != null)
            return;

        if (_moduleToggles.TryGetValue(module, out Border? toggle))
        {
            HandleModuleToggle(module, toggle);
            return;
        }

        bool wasRunning = module.IsRunning;

        if (module.IsRunning)
        {
            module.Stop();
            if (module is IOverlayShutdown overlayShutdown)
                overlayShutdown.ShutdownOverlay();
        }
        else
        {
            if (module is not IStandaloneModule && !FiveMTargetService.IsFiveMAvailable())
            {
                FiveMMatchStatusText.Text = T("UNMATCH");
                FiveMMatchStatusText.Foreground = GetBrush("AppMutedTextBrush");
                FiveMMatchStatusText.Opacity = 0.72;
                return;
            }

            module.Start();
        }

        PlayModuleSwitchSound(wasRunning, module.IsRunning);
    }

    private Control CreateModuleContent(IToolModule module)
    {
        Control view = module.CreateView();

        DetachFromOldParent(view);

        Border hotkeyCard = CreateModuleHotkeyCard(module);

        Grid wrapper = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*"),
            RowSpacing = 12
        };

        Grid.SetRow(hotkeyCard, 0);
        Grid.SetRow(view, 1);
        wrapper.Children.Add(hotkeyCard);
        wrapper.Children.Add(view);
        UiLocalizationService.Apply(wrapper);
        return wrapper;
    }

    private static void DetachFromOldParent(Control view)
    {
        switch (view.Parent)
        {
            case Panel panel:
                panel.Children.Remove(view);
                break;
            case Decorator decorator when ReferenceEquals(decorator.Child, view):
                decorator.Child = null;
                break;
            case ContentControl contentControl when ReferenceEquals(contentControl.Content, view):
                contentControl.Content = null;
                break;
        }
    }

    private Border CreateModuleHotkeyCard(IToolModule module)
    {
        ModuleHotkeyEntry entry = _moduleHotkeySettings.Get(module.Name);
        string accent = "#D6C52F";

        TextBlock title = new TextBlock
        {
            Text = T("PHÍM TẮT / GÁN PHÍM"),
            Foreground = new SolidColorBrush(Color.Parse(accent)),
            FontSize = 12,
            FontWeight = FontWeight.Bold,
            LetterSpacing = 2.4,
            VerticalAlignment = VerticalAlignment.Center
        };

        TextBlock hotkeyText = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(entry.Display) ? T("CHƯA GÁN") : entry.Display,
            Foreground = GetBrush("AppTextBrush"),
            FontSize = 16,
            FontWeight = FontWeight.SemiBold,
            LetterSpacing = 2.0,
            VerticalAlignment = VerticalAlignment.Center
        };

        Button recordButton = new Button
        {
            Content = T("GHI PHÍM"),
            MinWidth = 104,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        CheckBox enableCheck = new CheckBox
        {
            Content = T("BẬT PHÍM TẮT"),
            IsChecked = entry.Enabled,
            Foreground = GetBrush("AppMutedTextBrush"),
            VerticalAlignment = VerticalAlignment.Center
        };

        _moduleHotkeyTexts[module] = hotkeyText;
        _moduleHotkeyChecks[module] = enableCheck;
        _moduleHotkeyRecordButtons[module] = recordButton;

        recordButton.Click += (_, _) =>
        {
            _recordingHotkeyModule = module;
            hotkeyText.Text = T("NHẤN PHÍM...");
            recordButton.Content = T("ĐANG CHỜ");
            Focus();
        };

        enableCheck.IsCheckedChanged += (_, _) =>
        {
            ModuleHotkeyEntry current = _moduleHotkeySettings.Get(module.Name);
            current.Enabled = enableCheck.IsChecked == true;
            _moduleHotkeySettings.Set(module.Name, current);
            RegisterModuleHotkey(module);
            hotkeyText.Opacity = current.Enabled ? 1.0 : 0.45;
        };

        Grid grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"),
            ColumnSpacing = 14,
            MinHeight = 46
        };

        Grid.SetColumn(title, 0);
        Grid.SetColumn(hotkeyText, 1);
        Grid.SetColumn(enableCheck, 2);
        Grid.SetColumn(recordButton, 3);
        grid.Children.Add(title);
        grid.Children.Add(hotkeyText);
        grid.Children.Add(enableCheck);
        grid.Children.Add(recordButton);

        return new Border
        {
            Background = GetBrush("AppPanelBrush"),
            BorderBrush = new SolidColorBrush(Color.Parse(accent)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(1),
            Padding = new Thickness(14, 10),
            Child = grid
        };
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (_recordingHotkeyModule == null)
            return;

        Key key = e.Key;
        if (key is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
            return;

        var parsed = RuaDaHotkeyService.FromAvaloniaKey(key, e.KeyModifiers);
        if (parsed.VirtualKey <= 0)
        {
            if (_moduleHotkeyTexts.TryGetValue(_recordingHotkeyModule, out TextBlock? failedText))
                failedText.Text = T("PHÍM KHÔNG HỖ TRỢ");
            if (_moduleHotkeyRecordButtons.TryGetValue(_recordingHotkeyModule, out Button? failedButton))
                failedButton.Content = T("GHI PHÍM");
            _recordingHotkeyModule = null;
            e.Handled = true;
            return;
        }

        ModuleHotkeyEntry entry = _moduleHotkeySettings.Get(_recordingHotkeyModule.Name);
        entry.Display = parsed.Display;
        entry.Modifiers = parsed.Modifiers;
        entry.VirtualKey = parsed.VirtualKey;
        entry.Enabled = true;
        _moduleHotkeySettings.Set(_recordingHotkeyModule.Name, entry);

        if (_moduleHotkeyTexts.TryGetValue(_recordingHotkeyModule, out TextBlock? hotkeyText))
            hotkeyText.Text = entry.Display;

        if (_moduleHotkeyChecks.TryGetValue(_recordingHotkeyModule, out CheckBox? checkBox))
            checkBox.IsChecked = true;

        if (_moduleHotkeyRecordButtons.TryGetValue(_recordingHotkeyModule, out Button? doneButton))
            doneButton.Content = T("GHI PHÍM");

        RegisterModuleHotkey(_recordingHotkeyModule);
        _recordingHotkeyModule = null;
        e.Handled = true;
    }

    private void SetupModuleStateRefresh()
    {
        _moduleStateRefreshTimer.Interval = TimeSpan.FromMilliseconds(1500);
        _moduleStateRefreshTimer.Tick += (_, _) =>
        {
            StopRunningModulesIfFiveMUnavailable();

            foreach (IToolModule module in _modules)
                SyncModuleToggle(module);

            UpdateModuleStatusVisualState();
        };
        _moduleStateRefreshTimer.Start();
    }


    private void SetupFiveMMatchStatus()
    {
        _fiveMMatchStatusTimer.Interval = TimeSpan.FromMilliseconds(2000);
        _fiveMMatchStatusTimer.Tick += (_, _) => UpdateFiveMMatchStatus();
        UpdateFiveMMatchStatus();
        _fiveMMatchStatusTimer.Start();
    }

    private void UpdateFiveMMatchStatus()
    {
        try
        {
            FiveMWindowInfo? window = FiveMTargetService.ResolveWindow();
            bool isMatched = window != null && window.IsValid && FiveMWindowTracker.IsFiveM(window);

            FiveMMatchStatusText.Text = T(isMatched ? "MATCH" : "UNMATCH");
            FiveMMatchStatusText.Foreground = isMatched
                ? GetBrush("AppAccentCyanBrush")
                : GetBrush("AppMutedTextBrush");
            FiveMMatchStatusText.Opacity = isMatched ? 1.0 : 0.72;
            AutoHideIfFiveMJustOpened(isMatched);
        }
        catch
        {
            FiveMMatchStatusText.Text = T("UNMATCH");
            FiveMMatchStatusText.Foreground = GetBrush("AppMutedTextBrush");
            FiveMMatchStatusText.Opacity = 0.72;
            _lastFiveMAvailable = false;
        }
    }

    private void AutoHideIfFiveMJustOpened(bool isFiveMAvailable)
    {
        if (_appControlSettings.AutoHideWhenFiveMOpens && isFiveMAvailable && !_lastFiveMAvailable)
            HideAppWindow();

        if (_appControlSettings.AutoHideWhenFiveMOpens && !isFiveMAvailable && _lastFiveMAvailable)
            ShowAppWindow();

        _lastFiveMAvailable = isFiveMAvailable;
    }

    private void BuildModuleList()
    {
        ModuleList.Items.Clear();
        _moduleToggles.Clear();
        _moduleStateTexts.Clear();
        _moduleStateDots.Clear();
        _moduleItems.Clear();
        _moduleAccentColors.Clear();
        foreach (DispatcherTimer timer in _toggleAnimationTimers.Values)
            timer.Stop();

        _toggleAccentColors.Clear();
        _toggleAnimationTimers.Clear();

        ModuleList.Items.Add(CreateHomeItem());

        int index = 1;
        foreach (IToolModule module in _modules)
        {
            (_, string color) = GetModuleVisual(module.Name);
            _moduleAccentColors[module] = color;
            Border toggle = CreateFancyModuleToggle(module, color);

            TextBlock indexText = new TextBlock
            {
                Text = index.ToString("00", CultureInfo.InvariantCulture),
                Foreground = GetBrush("AppPrimaryBrush"),
                FontSize = 25,
                FontWeight = FontWeight.SemiBold,
                LetterSpacing = 1.8,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Opacity = 1.0
            };

            TextBlock nameText = new TextBlock
            {
                Text = GetModuleSidebarName(module.Name),
                Foreground = GetBrush("AppTextBrush"),
                FontFamily = new FontFamily("Segoe UI, Bahnschrift, Cascadia Mono, Consolas"),
                FontSize = 14,
                FontWeight = FontWeight.SemiBold,
                LetterSpacing = 1.4,
                VerticalAlignment = VerticalAlignment.Bottom
            };

            TextBlock stateText = new TextBlock
            {
                Text = T("ĐANG TẮT"),
                Foreground = GetBrush("AppMutedTextBrush"),
                FontSize = 9,
                FontWeight = FontWeight.SemiBold,
                LetterSpacing = 1.5,
                VerticalAlignment = VerticalAlignment.Top
            };

            Border signalDot = new Border
            {
                Width = 6,
                Height = 6,
                Background = GetBrush("AppMutedTextBrush"),
                Opacity = 0.55,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 7, 0)
            };

            StackPanel stateLine = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 0,
                Children = { signalDot, stateText }
            };

            Grid textGrid = new Grid
            {
                RowDefinitions = new RowDefinitions("*,*"),
                RowSpacing = 2,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(nameText, 0);
            Grid.SetRow(stateLine, 1);
            textGrid.Children.Add(nameText);
            textGrid.Children.Add(stateLine);

            Grid row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("42,*,Auto"),
                MinHeight = 54,
                ColumnSpacing = 10,
                Margin = new Thickness(0)
            };

            Grid.SetColumn(indexText, 0);
            Grid.SetColumn(textGrid, 1);
            Grid.SetColumn(toggle, 2);

            row.Children.Add(indexText);
            row.Children.Add(textGrid);
            row.Children.Add(toggle);

            ListBoxItem item = new ListBoxItem
            {
                Tag = module,
                Content = row,
                Padding = new Thickness(12, 8),
                CornerRadius = new CornerRadius(3)
            };

            _moduleToggles[module] = toggle;
            _moduleStateTexts[module] = stateText;
            _moduleStateDots[module] = signalDot;
            _moduleItems[module] = item;
            UpdateModuleStateVisual(module);

            ModuleList.Items.Add(item);
            index++;
        }
    }

    private static ListBoxItem CreateHomeItem()
    {
        TextBlock indexText = new TextBlock
        {
            Text = "00",
            Foreground = GetBrush("AppPrimaryBrush"),
            FontSize = 25,
            FontWeight = FontWeight.SemiBold,
            LetterSpacing = 1.8,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Opacity = 1.0
        };

        TextBlock nameText = new TextBlock
        {
            Text = T("SYSTEM CORE"),
            Foreground = GetBrush("AppTextBrush"),
            FontSize = 14,
            FontWeight = FontWeight.SemiBold,
            LetterSpacing = 1.4,
            VerticalAlignment = VerticalAlignment.Center
        };

        Grid row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("42,*"),
            MinHeight = 54,
            ColumnSpacing = 10
        };

        Grid.SetColumn(indexText, 0);
        Grid.SetColumn(nameText, 1);
        row.Children.Add(indexText);
        row.Children.Add(nameText);

        return new ListBoxItem
        {
            Tag = HomeTag,
            Content = row,
            Padding = new Thickness(12, 8),
            CornerRadius = new CornerRadius(3)
        };
    }

    private static (string Icon, string Color) GetModuleVisual(string moduleName)
    {
        string name = moduleName.Trim().ToUpperInvariant();

        if (name.Contains("OVERLAY"))
            return ("O", "#D6C52F");
        if (name.Contains("CÂU") || name.Contains("CAU"))
            return ("F", "#3B82F6");
        if (name.Contains("MÁY") || name.Contains("MAY"))
            return ("M", "#A855F7");
        if (name.Contains("CẢNH") || name.Contains("CANH"))
            return ("!", "#EF4444");
        if (name.Contains("TÂM") || name.Contains("TAM"))
            return ("+", "#22C55E");
        if (name.Contains("RỬA") || name.Contains("RUA"))
            return ("E", "#F97316");
        if (name.Contains("RÃ") || name.Contains("RA "))
            return ("X", "#FF2E88");

        return ("•", "#D6C52F");
    }

    private static string GetModuleSidebarName(string moduleName)
    {
        string name = ToHudText(moduleName);

        if (name.Contains("OVERLAY"))
            return "OVERLAY";
        if (name.Contains("CAU CA"))
            return "C\u00c2U C\u00c1";
        if (name.Contains("MAY TINH"))
            return "M\u00c1Y T\u00cdNH";
        if (name.Contains("CANH BAO"))
            return "C\u1ea2NH B\u00c1O";
        if (name.Contains("TAM AO"))
            return "T\u00c2M \u1ea2O";
        if (name.Contains("RUA DA"))
            return "R\u1eecA \u0110\u00c1";
        if (name.Contains("RA XE"))
            return "R\u00c3 XE";

        return moduleName.ToUpperInvariant();
    }





    private static string ToHudText(string value)
    {
        string normalized = value.Normalize(NormalizationForm.FormD);
        StringBuilder builder = new();

        foreach (char c in normalized)
        {
            UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category != UnicodeCategory.NonSpacingMark)
                builder.Append(c);
        }

        return builder.ToString()
            .Normalize(NormalizationForm.FormC)
            .Replace('Đ', 'D')
            .Replace('đ', 'd')
            .ToUpperInvariant();
    }

    private static void ApplyTextBrush(Control? control, IBrush brush)
    {
        switch (control)
        {
            case null:
                return;
            case TextBlock textBlock:
                textBlock.Foreground = brush;
                return;
            case ContentControl contentControl when contentControl.Content is Control child:
                ApplyTextBrush(child, brush);
                return;
            case Panel panel:
                foreach (Control child in panel.Children)
                    ApplyTextBrush(child, brush);
                return;
            case Decorator decorator:
                ApplyTextBrush(decorator.Child, brush);
                return;
        }
    }

    private static IBrush GetBrush(string key)
    {
        if (Application.Current?.Resources.TryGetResource(key, null, out object? value) == true && value is IBrush brush)
            return brush;

        return Brushes.White;
    }



    private void RefreshModuleStateVisuals()
    {
        foreach (IToolModule module in _modules)
            UpdateModuleStateVisual(module);

        UpdateModuleStatusVisualState();
    }

    private void UpdateModuleStatusVisualState()
    {
        bool[] states = new bool[_modules.Count];
        int count = Math.Min(states.Length, _modules.Count);

        for (int i = 0; i < count; i++)
            states[i] = _modules[i].IsRunning;

        ModuleStatusVisualState.Update(states);
    }

    private void UpdateModuleStateVisual(IToolModule module)
    {
        bool isOnline = module.IsRunning;
        string accent = _moduleAccentColors.TryGetValue(module, out string? savedAccent)
            ? savedAccent
            : "#57D6D6";

        IBrush onlineBrush = new SolidColorBrush(Color.Parse(accent));
        IBrush offlineBrush = GetBrush("AppMutedTextBrush");

        if (_moduleStateTexts.TryGetValue(module, out TextBlock? stateText))
        {
            stateText.Text = T(isOnline ? "ĐANG BẬT" : "ĐANG TẮT");
            stateText.Foreground = isOnline ? onlineBrush : offlineBrush;
            stateText.Opacity = isOnline ? 1.0 : 0.78;
        }

        if (_moduleStateDots.TryGetValue(module, out Border? dot))
        {
            dot.Background = isOnline ? onlineBrush : offlineBrush;
            dot.Opacity = isOnline ? 1.0 : 0.42;
        }

        if (_moduleItems.TryGetValue(module, out ListBoxItem? item))
        {
            item.Opacity = isOnline ? 1.0 : 0.88;
        }
    }

    private void TitleDragArea_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            if (e.ClickCount == 2)
            {
                ToggleWindowState();
                return;
            }

            BeginMoveDrag(e);
        }
    }

    private void MinimizeButton_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void HideAppButton_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        HideAppWindow();
    }

    private void HideAppWindow()
    {
        EnsureTrayIcon();
        if (_trayIcon is not null)
            _trayIcon.Visible = true;

        ShowInTaskbar = false;
        Hide();
    }

    private void ShowAppWindow()
    {
        ShowInTaskbar = true;
        Show();

        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;

        Activate();

        if (_trayIcon is not null)
            _trayIcon.Visible = false;
    }

    private void EnsureTrayIcon()
    {
        if (_trayIcon is not null)
            return;

        FormsToolStripMenuItem openItem = new("Open");
        openItem.Click += (_, _) => Dispatcher.UIThread.Post(ShowAppWindow);

        FormsToolStripMenuItem exitItem = new("Exit");
        exitItem.Click += (_, _) => Dispatcher.UIThread.Post(Close);

        _trayMenu = new FormsContextMenuStrip();
        _trayMenu.Items.Add(openItem);
        _trayMenu.Items.Add(exitItem);

        _trayIcon = new FormsNotifyIcon
        {
            Icon = DrawingIcon.ExtractAssociatedIcon(Environment.ProcessPath ?? string.Empty) ?? DrawingSystemIcons.Application,
            Text = "LQAUTO",
            ContextMenuStrip = _trayMenu,
            Visible = false
        };
        _trayIcon.MouseDoubleClick += TrayIcon_MouseDoubleClick;
    }

    private void TrayIcon_MouseDoubleClick(object? sender, FormsMouseEventArgs e)
    {
        if (e.Button == FormsMouseButtons.Left)
            Dispatcher.UIThread.Post(ShowAppWindow);
    }

    private async void SettingsButton_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        AppControlSettingsWindow settingsWindow = new(_appControlSettings);
        await settingsWindow.ShowDialog(this);

        if (!settingsWindow.SettingsChanged)
            return;

        RegisterOverlayHotkey();
        UiButtonClickSoundPlayer.SetAppVolume(_appControlSettings.AppVolume);
        _appControlOverlayWindow?.ApplySettings(_appControlSettings);
    }

    private void MaximizeButton_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        ToggleWindowState();
    }

    private void CloseButton_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        Close();
    }

    private void ToggleWindowState()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        _fiveMMatchStatusTimer.Stop();
        _moduleStateRefreshTimer.Stop();
        _captureTargetView?.StopPreview();
        StopAllModuleHotkeys();
        _overlayHotkeyService?.Dispose();
        _appControlOverlayWindow?.Close();
        DisposeTrayIcon();
        StopAllModules();
        OverlayClockDockService.Shutdown();
        FiveMAppCaptureService.Stop();
    }

    private void DisposeTrayIcon()
    {
        if (_trayIcon is not null)
        {
            _trayIcon.MouseDoubleClick -= TrayIcon_MouseDoubleClick;
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }

        _trayMenu?.Dispose();
        _trayMenu = null;
    }

    private void StopAllModules()
    {
        foreach (IToolModule module in _modules)
        {
            try
            {
                module.Stop();

                if (module is IOverlayShutdown overlayShutdown)
                    overlayShutdown.ShutdownOverlay();

                if (_moduleToggles.TryGetValue(module, out Border? toggle))
                    SetToggleState(toggle, false);

            }
            catch
            {
            }
        }
    }

    private void StopRunningModulesIfFiveMUnavailable()
    {
        if (FiveMTargetService.IsFiveMAvailable())
            return;

        bool stoppedAny = false;
        foreach (IToolModule module in _modules)
        {
            if (module is IStandaloneModule)
                continue;

            if (!module.IsRunning)
                continue;

            stoppedAny = true;
            module.Stop();

            if (module is IOverlayShutdown overlayShutdown)
                overlayShutdown.ShutdownOverlay();

            if (_moduleToggles.TryGetValue(module, out Border? toggle))
                SetToggleState(toggle, false);
        }

        if (stoppedAny)
        {
            FiveMMatchStatusText.Text = T("UNMATCH");
            FiveMMatchStatusText.Foreground = GetBrush("AppMutedTextBrush");
            FiveMMatchStatusText.Opacity = 0.72;
        }
    }

    private void MainWindow_Opened(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(
            OverlayClockDockService.EnsureVisible,
            DispatcherPriority.Background);

        if (_appControlSettings.AutoHideWhenFiveMOpens && FiveMTargetService.IsFiveMAvailable())
        {
            _lastFiveMAvailable = true;
            Dispatcher.UIThread.Post(HideAppWindow, DispatcherPriority.Background);
        }
    }

    private void ModuleList_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (ModuleList.SelectedItem is not ListBoxItem item)
            return;

        if (item.Tag is string tag && tag == HomeTag)
        {
            ModuleContent.Content = GetCaptureTargetView();
            return;
        }

        if (item.Tag is IToolModule selectedModule)
        {
            ModuleContent.Content = CreateModuleContent(selectedModule);
            SyncModuleToggle(selectedModule);
        }
    }

    private CaptureTargetView GetCaptureTargetView()
    {
        _captureTargetView ??= new CaptureTargetView();
        return _captureTargetView;
    }

    private void HandleModuleToggle(IToolModule module, Border toggle)
    {
        bool wasRunning = toggle.Tag is bool checkedValue && checkedValue;

        if (!wasRunning)
        {
            if (module is not IStandaloneModule && !FiveMTargetService.IsFiveMAvailable())
            {
                SetToggleState(toggle, false);
                FiveMMatchStatusText.Text = T("UNMATCH");
                FiveMMatchStatusText.Foreground = GetBrush("AppMutedTextBrush");
                FiveMMatchStatusText.Opacity = 0.72;
                return;
            }

            bool started = module.Start();

            if (!started)
            {
                SetToggleState(toggle, false);
                return;
            }

            SetToggleState(toggle, module.IsRunning);
            UpdateModuleStatusVisualState();
            PlayModuleSwitchSound(wasRunning, module.IsRunning);
            return;
        }

        module.Stop();

        if (module is IOverlayShutdown overlayShutdown)
            overlayShutdown.ShutdownOverlay();

        SetToggleState(toggle, module.IsRunning);
        UpdateModuleStatusVisualState();
        PlayModuleSwitchSound(wasRunning, module.IsRunning);
    }

    private bool ToggleModuleForOverlay(IToolModule module)
    {
        bool wasRunning = module.IsRunning;

        if (!module.IsRunning)
        {
            if (module is not IStandaloneModule && !FiveMTargetService.IsFiveMAvailable())
            {
                FiveMMatchStatusText.Text = T("UNMATCH");
                FiveMMatchStatusText.Foreground = GetBrush("AppMutedTextBrush");
                FiveMMatchStatusText.Opacity = 0.72;
                return false;
            }

            module.Start();
        }
        else
        {
            module.Stop();

            if (module is IOverlayShutdown overlayShutdown)
                overlayShutdown.ShutdownOverlay();
        }

        SyncModuleToggle(module);
        UpdateModuleStateVisual(module);
        UpdateModuleStatusVisualState();
        PlayModuleSwitchSound(wasRunning, module.IsRunning);
        return module.IsRunning;
    }

    private static void PlayModuleSwitchSound(bool wasRunning, bool isRunning)
    {
        if (wasRunning == isRunning)
            return;

        UiButtonClickSoundPlayer.PlaySwitch(isRunning);
    }

    private void SyncModuleToggle(IToolModule module)
    {
        if (_moduleToggles.TryGetValue(module, out Border? toggle))
            SetToggleState(toggle, module.IsRunning);
    }

    private void SetToggleState(Border toggle, bool isChecked)
    {
        _isSyncingToggle = true;

        try
        {
            toggle.Tag = isChecked;
            UpdateFancyToggleVisual(toggle, isChecked);

            foreach (KeyValuePair<IToolModule, Border> pair in _moduleToggles)
            {
                if (ReferenceEquals(pair.Value, toggle))
                {
                    UpdateModuleStateVisual(pair.Key);
                    break;
                }
            }
        }
        finally
        {
            _isSyncingToggle = false;
        }
    }

    private Border CreateFancyModuleToggle(IToolModule module, string accentColor)
    {
        const double trackWidth = 58;
        const double trackHeight = 24;
        const double knobSize = 16;
        const double knobPadding = 4;

        Border knob = new Border
        {
            Width = knobSize,
            Height = knobSize,
            MinWidth = knobSize,
            MinHeight = knobSize,
            MaxWidth = knobSize,
            MaxHeight = knobSize,
            CornerRadius = new CornerRadius(2),
            Background = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
            RenderTransform = new TranslateTransform(),
            Transitions = new Transitions
            {
                new DoubleTransition
                {
                    Property = TranslateTransform.XProperty,
                    Duration = TimeSpan.FromMilliseconds(210),
                    Easing = new CubicEaseOut()
                }
            }
        };

        Border track = new Border
        {
            Width = trackWidth,
            Height = trackHeight,
            MinWidth = trackWidth,
            MinHeight = trackHeight,
            MaxWidth = trackWidth,
            MaxHeight = trackHeight,
            Padding = new Thickness(knobPadding, 0, knobPadding, 0),
            CornerRadius = new CornerRadius(2),
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
            Child = knob,
            Tag = module.IsRunning,
            Cursor = new Cursor(StandardCursorType.Hand),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };

        _toggleAccentColors[track] = accentColor;

        track.PointerPressed += (_, _) =>
        {
            if (_isSyncingToggle)
                return;

            HandleModuleToggle(module, track);
        };

        track.PointerEntered += (_, _) =>
        {
            if (track.Tag is bool checkedValue && checkedValue)
                track.BorderBrush = new SolidColorBrush(Color.Parse(LightenColor(GetToggleAccentColor(track), 0.16)));
            else
                track.BorderBrush = GetBrush("AppMutedTextBrush");
        };

        track.PointerExited += (_, _) =>
        {
            if (track.Tag is bool checkedValue)
                UpdateFancyToggleVisual(track, checkedValue);
        };

        UpdateFancyToggleVisual(track, module.IsRunning, animate: false);
        return track;
    }

    private void UpdateFancyToggleVisual(Border toggle, bool isChecked)
    {
        UpdateFancyToggleVisual(toggle, isChecked, animate: true);
    }

    private void UpdateFancyToggleVisual(Border toggle, bool isChecked, bool animate)
    {
        string accent = GetToggleAccentColor(toggle);

        toggle.Background = isChecked
            ? new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops = new GradientStops
                {
                    new GradientStop(Color.Parse(accent), 0),
                    new GradientStop(Color.Parse(LightenColor(accent, 0.14)), 1)
                }
            }
            : GetBrush("AppControlBrush");

        toggle.BorderBrush = isChecked
            ? new SolidColorBrush(Color.Parse(LightenColor(accent, 0.22)))
            : new SolidColorBrush(Color.Parse(accent)) { Opacity = 0.58 };

        if (toggle.Child is not Border knob)
            return;

        knob.HorizontalAlignment = HorizontalAlignment.Left;
        knob.Background = isChecked ? Brushes.White : GetBrush("AppMutedTextBrush");

        const double trackWidth = 58;
        const double knobSize = 16;
        const double knobPadding = 4;
        double targetX = isChecked ? trackWidth - knobSize - (knobPadding * 2) : 0;
        SetKnobOffset(knob, targetX, animate);
    }

    private string GetToggleAccentColor(Border toggle)
    {
        return _toggleAccentColors.TryGetValue(toggle, out string? color)
            ? color
            : "#2563EB";
    }

    private void SetKnobOffset(Border knob, double x, bool animate)
    {
        if (knob.RenderTransform is not TranslateTransform transform)
        {
            transform = new TranslateTransform();
            knob.RenderTransform = transform;
        }

        if (_toggleAnimationTimers.TryGetValue(knob, out DispatcherTimer? activeTimer))
        {
            activeTimer.Stop();
            _toggleAnimationTimers.Remove(knob);
        }

        if (!animate)
        {
            transform.X = x;
            return;
        }

        double startX = transform.X;
        double distance = x - startX;

        if (Math.Abs(distance) < 0.1)
        {
            transform.X = x;
            return;
        }

        const double durationMs = 220.0;
        DateTime startedAt = DateTime.UtcNow;

        DispatcherTimer timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };

        timer.Tick += (_, _) =>
        {
            double elapsed = (DateTime.UtcNow - startedAt).TotalMilliseconds;
            double progress = Math.Clamp(elapsed / durationMs, 0.0, 1.0);
            double eased = 1.0 - Math.Pow(1.0 - progress, 3.0);

            transform.X = startX + (distance * eased);

            if (progress >= 1.0)
            {
                transform.X = x;
                timer.Stop();
                _toggleAnimationTimers.Remove(knob);
            }
        };

        _toggleAnimationTimers[knob] = timer;
        timer.Start();
    }

    private static string LightenColor(string hex, double amount)
    {
        Color color = Color.Parse(hex);
        byte r = (byte)Math.Clamp(color.R + ((255 - color.R) * amount), 0, 255);
        byte g = (byte)Math.Clamp(color.G + ((255 - color.G) * amount), 0, 255);
        byte b = (byte)Math.Clamp(color.B + ((255 - color.B) * amount), 0, 255);
        return $"#{r:X2}{g:X2}{b:X2}";
    }

}
