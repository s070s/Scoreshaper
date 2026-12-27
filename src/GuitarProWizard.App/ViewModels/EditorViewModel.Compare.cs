using System.IO;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>Compare… of the files panel: a second song is chosen, and a window lists the bars that differ (SongCompare); a link opens a song in the piano roll at that bar.</summary>
public sealed partial class EditorViewModel
{
    /// <summary>Shows the Editor area and brings the main window to the front; the main view model sets it.</summary>
    public Action ShowEditorInFront { get; set; } = () => { };

    /// <summary>Asks for the second song, reads both (neither is changed) and shows the list of differing bars; a song that cannot be read gets its plain sentence in the status line.</summary>
    public async Task CompareAsync(string firstPath)
    {
        string? secondPath = Dialogs.PickSongFile("Compare with another song", FolderPaths.Clean(folders().SongsFolder));
        if (secondPath is null)
        {
            return;
        }

        var comparison = await Task.Run(() => SongCompare.Run(firstPath, secondPath));
        if (comparison.Message.Length > 0)
        {
            ShowResult(comparison.Message, success: false);
            return;
        }

        string firstName = Path.GetFileName(firstPath);
        string secondName = Path.GetFileName(secondPath);
        var extras = new PageExtras { Links = LinksOf(comparison, firstPath, secondPath, firstName, secondName) };
        Dialogs.ShowTextBeside("Compare songs", SongCompare.Sentences(comparison, firstName, secondName), extras);
    }

    /// <summary>Two links for each difference: the first song and the second song, each opened in the piano roll at the bar.</summary>
    private List<PageLink> LinksOf(SongComparison comparison, string firstPath, string secondPath, string firstName, string secondName)
    {
        var links = new List<PageLink>();
        foreach (var difference in comparison.Differences.Take(SongCompare.MostDifferencesListed))
        {
            string words = $"{difference.TrackName}, bar {difference.BarNumber}: {difference.What}";
            int bar = difference.BarNumber - 1;
            links.Add(new PageLink($"{words} - {firstName}", () => FollowLink(firstPath, (difference.FirstTrack, bar))));
            links.Add(new PageLink($"{words} - {secondName}", () => FollowLink(secondPath, (difference.SecondTrack, bar))));
        }

        return links;
    }

    /// <summary>The list stays open beside the app, which may show another area by now.</summary>
    private void FollowLink(string path, (int Track, int Bar) place)
    {
        ShowEditorInFront();
        OpenPathInRoll(path, place);
    }
}
