using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.App.ViewModels;

/// <summary>A row of the files panel's tree: a group or a song. The tree binds its IsExpanded.</summary>
public abstract partial class FileNode : ObservableObject
{
    [ObservableProperty]
    private bool isExpanded = true;
}

/// <summary>A group of the tree ("Your songs", "From audio" inside it, "Made by ScoreShaper", "Recent"): songs and other groups.</summary>
public sealed class FileGroup(string name) : FileNode
{
    public string Name { get; } = name;

    public ObservableCollection<FileNode> Items { get; } = [];
}

/// <summary>A song file of the tree; Path is its full path (the tooltip). <paramref name="toCheck"/> is how many notes of a song made from audio are still to check.</summary>
public sealed class SongEntry(string path, bool isPinned, int toCheck = 0) : FileNode
{
    public string Path { get; } = path;

    public string Name { get; } = System.IO.Path.GetFileName(path);

    public bool IsPinned { get; } = isPinned;

    /// <summary>"12 to check" beside the name; "" when the song has nothing to check.</summary>
    public string ToCheckText { get; } = AudioReviewText.FilesLabel(toCheck);

    public bool HasToCheck => ToCheckText.Length > 0;

    public string PinText => IsPinned ? "Unpin" : "Pin to top";
}
