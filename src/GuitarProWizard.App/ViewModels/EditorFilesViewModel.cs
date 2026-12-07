using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>The Editor's files panel: the search box and the tree of recent songs, your songs (with "From audio") and the songs made by ScoreShaper.</summary>
public sealed partial class EditorFilesViewModel : ObservableObject
{
    private readonly Func<(string SongsFolder, string SaveFolder)> folders;
    private readonly Func<EditorSettings> editorSettings;
    private readonly Action<string> openSong;
    private readonly Action saveSettings;
    private EditorFileLists lists = EditorFileLists.Empty;

    /// <param name="openSong">Opens the song in the Editor.</param>
    /// <param name="saveSettings">Saves the settings (the recent list lives in them).</param>
    public EditorFilesViewModel(Func<(string SongsFolder, string SaveFolder)> folders, Func<EditorSettings> editorSettings, Action<string> openSong, Action saveSettings)
    {
        this.folders = folders;
        this.editorSettings = editorSettings;
        this.openSong = openSong;
        this.saveSettings = saveSettings;
    }

    public ObservableCollection<FileNode> Groups { get; } = [];

    [ObservableProperty]
    private string searchText = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoGroups))]
    private bool hasGroups;

    [ObservableProperty]
    private bool hasRecent;

    public bool HasNoGroups => !HasGroups;

    /// <summary>Looks at the folders again (off the window's thread) and shows the tree.</summary>
    public async Task RefreshAsync()
    {
        var (songsFolder, saveFolder) = folders();
        lists = await Task.Run(() => EditorFiles.Scan(FolderPaths.Clean(songsFolder), FolderPaths.Clean(saveFolder)));
        Rebuild();
    }

    /// <summary>Shows the Recent group again after a song was opened.</summary>
    public void ShowRecent() => Rebuild();

    public void Open(SongEntry song) => openSong(song.Path);

    public void TogglePin(SongEntry song)
    {
        RecentSongs.SetPinned(editorSettings(), song.Path, !song.IsPinned);
        saveSettings();
        Rebuild();
    }

    [RelayCommand]
    private void ClearRecent()
    {
        RecentSongs.Clear(editorSettings());
        saveSettings();
        Rebuild();
    }

    partial void OnSearchTextChanged(string value) => Rebuild();

    private void Rebuild()
    {
        var editor = editorSettings();
        var recent = new FileGroup("Recent");
        foreach (string path in EditorFiles.Filter(RecentSongs.Ordered(editor).Where(File.Exists), SearchText))
        {
            recent.Items.Add(new SongEntry(path, RecentSongs.IsPinned(editor, path), AudioCheckFile.CountToCheck(path)));
        }

        var yourSongs = Group("Your songs", lists.YourSongs);
        var fromAudio = Group("From audio", lists.FromAudio, countsNotesToCheck: true);
        if (fromAudio.Items.Count > 0)
        {
            yourSongs.Items.Add(fromAudio);
        }

        Groups.Clear();
        foreach (var group in new[] { recent, yourSongs, Group("Made by ScoreShaper", lists.MadeByScoreShaper) }.Where(group => group.Items.Count > 0))
        {
            Groups.Add(group);
        }

        HasGroups = Groups.Count > 0;
        HasRecent = editor.RecentSongs.Count > 0;
    }

    /// <param name="countsNotesToCheck">Reads each song's check entry for the "N to check" label (only the songs made from audio have one).</param>
    private FileGroup Group(string name, IEnumerable<string> paths, bool countsNotesToCheck = false)
    {
        var editor = editorSettings();
        var group = new FileGroup(name);
        foreach (string path in EditorFiles.Filter(paths, SearchText))
        {
            int toCheck = countsNotesToCheck ? AudioCheckFile.CountToCheck(path) : 0;
            group.Items.Add(new SongEntry(path, RecentSongs.IsPinned(editor, path), toCheck));
        }

        return group;
    }
}
