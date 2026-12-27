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
    private SongScales? scales;
    private EditorScreen? readScreen;

    /// <summary>The scale read last for the key signature of the cursor's bar; C major before the first read.</summary>
    public ScaleChoice Scale => scales is null ? new ScaleChoice(ScaleTable.All[0], 0) : scales.At(readScreen?.Cursor.Position?.Bar ?? 0);

    /// <summary>True while a scale of this very song is kept, also one that an edit has made old since.</summary>
    public bool IsOfSong(Score song) => readSong == song;

    /// <summary>True when the song was changed (an edit, a tool, Undo, Redo) or is another one since the scale was read.</summary>
    public bool IsOutOfDate(EditorScreen screen) => readSong != screen.Score || readRevision != screen.History.SongRevision;

    public void Read(EditorScreen screen)
    {
        scales = new SongScales(screen.Score);
        scales.ReadAll();
        readScreen = screen;
        readSong = screen.Score;
        readRevision = screen.History.SongRevision;
    }

    /// <summary>The next look reads the song at once.</summary>
    public void Forget() => readSong = null;
}
