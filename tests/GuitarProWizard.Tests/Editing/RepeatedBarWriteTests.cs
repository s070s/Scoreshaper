using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Editing;

/// <summary>What is written into a bar marked "repeat the previous bar" is heard: the bar is written out first (R7-VU08-001).</summary>
[Collection(AlphaTabCollection.Name)]
public class RepeatedBarWriteTests
{
    private const string Header = "\\title \"T\" . ";
    private const string Riff = "1.6 2.6 3.6 4.6";
    private const string Fives = "5.6 5.6 5.6 5.6";
    // Frets 1 to 4 and 5 on the low E string, as MIDI note numbers.
    private const string Played = "41 42 43 44";
    private const string PlayedFives = "45 45 45 45";
    private const string Typed = "47 42 43 44";
    private const int LowestString = 1;
    private const int Quarter = 960;
    private const string BarThree = "Bar 3 repeated the bar before. Its notes are written out now, so you can change them.";

    /// <summary>Notes, a sign, a sign, notes.</summary>
    private static Score Signs() => Marked($":4 {Riff} | r | r | {Fives}", (1, SimileMark.Simple), (2, SimileMark.Simple));

    /// <summary>The song with the signs on the first track; a marked bar holds the empty beat an opened file has there.</summary>
    private static Score Marked(string bars, params (int Bar, SimileMark Mark)[] signs)
    {
        var score = TestSongs.FromAlphaTex(Header + bars);
        foreach (var (index, mark) in signs)
        {
            var bar = score.Tracks[0].Staves[0].Bars[index];
            bar.SimileMark = mark;
            foreach (var beat in bar.Voices.SelectMany(voice => voice.Beats))
            {
                beat.IsEmpty = beat.Notes.Count == 0;
            }

            BarRules.Finish([bar]);
        }

        return score;
    }

    private static BeatPosition At(int bar, int beat = 0, int track = 0) => new(track, 0, bar, 0, beat);

    private static List<SelectedItem> Items(params BeatPosition[] positions) => positions.Select(position => new SelectedItem(position, null)).ToList();

    private static Bar BarOf(Score score, int bar, int track = 0) => score.Tracks[track].Staves[0].Bars[bar];

    private static List<SimileMark> Marks(Score score, int track = 0) => score.Tracks[track].Staves[0].Bars.Select(bar => bar.SimileMark).ToList();

    /// <summary>The MIDI notes that start in each bar of a song in 4/4, as the exported file plays them.</summary>
    private static List<string> Midi(Score score)
    {
        using var stream = new MemoryStream(MidiWriter.ToBytes(score));
        var file = MidiFile.Read(stream);
        long barTicks = 4L * ((TicksPerQuarterNoteTimeDivision)file.TimeDivision).TicksPerQuarterNote;
        var notes = file.GetNotes().ToList();
        return Enumerable.Range(0, score.MasterBars.Count)
            .Select(bar => string.Join(" ", notes.Where(note => note.Time / barTicks == bar).OrderBy(note => note.Time)
                .ThenBy(note => (int)note.NoteNumber).Select(note => (int)note.NoteNumber)))
            .ToList();
    }

    /// <summary>Applies the command after a check that Undo and Redo give the same songs back.</summary>
    private static EditResult Applied(Score score, IEditCommand command)
    {
        EditTestHelper.AssertUndoAndRedo(score, command);
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
        return result;
    }

    [Fact]
    public void TypedIntoTheThirdBar_IsHeard_AndTheSecondSoundsAsBefore()
    {
        var score = Signs();
        Assert.Equal([Played, Played, Played, PlayedFives], Midi(score));

        var result = Applied(score, new SetFretCommand(At(2), LowestString, 7));

        Assert.Equal(BarThree, result.Message);
        Assert.Equal([Played, Played, Typed, PlayedFives], Midi(score));
        Assert.Equal([Played, Played, Typed, PlayedFives], Midi(TrackSongs.RoundTrip(score)));
        Assert.Equal([SimileMark.None, SimileMark.Simple, SimileMark.None, SimileMark.None], Marks(score));
    }

