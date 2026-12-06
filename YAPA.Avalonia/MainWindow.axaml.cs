using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using YAPA.Avalonia.Companion;
using YAPA.Avalonia.Platform.Linux.X11;
using YAPA.Avalonia.Windows;

namespace YAPA.Avalonia;

/// <summary>The classic "YAPA 1.0" timer.</summary>
public partial class MainWindow : TimerWindowBase
{
    private const double DesignWidth = 260;
    private const double DesignHeight = 120;
    private const int MinimumWidth = 120;
    /// <summary>
    /// Room above the timer for the companion (with a little headroom for a hop and the heart, since
    /// Classic has no shadow margin to borrow), and below its seat for its feet (the status line is there).
    /// </summary>
    private const double Perch = CompanionView.SeatFromTop + 8;
    private const double FeetRoom = 10;
    private const double CompanionFromEdge = 40;

    private readonly CompanionSettings _companion;

    public MainWindow()
    {
        InitializeComponent();
        _companion = App.Bootstrapper!.Resolve<CompanionSettings>();
        _companion.PropertyChanged += OnCompanionChanged;
        Pal.Timer = ViewModel;
        Closed += (_, _) => _companion.PropertyChanged -= OnCompanionChanged;
    }

    private void OnCompanionChanged(object? sender, PropertyChangedEventArgs e) => Dispatcher.UIThread.Post(OnAppearanceChanged);

    private double PerchHeight => _companion.Enabled ? Perch + FeetRoom : 0;

    protected override string PositionKey => "MainWindow";

    protected override void OnAppearanceChanged()
    {
        var width = Math.Max(MinimumWidth, Appearance.Width);
        PlaceCompanion();
        Width = width;
        Height = Math.Round(width * Page.Height / DesignWidth);

        StatusLabel.IsVisible = Appearance.ShowStatusText;
        TimeLabel.FontFamily = DigitFamily;
        TimeLabel.FontWeight = Appearance.DigitFontWeight;
        Backdrop.IsVisible = Appearance.Backdrop;
        Backdrop.Background = new SolidColorBrush(Appearance.BackdropColor, Math.Clamp(Appearance.BackdropOpacity, 0, 1));
        ProgressLine.IsVisible = Appearance.ShowProgress;
        Pal.Still = Appearance.DisableFlashingAnimation;
        Pal.Accent = TextBrush;
        Pal.Ink = TextBrush;
        // Classic has no card; with its backdrop on, the backdrop is the card.
        Pal.Lid = Appearance.Backdrop ? Appearance.BackdropColor : null;

        TimeLabel.Effect = Appearance.ShadowOpacity > 0
            ? new DropShadowEffect
            {
                Color = Appearance.ShadowColor,
                Opacity = Appearance.ShadowOpacity,
                BlurRadius = 6,
                OffsetX = 1.5,
                OffsetY = 1.5,
            }
            : null;
    }

    /// <summary>
    /// The companion sits on an invisible ledge above the status line (Classic has no card), its feet
    /// in a little room above the text so they never cover it.
    /// </summary>
    private void PlaceCompanion()
    {
        Pal.IsVisible = _companion.Enabled;
        Pal.Side = _companion.Side;
        Pal.Character = _companion.Character;
        var right = _companion.Side == CompanionSide.Right;
        var inset = CompanionFromEdge - (right ? CompanionView.DesignWidth - Pal.CharacterX : Pal.CharacterX);
        Pal.HorizontalAlignment = right ? global::Avalonia.Layout.HorizontalAlignment.Right : global::Avalonia.Layout.HorizontalAlignment.Left;
        var seat = _companion.Enabled ? Perch : 0;
        Pal.Margin = new Thickness(right ? 0 : inset, seat - CompanionView.SeatFromTop, right ? inset : 0, 0);
        Page.Height = DesignHeight + PerchHeight;
        Plate.Margin = new Thickness(0, seat, 0, 0);
        Layout.Margin = new Thickness(0, _companion.Enabled ? FeetRoom : 0, 0, 0);
        Layout.Height = DesignHeight;
        Dispatcher.UIThread.Post(UpdateInputRegion, DispatcherPriority.Background);
    }

    /// <summary>With the companion, the room above the timer lets clicks through, except on the companion.</summary>
    private void UpdateInputRegion()
    {
        if (TryGetPlatformHandle() is not { HandleDescriptor: "XID" } handle || handle.Handle == IntPtr.Zero) return;
        if (!_companion.Enabled)
        {
            X11Window.SetInputRegion(handle.Handle, ((int X, int Y, int Width, int Height)?)null);
            return;
        }
        var s = RenderScaling;
        var scale = Page.Height > 0 ? Bounds.Height / Page.Height : 1;
        (int, int, int, int) Px(Rect r) => ((int)Math.Floor(r.X * scale * s), (int)Math.Floor(r.Y * scale * s),
            (int)Math.Ceiling(r.Width * scale * s), (int)Math.Ceiling(r.Height * scale * s));
        var plate = new Rect(0, Perch, DesignWidth, Page.Height - Perch);
        var pal = Pal.CharacterArea.Translate(new Vector(Pal.Bounds.X, Pal.Bounds.Y));
        X11Window.SetInputRegion(handle.Handle, [Px(plate), Px(pal)]);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ClientSizeProperty) Dispatcher.UIThread.Post(UpdateInputRegion, DispatcherPriority.Background);
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e) => MinimizeOrHide();

    private void OnMenuClick(object? sender, RoutedEventArgs e) => OpenActionsMenu(MenuButton);

    protected override Control MenuAnchor => MenuButton;
}
