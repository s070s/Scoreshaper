using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App.ViewModels;

/// <summary>The song's parts: the Parts window (File menu) and the Part list of the View menu, which shows one part at a time.</summary>
public sealed partial class EditorViewModel
{
    /// <summary>The lines of the View menu's Part list: All tracks first, then the song's parts, each with whether it is the one on screen.</summary>
    public IReadOnlyList<(string Name, bool IsShown)> PartLines()
    {
        if (screen is null)
        {
            return [];
        }

        bool isAllShown = screen.ShownTracks.Count == screen.Score.Tracks.Count;
        var showing = isAllShown ? null : SongParts.PartShowing(screen.Score, screen.ShownTracks);
        return [(SongParts.AllTracksName, isAllShown), .. SongParts.Of(screen.Score).Select(part => (part.Name, part == showing))];
    }

    /// <summary>Shows only the tracks of the part with this name (All tracks shows every track).</summary>
    public void ShowPartNamed(string name)
    {
        TakeTypedValue();
        if (screen is null)
        {
            return;
        }

        var part = SongParts.Of(screen.Score).FirstOrDefault(candidate => candidate.Name == name);
        screen.ShowPart(part);
        ShowActiveTrack(screen.Cursor.Track);
        ShowTrackStates();
        UpdateSilentTracks();
        pointer = null;
        Redraw();
    }

    private void OpenParts()
    {
        if (screen is null)
        {
            return;
        }

        Dialogs.ShowParts(screen.Score);

        // Parts are no edit of the song, so a save may never come: a song that has a file keeps them beside it at once.
        if (openSong is { FilePath.Length: > 0 } file)
        {
            SongParts.Store.SaveParts(file.FilePath, screen.Score);
        }

        // A part the window deleted may be the one on screen; the tracks stay shown.
        ShowTrackStates();
    }

    /// <summary>Says which parts a track removal deleted (a part whose last track is gone), once.</summary>
    private void ShowPartNotes()
    {
        if (screen?.TakePartNotes() is { Count: > 0 } notes)
        {
            ShowNotice(string.Join(" ", notes));
        }
    }
}
