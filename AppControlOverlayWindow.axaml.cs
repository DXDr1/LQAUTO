using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using LQAUTO.Core;

namespace LQAUTO;

public partial class AppControlOverlayWindow : Window
{
    private readonly IReadOnlyList<IToolModule> _modules;
    private readonly Func<IToolModule, bool> _toggleModule;
    private readonly DispatcherTimer _refreshTimer = new();
    private readonly Dictionary<IToolModule, TextBlock> _stateTexts = new();
    private readonly Dictionary<IToolModule, Border> _stateDots = new();
    private readonly Dictionary<IToolModule, string> _moduleAccentColors = new();
    private readonly Dictionary<IToolModule, Border> _listToggles = new();
    private readonly Dictionary<IToolModule, Border> _listToggleKnobs = new();

    public AppControlOverlayWindow(
        IReadOnlyList<IToolModule> modules,
        AppControlSettings settings,
        Func<IToolModule, bool> toggleModule)
    {
        InitializeComponent();
        _modules = modules;
        _toggleModule = toggleModule;
        ApplyBackgroundOpacity(settings.OverlayBackgroundOpacity);
        BuildModuleList();

        if (OverlayModuleList.ItemCount > 0)
            OverlayModuleList.SelectedIndex = 0;

        _refreshTimer.Interval = TimeSpan.FromMilliseconds(700);
        _refreshTimer.Tick += (_, _) => RefreshState();
        _refreshTimer.Start();

        Closed += (_, _) =>
        {
            _refreshTimer.Stop();
            OverlayWindowHelper.FocusFiveMWindow();
        };
        Opened += (_, _) =>
        {
            Activate();
            Focus();
        };
    }

    public void ApplySettings(AppControlSettings settings)
    {
        ApplyBackgroundOpacity(settings.OverlayBackgroundOpacity);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.Key != Key.Escape)
            return;

