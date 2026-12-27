using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Chord boxes and tuning: a box drawn from the notes moves with them when the tuning changes (Keep the sound), any other box is kept as a drawing and flagged "Tuning changed", a paste across other strings keeps the name and asks for From notes, and each beat has its own box.</summary>
[Collection(AlphaTabCollection.Name)]
public class ChordBoxTuningTests
{
    private static readonly int[] DropD = [38, 45, 50, 55, 59, 64];

    // Track 1: E minor on beat 1 and the same notes on beat 2. Track 2 (standard) and track 3 (drop D) hold rests.
    private const string Notes = "\\title \"T\" . \\track \"G\" :4 (0.6 2.5 2.4 0.3 0.2 0.1) (0.6 2.5 2.4 0.3 0.2 0.1) r r | \\track \"S\" :4 r r r r | \\track \"D\" \\tuning E4 B3 G3 D3 A2 D2 :4 r r r r |";

    private static Score Song() => TestSongs.FromAlphaTex(Notes);

    private static Beat BeatOf(Score score, int track, int beat) => score.Tracks[track].Staves[0].Bars[0].Voices[0].Beats[beat];

    private static SelectedItem Item(Score score, int track, int beat) => new(BeatPosition.Of(BeatOf(score, track, beat)), null);

    private static string FretsOf(Beat beat) => string.Join(",", ChordBox.Of(beat.Chord)?.Frets ?? []);

    private static string NoteFrets(Beat beat) => string.Join(",", Enumerable.Range(1, 6).Select(number => beat.GetNoteOnString(number) is { } note ? (int)note.Fret : -1));

    [Fact]
    public void KeepTheSound_MovesTheDotsOfABoxDrawnFromTheNotes_WithTheNotes_AndUndoPutsThemBack()
    {
        var score = Song();
        var beat = BeatOf(score, 0, 0);
        Assert.True(new SetChordBoxCommand([Item(score, 0, 0)], ChordBox.FromNotes(beat, "Em")).Apply(score).Success);
        Assert.Equal("0,2,2,0,0,0", FretsOf(beat));
        var tuning = new SetTuningCommand(0, DropD, 0, TuningKeep.Sound);

        Assert.True(tuning.Apply(score).Success);

        Assert.Equal(NoteFrets(beat), FretsOf(beat));
        Assert.NotEqual("0,2,2,0,0,0", FretsOf(beat));
        Assert.Equal("Em", beat.Chord!.Name);
        Assert.False(new ChordBoxWindowState(beat).TuningChanged);
        Assert.Equal(NoteFrets(beat), FretsOf(BeatOf(TestSongs.RoundTrip(score), 0, 0)));

        tuning.Undo(score);
        Assert.Equal("0,2,2,0,0,0", FretsOf(beat));
    }

    [Fact]
    public void ABoxThatDoesNotComeFromTheNotes_IsKeptAsADrawing_AndFlaggedUntilItIsEdited()
    {
        var score = Song();
        var beat = BeatOf(score, 0, 0);
        var drawn = ChordBox.FromName(score.Tracks[0].Staves[0], "Am");
        Assert.True(new SetChordBoxCommand([Item(score, 0, 0)], drawn).Apply(score).Success);
        var tuning = new SetTuningCommand(0, DropD, 0, TuningKeep.Sound);

        Assert.True(tuning.Apply(score).Success);

        Assert.Equal(string.Join(",", drawn.Frets), FretsOf(beat));
        Assert.True(new ChordBoxWindowState(beat).TuningChanged);

        Assert.True(new SetChordBoxCommand([Item(score, 0, 0)], drawn).Apply(score).Success);
        Assert.False(new ChordBoxWindowState(beat).TuningChanged);
    }

