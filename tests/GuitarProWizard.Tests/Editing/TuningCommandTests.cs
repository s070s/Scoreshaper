using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Validation;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class TuningCommandTests
{
    // Standard tuning sounds E2 A2 D3 G3 B3 E4; alphaTex writes strings from the highest (6 = the lowest, alphaTab's string 1).
    private const string Header = "\\title \"T\" . ";
    private const string Song = Header + ":4 0.6 2.6 (0.6 2.5) 0.1 | 5.6 3.5 0.1 r |";
    private static readonly int[] StandardPitches = [40, 42, 40, 47, 64, 45, 48, 64];
    private static readonly int[] DropD = [38, 45, 50, 55, 59, 64];
    private static readonly int[] Ukulele = [67, 60, 64, 69];

    private static List<int> Pitches(Score score) =>
        score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue).ToList();

    /// <summary>Applies the command; the notes sound as expected (fixed MIDI numbers), the saved Guitar Pro file reopens with the same notes, tuning and capo, MIDI saves, undo gives the same content.</summary>
    private static void Prove(string song, Func<IEditCommand> command, int[] expectedPitches, int expectedCapo, int expectedStrings)
    {
        var score = TestSongs.FromAlphaTex(song);
        Assert.True(command().Apply(score).Success);
        Assert.Equal(expectedPitches, Pitches(score));

        var reopened = ScoreReader.Load(GuitarProWriter.ToBytes(score));
        var content = new ExpectedContent(score.MasterBars.Count, score.Tracks.Count, ScoreFacts.CountNotes(score));
        Assert.Equal("", OutputValidator.CheckGuitarPro(GuitarProWriter.ToBytes(score), content, out _));
        Assert.Equal(EditTestHelper.NoteFacts(score), EditTestHelper.NoteFacts(reopened));
        Assert.Equal(expectedCapo, (int)reopened.Tracks[0].Staves[0].Capo);
        Assert.Equal(expectedStrings, reopened.Tracks[0].Staves[0].Tuning.Count);
        Assert.Equal(score.Tracks[0].Staves[0].Tuning, reopened.Tracks[0].Staves[0].Tuning);

        EditTestHelper.AssertSavesAsMidi(TestSongs.FromAlphaTex(song), command());
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), command());
    }

    [Fact]
    public void KeepSound_DropD_MovesFretsAndEveryNoteSoundsTheSame()
    {
        Prove(Song, () => new SetTuningCommand(0, DropD, 0, TuningKeep.Sound), StandardPitches, 0, 6);

        var score = TestSongs.FromAlphaTex(Song);
        new SetTuningCommand(0, DropD, 0, TuningKeep.Sound).Apply(score);
        var first = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        Assert.Equal((1, 2), ((int)first.String, (int)first.Fret));
        Assert.Equal("Drop D", score.Tracks[0].Staves[0].StringTuning.Name);
    }

    [Fact]
    public void KeepFrets_DropD_KeepsStringsAndFretsSoTheNotesSoundLower()
    {
        Prove(Song, () => new SetTuningCommand(0, DropD, 0, TuningKeep.Frets), [38, 40, 38, 47, 64, 43, 48, 64], 0, 6);
    }

    [Fact]
    public void KeepSound_CapoOnFretTwo_MovesNotesToStringsAndFretsThatFit()
    {
        const string capoSong = Header + ":4 3.6 0.5 0.1 r |";
        Prove(capoSong, () => new SetCapoCommand(0, 2, TuningKeep.Sound), [43, 45, 64], 2, 6);
    }

    [Fact]
    public void KeepFrets_CapoOnFretTwo_SoundsTwoSemitonesHigherAndOffRestoresIt()
    {
        const string capoSong = Header + ":4 3.6 0.5 0.1 r |";
        Prove(capoSong, () => new SetCapoCommand(0, 2, TuningKeep.Frets), [45, 47, 66], 2, 6);

        var score = TestSongs.FromAlphaTex(capoSong);
        new SetCapoCommand(0, 2, TuningKeep.Frets).Apply(score);
        Assert.True(new SetCapoCommand(0, 0, TuningKeep.Frets).Apply(score).Success);
        Assert.Equal([43, 45, 64], Pitches(score));
    }

    [Fact]
    public void KeepSound_NotesThatCannotKeepTheirSound_ReturnAQuestionAndChangeNothing()
    {
        const string lowSong = Header + ":4 0.6 0.6 2.5 5.5 |";
        var command = new SetCapoCommand(0, 5, TuningKeep.Sound);
        AssertRefused(lowSong, command, Question("2 notes cannot keep their sound (bar 1, beat 1; bar 1, beat 2)."));
        Assert.True(command.IsQuestion);

        var score = TestSongs.FromAlphaTex(lowSong);
        var answered = new SetCapoCommand(0, 5, TuningKeep.Frets);
        Assert.True(answered.Apply(score).Success);
        Assert.False(answered.IsQuestion);
        Assert.Equal([45, 45, 52, 55], Pitches(score));
    }

    [Fact]
    public void KeepSound_MoreOrFewerStrings_EveryNoteSoundsTheSame()
    {
        int[] sevenStrings = [35, 40, 45, 50, 55, 59, 64];
        Prove(Song, () => new SetTuningCommand(0, sevenStrings, 0, TuningKeep.Sound), StandardPitches, 0, 7);

        const string noLowE = Header + ":4 5.6 0.5 0.4 0.1 |";
        Prove(noLowE, () => new SetTuningCommand(0, [45, 50, 55, 59, 64], 0, TuningKeep.Sound), [45, 45, 50, 64], 0, 5);
    }

    [Fact]
    public void KeepFrets_ANoteOnAStringThatIsGone_IsRefusedNamingTheBar()
    {
        AssertRefused(Song, new SetTuningCommand(0, [45, 50, 55, 59, 64], 0, TuningKeep.Frets), "4 notes are on a string the new tuning does not have (bar 1, beat 1; bar 1, beat 2; bar 1, beat 3; bar 2, beat 1).");
    }

    private static (int String, int Fret, int Pitch)[] Places(Score score) =>
        score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)
            .Select(note => ((int)note.String, (int)note.Fret, (int)note.RealValue)).ToArray();

    private static void AssertPlaces(string song, int[] lowToHigh, TuningKeep keep, params (int String, int Fret, int Pitch)[] expected)
    {
        var score = TestSongs.FromAlphaTex(song);

        var result = new SetTuningCommand(0, lowToHigh, 0, keep).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, Places(score));
        Assert.Equal(expected, Places(TestSongs.RoundTrip(score)));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new SetTuningCommand(0, lowToHigh, 0, keep));
    }

    private const string SevenStringHeader = Header + "\\tuning E4 B3 G3 D3 A2 E2 B1 . ";
    private static readonly int[] SevenStrings = [35, 40, 45, 50, 55, 59, 64];
    private static readonly int[] SixStrings = [40, 45, 50, 55, 59, 64];

    [Fact]
    public void KeepFrets_AStringAddedAtEitherEnd_LeavesEveryNoteOnItsString()
    {
        const string song = Header + ":4 0.6 2.5 2.4 0.1 |";

        AssertPlaces(song, SevenStrings, TuningKeep.Frets, (2, 0, 40), (3, 2, 47), (4, 2, 52), (7, 0, 64));
        AssertPlaces(song, [.. SixStrings, 69], TuningKeep.Frets, (1, 0, 40), (2, 2, 47), (3, 2, 52), (6, 0, 64));
        // A typed seven-string tuning a whole step down: no open pitch is the same, but the low string is still the new one.
        AssertPlaces(song, [33, 38, 43, 48, 53, 57, 62], TuningKeep.Frets, (2, 0, 38), (3, 2, 45), (4, 2, 50), (7, 0, 62));
    }

    [Fact]
    public void KeepFrets_AStringTakenOffAtEitherEnd_LeavesEveryNoteOnItsString()
    {
        AssertPlaces(SevenStringHeader + ":4 0.6 2.5 2.4 0.1 |", SixStrings, TuningKeep.Frets, (1, 0, 40), (2, 2, 47), (3, 2, 52), (6, 0, 64));
        AssertPlaces(SevenStringHeader + ":4 0.6 2.5 2.4 0.2 |", SevenStrings[..6], TuningKeep.Frets, (2, 0, 40), (3, 2, 47), (4, 2, 52), (6, 0, 59));
    }

    [Fact]
    public void KeepSound_StringsAddedOrTakenOffAtTheLowEnd_LeaveEveryNoteOnTheSameString()
    {
        const string bass = Header + "\\tuning G2 D2 A1 E1 . :4 3.4 5.3 7.2 9.1 |";
        AssertPlaces(bass, [23, 28, 33, 38, 43], TuningKeep.Sound, (2, 3, 31), (3, 5, 38), (4, 7, 45), (5, 9, 52));

        const string guitar = Header + ":4 0.6 2.5 2.4 0.1 |";
        AssertPlaces(guitar, [30, 35, .. SixStrings], TuningKeep.Sound, (3, 0, 40), (4, 2, 47), (5, 2, 52), (8, 0, 64));

        // The note of the low B string moves to the low E; every other note keeps its string.
        AssertPlaces(SevenStringHeader + ":4 5.7 3.6 2.5 0.1 |", SixStrings, TuningKeep.Sound, (1, 0, 40), (1, 3, 43), (2, 2, 47), (6, 0, 64));
    }

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    [Fact]
    public void TuningWindow_CountsTheStringsTakenOffAndAddedAtTheLowEnd()
    {
        using var screen = Open(Header + ":4 0.5 2.4 2.3 0.1 |");
        var state = new TuningWindowState(screen.Score, 0) { Keep = TuningKeep.Frets };
        Assert.True(state.SetStringCount(5, atLowEnd: true).Success);
        Assert.True(state.SetStringCount(6, atLowEnd: false).Success);

        var result = state.Apply(screen, null);

        Assert.True(result.Success, result.Message);
        Assert.Equal([(1, 0, 45), (2, 2, 52), (3, 2, 57), (5, 0, 64)], Places(screen.Score));
    }

    [Fact]
    public void TuningWindow_AStringTakenOffAndPutBackAtTheLowEnd_MovesNothing()
    {
        using var screen = Open(Header + ":4 0.6 2.5 2.4 0.1 |");
        var state = new TuningWindowState(screen.Score, 0) { Keep = TuningKeep.Frets };
        Assert.True(state.SetStringCount(5, atLowEnd: true).Success);
        Assert.True(state.SetStringCount(6, atLowEnd: true).Success);
        Assert.True(state.SetString(0, "D2").Success);

        var result = state.Apply(screen, null);

        Assert.True(result.Success, result.Message);
        Assert.Equal([(1, 0, 38), (2, 2, 47), (3, 2, 52), (6, 0, 64)], Places(screen.Score));
    }

    [Fact]
    public void KeepFrets_FretsBeyondTheCapoLimit_AreRefusedNamingTheBar()
    {
        const string highSong = Header + ":4 r r r r | 22.1 r r r |";
        AssertRefused(highSong, new SetCapoCommand(0, 3, TuningKeep.Frets), "With the capo on fret 3 the highest fret is 21, and 1 note lies above it (bar 2, beat 1). Put it on a thinner string or an octave lower first.");
        Prove(highSong, () => new SetCapoCommand(0, 3, TuningKeep.Sound), [86], 3, 6);
    }

    [Fact]
    public void Ukulele_AndBanjoAreNamedTuningsAndFourStringsKeepTheirFrets()
    {
        const string fourStrings = Header + ":4 0.6 2.5 3.4 0.3 |";
        Prove(fourStrings, () => new SetTuningCommand(0, Ukulele, 0, TuningKeep.Frets), [67, 62, 67, 69], 0, 4);

        var score = TestSongs.FromAlphaTex(fourStrings);
        new SetTuningCommand(0, Ukulele, 0, TuningKeep.Frets).Apply(score);
        Assert.Equal("Ukulele", score.Tracks[0].Staves[0].StringTuning.Name);
        Assert.Equal("Banjo open G", Tunings.NameOf([67, 50, 55, 59, 62], isBass: false));
        Assert.Contains(Tunings.NamedFor(4, isBass: false), named => named.Name == "Ukulele" && named.LowToHigh.SequenceEqual(Ukulele));
        Assert.Contains(Tunings.NamedFor(6, isBass: false), named => named.Name == "DADGAD" && named.LowToHigh.SequenceEqual([38, 45, 50, 55, 57, 62]));
        Assert.Contains(Tunings.NamedFor(5, isBass: false), named => named.Name == "Banjo open G");
    }

    [Theory]
    [InlineData("\\tuning E4 B3 G3 D3 A2 D2 . :4 x.6 2.6 (x.6 2.5) 3.4 |", 0)]
    [InlineData("\\tuning D#4 A#3 F#3 C#3 G#2 D#2 . :4 x.6 1.6 (x.6 2.5) 3.4 |", 0)]
    [InlineData(":4 x.6 2.6 (x.6 2.5) 3.4 |", 2)]
    public void KeepSound_ADeadNoteOnAnOpenStringStopsNothing(string bar, int capo)
    {
        SetTuningCommand Command() => new(0, [40, 45, 50, 55, 59, 64], capo, TuningKeep.Sound);
        var score = TestSongs.FromAlphaTex(Header + bar);
        List<Note> Notes() => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes).ToList();
        var soundBefore = Notes().Where(note => !note.IsDead).Select(note => (int)note.RealValue).ToList();

        var result = Command().Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(soundBefore, Notes().Where(note => !note.IsDead).Select(note => (int)note.RealValue));
        Assert.Equal([1, 1], Notes().Where(note => note.IsDead).Select(note => (int)note.String));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(Header + bar), Command());
    }

    [Fact]
    public void Hear_GivesEachStringsPitchWithTheCapo()
    {
        Assert.Equal([42, 47, 52, 57, 61, 66], TuningPitches.Hear([40, 45, 50, 55, 59, 64], 2));
    }

    [Fact]
    public void Refuses_AnImpossibleTuningCapoOrTrack()
    {
        AssertRefused(Song, new SetTuningCommand(0, [40, 45], 0, TuningKeep.Sound), "A track has 3 to 10 strings.");
        AssertRefused(Song, new SetTuningCommand(0, [40, 45, 50, 55, 59, 128], 0, TuningKeep.Sound), "Every string must be tuned between C-1 and G9.");
        AssertRefused(Song, new SetCapoCommand(0, 13, TuningKeep.Sound), "The capo goes on fret 1 to 12, or off.");
        AssertRefused(Song, new SetCapoCommand(0, 0, TuningKeep.Sound), "The tuning and the capo are already like this.");
        AssertRefused(Song, new SetCapoCommand(4, 2, TuningKeep.Sound), "There is no such track in this song.");
    }

    [Fact]
    public void NotationAtCapo_ShiftsOnlyTheDrawingAndIsSavedWithTheSong()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\capo 2 :4 3.6 0.5 0.1 r |");
        double before = score.Tracks[0].Staves[0].DisplayTranspositionPitch;
        var pitches = Pitches(score);

        // Written pitch 10: an octave less the two frets of the capo.
        Assert.True(new SetWrittenPitchCommand(0, 10).Apply(score).Success);

        Assert.Equal(before + 2, score.Tracks[0].Staves[0].DisplayTranspositionPitch);
        Assert.Equal(before + 2, ScoreReader.Load(GuitarProWriter.ToBytes(score)).Tracks[0].Staves[0].DisplayTranspositionPitch);
        Assert.Equal(pitches, Pitches(score));
    }

    [Fact]
    public void NotationAtCapo_FollowsALaterCapoChangeAndUndoGoesBack()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\capo 2 :4 3.6 0.5 0.1 r |");
        double soundingShift = score.Tracks[0].Staves[0].DisplayTranspositionPitch;
        Assert.True(new SetWrittenPitchCommand(0, 10).Apply(score).Success);
        var moveCapo = new SetCapoCommand(0, 4, TuningKeep.Frets);

        Assert.True(moveCapo.Apply(score).Success);
        Assert.Equal(soundingShift + 4, score.Tracks[0].Staves[0].DisplayTranspositionPitch);

        moveCapo.Undo(score);
        Assert.Equal(soundingShift + 2, score.Tracks[0].Staves[0].DisplayTranspositionPitch);
    }

    [Fact]
    public void TheShapesAtTheCapo_AreDrawnTheSameWhereverTheCapoGoes_AndUndoneStepByStep()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\capo 3 :4 0.1 r r r |");
        var staff = score.Tracks[0].Staves[0];
        var openHighE = staff.Bars[0].Voices[0].Beats[0].Notes[0];
        Assert.True(new SetWrittenPitchCommand(0, 9).Apply(score).Success);
        Assert.Equal(76, openHighE.DisplayValue);
        var toFive = new SetCapoCommand(0, 5, TuningKeep.Frets);
        var off = new SetCapoCommand(0, 0, TuningKeep.Frets);

        Assert.True(toFive.Apply(score).Success);
        Assert.Equal((76, 7), ((int)openHighE.DisplayValue, SetWrittenPitchCommand.Of(score.Tracks[0])));
        Assert.True(off.Apply(score).Success);
        Assert.Equal((76, 12), ((int)openHighE.DisplayValue, SetWrittenPitchCommand.Of(score.Tracks[0])));

        off.Undo(score);
        Assert.Equal(7, SetWrittenPitchCommand.Of(score.Tracks[0]));
        toFive.Undo(score);
        Assert.Equal(9, SetWrittenPitchCommand.Of(score.Tracks[0]));
    }

    [Fact]
    public void AStaffAnOctaveUp_StaysThereWhenTheCapoMoves()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\capo 3 :4 0.1 r r r |");

        Assert.True(new SetCapoCommand(0, 5, TuningKeep.Frets).Apply(score).Success);

        Assert.Equal(12, SetWrittenPitchCommand.Of(score.Tracks[0]));
    }

    [Fact]
    public void ACapoThatPutsAnOldFretAboveTheLimit_IsStillRefused()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 23.1 2.6 3.6 0.6 |");

        var result = new SetTuningCommand(0, [40, 45, 50, 55, 59, 64], 2, TuningKeep.Frets).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("With the capo on fret 2 the highest fret is 22, and 1 note lies above it (bar 1, beat 1). Put it on a thinner string or an octave lower first.", result.Message);
    }

    // ----- Frets above 24 that the song already has (R6-U06-001) -----

    private const string HighSong = Header + ":4 27.5 0.4 0.1 r |";

    private static List<(int String, int Fret)> Places(string song, IEditCommand command)
    {
        var score = TestSongs.FromAlphaTex(song);
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
        return score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)
            .Select(note => ((int)note.String, (int)note.Fret)).ToList();
    }

    [Theory]
    [InlineData(TuningKeep.Sound)]
    [InlineData(TuningKeep.Frets)]
    public void AFretAbove24_DoesNotStopAnotherLowString(TuningKeep keep)
    {
        SetTuningCommand Command() => new(0, DropD, 0, keep);

        Prove(HighSong, Command, [72, 50, 64], 0, 6);
        Assert.Equal([(2, 27), (3, 0), (6, 0)], Places(HighSong, Command()));
    }

    [Fact]
    public void AFretAbove24_DoesNotStopAnAddedLowString()
    {
        SetTuningCommand Command() => new(0, [35, 40, 45, 50, 55, 59, 64], 0, TuningKeep.Sound);

        Prove(HighSong, Command, [72, 50, 64], 0, 7);
        Assert.Equal([(3, 27), (4, 0), (7, 0)], Places(HighSong, Command()));
    }

    [Fact]
    public void KeepSound_AnotherNoteMayGoAbove24UpToTheHighestFretInUse()
    {
        const string song = Header + ":4 27.5 24.1 r r |";
        SetTuningCommand Command() => new(0, [40, 45, 50, 55, 59, 63], 0, TuningKeep.Sound);

        Prove(song, Command, [72, 88], 0, 6);
        Assert.Equal([(2, 27), (6, 25)], Places(song, Command()));
    }

    [Fact]
    public void KeepSound_ACapoTakesTheHighestFretDownByItsOwn()
    {
        const string song = Header + ":4 27.1 r r r |";
        SetCapoCommand Command() => new(0, 2, TuningKeep.Sound);

        Prove(song, Command, [91], 2, 6);
        Assert.Equal([(6, 25)], Places(song, Command()));
    }

    [Fact]
    public void KeepSound_ANoteAboveBothLimits_IsStillRefused()
    {
        var command = new SetTuningCommand(0, [38, 43, 48, 53, 57, 62], 0, TuningKeep.Sound);

        AssertRefused(Header + ":4 27.1 r r r |", command, Question("1 note cannot keep its sound (bar 1, beat 1)."));
        Assert.True(command.IsQuestion);
    }

    [Fact]
    public void KeepFrets_ATrillThatWasAbove24_DoesNotStopTheChange()
    {
        const string song = Header + ":4 25.5{tr 27 16} 0.4 0.1 r |";

        Assert.Equal([(2, 25), (3, 0), (6, 0)], Places(song, new SetTuningCommand(0, DropD, 0, TuningKeep.Frets)));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new SetTuningCommand(0, DropD, 0, TuningKeep.Frets));
    }

    [Fact]
    public void KeepFrets_ACapoThatPutsATrillAboveTheLimit_IsRefused()
    {
        AssertRefused(Header + ":4 5.3{tr 23 16} r r r |", new SetCapoCommand(0, 3, TuningKeep.Frets), "The second note of a trill would be above fret 21 (bar 1, beat 1).");
    }

    private static string Question(string notes) =>
        "Keep the frets instead?\n\n" + notes + " With Keep the frets every note of this track stays on its fret, also the ones that would fit, so the track sounds different. Undo takes it back.";

    [Fact]
    public void KeepSound_AChordThatNeedsOneStringTwice_AsksWithItsBar_AndSaysTheStringIsHeld()
    {
        const string openG = Header + ":4 (3.6 2.5 0.4 0.3 0.2 3.1) r r r |";
        var command = new SetCapoCommand(0, 2, TuningKeep.Sound);

        AssertRefused(openG, command, Question("1 note cannot keep its sound, as another note holds its string (bar 1, beat 1)."));
        Assert.True(command.IsQuestion);
    }

    private const string Named = Header + "\\track \"G\" :2 (0.5 2.4 2.3 1.2 0.1) (2.6 0.4 2.3 3.2 2.1) |";

    private static readonly int[] DStandard = [38, 43, 48, 53, 57, 62];

    /// <summary>The song with these chord names (and no boxes) above the beats of its first bar.</summary>
    private static Score WithNames(string song, params string[] names)
    {
        var score = TestSongs.FromAlphaTex(song);
        for (int index = 0; index < names.Length; index++)
        {
            var beat = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[index];
            beat.ChordId = ChordNaming.IdFor(beat, names[index], []);
        }

        return score;
    }

    private static List<string> Names(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Where(beat => beat.Chord is not null).Select(beat => beat.Chord!.Name)];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void KeepFrets_EveryStringDownAlike_TheChordNamesMoveWithTheNotes(bool hasBox)
    {
        var score = WithNames(Named, "Am", "D/F#");
        if (hasBox)
        {
            var beat = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
            beat.ChordId = ChordNaming.AddBoxChord(score.Tracks[0].Staves[0], ChordBox.FromNotes(beat, "Am").ToChord(), []);
        }

        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);

        var result = history.Do(new SetTuningCommand(0, DStandard, 0, TuningKeep.Frets));

        Assert.True(result.Success, result.Message);
        Assert.StartsWith("The chord names moved with the notes. The key signature is still ", result.Message, StringComparison.Ordinal);
        Assert.Equal(["Gm", "C/E"], Names(score));
        Assert.True(history.Undo().Success);
        Assert.Equal(["Am", "D/F#"], Names(score));
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData("Am", "Am")]
    [InlineData("Abm", "Am")]
    public void KeepFrets_FromEFlatStandard_ANameMovesOnlyWhenItNamedWhatSounded(string name, string expected)
    {
        var score = WithNames(Header + "\\track \"G\" \\tuning Eb4 Bb3 Gb3 Db3 Ab2 Eb2 :1 (0.5 2.4 2.3 1.2 0.1) |", name);

        Assert.True(new SetTuningCommand(0, [40, 45, 50, 55, 59, 64], 0, TuningKeep.Frets).Apply(score).Success);

        Assert.Equal([expected], Names(score));
    }

    [Theory]
    [InlineData(-2, 0, 0, TuningKeep.Frets)]
    [InlineData(-2, -2, 2, TuningKeep.Frets)]
    [InlineData(-12, -12, 0, TuningKeep.Frets)]
    [InlineData(-2, -2, 0, TuningKeep.Sound)]
    public void TuningChange_ThatIsNotOneIntervalWithTheFretsKept_LeavesTheNames(int lowestShift, int otherShift, int capo, TuningKeep keep)
    {
        var score = WithNames(Named, "Am", "D/F#");
        int[] tuning = [40 + lowestShift, 45 + otherShift, 50 + otherShift, 55 + otherShift, 59 + otherShift, 64 + otherShift];

        new SetTuningCommand(0, tuning, capo, keep).Apply(score);

        Assert.Equal(["Am", "D/F#"], Names(score));
    }

    private const string TwoTabStaves = Header + "\\track \"P\" \\staff{tabs} \\tuning E4 B3 G3 D3 A2 E2 :4 0.6 r r r | \\staff{tabs} \\tuning G2 D2 A1 E1 :4 3.4 r r r |";

    private static int[] Strings(Score score, int staff) => Tunings.LowToHigh(score.Tracks[0].Staves[staff]);

    [Fact]
    public void ANewTuningAndACapoOnTheLowerStaff_ChangeThatStaffOnly_AsOneUndoStep()
    {
        var score = TestSongs.FromAlphaTex(TwoTabStaves);
        var before = EditTestHelper.SavedContent(score);
        var history = new EditHistory(score);

        Assert.True(history.Do(new SetTuningCommand(0, [26, 33, 38, 43], 0, TuningKeep.Sound, staffIndex: 1)).Success);
        Assert.Equal([26, 33, 38, 43], Strings(score, 1));
        Assert.Equal([40, 45, 50, 55, 59, 64], Strings(score, 0));
        Assert.Equal(1, history.UndoSteps);
        Assert.True(history.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(score));

        Assert.True(history.Do(new SetCapoCommand(0, 2, TuningKeep.Frets, 1)).Success);
        Assert.Equal((0, 2), ((int)score.Tracks[0].Staves[0].Capo, (int)score.Tracks[0].Staves[1].Capo));
        Assert.Equal("P, lower staff", new TuningWindowState(score, 0, 1).TrackName);
    }

    [Fact]
    public void ChangeInstrument_ChangesBothTabStaves_AndUndoPutsBothBack()
    {
        var score = TestSongs.FromAlphaTex(TwoTabStaves.Replace("G2 D2 A1 E1", "G2 D2 A1 D1", StringComparison.Ordinal));
        var before = EditTestHelper.SavedContent(score);
        var history = new EditHistory(score);

        var result = history.Do(new ChangeInstrumentCommand(0, InstrumentSetups.Find("Bass")!, resetCapo: false));

        Assert.True(result.Success, result.Message);
        Assert.Equal([28, 33, 38, 43], Strings(score, 0));
        Assert.Equal([28, 33, 38, 43], Strings(score, 1));
        Assert.All(score.Tracks[0].Staves, staff => Assert.Equal(-12, (int)staff.DisplayTranspositionPitch));
        Assert.True(history.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ChangeInstrument_WithAChordOfTheLowerStaffThatDoesNotFit_ChangesNeitherStaff()
    {
        var score = TestSongs.FromAlphaTex(TwoTabStaves.Replace("G2 D2 A1 E1 :4 3.4", "G2 D2 A1 E1 B0 :4 (0.1 0.2 0.3 0.4 5.5)", StringComparison.Ordinal));
        var before = EditTestHelper.SavedContent(score);

        var result = new ChangeInstrumentCommand(0, InstrumentSetups.Find("Bass")!, resetCapo: false).Apply(score);

        Assert.False(result.Success);
        Assert.EndsWith("Nothing was changed.", result.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Keep the frets", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ATabStaffWithANormalStaff_AndADrumTrack_BehaveAsBefore()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"P\" \\staff{tabs} \\tuning E4 B3 G3 D3 A2 E2 :4 0.6 r r r | \\staff{score} \\tuning piano :4 c3 r r r |");
        var before = EditTestHelper.SavedContent(score);
        var history = new EditHistory(score);

        Assert.True(history.Do(new ChangeInstrumentCommand(0, InstrumentSetups.Find("Bass")!, resetCapo: false)).Success);

        Assert.Equal([28, 33, 38, 43], Strings(score, 0));
        Assert.False(score.Tracks[0].Staves[1].IsStringed);
        Assert.Equal("P", new TuningWindowState(score, 0).TrackName);
        Assert.False(new SetTuningCommand(0, DropD, 0, TuningKeep.Sound, staffIndex: 1).Apply(score).Success);
        Assert.True(history.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(score));

        var drums = TestSongs.FromAlphaTex(Header + "\\track \"K\" \\instrument percussion :4 38 38 38 38 |");
        var beat = drums.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        beat.ChordId = ChordNaming.IdFor(beat, "Am", []);
        Assert.False(new SetTuningCommand(0, DStandard, 0, TuningKeep.Frets).Apply(drums).Success);
        Assert.Equal("Am", beat.Chord!.Name);
    }

    // ----- Change instrument on two tab staves: the clefs -----

    [Fact]
    public void ChangeInstrument_PutsTheUsualClefOnBothTabStaves_AndUndoPutsItBack()
    {
        var score = TestSongs.FromAlphaTex(TwoTabStaves);
        var history = new EditHistory(score);

        Assert.True(history.Do(new ChangeInstrumentCommand(0, InstrumentSetups.Find("Bass")!, resetCapo: false)).Success);

        Assert.All(score.Tracks[0].Staves, staff => Assert.Equal(Clef.F4, staff.Bars[0].Clef));
        Assert.True(history.Undo().Success);
        Assert.All(score.Tracks[0].Staves, staff => Assert.Equal(Clef.G2, staff.Bars[0].Clef));
    }

    // ----- The question: what it names, and when Keep the frets is offered -----

    private const string FiveStrings = Header + "\\tuning G2 D2 A1 E1 B0 . ";
    private static readonly int[] FourStrings = [28, 33, 38, 43];
    private const string StringTakenOff = " Keep the frets cannot help: these notes are on a string you take off. Move them to another octave first, or keep the string.";

    [Theory]
    // An artificial harmonic on fret 12 of the D string has its place; only the low E has none.
    [InlineData(":4 0.6 12.4{ah 12} r r |")]
    // A natural harmonic on fret 12 of the low string has no place when that string goes up.
    [InlineData(":4 12.6{nh} r r r |")]
    public void TheQuestion_NamesOnlyTheNotesThatFindNoPlace_AlsoWithHarmonics(string bars)
    {
        var command = new SetTuningCommand(0, [41, 45, 50, 55, 59, 64], 0, TuningKeep.Sound);

        AssertRefused(Header + bars, command, Question("1 note cannot keep its sound (bar 1, beat 1)."));
    }

    [Fact]
    public void FewerStrings_WithANoteOnTheStringThatGoes_IsRefusedWithoutAQuestion()
    {
        var command = new SetTuningCommand(0, FourStrings, 0, TuningKeep.Sound);

        AssertRefused(FiveStrings + ":4 0.5 r r r |", command, "1 note cannot keep its sound (bar 1, beat 1)." + StringTakenOff);
        Assert.False(command.IsQuestion);
    }

    [Fact]
    public void FewerStrings_WithNothingOnTheStringThatGoes_StillAsks()
    {
        var command = new SetTuningCommand(0, [29, 33, 38, 43], 0, TuningKeep.Sound);

        AssertRefused(FiveStrings + ":4 0.4 r r r |", command, Question("1 note cannot keep its sound (bar 1, beat 1)."));
        Assert.True(command.IsQuestion);
    }

    [Fact]
    public void TheTuningWindowsWayWithoutAQuestion_DoesNotAdviseKeepTheFrets_WhenItWouldBeRefused()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(FiveStrings + ":4 0.5 r r r |"), "", SongPlace.New, [], []));
        var state = new TuningWindowState(screen.Score, 0);
        Assert.True(state.SetStringCount(4, atLowEnd: true).Success);

        var refused = state.ApplyWithoutQuestion(screen);

        Assert.False(refused.Success);
        Assert.Equal("1 note cannot keep its sound (bar 1, beat 1)." + StringTakenOff, refused.Message);
    }

    [Fact]
    public void ACapo_WithANoteAboveItsHighestFret_IsNotAskedAbout_ButAsksOnceTheNoteIsLower()
    {
        var command = new SetCapoCommand(0, 2, TuningKeep.Sound);

        AssertRefused(Header + ":4 0.6 24.1 r r |", command, "1 note cannot keep its sound (bar 1, beat 1). Keep the frets cannot help either: with the capo on fret 2 "
            + "the highest fret is 22, and 1 note lies above it (bar 1, beat 2). Put it on a thinner string or an octave lower first.");
        Assert.False(command.IsQuestion);

        var lower = TestSongs.FromAlphaTex(Header + ":4 0.6 12.1 r r |");
        var asked = new SetCapoCommand(0, 2, TuningKeep.Sound);
        Assert.False(asked.Apply(lower).Success);
        Assert.True(asked.IsQuestion);
        Assert.True(new SetCapoCommand(0, 2, TuningKeep.Frets).Apply(lower).Success);
    }

    [Fact]
    public void KeepFrets_WithACapo_NamesEveryNoteAboveTheHighestFret()
    {
        AssertRefused(Header + ":4 24.1 r r r | 23.1 r r r |", new SetCapoCommand(0, 2, TuningKeep.Frets),
            "With the capo on fret 2 the highest fret is 22, and 2 notes lie above it (bar 1, beat 1; bar 2, beat 1). Put them on a thinner string or an octave lower first.");
    }

    // ----- A held natural harmonic (SS-QB10-C06-B01) -----

    // A natural harmonic on fret 4 of the G string, held on the next beat and over the bar line.
    private const string HeldOnTheNextBeat = Header + ":4 4.3{nh} -.3 r r |";
    private const string HeldOverTheBarLine = Header + ":4 r r r 4.3{nh} | -.3 r r r |";

    private static List<Note> HeldAndHolder(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)];

    [Theory]
    [InlineData(HeldOnTheNextBeat, true, 1, 0)]
    [InlineData(HeldOnTheNextBeat, false, 1, 0)]
    [InlineData(HeldOverTheBarLine, true, 2, 0)]
    [InlineData(HeldOverTheBarLine, false, 2, 0)]
    [InlineData(HeldOnTheNextBeat, true, 0, 2)]
    [InlineData(HeldOnTheNextBeat, false, 0, 2)]
    public void KeepSound_AHeldNaturalHarmonic_KeepsItsPitchAndItsTie(string song, bool hasSign, int stepsDown, int capo)
    {
        int[] lowToHigh = [40 - stepsDown, 45 - stepsDown, 50 - stepsDown, 55 - stepsDown, 59 - stepsDown, 64 - stepsDown];
        // Loading gives the held part the sign of the first note. Without the sign it is as an edit can leave it until the bar is finished again.
        var score = TestSongs.FromAlphaTex(song);
        // Taken as loaded: undo finishes the bar again, which puts the sign back on a held part that had none.
        var before = EditTestHelper.SavedContent(score);
        if (!hasSign)
        {
            var held = HeldAndHolder(score)[1];
            (held.HarmonicType, held.HarmonicValue) = (HarmonicType.None, 0);
        }

        int pitch = (int)HeldAndHolder(score)[0].RealValue;
        var history = new EditHistory(score);

        var result = history.Do(new SetTuningCommand(0, lowToHigh, capo, TuningKeep.Sound));

        Assert.True(result.Success, result.Message);
        var notes = HeldAndHolder(score);
        Assert.Equal(pitch, (int)notes[0].RealValue);
        Assert.True(notes[1].IsTieDestination);
        Assert.Equal(((int)notes[0].String, (int)notes[0].Fret), ((int)notes[1].String, (int)notes[1].Fret));
        Assert.Equal((notes[0].HarmonicType, notes[0].HarmonicValue), (notes[1].HarmonicType, notes[1].HarmonicValue));
        Assert.True(history.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void KeepSound_AHeldPartWithAMarkOfItsOwn_KeepsIt()
    {
        var score = TestSongs.FromAlphaTex(HeldOnTheNextBeat);
        var held = HeldAndHolder(score)[1];
        (held.HarmonicType, held.HarmonicValue) = (HarmonicType.Pinch, 12);

        var result = new EditHistory(score).Do(new SetTuningCommand(0, [39, 44, 49, 54, 58, 63], 0, TuningKeep.Sound));

        Assert.True(result.Success, result.Message);
        held = HeldAndHolder(score)[1];
        Assert.Equal((HarmonicType.Pinch, 12.0), (held.HarmonicType, held.HarmonicValue));
    }

    [Fact]
    public void ChangeInstrument_ThatIsRefused_SaysOnceThatNothingWasChanged()
    {
        // Five notes at once do not fit on the four strings of a bass.
        var score = TestSongs.FromAlphaTex(Header + ":4 (0.1 0.2 0.3 0.4 0.5) r r r |");
        var before = EditTestHelper.SavedContent(score);

        var result = new ChangeInstrumentCommand(0, InstrumentSetups.Find("Bass")!, resetCapo: false).Apply(score);

        Assert.False(result.Success);
        Assert.Equal(2, result.Message.Split("othing was changed").Length);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }
}
