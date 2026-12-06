using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using System.ComponentModel;
using YAPA.Avalonia.Companion;
using YAPA.Avalonia.Platform.Linux.X11;
using YAPA.Avalonia.Specifics;
using YAPA.Avalonia.Themes;
using YAPA.Avalonia.Themes.Faces;
using YAPA.Shared.Common;

namespace YAPA.Avalonia.Windows;

/// <summary>
/// The timer for every themed design: a face for the theme's layout, dressed in its palette. A new
/// theme or palette swaps the face and its resources in place: the window stays where it is.
/// </summary>
public partial class ThemedTimerWindow : TimerWindowBase
{
    private const double ShadowRoom = 16; // the transparent margin around the face, for its shadow
    private const double DesignSize = AvaloniaYapaThemeSettings.DefaultWidth; // the Size setting the faces are drawn for

    /// <summary>How far above the face the window reaches for the companion, beyond the shadow's margin.</summary>
    private const double Perch = CompanionView.SeatFromTop - ShadowRoom / 2;
    /// <summary>The companion's middle, from the face's near edge.</summary>
    private const double CompanionFromEdge = 40;

    private readonly AvaloniaThemeSettings _themes;
    private readonly CompanionSettings _companion;
    private readonly PomodoroEngineSettings _engine;
    private readonly DispatcherTimer _leave = new() { Interval = TimeSpan.FromMilliseconds(700) };
    private TimerFace? _face;
    private FaceView? _view;
    private double _scale = 1;

    public ThemedTimerWindow()
    {
        InitializeComponent();
        var bs = App.Bootstrapper!;
        _themes = bs.Resolve<AvaloniaThemeSettings>();
        _engine = bs.Resolve<PomodoroEngineSettings>();
        _companion = bs.Resolve<CompanionSettings>();
        _companion.PropertyChanged += OnCompanionChanged;
        Pal.Timer = ViewModel;
        _leave.Tick += (_, _) =>
        {
            _leave.Stop();
            SetHovering(IsPointerOver || _view?.MenuAnchor?.ContextMenu?.IsOpen == true);
        };
        ScalingChanged += (_, _) => PostInputRegion();
        Wear(_themes.Theme, _themes.EffectivePalette);
    }

    /// <summary>The theme this window is wearing.</summary>
    public TimerTheme Wearing { get; private set; } = TimerThemes.Studio;

    public TimerFace? Face => _face;

    protected override string PositionKey => "StudioWindow";

    public override int TransparentInset => (int)Math.Round(ShadowRoom * _scale * DesktopScaling);

    protected override Control MenuAnchor => _view?.MenuAnchor ?? this;

