using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollWriteBackSupport;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Join keeps the bend, whammy bar and vibrato of the parts it makes one note of (R17-W02-002).</summary>
[Collection(AlphaTabCollection.Name)]
public class JoinedCurveTests
{
    private const string LostBend = "The bend of 1 joined note was removed.";
    private const int BentPitch = 69;

    private static Beat BeatOf(Score score, int beat, int bar = 0) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    // A rewritten bar may merge the rests before the joined note, so that note is found from the end of its bar.
    private static int LastBeat(Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Count - 1;

    private static string Curve(IEnumerable<BendPoint>? points) =>
        string.Join(" ", (points ?? []).Select(point => FormattableString.Invariant($"{point.Offset}:{point.Value}")).Distinct());

    private static string Bend(Score score, int beat = 0, int bar = 0) => Curve(BeatOf(score, beat, bar).Notes[0].BendPoints);

    private static (Score Score, string Message) Joined(string bars, int beats = 2)
    {
        var command = new JoinCommand([.. Enumerable.Range(0, beats).Select(beat => Beat(0, beat))]);
        var score = TestSongs.FromAlphaTex(Song(bars));
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(Song(bars)), command);
        return (score, result.Message);
    }

    [Theory]
    [InlineData("14.3{b (0 4)} -.3{b (4 0)} r.2 |", "0:0 30:4 60:0")]
    [InlineData("14.3{b (0 4)} -.3 r.2 |", "0:0 30:4")]
    [InlineData("14.3 -.3{b (0 4)} r.2 |", "30:0 60:4")]
    public void TiedParts_KeepTheirHeightsAndTheirShareOfTheTime_AlsoInASavedFile(string bars, string curve)
    {
        var (score, message) = Joined(bars);

        Assert.Equal("", message);
        Assert.Equal(curve, Bend(score));
        Assert.Equal(curve, Bend(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void AJoinedNoteOfTwoWrittenValues_HasOnEachTheStretchOfTheCurve()
    {
        var (score, message) = Joined("14.3{b (0 4)} :8 -.3{b (4 4)} -.3{b (4 4)} -.3{b (4 0)} r :4 r |", 4);

        Assert.Equal("", message);
        Assert.Equal("0:4 60:0", Bend(score, 1));
        Assert.StartsWith("0:0", Bend(score, 0), StringComparison.Ordinal);
    }

    [Fact]
    public void VibratoOfALaterPart_GoesToTheJoinedNote()
    {
        var (score, _) = Joined("14.3 -.3{v} r.2 |");

        Assert.Equal(VibratoType.Slight, BeatOf(score, 0).Notes[0].Vibrato);
    }

    [Fact]
    public void TheBendOfANoteStruckAgain_IsNamed()
    {
        var (score, message) = Joined("14.3 14.3{b (0 4)} r.2 |");

        Assert.Equal(LostBend, message);
        Assert.Equal("", Bend(score));
    }

    [Fact]
    public void AWhammyDiveOnTheSecondPart_KeepsItsPlace()
    {
        var (score, message) = Joined("7.3 -.3{tb (0 -4)} r.2 |");

        Assert.Equal("", message);
        Assert.Equal("0:0 30:0 60:-4", Curve(BeatOf(score, 0).WhammyBarPoints));
    }

    [Fact]
    public void AWhammyDipThatGuitarProCannotHold_IsMadeSimpler_AndSaid()
    {
        var (score, message) = Joined("7.3 -.3{tb (0 -4 0)} r.2 |");

        Assert.Equal("The joined whammy bar move has more turns than a Guitar Pro file keeps, so it was made simpler.", message);
        Assert.Contains("-4", Curve(BeatOf(score, 0).WhammyBarPoints), StringComparison.Ordinal);
    }

    private static (EditorScreen Screen, RollOperationResult Made) RollJoined(string bars)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Song(bars)), "", SongPlace.New, [], []));
        var model = ModelOf(screen);
        var items = Enumerable.Range(0, model.Time.BarCount).SelectMany(model.NotesInBar).Select(note => note.Item).Distinct().ToList();
        var made = RollOperations.Join(screen.Score, model, items);
        ApplyAndCheckUndo(screen, made.Command);
        return (screen, made);
    }

    [Fact]
    public void Roll_AHeldBendAndRelease_JoinedWithAStruckNote_KeepTheirPlaces()
    {
        var (screen, made) = RollJoined("14.3{b (0 4)} -.3{b (4 0)} 14.3 r |");

        Assert.Equal("", made.Skipped);
        Assert.Equal("0:0 20:4 40:0", Bend(screen.Score));
    }

    [Fact]
    public void Roll_OverABarLine_EachWrittenPartHasItsStretch()
    {
        var (screen, _) = RollJoined("r r 14.3{b (0 4)} -.3{b (4 4)} | -.3{b (4 0)} 14.3 r r |");

        Assert.Equal("0:0 30:4", Bend(screen.Score, LastBeat(screen.Score)));
        Assert.Equal("0:4 30:0", Bend(screen.Score, 0, 1));
    }

    [Fact]
    public void Roll_AHeldDiveOverABarLine_HasOnEachWrittenPartItsStretch()
    {
        var (screen, made) = RollJoined("r r 7.3{tb (0 -4)} -.3{tb (-4 -8)} | -.3{tb (-8 -8)} 7.3 r r |");

        Assert.Equal("", made.Skipped);
        string first = Curve(BeatOf(screen.Score, LastBeat(screen.Score)).WhammyBarPoints);
        string second = Curve(BeatOf(screen.Score, 0, 1).WhammyBarPoints);
        Assert.StartsWith("0:0", first, StringComparison.Ordinal);
        Assert.EndsWith("60:-8", first, StringComparison.Ordinal);
        Assert.StartsWith("0:-8", second, StringComparison.Ordinal);
        Assert.EndsWith("60:-8", second, StringComparison.Ordinal);
    }

    [Fact]
    public void Roll_ABrushedNoteJoinedOverABarLine_IsNotStruckAgainOnItsTiedPart()
    {
        var (screen, _) = RollJoined("r r r 14.3{bd 120} | 14.3{v} r r r |");

        var tied = BeatOf(screen.Score, 0, 1);
        Assert.NotEqual(BrushType.None, BeatOf(screen.Score, LastBeat(screen.Score)).BrushType);
        Assert.True(tied.Notes[0].IsTieDestination);
        Assert.Equal(BrushType.None, tied.BrushType);
    }

    [Fact]
    public void Roll_AStruckNotesBendIsNamed_AndItsVibratoKept()
    {
        var (screen, made) = RollJoined("14.3 14.3{b (0 4) v} r.2 |");

        Assert.Equal(LostBend, made.Skipped);
        var note = BeatOf(screen.Score, 0).Notes[0];
        Assert.Equal((BentPitch, VibratoType.Slight), ((int)note.RealValue, note.Vibrato));
    }

    [Fact]
    public void Roll_AWhammyMoveOfAHeldPart_GoesToTheJoinedNote()
    {
        var (screen, _) = RollJoined("7.3 -.3{tb (0 -4)} 7.3 r |");

        Assert.Contains("-4", Curve(BeatOf(screen.Score, 0).WhammyBarPoints), StringComparison.Ordinal);
    }
}
