using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Name from notes: the chord name that fits the notes of a beat is written above it; a plain sentence and no change when no chord fits.</summary>
[Collection(AlphaTabCollection.Name)]
public class ChordNameFromNotesTests
{
    // Beat 1: E minor (E B E G B E), beat 2: one note, beat 3: two notes (no chord), beat 4: a rest.
    private const string Notes = "\\title \"T\" . \\track \"G\" :4 (0.6 2.5 2.4 0.3 0.2 0.1) 5.6 (3.5 5.4) r |";

    private static Score Song() => TestSongs.FromAlphaTex(Notes);

    private static SelectedItem Item(Score score, int beat) => new(BeatPosition.Of(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat]), null);

    private static string Names(Score score) => string.Join(";", score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats)
        .Where(beat => !string.IsNullOrEmpty(beat.Chord?.Name)).Select(beat => $"{beat.Index + 1}={beat.Chord!.Name}"));

    [Fact]
    public void DrumHits_GetNoChordName()
    {
        // The sound numbers 36, 40 and 43 would read as a C major chord.
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"D\" \\instrument percussion :4 (36 40 43) r r r |");

        var result = new NameFromNotesCommand([Item(score, 0)]).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("Drum hits have no chord name.", result.Message);
    }

    [Fact]
    public void TheNameThatFitsTheNotes_IsKeptByASave_AndUndoneByUndo()
    {
        var score = Song();

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new NameFromNotesCommand([Item(score, 0)]), Names);

        Assert.Equal("1=Em", applied);
    }

    [Fact]
    public void WhenNoChordFits_NothingChanges_AndAPlainSentenceIsShown()
    {
        var score = Song();
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.Selection.SelectBeat(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1]);
        int stepsBefore = screen.History.UndoSteps;

        var result = ChordNameTool.RunNameFromNotes(screen, ToolValues.Defaults([]));

        Assert.False(result.Success);
        Assert.Equal("No chord fits the selected notes, so no name was written. A chord needs at least three different notes.", result.Message);
        Assert.Equal("", Names(score));
        Assert.Equal(stepsBefore, screen.History.UndoSteps);
    }

    [Fact]
    public void BeatsThatFit_GetANameAndTheOthersAreCounted()
    {
        var score = Song();

        var result = new NameFromNotesCommand([Item(score, 0), Item(score, 1), Item(score, 3)]).Apply(score);

        Assert.True(result.Success);
        Assert.Equal("2 beats have no notes or notes that fit no chord and got no name.", result.Message);
        Assert.Equal("1=Em", Names(score));
    }

    [Fact]
    public void ABeatThatHasTheNameAlready_IsRefusedWithASentence()
    {
        var score = Song();
        Assert.True(new NameFromNotesCommand([Item(score, 0)]).Apply(score).Success);

        var again = new NameFromNotesCommand([Item(score, 0)]).Apply(score);

        Assert.False(again.Success);
        Assert.Equal("These beats have the chord names that fit their notes already.", again.Message);
    }

    [Theory]
    [InlineData(new[] { 48, 52, 55 }, false, "C")]
    [InlineData(new[] { 48, 52, 55, 58 }, false, "C7")]
    [InlineData(new[] { 60, 64, 67, 69 }, false, "C6")]
    [InlineData(new[] { 57, 60, 64, 67 }, false, "Am7")]
    [InlineData(new[] { 40, 43, 48 }, false, "C/E")]
    [InlineData(new[] { 46, 50, 53 }, true, "Bb")]
    [InlineData(new[] { 46, 50, 53 }, false, "A#")]
    [InlineData(new[] { 48, 60, 64, 67 }, false, "C")]
    [InlineData(new[] { 48, 55 }, false, null)]
    [InlineData(new[] { 48, 49, 50 }, false, null)]
    public void TheChordFit_NamesTheChordOfThePitches_OrNothing(int[] pitches, bool useFlats, string? expected)
    {
        Assert.Equal(expected, ChordFit.NameOf(pitches, useFlats));
    }

    // x32010 with a muted low E string: the muted string is not a note of the chord.
    private const string MutedString = "\\title \"T\" . :4 (x.6 3.5 2.4 0.3 1.2 0.1) (x.6 x.5) r r |";

    [Fact]
    public void AMutedString_IsNoNoteOfTheName_AndIsMutedInTheBoxFromNotes()
    {
        var score = TestSongs.FromAlphaTex(MutedString);
        var beat = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new NameFromNotesCommand([Item(score, 0)]), Names);

        Assert.Equal("1=C", applied);
        Assert.Equal([-1, 3, 2, 0, 1, 0], ChordBox.FromNotes(beat, "C").Frets);
    }

    [Fact]
    public void ABeatOfMutedStringsOnly_GetsNoName()
    {
        var score = TestSongs.FromAlphaTex(MutedString);

        var result = new NameFromNotesCommand([Item(score, 1)]).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("No chord fits the selected notes, so no name was written. A chord needs at least three different notes.", result.Message);
    }

    [Fact]
    public void TheBoxOfAChordWithAMutedString_FollowsTheNotesAtATuningChange()
    {
        var score = TestSongs.FromAlphaTex(MutedString);
        var beat = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        Assert.True(new SetChordBoxCommand([Item(score, 0)], ChordBox.FromNotes(beat, "C")).Apply(score).Success);

        Assert.True(new SetTuningCommand(0, [38, 43, 48, 53, 57, 62], 0, TuningKeep.Sound).Apply(score).Success);

        Assert.Equal(ChordBox.FromNotes(beat, "C").Frets, ChordBox.Of(beat.Chord)!.Frets);
        Assert.False(beat.ChordId!.EndsWith(ChordNaming.BoxTuningFlag, StringComparison.Ordinal));
    }
}
