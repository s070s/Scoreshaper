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
        AssertRefused(lowSong, command, "2 notes cannot keep their sound (bar 1 beat 1, bar 1 beat 2). Keep the frets instead?");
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
        AssertRefused(Song, new SetTuningCommand(0, [45, 50, 55, 59, 64], 0, TuningKeep.Frets), "2 notes are on a string the new tuning does not have (bar 1 beat 4, bar 2 beat 3).");
    }

    [Fact]
    public void KeepFrets_FretsBeyondTheCapoLimit_AreRefusedNamingTheBar()
    {
        const string highSong = Header + ":4 r r r r | 22.1 r r r |";
        AssertRefused(highSong, new SetCapoCommand(0, 3, TuningKeep.Frets), "Bar 2: fret 22 cannot be played; frets go from 0 to 21.");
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

        Assert.True(new SetNotationAtCapoCommand(true).Apply(score).Success);

        Assert.Equal(before - 2, score.Tracks[0].Staves[0].DisplayTranspositionPitch);
        Assert.Equal(before - 2, ScoreReader.Load(GuitarProWriter.ToBytes(score)).Tracks[0].Staves[0].DisplayTranspositionPitch);
        Assert.Equal(pitches, Pitches(score));
        AssertRefused(Song, new SetNotationAtCapoCommand(true), "No track has a capo.");
    }

    [Fact]
    public void NotationAtCapo_FollowsALaterCapoChangeAndUndoGoesBack()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\capo 2 :4 3.6 0.5 0.1 r |");
        double soundingShift = score.Tracks[0].Staves[0].DisplayTranspositionPitch;
        Assert.True(new SetNotationAtCapoCommand(true).Apply(score).Success);
        var moveCapo = new SetCapoCommand(0, 4, TuningKeep.Frets);

        Assert.True(moveCapo.Apply(score).Success);
        Assert.Equal(soundingShift - 4, score.Tracks[0].Staves[0].DisplayTranspositionPitch);

        moveCapo.Undo(score);
        Assert.Equal(soundingShift - 2, score.Tracks[0].Staves[0].DisplayTranspositionPitch);
    }
}
