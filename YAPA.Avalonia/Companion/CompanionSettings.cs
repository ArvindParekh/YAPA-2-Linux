using System;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using YAPA.Shared.Contracts;

namespace YAPA.Avalonia.Companion;

public enum CompanionSide { Left, Right }

/// <summary>The companion on the timer: whether it's there, its name, which end it sits on.</summary>
public sealed class CompanionSettings : IPluginSettings, INotifyPropertyChanged
{
    public const string DefaultName = "Pip";
    public const int MaxNameLength = 24;

    private readonly ISettingsForComponent _s;

    public CompanionSettings(ISettings settings) => _s = settings.GetSettingsForComponent("Companion");

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set<T>(T value, [CallerMemberName] string name = "")
    {
        _s.Update(name, value!);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public bool Enabled
    {
        get => _s.Get(nameof(Enabled), true);
        set => Set(value);
    }

    public string Name
    {
        get => Clean(_s.Get(nameof(Name), DefaultName)) is { Length: > 0 } name ? name : DefaultName;
        set => Set(Clean(value) is { Length: > 0 } name ? name : DefaultName);
    }

    /// <summary>Which character it is: a key of <see cref="Art.CompanionArts"/> (line, cat, dog, eyes, sprout).</summary>
    public string Character
    {
        get => Art.CompanionArts.Find(_s.Get(nameof(Character), Art.CompanionArts.DefaultKey)).Key;
        set => Set(Art.CompanionArts.Find(value).Key);
    }

    public CompanionSide Side
    {
        get => _s.Get(nameof(Side), CompanionSide.Left);
        set => Set(value);
    }

    /// <summary>One line, no control characters, not too long for a label.</summary>
    private static string Clean(string? name)
    {
        var text = new string((name ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        return text.Length > MaxNameLength ? text[..MaxNameLength].TrimEnd() : text;
    }

    public void DeferChanges() => _s.DeferChanges();

    public void ResetToDefaults()
    {
        Enabled = true;
        Name = DefaultName;
        Character = Art.CompanionArts.DefaultKey;
        Side = CompanionSide.Left;
    }
}
