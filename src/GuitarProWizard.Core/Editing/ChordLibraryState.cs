using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The logic of the Chord library window (Tools, Harmony): the root, the kind (the Chord builder's), the inversion, and the fingerings of that chord on the strings of the track under the
/// cursor (<see cref="ChordLibrary"/>). A click writes a fingering at the cursor as one undo step; with the piano roll on screen the same click writes the chord's pitches at the roll's
/// play line instead (<see cref="WriteInRoll"/>). Hear strums a fingering with the track's sound. The window only shows this.
/// </summary>
public sealed class ChordLibraryState
{
    private const int StrumStepTicks = 30;
    private const int StrumNoteTicks = 720;

    private readonly EditorScreen screen;
    private readonly Fretboard board;
    private readonly bool useFlats;

    public ChordLibraryState(EditorScreen screen, Fretboard board)
    {
        this.screen = screen;
        this.board = board;
        useFlats = ChordBuilderTool.SongKey(screen.Score, ScaleRemapTool.TouchedBars(screen)).UseFlats;
        RunEdit = edit => edit(screen);
        Refresh();
    }

    /// <summary>The twelve roots, C first.</summary>
    public static IReadOnlyList<string> RootChoices => PaneHighlight.RootChoices;

    /// <summary>The Chord builder's kinds of chord.</summary>
    public static IReadOnlyList<string> QualityChoices { get; } = [.. ChordQualities.All.Select(quality => quality.Name)];

    public string RootName { get; set; } = PaneHighlight.RootChoices[0];

    public string QualityName { get; set; } = ChordQualities.All[0].Name;

    /// <summary>The tone that sounds lowest: 0 the root, 1 the next tone, ... (the chord builder's inversion).</summary>
    public int Inversion { get; set; }

    /// <summary>The fingerings of the chosen chord, the easiest first (at most <see cref="ChordLibrary.MostFingerings"/>).</summary>
    public IReadOnlyList<ChordFingering> Rows { get; private set; } = [];

    // How many fingerings there are, or why there are none.
    private string found = "";

    /// <summary>The sentence above the list; where a click writes is added as it is read, because the window's owner sets the roll after the list is made.</summary>
    public string Sentence => Rows.Count == 0 ? found : $"{found} Click one to write it {(WriteInRoll is null ? "at the cursor" : "at the play line")}.";

    /// <summary>The chord's name as the Chord builder writes it, by the song's key ("Am7", "Bb", "C/E").</summary>
    public string ChordName => ChordLabel.Name(Spec, useFlats);

    /// <summary>Runs an edit of the open song and shows it (the window's owner sets it, so the music is drawn again); the default runs it on the screen.</summary>
    public Func<Func<EditorScreen, EditResult>, EditResult> RunEdit { get; set; }

    /// <summary>With the piano roll on screen: writes the pitches as one chord at the roll's play line (the owner sets it); null writes at the score's cursor.</summary>
    public Func<IReadOnlyList<int>, EditResult>? WriteInRoll { get; set; }

    /// <summary>The chord the boxes name, as the Chord builder builds it in its guitar shape.</summary>
    public ChordSpec Spec => new(PaneHighlight.RootOf(RootName), ChordQualities.Find(QualityName) ?? ChordQualities.All[0])
    {
        Inversion = Inversion,
        Voicing = ChordVoicing.GuitarShape,
    };

    /// <summary>Finds the fingerings of the chord the boxes name again.</summary>
    public void Refresh()
    {
        string problem = Spec.Problem();
        if (problem.Length > 0)
        {
            Rows = [];
            found = problem;
            return;
        }

        Rows = ChordLibrary.Fingerings(board, Spec, out int total);
        found = Rows.Count == 0
            ? $"{ChordName} has no fingering on these strings within {ChordShapes.MostHandSpan} frets."
            : $"{(total > Rows.Count ? $"The easiest {Rows.Count} of {total} fingerings" : $"{total} {(total == 1 ? "fingering" : "fingerings")}")} of {ChordName}.";
    }

    /// <summary>Writes the fingering: at the roll's play line when the roll is on screen, else at the cursor. The result says why not in a plain sentence.</summary>
    public EditResult Write(ChordFingering fingering)
    {
        if (WriteInRoll is { } writeInRoll)
        {
            var written = writeInRoll(fingering.Pitches);
            return written.Success && written.Message.Length == 0
                ? written with { Message = $"Wrote {ChordName} at the play line." }
                : written;
        }

        // Read before the write: the cursor goes on to the next beat.
        int bar = screen.Cursor.BarInSong + 1;
        int beat = EditorToolbar.BeatNumber(screen.Cursor.CurrentBeat);
        var result = RunEdit(song => ChordLibrary.WriteAtCursor(song, Spec, fingering));
        if (!result.Success)
        {
            return result;
        }

        string done = $"Wrote {ChordName} at bar {bar}, beat {beat}.";
        return result with { Message = $"{done} {result.Message}".TrimEnd() };
    }

    /// <summary>The short MIDI that strums the fingering with the sound of the track under the cursor, lowest string first; null when a pitch is no MIDI key.</summary>
    public byte[]? HearMidi(ChordFingering fingering) =>
        EditorPlayback.PreviewRunMidi(screen.Score.Tracks[screen.Cursor.Track], fingering.Pitches, StrumStepTicks, StrumNoteTicks,
            TrackLevels.Of(screen.Score.Tracks[screen.Cursor.Track]), SoundInForce.TickAt(screen.Score, screen.Cursor.Bar, screen.Cursor.CurrentBeat));
}

/// <summary>The Chord library tool: its id and group, and the window's state for the track under the cursor.</summary>
public static class ChordLibraryTool
{
    /// <summary>The id of the tool; the runner shows the window for it instead of a settings dialog.</summary>
    public const string Id = "chord-library";

    public const string Group = ChordBuilderTool.Group;

    /// <summary>The window's state for the track under the cursor, or null with the sentence that says why there is none (a track without strings).</summary>
    public static ChordLibraryState? Open(EditorScreen screen, out string problem)
    {
        var board = Fretboard.Of(screen.Cursor.CurrentStaff);
        problem = board is null ? ChordLibrary.NoStrings : "";
        return board is null ? null : new ChordLibraryState(screen, board);
    }
}
