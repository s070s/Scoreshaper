using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The board and keyboard of the Fretboard pane reach every note of the track (SS-QB-C09-B20, SS-QB9-C09-C03).</summary>
[Collection(AlphaTabCollection.Name)]
public class FretboardReachTests
{
    private const string Standard = "\\title \"T\" . \\track \"G\" :4 3.1 r r r |";
    private const string Banjo = "\\title \"T\" . \\track \"B\" \\tuning D4 B3 G3 D3 G4 :4 0.1 r r r |";
    private const string Ukulele = "\\title \"T\" . \\track \"U\" \\tuning A4 E4 C4 G4 :4 0.1 r r r |";
    private const string HighNote = "\\title \"T\" . \\track \"G\" :4 28.1 r r r |";

    private static Score SongOf(string text) => TestSongs.FromAlphaTex(text);

    private static Staff StaffOf(string text) => SongOf(text).Tracks[0].Staves[0];

    private static EditorScreen Open(Score score) => new(new EditorSong(score, "", SongPlace.New, [], []));

    private static Note FirstNote(Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];

    private static void AssertEveryPlaceHasAKey(Staff staff)
    {
        var board = Fretboard.Of(staff)!;
        var piano = PianoKeyboard.ForStaff(staff);
        for (int stringNumber = 1; stringNumber <= board.StringCount; stringNumber++)
        {
            for (int fret = 0; fret <= board.ShownFrets; fret++)
            {
                Assert.NotNull(piano.KeyOf(board.PitchAt(new FretSpot(stringNumber, fret))));
            }
        }
    }

    [Theory]
    [InlineData(Banjo, 50)]
    [InlineData(Ukulele, 60)]
    public void TheKeyboard_BeginsAtTheLowestOpenString_WhicheverStringItIs(string song, int lowest)
    {
        var staff = StaffOf(song);

        Assert.Equal(lowest, PianoKeyboard.ForStaff(staff).Keys[0].Pitch);
        AssertEveryPlaceHasAKey(staff);
    }

    [Fact]
    public void Hear_OnABanjo_StartsAtTheLowestOpenString()
    {
        var pitches = PaneSound.ScalePitches(Fretboard.Of(StaffOf(Banjo)), new ScaleChoice(ScaleTable.All[0], 2), out _);

        Assert.Equal(50, pitches![0]);
    }

    [Fact]
    public void ANoteAboveFret24_GetsAColumnInsideThePicture_AndAKey()
    {
        var screen = Open(SongOf(HighNote));
        var staff = screen.Cursor.CurrentStaff;
        var board = Fretboard.Of(staff)!;

        Assert.Equal((24, 28, 29), (board.HighestFret, board.ShownFrets, board.ColumnCount));
        var (x, _) = board.CentreOf(Assert.Single(PaneNotes.SpotsAtCursor(screen)), 580, 132);
        Assert.InRange(x, 0, 580);
        Assert.NotNull(PianoKeyboard.ForStaff(staff).KeyOf(92));
        AssertEveryPlaceHasAKey(staff);
    }

    [Fact]
    public void ATrackWithoutHighFrets_KeepsItsColumns_AndACapoShowsAHighNote()
    {
        Assert.Equal(25, Fretboard.Of(StaffOf(Standard))!.ColumnCount);

        var staff = StaffOf("\\title \"T\" . \\track \"G\" :4 22.1 r r r |");
        staff.Capo = 5;
        var board = Fretboard.Of(staff)!;

        Assert.Equal((19, 22), (board.HighestFret, board.ShownFrets));
    }

    [Fact]
    public void AClickAboveTheHighestFret_EntersNothing_ButTakesTheNoteThereOff()
    {
        var screen = Open(SongOf(HighNote));
        screen.Cursor.NextBeat();

        var refused = PaneEntry.ToggleSpot(screen, new FretSpot(6, 26));

        Assert.Equal((false, "A fret goes from 0 to 24."), (refused.Success, refused.Message));
        Assert.Equal(0, screen.History.UndoSteps);

        screen.Cursor.PreviousBeat();
        int stringNumber = (int)FirstNote(screen.Score).String;
        Assert.True(PaneEntry.ToggleSpot(screen, new FretSpot(stringNumber, 28)).Success);
        Assert.Empty(screen.Cursor.CurrentBeat!.Notes);
    }

