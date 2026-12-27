using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The track colours and parts of the open song, kept beside its file by the places of the tracks. They are written at once only while the tracks are those of the
/// file (the same tracks in the same order with the same names); else they wait for the next save, or for an undo or redo that brings the tracks back.
/// </summary>
internal sealed class MarksBesideFile
{
    private readonly Score score;
    private readonly EditHistory history;
    private readonly Func<string> songPath;
    private List<Track> filedTracks = [];
    private List<string> filedNames = [];
    private bool coloursWait;
    private bool partsWait;

    public MarksBesideFile(Score score, EditHistory history, Func<string> songPath)
    {
        this.score = score;
        this.history = history;
        this.songPath = songPath;
        RememberFiledTracks();
        // The save itself has written the colours and parts.
        history.Saved += RememberFiledTracks;
        history.Changed += WriteWaiting;
    }

    public void KeepColours()
    {
        coloursWait = true;
        WriteWaiting();
    }

    public void KeepParts()
    {
        partsWait = true;
        WriteWaiting();
    }

    private void RememberFiledTracks()
    {
        filedTracks = [.. score.Tracks];
        filedNames = TrackMarks.NamesOf(score);
        coloursWait = false;
        partsWait = false;
    }

    private void WriteWaiting()
    {
        bool isAnythingWaiting = coloursWait || partsWait;
        if (!isAnythingWaiting || !AreTracksAsFiled())
        {
            return;
        }

        string path = songPath();
        if (coloursWait)
        {
            TrackColours.Store.Save(path, score);
        }

        if (partsWait && path.Length > 0)
        {
            SongParts.Store.SaveParts(path, score);
        }

        coloursWait = false;
        partsWait = false;
    }

    // A restored backup copy is not the file, whatever its tracks are.
    private bool AreTracksAsFiled() =>
        !history.IsRestoredCopy && score.Tracks.SequenceEqual(filedTracks) && TrackMarks.NamesOf(score).SequenceEqual(filedNames);
}
