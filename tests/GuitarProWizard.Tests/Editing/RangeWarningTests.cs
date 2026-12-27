using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing;

public sealed class RangeWarningTests
{
    // Standard tuning: G2 A2 B2 C3 in the first bar, then C3 B2 A2 G2 (default guitar range E2 to E6).
    private const string InC = "\\title \"R\" . \\track \"Guitar\" \\instrument 25 :4 3.6 5.6 7.6 8.6 | 8.6 7.6 5.6 3.6 |";

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static EditorTool Transpose() => EditorTools.Registry.ForAction(EditorAction.Transpose)!;

    private static ToolValues Octaves(int octaves) => ToolValues.Defaults(Transpose().Fields).With("octaves", octaves.ToString(System.Globalization.CultureInfo.InvariantCulture)).With("semitones", "0");

    // An artificial harmonic on fret 13 of the B string: C5 fretted, sounding two octaves higher (above E6, the top of a guitar).
    private const string HighHarmonic = "\\title \"R\" . \\track \"Guitar\" \\instrument 25 :4 13.2{ah 5} r r r |";

    [Fact]
    public void AHarmonicOverAPlayableFret_IsNotOutsideTheDefaultRange()
    {
        var screen = Open(HighHarmonic);
        var note = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        Assert.True((int)note.RealValue > 88);

        Assert.False(TrackRanges.IsOutside(note));
        Assert.Empty(TrackRanges.OutsideNotes(screen.Score));
        Assert.DoesNotContain(SongCheck.Run(screen.Score), problem => problem.Kind == SongCheckKind.OutOfRange);
        Assert.False(RollSaysOutside(screen));
        Assert.False(IsDrawnRed(screen));
    }

