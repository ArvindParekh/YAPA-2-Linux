using System;
using Avalonia;
using Avalonia.Media;

namespace YAPA.Avalonia.Themes.Controls;

/// <summary>Base for the faces' progress drawings: a fraction, a track and a fill, all re-rendering on change.</summary>
public abstract class Gauge : global::Avalonia.Controls.Control
{
    public static readonly StyledProperty<double> ProgressProperty = AvaloniaProperty.Register<Gauge, double>(nameof(Progress));
    public static readonly StyledProperty<IBrush?> TrackProperty = AvaloniaProperty.Register<Gauge, IBrush?>(nameof(Track));
    public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<Gauge, IBrush?>(nameof(Fill));

    static Gauge() => AffectsRender<Gauge>(ProgressProperty, TrackProperty, FillProperty);

    public double Progress { get => GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }
    public IBrush? Track { get => GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }

    protected double Fraction => Math.Clamp(double.IsNaN(Progress) ? 0 : Progress, 0, 1);
}

/// <summary>
/// The Ring face's dial: a solid arc, sixty ticks (every fifth longer) or a ring of dots, filling
/// clockwise from twelve.
/// </summary>
public sealed class Dial : Gauge
{
    public static readonly StyledProperty<double> ThicknessProperty = AvaloniaProperty.Register<Dial, double>(nameof(Thickness), 6);
    public static readonly StyledProperty<RingStyle> StyleKindProperty = AvaloniaProperty.Register<Dial, RingStyle>(nameof(StyleKind));

    static Dial() => AffectsRender<Dial>(ThicknessProperty, StyleKindProperty);

    public double Thickness { get => GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }
    public RingStyle StyleKind { get => GetValue(StyleKindProperty); set => SetValue(StyleKindProperty, value); }

    public override void Render(DrawingContext context)
    {
        var size = Math.Min(Bounds.Width, Bounds.Height);
        if (size <= 0) return;
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var t = Thickness;
        switch (StyleKind)
        {
            case RingStyle.Ticks: Ticks(context, center, size / 2, t); break;
            case RingStyle.Dots: Dots(context, center, size / 2, t); break;
            default: Solid(context, center, size / 2 - t / 2, t); break;
        }
    }

    private void Solid(DrawingContext context, Point c, double r, double t)
    {
        if (Track != null) context.DrawEllipse(null, new Pen(Track, t), c, r, r);
        var f = Fraction;
        if (f <= 0 || Fill == null) return;
        var pen = new Pen(Fill, t, lineCap: PenLineCap.Round);
        if (f >= 0.999) { context.DrawEllipse(null, pen, c, r, r); return; }
        var end = Angle(f);
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(new Point(c.X, c.Y - r), false);
            g.ArcTo(new Point(c.X + r * Math.Cos(end), c.Y + r * Math.Sin(end)), new Size(r, r), 0, f > 0.5, SweepDirection.Clockwise);
            g.EndFigure(false);
        }
        context.DrawGeometry(null, pen, geometry);
    }

    private void Ticks(DrawingContext context, Point c, double r, double t)
    {
        const int count = 60;
        var lit = (int)Math.Round(Fraction * count);
        for (var i = 0; i < count; i++)
        {
            var brush = i < lit ? Fill : Track;
            if (brush == null) continue;
            var major = i % 5 == 0;
            var length = major ? t * 2.2 : t * 1.3;
            var a = Angle(i / (double)count);
            var outer = new Point(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a));
            var inner = new Point(c.X + (r - length) * Math.Cos(a), c.Y + (r - length) * Math.Sin(a));
            context.DrawLine(new Pen(brush, major ? 1.8 : 1.2, lineCap: PenLineCap.Round), inner, outer);
        }
    }

    private void Dots(DrawingContext context, Point c, double r, double t)
    {
        const int count = 40;
        var lit = Fraction * count;
        var dot = t / 2;
        for (var i = 0; i < count; i++)
        {
            var on = i < Math.Floor(lit);
            var brush = on ? Fill : Track;
            if (brush == null) continue;
            var a = Angle(i / (double)count);
            var p = new Point(c.X + (r - dot) * Math.Cos(a), c.Y + (r - dot) * Math.Sin(a));
            var size = on ? dot : dot * 0.7;
            context.DrawEllipse(brush, null, p, size, size);
        }
    }

    /// <summary>Clockwise from twelve o'clock, in radians.</summary>
    private static double Angle(double fraction) => (fraction * 360 - 90) * Math.PI / 180;
}

