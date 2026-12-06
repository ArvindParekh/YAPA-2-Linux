using System;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace YAPA.Avalonia.Graph;

public partial class GraphView : UserControl
{
    /// <summary>This week's bar is full strength; the rest a little quieter.</summary>
    public static readonly IValueConverter CurrentOpacity = new FuncValueConverter<bool, double>(current => current ? 1 : 0.55);

    private GraphViewModel? _vm;

    public GraphView()
    {
        InitializeComponent();
        var canvas = Canvas;
        canvas.SizeChanged += (_, e) => Side.MaxHeight = Math.Max(120, e.NewSize.Height - 28);
        canvas.Opened += node => _vm?.OpenCommand.Execute(node);
        canvas.ReplayProgress += (date, minutes, pomodoros, projects) =>
        {
            if (_vm == null) return;
            _vm.IsReplaying = date != null || canvas.Replaying;
            if (date is { } d) _vm.ShowReplay(d, minutes, pomodoros, projects);
            else _vm.EndReplay();
        };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _vm = DataContext as GraphViewModel;
    }

    private void OnPlayClick(object? sender, RoutedEventArgs e)
    {
        if (_vm == null) return;
        if (Canvas.Replaying)
        {
            Canvas.StopReplay();
            _vm.IsReplaying = false;
        }
        else
        {
            _vm.Search = null;
            Canvas.Play();
            _vm.IsReplaying = Canvas.Replaying;
        }
    }

    private void OnZoomIn(object? sender, RoutedEventArgs e) => Canvas.ZoomBy(1.4);

    private void OnZoomOut(object? sender, RoutedEventArgs e) => Canvas.ZoomBy(1 / 1.4);

    private void OnFit(object? sender, RoutedEventArgs e) => Canvas.Fit();

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        if (e.Source is TextBox)
        {
            // Enter in the search box: go to what it found.
            if (e.Key == Key.Enter) { Canvas.FitLit(); e.Handled = true; }
            if (e.Key != Key.Escape) return;
        }
        switch (e.Key)
        {
            case Key.F: Canvas.Fit(); break;
            case Key.OemPlus or Key.Add: Canvas.ZoomBy(1.4); break;
            case Key.OemMinus or Key.Subtract: Canvas.ZoomBy(1 / 1.4); break;
            case Key.Escape when _vm != null:
                if (!string.IsNullOrEmpty(_vm.Search)) _vm.Search = null;
                else _vm.Selected = null;
                Canvas.Focus();
                break;
            default: return;
        }
        e.Handled = true;
    }
}