    [Fact]
    public void UndoOfTheTuning_TakesTheFlagOff_AndTheChordsItAddedOutOfTheList()
    {
        var score = Song();
        var beat = BeatOf(score, 0, 0);
        Assert.True(new SetChordBoxCommand([Item(score, 0, 0)], ChordBox.FromName(score.Tracks[0].Staves[0], "Am")).Apply(score).Success);
        var chords = score.Tracks[0].Staves[0].Chords!;
        int chordsBefore = chords.Count();
        string idBefore = beat.ChordId!;
        var tuning = new SetTuningCommand(0, DropD, 0, TuningKeep.Sound);
        Assert.True(tuning.Apply(score).Success);

        tuning.Undo(score);

        Assert.Equal(idBefore, beat.ChordId);
        Assert.Equal(chordsBefore, chords.Count());
        Assert.False(new ChordBoxWindowState(beat).TuningChanged);
    }

    [Theory]
    [InlineData(TuningKeep.Frets)]
    [InlineData(TuningKeep.Sound)]
    public void AStringAddedAtTheLowEnd_MovesTheDotsOfADrawnBoxWithItsStrings_AndUndoPutsThemBack(TuningKeep keep)
    {
        var score = Song();
        var beat = BeatOf(score, 0, 0);
        var drawn = ChordBox.FromName(score.Tracks[0].Staves[0], "Am");
        Assert.True(new SetChordBoxCommand([Item(score, 0, 0)], drawn).Apply(score).Success);
        var tuning = new SetTuningCommand(0, [35, 40, 45, 50, 55, 59, 64], 0, keep);

        var result = tuning.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("-1," + string.Join(",", drawn.Frets), FretsOf(beat));
        tuning.Undo(score);
        Assert.Equal(string.Join(",", drawn.Frets), FretsOf(beat));
    }

    [Fact]
    public void ABeatWithOnlyAName_IsNotTouchedByATuningChange()
    {
        var score = Song();
        Assert.True(new SetChordNameCommand([Item(score, 0, 0)], "Em").Apply(score).Success);

        Assert.True(new SetTuningCommand(0, DropD, 0, TuningKeep.Sound).Apply(score).Success);

        Assert.Equal("Em", BeatOf(score, 0, 0).Chord!.Name);
        Assert.Null(ChordBox.Of(BeatOf(score, 0, 0).Chord));
    }

