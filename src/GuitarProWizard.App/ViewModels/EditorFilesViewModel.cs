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
    private static readonly TimeSpan SearchPause = TimeSpan.FromMilliseconds(150);

    private EditorFileLists lists = EditorFileLists.Empty;
    private Dictionary<string, FileFacts> facts = [];
    private int searchKeyCount;

    // A slow folder can be read for longer than the one chosen after it: only the newest reading is shown.
    private readonly LatestOpen latestRefresh = new();

    /// <summary>What reading a song file told: whether it is there and how many notes of it are still to check. Read once per refresh, not per key typed.</summary>
    private sealed record FileFacts(bool Exists, int ToCheck);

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

    /// <summary>Looks at the folders and the song files again (off the window's thread) and shows the tree; the search only filters what this read.</summary>
    public async Task RefreshAsync()
    {
        int ticket = latestRefresh.Begin();
        var (songsFolder, saveFolder) = folders();
        var recentPaths = RecentSongs.Ordered(editorSettings()).ToList();
        var (scanned, read) = await Task.Run(() =>
        {
            var scan = EditorFiles.Scan(FolderPaths.Clean(songsFolder), FolderPaths.Clean(saveFolder));
            var read = new Dictionary<string, FileFacts>();
            foreach (string path in recentPaths.Concat(scan.FromAudio))
            {
                read[path] = ReadFacts(path);
            }

            return (scan, read);
        });
        if (!latestRefresh.IsLatest(ticket))
        {
            return;
        }

        lists = scanned;
        facts = read;
        Rebuild();
    }

    private static FileFacts ReadFacts(string path) => File.Exists(path) ? new FileFacts(true, AudioCheckFile.CountToCheck(path)) : new FileFacts(false, 0);

    /// <summary>The facts of a song read at the last refresh; a song that came after it (just opened or saved) is read now.</summary>
    private FileFacts FactsOf(string path)
    {
        if (!facts.TryGetValue(path, out var known))
        {
            known = ReadFacts(path);
            facts[path] = known;
        }

        return known;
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

    partial void OnSearchTextChanged(string value) => _ = FilterAfterPauseAsync();

    /// <summary>Filters the tree when the typing has paused, so a word typed quickly is filtered once.</summary>
    private async Task FilterAfterPauseAsync()
    {
        int thisKey = ++searchKeyCount;
        await Task.Delay(SearchPause);
        if (thisKey == searchKeyCount)
        {
            Rebuild();
        }
    }

    /// <summary>
    /// Brings the tree to the songs and groups wanted now without throwing it away: a group or a song that is still wanted stays the same row (so a
    /// group the user closed stays closed, the scroll place stays and a pin changes only its icon), and the row that was selected is selected again.
    /// </summary>
    private void Rebuild()
    {
        var editor = editorSettings();
        var recent = new FileGroup("Recent");
        foreach (string path in EditorFiles.Filter(RecentSongs.Ordered(editor).Where(path => FactsOf(path).Exists), SearchText))
        {
            recent.Items.Add(new SongEntry(path, RecentSongs.IsPinned(editor, path), FactsOf(path).ToCheck));
        }

        var yourSongs = Group("Your songs", lists.YourSongs);
        var fromAudio = Group("From audio", lists.FromAudio, countsNotesToCheck: true);
        if (fromAudio.Items.Count > 0)
        {
            yourSongs.Items.Add(fromAudio);
        }

        var wanted = new[] { recent, yourSongs, Group("Made by ScoreShaper", lists.MadeByScoreShaper) }.Where(group => group.Items.Count > 0).Cast<FileNode>().ToList();
        var selected = SongsIn(Groups).FirstOrDefault(song => song.IsSelected);
        MergeNodes(Groups, wanted);
        SelectAgain(selected);

        HasGroups = Groups.Count > 0;
        HasRecent = editor.RecentSongs.Count > 0;
    }

    /// <summary>Groups are the same by name and merge their rows; songs are the same by path and take the new pin and check count.</summary>
    private static void MergeNodes(ObservableCollection<FileNode> shown, IReadOnlyList<FileNode> wanted) =>
        ListMerge.Sync(
            shown,
            wanted,
            KeyOf,
            (current, next) =>
            {
                if (current is FileGroup group && next is FileGroup nextGroup)
                {
                    MergeNodes(group.Items, nextGroup.Items);
                }
                else if (current is SongEntry song && next is SongEntry nextSong)
                {
                    song.IsPinned = nextSong.IsPinned;
                    song.ToCheck = nextSong.ToCheck;
                }
            });

    private static string KeyOf(FileNode node) => node is FileGroup group ? group.Name : ((SongEntry)node).Path;

    /// <summary>The row that was selected stays selected: the same row when it is still there, else the same song's first row.</summary>
    private void SelectAgain(SongEntry? selected)
    {
        if (selected is null)
        {
            return;
        }

        var songs = SongsIn(Groups).ToList();
        var target = songs.Contains(selected) ? selected : songs.FirstOrDefault(song => song.Path == selected.Path);
        if (target is { IsSelected: false })
        {
            target.IsSelected = true;
        }
    }

    private static IEnumerable<SongEntry> SongsIn(IEnumerable<FileNode> nodes) =>
        nodes.SelectMany(node => node is FileGroup group ? SongsIn(group.Items) : node is SongEntry song ? [song] : []);

    /// <param name="countsNotesToCheck">Reads each song's check entry for the "N to check" label (only the songs made from audio have one).</param>
    private FileGroup Group(string name, IEnumerable<string> paths, bool countsNotesToCheck = false)
    {
        var editor = editorSettings();
        var group = new FileGroup(name);
        foreach (string path in EditorFiles.Filter(paths, SearchText))
        {
            int toCheck = countsNotesToCheck ? FactsOf(path).ToCheck : 0;
            group.Items.Add(new SongEntry(path, RecentSongs.IsPinned(editor, path), toCheck));
        }

        return group;
    }
}
