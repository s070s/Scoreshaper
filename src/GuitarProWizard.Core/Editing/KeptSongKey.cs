using AlphaTab.Model;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The scale "Song key" shows in the Fretboard pane, kept with the song and the number of its last change: reading it looks through the whole song, so a
/// move of the cursor must not do it again.
/// </summary>
public sealed class KeptSongKey
{
    private Score? readSong;
    private int readRevision;

    /// <summary>The scale read last; C major before the first read.</summary>
    public ScaleChoice Scale { get; private set; } = new(ScaleTable.All[0], 0);

    /// <summary>True while a scale of this very song is kept, also one that an edit has made old since.</summary>
    public bool IsOfSong(Score song) => readSong == song;

    /// <summary>True when the song was changed (an edit, a tool, Undo, Redo) or is another one since the scale was read.</summary>
    public bool IsOutOfDate(EditorScreen screen) => readSong != screen.Score || readRevision != screen.History.SongRevision;

    public void Read(EditorScreen screen)
    {
        Scale = PaneHighlight.SongScaleOf(screen.Score);
        readSong = screen.Score;
        readRevision = screen.History.SongRevision;
    }

    /// <summary>The next look reads the song at once.</summary>
    public void Forget() => readSong = null;
}
