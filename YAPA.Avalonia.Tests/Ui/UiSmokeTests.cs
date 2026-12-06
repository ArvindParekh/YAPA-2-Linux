using System;
using System.IO;
using System.Linq;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using YAPA.Avalonia.Bootstrap;
using YAPA.Avalonia.Hub;
using YAPA.Avalonia.Settings;
using YAPA.Avalonia.Windows;
using YAPA.Shared.Contracts;

namespace YAPA.Avalonia.Tests.Ui;

public static class HeadlessApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .WithInterFont()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>
/// Builds every window against an isolated profile on Avalonia's headless
/// platform with real Skia rendering. Catches XAML/binding/DI breakage that
/// only shows up at runtime. Set YAPA_UI_RENDER_DIR to also get PNGs of each
/// screen for visual review.
/// </summary>
[TestClass]
[DoNotParallelize]
public class UiSmokeTests
{
    private static HeadlessUnitTestSession? _session;

    [ClassInitialize]
    public static void Init(TestContext _)
    {
        // YAPA_HOME is already pointed at a sandbox by TestAssembly.
        _session = HeadlessUnitTestSession.StartNew(typeof(HeadlessApp));
        _session.Dispatch(() => { App.Bootstrapper = new AppBootstrapper(); }, CancellationToken.None).GetAwaiter().GetResult();
    }

    [ClassCleanup]
    public static void Cleanup()
    {
        _session?.Dispatch(() => App.Bootstrapper?.Dispose(), CancellationToken.None).GetAwaiter().GetResult();
        _session?.Dispose();
    }

    private static void OnUi(Action action) => _session!.Dispatch(action, CancellationToken.None).GetAwaiter().GetResult();

    private static void Render(TopLevel window, string name)
    {
        Dispatcher.UIThread.RunJobs();
        var frame = window.CaptureRenderedFrame();
        Assert.IsNotNull(frame, $"{name} did not render");
        if (Environment.GetEnvironmentVariable("YAPA_UI_RENDER_DIR") is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
            frame!.Save(Path.Combine(dir, name + ".png"));
        }
    }

    [TestMethod]
    public void Classic_timer_renders_in_every_phase() => OnUi(() =>
    {
        var engine = App.Bootstrapper!.Resolve<IPomodoroEngine>();
        var window = new MainWindow();
        window.Show();
        Render(window, "timer-classic-ready");
        engine.Start();
        Render(window, "timer-classic-work");
        engine.Pause();
        Render(window, "timer-classic-paused");
        engine.Stop();
        window.Close();
    });

    [TestMethod]
    public void Motivational_timer_renders() => OnUi(() =>
    {
        var window = new MotivationalWindow();
        window.Show();
        Render(window, "timer-motivational");
        window.Close();
    });

    [TestMethod]
    public void Studio_timer_renders_in_every_phase() => OnUi(() =>
    {
        var engine = App.Bootstrapper!.Resolve<IPomodoroEngine>();
        engine.Reset();
        var window = new ThemedTimerWindow();
        window.Show();
        Render(window, "timer-studio-ready");
        engine.Start();
        Render(window, "timer-studio-work");
        engine.Pause();
        Render(window, "timer-studio-paused");
        engine.Stop();
        window.Close();
    });

    [TestMethod]
    public void Every_theme_renders_on_the_live_timer() => OnUi(() =>
    {
        var engine = App.Bootstrapper!.Resolve<IPomodoroEngine>();
        var themes = App.Bootstrapper!.Resolve<YAPA.Avalonia.Specifics.AvaloniaThemeSettings>();
        engine.Reset();
        engine.Start();
        var window = new ThemedTimerWindow();
        window.Show();
        try
        {
            foreach (var theme in YAPA.Avalonia.Themes.TimerThemes.All)
            {
                if (!theme.IsThemed) continue;
                window.Wear(theme, theme.DefaultPalette);
                Render(window, "theme-live-" + theme.Key);
                Assert.IsTrue(window.Width > 100 && window.Height > 50, $"{theme.Name} sized {window.Width}x{window.Height}");
            }
        }
        finally
        {
            window.Close();
            engine.Stop();
            themes.ResetToDefaults();
        }
    });