    [Fact]
    public void TypedIntoTheSecondBar_LeavesTheThirdAsItWas()
    {
        var score = Signs();

        var result = Applied(score, new SetFretCommand(At(1), LowestString, 7));

        Assert.StartsWith("Bar 2 repeated the bar before.", result.Message, StringComparison.Ordinal);
        Assert.Equal([Played, Typed, Played, PlayedFives], Midi(score));
        Assert.All(Marks(score), mark => Assert.Equal(SimileMark.None, mark));
    }

    [Fact]
    public void TypedIntoATwoBarSign_BothBarsAreWrittenOut()
    {
        var score = Marked($":4 {Riff} | {Fives} | r | r", (2, SimileMark.FirstOfDouble), (3, SimileMark.SecondOfDouble));

        var result = Applied(score, new SetFretCommand(At(3), LowestString, 7));

        Assert.Equal("Bars 3 and 4 repeated earlier bars. Their notes are written out now, so you can change them.", result.Message);
        Assert.Equal([Played, PlayedFives, Played, "47 45 45 45"], Midi(score));
        Assert.All(Marks(score), mark => Assert.Equal(SimileMark.None, mark));
    }

    [Fact]
    public void TypedIntoTheFirstOfAChainOfSigns_TheOnesBehindSoundAsBefore()
    {
        var score = Marked($":4 {Riff} | r | r | r", (1, SimileMark.Simple), (2, SimileMark.Simple), (3, SimileMark.Simple));

        Applied(score, new SetFretCommand(At(1), LowestString, 7));

        Assert.Equal([Played, Typed, Played, Played], Midi(score));
    }

    [Fact]
    public void TheBarBeforeASign_StillChangesWhatTheMarkedBarsPlay()
    {
        var score = Signs();

        var result = Applied(score, new SetFretCommand(At(0), LowestString, 7));

        Assert.Equal("", result.Message);
        Assert.Equal([Typed, Typed, Typed, PlayedFives], Midi(score));
        Assert.Equal(SimileMark.Simple, BarOf(score, 1).SimileMark);
    }

    [Fact]
    public void ASignOfAnotherTrack_StaysWhenThisTrackIsWritten()
    {
        var score = TestSongs.FromAlphaTex(Header + $"\\track \"A\" :4 {Riff} | r | \\track \"B\" :4 {Fives} | r |");
        BarOf(score, 1).SimileMark = SimileMark.Simple;
        BarOf(score, 1, track: 1).SimileMark = SimileMark.Simple;

        Applied(score, new SetFretCommand(At(1), LowestString, 7));

        Assert.Equal(SimileMark.Simple, BarOf(score, 1, track: 1).SimileMark);
        Assert.Equal(SimileMark.None, BarOf(score, 1).SimileMark);
    }

    [Fact]
    public void ARefusedEdit_LeavesTheSignAndTheSong()
    {
        var score = Signs();
        var before = EditTestHelper.SavedContent(score);

        Assert.False(new AddChordNoteCommand(At(2), 9, 0).Apply(score).Success);
        Assert.False(MoveNoteCommand.ByFrets(At(2), LowestString, 1).Apply(score).Success);
        Assert.False(new RemoveNoteCommand(At(2), LowestString).Apply(score).Success);

        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.Equal(SimileMark.Simple, BarOf(score, 2).SimileMark);
    }

    [Fact]
    public void ATextOnAMarkedBar_LeavesTheSign()
    {
        var score = Signs();

        Assert.True(new SetBeatTextCommand(At(2), "hey").Apply(score).Success);

        Assert.Equal(SimileMark.Simple, BarOf(score, 2).SimileMark);
    }

    [Fact]
    public void ABarThatHoldsNotesOfItsOwnAlready_KeepsThem()
    {
        var score = Marked($":4 {Riff} | {Fives}", (1, SimileMark.Simple));

        Applied(score, new SetFretCommand(At(1), LowestString, 7));

        Assert.Equal([Played, "47 45 45 45"], Midi(score));
    }

    [Fact]
    public void ATieThatOpensTheRepeatedBar_GoesOnWhereTheBarBeforeHoldsTheNote()
    {
        var score = Marked(":4 1.6 1.6 1.6 3.6 | -.6 r r 3.6 | r r r r |", (2, SimileMark.Simple));

        Applied(score, new SetFretCommand(At(2, beat: 3), LowestString, 7));

        Assert.True(BarOf(score, 2).Voices[0].Beats[0].Notes[0].IsTieDestination);
        Assert.Equal("47", Midi(score)[2]);
    }