    [Fact]
    public void PasteToATrackWithTheSameStrings_KeepsTheBox()
    {
        var score = Song();
        Assert.True(new SetChordBoxCommand([Item(score, 0, 0)], ChordBox.FromName(score.Tracks[0].Staves[0], "Am")).Apply(score).Success);
        var copied = ClipboardContent.Copy(score, [Item(score, 0, 0)], out string problem);
        Assert.Equal("", problem);

        var result = new PasteCommand(copied!, new BeatPosition(1, 0, 0, 0, 0)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        Assert.Equal(FretsOf(BeatOf(score, 0, 0)), FretsOf(BeatOf(score, 1, 0)));
        Assert.Equal("Am", BeatOf(score, 1, 0).Chord!.Name);
    }

    [Fact]
    public void PasteToATrackWithAnotherTuning_KeepsTheNameOnly_AndSaysTuningDiffers()
    {
        var score = Song();
        Assert.True(new SetChordBoxCommand([Item(score, 0, 0)], ChordBox.FromName(score.Tracks[0].Staves[0], "Am")).Apply(score).Success);
        var copied = ClipboardContent.Copy(score, [Item(score, 0, 0)], out _);
        var paste = new PasteCommand(copied!, new BeatPosition(2, 0, 0, 0, 0));

        var result = paste.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("Tuning differs: 1 chord box was not copied, only the chord name. Open Chord box… and choose From notes to draw it on these strings.", result.Message);
        Assert.Equal("Am", BeatOf(score, 2, 0).Chord!.Name);
        Assert.Null(ChordBox.Of(BeatOf(score, 2, 0).Chord));
        int chordsAfter = score.Tracks[2].Staves[0].Chords!.Count();
        paste.Undo(score);
        Assert.True(chordsAfter > score.Tracks[2].Staves[0].Chords!.Count());
        Assert.Null(BeatOf(score, 2, 0).Chord);
    }

    [Fact]
    public void EachBeatHasItsOwnBox_EditingOneNeverChangesAnotherWithTheSameName()
    {
        var score = Song();
        var staff = score.Tracks[0].Staves[0];
        Assert.True(new SetChordBoxCommand([Item(score, 0, 0), Item(score, 0, 1)], ChordBox.FromName(staff, "Am")).Apply(score).Success);
        string second = FretsOf(BeatOf(score, 0, 1));

        Assert.True(new SetChordBoxCommand([Item(score, 0, 0)], ChordBox.FromNotes(BeatOf(score, 0, 0), "Am")).Apply(score).Success);

        Assert.Equal(second, FretsOf(BeatOf(score, 0, 1)));
        Assert.NotEqual(second, FretsOf(BeatOf(score, 0, 0)));
    }

    private static readonly int[] Standard = [40, 45, 50, 55, 59, 64];

    private static Score SongWithADrawnBox()
    {
        var score = Song();
        Assert.True(new SetChordBoxCommand([Item(score, 0, 0)], ChordBox.FromName(score.Tracks[0].Staves[0], "Am")).Apply(score).Success);
        return score;
    }

    private static void Retune(Score score, int[] strings) => Assert.True(new SetTuningCommand(0, strings, 0, TuningKeep.Sound).Apply(score).Success);

    private static bool SaysTuningChanged(Score score) => new ChordBoxWindowState(BeatOf(score, 0, 0)).TuningChanged;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheOldStringsBack_TakeTheSentenceAway_AlsoAfterSaveAndOpen_AndUndoBringsItAgain(bool isReopened)
    {
        var score = SongWithADrawnBox();
        Retune(score, DropD);
        score = isReopened ? TestSongs.RoundTrip(score) : score;
        Assert.True(SaysTuningChanged(score));
        var back = new SetTuningCommand(0, Standard, 0, TuningKeep.Sound);

        Assert.True(back.Apply(score).Success);

        Assert.False(SaysTuningChanged(score));
        back.Undo(score);
        Assert.True(SaysTuningChanged(score));
    }

    [Fact]
    public void ACapoPutOnAndTakenOff_TakesTheSentenceAway()
    {
        var score = SongWithADrawnBox();
        Assert.True(new SetCapoCommand(0, 2, TuningKeep.Frets).Apply(score).Success);
        Assert.True(SaysTuningChanged(score));

        Assert.True(new SetCapoCommand(0, 0, TuningKeep.Frets).Apply(score).Success);

        Assert.False(SaysTuningChanged(score));
    }

    [Fact]
    public void TwoDifferentChanges_KeepTheSentence_AndTheFirstStringsStillCount()
    {
        var score = SongWithADrawnBox();
        Retune(score, DropD);

        Retune(score, [38, 45, 50, 55, 59, 62]);

        Assert.True(SaysTuningChanged(score));
        Retune(score, Standard);
        Assert.False(SaysTuningChanged(score));
    }

    [Fact]
    public void AnOlderEndingWithoutStrings_GoesOnCountingAsChanged()
    {
        var score = SongWithADrawnBox();
        BeatOf(score, 0, 0).ChordId += ":tuning";

        Assert.True(ChordBoxTuning.IsDrawnForOtherStrings(BeatOf(score, 0, 0).ChordId, score.Tracks[0].Staves[0]));
    }


    private static Score SongWithAHiddenBox()
    {
        var score = SongWithADrawnBox();
        BeatOf(score, 0, 0).Chord!.ShowDiagram = false;
        return score;
    }

    private static EditResult CopyAndPaste(Score score, int toTrack, int toBeat)
    {
        var copied = ClipboardContent.Copy(score, [Item(score, 0, 0)], out _);
        return new PasteCommand(copied!, new BeatPosition(toTrack, 0, 0, 0, toBeat)).Apply(score);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AHiddenBox_IsStillHiddenAfterAPaste_AlsoAfterACut(bool isCut)
    {
        var score = SongWithAHiddenBox();
        var items = new List<SelectedItem> { Item(score, 0, 0) };
        var copied = ClipboardContent.Copy(score, items, out _);
        if (isCut)
        {
            Assert.True(new CutCommand(items).Apply(score).Success);
        }

        var result = new PasteCommand(copied!, new BeatPosition(0, 0, 0, 0, 1)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("Am", BeatOf(score, 0, 1).Chord!.Name);
        Assert.False(BeatOf(score, 0, 1).Chord!.ShowDiagram);
    }

    [Fact]
    public void AShownBoxPastedTwice_KeepsItsFingersAndBarres_AsOneChordOfTheList_AndUndoEmptiesTheList()
    {
        var score = Song();
        var staff = score.Tracks[0].Staves[0];
        staff.AddChord("box", new Chord { Name = "F", FirstFret = 1, ShowDiagram = true, ShowFingering = true, Strings = [1, 1, 2, 3, 3, 1], BarreFrets = [1, 3] });
        BeatOf(score, 0, 0).ChordId = "box";
        var target = score.Tracks[1].Staves[0];
        var copied = ClipboardContent.Copy(score, [Item(score, 0, 0)], out _);
        var first = new PasteCommand(copied!, new BeatPosition(1, 0, 0, 0, 0));
        var second = new PasteCommand(copied!, new BeatPosition(1, 0, 0, 0, 1));

        Assert.True(first.Apply(score).Success);
        Assert.True(second.Apply(score).Success);

        Assert.Equal(BeatOf(score, 0, 0).Chord!.UniqueId, BeatOf(score, 1, 0).Chord!.UniqueId);
        Assert.Equal(BeatOf(score, 1, 0).ChordId, BeatOf(score, 1, 1).ChordId);
        Assert.Single(target.Chords!.Keys());
        second.Undo(score);
        first.Undo(score);
        Assert.Empty(target.Chords!.Keys());
    }

    [Fact]
    public void PasteToAnotherTuning_WithOnlyAHiddenBox_KeepsTheName_AndSaysNothing()
    {
        var score = SongWithAHiddenBox();

        var result = CopyAndPaste(score, 2, 0);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        Assert.Equal("Am", BeatOf(score, 2, 0).Chord!.Name);
        Assert.Null(ChordBox.Of(BeatOf(score, 2, 0).Chord));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ANewTuning_LeavesAHiddenBoxHidden_AndUnflagged(bool isDrawnFromTheNotes)
    {
        var score = Song();
        var beat = BeatOf(score, 0, 0);
        var box = isDrawnFromTheNotes ? ChordBox.FromNotes(beat, "Em") : ChordBox.FromName(score.Tracks[0].Staves[0], "Am");
        Assert.True(new SetChordBoxCommand([Item(score, 0, 0)], box).Apply(score).Success);
        beat.Chord!.ShowDiagram = false;

        Retune(score, DropD);

        Assert.False(beat.Chord!.ShowDiagram);
        Assert.False(SaysTuningChanged(score));
    }

    [Fact]
    public void TheWindowOnAHiddenBox_OpensWithTheShapeOfTheName()
    {
        var score = Song();
        var staff = score.Tracks[0].Staves[0];
        staff.AddChord("box", new Chord { Name = "Am", FirstFret = 1, ShowDiagram = false, Strings = [3, 3, 3, 3, 3, 3] });
        BeatOf(score, 0, 0).ChordId = "box";

        var state = new ChordBoxWindowState(BeatOf(score, 0, 0));

        Assert.Equal(ChordBox.FromName(staff, "Am").Frets, state.ToBox().Frets);
    }
}
