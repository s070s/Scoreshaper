using System.Collections.ObjectModel;
using GuitarProWizard.Core.Editing;
using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Library;

namespace GuitarProWizard.App.ViewModels;

/// <summary>A row of the files panel's tree: a group or a song. The tree binds its IsExpanded.</summary>
public abstract partial class FileNode : ObservableObject
{
    [ObservableProperty]
    private bool isExpanded = true;

    /// <summary>Whether the tree has this row selected (the tree row binds it, so a rebuilt tree can select the row again).</summary>
    [ObservableProperty]
    private bool isSelected;

    /// <summary>What a screen reader calls the row.</summary>
    public abstract string SpokenName { get; }

    /// <summary>A song row has a menu of its own; a group has none.</summary>
    public bool IsSong => this is SongEntry;
}

/// <summary>A group of the tree ("Your songs", "From audio" inside it, "Made by ScoreShaper", "Recent"): songs and other groups.</summary>
public sealed class FileGroup(string name) : FileNode
{
    public string Name { get; } = name;

    public override string SpokenName => Name;

    public ObservableCollection<FileNode> Items { get; } = new RowCollection<FileNode>();
}

/// <summary>A song file of the tree; Path is its full path (the tooltip). <paramref name="toCheck"/> is how many notes of a song made from audio are still to check. The pin and the check count change in place.</summary>
public sealed partial class SongEntry : FileNode
{
    public SongEntry(string path, bool isPinned, int toCheck = 0, string folderHint = "")
    {
        this.folderHint = folderHint;
        Path = path;
        Name = System.IO.Path.GetFileName(path);
        this.isPinned = isPinned;
        this.toCheck = toCheck;
    }

    public string Path { get; }

    public string Name { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PinText))]
    [NotifyPropertyChangedFor(nameof(SpokenName))]
    private bool isPinned;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToCheckText))]
    [NotifyPropertyChangedFor(nameof(HasToCheck))]
    [NotifyPropertyChangedFor(nameof(SpokenName))]
    private int toCheck;

    // The end of the folder path, only while another song of the group has the same file name.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFolderHint))]
    [NotifyPropertyChangedFor(nameof(SpokenName))]
    private string folderHint;

    public bool HasFolderHint => FolderHint.Length > 0;

    /// <summary>"12 to check" beside the name; "" when the song has nothing to check.</summary>
    public string ToCheckText => AudioReviewText.FilesLabel(ToCheck);

    public bool HasToCheck => ToCheckText.Length > 0;

    public string PinText => IsPinned ? "Unpin" : "Pin to top";

    public override string SpokenName => FilesRowText.Spoken(Name, IsPinned, ToCheckText, FolderHint);
}
