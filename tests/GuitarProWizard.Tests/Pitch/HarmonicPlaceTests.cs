using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Pitch;

/// <summary>Where a natural harmonic goes when its own string no longer has it as a natural one (SS-QB7-C03-C02).</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class HarmonicPlaceTests
{
    private static readonly int[] EbStandard = [39, 44, 49, 54, 58, 63];
    private static readonly int[] DropD = [38, 45, 50, 55, 59, 64];
    private const string OneArtificial = "1 natural harmonic became an artificial harmonic, because the new strings do not have it.";

    private static Score Song(string bars) => TestSongs.FromAlphaTex("\\title \"T\" . " + bars);

    private static PitchPlan To(int[] lowToHigh) =>
        new() { NewTunings = new Dictionary<(int, int), NewTuning> { [(0, 0)] = new NewTuning(lowToHigh, "New") } };

    private static List<Note> Notes(Score score) => TrackSongs.Notes(score.Tracks[0]).ToList();

    /// <summary>String (1 = lowest), fret and harmonic of each note.</summary>
    private static List<(int String, int Fret, HarmonicType Harmonic)> Places(Score score) =>
        [.. Notes(score).Select(note => ((int)note.String, (int)note.Fret, note.HarmonicType))];

    /// <summary>Retunes, proves every note sounds as before after saving, and gives the song and the warnings.</summary>
    private static (Score Song, List<string> Warnings) Retune(string bars, int[] lowToHigh)
    {
        var score = Song(bars);
        var plan = To(lowToHigh);
        var verifier = PitchVerifier.Before(score, plan);
        var pitches = Notes(score).Select(note => (int)note.RealValue).ToList();

        var warnings = Repitcher.Apply(score, plan);

        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal("", verifier.Check(reopened));
        Assert.Equal(pitches, Notes(reopened).Select(note => (int)note.RealValue));
        return (reopened, warnings);
    }

    [Fact]
    public void TheHarmonicOfFret4_BecomesTheNaturalOneOfFret5_OnTheNextString()
    {
        var (song, warnings) = Retune(":4 4.5{nh} r r r |", EbStandard);

        Assert.Equal([(3, 5, HarmonicType.Natural)], Places(song));
        Assert.Empty(warnings);
    }

    [Fact]
    public void WithEveryStringThatHasItTaken_ItBecomesArtificial_AndIsCounted_AndPlainNotesGoWhereTheyWould()
    {
        var (song, warnings) = Retune(":4 (4.5{nh} 2.4 2.3) r r r |", EbStandard);

        Assert.Equal([(2, 1, HarmonicType.Artificial), (3, 3, HarmonicType.None), (4, 3, HarmonicType.None)], Places(song).Order().ToList());
        Assert.Equal($"Track \"{ShownTrackNames.Of(song.Tracks[0])}\": {OneArtificial}", Assert.Single(warnings));
    }

    [Fact]
    public void TheNextStringThatHasIt_IsTaken_WhenTheNearestIsInUse()
    {
        var (song, warnings) = Retune(":4 (4.5{nh} 2.4) r r r |", EbStandard);

        Assert.Equal([(3, 3, HarmonicType.None), (4, 7, HarmonicType.Natural)], Places(song).Order().ToList());
        Assert.Empty(warnings);
    }

    [Fact]
    public void AStringThatWouldSpreadTheChordPastTheHand_IsNotTaken()
    {
        var (song, warnings) = Retune(":4 (4.5{nh} 0.4) r r r |", EbStandard);

        Assert.Equal([(2, 1, HarmonicType.Artificial), (3, 1, HarmonicType.None)], Places(song).Order().ToList());
        Assert.Single(warnings);
    }

    [Fact]
    public void AHeldHarmonic_KeepsOneStringOverItsTie()
    {
        var (song, warnings) = Retune(":2 4.5{nh} -.5 |", EbStandard);

        Assert.Equal([3, 3], Notes(song).Select(note => (int)note.String));
        Assert.True(Notes(song)[1].IsTieDestination);
        Assert.Empty(warnings);
    }

    [Fact]
    public void AHarmonicThatStaysNatural_GivesNoNotice()
    {
        var (song, warnings) = Retune(":4 12.5{nh} r r r |", DropD);

        Assert.Equal([(2, 12, HarmonicType.Natural)], Places(song));
        Assert.Empty(warnings);
    }

    [Fact]
    public void TheTuningWindow_ShowsTheSameSentence()
    {
        var screen = new EditorScreen(new EditorSong(Song(":4 (4.5{nh} 2.4 2.3) r r r |"), "", SongPlace.New, [], []));

        var result = screen.Apply(new SetTuningCommand(0, EbStandard, 0, TuningKeep.Sound));

        Assert.True(result.Success, result.Message);
        Assert.Equal($"Track \"{screen.Score.Tracks[0].Name}\": {OneArtificial}", result.Message);
    }
}