/// <summary>The Blocks face's row: the interval in equal segments, the current one partly filled.</summary>
public sealed class Segments : Gauge
{
    public static readonly StyledProperty<int> CountProperty = AvaloniaProperty.Register<Segments, int>(nameof(Count), 10);
    public static readonly StyledProperty<double> GapProperty = AvaloniaProperty.Register<Segments, double>(nameof(Gap), 4);
    public static readonly StyledProperty<double> RadiusProperty = AvaloniaProperty.Register<Segments, double>(nameof(Radius), 4);

    static Segments() => AffectsRender<Segments>(CountProperty, GapProperty, RadiusProperty);

    public int Count { get => GetValue(CountProperty); set => SetValue(CountProperty, value); }
    public double Gap { get => GetValue(GapProperty); set => SetValue(GapProperty, value); }
    public double Radius { get => GetValue(RadiusProperty); set => SetValue(RadiusProperty, value); }

    public override void Render(DrawingContext context)
    {
        var n = Math.Max(1, Count);
        var w = (Bounds.Width - Gap * (n - 1)) / n;
        var h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        var filled = Fraction * n;
        for (var i = 0; i < n; i++)
        {
            var rect = new Rect(i * (w + Gap), 0, w, h);
            if (Track != null) context.DrawRectangle(Track, null, new RoundedRect(rect, Radius));
            var part = Math.Clamp(filled - i, 0, 1);
            if (part <= 0 || Fill == null) continue;
            using (context.PushClip(new RoundedRect(rect, Radius)))
                context.DrawRectangle(Fill, null, new Rect(rect.X, 0, w * part, h));
        }
    }
}

/// <summary>
/// Progress as a wash from the left inside a rounded shape (the Capsule and the Strip). Clipped to
/// the shape, so the leading edge stays straight and the corners stay round at any fraction.
/// </summary>
public sealed class Wash : Gauge
{
    public static readonly StyledProperty<double> RadiusProperty = AvaloniaProperty.Register<Wash, double>(nameof(Radius));

    static Wash() => AffectsRender<Wash>(RadiusProperty);

    public double Radius { get => GetValue(RadiusProperty); set => SetValue(RadiusProperty, value); }

    public override void Render(DrawingContext context)
    {
        var f = Fraction;
        if (f <= 0 || Fill == null || Bounds.Width <= 0) return;
        var shape = new RoundedRect(new Rect(Bounds.Size), Radius);
        using (context.PushClip(shape))
            context.DrawRectangle(Fill, null, new Rect(0, 0, Bounds.Width * f, Bounds.Height));
    }
}

/// <summary>Where a pomodoro sits in its cycle: a dot for each, the done ones filled, the current one ringed.</summary>
public sealed class Pips : global::Avalonia.Controls.Control
{
    public static readonly StyledProperty<int> CountProperty = AvaloniaProperty.Register<Pips, int>(nameof(Count), 4);
    public static readonly StyledProperty<int> ValueProperty = AvaloniaProperty.Register<Pips, int>(nameof(Value));
    public static readonly StyledProperty<IBrush?> OnProperty = AvaloniaProperty.Register<Pips, IBrush?>(nameof(On));
    public static readonly StyledProperty<IBrush?> OffProperty = AvaloniaProperty.Register<Pips, IBrush?>(nameof(Off));
    public static readonly StyledProperty<double> SizeProperty = AvaloniaProperty.Register<Pips, double>(nameof(Size), 6);

    static Pips()
    {
        AffectsRender<Pips>(ValueProperty, OnProperty, OffProperty);
        AffectsMeasure<Pips>(CountProperty, SizeProperty);
    }

    public int Count { get => GetValue(CountProperty); set => SetValue(CountProperty, value); }
    /// <summary>The current pomodoro, from 1; 0 before the first.</summary>
    public int Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public IBrush? On { get => GetValue(OnProperty); set => SetValue(OnProperty, value); }
    public IBrush? Off { get => GetValue(OffProperty); set => SetValue(OffProperty, value); }
    public double Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    private double Gap => Size * 0.9;
    private int Shown => Math.Clamp(Count, 1, 12);

    protected override Size MeasureOverride(Size availableSize) => new(Shown * Size + (Shown - 1) * Gap, Size);

    public override void Render(DrawingContext context)
    {
        var r = Size / 2;
        for (var i = 0; i < Shown; i++)
        {
            var c = new Point(r + i * (Size + Gap), r);
            if (i < Value - 1 && On != null) context.DrawEllipse(On, null, c, r, r);
            else if (i == Value - 1 && On != null)
            {
                context.DrawEllipse(Off, null, c, r, r);
                context.DrawEllipse(null, new Pen(On, 1.4), c, r - 0.7, r - 0.7);
                context.DrawEllipse(On, null, c, r * 0.45, r * 0.45);
            }
            else if (Off != null) context.DrawEllipse(Off, null, c, r, r);
        }
    }
}
