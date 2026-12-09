using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class FretboardTests
{
    private const string Standard = "\\title \"T\" . \\track \"G\" :4 0.6 5.5 r 0.1 | 3.3 r r r |";
    private const string DropD = "\\title \"T\" . \\track \"G\" \\tuning E4 B3 G3 D3 A2 D2 :4 0.6 r r r |";
    private const string Bass = "\\title \"T\" . \\track \"B\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 r r r |";
    private const string Drums = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 42 38 42 |";

    private static Staff StaffOf(string song) => TestSongs.FromAlphaTex(song).Tracks[0].Staves[0];

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    [Fact]
    public void PitchAt_IsTheOpenStringPlusTheFret_OnStandardTuning()
    {
        var board = Fretboard.Of(StaffOf(Standard))!;

        Assert.Equal(6, board.StringCount);
        Assert.Equal(40, board.PitchAt(new FretSpot(1, 0)));
        Assert.Equal(64, board.PitchAt(new FretSpot(6, 0)));
        Assert.Equal(45, board.PitchAt(new FretSpot(1, 5)));
        Assert.Equal(52, board.PitchAt(new FretSpot(1, 12)));
        Assert.Equal(["E", "A", "D", "G", "B", "E"], Enumerable.Range(1, 6).Select(board.StringName));
    }

    [Fact]
    public void PitchAt_FollowsTheTrackTuning_AndItsStringCount()
    {
        var dropD = Fretboard.Of(StaffOf(DropD))!;
        var bass = Fretboard.Of(StaffOf(Bass))!;

        Assert.Equal(38, dropD.PitchAt(new FretSpot(1, 0)));
        Assert.Equal(45, dropD.PitchAt(new FretSpot(2, 0)));
        Assert.Equal(4, bass.StringCount);
        Assert.Equal([28, 33, 38, 43], Enumerable.Range(1, 4).Select(number => bass.PitchAt(new FretSpot(number, 0))));
    }

    [Fact]
    public void Capo_RaisesEveryString_AndTakesFretsAwayFromTheTop()
    {
        var staff = StaffOf(Standard);
        int frets = Fretboard.Of(staff)!.HighestFret;
        staff.Capo = 2;

        var board = Fretboard.Of(staff)!;

        Assert.Equal(42, board.PitchAt(new FretSpot(1, 0)));
        Assert.Equal(frets - 2, board.HighestFret);
        Assert.Equal(board.HighestFret + 1, board.ColumnCount);
    }

    [Fact]
    public void SpotsFor_ListsEveryStringThatCanPlayThePitch_LowestStringFirst()
    {
        var board = Fretboard.Of(StaffOf(Standard))!;

        var spots = board.SpotsFor(64);

        Assert.Equal([new FretSpot(1, 24), new FretSpot(2, 19), new FretSpot(3, 14), new FretSpot(4, 9), new FretSpot(5, 5), new FretSpot(6, 0)], spots);
        Assert.Empty(board.SpotsFor(39));
        Assert.All(spots, spot => Assert.Equal(64, board.PitchAt(spot)));
    }

    [Fact]
    public void ATrackWithoutStrings_HasNoFretboard()
    {
        Assert.Null(Fretboard.Of(StaffOf(Drums)));
    }

    [Fact]
    public void SpotAt_FindsTheCellUnderAPoint_HighestStringAtTheTop_AndCentreOfIsItsInverse()
    {
        var board = Fretboard.Of(StaffOf(Standard))!;
        double width = board.ColumnCount * 20;
        double height = 6 * 10;

        Assert.Equal(new FretSpot(6, 0), board.SpotAt(1, 1, width, height));
        Assert.Equal(new FretSpot(1, 24), board.SpotAt(width - 1, height - 1, width, height));
        Assert.Equal(new FretSpot(4, 5), board.SpotAt((5 * 20) + 3, 25, width, height));
        Assert.Null(board.SpotAt(-1, 5, width, height));
        Assert.Null(board.SpotAt(5, height, width, height));
        Assert.All(board.SpotsFor(52), spot =>
        {
            var (x, y) = board.CentreOf(spot, width, height);
            Assert.Equal(spot, board.SpotAt(x, y, width, height));
        });
    }

    [Fact]
    public void NotesAtCursor_AreTheStringsAndFretsOfTheBeat_AndTheirPitches()
    {
        var screen = Open(Standard);

        Assert.Equal([new FretSpot(1, 0)], PaneNotes.SpotsAtCursor(screen));
        Assert.Equal([40], PaneNotes.PitchesAtCursor(screen));

        screen.Cursor.NextBeat();
        Assert.Equal([new FretSpot(2, 5)], PaneNotes.SpotsAtCursor(screen));
        Assert.Equal([50], PaneNotes.PitchesAtCursor(screen));

        screen.Cursor.NextBeat();
        Assert.Empty(PaneNotes.SpotsAtCursor(screen));
        Assert.Empty(PaneNotes.PitchesAtCursor(screen));
    }

    [Fact]
    public void NotesAtCursor_OnADrumTrack_GiveDrumSoundsButNoFretSpots()
    {
        var screen = Open(Drums);

        Assert.Empty(PaneNotes.SpotsAtCursor(screen));
        Assert.Equal([36], PaneNotes.PitchesAtCursor(screen));
    }

    [Fact]
    public void PianoKeyboard_WidensTheRangeToWhiteKeys_AndPlacesBlackKeysBetweenTheWhiteOnes()
    {
        var piano = PianoKeyboard.ForRange(37, 39);

        Assert.Equal(36, piano.Keys[0].Pitch);
        Assert.Equal(40, piano.Keys[^1].Pitch);
        Assert.Equal(3, piano.WhiteCount);
        Assert.Equal([false, true, false, true, false], piano.Keys.Select(key => key.IsBlack));
        double width = 300;
        var white = piano.RectangleOf(piano.KeyOf(38)!, width, 100);
        var black = piano.RectangleOf(piano.KeyOf(37)!, width, 100);
        Assert.Equal(new KeyRectangle(100, 0, 100, 100), white);
        Assert.Equal(100 - (black.Width / 2), black.X, 6);
        Assert.True(black.Height < 100);
    }

    [Fact]
    public void PianoKeyboard_KeyAt_ABlackKeyWinsOverTheWhiteKeyBeneathIt_ElseTheWhiteKeyIsFound()
    {
        var piano = PianoKeyboard.ForRange(36, 40);
        double width = 300;

        Assert.Equal(37, piano.KeyAt(100, 10, width, 100)!.Pitch);
        Assert.Equal(36, piano.KeyAt(100 - 40, 10, width, 100)!.Pitch);
        Assert.Equal(36, piano.KeyAt(99, 90, width, 100)!.Pitch);
        Assert.Equal(38, piano.KeyAt(101, 90, width, 100)!.Pitch);
        Assert.Null(piano.KeyAt(width, 10, width, 100));
    }

    [Fact]
    public void PianoKeyboard_ForAStringedTrack_HoldsEveryPitchItCanPlay_AnyOtherTrackGetsFiveOctaves()
    {
        var guitar = PianoKeyboard.ForStaff(StaffOf(Standard));
        var drums = PianoKeyboard.ForStaff(StaffOf(Drums));

        Assert.Equal(40, guitar.Keys[0].Pitch);
        Assert.Equal(88, guitar.Keys[^1].Pitch);
        Assert.Equal(36, drums.Keys[0].Pitch);
        Assert.Equal(96, drums.Keys[^1].Pitch);
    }
}
