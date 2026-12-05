using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using YAPA.Avalonia.Specifics;
using YAPA.Avalonia.Themes;

namespace YAPA.Avalonia.Windows;

public partial class TimerContextMenu : ContextMenu
{
    public TimerContextMenu() => InitializeComponent();

    // Avalonia finds control themes by exact type. Without this the subclass gets
    // no ContextMenu template, so it "opens" as an empty, unmeasured popup that
    // never appears on screen.
    protected override Type StyleKeyOverride => typeof(ContextMenu);

    private void OnNextThemeClick(object? sender, RoutedEventArgs e)
    {
        var themes = App.Bootstrapper!.Resolve<AvaloniaThemeSettings>();
        themes.Choose(TimerThemes.Next(themes.Theme));
    }

    private void OnThemesClick(object? sender, RoutedEventArgs e)
        => App.Bootstrapper!.Resolve<YAPA.Avalonia.Services.AppNavigator>().ShowSettings(YAPA.Avalonia.Services.SettingsPage.Appearance);
}