    [Fact]
    public void TheChordLibrary_OffersTheSameShapes_OnATrackWithFret28()
    {
        var spec = new ChordSpec(0, ChordQualities.All[0]) { Voicing = ChordVoicing.GuitarShape };

        var usual = ChordLibrary.Fingerings(Fretboard.Of(StaffOf(Standard))!, spec, out int usualTotal);
        var high = ChordLibrary.Fingerings(Fretboard.Of(StaffOf(HighNote))!, spec, out int highTotal);

        Assert.Equal(usualTotal, highTotal);
        Assert.Equal(usual.Select(shape => string.Join(",", shape.Frets)), high.Select(shape => string.Join(",", shape.Frets)));
    }

    [Theory]
    [InlineData(1, "1 note is lower than its open string and cannot be shown here.")]
    [InlineData(2, "2 notes are lower than their open strings and cannot be shown here.")]
    public void ANoteBelowItsOpenString_HasNoSpot_AndTheBoardSaysSo_ButTheKeyboardHasIt(int count, string line)
    {
        var score = SongOf("\\title \"T\" . \\track \"G\" :4 (0.6 5.5) r r r |");
        var notes = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes;
        foreach (var note in notes.Take(count))
        {
            note.Fret = -3;
        }

        var screen = Open(score);

        Assert.Equal(line, PaneNotes.LowerThanOpenLine(screen));
        Assert.Equal(2 - count, PaneNotes.SpotsAtCursor(screen).Count);
        var piano = PianoKeyboard.ForStaff(screen.Cursor.CurrentStaff);
        Assert.All(PaneNotes.PitchesAtCursor(screen), pitch => Assert.NotNull(piano.KeyOf(pitch)));
    }

    [Fact]
    public void ABeatWithoutSuchANote_HasNoLine()
    {
        Assert.Equal("", PaneNotes.LowerThanOpenLine(Open(SongOf(Standard))));
    }

    [Theory]
    [InlineData("piano", 21, 108)]
    [InlineData("\"Voice Oohs\"", 36, 96)]
    public void ATrackWithoutStrings_GetsFiveOctaves_MadeWiderByItsRange(string instrument, int lowest, int highest)
    {
        var piano = PianoKeyboard.ForStaff(StaffOf($"\\title \"T\" . \\track \"P\" \\instrument {instrument} :4 C4 r r r |"));

        Assert.Equal((lowest, highest), (piano.Keys[0].Pitch, piano.Keys[^1].Pitch));
    }

    [Fact]
    public void ATrackOfTheFamilyOther_IsMadeWiderByItsNotesAlone()
    {
        var piano = PianoKeyboard.ForStaff(StaffOf("\\title \"T\" . \\track \"S\" \\instrument 104 :4 A1 r r r |"));

        Assert.Equal((33, 96), (piano.Keys[0].Pitch, piano.Keys[^1].Pitch));
    }

    [Fact]
    public void TheShapeOfThePane_ChangesWithTheTuningTheCapoAndAHigherNote_AndGoesBackOnUndo()
    {
        var screen = Open(SongOf(Standard));
        var usual = PaneShape.Of(screen.Cursor.CurrentStaff);
        IEditCommand[] commands =
        [
            new SetTuningCommand(0, [35, 40, 45, 50, 55, 59, 64], 0, TuningKeep.Frets),
            new SetTuningCommand(0, [45, 50, 55, 59, 64], 0, TuningKeep.Frets),
            new SetCapoCommand(0, 3, TuningKeep.Frets),
            new SetFretCommand(new BeatPosition(0, 0, 0, 0, 1), 1, 24),
        ];

        foreach (var command in commands)
        {
            var result = command.Apply(screen.Score);
            Assert.True(result.Success, result.Message);
            Assert.NotEqual(usual, PaneShape.Of(screen.Score.Tracks[0].Staves[0]));
            command.Undo(screen.Score);
            Assert.Equal(usual, PaneShape.Of(screen.Score.Tracks[0].Staves[0]));
        }
    }
    [Fact]
    public void Hear_OnAUkulele_StartsAtTheOpenCString()
    {
        var pitches = PaneSound.ScalePitches(Fretboard.Of(StaffOf(Ukulele)), new ScaleChoice(ScaleTable.All[0], 0), out _);

        Assert.Equal(60, pitches![0]);
    }

}
