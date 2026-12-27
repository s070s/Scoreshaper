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
        var lines = UnsavedCompare.WithNotice(SongCompare.Sentences(comparison, firstName, secondName), firstPath, secondPath, openSong?.FilePath ?? "", HasUnsavedChanges);
        Dialogs.ShowTextBeside("Compare songs", lines, extras);
    }

    /// <summary>A link for each song that has the bar of a difference, opened in the piano roll there.</summary>
    private List<PageLink> LinksOf(SongComparison comparison, string firstPath, string secondPath, string firstName, string secondName)
    {
        var links = new List<PageLink>();
        foreach (var link in comparison.Links)
        {
            var place = (link.Track, link.Bar);
            links.Add(link.IsSecond
                ? new PageLink($"{link.Words} - {secondName}", () => FollowLink(secondPath, place))
                : new PageLink($"{link.Words} - {firstName}", () => FollowLink(firstPath, place)));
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
