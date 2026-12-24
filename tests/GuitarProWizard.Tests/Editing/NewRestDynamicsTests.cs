using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A new rest takes the loudness of the last beat with notes before it, so a note typed on it sounds like the music around it and draws no "f".</summary>
public sealed class NewRestDynamicsTests
{
    private const string TwoBars = "0.6 2.6 3.6 5.6 | 7.6 7.6 7.6 7.6 |";

    private static Score Soft(string song)
    {
        var score = TestSongs.FromAlphaTex(song);
        foreach (var beat in score.Tracks.SelectMany(ScoreFacts.AllBeats))
        {
            beat.Dynamics = DynamicValue.P;
            beat.Notes.ToList().ForEach(note => note.Dynamics = DynamicValue.P);
        }

        return score;
    }

    private static IList<Beat> Beats(Score score, int bar, int voice = 0) => score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats;

    private static void AssertSoft(IEnumerable<Beat> beats) => Assert.All(beats, beat => Assert.Equal(DynamicValue.P, beat.Dynamics));

    private static List<SelectedItem> Items(params (int Bar, int Beat)[] places) => [.. places.Select(place => new SelectedItem(Beat(place.Bar, place.Beat), null))];

    /// <summary>Applies the command, checks that one Undo gives the song back, applies it again and returns the reopened song.</summary>
    private static Score Applied(Score score, IEditCommand command)
    {
        var before = EditTestHelper.SavedContent(score);
        var history = new EditHistory(score);
        var result = history.Do(command);
        Assert.True(result.Success, result.Message);
        history.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        history.Redo();
        return TestSongs.RoundTrip(score);
    }

    private static (EditorCursor Cursor, NoteEntry Entry) Typing(Score score, int bar = 0, int beat = 0)
    {
        var cursor = new EditorCursor(score, 0, StaffKind.Tab, bar, beat, LowestString, 45);
        return (cursor, new NoteEntry(score, new EditHistory(score), cursor, TimeProvider.System));
    }

    private static void AssertTypedSoft(Beat beat)
    {
        Assert.NotEmpty(beat.Notes);
        Assert.Equal(DynamicValue.P, beat.Dynamics);
        Assert.Null(DynamicCommand.MarkOf(beat));
    }

    [Fact]
    public void ANoteTypedAtTheEndOfTheSong_IsSoft_AlsoAfterARestThatIsLoud()
    {
        var score = Soft(Song("0.6 2.6 3.6 r |"));
        Beats(score, 0)[3].Dynamics = DynamicValue.F;
        var (cursor, entry) = Typing(score, beat: 3);
        cursor.NextBeat();

        Assert.True(entry.TypeFret(5).Success);

        var reopened = TestSongs.RoundTrip(score);
        Assert.NotEmpty(Beats(reopened, 1)[0].Notes);
        AssertSoft(Beats(score, 1));
        AssertSoft(Beats(reopened, 1));
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(0, 0)]
    public void BarsFromInsertBar_AreSoft(int before, int newBar)
    {
        var score = Soft(Song(TwoBars));

        var reopened = Applied(score, new InsertBarsCommand(before, 1));

        AssertSoft(Beats(score, before == 0 ? newBar : before));
        AssertSoft(Beats(reopened, before));
    }

