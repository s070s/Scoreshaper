using System.IO;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>Compare… of the files panel: a second song is chosen, and a window lists the bars that differ (SongCompare); a link opens a song in the piano roll at that bar.</summary>
public sealed partial class EditorViewModel
{
    /// <summary>The window lists this many differences at most (a transposed copy differs in every bar); the text says how many more there are.</summary>
    private const int MostDifferencesListed = 60;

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
        Dialogs.ShowTextBeside("Compare songs", TextOf(comparison, firstName, secondName), extras);
    }

    private static string TextOf(SongComparison comparison, string firstName, string secondName)
    {
        var lines = new List<string> { $"First song: {firstName}", $"Second song: {secondName}" };
        if (comparison.TracksCompared == 0)
        {
            lines.Add("The two songs have no track with the same name, so there is nothing to compare.");
        }
        else if (comparison.Differences.Count == 0)
        {
            lines.Add($"No bar differs in the {comparison.TracksCompared} tracks that both songs have by name.");
        }
        else
        {
            string shown = comparison.Differences.Count > MostDifferencesListed ? $" The first {MostDifferencesListed} are listed." : "";
            lines.Add($"{comparison.Differences.Count} bars differ, by pitch or length, in the {comparison.TracksCompared} tracks that both songs have by name.{shown} A link opens that song in the piano roll at the bar.");
        }

        if (comparison.TracksOnlyInFirst.Count > 0)
        {
            lines.Add($"Only in the first song (not compared): {string.Join(", ", comparison.TracksOnlyInFirst)}.");
        }

        if (comparison.TracksOnlyInSecond.Count > 0)
        {
            lines.Add($"Only in the second song (not compared): {string.Join(", ", comparison.TracksOnlyInSecond)}.");
        }

        return string.Join("\n\n", lines) + "\n";
    }

    /// <summary>Two links for each difference: the first song and the second song, each opened in the piano roll at the bar.</summary>
    private List<PageLink> LinksOf(SongComparison comparison, string firstPath, string secondPath, string firstName, string secondName)
    {
        var links = new List<PageLink>();
        foreach (var difference in comparison.Differences.Take(MostDifferencesListed))
        {
            string words = $"{difference.TrackName}, bar {difference.BarNumber}: {difference.What}";
            int bar = difference.BarNumber - 1;
            links.Add(new PageLink($"{words} - {firstName}", () => OpenPathInRoll(firstPath, (difference.FirstTrack, bar))));
            links.Add(new PageLink($"{words} - {secondName}", () => OpenPathInRoll(secondPath, (difference.SecondTrack, bar))));
        }

        return links;
    }
}