    [Fact]
    public void AHarmonic_IsOutsideARangeThePersonTyped()
    {
        var screen = Open(HighHarmonic);
        Assert.True(screen.Apply(new SetPitchRangeCommand(0, new PitchRange(40, 88))).Success);

        Assert.True(TrackRanges.IsOutside(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0]));
        Assert.Single(TrackRanges.OutsideNotes(screen.Score));
        Assert.True(RollSaysOutside(screen));
        Assert.True(IsDrawnRed(screen));
    }

    private static bool IsDrawnRed(EditorScreen screen)
    {
        screen.SetViewport(800, 600, 1);
        screen.Draw().Dispose();
        return EditorOverlay.Build(screen).Any(shape => shape.Kind == OverlayKind.OutOfRange);
    }

    // The piano roll asks its own paint input, so it is asked with the range and the note the roll draws.
    private static bool RollSaysOutside(EditorScreen screen)
    {
        var model = RollModel.Build(screen.Score, 0, 0);
        var view = new RollViewport { Width = 800, Height = 400 };
        var input = new RollPaintInput(model, view, RollColours.Light, new HashSet<SelectedItem>(), 0, RollRulerMarks.None, Range: TrackRanges.Of(screen.Score.Tracks[0]));
        return input.IsOutOfRange(model.NotesIn(0, 1, 0, 127).Single());
    }

    [Fact]
    public void OutsideNotes_OfABarNamedTwice_AreListedOnce()
    {
        var screen = Open(InC);
        Assert.True(screen.Apply(new SetPitchRangeCommand(0, new PitchRange(80, 100))).Success);

        var once = TrackRanges.OutsideNotes(screen.Score, [0]).ToList();
        var twice = TrackRanges.OutsideNotes(screen.Score, [0, 0]).ToList();

        Assert.Equal(4, once.Count);
        Assert.Equal(once.Count, twice.Count);
    }

    [Fact]
    public void Transpose_PastTheRange_StillWorksAndListsTheNotesThatLeftIt_TheRestIsNotListed()
    {
        var screen = Open(InC);
        Assert.True(screen.Apply(new SetPitchRangeCommand(0, new PitchRange(40, 60))).Success);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        var result = Transpose().Run(screen, Octaves(2));

        Assert.True(result.Success, result.Message);
        Assert.Equal("Warning: 4 notes are outside the range of Guitar (E2 to C4): bar 1, beat 1; bar 1, beat 2; bar 1, beat 3; bar 1, beat 4.", result.Message);
        Assert.Equal(2, screen.History.UndoSteps);

        var inside = Transpose().Run(screen, Octaves(-2));
        Assert.True(inside.Success);
        Assert.Equal("", inside.Message);
    }

    [Fact]
    public void Transpose_WithinTheRange_HasNoWarning_AndANoteAlreadyOutsideIsNotListedAgain()
    {
        var screen = Open(InC);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        Assert.Equal("", Transpose().Run(screen, Octaves(1)).Message);

        var narrowed = screen.Apply(new SetPitchRangeCommand(0, new PitchRange(40, 56)));
        Assert.Equal("Warning: 3 notes are outside the range of Guitar (E2 to G#3): bar 1, beat 2; bar 1, beat 3; bar 1, beat 4.", narrowed.Message);

        screen.Selection.SelectBars(screen.Score, 0, 0, 1, 1);
        var again = Transpose().Run(screen, ToolValues.Defaults(Transpose().Fields).With("octaves", "0").With("semitones", "1"));
        Assert.True(again.Success, again.Message);
        // The sentence about the key is there, but no warning.
        Assert.StartsWith("The key signature is still C/Am;", again.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Warning", again.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TypingAFret_OutsideTheRange_WarnsAndNamesTheNote()
    {
        var screen = Open(InC);
        Assert.True(screen.Apply(new SetPitchRangeCommand(0, new PitchRange(40, 45))).Success);

        var result = screen.Finish(screen.Entry.TypeFret(9));

        Assert.True(result.Success, result.Message);
        Assert.Equal("Warning: 1 note is outside the range of Guitar (E2 to A2): bar 1, beat 1.", result.Message);
    }

    [Fact]
    public void WhichNotesAreOutsideIsKeptBetweenEdits_SoAnEditInAnotherBarListsOnlyItsOwnNote_AndAnUndoDoesNotLoseTrackOfThem()
    {
        var screen = Open(InC);
        Assert.True(screen.Apply(new SetPitchRangeCommand(0, new PitchRange(40, 45))).Success);

        // Bar 1 holds notes above A2 already; the first edit names only the note it adds, the second (in bar 2) only its own.
        var first = screen.Apply(new SetFretCommand(new BeatPosition(0, 0, 0, 0, 0), 6, 9));
        var second = screen.Apply(new SetFretCommand(new BeatPosition(0, 0, 1, 0, 0), 6, 9));
        Assert.StartsWith("Warning: 1 note is outside the range of Guitar (E2 to A2): bar 1, beat 1", first.Message);
        Assert.StartsWith("Warning: 1 note is outside the range of Guitar (E2 to A2): bar 2, beat 1", second.Message);

        // After an undo the next edit works out which notes are outside from the song again, and gives the same answer as before.
        screen.Undo();
        var again = screen.Apply(new SetFretCommand(new BeatPosition(0, 0, 1, 0, 0), 6, 9));
        Assert.Equal(second.Message, again.Message);
    }

    [Fact]
    public void ADrumTrackHasNoRange_SoNoNoteOfItIsOutside()
    {
        var score = TestSongs.FromAlphaTex("\\title \"D\" . \\track \"Drums\" \\instrument percussion :4 36 42 38 46 |");

        Assert.Null(TrackRanges.Of(score.Tracks[0]));
        Assert.Empty(TrackRanges.OutsideKeys(score));
        Assert.Equal("", TrackRanges.Warning(score, []));
    }

    /// <summary>The tools that change or write pitches, each with the settings that make it change something on the song of the tests.</summary>
    public static TheoryData<string, string[]> PitchTools => new()
    {
        { "transpose", ["octaves", "1", "semitones", "0"] },
        { "transpose-diatonically", [] },
        { "remap-scale", [] },
        { "remap-pitches", ["rules", "G2>A2"] },
        { "harmonize", [] },
        { "random-pattern", [] },
    };

    [Theory]
    [MemberData(nameof(PitchTools))]
    public void EveryPitchChangingTool_WarnsWhenItLeavesNotesOutsideTheRange(string toolId, string[] settings)
    {
        var screen = Open(InC);
        TrackRanges.Set(screen.Score.Tracks[0], new PitchRange(0, 1));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var tool = EditorTools.Registry.ForId(toolId)!;
        var values = ToolValues.Defaults(tool.Fields);
        for (int index = 0; index < settings.Length; index += 2)
        {
            values = values.With(settings[index], settings[index + 1]);
        }

        var result = tool.Run(screen, values);

        Assert.True(result.Success, $"{toolId}: {result.Message}");
        Assert.Contains("Warning: ", result.Message);
        Assert.Contains("outside the range of Guitar (C-1 to C#-1)", result.Message);
    }

    // Range E2 to A2: beats 3 and 4 of bar 1 and beats 1 and 2 of bar 2 are outside it.
    private static EditorScreen Narrow(string song)
    {
        var screen = Open(song);
        Assert.True(screen.Apply(new SetPitchRangeCommand(0, new PitchRange(40, 45))).Success);
        return screen;
    }

    private const string TwoGuitars = "\\title \"R\" . \\track \"Guitar\" \\instrument 25 :4 3.6 5.6 7.6 8.6 | \\track \"Two\" \\instrument 25 :4 3.6 r r r |";

    [Fact]
    public void AnEditThatOnlyMovesTheNotesOutside_HasNoWarning()
    {
        var inserted = Narrow(InC).Apply(new InsertBarsCommand(0, 1));
        var deleted = Narrow(InC).Apply(new DeleteBarsCommand(0, 1));
        var beat = Narrow(InC).Apply(new InsertBeatCommand(new BeatPosition(0, 0, 0, 0, 0), AlphaTab.Model.Duration.Quarter));
        var moved = Narrow(TwoGuitars).Apply(new MoveTrackCommand(1, -1));

        foreach (var result in new[] { inserted, deleted, beat, moved })
        {
            Assert.True(result.Success, result.Message);
            Assert.DoesNotContain("Warning", result.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void DuplicatingASectionWithNotesOutside_NamesTheNewOnesOnly()
    {
        var screen = Narrow(InC);
        Assert.True(screen.Apply(new SetSectionCommand(0, new SectionMarker("A", "Verse"))).Success);
        Assert.True(screen.Apply(new SetSectionCommand(1, new SectionMarker("B", "Chorus"))).Success);

        var result = screen.Apply(new DuplicateSectionCommand(0));

        Assert.True(result.Success, result.Message);
        Assert.EndsWith("Warning: 2 notes are outside the range of Guitar (E2 to A2): bar 2, beat 3; bar 2, beat 4.", result.Message, StringComparison.Ordinal);
    }
}
