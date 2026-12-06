using System;
using System.Globalization;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace YAPA.Avalonia.Wrapped;

public partial class WrappedWindow : Window
{
    /// <summary>Whether the card shown is the one in the parameter.</summary>
    public static readonly IValueConverter Is = new FuncValueConverter<int, object?, bool>((card, index) =>
        index != null && card == int.Parse(index.ToString()!, CultureInfo.InvariantCulture));

    public static readonly IValueConverter BarFill = new FuncValueConverter<double, IBrush>(seen =>
        new SolidColorBrush(seen > 0 ? Colors.White : Color.FromArgb(70, 255, 255, 255)));

    public static readonly IValueConverter DayFill = new FuncValueConverter<WrappedCalendarDay, IBrush>(day =>
        day == null ? Brushes.Transparent
        : day.Streak ? new SolidColorBrush(Color.Parse("#FF3DD6A3"))
        : day.Active ? new SolidColorBrush(Color.FromArgb(70, 61, 214, 163))
        : new SolidColorBrush(Color.FromArgb(18, 255, 255, 255)));

    public static readonly IValueConverter DayInk = new FuncValueConverter<WrappedCalendarDay, IBrush>(day =>
        day is { Streak: true } ? new SolidColorBrush(Color.Parse("#FF07140F")) : new SolidColorBrush(Color.FromArgb((byte)(day is { Active: true } ? 230 : 110), 255, 255, 255)));

    /// <summary>The size images are saved at: a phone screen's 1080 × 1920.</summary>
    private const double ExportScale = 1080.0 / 400;

    public WrappedWindow()
    {
        InitializeComponent();
    }

    private WrappedViewModel? Vm => DataContext as WrappedViewModel;

    private void OnCardPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Vm == null || e.Source is Button || (e.Source as Visual)?.FindAncestorOfType<Button>() != null) return;
        // The left third goes back; the rest forward, as stories do.
        if (e.GetPosition(Cards).X < Cards.Bounds.Width / 3) Vm.Previous();
        else Vm.Next();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Vm == null) return;
        switch (e.Key)
        {
            case Key.Right or Key.Space or Key.Enter: Vm.Next(); break;
            case Key.Left or Key.Back: Vm.Previous(); break;
            case Key.Escape: Close(); break;
            default: return;
        }
        e.Handled = true;
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();

    /// <summary>
    /// Each card as a 1080 × 1920 image in Pictures/YAPA Wrapped/(period): drawn one by one, without the
    /// controls on top and with their content already in place.
    /// </summary>
    private async void OnSave(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { Choice: { } choice } vm) return;
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        if (string.IsNullOrEmpty(pictures)) pictures = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures");
        var folder = Path.Combine(pictures, "YAPA Wrapped", choice.Label.Replace(" so far", "", StringComparison.Ordinal) + (choice.Period.IsYear ? "" : " " + choice.Period.Start.Year));
        var current = vm.Card;
        SaveButton.IsVisible = false;
        Cards.Classes.Add("export");
        try
        {
            Directory.CreateDirectory(folder);
            for (var i = 0; i < WrappedViewModel.CardCount; i++)
            {
                vm.Card = i;
                // Let the card's content finish rising in before it's drawn.
                await System.Threading.Tasks.Task.Delay(600);
                Dispatcher.UIThread.RunJobs();
                Cards.UpdateLayout();
                using var bitmap = new RenderTargetBitmap(new PixelSize(1080, 1920), new Vector(96 * ExportScale, 96 * ExportScale));
                bitmap.Render(Cards);
                bitmap.Save(Path.Combine(folder, $"{i + 1:00}.png"));
            }
            vm.SavedTo = "Saved to " + folder.Replace(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "~", StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            vm.SavedTo = "Couldn't save: " + ex.Message;
        }
        finally
        {
            SaveButton.IsVisible = true;
            Cards.Classes.Remove("export");
            vm.Card = current;
        }
    }
}
