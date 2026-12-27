using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

public class PianoRollModelTests
{
    private const int Quarter = 960;
    private const int FourFourBar = Quarter * 4;
    private const int LowE = 40;
    private const string Plain = "\\title \"T\" . :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |";

    private static RollModel BuildModel(Score score) => RollModel.Build(score, 0, 0);

    private static Note NoteAt(Score score, int bar, int beat, int voice = 0) =>
        score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats[beat].Notes[0];

    private static List<RollNote> AllNotes(RollModel model) =>
        [.. Enumerable.Range(0, model.Time.BarCount).SelectMany(model.NotesInBar)];

    [Fact]
    public void Build_PlainNotes_HaveStartWrittenLengthAndPitch()
    {
        var model = BuildModel(TestSongs.FromAlphaTex(Plain));

        Assert.Equal(8, model.NoteCount);
        var second = model.NotesInBar(0)[1];
        Assert.Equal(Quarter, second.Start);
        Assert.Equal(Quarter, second.WrittenStart);
        Assert.Equal(Quarter, second.WrittenTicks);
        Assert.Equal(Quarter, second.SoundTicks);
        Assert.Equal(LowE + 2, second.Pitch);
        Assert.Equal(FourFourBar + (Quarter * 2), model.NotesInBar(1)[2].Start);
        Assert.Equal(LowE, model.LowestPitch);
        Assert.Equal(LowE + 5, model.HighestPitch);
    }

    [Fact]
    public void Build_GuitarNote_KnowsItsStringAndFret()
    {
        var note = BuildModel(TestSongs.FromAlphaTex(Plain)).NotesInBar(0)[2];

        Assert.Equal(1, note.StringNumber);
        Assert.Equal(3, note.Fret);
        Assert.Equal(1, note.NoteKey);
        Assert.Equal(new BeatPosition(0, 0, 0, 0, 2), note.Position);
        Assert.False(note.IsFaint);
        Assert.False(note.IsTiedChain);
    }

    [Fact]
    public void Build_Chord_GivesOneNotePerPitchSortedLowToHigh()
    {
        var model = BuildModel(TestSongs.FromAlphaTex("\\title \"T\" . :4 (3.5 0.6) r r r |"));

        var notes = model.NotesInBar(0);
        Assert.Equal(2, notes.Count);
        Assert.Equal(0, notes[0].Start);
        Assert.Equal(0, notes[1].Start);
        Assert.True(notes[0].Pitch < notes[1].Pitch);
        Assert.NotEqual(notes[0].NoteKey, notes[1].NoteKey);
    }

    [Fact]
    public void Build_NoteTiedAcrossABarLine_IsOneNoteWithTheSummedLength()
    {
        var model = BuildModel(TestSongs.FromAlphaTex("\\title \"T\" . :2 3.6 0.6 | -.6 r |"));

        Assert.Single(model.NotesInBar(0), note => note.IsTiedChain);
        Assert.Empty(model.NotesInBar(1));
        var tied = model.NotesInBar(0)[1];
        Assert.Equal(Quarter * 2, tied.Start);
        Assert.Equal(Quarter * 2 * 2, tied.WrittenTicks);
        Assert.Equal(tied.WrittenTicks, tied.SoundTicks);
    }

    [Fact]
    public void Build_NoteWithPerformance_ShiftsAndStretchesItAndKeepsTheExactVelocity()
    {
        var score = TestSongs.FromAlphaTex(Plain);
        NotePerformances.Set(NoteAt(score, 0, 1), new NotePerformance(Velocity: 99, OffsetTicks: -30, LengthTicks: 100));

        var note = BuildModel(score).NotesInBar(0).Single(candidate => candidate.WrittenStart == Quarter);

        Assert.Equal(Quarter - 30, note.Start);
        Assert.Equal(Quarter, note.WrittenStart);
        Assert.Equal(Quarter, note.WrittenTicks);
        Assert.Equal(100, note.SoundTicks);
        Assert.Equal(99, note.Velocity);
    }

