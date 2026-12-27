using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The notes Harmonize, Chord builder and Remap pitches (voice 2) add play as loud and as marked as the note they come from (QA-L09-005).</summary>
public class NewNoteSoundTests
{
    private const string InC = "\\title \"S\" . :4 3.6 5.6 7.6 8.6 | 8.6 7.6 5.6 3.6 |";
    private const string RestAndNote = "\\title \"S\" . :4 r 5.6 7.6 8.6 |";
    private const string TwoOnLowString = "\\title \"S\" . :4 (0.6 0.4) 0.6 0.6 0.6 |";
    private const int SourceVelocity = 33;
    private const int D3 = 50;

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static Beat BeatOf(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static void MakeSoftPalmMuted(Note note)
    {
        note.Beat.Dynamics = DynamicValue.PP;
        note.Dynamics = DynamicValue.PP;
        note.IsPalmMute = true;
        note.IsLetRing = true;
        note.IsStaccato = true;
        note.Accentuated = AccentuationType.Normal;
        note.IsGhost = true;
        NotePerformances.Set(note, new NotePerformance(Velocity: SourceVelocity));
    }

    private static void AssertSameSound(Note actual)
    {
        Assert.True(actual.IsPalmMute);
        Assert.True(actual.IsLetRing);
        Assert.True(actual.IsStaccato);
        Assert.Equal(AccentuationType.Normal, actual.Accentuated);
        Assert.True(actual.IsGhost);
        Assert.Equal(SourceVelocity, NotePerformances.Get(actual)?.Velocity);
        Assert.Equal(DynamicValue.PP, actual.Dynamics);
    }

    [Fact]
    public void Harmonize_GivesTheNewNoteTheLoudnessAndTechniquesOfTheNoteItComesFrom()
    {
        var screen = Open(InC);
        var source = BeatOf(screen.Score, 0, 0).Notes[0];
        MakeSoftPalmMuted(source);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var tool = EditorTools.Registry.ForAction(EditorAction.Harmonize)!;

        var result = tool.Run(screen, ToolValues.Defaults(tool.Fields));

        Assert.True(result.Success, result.Message);
        AssertSameSound(BeatOf(screen.Score, 0, 0).Notes.Single(note => note != source));
        Assert.All(BeatOf(screen.Score, 0, 1).Notes, note => Assert.False(note.IsPalmMute));
    }

    [Fact]
    public void ChordBuilder_GivesEveryChordNoteTheSoundOfTheBeatsFirstNote_AndARestsChordTheBeatsDynamics()
    {
        var screen = Open(RestAndNote);
        MakeSoftPalmMuted(BeatOf(screen.Score, 0, 1).Notes[0]);
        BeatOf(screen.Score, 0, 0).Dynamics = DynamicValue.PPP;
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var spec = new ChordSpec(0, ChordQualities.Find("Major")!) { Voicing = ChordVoicing.GuitarShape };

        var result = screen.Apply(new ChordBuilderCommand(screen.Selection.Items, spec));

        Assert.True(result.Success, result.Message);
        Assert.All(BeatOf(screen.Score, 0, 1).Notes, AssertSameSound);
        Assert.All(BeatOf(screen.Score, 0, 0).Notes, note => Assert.Equal(DynamicValue.PPP, note.Dynamics));
        Assert.All(BeatOf(screen.Score, 0, 0).Notes, note => Assert.False(note.IsPalmMute));
    }

    [Fact]
    public void RemapPitches_ANoteMovedToVoice2KeepsItsLoudnessAndTechniques()
    {
        // D3 becomes E2, whose only string is taken, so it goes to voice 2.
        var score = TestSongs.FromAlphaTex(TwoOnLowString);
        MakeSoftPalmMuted(BeatOf(score, 0, 0).Notes.Single(note => (int)note.RealValue == D3));
        Assert.True(PitchRemap.TryParse("D3>E2", out var table, out string error), error);
        var command = new RemapPitchesCommand([new SelectedItem(NoteCommandTests.Beat(0, 0), null)], table);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        AssertSameSound(score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats[0].Notes.Single());
    }

    [Fact]
    public void ResizedBeat_NewNotesWithNoSourceNoteTakeTheDynamicsOfTheBeat()
    {
        // Reverse puts the two-note chord on the last beat, which had one soft note: the added note is soft too.
        var screen = Open("\\title \"S\" . :4 (3.6 5.5) 5.6 7.6 0.6 |");
        var last = BeatOf(screen.Score, 0, 3);
        last.Dynamics = DynamicValue.PP;
        last.Notes[0].Dynamics = DynamicValue.PP;
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        var result = screen.Apply(new ReversePitchesCommand(screen.Selection.Items));

        Assert.True(result.Success, result.Message);
        Assert.Equal(2, last.Notes.Count);
        Assert.All(last.Notes, note => Assert.Equal(DynamicValue.PP, note.Dynamics));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReverseAndRotate_OfAChordAndASingleNote_KeepLoudnessAndTechniques(bool rotates)
    {
        var screen = Open("\\title \"S\" . :4 (3.6 5.5) 5.6 r r |");
        foreach (var note in BeatOf(screen.Score, 0, 0).Notes.Concat(BeatOf(screen.Score, 0, 1).Notes))
        {
            MakeSoftPalmMuted(note);
        }

        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var before = EditTestHelper.SavedContent(screen.Score);
        IEditCommand command = rotates ? new RotatePitchesCommand(screen.Selection.Items, 1) : new ReversePitchesCommand(screen.Selection.Items);

        var result = screen.Apply(command);

        Assert.True(result.Success, result.Message);
        Assert.Single(BeatOf(screen.Score, 0, 0).Notes);
        Assert.Equal(2, BeatOf(screen.Score, 0, 1).Notes.Count);
        Assert.All(BeatOf(screen.Score, 0, 0).Notes.Concat(BeatOf(screen.Score, 0, 1).Notes), AssertSameSound);
        screen.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    private const string Rests = "\\title \"S\" . :4 0.6 r r r |";

    private static Note NoteOn(Score score, int beat, int stringNumber) => BeatOf(score, 0, beat).GetNoteOnString(stringNumber)!;

    private static NotePerformance? ValuesAfter(Score score, IEditCommand command, Func<Note> added)
    {
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
        return NotePerformances.Get(added());
    }

    [Fact]
    public void AFretAddedToAChord_TakesTheVelocityAndStartOfTheChord()
    {
        var score = TestSongs.FromAlphaTex("\\title \"S\" . :4 (0.6 2.5) r r r |");
        BeatOf(score, 0, 0).Notes.ToList().ForEach(note => NotePerformances.Set(note, new NotePerformance(45, 38)));

        var values = ValuesAfter(score, new AddChordNoteCommand(NoteCommandTests.Beat(0, 0), 3, 2), () => NoteOn(score, 0, 3));

        Assert.Equal(45, values?.Velocity);
        Assert.Equal(38, values?.OffsetTicks);
    }

    [Fact]
    public void AFretTypedIntoAStrummedChord_StartsWithTheNearestString()
    {
        var score = TestSongs.FromAlphaTex("\\title \"S\" . :4 (0.6 2.5 2.4) r r r |");
        foreach (var note in BeatOf(score, 0, 0).Notes)
        {
            NotePerformances.Set(note, new NotePerformance(45, ((int)note.String - 1) * 20));
        }

        var values = ValuesAfter(score, new SetFretCommand(NoteCommandTests.Beat(0, 0), 4, 0), () => NoteOn(score, 0, 4));

        Assert.Equal(40, values?.OffsetTicks);
    }

    [Fact]
    public void ALetterOnAPianoTrack_TakesTheVelocityOfTheChord()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"P\" \\instrument piano \\tuning piano :4 C4 r r r |");
        var first = BeatOf(score, 0, 0).Notes[0];
        NotePerformances.Set(first, new NotePerformance(45));

        var values = ValuesAfter(score, new SetPitchCommand(NoteCommandTests.Beat(0, 0), 64, StaffPitch.ChooseString), () => BeatOf(score, 0, 0).Notes.Single(note => note != first));

        Assert.Equal(45, values?.Velocity);
    }

    [Fact]
    public void ADrumHitAddedToABeat_IsAsLoudAsTheLoudestHit()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 (36 42) r 38 r |");
        var hits = BeatOf(score, 0, 0).Notes.ToList();
        NotePerformances.Set(hits[0], new NotePerformance(100));
        NotePerformances.Set(hits[1], new NotePerformance(40));

        var values = ValuesAfter(score, new AddDrumHitCommand(NoteCommandTests.Beat(0, 0), 38), () => BeatOf(score, 0, 0).Notes.Single(note => !hits.Contains(note)));

        Assert.Equal(100, values?.Velocity);
    }

