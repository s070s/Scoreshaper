using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using Note = AlphaTab.Model.Note;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

[Collection(AlphaTabCollection.Name)]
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

    private static readonly ScaleChoice CMajor = new(ScaleTable.Find("Major")!, 0);
    private static readonly ScaleChoice CMinor = new(ScaleTable.Find("Natural Minor")!, 0);
    private static readonly ScaleChoice DMajor = new(ScaleTable.Find("Major")!, 2);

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

    // ----- The hand is remembered over open strings -----

    [Theory]
    [InlineData("12.3 0.1 r r |", 0, 2)]
    [InlineData("12.3 0.1 0.1 0.1 | 0.1 0.1 0.1 0.1 | 0.1 r r r |", 2, 1)]
    public void ANoteWithoutAString_AfterOpenStrings_GoesWhereTheHandWas(string bars, int bar, int beat)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 " + bars);
        const int G4 = 67;

        var result = new SetPitchCommand(new BeatPosition(0, 0, bar, 0, beat), G4, 0).Apply(score);

        Assert.True(result.Success, result.Message);
        var note = Assert.Single(score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes);
        // Fret 12 of the G string, which alphaTab numbers 4.
        Assert.Equal((4, 12), ((int)note.String, (int)note.Fret));
    }

    [Fact]
    public void ANoteDrawnInTheRoll_AfterAFrettedAndAnOpenNote_StaysNearTheHand()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 7.5 0.6 r r |");
        const int E3 = 52;
        const int Quarter = 960;

        var result = new RollChangeCommand(0, 0, 0, [], [new RollNoteChange(2 * Quarter, Quarter, Quarter, E3)], "Add note", Quarter).Apply(score);

        Assert.True(result.Success, result.Message);
        var note = Assert.Single(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[2].Notes);
        // Fret 7 of the A string, which alphaTab numbers 2.
        Assert.Equal((2, 7), ((int)note.String, (int)note.Fret));
    }

    // ----- Strings for several notes at once (ukulele and banjo: the first string is a high one) -----

    private const string UkuleleTrack = "\\track \"U\" \\tuning A4 E4 C4 G4 :4 r r r r |";
    private const string BanjoTrack = "\\track \"B\" \\tuning D4 B3 G3 D3 G4 :4 r r r r |";
    private const string GuitarTrack = "\\track \"G\" :4 r r r r |";

    [Theory]
    [InlineData(UkuleleTrack, new[] { 60, 64, 67 }, new[] { 2, 3, 1 }, new[] { 0, 0, 0 })]
    [InlineData(UkuleleTrack, new[] { 67, 60, 64, 72 }, new[] { 1, 2, 3, 4 }, new[] { 0, 0, 0, 3 })]
    [InlineData(BanjoTrack, new[] { 67, 50, 55, 59, 62 }, new[] { 1, 2, 3, 4, 5 }, new[] { 0, 0, 0, 0, 0 })]
    [InlineData(GuitarTrack, new[] { 48, 52, 55, 60, 64 }, new[] { 2, 3, 4, 5, 6 }, new[] { 3, 2, 0, 1, 0 })]
    public void ChooseStrings_TakesTheStringsByTheirPitch(string track, int[] pitches, int[] strings, int[] frets)
    {
        var staff = TestSongs.FromAlphaTex("\\title \"T\" . " + track).Tracks[0].Staves[0];

        var chosen = StaffPitch.ChooseStrings(staff, pitches, new HashSet<int>(), 0);

        Assert.Equal(strings.Select(number => (int?)number), chosen);
        Assert.Equal(frets, pitches.Select((pitch, index) => StaffPitch.FretFor(staff, chosen[index]!.Value, pitch)));
    }

    [Fact]
    public void Paste_TheCChordOfAGuitar_IntoAUkulele_UsesTheThreeOpenStrings()
    {
        const string song = "\\title \"T\" . \\track \"G\" :4 (5.3 5.2 3.1) r r r | " + UkuleleTrack;
        var score = TestSongs.FromAlphaTex(song);
        var before = EditTestHelper.SavedContent(score);
        var copied = ClipboardContent.Copy(TestSongs.FromAlphaTex(song), [new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null)], out _);
        var command = new PasteCommand(copied!, new BeatPosition(1, 0, 0, 0, 0));

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        var pasted = score.Tracks[1].Staves[0].Bars[0].Voices[0].Beats[0].Notes;
        Assert.Equal([60, 64, 67], pasted.Select(note => (int)note.RealValue).Order());
        Assert.All(pasted, note => Assert.Equal(0, (int)note.Fret));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    // ----- SetNotePitch (the Pitch and Octave boxes) -----

    [Fact]
    public void SetNotePitch_ANewNameKeepsTheOctave_ANewOctaveKeepsTheName()
    {
        // E2 > G2 (fret 3); G2 > G3 (fret 15); E2 > C3 (fret 8).
        AssertProven(TwoBars, () => new SetNotePitchCommand([WholeBeat(0, 0)], 7, null), "3.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
        AssertProven(TwoBars, () => new SetNotePitchCommand([WholeBeat(0, 2)], null, 3), "0.6 2.6 15.6 0.6 | 5.6 5.6 5.6 5.6 |");
        AssertProven(TwoBars, () => new SetNotePitchCommand([WholeBeat(0, 0)], 0, 3), "8.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
    }

    [Fact]
    public void SetNotePitch_ChangesEverySelectedNote()
    {
        AssertProven(TwoBars, () => new SetNotePitchCommand([WholeBeat(0, 0), WholeBeat(0, 1), WholeBeat(0, 2), WholeBeat(0, 3)], null, 3),
            "12.6 14.6 15.6 12.6 | 5.6 5.6 5.6 5.6 |");
    }

    [Fact]
    public void SetNotePitch_ATiedNoteIsUntiedAndChanged_InOneUndoStep()
    {
        AssertProven(Song("3.6 -.6 5.6 5.6 |"), () => new SetNotePitchCommand([WholeBeat(0, 0)], 9, null), "5.6 3.6 5.6 5.6 |");
    }

    [Fact]
    public void SetNotePitch_OutsideTheInstrument_IsRefusedWithTheReason()
    {
        AssertRefused(TwoBars, new SetNotePitchCommand([WholeBeat(0, 0)], null, 1), "The note in bar 1 would be below the lowest string.");
    }

    [Fact]
    public void SetNotePitch_OnAPianoTrack_ChangesThePitch_AndRefusesTwoNotesOfOnePitch()
    {
        const string Piano = "\\title \"T\" . \\track \"Piano\" \\instrument piano :4 (C4 E4) G4 r r |";
        var score = TestSongs.FromAlphaTex(Piano);
        var before = EditTestHelper.SavedContent(score);
        var command = new SetNotePitchCommand([WholeBeat(0, 1)], null, 5);

        Assert.True(command.Apply(score).Success);
        Assert.Equal(79, TestSongs.RoundTrip(score).Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0].RealValue);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        AssertRefused(Piano, new SetNotePitchCommand([WholeBeat(0, 0)], 7, null), "Two notes in bar 1 would have the same pitch, so nothing was changed.");
    }

    [Fact]
    public void KeySpelling_FollowsTheKeyOfTheBar_AndCountsOctavesFromMiddleC4()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        var bar = score.Tracks[0].Staves[0].Bars[0];

        Assert.Equal("A#", KeySpelling.NameOf(70, bar));
        score.MasterBars[0].KeySignature = (KeySignature)(-1);
        Assert.Equal("Bb", KeySpelling.NameOf(70, bar));
        Assert.Equal((2, 4, 60), (KeySpelling.OctaveOf(LowE), KeySpelling.OctaveOf(60), KeySpelling.PitchOf(0, 4)));
    }

    // ----- A held note under the Pitch and Octave boxes -----

    private const string UntiedOne = "Untied 1 held note: only a part of it was selected.";

    private static List<int> MidiStarts(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().Select(note => (int)note.NoteNumber)];

    [Fact]
    public void SetNotePitch_AHeldNoteSelectedWhole_StaysHeld_AndIsStruckOnce()
    {
        string song = Song("3.6 -.6 r r |");

        AssertProven(song, () => new SetNotePitchCommand([WholeBeat(0, 0), WholeBeat(0, 1)], null, 3), "15.6 -.6 r r |");
        var score = TestSongs.FromAlphaTex(song);
        var result = new SetNotePitchCommand([WholeBeat(0, 0), WholeBeat(0, 1)], null, 3).Apply(score);
        Assert.Equal("", result.Message);
        Assert.Equal([55], MidiStarts(score));
    }

    [Fact]
    public void SetNotePitch_ATieOverTheBarLineSelectedWhole_StaysHeld()
    {
        AssertProven(Song("r r r 3.6 | -.6 r r r |"), () => new SetNotePitchCommand([WholeBeat(0, 3), WholeBeat(1, 0)], null, 3),
            "r r r 15.6 | -.6 r r r |");
    }

    [Fact]
    public void SetNotePitch_AChainOfThreeSelectedWhole_StaysHeld()
    {
        AssertProven(Song("3.6 -.6 -.6 r |"), () => new SetNotePitchCommand([WholeBeat(0, 0), WholeBeat(0, 1), WholeBeat(0, 2)], null, 3),
            "15.6 -.6 -.6 r |");
    }

    [Fact]
    public void SetNotePitch_TheMiddleOfAChainAlone_IsUntiedOnBothSides_AndSaysSo()
    {
        var score = TestSongs.FromAlphaTex(Song("3.6 -.6 -.6 r |"));
        var before = EditTestHelper.SavedContent(score);
        var command = new SetNotePitchCommand([WholeBeat(0, 1)], null, 3);

        var result = command.Apply(score);

        Assert.Equal(UntiedOne, result.Message);
        Assert.Equal([43, 55, 43], MidiStarts(score));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void SetNotePitch_AHeldPianoNoteSelectedWhole_StaysHeld()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"P\" \\instrument 0 :4 c4 c4 r r |");
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        beats[1].Notes[0].IsTieDestination = true;
        BarRules.Finish(score.Tracks[0].Staves[0].Bars);

        var result = new SetNotePitchCommand([WholeBeat(0, 0), WholeBeat(0, 1)], null, 5).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        Assert.True(beats[1].Notes[0].IsTieDestination);
        Assert.Equal([72], MidiStarts(score));
    }

    [Fact]
    public void SetNotePitch_AHeldNoteThatMustChangeString_GoesToOneStringWithBothHalves()
    {
        // G3 held on the open G string; G2 is only on the low E string.
        AssertProven(Song("0.3 -.3 r r |"), () => new SetNotePitchCommand([WholeBeat(0, 0), WholeBeat(0, 1)], null, 2), "3.6 -.6 r r |");
    }

    [Fact]
    public void SetNotePitch_AHeldNoteWithNoStringForBothHalves_IsRefused()
    {
        // G#5 fits on the two highest strings only, and each half has one of them taken.
        AssertRefused(Song("(5.3 0.1) (-.3 0.2) r r |"), new SetNotePitchCommand([OneNote(0, 0, 4), OneNote(0, 1, 4)], 8, 5),
            "The held note in bar 1 has no string that plays all of it, so nothing was changed.");
    }

    // ----- A moved chord that one hand can hold -----

    private static List<int> StretchAndPitches(Score score, out int stretch)
    {
        var notes = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes;
        var fretted = notes.Where(note => note.Fret > 0).Select(note => (int)note.Fret).ToList();
        stretch = fretted.Count == 0 ? 0 : fretted.Max() - fretted.Min();
        return [.. notes.Select(note => (int)note.RealValue).Order()];
    }

    private static List<(int String, int Fret)> ChordPlaces(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes.Select(note => ((int)note.String, (int)note.Fret)).Order()];

    private static void AssertMovedWithinTheHand(string chord, int semitones)
    {
        var score = TestSongs.FromAlphaTex(Song(chord + " r r r |"));
        var before = EditTestHelper.SavedContent(score);
        var expected = StretchAndPitches(score, out _).Select(pitch => pitch + semitones).ToList();
        var command = new TransposeNotesCommand([WholeBeat(0, 0)], semitones);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, StretchAndPitches(score, out int stretch));
        Assert.InRange(stretch, 0, 4);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData("(3.5 2.4 0.3 1.2 0.1)", -1)]
    [InlineData("(3.5 2.4 0.3 1.2 0.1)", -2)]
    [InlineData("(0.5 2.4 2.3 2.2 0.1)", -1)]
    [InlineData("(0.5 2.4 2.3 2.2 0.1)", -2)]
    [InlineData("(0.5 2.4 2.3 1.2 0.1)", -1)]
    [InlineData("(0.5 2.4 2.3 1.2 0.1)", -2)]
    [InlineData("(0.5 2.4 0.3 1.2 0.1)", -1)]
    [InlineData("(0.5 2.4 0.3 1.2 0.1)", -2)]
    [InlineData("(0.5 7.4)", 1)]
    public void AMovedChord_StaysWithinFourFrets(string chord, int semitones) => AssertMovedWithinTheHand(chord, semitones);

    [Fact]
    public void AMovedBassChord_WhoseOpenStringMustGoWhereAnotherNoteIs_IsNotRefused()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\tuning G2 D2 A1 E1 :4 (9.4 0.3) r r r |");

        var result = new TransposeNotesCommand([WholeBeat(0, 0)], -1).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal([(1, 4), (2, 3)], ChordPlaces(score));
    }

    [Theory]
    // A chord that stays narrow, and one that was too wide for one hand before, keep their strings.
    [InlineData("(3.5 2.4)", 1, new[] { 2, 3 }, new[] { 4, 3 })]
    [InlineData("(1.6 3.5 3.4 2.3 1.2 1.1)", 2, new[] { 1, 2, 3, 4, 5, 6 }, new[] { 3, 5, 5, 4, 3, 3 })]
    [InlineData("(1.6 9.4)", 1, new[] { 1, 3 }, new[] { 2, 10 })]
    public void AMovedChord_ThatNeedsNoOtherStrings_KeepsThem(string chord, int semitones, int[] strings, int[] frets)
    {
        var score = TestSongs.FromAlphaTex(Song(chord + " r r r |"));

        var result = new TransposeNotesCommand([WholeBeat(0, 0)], semitones).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(strings.Zip(frets), ChordPlaces(score));
    }

    [Fact]
    public void AMovedNoteOfAChord_GoesElsewhere_AndTheNoteThatIsNotSelectedStays()
    {
        var score = TestSongs.FromAlphaTex(Song("(0.5 7.4) r r r |"));

        var result = new TransposeNotesCommand([OneNote(0, 0, 2)], 1).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal([(1, 6), (3, 7)], ChordPlaces(score));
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
    public void SetPitch_OnAHarmonicIsRefused_AndOnATiedNoteUntiesIt()
    {
        AssertRefused(Song("12.6{nh} 0.6 0.6 0.6 |"), new SetPitchCommand(Beat(0, 0), LowE, LowestString), "The note on string 6 is a harmonic, so its pitch cannot be changed here.");
        AssertProven(Song("3.6 -.6 0.6 0.6 |"), () => new SetPitchCommand(Beat(0, 1), LowE, LowestString), "3.6 0.6 0.6 0.6 |");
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

    /// <summary>The move to another string as the String box of Details makes it: the note keeps its sound (alphaTab's string numbers).</summary>
    internal static MoveNoteCommand StringMove(Score score, BeatPosition position, int fromString, int toString)
    {
        var note = Selection.Find(score, position)!.GetNoteOnString(fromString)!;
        var place = StringPlace.Of(note, note.Beat.Voice.Bar.Staff, toString)!;
        return MoveNoteCommand.ToPlace(position, fromString, toString, place);
    }

    private static MoveNoteCommand StringMoveIn(string song, int beat, int fromString, int toString) =>
        StringMove(TestSongs.FromAlphaTex(song), Beat(0, beat), fromString, toString);

    /// <summary>Types a string number in the String box of Details with the cursor on the note; the label 1 is the highest string.</summary>
    private static EditResult TypeString(EditorScreen screen, int beat, int cursorString, string label)
    {
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        screen.Cursor.MoveTo(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat], StaffKind.Tab, cursorString, null);
        return new EditorSidePanel(screen, new EditorToolbar(screen)).Set(PanelField.String, label);
    }

    private static void AssertStringRefused(string song, int beat, int cursorString, string label, string sentence)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = TypeString(screen, beat, cursorString, label);

        Assert.False(result.Success);
        Assert.Equal(sentence, result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void MoveToString_KeepsThePitchOnTheStringAboveAndBelow()
    {
        string song = Song("5.6 3.5 0.1 0.6 |");
        AssertProven(song, () => StringMoveIn(song, 0, LowestString, SecondLowestString), "0.5 3.5 0.1 0.6 |");
        AssertProven(song, () => StringMoveIn(song, 1, SecondLowestString, LowestString), "5.6 8.6 0.1 0.6 |");
        AssertProven(song, () => StringMoveIn(song, 2, HighestString, FifthLowestString), "5.6 3.5 5.2 0.6 |");
    }

    [Fact]
    public void SetPitch_WithACapo_TakesAnotherStringWhenTheNearestFretIsBehindTheLastOne()
    {
        // Capo 2 leaves frets 0 to 22. From fret 21 the nearest D#5 would be fret 23 on string 4; string 3 plays it on fret 18.
        const string song = "\\title \"T\" . \\capo 2 :4 21.1 r r r |";
        const int DSharp5 = 75;
        const int AboveEveryString = 89;
        const int ThirdFromTheTop = 4;

        AssertSoundsAfterReopen(song, new SetPitchCommand(Beat(0, 1), DSharp5, AutomaticString), 0, 1, ThirdFromTheTop, DSharp5);
        AssertRefused(song, new SetPitchCommand(Beat(0, 1), AboveEveryString, AutomaticString), "The note F6 cannot be played on a free string of this track.");
    }

    [Fact]
    public void MoveToString_CountsTheCapoAndTheTuning()
    {
        string dropD = "\\title \"T\" . \\tuning E4 B3 G3 D3 A2 D2 \\capo 3 :4 0.5 7.6 0.6 0.6 |";
        AssertSoundsAfterReopen(dropD, StringMoveIn(dropD, 0, SecondLowestString, LowestString), 0, 0, LowestString, 48);
        AssertSoundsAfterReopen(dropD, StringMoveIn(dropD, 1, LowestString, SecondLowestString), 0, 1, SecondLowestString, 48);
    }

    [Fact]
    public void MoveToString_RefusalsLeaveTheSongAsItWas()
    {
        string song = Song("(5.6 0.5) 24.2 0.1 0.6 |");
        AssertStringRefused(song, 0, LowestString, "5", "String 5 already has a note on this beat.");
        AssertStringRefused(song, 1, FifthLowestString, "3", "String 3 cannot play this note.");
        AssertStringRefused(song, 2, HighestString, "0", "This track has strings 1 to 6.");
        AssertStringRefused(song, 3, LowestString, "7", "This track has strings 1 to 6.");
        AssertRefused(song, MoveNoteCommand.ToOtherString(Beat(0, 3), SecondLowestString, HighestString, 0), "String 5 has no note on this beat.");

        string tied = Song("5.6 -.6 0.6 0.6 |");
        AssertProven(tied, () => StringMoveIn(tied, 1, LowestString, SecondLowestString), "5.6 0.5 0.6 0.6 |");
        string harmonicSong = Song("12.6{nh} 0.6 0.6 0.6 |");
        var harmonic = StringMoveIn(harmonicSong, 0, LowestString, SecondLowestString).Apply(TestSongs.FromAlphaTex(harmonicSong));
        Assert.Equal("The harmonic was taken off: string 5 has no harmonic with this pitch.", harmonic.Message);
    }

    // ----- Transpose -----

    [Fact]
    public void Transpose_ASemitoneOrAnOctaveKeepsStringsWhenTheFretFits()
    {
        AssertProven(TwoBars, () => new TransposeNotesCommand([WholeBeat(0, 0)], 1), "1.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
        AssertProven(TwoBars, () => new TransposeNotesCommand([OneNote(0, 1, LowestString)], -1), "0.6 1.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
        AssertProven(TwoBars, () => new TransposeNotesCommand([WholeBeat(0, 0)], OctaveUp), "12.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
        AssertProven(Song("12.6 0.6 0.6 0.6 |"), () => new TransposeNotesCommand([WholeBeat(0, 0)], OctaveDown), "0.6 0.6 0.6 0.6 |");
    }

    [Fact]
    public void Transpose_AChordAndTheEdgeFretsStayExact()
    {
        AssertProven(Song("(3.6 2.5 0.4) 0.6 0.6 0.6 |"), () => new TransposeNotesCommand([WholeBeat(0, 0)], OctaveUp), "(15.6 14.5 12.4) 0.6 0.6 0.6 |");
        AssertProven(Song("(12.1 12.2) 0.6 0.6 0.6 |"), () => new TransposeNotesCommand([WholeBeat(0, 0)], OctaveUp), "(24.1 24.2) 0.6 0.6 0.6 |");
    }

    [Fact]
    public void Transpose_ANoteWhoseFretRunsOutGoesToAFreeString()
    {
        // B3 at fret 24 on the string 2 -> C6 is fret 25 there, so it goes to the high string (fret 20).
        AssertProven(Song("24.2 0.6 0.6 0.6 |"), () => new TransposeNotesCommand([WholeBeat(0, 0)], 1), "20.1 0.6 0.6 0.6 |");
        // Going down: A2 five semitones lower is the open low E string.
        AssertProven(Song("0.5 0.6 0.6 0.6 |"), () => new TransposeNotesCommand([WholeBeat(0, 0)], -5), "0.6 0.6 0.6 0.6 |");
    }

    [Fact]
    public void Transpose_CountsTheCapoAndTheTuningNoteByNote()
    {
        string song = "\\title \"T\" . \\tuning E4 B3 G3 D3 A2 D2 \\capo 2 :4 (3.6 3.5 2.4) 0.1 5.2 3.6 |";
        foreach (int semitones in new[] { 1, -1, OctaveUp, 5, -2, 2 })
        {
            var score = TestSongs.FromAlphaTex(song);
            var before = EditTestHelper.NoteFacts(score).Select(fact => fact.Pitch).Order().ToList();

            var result = new TransposeNotesCommand([WholeBeat(0, 0), WholeBeat(0, 1), WholeBeat(0, 2), WholeBeat(0, 3)], semitones).Apply(score);

            Assert.True(result.Success, result.Message);
            var reopened = TestSongs.RoundTrip(score);
            Assert.Equal(before.Select(pitch => pitch + semitones).Order(), EditTestHelper.NoteFacts(reopened).Select(fact => fact.Pitch).Order());
        }
    }

    private const string NoPlaceInBarOne = "Skipped 1 beat with a note that cannot be played there: bar 1, beat 1.";

    private static void AssertSkipped(string song, SelectedItem[] selection, int semitones, string sentence, string saved)
    {
        var score = TestSongs.FromAlphaTex(song);

        var result = new TransposeNotesCommand(selection, semitones).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains(sentence, result.Message, StringComparison.Ordinal);
        Assert.Equal(EditTestHelper.NoteFacts(TestSongs.FromAlphaTex(saved)), EditTestHelper.NoteFacts(score));
    }

    private static void AssertNothingMoved(string song, SelectedItem[] selection, int semitones, string sentenceStart)
    {
        var score = TestSongs.FromAlphaTex(song);
        var before = EditTestHelper.SavedContent(score);

        var result = new TransposeNotesCommand(selection, semitones).Apply(score);

        Assert.False(result.Success);
        Assert.StartsWith(sentenceStart, result.Message, StringComparison.Ordinal);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Transpose_ABeatWithoutAPlaceIsSkippedAndNamed_TheOthersMove()
    {
        var selection = new[] { WholeBeat(0, 0), WholeBeat(0, 1), WholeBeat(1, 1) };
        AssertSkipped(Song("0.6 3.6 0.6 0.6 | 0.6 24.1 0.6 0.6 |"), selection, 1,
            "Skipped 1 beat with a note that cannot be played there: bar 2, beat 2.", Song("1.6 4.6 0.6 0.6 | 0.6 24.1 0.6 0.6 |"));
        AssertNothingMoved(Song("0.6 3.6 0.6 0.6 |"), [WholeBeat(0, 0)], -1, NoPlaceInBarOne);
    }

    [Fact]
    public void Transpose_WithACapoTheHighestFretIsLower()
    {
        string capo = "\\title \"T\" . \\capo 2 :4 22.1 0.6 0.6 0.6 |";
        AssertNothingMoved(capo, [WholeBeat(0, 0)], 1, NoPlaceInBarOne);
    }

    [Fact]
    public void Transpose_APartOfATieAHarmonicOrMissingNotesAreRefused()
    {
        AssertNothingMoved(Song("3.6 -.6 0.6 0.6 |"), [WholeBeat(0, 0)], 1, "Skipped 1 beat with a tied note: bar 1, beat 1.");
        AssertNothingMoved(Song("12.6{nh} 0.6 0.6 0.6 |"), [WholeBeat(0, 0)], 1, "Skipped 1 beat with a harmonic: bar 1, beat 1.");
        AssertNothingMoved(Song("r 0.6 0.6 0.6 |"), [WholeBeat(0, 0)], 1, "The selection has no notes.");
        AssertNothingMoved(Song("0.6 0.6 0.6 0.6 |"), [], 1, "Nothing is selected.");
        AssertNothingMoved(Song("0.6 0.6 0.6 0.6 |"), [OneNote(0, 0, SecondLowestString)], 1, "A selected note is no longer in the song.");
        AssertNothingMoved(Song("0.6 0.6 0.6 0.6 |"), [WholeBeat(3, 0)], 1, "A selected note is no longer in the song.");
    }

    [Fact]
    public void Transpose_AWholeTrackAndUndoGiveTheSameContent()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        var selection = new Selection();
        selection.SelectTrack(score.Tracks[0]);

        EditTestHelper.AssertUndoRestoresBytes(score, new TransposeNotesCommand(selection.Items, 2));
        EditTestHelper.AssertSavesAsMidi(TestSongs.FromAlphaTex(TwoBars), new TransposeNotesCommand(selection.Items, 2));
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(TwoBars), new TransposeNotesCommand(selection.Items, 2), Song("2.6 4.6 5.6 2.6 | 7.6 7.6 7.6 7.6 |"));
    }

    [Fact]
    public void Transpose_DescribesItselfInPlainWords()
    {
        Assert.Equal("Move up an octave", new TransposeNotesCommand([], OctaveUp).Description);
        Assert.Equal("Move down a semitone", new TransposeNotesCommand([], -1).Description);
        Assert.Equal("Move up 2 semitones", new TransposeNotesCommand([], 2).Description);
        Assert.Equal("Move down 3 semitones", new TransposeNotesCommand([], -3).Description);
        Assert.Equal("Move up 2 octaves", new TransposeNotesCommand([], 2 * OctaveUp).Description);
    }

    // ----- Remap to another scale -----

    private static RemapScaleCommand Remap(ScaleChoice target, OutOfScaleRule rule, params SelectedItem[] items) => new(items, CMajor, target, rule);

    private static SelectedItem[] FourBeats() => [WholeBeat(0, 0), WholeBeat(0, 1), WholeBeat(0, 2), WholeBeat(0, 3)];

    [Fact]
    public void Remap_EveryNoteSoundsAtItsMappedPitchAndUndoRestoresTheFile()
    {
        // A2 B2 C3 -> A-flat, B-flat, C in C minor; fret 4 is Ab2, fret 6 is Bb2.
        AssertProven(Song("5.6 7.6 8.6 3.6 |"), () => Remap(CMinor, OutOfScaleRule.Nearest, WholeBeat(0, 0), WholeBeat(0, 1), WholeBeat(0, 2)), "4.6 6.6 8.6 3.6 |");
    }

    [Fact]
    public void Remap_CountsTheCapoAndTheTuningNoteByNote()
    {
        string song = "\\title \"T\" . \\tuning E4 B3 G3 D3 A2 D2 \\capo 2 :4 (3.6 3.5 2.4) 0.1 5.2 3.6 |";
        var score = TestSongs.FromAlphaTex(song);
        var before = EditTestHelper.NoteFacts(score).Select(fact => (int)fact.Pitch).ToList();

        var result = Remap(DMajor, OutOfScaleRule.Nearest, FourBeats()).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        var expected = before.Select(pitch => ScaleRemap.Map(pitch, CMajor, DMajor, OutOfScaleRule.Nearest)).Order();
        Assert.Equal(expected, EditTestHelper.NoteFacts(TestSongs.RoundTrip(score)).Select(fact => (int)fact.Pitch).Order());
    }

    [Fact]
    public void Remap_ChordNotesAreMappedFromTheirOriginalPitches()
    {
        // C3 and D3 in C major to D major: D3 and E3, not E3 twice.
        var score = TestSongs.FromAlphaTex(Song("(3.5 0.4) 0.6 0.6 0.6 |"));

        Assert.True(Remap(DMajor, OutOfScaleRule.Nearest, WholeBeat(0, 0)).Apply(score).Success);

        Assert.Equal([50, 52], NoteFacts(score, 0).Select(fact => (int)fact.Pitch).Order());
    }

    [Fact]
    public void Remap_TwoNotesLandingOnOnePitchStayTwoNotesOnTwoStrings()
    {
        // C3 and D3 in C major to C minor pentatonic (C Eb F G Bb): both become C3, each on a string of its own.
        var score = TestSongs.FromAlphaTex(Song("(3.5 0.4) 0.6 0.6 0.6 |"));

        Assert.True(Remap(new ScaleChoice(ScaleTable.Find("Minor Pentatonic")!, 0), OutOfScaleRule.Nearest, WholeBeat(0, 0)).Apply(score).Success);

        var notes = NoteFacts(score, 0);
        Assert.Equal([48, 48], notes.Select(fact => (int)fact.Pitch));
        Assert.Equal(2, notes.Select(fact => fact.String).Distinct().Count());
    }

    [Fact]
    public void Remap_ABeatWithAnUnplayableNoteIsSkippedWholeAndListed()
    {
        // E2 would become E-flat 2, below the lowest string: the chord stays as it was, the next beat still changes.
        string song = Song("(0.6 2.5) 5.6 0.6 0.6 |");
        var score = TestSongs.FromAlphaTex(song);
        var before = EditTestHelper.SavedContent(score);
        var command = Remap(CMinor, OutOfScaleRule.Nearest, WholeBeat(0, 0), WholeBeat(0, 1));

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("Skipped 1 beat with a note that cannot be played there: bar 1, beat 1. Choose another setting or another note, or a track whose strings reach that pitch.", result.Message);
        Assert.Equal(EditTestHelper.NoteFacts(TestSongs.FromAlphaTex(Song("(0.6 2.5) 4.6 0.6 0.6 |"))), EditTestHelper.NoteFacts(score));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Remap_NothingIsWrittenWhenEveryBeatIsSkippedOrNothingChanges()
    {
        AssertRefused(Song("0.6 0.6 0.6 0.6 |"), Remap(CMinor, OutOfScaleRule.Nearest, WholeBeat(0, 0), WholeBeat(0, 3)), "Skipped 2 beats with a note that cannot be played there: bar 1, beat 1; bar 1, beat 4. Choose another setting or another note, or a track whose strings reach that pitch.");
        AssertRefused(Song("8.6 0.6 0.6 0.6 |"), Remap(CMinor, OutOfScaleRule.Nearest, WholeBeat(0, 0)), "No selected note changes with these scales.");
        AssertRefused(Song("0.6 0.6 0.6 0.6 |"), Remap(CMinor, OutOfScaleRule.Nearest), "Nothing is selected.");
    }

    [Fact]
    public void Remap_ATieWithBothNotesSelectedChangesAsOne_AndHalfATieIsSkippedWithItsFix()
    {
        // G2 held over two beats becomes A2 in D major: both notes of the tie move together, on the same string.
        AssertProven(Song("3.6 -.6 0.6 0.6 |"), () => Remap(DMajor, OutOfScaleRule.Nearest, WholeBeat(0, 0), WholeBeat(0, 1)), "5.6 -.6 0.6 0.6 |");
        AssertRefused(Song("3.6 -.6 0.6 0.6 |"), Remap(DMajor, OutOfScaleRule.Nearest, WholeBeat(0, 0)), "Skipped 1 beat with a tied note: bar 1, beat 1. Untie them first (L). Or select every note of the tie.");
    }

    [Fact]
    public void Remap_AnOutOfScaleNoteFollowsTheRule()
    {
        // F-sharp 2 (fret 2) is not in C major: Nearest takes it to F (then F in C minor, fret 1); Keep leaves it. A2 changes either way.
        string song = Song("2.6 5.6 0.6 0.6 |");
        AssertProven(song, () => Remap(CMinor, OutOfScaleRule.Nearest, WholeBeat(0, 0), WholeBeat(0, 1)), "1.6 4.6 0.6 0.6 |");
        AssertProven(song, () => Remap(CMinor, OutOfScaleRule.Keep, WholeBeat(0, 0), WholeBeat(0, 1)), "2.6 4.6 0.6 0.6 |");
    }

    // ----- Remap pitches (a table of rules) -----

    private static RemapPitchesCommand RemapPitches(string rules, params SelectedItem[] items)
    {
        Assert.True(PitchRemap.TryParse(rules, out var table, out string error), error);
        return new RemapPitchesCommand(items, table);
    }

    [Fact]
    public void RemapPitches_RulesReadTheOriginalPitchesAndEveryNoteSoundsRightAfterReopen()
    {
        // D3 and G3 with D3>G3 and G3>A3 at once: G3 and A3, not A3 twice.
        var score = TestSongs.FromAlphaTex(Song("(0.4 0.3) 0.6 0.6 0.6 |"));

        Assert.True(RemapPitches("D3>G3, G3>A3", WholeBeat(0, 0)).Apply(score).Success);

        Assert.Equal([55, 57], NoteFacts(TestSongs.RoundTrip(score), 0).Select(fact => (int)fact.Pitch).Order());
    }

    [Fact]
    public void RemapPitches_ANoteLandingOnASamePitchNoteGoesToAFreeString()
    {
        // A2 (A string) and D3 (D string); D3>A2: the D string cannot play A2, the A string is taken, so the low E string (fret 5) takes it.
        var score = TestSongs.FromAlphaTex(Song("(0.5 0.4) 0.6 0.6 0.6 |"));

        Assert.True(RemapPitches("D3>A2", WholeBeat(0, 0)).Apply(score).Success);

        var notes = NoteFacts(score, 0);
        Assert.Equal([45, 45], notes.Select(fact => (int)fact.Pitch));
        Assert.Equal(2, notes.Select(fact => fact.String).Distinct().Count());
        Assert.All(notes, fact => Assert.Equal(0, fact.Voice));
    }

    [Fact]
    public void RemapPitches_WithNoFreeStringTheNoteGoesToVoice2AtTheSameBeat_AndCanBeSelectedThere()
    {
        // E2 (low string) and D3; D3>E2: E2 can only be played on the low string, which is taken, so the new E2 goes to voice 2.
        var score = TestSongs.FromAlphaTex(Song("(0.6 0.4) 0.6 0.6 0.6 |"));
        var command = RemapPitches("D3>E2", WholeBeat(0, 0));
        EditTestHelper.AssertUndoRestoresBytes(score, command);

        Assert.True(command.Apply(score).Success);

        var notes = NoteFacts(score, 0);
        Assert.Equal([(0, 40.0), (1, 40.0)], notes.Select(fact => (fact.Voice, fact.Pitch)).Order());
        var selection = new GuitarProWizard.Core.Editing.Selection();
        selection.SelectBars(score, 0, 0, 0, 0);
        Assert.Contains(selection.Items, item => item.Position == new BeatPosition(0, 0, 0, 1, 0));
        Assert.Equal(2, TestSongs.RoundTrip(score).Tracks[0].Staves[0].Bars[0].Voices.Count);
        Assert.Equal(40, TestSongs.RoundTrip(score).Tracks[0].Staves[0].Bars[0].Voices[1].Beats[0].Notes[0].RealValue);
    }

    [Fact]
    public void RemapPitches_ANoteGoingToVoice2FreesItsStringForTheOtherNotesOfTheBeat()
    {
        // A chord of all six strings. E2 (low string) to A-sharp 4 has no free string in voice 1 (the others are taken), so it goes to voice 2;
        // A2 to F-sharp 2 can only be played on the low string, which E2 leaves: A2 stays in voice 1.
        var score = TestSongs.FromAlphaTex(Song("(0.5 0.6 0.4 0.3 0.2 0.1) 0.6 0.6 0.6 |"));

        var result = RemapPitches("A2>F#2, E2>A#4", WholeBeat(0, 0)).Apply(score);

        Assert.True(result.Success, result.Message);
        var notes = NoteFacts(score, 0);
        Assert.Equal([(0, 42.0), (0, 50.0), (0, 55.0), (0, 59.0), (0, 64.0), (1, 70.0)], notes.Select(fact => (fact.Voice, fact.Pitch)).Order());
    }

    [Fact]
    public void RemapPitches_ABeatWithNoPlaceAtAllIsSkippedAndListed()
    {
        // E2 to E-1 (MIDI 4) is below every string and voice 2 has no string for it either.
        AssertRefused(Song("0.6 0.5 0.6 0.6 |"), RemapPitches("E2>E-1", WholeBeat(0, 0)), "Skipped 1 beat with a note that cannot be played there: bar 1, beat 1. Choose another setting or another note, or a track whose strings reach that pitch.");
    }

    // Bar 1: an open D, two rests, the G chord. Bar 2: the same chord with only its low G tied, and a triplet, so that bar takes no voice 2.
    private const string TiedChords = "0.4 r r (3.6 2.5 0.4 0.3 0.2 3.1) | (-.6 2.5 0.4 0.3 0.2 3.1) r r :8 r {tu 3} r {tu 3} r {tu 3} |";

    private static List<SelectedItem> BothBars(Score score)
    {
        var selection = new GuitarProWizard.Core.Editing.Selection();
        selection.SelectBars(score, 0, 0, 0, 1);
        return [.. selection.Items];
    }

    [Fact]
    public void RemapPitches_AChordSkippedForItsTie_KeepsEveryNote_AndUndoGivesTheSongBack()
    {
        var score = TestSongs.FromAlphaTex(Song(TiedChords));
        var command = RemapPitches("D3>C3", [.. BothBars(score)]);
        EditTestHelper.AssertUndoRestoresBytes(score, command);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains("bar 1, beat 4", result.Message);
        Assert.Contains("bar 2, beat 1", result.Message);
        var firstBar = score.Tracks[0].Staves[0].Bars[0];
        Assert.Equal(6, firstBar.Voices[0].Beats[3].Notes.Count);
        Assert.Single(firstBar.Voices);
        Assert.Equal(48, firstBar.Voices[0].Beats[0].Notes[0].RealValue);
    }

    private static EditorScreen OpenTiedChords()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Song(TiedChords)), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);
        return screen;
    }

    [Fact]
    public void RemapPitches_TriedInTheDialog_CancelAndKeepLoseNoNote()
    {
        var tool = EditorTools.Registry.ForId("remap-pitches")!;
        var first = ToolValues.Defaults(tool.Fields).With("rules", "D3>C3");
        var second = ToolValues.Defaults(tool.Fields).With("rules", "D3>B2");
        var screen = OpenTiedChords();
        var saved = EditTestHelper.SavedContent(screen.Score);

        var cancelled = new ToolTrial(screen, tool);
        Assert.True(cancelled.Try(first).Success);
        cancelled.Cancel();
        Assert.Equal(saved, EditTestHelper.SavedContent(screen.Score));

        var kept = new ToolTrial(screen, tool);
        Assert.True(kept.Try(first).Success);
        Assert.True(kept.Try(second).Success);
        Assert.True(kept.Keep(second));
        var direct = OpenTiedChords();
        Assert.True(tool.Run(direct, second).Success);
        Assert.Equal(EditTestHelper.NoteFacts(direct.Score), EditTestHelper.NoteFacts(screen.Score));
    }

    [Theory]
    [InlineData(0, null, "Every selected note has this note name already.")]
    [InlineData(null, 3, "Every selected note is in this octave already.")]
    [InlineData(0, 3, "Every selected note has this pitch already.")]
    public void SetPitch_ThatChangesNoNote_IsRefused_AndLeavesNoUndoStep(int? pitchClass, int? octave, string sentence)
    {
        // Fret 8 on the low E string is C3.
        var score = TestSongs.FromAlphaTex(Song("8.6 0.6 0.6 0.6 |"));
        var history = new EditHistory(score);

        var result = history.Do(new SetNotePitchCommand([WholeBeat(0, 0)], pitchClass, octave));

        Assert.False(result.Success);
        Assert.Equal(sentence, result.Message);
        Assert.Equal(0, history.UndoSteps);
    }

    // ----- Transpose diatonically -----

    private static TransposeDiatonicallyCommand Diatonic(ScaleChoice scale, int steps, OutsideDirection outside, params SelectedItem[] items) => new(items, scale, steps, outside);

    [Fact]
    public void Diatonic_AThirdUpIsTwoScaleStepsInCMajorAndInAMinor_AndUndoRestoresTheFile()
    {
        // C major: C3 > E3, A2 > C3, G2 > B2.
        AssertProven(Song("8.6 5.6 3.6 0.6 |"), () => Diatonic(CMajor, 2, OutsideDirection.Up, WholeBeat(0, 0), WholeBeat(0, 1), WholeBeat(0, 2)), "12.6 8.6 7.6 0.6 |");
        // A minor: A2 > C3, B2 > D3 (a third is three or four semitones, by the scale).
        var aMinor = new ScaleChoice(ScaleTable.Find("Natural Minor")!, 9);
        AssertProven(Song("5.6 7.6 0.6 0.6 |"), () => Diatonic(aMinor, 2, OutsideDirection.Up, WholeBeat(0, 0), WholeBeat(0, 1)), "8.6 10.6 0.6 0.6 |");
    }

    [Fact]
    public void Diatonic_ADiatonicThirdDownMovesDownTheScale()
    {
        // C major: C3 > A2, E3 > C3.
        AssertProven(Song("8.6 12.6 0.6 0.6 |"), () => Diatonic(CMajor, -2, OutsideDirection.Up, WholeBeat(0, 0), WholeBeat(0, 1)), "5.6 8.6 0.6 0.6 |");
    }

    [Fact]
    public void Diatonic_ANoteOutsideTheScaleFirstMovesInTheStatedDirection()
    {
        // G-sharp 2 in C major: up to A2 then two steps = C3; down to G2 then two steps = B2.
        AssertProven(Song("4.6 0.6 0.6 0.6 |"), () => Diatonic(CMajor, 2, OutsideDirection.Up, WholeBeat(0, 0)), "8.6 0.6 0.6 0.6 |");
        AssertProven(Song("4.6 0.6 0.6 0.6 |"), () => Diatonic(CMajor, 2, OutsideDirection.Down, WholeBeat(0, 0)), "7.6 0.6 0.6 0.6 |");
    }

    [Fact]
    public void Diatonic_ChordNotesMoveFromTheirOriginalPitches_AndABeatWithNoPlaceIsSkippedAndListed()
    {
        // C3 and E3 in C major, one step up: D3 and F3.
        var chord = TestSongs.FromAlphaTex(Song("(3.5 2.4) 0.6 0.6 0.6 |"));
        Assert.True(Diatonic(CMajor, 1, OutsideDirection.Up, WholeBeat(0, 0)).Apply(chord).Success);
        Assert.Equal([50, 53], NoteFacts(chord, 0).Select(fact => (int)fact.Pitch).Order());

        // E2 two steps down is C2, below the lowest string: that beat stays, the A2 beat still moves to F2.
        var score = TestSongs.FromAlphaTex(Song("0.6 5.6 0.6 0.6 |"));
        var command = Diatonic(CMajor, -2, OutsideDirection.Up, WholeBeat(0, 0), WholeBeat(0, 1));

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("Skipped 1 beat with a note that cannot be played there: bar 1, beat 1. Choose another setting or another note, or a track whose strings reach that pitch.", result.Message);
        Assert.Equal(EditTestHelper.NoteFacts(TestSongs.FromAlphaTex(Song("0.6 1.6 0.6 0.6 |"))), EditTestHelper.NoteFacts(score));
        AssertRefused(Song("8.6 0.6 0.6 0.6 |"), Diatonic(CMajor, 0, OutsideDirection.Up, WholeBeat(0, 0)), "No selected note changes with these steps.");
    }

    private static List<(int Track, int Bar, int Voice, int Beat, double String, double Fret, double Pitch, int Duration)> NoteFacts(Score score, int beat) =>
        EditTestHelper.NoteFacts(score).Where(fact => fact.Beat == beat).ToList();

    private const string DeadOnly = "Dead notes have no pitch, so nothing was changed.";

    /// <summary>Each note of the bar as string:fret, the string counted from the lowest; an x has no fret.</summary>
    private static string Places(Score score, int bar = 0) => string.Join(" ", score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.Select(beat =>
        string.Join("+", beat.Notes.OrderBy(note => note.String).Select(note => note.IsDead ? $"{(int)note.String}:x" : $"{(int)note.String}:{(int)note.Fret}"))));

    private static SelectedItem[] AllBeats => [WholeBeat(0, 0), WholeBeat(0, 1), WholeBeat(0, 2), WholeBeat(0, 3)];

    private static void AssertMoved(string bar, IEditCommand command, string places)
    {
        var score = TestSongs.FromAlphaTex(Song(bar));
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message ?? "");
        Assert.Equal(places, Places(score));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData("x.6 5.6 x.6 5.6 |", "1:x 1:4 1:x 1:4")]
    [InlineData("(5.4 x.5) 5.4 (5.4 x.5 x.6) 5.4 |", "2:x+3:4 3:4 1:x+2:x+3:4 3:4")]
    [InlineData("x.6 -.6 5.5 5.5 |", "1:x 1:x 2:4 2:4")]
    public void OneDown_LeavesEveryDeadNoteOnItsString_AndSkipsNothing(string bar, string places)
    {
        AssertMoved(bar, new TransposeNotesCommand(AllBeats, -1), places);
    }

    [Fact]
    public void ANoteThatNeedsTheStringOfADeadNote_GetsIt_AndTheDeadNoteTakesAFreeString()
    {
        var score = TestSongs.FromAlphaTex(Song("(x.6 0.5) r r r |"));

        var result = new TransposeNotesCommand([WholeBeat(0, 0)], -1).Apply(score);

        Assert.True(result.Success, result.Message);
        var notes = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes;
        var sounding = notes.Single(note => !note.IsDead);
        var dead = notes.Single(note => note.IsDead);
        Assert.Equal((1, 4), ((int)sounding.String, (int)sounding.Fret));
        Assert.NotEqual(1, (int)dead.String);
        Assert.Equal(0, (int)dead.Fret);
    }

    [Fact]
    public void OnlyDeadNotesSelected_IsRefused_ButPitchStillSetsThem()
    {
        AssertRefused(Song("x.6 x.5 r r |"), new TransposeNotesCommand([WholeBeat(0, 0), WholeBeat(0, 1)], -1), DeadOnly);
        var score = TestSongs.FromAlphaTex(Song("x.6 r r r |"));
        Assert.True(new SetNotePitchCommand([WholeBeat(0, 0)], 7, null).Apply(score).Success);
    }

    [Fact]
    public void SettingThePitchOfAChordWithADeadNote_LeavesTheDeadNote()
    {
        AssertMoved("(x.6 5.4) r r r |", new SetNotePitchCommand([WholeBeat(0, 0)], 2, null), "1:x+3:0   ");
    }

    [Fact]
    public void AChordNameAboveABeatOfDeadNotes_MovesWithTheOthers()
    {
        var score = TestSongs.FromAlphaTex(Song("(x.6 x.5){ch \"Am\"} 5.4 r r |"));
        var before = EditTestHelper.SavedContent(score);
        var command = new TransposeNotesCommand([WholeBeat(0, 0), WholeBeat(0, 1)], -1);

        Assert.True(command.Apply(score).Success);

        Assert.NotEqual("Am", score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Chord!.Name);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void TheBatchAndTheEditor_PutEveryDeadNoteOnTheSameString()
    {
        const string bar = "(x.6 5.4) x.5 (5.3 x.4) x.6 |";
        var batch = TestSongs.FromAlphaTex(Song(bar));
        var editor = TestSongs.FromAlphaTex(Song(bar));

        Repitcher.Apply(batch, new PitchPlan { Semitones = -1 });
        Assert.True(new TransposeNotesCommand(AllBeats, -1).Apply(editor).Success);

        Assert.Equal(Places(batch), Places(editor));
    }

    [Fact]
    public void RemapPitches_TheNoteThatGoesToVoice2_TakesItsMarksAlong()
    {
        // D3>F2: the new F2 has only the low string, which is taken, so the D string's note goes to voice 2. The top of its bend, E3, goes to G2.
        var score = TestSongs.FromAlphaTex(Song("(0.6 0.4{v lf 2 b (0 4)}) 0.6 0.6 0.6 |"));
        EditTestHelper.AssertUndoRestoresBytes(score, RemapPitches("D3>F2, E3>G2", WholeBeat(0, 0)));

        Assert.True(RemapPitches("D3>F2, E3>G2", WholeBeat(0, 0)).Apply(score).Success);

        var moved = score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats[0].Notes[0];
        Assert.NotEqual(VibratoType.None, moved.Vibrato);
        Assert.NotEqual(Fingers.Unknown, moved.LeftHandFinger);
        Assert.NotEmpty(moved.BendPoints!);
    }

    [Theory]
    [InlineData("(0.6 0.4{h}) 2.4 0.6 0.6 |", 0)]
    [InlineData("2.4{h} (0.6 0.4) 0.6 0.6 |", 1)]
    public void RemapPitches_AHammerOnFromOrIntoTheNoteThatGoesToVoice2_IsTakenOffAndCounted(string bar, int chordBeat)
    {
        var score = TestSongs.FromAlphaTex(Song(bar));
        EditTestHelper.AssertUndoRestoresBytes(score, RemapPitches("D3>E2", WholeBeat(0, chordBeat)));

        var result = RemapPitches("D3>E2", WholeBeat(0, chordBeat)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("1 hammer-on, pull-off or slide was taken off: voice 2 has only rests around the moved note.", result.Message);
        Assert.DoesNotContain(ScoreFacts.AllNotes(score), note => note.IsHammerPullOrigin);
    }
}