        e.Handled = true;
        Close();
    }

    private void ApplyBackgroundOpacity(double opacity)
    {
        byte alpha = (byte)Math.Clamp(Math.Round(Math.Clamp(opacity, 0.25, 0.95) * 255), 0, 255);
        OverlayRoot.Background = new SolidColorBrush(Color.FromArgb(alpha, 0, 0, 0));
    }

    private void BuildModuleList()
    {
        OverlayModuleList.Items.Clear();
        _stateTexts.Clear();
        _stateDots.Clear();
        _moduleAccentColors.Clear();
        _listToggles.Clear();
        _listToggleKnobs.Clear();

        for (int i = 0; i < _modules.Count; i++)
        {
            IToolModule module = _modules[i];
            string accent = GetModuleAccentColor(module.Name);
            _moduleAccentColors[module] = accent;

            TextBlock indexText = new()
            {
                Text = (i + 1).ToString("00", CultureInfo.InvariantCulture),
                Foreground = GetBrush("AppPrimaryBrush"),
                FontSize = 22,
                FontWeight = FontWeight.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            TextBlock nameText = new()
            {
                Text = GetModuleDisplayName(module),
                Foreground = GetBrush("AppTextBrush"),
                FontFamily = new FontFamily("Segoe UI, Bahnschrift, Cascadia Mono, Consolas"),
                FontSize = 13,
                FontWeight = FontWeight.SemiBold,
                LetterSpacing = 1.3
            };

            TextBlock stateText = new()
            {
                Text = "ĐANG TẮT",
                Foreground = GetBrush("AppMutedTextBrush"),
                FontFamily = new FontFamily("Segoe UI, Bahnschrift, Cascadia Mono, Consolas"),
                FontSize = 9,
                FontWeight = FontWeight.SemiBold,
                LetterSpacing = 1.5
            };

            Border stateDot = new()
            {
                Width = 6,
                Height = 6,
                Background = GetBrush("AppMutedTextBrush"),
                Opacity = 0.55,
                VerticalAlignment = VerticalAlignment.Center
            };

            StackPanel stateLine = new()
            {
                Orientation = Orientation.Horizontal,
                Spacing = 7,
                Children = { stateDot, stateText }
            };

            StackPanel textPanel = new()
            {
                Spacing = 4,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { nameText, stateLine }
            };

            Border toggle = CreateModuleToggle(module, accent, out Border knob);

            Grid row = new()
            {
                ColumnDefinitions = new ColumnDefinitions("42,*,Auto"),
                MinHeight = 54,
                ColumnSpacing = 10,
                Children = { indexText, textPanel, toggle }
            };
            Grid.SetColumn(textPanel, 1);
            Grid.SetColumn(toggle, 2);

            ListBoxItem item = new()
            {
                Tag = module,
                Content = row,
                Padding = new Thickness(12, 8),
                CornerRadius = new CornerRadius(2)
            };

            _stateTexts[module] = stateText;
            _stateDots[module] = stateDot;
            _listToggles[module] = toggle;
            _listToggleKnobs[module] = knob;
            OverlayModuleList.Items.Add(item);
        }

        RefreshState();
    }

    private void OverlayModuleList_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (OverlayModuleList.SelectedItem is not ListBoxItem { Tag: IToolModule module })
            return;

        SetContent(module.CreateView());
        RefreshState();
    }

    private void SetContent(Control view)
    {
        DetachFromOldParent(view);
        OverlayModuleContent.Content = view;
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

    private void RefreshState()
    {
        foreach (IToolModule module in _modules)
        {
            bool running = module.IsRunning;
            IBrush stateBrush = running
                ? new SolidColorBrush(Color.Parse(GetModuleAccentColor(module)))
                : GetBrush("AppMutedTextBrush");

            if (_stateTexts.TryGetValue(module, out TextBlock? text))
            {
                text.Text = running ? "ĐANG BẬT" : "ĐANG TẮT";
                text.Foreground = stateBrush;
                text.Opacity = running ? 1.0 : 0.72;
            }

            if (_stateDots.TryGetValue(module, out Border? dot))
            {
                dot.Background = stateBrush;
                dot.Opacity = running ? 1.0 : 0.42;
            }

            if (_listToggles.TryGetValue(module, out Border? toggle) &&
                _listToggleKnobs.TryGetValue(module, out Border? knob))
            {
                UpdateToggleVisual(module, toggle, knob, running, animate: false);
            }
        }
    }

    private Border CreateModuleToggle(IToolModule module, string accent, out Border knob)
    {
        knob = new Border
        {
            Width = 16,
            Height = 16,
            MinWidth = 16,
            MinHeight = 16,
            MaxWidth = 16,
            MaxHeight = 16,
            CornerRadius = new CornerRadius(2),
            Background = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
            RenderTransform = new TranslateTransform()
        };

        Border toggle = new()
        {
            Width = 58,
            Height = 24,
            MinWidth = 58,
            MinHeight = 24,
            MaxWidth = 58,
            MaxHeight = 24,
            Padding = new Thickness(4, 0, 4, 0),
            CornerRadius = new CornerRadius(2),
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
            Child = knob,
            Cursor = new Cursor(StandardCursorType.Hand),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };

        Border toggleKnob = knob;
        toggle.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            _toggleModule(module);
            RefreshState();
        };
        toggle.PointerEntered += (_, _) =>
        {
            toggle.BorderBrush = module.IsRunning
                ? new SolidColorBrush(Color.Parse(LightenColor(accent, 0.16)))
                : GetBrush("AppMutedTextBrush");
        };
        toggle.PointerExited += (_, _) => UpdateToggleVisual(module, toggle, toggleKnob, module.IsRunning, animate: false);

        UpdateToggleVisual(module, toggle, knob, module.IsRunning, animate: false);
        return toggle;
    }

    private void UpdateToggleVisual(IToolModule module, Border toggle, Border knob, bool isChecked, bool animate)
    {
        string accent = GetModuleAccentColor(module);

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

        knob.Background = isChecked
            ? Brushes.White
            : GetBrush("AppMutedTextBrush");

        double targetX = isChecked ? 34 : 0;
        SetKnobOffset(knob, targetX, animate);
    }

    private string GetModuleAccentColor(IToolModule module)
        => _moduleAccentColors.TryGetValue(module, out string? color)
            ? color
            : GetModuleAccentColor(module.Name);

    private static string GetModuleDisplayName(IToolModule module)
    {
        string name = RemoveDiacritics(module.Name).ToUpperInvariant();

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

        return module.Name.ToUpperInvariant();
    }

    private static string GetModuleAccentColor(string moduleName)
    {
        string name = RemoveDiacritics(moduleName).Trim().ToUpperInvariant();

        if (name.Contains("OVERLAY"))
            return "#D6C52F";
        if (name.Contains("CÂU") || name.Contains("CAU"))
            return "#3B82F6";
        if (name.Contains("MÁY") || name.Contains("MAY"))
            return "#A855F7";
        if (name.Contains("CẢNH") || name.Contains("CANH"))
            return "#EF4444";
        if (name.Contains("TÂM") || name.Contains("TAM"))
            return "#22C55E";
        if (name.Contains("RỬA") || name.Contains("RUA"))
            return "#F97316";
        if (name.Contains("RÃ") || name.Contains("RA "))
            return "#FF2E88";

        return "#D6C52F";
    }

    private static string RemoveDiacritics(string value)
    {
        string normalized = value
            .Replace('\u0110', 'D')
            .Replace('\u0111', 'd')
            .Normalize(NormalizationForm.FormD);
        StringBuilder builder = new(normalized.Length);

        foreach (char character in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
                builder.Append(character);
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    private static void SetKnobOffset(Border knob, double x, bool animate)
    {
        if (knob.RenderTransform is not TranslateTransform transform)
        {
            transform = new TranslateTransform();
            knob.RenderTransform = transform;
        }

        if (!animate)
        {
            transform.X = x;
            return;
        }

        transform.X = x;
    }

    private static string LightenColor(string hex, double amount)
    {
        Color color = Color.Parse(hex);
        byte r = (byte)Math.Clamp(color.R + ((255 - color.R) * amount), 0, 255);
        byte g = (byte)Math.Clamp(color.G + ((255 - color.G) * amount), 0, 255);
        byte b = (byte)Math.Clamp(color.B + ((255 - color.B) * amount), 0, 255);
        return $"#{r:X2}{g:X2}{b:X2}";
    }

    private void TitleBar_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            BeginMoveDrag(e);
    }

    private void OverlayRoot_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        Point point = e.GetPosition(OverlayRoot);
        Point panelTopLeft = OverlayPanel.TranslatePoint(new Point(0, 0), OverlayRoot) ?? new Point(0, 0);
        Rect panelBounds = new(panelTopLeft, OverlayPanel.Bounds.Size);

        if (panelBounds.Contains(point))
        {
            return;
        }

        e.Handled = true;
        Close();
    }

    private void CloseButton_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        Close();
    }

    private static IBrush GetBrush(string key)
    {
        if (Application.Current?.Resources.TryGetResource(key, null, out object? value) == true && value is IBrush brush)
            return brush;

        return Brushes.White;
    }
}