    [Fact]
    public void ARestIntoAMarkedBar_IsWritten()
    {
        var score = Signs();

        var result = Applied(score, RestCommand.ToRest([At(2)], Duration.Quarter));

        Assert.StartsWith("Bar 3 repeated", result.Message, StringComparison.Ordinal);
        Assert.Equal([Played, Played, "42 43 44", PlayedFives], Midi(score));
    }

    [Fact]
    public void ClearBars_OfAMarkedBar_MakesItSilent()
    {
        var score = Signs();

        Applied(score, new ClearBarsCommand([At(1)]));

        Assert.Equal([Played, "", Played, PlayedFives], Midi(score));
    }

    [Fact]
    public void ATieOnAMarkedBar_WritesItOutFirst()
    {
        var score = Signs();

        var result = Applied(score, new TieCommand([At(1)]));

        Assert.StartsWith("Bar 2 repeated", result.Message, StringComparison.Ordinal);
        Assert.Equal(SimileMark.None, BarOf(score, 1).SimileMark);
        Assert.Equal(Played, Midi(score)[2]);
    }

    [Fact]
    public void ADrumHitIntoAMarkedBar_IsHeardWithTheRepeatedHits()
    {
        var score = Marked("\\track \"D\" \\instrument percussion :4 36 38 42 38 | r", (1, SimileMark.Simple));

        Applied(score, new AddDrumHitCommand(At(1), 42));

        Assert.Equal(["36 38 42 38", "36 42 38 42 38"], Midi(score));
    }

    [Fact]
    public void Paste_OverTwoTracks_LeavesTheSignsItDoesNotWriteInto()
    {
        var score = TestSongs.FromAlphaTex(Header + $"\\track \"A\" :4 {Riff} | r | r | \\track \"B\" :4 {Fives} | {Riff} | r |");
        BarOf(score, 1).SimileMark = SimileMark.Simple;
        BarOf(score, 2, track: 1).SimileMark = SimileMark.Simple;
        var copied = Copy(score, At(0), At(0, track: 1));

        Applied(score, new PasteCommand(copied, At(1)));

        Assert.Equal(SimileMark.None, BarOf(score, 1).SimileMark);
        Assert.Equal(SimileMark.Simple, BarOf(score, 2, track: 1).SimileMark);
    }

    [Fact]
    public void AChordBuiltOnAMarkedBar_IsHeard()
    {
        var score = Signs();

        Applied(score, new ChordBuilderCommand(Items(At(2)), new ChordSpec(0, ChordQualities.Find("Major")!) { Voicing = ChordVoicing.GuitarShape }, "C"));

        Assert.Equal(SimileMark.None, BarOf(score, 2).SimileMark);
        Assert.True(BarOf(score, 2).Voices[0].Beats[0].Notes.Count > 1);
        Assert.Equal(Played, Midi(score)[1]);
    }

    [Fact]
    public void ABeatPutInBeforeASign_PushesTheRepeatedMusicOn()
    {
        var score = Marked($":4 {Riff} | r | r r r r", (1, SimileMark.Simple));

        var result = Applied(score, new InsertBeatCommand(At(0), Duration.Quarter));

        Assert.StartsWith("Bar 2 repeated", result.Message, StringComparison.Ordinal);
        Assert.Equal(["41 42 43", "44 41 42 43", "44"], Midi(score));
    }

    [Fact]
    public void ALongerNoteBeforeASign_PushesTheRepeatedMusicOn()
    {
        var score = Marked($":4 {Riff} | r | r r r r", (1, SimileMark.Simple));

        var result = Applied(score, new SetLengthCommand([At(0)], Duration.Half));

        Assert.StartsWith("Bar 2 repeated", result.Message, StringComparison.Ordinal);
        Assert.Equal(["41 42 43", "44 41 42 43", "44"], Midi(score));
    }

    [Fact]
    public void DisplaceOverASign_MovesTheWholeRepeatedBar()
    {
        var score = Marked($":4 {Riff} | r", (1, SimileMark.Simple));
        var items = Items(At(0), At(0, 1), At(0, 2), At(0, 3), At(1));

        var result = Applied(score, new DisplaceCommand(items, Quarter, DisplaceEdge.Wrap));

        Assert.StartsWith("Bar 2 repeated", result.Message, StringComparison.Ordinal);
        Assert.Equal(["44 41 42 43", "44 41 42 43"], Midi(score));
    }