    /// <summary>Every theme on one sheet, on a wallpaper: for looking at them side by side (YAPA_UI_RENDER_DIR).</summary>
    [TestMethod]
    public void Theme_contact_sheet_renders() => OnUi(() =>
    {
        var wrap = new WrapPanel { Margin = new Thickness(20) };
        foreach (var theme in YAPA.Avalonia.Themes.TimerThemes.All)
        {
            var tile = new StackPanel { Width = 300, Margin = new Thickness(10) };
            tile.Children.Add(new YAPA.Avalonia.Themes.ThemePreview
            {
                TimerTheme = theme, Height = 190, Note = theme.Key is "paper" or "dawn" or "serif" or "field" ? "Draft the essay intro" : "",
            });
            tile.Children.Add(new TextBlock { Text = theme.Name + "  ·  " + theme.LayoutName, Foreground = global::Avalonia.Media.Brushes.White, FontSize = 13 });
            wrap.Children.Add(tile);
        }
        var window = new Window
        {
            Width = 1680, Height = 1700, Content = wrap,
            Background = new global::Avalonia.Media.LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new global::Avalonia.Media.GradientStop(global::Avalonia.Media.Color.Parse("#FF2B3A55"), 0),
                    new global::Avalonia.Media.GradientStop(global::Avalonia.Media.Color.Parse("#FF5C3A5E"), 0.55),
                    new global::Avalonia.Media.GradientStop(global::Avalonia.Media.Color.Parse("#FFB7745A"), 1),
                },
            },
        };
        window.Show();
        Render(window, "theme-sheet");
        window.Close();
    });

    /// <summary>Every companion character in every state, on dark and light cards, at twice their size (YAPA_UI_RENDER_DIR).</summary>
    [TestMethod]
    public void Companion_contact_sheet_renders() => OnUi(() =>
    {
        static global::YAPA.Shared.Companion.CompanionInputs At(global::YAPA.Shared.Contracts.PomodoroPhase phase, double progress = 0.55,
            int done = 3, double hours = 220, int hour = 14, bool brk = false, bool alert = false, bool offRecord = false)
            => new(phase, brk, alert, progress, done, hours, offRecord, new DateTime(2026, 12, 5, hour, 10, 0), false);
        var scenes = new (string Name, global::YAPA.Shared.Companion.CompanionInputs Inputs, double Clock, bool Light)[]
        {
            ("Waiting", At(global::YAPA.Shared.Contracts.PomodoroPhase.NotStarted), 0.2, false),
            ("Focus", At(global::YAPA.Shared.Contracts.PomodoroPhase.Work), 0.2, false),
            ("Paused", At(global::YAPA.Shared.Contracts.PomodoroPhase.Pause), 0.2, false),
            ("Break", At(global::YAPA.Shared.Contracts.PomodoroPhase.Break, brk: true), 0.2, false),
            ("Ended", At(global::YAPA.Shared.Contracts.PomodoroPhase.WorkEnded, 1, alert: true), 0.119, false),
            ("Asleep", At(global::YAPA.Shared.Contracts.PomodoroPhase.NotStarted, hour: 23), 0.9, false),
            ("Off record", At(global::YAPA.Shared.Contracts.PomodoroPhase.Work, offRecord: true), 0.2, false),
            ("Light", At(global::YAPA.Shared.Contracts.PomodoroPhase.Work), 0.2, true),
            ("Flower", At(global::YAPA.Shared.Contracts.PomodoroPhase.NotStarted, hours: 500, done: 8), 0.2, false),
        };
        var grid = new StackPanel { Margin = new Thickness(12) };
        foreach (var art in global::YAPA.Avalonia.Companion.Art.CompanionArts.All)
        {
            var row = new StackPanel { Orientation = global::Avalonia.Layout.Orientation.Horizontal };
            row.Children.Add(new TextBlock { Text = art.Name, Width = 70, Foreground = global::Avalonia.Media.Brushes.White, FontSize = 14, VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Center });
            foreach (var (name, inputs, clock, light) in scenes)
            {
                var stage = new Panel { Width = 170, Height = 104 };
                stage.Children.Add(new Border
                {
                    Margin = new Thickness(0, 76, 0, 0), Height = 40, CornerRadius = new CornerRadius(14),
                    Background = global::Avalonia.Media.Brush.Parse(light ? "#FBFAF7" : "#151518"),
                });
                stage.Children.Add(new global::YAPA.Avalonia.Companion.CompanionView(7)
                {
                    Sample = inputs, SampleClock = clock, Character = art.Key,
                    Ink = global::Avalonia.Media.Brush.Parse(light ? "#232327" : "#EDEDEF"),
                    Lid = global::Avalonia.Media.Color.Parse(light ? "#FBFAF7" : "#151518"),
                    Accent = global::Avalonia.Media.Brush.Parse(light ? "#55555F" : "#E0E0E6"),
                    HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Left, VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Top,
                    Margin = new Thickness(6, 76 - global::YAPA.Avalonia.Companion.CompanionView.SeatFromTop, 0, 0),
                });
                var tile = new StackPanel { Margin = new Thickness(4) };
                tile.Children.Add(new Border
                {
                    Child = new Viewbox { Width = 255, Height = 156, Child = stage }, CornerRadius = new CornerRadius(12), ClipToBounds = true,
                    Background = global::Avalonia.Media.Brush.Parse(light ? "#D9DEE6" : "#3A3550"),
                });
                tile.Children.Add(new TextBlock { Text = name, Foreground = global::Avalonia.Media.Brushes.Gray, FontSize = 11 });
                row.Children.Add(tile);
            }
            grid.Children.Add(row);
        }
        var window = new Window { Width = 2440, Height = 1000, Content = grid, Background = global::Avalonia.Media.Brush.Parse("#1B1B20") };
        window.Show();
        Render(window, "companion-sheet");
        window.Close();
    });

    [TestMethod]
    public void Wrapped_opens_and_steps_through_its_cards() => OnUi(() =>
    {
        var vm = new YAPA.Avalonia.Wrapped.WrappedViewModel(App.Bootstrapper!.Resolve<YAPA.Avalonia.Journal.JournalService>());
        var window = new YAPA.Avalonia.Wrapped.WrappedWindow { DataContext = vm };
        window.Show();
        // The load finishes on this (the UI) thread: pump it rather than block it.
        var load = vm.LoadAsync();
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (!load.IsCompleted && waited.Elapsed < TimeSpan.FromSeconds(10))
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
        }
        Assert.IsTrue(load.IsCompletedSuccessfully, "Wrapped loaded");
        for (var i = 0; i < YAPA.Avalonia.Wrapped.WrappedViewModel.CardCount; i++)
        {
            Assert.AreEqual(i, vm.Card);
            Render(window, $"wrapped-{i + 1}");
            vm.Next();
            Dispatcher.UIThread.RunJobs();
        }
        Assert.IsTrue(vm.IsLast, "it stops on the last card");
        window.Close();
    });

    [TestMethod]
    public void Every_hub_page_renders() => OnUi(() =>
    {
        var window = new HubWindow { Width = 1100, Height = 760 };
        window.Show();
        window.ShowDay(null);
        Render(window, "hub-today");
        window.ShowWeek();
        Render(window, "hub-week");
        window.ShowInsights();
        Thread.Sleep(300); // statistics load off the UI thread
        Dispatcher.UIThread.RunJobs();
        Render(window, "hub-insights");
        window.ShowGraph();
        Assert.IsTrue(window.ShowsGraph);
        Thread.Sleep(300); // the graph loads off the UI thread
        Dispatcher.UIThread.RunJobs();
        Render(window, "hub-graph");
        foreach (var page in window.Pages)
        {
            window.SelectedPage = page;
            Assert.IsTrue(window.ShowsSettings);
            Render(window, "settings-" + page.Title.ToLowerInvariant());
        }
        window.Close();
    });

    [TestMethod]
    public void Command_bar_filters_actions_and_offers_asking() => OnUi(() =>
    {
        var vm = App.Bootstrapper!.Resolve<YAPA.Avalonia.Assistant.AssistantViewModel>();
        var window = new YAPA.Avalonia.Assistant.AssistantWindow();
        window.ShowNear(null);
        Dispatcher.UIThread.RunJobs();
        var list = window.FindControl<ItemsControl>("List")!;
        Render(window, "command-bar");

        vm.Input = "week";
        Dispatcher.UIThread.RunJobs();
        var rows = list.ItemsSource!.Cast<YAPA.Avalonia.Assistant.PaletteRow>().ToList();
        Assert.AreEqual("This week", rows[0].Title, "a word that names an action puts the action first");
        Assert.IsTrue(rows[0].IsSelected);

        vm.Input = "sett";
        Dispatcher.UIThread.RunJobs();
        Render(window, "command-bar-settings");
        vm.Input = "";
        window.Dismiss();
        Dispatcher.UIThread.RunJobs();
    });

    [TestMethod]
    public void Sounds_page_with_ambience_renders() => OnUi(() =>
    {
        var ambience = App.Bootstrapper!.Resolve<YAPA.Avalonia.Audio.Ambience.AmbienceSettings>();
        ambience.Sound = YAPA.Avalonia.Audio.Ambience.AmbientSound.SteadyRain;
        ambience.Ticking = true;
        var window = new HubWindow { Width = 1100, Height = 1500 };
        window.Show();
        window.ShowSettings(YAPA.Avalonia.Services.SettingsPage.Sounds);
        Render(window, "settings-sounds-ambience");
        window.Close();
        ambience.ResetToDefaults();
    });

    /// <summary>
    /// Drives every dropdown, switch, slider and number box on every settings page through
    /// the real controls and bindings, the way a user would. A binding feedback loop (like
    /// the one that crashed the app when choosing a background sound) recurses until the
    /// stack overflows; that can't be caught, so it takes the test run down. Loud and clear.
    /// </summary>
    [TestMethod]
    public void Every_settings_control_can_be_operated() => OnUi(() =>
    {
        var window = new HubWindow();
        window.Show();
        try
        {
            foreach (var page in window.Pages)
            {
                window.SelectedPage = page;
                Dispatcher.UIThread.RunJobs();

                var controls = window.GetVisualDescendants().ToList();
                foreach (var combo in controls.OfType<ComboBox>())
                {
                    var count = combo.ItemCount;
                    var original = combo.SelectedIndex;
                    for (var i = 0; i < count; i++)
                    {
                        combo.SelectedIndex = i;
                        Dispatcher.UIThread.RunJobs();
                    }
                    combo.SelectedIndex = original;
                    Dispatcher.UIThread.RunJobs();
                }

                foreach (var toggle in window.GetVisualDescendants().OfType<ToggleSwitch>().ToList())
                {
                    var original = toggle.IsChecked;
                    toggle.IsChecked = !original;
                    Dispatcher.UIThread.RunJobs();
                    toggle.IsChecked = original;
                    Dispatcher.UIThread.RunJobs();
                }

                foreach (var slider in window.GetVisualDescendants().OfType<Slider>().ToList())
                {
                    var original = slider.Value;
                    slider.Value = slider.Minimum;
                    slider.Value = slider.Maximum;
                    slider.Value = original;
                    Dispatcher.UIThread.RunJobs();
                }

                foreach (var number in window.GetVisualDescendants().OfType<NumericUpDown>().ToList())
                {
                    var original = number.Value;
                    number.Value = number.Maximum;
                    number.Value = number.Minimum;
                    number.Value = original;
                    Dispatcher.UIThread.RunJobs();
                }

                page.Reset();
                Dispatcher.UIThread.RunJobs();
            }

            // The specific crash: choosing a background sound.
            var ambience = App.Bootstrapper!.Resolve<YAPA.Avalonia.Audio.Ambience.AmbienceSettings>();
            window.ShowSettings(YAPA.Avalonia.Services.SettingsPage.Sounds);
            Dispatcher.UIThread.RunJobs();
            var picker = window.GetVisualDescendants().OfType<ComboBox>()
                .First(c => c.Items.Cast<object>().Any(o => o.ToString() == "Steady rain"));
            picker.SelectedIndex = 2;
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual(YAPA.Avalonia.Audio.Ambience.AmbientSound.SteadyRain, ambience.Sound);
            Assert.AreEqual(2, picker.SelectedIndex);
        }
        finally
        {
            window.Close();
        }
    });

    [TestMethod]
    public void Tray_toggle_restores_a_minimized_timer_in_one_click() => OnUi(() =>
    {
        // Regression: after Show Desktop / minimize the window still reported
        // IsVisible, so the first toggle hid it and only the second showed it.
        var navigator = App.Bootstrapper!.Resolve<YAPA.Avalonia.Services.AppNavigator>();
        navigator.ShowTimer();
        var window = navigator.TimerWindow!;
        window.WindowState = WindowState.Minimized;
        Dispatcher.UIThread.RunJobs();
        Assert.IsFalse(navigator.IsTimerShowing);

        navigator.ToggleTimerVisibility();
        Dispatcher.UIThread.RunJobs();
        Assert.IsTrue(navigator.IsTimerShowing);
        Assert.AreEqual(WindowState.Normal, window.WindowState);

        navigator.ToggleTimerVisibility();
        Assert.IsFalse(window.IsVisible);
    });

    [TestMethod]
    public void Right_click_opens_settings() => OnUi(() =>
    {
        var bs = App.Bootstrapper!;
        var engine = bs.Resolve<IPomodoroEngine>();
        engine.Reset();
        var window = new MainWindow();
        window.Show();
        Dispatcher.UIThread.RunJobs();

        // Right-click on the digits (wherever they are: the companion's room is above them).
        var digits = window.FindControl<TextBlock>("TimeLabel")!;
        var at = digits.TranslatePoint(new Point(digits.Bounds.Width / 2, digits.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, global::Avalonia.Input.MouseButton.Right);
        window.MouseUp(at, global::Avalonia.Input.MouseButton.Right);
        Dispatcher.UIThread.RunJobs();
        var navigator = bs.Resolve<YAPA.Avalonia.Services.AppNavigator>();
        Assert.IsTrue(navigator.HubForTests?.ShowsSettings == true, "right-click should open settings");
        navigator.HubForTests!.Close();
        Dispatcher.UIThread.RunJobs();

        // The ⋯ actions menu is a native popup, which the headless platform can't
        // create; it is exercised on a real X server instead.
        Assert.IsNotNull(window.FindControl<Button>("MenuButton"));
        window.Close();
    });

    [TestMethod]
    public void Actions_menu_gets_the_context_menu_template() => OnUi(() =>
    {
        // Regression: the ContextMenu subclass matched no control theme, so it
        // opened as an empty popup that never appeared.
        var menu = new TimerContextMenu();
        var host = new Window { Content = menu };
        host.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.IsNotNull(menu.Template, "TimerContextMenu must pick up the Fluent ContextMenu template");
        host.Close();
    });

    [TestMethod]
    public void L_takes_the_long_break_now() => OnUi(() =>
    {
        var engine = App.Bootstrapper!.Resolve<IPomodoroEngine>();
        engine.Reset();
        var window = new MainWindow();
        window.Show();
        window.KeyPress(global::Avalonia.Input.Key.L, global::Avalonia.Input.RawInputModifiers.None,
            global::Avalonia.Input.PhysicalKey.L, "l");
        Assert.AreEqual(PomodoroPhase.Break, engine.Phase);
        Assert.IsTrue(engine.IsLongBreak);
        Render(window, "timer-classic-long-break");
        engine.Reset();
        window.Close();
    });

    [TestMethod]
    public void Keyboard_space_toggles_the_timer() => OnUi(() =>
    {
        var engine = App.Bootstrapper!.Resolve<IPomodoroEngine>();
        var window = new MainWindow();
        window.Show();
        window.KeyPress(global::Avalonia.Input.Key.Space, global::Avalonia.Input.RawInputModifiers.None,
            global::Avalonia.Input.PhysicalKey.Space, " ");
        Assert.AreEqual(PomodoroPhase.Work, engine.Phase);
        window.KeyPress(global::Avalonia.Input.Key.Space, global::Avalonia.Input.RawInputModifiers.None,
            global::Avalonia.Input.PhysicalKey.Space, " ");
        Assert.AreEqual(PomodoroPhase.Pause, engine.Phase);
        window.KeyPress(global::Avalonia.Input.Key.Escape, global::Avalonia.Input.RawInputModifiers.None,
            global::Avalonia.Input.PhysicalKey.Escape, null);
        Assert.AreEqual(PomodoroPhase.NotStarted, engine.Phase);
        window.Close();
    });
}