    [Fact]
    public void AFretOnARest_TakesOnlyTheVelocityOfTheNoteBefore_AndUndoTakesItAway()
    {
        static Score Soft()
        {
            var song = TestSongs.FromAlphaTex(Rests);
            NotePerformances.Set(BeatOf(song, 0, 0).Notes[0], new NotePerformance(45, 38));
            return song;
        }

        var score = Soft();

        var values = ValuesAfter(score, new SetFretCommand(NoteCommandTests.Beat(0, 1), 1, 5), () => NoteOn(score, 1, 1));

        Assert.Equal(45, values?.Velocity);
        Assert.Equal(0, values?.OffsetTicks);
        EditTestHelper.AssertUndoRestoresBytes(Soft(), new SetFretCommand(NoteCommandTests.Beat(0, 1), 1, 5));
    }

    [Fact]
    public void ANoteBesideAHeldNote_TakesTheVelocityOfTheStartOfThatNote()
    {
        var score = TestSongs.FromAlphaTex("\\title \"S\" . :4 0.6 -.6 r r |");
        NotePerformances.Set(BeatOf(score, 0, 0).Notes[0], new NotePerformance(45, 38));

        var values = ValuesAfter(score, new AddChordNoteCommand(NoteCommandTests.Beat(0, 1), 3, 2), () => NoteOn(score, 1, 3));

        Assert.Equal(45, values?.Velocity);
        Assert.Equal(0, values?.OffsetTicks);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ANewNoteAfterAMarkSetInBetween_OrInASongWithMarksOnly_HasNoExactValues(bool hasExactValues)
    {
        var score = TestSongs.FromAlphaTex(Rests);
        if (hasExactValues)
        {
            NotePerformances.Set(BeatOf(score, 0, 0).Notes[0], new NotePerformance(45));
        }

        Assert.True(new DynamicCommand([new SelectedItem(NoteCommandTests.Beat(0, 1), null)], DynamicValue.P).Apply(score).Success);

        var values = ValuesAfter(score, new SetFretCommand(NoteCommandTests.Beat(0, 2), 1, 5), () => NoteOn(score, 2, 1));

        Assert.Null(values);
    }
}
