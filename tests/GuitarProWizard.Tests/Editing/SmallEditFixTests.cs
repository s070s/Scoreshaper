using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Play backwards on a part of a triplet, chord names moved in a key, a held note moved to another string, and a swing that cannot be applied.</summary>
[Collection(AlphaTabCollection.Name)]
public class SmallEditFixTests
{
    private const string TripletFirst = "\\title \"T\" . :8 1.6{tu 3} 2.6{tu 3} 3.6{tu 3} :4 5.6 6.6 7.6 |";
    private const string TripletSecond = "\\title \"T\" . :4 5.6 :8 1.6{tu 3} 2.6{tu 3} 3.6{tu 3} :4 6.6 7.6 |";
    private const string Quarters = "\\title \"T\" . :4 3.6 3.6 3.6 3.6 |";
    private const string Eighths = "\\title \"T\" . :8 3.6 3.6 3.6 3.6 3.6 3.6 3.6 3.6 |";
    private const string NotApplied = "The swing was not applied: no selected note is an off-beat note.";

    private static SelectedItem Whole(int beat) => new(new BeatPosition(0, 0, 0, 0, beat), null);

    private static List<SelectedItem> Beats(int first, int count) => Enumerable.Range(first, count).Select(Whole).ToList();

    private static SelectedItem OneNote(int beat, int stringNumber) => new(new BeatPosition(0, 0, 0, 0, beat), stringNumber);

    [Theory]
    [InlineData(TripletFirst, 1, 3)]
    [InlineData(TripletSecond, 0, 3)]
    public void Retrograde_APartOfATriplet_IsRefused(string song, int first, int count)
    {
        var score = TestSongs.FromAlphaTex(song);
        var before = EditTestHelper.SavedContent(score);

        var result = new RetrogradeCommand(Beats(first, count)).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("Select the whole tuplet, or make its notes plain first (the tuplet button again).", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Retrograde_AWholeTriplet_IsPlayedBackwards()
    {
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(TripletFirst), new RetrogradeCommand(Beats(0, 4)),
            "\\title \"T\" . :4 5.6 :8 3.6{tu 3} 2.6{tu 3} 1.6{tu 3} :4 6.6 7.6 |");
    }

    [Theory]
    [InlineData("Eb", "Cm", 3, "Ebm")]
    [InlineData("D", "Em", 2, "F#m")]
    [InlineData("C", "Bbm", 3, "Dbm")]
    public void Transpose_SpellsAChordNameByTheKeyOfItsBar(string key, string name, int semitones, string moved)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . \\ks {key} :4 8.6 8.6 8.6 8.6 |");
        Assert.True(new SetChordNameCommand([Whole(0)], name).Apply(score).Success);

        var result = new TransposeNotesCommand([Whole(0)], semitones).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(moved, score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Chord?.Name);
    }

    [Theory]
    [InlineData("2.3 -.3 r r |", "4.4 -.4 r r |")]
    [InlineData("2.3 (-.3 3.4) r r |", "9.5 (3.4 -.5) r r |")]
    public void Transpose_AWholeTieWithNoFretOnItsString_MovesToAStringFreeInAllItsBeats(string bar, string moved)
    {
        const string header = "\\title \"T\" . :4 ";
        // alphaTab's string 4 is the G string.
        List<SelectedItem> tie = [OneNote(0, 4), OneNote(1, 4)];

        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(header + bar), new TransposeNotesCommand(tie, -3), header + moved);
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(header + bar), new TransposeNotesCommand(tie, -3));
    }

    [Fact]
    public void Transpose_AWholeTieWithNoFreeString_IsSkippedAsNotPlayable()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 (2.3 0.1 0.2 0.4 0.5 0.6) -.3 r r |");
        var before = EditTestHelper.SavedContent(score);

        var result = new TransposeNotesCommand([OneNote(0, 4), OneNote(1, 4)], -3).Apply(score);

        Assert.False(result.Success);
        Assert.Equal(
            "Skipped 2 beats with a note that cannot be played there: bar 1, beat 1; bar 1, beat 2. "
            + "Choose a smaller step or another octave, or a track whose strings reach that pitch.",
            result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Groove_WithNoOffBeatNote_GivesTheAccentAndSaysThatNothingSwings()
    {
        var score = TestSongs.FromAlphaTex(Quarters);

        var result = new GrooveCommand(Beats(0, 4), SwingUnit.Eighth, 66, 10, GrooveFeel.Even).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(NotApplied, result.Message);
        Assert.All(ScoreFacts.AllNotes(score), note => Assert.NotNull(NotePerformances.Get(note)?.Velocity));
    }

    [Fact]
    public void Groove_ThatSwings_OrSwingsAlready_HasNoMessage()
    {
        var score = TestSongs.FromAlphaTex(Eighths);

        var first = new GrooveCommand(Beats(0, 8), SwingUnit.Eighth, 66, 10, GrooveFeel.Even).Apply(score);
        var second = new GrooveCommand(Beats(0, 8), SwingUnit.Eighth, 66, 20, GrooveFeel.Even).Apply(score);

        Assert.True(first.Success, first.Message);
        Assert.Equal("", first.Message);
        Assert.True(second.Success, second.Message);
        Assert.Equal("", second.Message);
    }
}
