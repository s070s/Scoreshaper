using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class PitchCommandTests
{
    // alphaTab numbers strings from the lowest (1); in standard tuning they sound E2 A2 D3 G3 B3 E4.
    private const int FifthLowestString = 5;
    private const int HighestString = 6;
    private const int AutomaticString = 0;
    private const int OctaveUp = 12;
    private const int OctaveDown = -12;

    private const int LowE = 40;
    private const int LowA = 45;
    private const int HighE = 64;

    private static SelectedItem WholeBeat(int bar, int beat) => new(Beat(bar, beat), null);

    private static SelectedItem OneNote(int bar, int beat, int stringNumber) => new(Beat(bar, beat), stringNumber);

    private static Note NoteOnString(Score score, int bar, int beat, int stringNumber) =>
        score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat].GetNoteOnString(stringNumber)!;

    /// <summary>Applies the command, saves as Guitar Pro, reopens, and checks the note on the string sounds at the pitch.</summary>
    private static void AssertSoundsAfterReopen(string song, IEditCommand command, int bar, int beat, int stringNumber, int pitch)
    {
        var score = TestSongs.FromAlphaTex(song);
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
        Assert.Equal(pitch, NoteOnString(score, bar, beat, stringNumber).RealValue);
        Assert.Equal(pitch, NoteOnString(TestSongs.RoundTrip(score), bar, beat, stringNumber).RealValue);
    }

    // ----- SetPitch -----

    [Fact]
    public void SetPitch_OnAGivenStringFindsTheFret()
    {
        // E3 on the lowest string is fret 12; A2 on the second string is the open string.
        AssertProven(TwoBars, () => new SetPitchCommand(Beat(0, 0), 52, LowestString), "12.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
        AssertProven(TwoBars, () => new SetPitchCommand(Beat(0, 1), LowA, SecondLowestString), "0.6 (2.6 0.5) 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
    }

    [Fact]
    public void SetPitch_OnATakenStringReplacesItsNoteAndOnAFreeStringAddsToTheChord()
    {
        AssertProven(TwoBars, () => new SetPitchCommand(Beat(0, 0), LowE + 7, LowestString), "7.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
        AssertProven(TwoBars, () => new SetPitchCommand(Beat(0, 0), 48, SecondLowestString), "(0.6 3.5) 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
    }

    [Fact]
    public void SetPitch_WithNoStringChoosesOneNearTheHand()
    {
        // G4 after an open string (hand at the nut): fret 3 on the high string. After a note at fret 12: fret 12 on the third string.
        AssertProven(Song("0.6 r 3.6 0.6 |"), () => new SetPitchCommand(Beat(0, 1), 67, AutomaticString), "0.6 3.1 3.6 0.6 |");
        AssertProven(Song("12.6 r 3.6 0.6 |"), () => new SetPitchCommand(Beat(0, 1), 67, AutomaticString), "12.6 12.3 3.6 0.6 |");
    }

    [Fact]
    public void SetPitch_WithNoStringTakesAFreeStringWhenTheBestOneIsUsed()
    {
        // E4 would be the open high string, which is taken, so it goes to the next string that reaches it.
        AssertProven(Song("(0.1 3.6) 2.6 3.6 0.6 |"), () => new SetPitchCommand(Beat(0, 0), HighE, AutomaticString), "(0.1 3.6 5.2) 2.6 3.6 0.6 |");
    }

    [Fact]
    public void SetPitch_EdgesOfTheNeckAndTheMidiRange()
    {
        AssertProven(TwoBars, () => new SetPitchCommand(Beat(0, 0), LowE, LowestString), "0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
        AssertProven(TwoBars, () => new SetPitchCommand(Beat(0, 0), HighE + 24, HighestString), "(0.6 24.1) 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
        AssertRefused(TwoBars, new SetPitchCommand(Beat(0, 0), HighE + 25, HighestString), "The note F6 cannot be played on string 1.");
        AssertRefused(TwoBars, new SetPitchCommand(Beat(0, 0), LowE - 1, LowestString), "The note D#2 cannot be played on string 6.");
        AssertRefused(TwoBars, new SetPitchCommand(Beat(0, 0), LowE - 1, AutomaticString), "The note D#2 cannot be played on a free string of this track.");
        AssertRefused(TwoBars, new SetPitchCommand(Beat(0, 0), 128, AutomaticString), "A note must be between 0 and 127.");
        AssertRefused(TwoBars, new SetPitchCommand(Beat(0, 0), LowE, 7), "This track has no such string.");
    }

    [Fact]
    public void SetPitch_CountsTheCapoAndTheTuning()
    {
        // Drop D with a capo on fret 2: the lowest string sounds E2 open, so A2 is fret 5 and the highest fret is 22.
        string dropDCapo = "\\title \"T\" . \\tuning E4 B3 G3 D3 A2 D2 \\capo 2 :4 0.6 2.6 3.6 0.6 |";
        AssertSoundsAfterReopen(dropDCapo, new SetPitchCommand(Beat(0, 0), LowA, LowestString), 0, 0, LowestString, LowA);
        AssertSoundsAfterReopen(dropDCapo, new SetPitchCommand(Beat(0, 0), LowE, LowestString), 0, 0, LowestString, LowE);
        AssertSoundsAfterReopen(dropDCapo, new SetPitchCommand(Beat(0, 0), HighE + 2 + 22, HighestString), 0, 0, HighestString, HighE + 24);
        AssertRefused(dropDCapo, new SetPitchCommand(Beat(0, 0), HighE + 2 + 23, HighestString), "The note F6 cannot be played on string 1.");
        AssertRefused(dropDCapo, new SetPitchCommand(Beat(0, 0), LowE - 1, LowestString), "The note D#2 cannot be played on string 6.");
    }

    [Fact]
    public void SetPitch_OnAHarmonicOrATiedNoteIsRefused()
    {
        AssertRefused(Song("12.6{nh} 0.6 0.6 0.6 |"), new SetPitchCommand(Beat(0, 0), LowE, LowestString), "The note on string 6 is a harmonic, so its pitch cannot be changed here.");
        AssertRefused(Song("3.6 -.6 0.6 0.6 |"), new SetPitchCommand(Beat(0, 1), LowE, LowestString), "The note on string 6 is tied, so it cannot be changed here.");
    }

    // ----- Spelling -----

    [Theory]
    [InlineData(NoteAccidentalMode.ForceSharp)]
    [InlineData(NoteAccidentalMode.ForceFlat)]
    [InlineData(NoteAccidentalMode.ForceNatural)]
    [InlineData(NoteAccidentalMode.ForceDoubleSharp)]
    [InlineData(NoteAccidentalMode.ForceDoubleFlat)]
    public void Spelling_ChangesOnlyHowTheNoteIsWrittenAndSurvivesSaveAndReopen(NoteAccidentalMode mode)
    {
        // The notes and their sounds are those of the start song, so AssertProven's saved-and-reopened comparison holds.
        AssertProven(TwoBars, () => new SpellingCommand(Beat(0, 1), LowestString, mode), "0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");

        var score = TestSongs.FromAlphaTex(TwoBars);
        new SpellingCommand(Beat(0, 1), LowestString, mode).Apply(score);
        Assert.Equal(mode, NoteOnString(score, 0, 1, LowestString).AccidentalMode);
        Assert.Equal(mode, NoteOnString(TestSongs.RoundTrip(score), 0, 1, LowestString).AccidentalMode);

        // The other notes keep what Guitar Pro gives them without an edit.
        var untouched = TestSongs.RoundTrip(TestSongs.FromAlphaTex(TwoBars));
        Assert.Equal(NoteOnString(untouched, 0, 2, LowestString).AccidentalMode, NoteOnString(TestSongs.RoundTrip(score), 0, 2, LowestString).AccidentalMode);
    }

    [Fact]
    public void Spelling_OfANewNoteComesWithSetPitch()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        Assert.True(new SetPitchCommand(Beat(0, 1), 49, SecondLowestString, NoteAccidentalMode.ForceFlat).Apply(score).Success);

        var reopened = TestSongs.RoundTrip(score);
        var chord = reopened.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1];
        Assert.Equal([42, 49], chord.Notes.Select(note => (int)note.RealValue).Order());
        Assert.Equal(NoteAccidentalMode.ForceFlat, chord.GetNoteOnString(SecondLowestString)!.AccidentalMode);
    }

    [Fact]
    public void Spelling_OnAnEmptyStringIsRefused()
    {
        AssertRefused(TwoBars, new SpellingCommand(Beat(0, 0), SecondLowestString, NoteAccidentalMode.ForceSharp), "String 5 has no note on this beat.");
    }

    // ----- Move to the neighbouring string -----

    [Fact]
    public void MoveToString_KeepsThePitchOnTheStringAboveAndBelow()
    {
        AssertProven(Song("5.6 3.5 0.1 0.6 |"), () => new MoveToStringCommand(Beat(0, 0), LowestString, true), "0.5 3.5 0.1 0.6 |");
        AssertProven(Song("5.6 3.5 0.1 0.6 |"), () => new MoveToStringCommand(Beat(0, 1), SecondLowestString, false), "5.6 8.6 0.1 0.6 |");
        AssertProven(Song("5.6 3.5 0.1 0.6 |"), () => new MoveToStringCommand(Beat(0, 2), HighestString, false), "5.6 3.5 5.2 0.6 |");
    }

    [Fact]
    public void MoveToString_CountsTheCapoAndTheTuning()
    {
        string dropD = "\\title \"T\" . \\tuning E4 B3 G3 D3 A2 D2 \\capo 3 :4 0.5 7.6 0.6 0.6 |";
        AssertSoundsAfterReopen(dropD, new MoveToStringCommand(Beat(0, 0), SecondLowestString, false), 0, 0, LowestString, 48);
        AssertSoundsAfterReopen(dropD, new MoveToStringCommand(Beat(0, 1), LowestString, true), 0, 1, SecondLowestString, 48);
    }

    [Fact]
    public void MoveToString_RefusalsLeaveTheSongAsItWas()
    {
        string song = Song("(5.6 0.5) 24.2 0.1 0.6 |");
        AssertRefused(song, new MoveToStringCommand(Beat(0, 0), LowestString, true), "String 5 already has a note on this beat.");
        AssertRefused(song, new MoveToStringCommand(Beat(0, 1), FifthLowestString, false), "String 3 cannot play this note.");
        AssertRefused(song, new MoveToStringCommand(Beat(0, 2), HighestString, true), "There is no string above string 1.");
        AssertRefused(song, new MoveToStringCommand(Beat(0, 3), LowestString, false), "There is no string below string 6.");
        AssertRefused(song, new MoveToStringCommand(Beat(0, 3), SecondLowestString, true), "String 5 has no note on this beat.");
        AssertRefused(Song("3.6 -.6 0.6 0.6 |"), new MoveToStringCommand(Beat(0, 1), LowestString, true), "The note on string 6 is tied, so it cannot be changed here.");
        AssertRefused(Song("12.6{nh} 0.6 0.6 0.6 |"), new MoveToStringCommand(Beat(0, 0), LowestString, true), "The note on string 6 is a harmonic, so it cannot be moved here.");
    }

    // ----- Transpose -----

    [Fact]
    public void Transpose_ASemitoneOrAnOctaveKeepsStringsWhenTheFretFits()
    {
        AssertProven(TwoBars, () => new TransposeSelectionCommand([WholeBeat(0, 0)], 1), "1.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
        AssertProven(TwoBars, () => new TransposeSelectionCommand([OneNote(0, 1, LowestString)], -1), "0.6 1.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
        AssertProven(TwoBars, () => new TransposeSelectionCommand([WholeBeat(0, 0)], OctaveUp), "12.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
        AssertProven(Song("12.6 0.6 0.6 0.6 |"), () => new TransposeSelectionCommand([WholeBeat(0, 0)], OctaveDown), "0.6 0.6 0.6 0.6 |");
    }

    [Fact]
    public void Transpose_AChordAndTheEdgeFretsStayExact()
    {
        AssertProven(Song("(3.6 2.5 0.4) 0.6 0.6 0.6 |"), () => new TransposeSelectionCommand([WholeBeat(0, 0)], OctaveUp), "(15.6 14.5 12.4) 0.6 0.6 0.6 |");
        AssertProven(Song("(12.1 12.2) 0.6 0.6 0.6 |"), () => new TransposeSelectionCommand([WholeBeat(0, 0)], OctaveUp), "(24.1 24.2) 0.6 0.6 0.6 |");
    }

    [Fact]
    public void Transpose_ANoteWhoseFretRunsOutGoesToAFreeString()
    {
        // B3 at fret 24 on the string 2 -> C6 is fret 25 there, so it goes to the high string (fret 20).
        AssertProven(Song("24.2 0.6 0.6 0.6 |"), () => new TransposeSelectionCommand([WholeBeat(0, 0)], 1), "20.1 0.6 0.6 0.6 |");
        // Going down: A2 five semitones lower is the open low E string.
        AssertProven(Song("0.5 0.6 0.6 0.6 |"), () => new TransposeSelectionCommand([WholeBeat(0, 0)], -5), "0.6 0.6 0.6 0.6 |");
    }

    [Fact]
    public void Transpose_CountsTheCapoAndTheTuningNoteByNote()
    {
        string song = "\\title \"T\" . \\tuning E4 B3 G3 D3 A2 D2 \\capo 2 :4 (3.6 3.5 2.4) 0.1 5.2 3.6 |";
        foreach (int semitones in new[] { 1, -1, OctaveUp, 5, -2, 2 })
        {
            var score = TestSongs.FromAlphaTex(song);
            var before = EditTestHelper.NoteFacts(score).Select(fact => fact.Pitch).Order().ToList();

            var result = new TransposeSelectionCommand([WholeBeat(0, 0), WholeBeat(0, 1), WholeBeat(0, 2), WholeBeat(0, 3)], semitones).Apply(score);

            Assert.True(result.Success, result.Message);
            var reopened = TestSongs.RoundTrip(score);
            Assert.Equal(before.Select(pitch => pitch + semitones).Order(), EditTestHelper.NoteFacts(reopened).Select(fact => fact.Pitch).Order());
        }
    }

    [Fact]
    public void Transpose_ARefusedNoteRefusesTheWholeCommandAndChangesNothing()
    {
        string song = Song("0.6 3.6 0.6 0.6 | 0.6 24.1 0.6 0.6 |");
        var selection = new[] { WholeBeat(0, 0), WholeBeat(0, 1), WholeBeat(1, 1) };
        AssertRefused(song, new TransposeSelectionCommand(selection, 1), "The note in bar 2 would be above fret 24.");
        AssertRefused(song, new TransposeSelectionCommand([WholeBeat(0, 0)], -1), "The note in bar 1 would be below the lowest string.");
    }

    [Fact]
    public void Transpose_WithACapoTheHighestFretIsLower()
    {
        string capo = "\\title \"T\" . \\capo 2 :4 22.1 0.6 0.6 0.6 |";
        AssertRefused(capo, new TransposeSelectionCommand([WholeBeat(0, 0)], 1), "The note in bar 1 would be above fret 22.");
    }

    [Fact]
    public void Transpose_TiedHarmonicOrMissingNotesAreRefused()
    {
        AssertRefused(Song("3.6 -.6 0.6 0.6 |"), new TransposeSelectionCommand([WholeBeat(0, 0)], 1), "The note in bar 1 is tied or a harmonic, so it cannot be moved here.");
        AssertRefused(Song("12.6{nh} 0.6 0.6 0.6 |"), new TransposeSelectionCommand([WholeBeat(0, 0)], 1), "The note in bar 1 is tied or a harmonic, so it cannot be moved here.");
        AssertRefused(Song("r 0.6 0.6 0.6 |"), new TransposeSelectionCommand([WholeBeat(0, 0)], 1), "The selection has no note to move.");
        AssertRefused(Song("0.6 0.6 0.6 0.6 |"), new TransposeSelectionCommand([], 1), "Nothing is selected.");
        AssertRefused(Song("0.6 0.6 0.6 0.6 |"), new TransposeSelectionCommand([OneNote(0, 0, SecondLowestString)], 1), "A selected note is no longer in the song.");
        AssertRefused(Song("0.6 0.6 0.6 0.6 |"), new TransposeSelectionCommand([WholeBeat(3, 0)], 1), "A selected note is no longer in the song.");
    }

    [Fact]
    public void Transpose_AWholeTrackAndUndoGiveTheSameContent()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        var selection = new Selection();
        selection.SelectTrack(score.Tracks[0]);

        EditTestHelper.AssertUndoRestoresBytes(score, new TransposeSelectionCommand(selection.Items, 2));
        EditTestHelper.AssertSavesAsMidi(TestSongs.FromAlphaTex(TwoBars), new TransposeSelectionCommand(selection.Items, 2));
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(TwoBars), new TransposeSelectionCommand(selection.Items, 2), Song("2.6 4.6 5.6 2.6 | 7.6 7.6 7.6 7.6 |"));
    }

    [Fact]
    public void Transpose_DescribesItselfInPlainWords()
    {
        Assert.Equal("Move up an octave", new TransposeSelectionCommand([], OctaveUp).Description);
        Assert.Equal("Move down a semitone", new TransposeSelectionCommand([], -1).Description);
        Assert.Equal("Move by 2 semitones", new TransposeSelectionCommand([], 2).Description);
    }
}
