using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing;

public class RandomPitchesTests
{
    private const string ChordSong = "\\title \"T\" . \\track \"A\" :4 0.6 {ch \"Am\"} 2.6 3.6 5.6 | 0.6 {ch \"G7\"} 2.6 3.6 5.6 | 0.6 {ch \"Bridge\"} 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |";

    private static readonly int[] AmClasses = [9, 0, 4];
    private static readonly int[] GClasses = [7, 11, 2];
    private static readonly ScaleChoice CMajor = new(ScaleTable.Find("Major")!, 0);

    [Fact]
    public void ChordNames_ParseToRootKindAndBass_AndOtherWordsAreNotChords()
    {
        Assert.Equal((9, "Minor 7", null), Facts("Am7"));
        Assert.Equal((6, "Half-diminished 7", null), Facts("F#m7b5"));
        Assert.Equal((0, "Major", 4), Facts("C/E"));
        Assert.Equal((10, "Major", null), Facts("Bb"));
        Assert.Equal((2, "Minor", null), Facts("Dmin"));
        Assert.Null(BarChords.Parse("Bridge"));
        Assert.Null(BarChords.Parse("N.C."));
    }

    [Fact]
    public void Candidates_StayInTheRange_AndInTheScaleOrTheChord()
    {
        Assert.Equal([48, 50, 52, 53, 55, 57, 59, 60], RandomPitches.Candidates(48, 60, PitchSource.Scale, CMajor, null, _ => true));
        Assert.Equal([57, 60, 64, 69, 72], RandomPitches.Candidates(57, 72, PitchSource.ChordTones, CMajor, BarChords.Parse("Am"), _ => true));
        Assert.Equal([48, 50, 52, 53, 55], RandomPitches.Candidates(48, 55, PitchSource.ChordTones, CMajor, null, _ => true));
        Assert.Equal(13, RandomPitches.Candidates(48, 60, PitchSource.AnyNote, CMajor, null, _ => true).Count);
        Assert.Equal([48, 50], RandomPitches.Candidates(48, 55, PitchSource.Scale, CMajor, null, pitch => pitch < 52));
        Assert.Empty(RandomPitches.Candidates(60, 48, PitchSource.Scale, CMajor, null, _ => true));
    }

    [Fact]
    public void Assign_PicksRandomPitchesFromTheBarsCandidates_SameSeedSameNotes_AndTheRhythmStays()
    {
        var rhythm = RandomRhythm.Build([3840, 3840], 960, 100, 1, 5);
        var chords = new[] { BarChords.Parse("Am"), BarChords.Parse("G") };
        IReadOnlyList<int> InBar(int bar) => RandomPitches.Candidates(55, 72, PitchSource.ChordTones, CMajor, chords[bar], _ => true);

        var steps = RandomPitches.Assign(rhythm, [3840, 3840], InBar, 5, out string problem)!;

        Assert.Equal("", problem);
        Assert.Equal(rhythm.Select(note => (note.Start, note.Length)), steps.Select(step => (step.Start, step.Length)));
        Assert.Equal([64, 72, 64, 72, 67, 59, 59, 67], steps.Select(step => step.Pitches[0]));
        Assert.Equal(steps.Select(step => step.Pitches[0]), RandomPitches.Assign(rhythm, [3840, 3840], InBar, 5, out _)!.Select(step => step.Pitches[0]));
        Assert.All(steps.Take(4), step => Assert.Contains(step.Pitches[0] % 12, AmClasses));
        Assert.All(steps.Skip(4), step => Assert.Contains(step.Pitches[0] % 12, GClasses));
    }

    [Fact]
    public void Assign_RefusesABarThatHasNotesButNoPitch()
    {
        var steps = RandomPitches.Assign([new RhythmNote(0, 960)], [3840], _ => [], 1, out string problem);

        Assert.Null(steps);
        Assert.Equal("No note between the lowest and the highest pitch fits bar 1: widen the range or change the notes allowed.", problem);
    }

    [Fact]
    public void Read_TakesTheChordOfEachBarFromTheSongsChordNames_OrFromATypedProgression_AndListsUnknownNames()
    {
        var score = TestSongs.FromAlphaTex(ChordSong);
        var staff = score.Tracks[0].Staves[0];
        var unknown = new List<string>();

        var fromSong = BarChords.Read(score, staff, 0, 4, "", unknown);

        Assert.Equal([9, 7, null, null], fromSong.Select(chord => chord?.Root));
        Assert.Equal(["Bridge (bar 3)"], unknown);

        unknown.Clear();
        var typed = BarChords.Read(score, staff, 1, 4, "C Fm - Xyz", unknown);

        Assert.Equal([0, 5, null, null], typed.Select(chord => chord?.Root));
        Assert.Equal(["Xyz (bar 5)"], unknown);

        Assert.Equal([0, 5, 0], BarChords.Read(score, staff, 0, 3, "C F", []).Select(chord => chord?.Root));
    }

    private static (int Root, string Kind, int? Bass)? Facts(string name) =>
        BarChords.Parse(name) is { } chord ? (chord.Root, chord.Quality.Name, chord.Bass) : null;

    [Fact]
    public void RomanNumerals_AreChordsInTheSongKey_SmallNumeralsMinor_AndUnknownOnesAreListed()
    {
        Assert.Equal([(0, "Major"), (7, "Major"), (9, "Minor"), (5, "Major")], "I V vi IV".Split(' ').Select(word => Facts(word, 0)!.Value));
        Assert.Equal((7, "Dominant 7"), Facts("V7", 0)!.Value);
        Assert.Equal((10, "Major"), Facts("bVII", 0)!.Value);
        Assert.Equal((11, "Diminished"), Facts("vii°", 0)!.Value);
        Assert.Equal((4, "Minor 7"), Facts("ii7", 2)!.Value);
        Assert.Equal((7, "Major 7"), Facts("IVmaj7", 2)!.Value);
        Assert.Null(Facts("VIII", 0));
        Assert.Null(BarChords.Parse("vi"));

        var score = TestSongs.FromAlphaTex(ChordSong);
        var unknown = new List<string>();
        var chords = BarChords.Read(score, score.Tracks[0].Staves[0], 0, 4, "I vi IIII ii", unknown, CMajor);

        Assert.Equal([0, 9, null, 2], chords.Select(chord => chord?.Root));
        Assert.Equal(["IIII (bar 3)"], unknown);
    }

    [Fact]
    public void CarryForward_GivesABarWithoutAChordTheChordBeforeIt()
    {
        var chords = BarChords.CarryForward([null, BarChords.Parse("Am"), null, BarChords.Parse("G"), null]);

        Assert.Equal([null, 9, 9, 7, 7], chords.Select(chord => chord?.Root));
    }

    private static (int Root, string Kind)? Facts(string name, int keyClass) =>
        BarChords.Parse(name, keyClass) is { } chord ? (chord.Root, chord.Quality.Name) : null;
}
