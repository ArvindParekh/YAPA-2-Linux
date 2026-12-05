using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using YAPA.Avalonia.Themes.Faces;

namespace YAPA.Avalonia.Themes;

/// <summary>
/// A theme as it will look, drawn by its real face with sample values (a pomodoro a third done,
/// the second of four, a goal at 18:40), scaled to fit. The gallery's tiles and the Appearance
/// page's preview are these, so a preview can't drift from the timer.
/// </summary>
public sealed class ThemePreview : ContentControl
{
    public static readonly StyledProperty<TimerTheme?> TimerThemeProperty = AvaloniaProperty.Register<ThemePreview, TimerTheme?>(nameof(TimerTheme));
    public static readonly StyledProperty<TimerPalette?> PaletteProperty = AvaloniaProperty.Register<ThemePreview, TimerPalette?>(nameof(Palette));
    public static readonly StyledProperty<string> NoteProperty = AvaloniaProperty.Register<ThemePreview, string>(nameof(Note), "");
    public static readonly StyledProperty<bool> HideSecondsProperty = AvaloniaProperty.Register<ThemePreview, bool>(nameof(HideSeconds));

    protected override System.Type StyleKeyOverride => typeof(ContentControl);

    public ThemePreview()
    {
        // A preview is a picture: clicks belong to whatever holds it (a gallery tile).
        IsHitTestVisible = false;
        Focusable = false;
    }

    public TimerTheme? TimerTheme { get => GetValue(TimerThemeProperty); set => SetValue(TimerThemeProperty, value); }

    /// <summary>A palette put on the theme; null for its own.</summary>
    public TimerPalette? Palette { get => GetValue(PaletteProperty); set => SetValue(PaletteProperty, value); }

    public string Note { get => GetValue(NoteProperty); set => SetValue(NoteProperty, value); }
    public bool HideSeconds { get => GetValue(HideSecondsProperty); set => SetValue(HideSecondsProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TimerThemeProperty || change.Property == PaletteProperty || change.Property == NoteProperty
            || change.Property == HideSecondsProperty)
            Rebuild();
    }

    private void Rebuild()
    {
        if (TimerTheme is not { } theme) { Content = null; return; }
        Control picture;
        if (theme.IsThemed)
        {
            var palette = Palette ?? theme.DefaultPalette;
            var view = FaceView.For(theme.Layout);
            view.DataContext = TimerFace.Sample(theme, palette, Note ?? "", HideSeconds);
            // The face's shadow needs room, as in the timer's window.
            picture = new ContentControl { Resources = ThemeResources.Build(theme, palette), Content = view, Margin = new Thickness(16) };
        }
        else
        {
            picture = Original(theme.Layout == FaceLayout.Motivational);
        }
        Content = new Viewbox { Child = picture, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
    }

    /// <summary>The classic timer (and the motivational one, with its quote), drawn the way the classic window is.</summary>
    private Control Original(bool quote)
    {
        var timerFont = Application.Current?.TryFindResource("TimerFont", out var f) == true && f is FontFamily ff ? ff : FontFamily.Default;
        var white = Brushes.White;
        var shadow = new DropShadowEffect { Color = Colors.Black, Opacity = 0.6, BlurRadius = 6, OffsetX = 1.5, OffsetY = 1.5 };
        var stack = new StackPanel { Width = 260, Margin = new Thickness(16) };
        if (quote)
            stack.Children.Add(new TextBlock
            {
                Text = "“Well begun is half done.”", Foreground = white, FontSize = 15, FontStyle = FontStyle.Italic,
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 6), Effect = shadow,
            });
        stack.Children.Add(new TextBlock { Text = "Work · 2/4", Foreground = white, FontFamily = timerFont, FontSize = 13, Opacity = 0.85, Margin = new Thickness(6, 0, 0, 0), Effect = shadow });
        stack.Children.Add(new TextBlock
        {
            Text = HideSeconds ? "16" : "16:42", Foreground = white, FontFamily = timerFont, FontWeight = FontWeight.Light, FontSize = 84,
            Effect = shadow, HorizontalAlignment = HorizontalAlignment.Left,
        });
        var track = new Border { Height = 3, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.Parse("#40FFFFFF")), Margin = new Thickness(8, 0, 60, 0) };
        track.Child = new Border { Height = 3, Width = 64, CornerRadius = new CornerRadius(2), Background = white, HorizontalAlignment = HorizontalAlignment.Left };
        stack.Children.Add(track);
        return stack;
    }
}