    [Fact]
    public void AClearedBar_KeepsItsLoudness()
    {
        var score = Soft(Song("0.6 2.6 3.6 5.6 |"));

        var reopened = Applied(score, new ClearBarsCommand([Beat(0, 0)]));

        AssertSoft(Beats(reopened, 0));
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 0)]
    public void ANoteTypedInInsertMode_IsSoft_AndTheNoteAfterItGetsNoMark(int bar, int beat)
    {
        var score = Soft(Song("0.6 2.6 3.6 r | 7.6 7.6 7.6 r |"));
        var (_, entry) = Typing(score, bar, beat);
        entry.IsInsertMode = true;

        Assert.True(entry.TypeFret(5).Success);

        AssertTypedSoft(Beats(score, bar)[beat]);
        Assert.Null(DynamicCommand.MarkOf(Beats(score, bar)[beat + 1]));
        AssertSoft(Beats(TestSongs.RoundTrip(score), bar));
    }

    [Fact]
    public void RestsLeftByALengthPush_AreSoft()
    {
        var score = Soft(Song("0.6 2.6 3.6 5.6 |"));

        var reopened = Applied(score, new SetLengthCommand([Beat(0, 0)], Duration.Half));

        AssertSoft(Beats(score, 1));
        AssertSoft(Beats(reopened, 1));
    }

    [Fact]
    public void RestsFromRhythmicDisplacement_AreSoft()
    {
        var score = Soft(Song("0.6 2.6 3.6 r |"));

        var reopened = Applied(score, new DisplaceCommand(Items((0, 0), (0, 1), (0, 2), (0, 3)), 480, DisplaceEdge.Cut));

        Assert.Empty(Beats(reopened, 0)[0].Notes);
        AssertSoft(Beats(score, 0));
        AssertSoft(Beats(reopened, 0));
    }

    [Fact]
    public void ANewSecondVoice_IsSoft()
    {
        var score = Soft(Song(TwoBars));

        var reopened = Applied(score, new AddVoiceCommand(Beat(1, 0), 1));

        AssertSoft(Beats(score, 1, voice: 1));
        AssertSoft(Beats(reopened, 1, voice: 1));
    }

    [Fact]
    public void TheRestsOfMoveToVoice_AreSoft()
    {
        var score = Soft(Song(TwoBars));

        var reopened = Applied(score, new MoveToVoiceCommand(Items((0, 1), (0, 2)), 2));

        AssertSoft(Beats(score, 0, voice: 1));
        AssertSoft(Beats(score, 0));
        AssertSoft(Beats(reopened, 0, voice: 1));
    }

    [Fact]
    public void TheRestsOfSplitIntoVoices_AreSoft()
    {
        var score = Soft(Song(TwoBars));
        var held = Beats(score, 0)[1].Notes[0];
        NotePerformances.Set(held, new NotePerformance(LengthTicks: 1920));

        var reopened = Applied(score, new SplitIntoVoicesCommand(Items((0, 0), (0, 1), (0, 2), (0, 3))));

        Assert.Contains(Beats(reopened, 0, voice: 1), beat => beat.Notes.Count == 0);
        AssertSoft(Beats(score, 0, voice: 1));
        AssertSoft(Beats(reopened, 0, voice: 1));
    }

    [Fact]
    public void JoinBars_FillsAnUnusedVoiceSoftly()
    {
        var score = Soft("\\title \"T\" . :4 0.6 2.6 3.6 5.6 | 7.6 7.6 7.6 7.6 | \\voice r.1 | :2 0.5 2.5 |");
        var first = score.Tracks[0].Staves[0].Bars[0].Voices[1];
        first.Beats.Clear();
        ScoreFacts.AddEmptyBeat(first);
        BarRules.Finish([first.Bar]);

        Applied(score, new JoinBarsCommand(0, 1));

        AssertSoft(Beats(score, 0, voice: 1));
    }

    [Fact]
    public void SplitBar_CutsARestSoftly()
    {
        var score = Soft(Song("0.6 r.2 5.6.4 |"));

        var reopened = Applied(score, new SplitBarCommand(Beat(0, 1)));

        AssertSoft(Beats(score, 0));
        AssertSoft(Beats(reopened, 1));
    }

    [Fact]
    public void ASongWithoutMarks_StaysForte()
    {
        var score = TestSongs.FromAlphaTex(Song(TwoBars));

        Assert.True(new MoveToVoiceCommand(Items((0, 1)), 2).Apply(score).Success);
        Assert.True(new InsertBarsCommand(1, 1).Apply(score).Success);

        var all = score.Tracks.SelectMany(ScoreFacts.AllBeats);
        Assert.All(all, beat => Assert.Equal(DynamicValue.F, beat.Dynamics));
    }
}