    /// <summary>Puts on a theme and palette: a new face if the layout changed, new resources either way.</summary>
    public void Wear(TimerTheme theme, TimerPalette palette)
    {
        var sameLayout = _view != null && theme.Layout == Wearing.Layout;
        Wearing = theme;
        Host.Resources = ThemeResources.Build(theme, palette);
        // The companion takes the face's colours: Line draws in its text colour, Eyes are lidded in its card's,
        // the z's over a sleeper are its quiet text.
        Pal.Accent = Host.Resources.TryGetValue("TText2", out var accent) ? accent as IBrush : null;
        Pal.Ink = Host.Resources.TryGetValue("TText1", out var ink) ? ink as IBrush : null;
        _bare = palette.Bare;
        if (_face == null)
        {
            _face = TimerFace.Live(theme, palette, ViewModel, _engine);
            _face.MinimizeCommand = new RelayCommand(MinimizeOrHide);
            _face.MenuCommand = new RelayCommand<Control?>(OpenMenu);
            // Signal's surface changes with the state: the lids follow it.
            _face.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(TimerFace.Surface)) MatchLid(); };
        }
        else
        {
            _face.Restyle(theme, palette);
        }
        if (!sameLayout)
        {
            _view = FaceView.For(theme.Layout);
            _view.DataContext = _face;
            var view = _view;
            view.PropertyChanged += (_, e) =>
            {
                if (e.Property != BoundsProperty || !ReferenceEquals(view, _view)) return;
                // The face grew or shrank (a note, the progress line, a forecast): the window follows.
                if (Math.Abs(Math.Ceiling(view.Bounds.Height) + 2 * ShadowRoom + PerchHeight - Page.Height) > 0.5) Dispatcher.UIThread.Post(Fit);
                UpdateInputRegion();
            };
            Host.Content = _view;
        }
        ApplyFaceSettings();
        MatchLid();
        Fit();
        PostInputRegion();
    }

    private bool _bare;

    /// <summary>The colour along the top of the face, where Eyes sit; none on a bare palette (nothing to sit in).</summary>
    private void MatchLid() => Pal.Lid = _bare || _face == null ? null : _face.Surface switch
    {
        ISolidColorBrush solid => solid.Color,
        IGradientBrush { GradientStops.Count: > 0 } gradient => gradient.GradientStops[0].Color,
        _ => null,
    };

    private void OpenMenu(Control? anchor)
    {
        if (anchor == null) return;
        OpenActionsMenu(anchor);
        // Hover was held while the menu was open; once it closes, let the buttons go if the pointer has.
        if (anchor.ContextMenu is { } menu && !ReferenceEquals(menu.Tag, this))
        {
            menu.Tag = this;
            menu.Closed += (_, _) => { _leave.Stop(); _leave.Start(); };
        }
    }

    // ── Hover ────────────────────────────────────────────────────────────────

    private void SetHovering(bool value)
    {
        if (_face != null) _face.Hovering = value;
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        _leave.Stop();
        SetHovering(true);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        // A moment's grace, so the buttons don't vanish as the pointer crosses the edge.
        _leave.Stop();
        _leave.Start();
    }

    // ── Appearance ───────────────────────────────────────────────────────────

    protected override void OnAppearanceChanged()
    {
        _scale = Math.Max(0.6, Appearance.Width / DesignSize);
        ApplyFaceSettings();
        Fit();
    }

    private void ApplyFaceSettings()
    {
        if (_face == null) return;
        _face.ShowStatus = Appearance.ShowStatusText;
        _face.ShowProgress = Appearance.ShowProgress;
        _face.Still = Appearance.DisableFlashingAnimation;
        Pal.Still = Appearance.DisableFlashingAnimation;
    }

    // ── Companion ────────────────────────────────────────────────────────────

    private double PerchHeight => _companion.Enabled ? Perch + FeetRoom : 0;

    /// <summary>
    /// Room under the companion's seat for its feet, where a face has words right at its top edge
    /// (floating digits have no card to sit on: it sits just above their status line).
    /// </summary>
    private double FeetRoom => Wearing.Layout == FaceLayout.Float ? 12 : 0;

    /// <summary>Where on the face it sits: perched on top of a dial, otherwise near the chosen end.</summary>
    private double SeatFromEdge(double faceWidth) => Wearing.Layout == FaceLayout.Ring ? faceWidth / 2 : CompanionFromEdge;

    private void OnCompanionChanged(object? sender, PropertyChangedEventArgs e) => Dispatcher.UIThread.Post(Fit);

    /// <summary>Puts the companion on the face's top edge, at the chosen end, or takes it away.</summary>
    private void PlaceCompanion(double faceWidth)
    {
        Pal.IsVisible = _companion.Enabled;
        Pal.Side = _companion.Side;
        Pal.Character = _companion.Character;
        var right = _companion.Side == CompanionSide.Right;
        var inset = ShadowRoom + SeatFromEdge(faceWidth) - (right ? CompanionView.DesignWidth - Pal.CharacterX : Pal.CharacterX);
        Pal.HorizontalAlignment = right ? global::Avalonia.Layout.HorizontalAlignment.Right : global::Avalonia.Layout.HorizontalAlignment.Left;
        Pal.Margin = new Thickness(right ? 0 : inset, ShadowRoom + PerchHeight - FeetRoom - CompanionView.SeatFromTop, right ? inset : 0, 0);
        Host.Margin = new Thickness(ShadowRoom, ShadowRoom + PerchHeight, ShadowRoom, ShadowRoom);
    }

    /// <summary>
    /// Sizes the window to the face: its design size (the face's own width, its height from what it
    /// holds), plus the shadow's margin, at the Size setting's scale.
    /// </summary>
    private void Fit()
    {
        if (_view == null) return;
        _view.Measure(Size.Infinity);
        var face = _view.DesiredSize;
        // Before the styles are in, a face measures as nothing: a card's size stands in until they are.
        var width = face.Width > 40 ? Math.Ceiling(face.Width) : 280;
        var height = face.Height > 30 ? Math.Ceiling(face.Height) : 100;
        PlaceCompanion(width);
        Page.Width = width + 2 * ShadowRoom;
        Page.Height = height + 2 * ShadowRoom + PerchHeight;
        ResizeAnchored(Math.Round(Page.Width * _scale), Math.Round(Page.Height * _scale));
    }

    /// <summary>Clicks in the shadow's margin go to whatever is underneath, as if the face (and the companion) were the window.</summary>
    private void UpdateInputRegion()
    {
        if (_view == null || TryGetPlatformHandle() is not { HandleDescriptor: "XID" } handle || handle.Handle == IntPtr.Zero) return;
        var s = RenderScaling;
        var scale = Page.Width > 0 ? Bounds.Width / Page.Width : 1;
        (int, int, int, int)? Area(Control control, Rect area) => control.TranslatePoint(area.TopLeft, this) is { } o
            ? ((int)Math.Floor(o.X * s), (int)Math.Floor(o.Y * s), (int)Math.Ceiling(area.Width * scale * s), (int)Math.Ceiling(area.Height * scale * s))
            : null;
        var regions = new System.Collections.Generic.List<(int, int, int, int)>();
        if (Area(_view, new Rect(_view.Bounds.Size)) is { } face) regions.Add(face);
        if (Pal.IsVisible && Area(Pal, Pal.CharacterArea) is { } pal) regions.Add(pal);
        if (regions.Count > 0) X11Window.SetInputRegion(handle.Handle, regions);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ClientSizeProperty) PostInputRegion();
    }

    /// <summary>After layout, when the face has its new place in the window.</summary>
    private void PostInputRegion() => Dispatcher.UIThread.Post(UpdateInputRegion, DispatcherPriority.Background);

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        // Measured again now the styles are applied: the first measure may have come before them.
        Fit();
        UpdateInputRegion();
    }

    protected override void OnClosed(EventArgs e)
    {
        _face?.Detach();
        _companion.PropertyChanged -= OnCompanionChanged;
        _leave.Stop();
        base.OnClosed(e);
    }
}
