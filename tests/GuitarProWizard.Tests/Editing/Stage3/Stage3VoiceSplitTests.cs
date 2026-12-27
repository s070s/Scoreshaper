using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>Split into voices (Voice menu): notes that sound on over a later note go to another voice, by time; kept by a Guitar Pro save, one undo step, sounding notes unchanged.</summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3VoiceSplitTests
{
    private const int Quarter = 960;
    private const int Bar = 4 * Quarter;

    private const string OneVoice = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";

    private static Score Song(string alphaTex) => TestSongs.FromAlphaTex(alphaTex);

    /// <summary>Every bar: each voice that is not empty, as "its notes' frets (r for a rest beat)".</summary>
    private static string Read(Score score) => string.Join(" / ", score.Tracks[0].Staves[0].Bars.Select(bar =>
    {
        var voices = bar.Voices.Select((voice, index) => (voice, index)).Where(entry => !entry.voice.IsEmpty).Select(entry =>
            $"v{entry.index + 1} " + string.Join(",", entry.voice.Beats.Select(beat => beat.Notes.Count == 0 ? "r" : string.Join("+", beat.Notes.Select(note => note.Fret)))));
        return $"{bar.Index + 1}: {string.Join(" ; ", voices)}";
    }));

    /// <summary>What sounds, whatever voice holds it: bar, start in ticks, fret, tied or not, length, sorted.</summary>
    private static List<string> Sounding(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes.Select(note =>
            $"{beat.Voice.Bar.Index}@{Math.Round(beat.DisplayStart)}:{note.Fret}{(note.IsTieDestination ? "~" : "")}:{Math.Round(beat.DisplayDuration)}")).Order()];

    /// <summary>The MIDI sound length of every note, in the order of the song (a split must not change it).</summary>
    private static List<int?> SoundLengths(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).OrderBy(beat => beat.Voice.Bar.Index).ThenBy(beat => beat.DisplayStart)
            .SelectMany(beat => beat.Notes).Select(note => NotePerformances.Get(note)?.LengthTicks)];

    /// <summary>Makes the first note of the beat sound for <paramref name="ticks"/>, whatever its written length.</summary>
    private static void Ring(Score score, int bar, int beat, int ticks) =>
        NotePerformances.Set(score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes[0], new NotePerformance(LengthTicks: ticks));

    private static EditorScreen Open(Score score) => new(new EditorSong(score, "", SongPlace.New, [], []));

    private static SelectedItem Item(int bar, int voice, int beat) => new(new BeatPosition(0, 0, bar, voice, beat), null);

    private static SplitIntoVoicesCommand SplitAllOfBar(int bar, int beats) =>
        new([.. Enumerable.Range(0, beats).Select(beat => Item(bar, 0, beat))]);

    [Fact]
    public void Split_ANoteThatSoundsOverTheNextOne_SendsTheNextOneToVoiceTwo_KeptByASave_AndUndoneByUndo()
    {
        var score = Song(OneVoice);
        Ring(score, 0, 0, 2 * Quarter);
        var sounding = Sounding(score);
        var lengths = SoundLengths(score);

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, SplitAllOfBar(0, 4), Read);

        Assert.Equal("1: v1 5,r,7,8 ; v2 r,6,r / 2: v1 5,6,7,8", applied);
        Assert.True(SplitAllOfBar(0, 4).Apply(score).Success);
        Assert.Equal(sounding, Sounding(score));
        Assert.Equal(sounding, Sounding(TestSongs.RoundTrip(score)));
        Assert.Equal(lengths, SoundLengths(score));
    }

    [Fact]
    public void Split_ALongNote_SendsEveryNoteItCoversToTheSameVoice_WhenTheyDoNotOverlapEachOther()
    {
        var score = Song(OneVoice);
        Ring(score, 0, 0, Bar);
        var sounding = Sounding(score);

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, SplitAllOfBar(0, 4), Read);

        Assert.Equal("1: v1 5,r,r,r ; v2 r,6,7,8 / 2: v1 5,6,7,8", applied);
        Assert.True(SplitAllOfBar(0, 4).Apply(score).Success);
        Assert.Equal(sounding, Sounding(score));
    }

    [Fact]
    public void Split_NotesThatOverlapEachOther_GoToVoiceTwoAndThree_AndASaveKeepsThem()
    {
        var score = Song(OneVoice);
        Ring(score, 0, 0, Bar);
        Ring(score, 0, 1, 3 * Quarter);
        var sounding = Sounding(score);

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, SplitAllOfBar(0, 4), Read);

        Assert.Equal("1: v1 5,r,r,r ; v2 r,6,r ; v3 r,7,8 / 2: v1 5,6,7,8", applied);
        Assert.True(SplitAllOfBar(0, 4).Apply(score).Success);
        Assert.Equal(sounding, Sounding(score));
        Assert.Equal(sounding, Sounding(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void Split_ASoundThatRunsOverTheBarLine_SendsTheFirstNoteOfTheNextBarToVoiceTwo()
    {
        var score = Song(OneVoice);
        Ring(score, 0, 3, 2 * Quarter);
        var sounding = Sounding(score);
        var command = new SplitIntoVoicesCommand([Item(0, 0, 3), Item(1, 0, 0), Item(1, 0, 1)]);

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, command, Read);

        Assert.Equal("1: v1 5,6,7,8 / 2: v1 r,6,7,8 ; v2 5,r,r", applied);
        Assert.True(new SplitIntoVoicesCommand([Item(0, 0, 3), Item(1, 0, 0), Item(1, 0, 1)]).Apply(score).Success);
        Assert.Equal(sounding, Sounding(score));
        Assert.Equal(sounding, Sounding(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void Split_ATiedNoteGoesWithItsTie_AlsoIntoTheNextBar_AndTheTieSurvivesASave()
    {
        var score = Song("\\title \"T\" . \\track \"G\" :2 5.6 6.6 | :1 -.6 |");
        Ring(score, 0, 0, Bar);
        var sounding = Sounding(score);
        var command = new SplitIntoVoicesCommand([Item(0, 0, 0), Item(0, 0, 1), Item(1, 0, 0)]);

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, command, Read);

        Assert.Equal("1: v1 5,r ; v2 r,6 / 2: v1 r ; v2 6", applied);
        Assert.True(new SplitIntoVoicesCommand([Item(0, 0, 0), Item(0, 0, 1), Item(1, 0, 0)]).Apply(score).Success);
        Assert.Equal(sounding, Sounding(score));
        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal(sounding, Sounding(reopened));
        Assert.True(reopened.Tracks[0].Staves[0].Bars[1].Voices[1].Beats[0].Notes[0].IsTieDestination);
    }

    [Fact]
    public void Split_OnlyMovesSelectedNotes_AndNotesThatStartTogetherStayAChord()
    {
        var score = Song("\\title \"T\" . \\track \"G\" :4 (5.6 7.5) 6.6 7.6 8.6 |");
        Ring(score, 0, 0, Bar);

        var lonely = new SplitIntoVoicesCommand([Item(0, 0, 0)]).Apply(score);
        var skippingTheMiddle = new SplitIntoVoicesCommand([Item(0, 0, 0), Item(0, 0, 3)]).Apply(score);

        Assert.False(lonely.Success);
        Assert.Equal("No selected note sounds on past the start of a later note, so nothing was split.", lonely.Message);
        Assert.True(skippingTheMiddle.Success);
        Assert.Equal("1: v1 5+7,6,7,r ; v2 r,8", Read(score));
    }

    [Fact]
    public void Split_WhenNothingOverlapsOrNothingIsSelected_IsRefusedWithAPlainSentence_AndTheSongStays()
    {
        var score = Song(OneVoice);
        var before = EditTestHelper.SavedContent(score);

        Assert.Equal("No selected note sounds on past the start of a later note, so nothing was split.", SplitAllOfBar(0, 4).Apply(score).Message);
        Assert.Equal("Nothing is selected.", new SplitIntoVoicesCommand([]).Apply(score).Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Split_WhenFiveVoicesWouldBeNeeded_IsRefusedWithAPlainSentence_AndTheSongStays()
    {
        var score = Song("\\title \"T\" . \\track \"G\" :8 5.6 6.6 7.6 8.6 5.6 6.6 7.6 8.6 |");
        for (int beat = 0; beat < 8; beat++)
        {
            Ring(score, 0, beat, Bar);
        }

        var before = EditTestHelper.SavedContent(score);

        var refused = SplitAllOfBar(0, 8).Apply(score);

        Assert.False(refused.Success);
        Assert.Equal("The notes in bar 1 overlap in more than 4 voices, so nothing was split.", refused.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Split_WhenTheTargetVoiceHasNotesAtThatTime_IsRefusedByMoveToVoice_AndTheSongStays()
    {
        var score = Song("\\title \"T\" . \\track \"G\" :1 5.6 | :4 5.6 6.6 7.6 8.6 | \\voice :1 7.5 | :4 r r 9.5 r |");
        Ring(score, 1, 0, Bar);
        var before = EditTestHelper.SavedContent(score);

        var refused = SplitAllOfBar(1, 4).Apply(score);

        Assert.False(refused.Success);
        Assert.Equal("Voice 2 has notes at the same time in bar 2, so nothing was moved.", refused.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void SplitTool_RunsOnTheSelection_AsOneUndoStep_WithUndoAndRedo()
    {
        var score = Song(OneVoice);
        Ring(score, 0, 0, Bar);
        using var screen = Open(score);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        var split = VoiceMoveTool.SplitRun(screen);

        Assert.True(split.Success, split.Message);
        Assert.Equal("Undo Split into voices", screen.History.UndoText);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal("1: v1 5,r,r,r ; v2 r,6,7,8 / 2: v1 5,6,7,8", Read(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.Equal("1: v1 5,6,7,8 / 2: v1 5,6,7,8", Read(screen.Score));
        Assert.True(screen.Redo().Success);
        Assert.Equal("1: v1 5,r,r,r ; v2 r,6,7,8 / 2: v1 5,6,7,8", Read(screen.Score));
    }

    [Fact]
    public void TheVoiceMenu_HasSplitIntoVoices_WithNoKey_AndTheToolIsRegistered()
    {
        var voice = EditorMenuBar.Menus.Single(menu => menu.Title == EditorMenuBar.VoiceMenuTitle);
        var edit = EditorMenuBar.Menus.Single(menu => menu.Title == "Edit");

        Assert.Contains("Split into voices", voice.Lines.Select(line => line.Label));
        Assert.DoesNotContain("Split into voices", edit.Lines.Select(line => line.Label));
        Assert.Equal("", EditorKeys.ShortcutOf(EditorAction.SplitIntoVoices));
        Assert.NotNull(EditorTools.Registry.ForId("split-into-voices"));
    }

    [Theory]
    [InlineData(":2 3.5 (-.5 0.1) |", 0, "1: v1 3,3 ; v2 r,0")]
    [InlineData(":1 3.5 | :2 (-.5 7.6) (-.5 0.1) |", 1, "1: v1 3 / 2: v1 3+7,3 ; v2 r,0")]
    public void Split_AHeldNoteTiedIntoAChordWithANewNote_MovesOnlyTheNewNote(string bars, int chordBar, string expected)
    {
        var score = Song("\\title \"T\" . \\track \"G\" " + bars);
        if (chordBar == 1)
        {
            score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes.ToList().ForEach(note => NotePerformances.Set(note, new NotePerformance(LengthTicks: Bar)));
        }

        var sounding = Sounding(score);
        var command = () => SplitAllOfBar(chordBar, 2);

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, command(), Read);

        Assert.Equal(expected, applied);
        Assert.True(command().Apply(score).Success);
        Assert.Equal(sounding, Sounding(score));
        Assert.Equal(sounding, Sounding(TestSongs.RoundTrip(score)));
    }
}
