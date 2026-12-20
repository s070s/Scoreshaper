using CommunityToolkit.Mvvm.ComponentModel;

namespace GuitarProWizard.App.ViewModels;

/// <summary>The pages of All settings, in the order of the navigation list (the position is MainViewModel.SelectedSettingsTab).</summary>
public static class SettingsPages
{
    public const int SongsAndFiles = 0;
    public const int Split = 1;
    public const int Repeats = 2;
    public const int Tracks = 3;
    public const int Pitch = 4;
    public const int Notation = 5;
    public const int Output = 6;
    public const int Library = 7;
    public const int Look = 8;
    public const int MidiInput = 9;
    public const int EditorKeys = 10;
    public const int Sound = 11;
}

/// <summary>One track of the first song, as a tick box of the Tracks page. Ticking it changes the Keep tracks rule.</summary>
public sealed partial class SongTrackTick(int number, string name, string family) : ObservableObject
{
    /// <summary>Track number in the song, from 1.</summary>
    public int Number => number;

    public string Name => name;

    /// <summary>"1  Distortion Guitar (Guitars)".</summary>
    public string Text => $"{number}  {name} ({family})";

    /// <summary>A screen reader reads a list entry by this text, not by the class name.</summary>
    public override string ToString() => Text;

    [ObservableProperty]
    private bool isTicked;
}

/// <summary>One tuning or key found in the songs, as a tick box in a filter's drop-down. Ticking it adds it to the filter text.</summary>
public sealed partial class FilterChoice(string text) : ObservableObject
{
    public string Text => text;

    /// <summary>A screen reader reads a list entry by this text, not by the class name.</summary>
    public override string ToString() => Text;

    [ObservableProperty]
    private bool isTicked;
}