    [Fact]
    public void RepeatSelected_BeforeASign_KeepsTheRepeatedMusic()
    {
        var score = Marked($":4 {Riff} | r", (1, SimileMark.Simple));
        var items = Items(At(0), At(0, 1), At(0, 2), At(0, 3));

        Applied(score, new RepeatSelectedCommand(items, 1));

        Assert.Equal([Played, Played, Played], Midi(score));
    }

    [Fact]
    public void RetrogradeOverASign_TurnsTheWholeRepeatedBar()
    {
        var score = Marked($":4 {Riff} | r", (1, SimileMark.Simple));
        var items = Items(At(0), At(0, 1), At(0, 2), At(0, 3), At(1));

        Applied(score, new RetrogradeCommand(items));

        Assert.Equal(["44 43 42 41", "44 43 42 41"], Midi(score));
    }

    // ----- Paste -----

    private static ClipboardContent Copy(Score score, params BeatPosition[] positions)
    {
        var copied = ClipboardContent.Copy(score, Items(positions), out string problem);
        Assert.Equal("", problem);
        return copied!;
    }

    private static ClipboardContent CopyBar(Score score, int bar)
    {
        var selection = new Selection();
        selection.SelectBars(score, 0, 0, bar, bar);
        var copied = ClipboardContent.Copy(score, [.. selection.Items], out string problem);
        Assert.Equal("", problem);
        return copied!;
    }

    [Fact]
    public void Paste_OverTheWholeMarkedBar_OnlyTakesTheSignOff()
    {
        var score = Signs();

        var result = Applied(score, new PasteCommand(CopyBar(score, 3), At(1)));

        Assert.Equal("", result.Message);
        Assert.Equal([Played, PlayedFives, Played, PlayedFives], Midi(score));
    }

    [Fact]
    public void Paste_OfOneBeatIntoAMarkedBar_WritesItOutFirst()
    {
        var score = Signs();

        var result = Applied(score, new PasteCommand(Copy(score, At(3)), At(1)));

        Assert.StartsWith("Bar 2 repeated", result.Message, StringComparison.Ordinal);
        Assert.Equal([Played, "45 42 43 44", Played, PlayedFives], Midi(score));
    }

    [Fact]
    public void Paste_ByTimeIntoAMarkedBar_KeepsTheRestOfTheRepeatedBar()
    {
        var score = Signs();
        var copied = Copy(score, At(3, 0), At(3, 1), At(3, 2), At(3, 3));

        Applied(score, new PasteCommand(copied, At(0, 2)));

        Assert.Equal(["41 42 45 45", "45 45 43 44", Played, PlayedFives], Midi(score));
    }

    [Fact]
    public void Paste_ByTimeOverAMarkedBar_ReplacesItAndWritesOutTheNext()
    {
        var score = Signs();
        var source = TestSongs.FromAlphaTex(Header + $":4 {Fives} | {Fives}");
        var copied = Copy(source, [.. Enumerable.Range(0, 4).Select(beat => At(0, beat)), .. Enumerable.Range(0, 4).Select(beat => At(1, beat))]);

        var result = Applied(score, new PasteCommand(copied, At(0, 2)));

        Assert.StartsWith("Bar 3 repeated", result.Message, StringComparison.Ordinal);
        Assert.Equal(["41 42 45 45", PlayedFives, "45 45 43 44", PlayedFives], Midi(score));
    }

    [Fact]
    public void Paste_BehindTheMarkedBars_LeavesTheirSigns()
    {
        var score = Signs();

        Applied(score, new PasteCommand(CopyBar(score, 0), At(3)));

        Assert.Equal([SimileMark.None, SimileMark.Simple, SimileMark.Simple, SimileMark.None], Marks(score));
    }

