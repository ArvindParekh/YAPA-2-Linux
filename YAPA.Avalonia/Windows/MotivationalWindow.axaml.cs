using Avalonia.Controls;
using System.ComponentModel;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia;
using Avalonia.Threading;
using YAPA.Avalonia.Companion;
using YAPA.Avalonia.Platform.Linux.X11;
using YAPA.Avalonia.ViewModels;
using YAPA.Shared.Contracts;

namespace YAPA.Avalonia.Windows;

/// <summary>A larger card with a quote that changes with every phase.</summary>
public partial class MotivationalWindow : TimerWindowBase
{
    private const double CardHeight = 220;
    private const double CardWidth = 360;
    /// <summary>Room above the card for the companion, with headroom for a hop; its feet hang over the card's top.</summary>
    private const double Perch = CompanionView.SeatFromTop + 8;
    private const double CompanionFromEdge = 44;

    private readonly YAPA.Avalonia.Specifics.TimerTexts _texts;
    private readonly CompanionSettings _companion;

    public MotivationalWindow()
    {
        InitializeComponent();
        _companion = App.Bootstrapper!.Resolve<CompanionSettings>();
        _companion.PropertyChanged += OnCompanionChanged;
        Pal.Timer = ViewModel;
        PlaceCompanion();
        _texts = App.Bootstrapper!.Resolve<YAPA.Avalonia.Specifics.TimerTexts>();
        _texts.PropertyChanged += OnTextsChanged;
        ViewModel.PropertyChanged += OnViewModelChanged;
        ShowNextQuote();
    }

    private void OnTextsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(YAPA.Avalonia.Specifics.TimerTexts.Quote)) ShowNextQuote();
    }

    protected override string PositionKey => "MotivationalWindow";

    private void OnCompanionChanged(object? sender, PropertyChangedEventArgs e) => Dispatcher.UIThread.Post(PlaceCompanion);

    private double PerchHeight => _companion.Enabled ? Perch : 0;

    private void PlaceCompanion()
    {
        Pal.IsVisible = _companion.Enabled;
        Pal.Side = _companion.Side;
        Pal.Character = _companion.Character;
        Pal.Ink = TextBrush;
        Pal.Lid = (Card.Background as ISolidColorBrush)?.Color;
        Pal.Still = Appearance.DisableFlashingAnimation;
        Pal.Accent = TextBrush;
        var right = _companion.Side == CompanionSide.Right;
        var inset = CompanionFromEdge - (right ? CompanionView.DesignWidth - Pal.CharacterX : Pal.CharacterX);
        Pal.HorizontalAlignment = right ? global::Avalonia.Layout.HorizontalAlignment.Right : global::Avalonia.Layout.HorizontalAlignment.Left;
        Pal.Margin = new Thickness(right ? 0 : inset, PerchHeight - CompanionView.SeatFromTop, right ? inset : 0, 0);
        Plate.Margin = new Thickness(0, PerchHeight, 0, 0);
        // The status line moves down a little, out from under its feet.
        Layout.Margin = new Thickness(16, _companion.Enabled ? 16 : 10, 16, 10);
        Width = CardWidth;
        Height = CardHeight + PerchHeight;
        Dispatcher.UIThread.Post(UpdateInputRegion, DispatcherPriority.Background);
    }

    /// <summary>With the companion, the room above the card lets clicks through, except on the companion.</summary>
    private void UpdateInputRegion()
    {
        if (TryGetPlatformHandle() is not { HandleDescriptor: "XID" } handle || handle.Handle == System.IntPtr.Zero) return;
        if (!_companion.Enabled)
        {
            X11Window.SetInputRegion(handle.Handle, ((int X, int Y, int Width, int Height)?)null);
            return;
        }
        var s = RenderScaling;
        (int, int, int, int) Px(Rect r) => ((int)System.Math.Floor(r.X * s), (int)System.Math.Floor(r.Y * s), (int)System.Math.Ceiling(r.Width * s), (int)System.Math.Ceiling(r.Height * s));
        var pal = Pal.CharacterArea.Translate(new Vector(Pal.Bounds.X, Pal.Bounds.Y));
        X11Window.SetInputRegion(handle.Handle, [Px(new Rect(0, Perch, CardWidth, CardHeight)), Px(pal)]);
    }

    protected override void OnOpened(System.EventArgs e)
    {
        base.OnOpened(e);
        UpdateInputRegion();
    }

    protected override void OnAppearanceChanged()
    {
        StatusLabel.IsVisible = Appearance.ShowStatusText;
        ProgressLine.IsVisible = Appearance.ShowProgress;
        TimeLabel.FontFamily = DigitFamily;
        TimeLabel.FontWeight = Appearance.DigitFontWeight;
        // The card is this theme's backdrop; a look's backdrop colour recolours it.
        Card.Background = Appearance.Backdrop
            ? new SolidColorBrush(Appearance.BackdropColor, System.Math.Clamp(Appearance.BackdropOpacity, 0, 1))
            : new SolidColorBrush(Color.Parse("#E61A1A2E"));
        if (_companion != null) Pal.Lid = (Card.Background as ISolidColorBrush)?.Color;
        TimeLabel.Effect = Appearance.ShadowOpacity > 0
            ? new DropShadowEffect { Color = Appearance.ShadowColor, Opacity = Appearance.ShadowOpacity, BlurRadius = 6, OffsetX = 1, OffsetY = 1 }
            : null;
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TimerViewModel.Phase) && ViewModel.Phase is PomodoroPhase.Work or PomodoroPhase.Break)
            ShowNextQuote();
    }

    private void ShowNextQuote()
    {
        // The user's own words, when they've chosen some, stay put.
        if (_texts.Quote is { Length: > 0 } own)
        {
            QuoteText.Text = own;
            QuoteSource.Text = string.Empty;
            return;
        }
        var quote = Quotes.Random();
        QuoteText.Text = quote.Text;
        QuoteSource.Text = string.IsNullOrEmpty(quote.Source) ? string.Empty : $"— {quote.Source}";
    }

    protected override void OnClosed(System.EventArgs e)
    {
        ViewModel.PropertyChanged -= OnViewModelChanged;
        _companion.PropertyChanged -= OnCompanionChanged;
        _texts.PropertyChanged -= OnTextsChanged;
        base.OnClosed(e);
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e) => MinimizeOrHide();

    private void OnMenuClick(object? sender, RoutedEventArgs e) => OpenActionsMenu(MenuButton);

    protected override Control MenuAnchor => MenuButton;
}