    [Fact]
    public void Build_NoteWithoutVelocity_GetsTheVelocityOfItsDynamic()
    {
        var score = TestSongs.FromAlphaTex(Plain);
        var note = NoteAt(score, 0, 0);

        Assert.Equal(NoteFilter.VelocityOf(note), BuildModel(score).NotesInBar(0)[0].Velocity);
    }

    [Fact]
    public void Build_DrumTrack_UsesTheDrumNumberAsPitch()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 38 42 49 |");

        var model = BuildModel(score);

        Assert.Equal([36, 38, 42, 49], model.NotesInBar(0).Select(note => note.Pitch));
        Assert.All(model.NotesInBar(0), note => Assert.Null(note.StringNumber));
        Assert.Equal(36, model.LowestPitch);
    }

    [Fact]
    public void Build_SecondVoice_IsFaintAndLeftOutOfTheEditedPitchRange()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 3.6 3.6 3.6 3.6 | r r r r | \\voice :4 0.3 0.3 0.3 0.3 | r r r r |");

        var model = BuildModel(score);
        Assert.Equal(2, score.Tracks[0].Staves[0].Bars[0].Voices.Count);

        var notes = model.NotesInBar(0);
        Assert.Equal(8, notes.Count);
        Assert.Equal(4, notes.Count(note => note.IsFaint));
        Assert.All(notes.Where(note => note.IsFaint), note => Assert.Equal(1, note.Voice));
        Assert.Equal(LowE + 3, model.HighestPitch);
        Assert.Equal(LowE + 3, model.LowestPitch);
    }

    [Fact]
    public void Build_Flags_ShowTheTechniques()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 3.6{v} (3.5{ah}) 3.6{x} (0.6{g}) | :8 3.6 {tu 3} 5.6 {tu 3} 7.6 {tu 3} r r r r r |");

        var model = BuildModel(score);

        var firstBar = model.NotesInBar(0);
        Assert.Contains(firstBar, note => note.HasVibrato);
        Assert.Contains(firstBar, note => note.IsHarmonic);
        Assert.Contains(firstBar, note => note.IsDead);
        Assert.Contains(firstBar, note => note.IsGhost);
        Assert.Contains(model.NotesInBar(1), note => note.InTuplet);
        Assert.DoesNotContain(firstBar, note => note.InTuplet || note.IsGrace);
    }

    [Fact]
    public void NotesIn_FindsALongNoteThatStartedInAnEarlierBar()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 r r r | r r r r | r r r r | 3.6 r r r |");
        NotePerformances.Set(NoteAt(score, 0, 0), new NotePerformance(LengthTicks: FourFourBar * 2 + Quarter));
        var model = BuildModel(score);

        var inThirdBar = model.NotesIn(FourFourBar * 2, FourFourBar * 2 + 10, 0, 127).ToList();
        var inFourthBar = model.NotesIn(FourFourBar * 3, FourFourBar * 3 + 10, 0, 127).ToList();

        Assert.Equal(0, Assert.Single(inThirdBar).WrittenStart);
        Assert.Equal(FourFourBar * 3, Assert.Single(inFourthBar).Start);
    }

    [Fact]
    public void NotesIn_FiltersByTimeAndPitch()
    {
        var model = BuildModel(TestSongs.FromAlphaTex(Plain));

        Assert.Equal(2, model.NotesIn(0, Quarter * 2, 0, 127).Count());
        Assert.Single(model.NotesIn(0, Quarter * 4, LowE + 3, LowE + 3));
        Assert.Empty(model.NotesIn(0, Quarter * 4, LowE + 10, 127));
        Assert.Empty(model.NotesIn(Quarter, Quarter, 0, 127));
    }

    [Fact]
    public void RebuildBars_AfterOneChange_EqualsAFreshBuild()
    {
        var score = TestSongs.FromAlphaTex(Plain);
        var model = BuildModel(score);
        NoteAt(score, 1, 2).Fret = 9;
        NotePerformances.Set(NoteAt(score, 0, 3), new NotePerformance(OffsetTicks: 15));

        model.RebuildBars(score, [1, 0]);

        var fresh = BuildModel(score);
        Assert.Equal(AllNotes(fresh), AllNotes(model));
        Assert.Equal(LowE + 9, model.HighestPitch);
    }

    [Fact]
    public void RebuildBars_AfterAnEditInATieChain_ReadsTheChainFromItsFirstNote()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :1 3.6 | -.6 | -.6 | r |");
        var model = BuildModel(score);
        Assert.Equal(FourFourBar * 3, model.NotesInBar(0)[0].WrittenTicks);
        NoteAt(score, 2, 0).IsTieDestination = false;
        NoteAt(score, 2, 0).TieOrigin = null;
        NoteAt(score, 1, 0).TieDestination = null;

        model.RebuildBars(score, [2]);

        Assert.Equal(AllNotes(BuildModel(score)), AllNotes(model));
    }

    [Fact]
    public void RebuildBars_WhenABarIsAdded_ReadsEverything()
    {
        var score = TestSongs.FromAlphaTex(Plain);
        var model = BuildModel(score);
        var longer = TestSongs.FromAlphaTex(Plain + " 7.6 7.6 7.6 7.6 |");

        model.RebuildBars(longer, [2]);

        Assert.Equal(3, model.Time.BarCount);
        Assert.Equal(AllNotes(BuildModel(longer)), AllNotes(model));
    }

    [Fact]
    public void Find_ReturnsTheNoteOfASelectionItem_OrNull()
    {
        var score = TestSongs.FromAlphaTex(Plain);
        var model = BuildModel(score);
        var selection = new Selection();
        selection.SelectNote(NoteAt(score, 1, 3));

        var found = model.Find(selection.Items[0]);

        Assert.NotNull(found);
        Assert.Equal(FourFourBar + (Quarter * 3), found.Start);
        Assert.Equal(selection.Items[0], found.Item);
        Assert.Null(model.Find(new SelectedItem(found.Position, null)));
        Assert.Null(model.Find(new SelectedItem(found.Position with { Bar = 9 }, found.NoteKey)));
        Assert.Null(model.Find(new SelectedItem(found.Position with { Track = 3 }, found.NoteKey)));
    }

    [Theory]
    [InlineData("\\title \"T\" . :4 0.6{lr} r r r | r.1 | :4 0.6 r r r | r.1 |")]
    [InlineData("\\title \"T\" . :4 0.6{lr} r r r | r.1 | r.1 | :4 0.6 r r r |")]
    public void RebuildBars_WhenANoteStoppingALetRingComesOrGoes_ReadsTheRingingNoteAgain(string song)
    {
        var score = TestSongs.FromAlphaTex(song);
        var model = BuildModel(score);
        var third = score.Tracks[0].Staves[0].Bars[2].Voices[0].Beats[0];
        if (third.Notes.Count > 0)
        {
            third.RemoveNote(third.Notes[0]);
        }
        else
        {
            third.AddNote(new Note { Fret = 0, String = NoteAt(score, 0, 0).String });
        }

        model.RebuildBars(score, [2]);

        Assert.Equal(AllNotes(BuildModel(score)), AllNotes(model));
    }

    [Fact]
    public void RebuildBars_AfterATieIsTakenOffThreeBarsFromItsStart_ReadsTheFirstNoteAgain()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 r r r | r.1 | r.1 | :4 0.6 r r r |");
        var first = NoteAt(score, 0, 0);
        var last = NoteAt(score, 3, 0);
        (last.IsTieDestination, last.TieOrigin, first.TieDestination) = (true, first, last);
        var model = BuildModel(score);
        (last.IsTieDestination, last.TieOrigin, first.TieDestination) = (false, null, null);

        model.RebuildBars(score, [3]);

        Assert.Equal(AllNotes(BuildModel(score)), AllNotes(model));
    }

}