    /// <summary>Two silent bars as they are copied: written rests, the second of them as the empty beat of an opened file when asked.</summary>
    private static ClipboardContent SilentBars(bool isEmptySpace)
    {
        var source = isEmptySpace ? Marked(":4 r r r r | r", (1, SimileMark.None)) : TestSongs.FromAlphaTex(Header + ":4 r r r r | r r r r");
        var selection = new Selection();
        selection.SelectBars(source, 0, 0, 0, 1);
        var copied = ClipboardContent.Copy(source, [.. selection.Items], out string problem);
        Assert.Equal("", problem);
        return copied!;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Paste_OfASilentBar_SilencesTheMarkedBar_AndTheNextSoundsAsBefore(bool isEmptySpace)
    {
        var score = Marked($":4 {Riff} | r | r | r", (1, SimileMark.Simple), (2, SimileMark.Simple), (3, SimileMark.Simple));

        Applied(score, new PasteCommand(SilentBars(isEmptySpace), At(1)));

        Assert.Equal([Played, "", "", Played], Midi(score));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Paste_OfASilentBarOfOneVoice_LeavesTheOtherVoiceSounding(bool isEmptySpace)
    {
        var score = Marked($":4 {Riff} | r | r r r r | \\voice :2 0.5 2.5 | r | r r r r", (1, SimileMark.Simple));

        Applied(score, new PasteCommand(SilentBars(isEmptySpace), At(1)));

        Assert.Equal("45 47", Midi(score)[1]);
    }

    [Fact]
    public void PatternInsert_IntoAMarkedBar_WritesItOutFirst()
    {
        var score = Signs();
        var notes = new PatternNotes(Quarter, false, 0, "Major", [new PatternStep(0, Quarter, [60])]);
        var pattern = new LibraryPattern("P", "", PatternKinds.Notes, new Dictionary<string, string>(), notes);

        var result = Applied(score, new InsertPatternCommand(pattern, Items(At(1)), null));

        Assert.StartsWith("Bar 2 repeated", result.Message, StringComparison.Ordinal);
        Assert.Equal([Played, "60 42 43 44", Played, PlayedFives], Midi(score));
    }

    // ----- Piano roll, typing, the spoken cursor -----

    [Fact]
    public void ARollNoteAddedIntoAMarkedBar_IsHeard()
    {
        var score = Signs();
        var command = new RollChangeCommand(0, 0, 0, [], [new RollNoteChange(8 * Quarter, Quarter, Quarter, 52)], "Add note", Quarter);

        Applied(score, command);

        Assert.Equal(BarThree, command.Notice);
        Assert.Equal([Played, Played, "41 52 42 43 44", PlayedFives], Midi(score));
    }

    private static (EditHistory History, EditorCursor Cursor, NoteEntry Entry) Typing(Score score, int bar)
    {
        var history = new EditHistory(score);
        var cursor = new EditorCursor(score, 0, StaffKind.Tab, bar, 0);
        return (history, cursor, new NoteEntry(score, history, cursor));
    }

    [Fact]
    public void ATypedFret_IsOneStep_WithOneMessage()
    {
        var score = Signs();
        var before = EditTestHelper.SavedContent(score);
        var (history, cursor, entry) = Typing(score, 2);

        var result = entry.TypeFret(7);

        Assert.True(result.Success, result.Message);
        Assert.Equal(BarThree, result.Message);
        Assert.Equal(1, history.UndoSteps);
        Assert.Equal((2, 0), (cursor.Bar, cursor.Beat));
        var after = EditTestHelper.SavedContent(score);
        history.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.True(history.Redo().Success);
        Assert.Equal(after, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ARefusedEntry_LeavesTheSignAndTheRedoList()
    {
        var score = Signs();
        var (history, _, entry) = Typing(score, 2);
        Assert.True(history.Do(new SetFretCommand(At(3), LowestString, 9)).Success);
        history.Undo();
        var before = EditTestHelper.SavedContent(score);

        var result = entry.EnterNote(position => new AddChordNoteCommand(position, 9, 0));

        Assert.False(result.Success);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.Equal((0, 1), (history.UndoSteps, history.RedoSteps));
    }

    [Fact]
    public void TheSpokenCursor_SaysThatTheBarRepeats()
    {
        var score = Marked($":4 {Riff} | r | r | r", (1, SimileMark.Simple), (2, SimileMark.FirstOfDouble), (3, SimileMark.SecondOfDouble));

        Assert.Contains("repeats the bar before", SpokenCursor.Sentence(score, new EditorCursor(score, 0, StaffKind.Tab, 1, 0)), StringComparison.Ordinal);
        Assert.Contains("repeats the two bars before", SpokenCursor.Sentence(score, new EditorCursor(score, 0, StaffKind.Tab, 2, 0)), StringComparison.Ordinal);
    }
}
