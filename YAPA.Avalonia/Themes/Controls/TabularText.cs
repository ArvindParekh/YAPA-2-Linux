using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Media;

namespace YAPA.Avalonia.Themes.Controls;

/// <summary>
/// The time, with every digit in a cell of the same width, whatever the font. Not every theme's
/// font has tabular figures (Instrument Serif doesn't), and proportional digits make a counting
/// clock shuffle sideways every second. Colons and signs keep their own width, so nothing gapes.
/// </summary>
public sealed class TabularText : global::Avalonia.Controls.Control
{
    public static readonly StyledProperty<string> TextProperty = AvaloniaProperty.Register<TabularText, string>(nameof(Text), "");
    public static readonly StyledProperty<FontFamily> FontFamilyProperty = AvaloniaProperty.Register<TabularText, FontFamily>(nameof(FontFamily), FontFamily.Default);
    public static readonly StyledProperty<double> FontSizeProperty = AvaloniaProperty.Register<TabularText, double>(nameof(FontSize), 48);
    public static readonly StyledProperty<FontWeight> FontWeightProperty = AvaloniaProperty.Register<TabularText, FontWeight>(nameof(FontWeight), FontWeight.Normal);
    public static readonly StyledProperty<FontStyle> FontStyleProperty = AvaloniaProperty.Register<TabularText, FontStyle>(nameof(FontStyle), FontStyle.Normal);
    public static readonly StyledProperty<IBrush?> ForegroundProperty = AvaloniaProperty.Register<TabularText, IBrush?>(nameof(Foreground), Brushes.White);
    public static readonly StyledProperty<double> SpacingProperty = AvaloniaProperty.Register<TabularText, double>(nameof(Spacing));

    static TabularText()
    {
        AffectsMeasure<TabularText>(TextProperty, FontFamilyProperty, FontSizeProperty, FontWeightProperty, FontStyleProperty, SpacingProperty);
        AffectsRender<TabularText>(ForegroundProperty);
    }

    public string Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public FontFamily FontFamily { get => GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }
    public double FontSize { get => GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
    public FontWeight FontWeight { get => GetValue(FontWeightProperty); set => SetValue(FontWeightProperty, value); }
    public FontStyle FontStyle { get => GetValue(FontStyleProperty); set => SetValue(FontStyleProperty, value); }
    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    /// <summary>Extra room between characters (negative tightens), in pixels at this size.</summary>
    public double Spacing { get => GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }

    // Glyph measurements for the current font, rebuilt when it changes.
    private readonly Dictionary<char, FormattedText> _glyphs = [];
    private double _cell;
    private double _height;
    private double _baseline;
    private string _fontKey = "";

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ForegroundProperty) _glyphs.Clear();
    }

    private Typeface Face => new(FontFamily, FontStyle, FontWeight);

    private void EnsureFont()
    {
        var key = $"{FontFamily}|{FontStyle}|{FontWeight}|{FontSize}";
        if (key == _fontKey) return;
        _fontKey = key;
        _glyphs.Clear();
        _cell = 0;
        for (var c = '0'; c <= '9'; c++) _cell = Math.Max(_cell, Glyph(c).WidthIncludingTrailingWhitespace);
        var probe = Glyph('0');
        _height = probe.Height;
        _baseline = probe.Baseline;
    }

    private FormattedText Glyph(char c)
    {
        if (_glyphs.TryGetValue(c, out var t)) return t;
        t = new FormattedText(c.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, FontSize, Foreground);
        _glyphs[c] = t;
        return t;
    }

    private double Advance(char c) => char.IsDigit(c) ? _cell : Glyph(c).WidthIncludingTrailingWhitespace;

    protected override Size MeasureOverride(Size availableSize)
    {
        EnsureFont();
        var text = Text ?? "";
        var width = 0.0;
        for (var i = 0; i < text.Length; i++) width += Advance(text[i]) + (i < text.Length - 1 ? Spacing : 0);
        return new Size(Math.Max(0, width), _height);
    }

    public override void Render(DrawingContext context)
    {
        EnsureFont();
        var text = Text ?? "";
        var x = 0.0;
        foreach (var c in text)
        {
            var glyph = Glyph(c);
            var advance = Advance(c);
            // Digits sit in the middle of their cell; everything else at its own start.
            var left = char.IsDigit(c) ? x + (advance - glyph.WidthIncludingTrailingWhitespace) / 2 : x;
            context.DrawText(glyph, new Point(left, _baseline - glyph.Baseline));
            x += advance + Spacing;
        }
    }
}
