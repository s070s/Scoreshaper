using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Power chords such as E5 in the tools that follow the chord names.</summary>
[Collection(PatternStoreCollection.Name)]
public class PowerChordToolTests
{
    private const string Song = "\\title \"T\" . \\track \"A\" :4 2.4 {ch \"E5\"} 3.4 5.4 7.4 | 2.4 {ch \"G5\"} 3.4 5.4 7.4 | 2.4 {ch \"A5\"} 3.4 5.4 7.4 |";
    private static readonly int[] RootAndFifthOfE = [4, 11];

    // E2 A2 D3 G3 B3 E4: a chord box lists the strings from the lowest one.
    private static readonly int[] OpenStrings = [40, 45, 50, 55, 59, 64];

    private static EditorScreen Open(int lastBar)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Song), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, lastBar);
        return screen;
    }

    private static List<int> Pitches(EditorScreen screen, int bar) =>
        [.. screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue)];

    [Fact]
    public void ThePowerKind_StandsInChordQualitiesOutsideTheList_AndTheStampUsesIt()
    {
        Assert.Equal([0, 7], ChordQualities.Power.Offsets);
        Assert.DoesNotContain(ChordQualities.Power, ChordQualities.All);
        Assert.Same(ChordQualities.Power, RollChordStamp.Power);
        Assert.Same(ChordQualities.Power, BarChords.Parse("A5/E")!.Quality);
        Assert.Null(ChordToken.Parse("E5"));
    }

    [Fact]
    public void Ostinato_OverPowerChords_FollowsTheRoots_WithoutAMessage_AndNamesThem()
    {
        var screen = Open(2);
        var values = ToolValues.Defaults(OstinatoTool.Fields).With("root", "C");

        Assert.Contains("on the chords E5 G5 A5 and", OstinatoTool.Preview(screen, values));
        var result = OstinatoTool.Run(screen, values);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        Assert.Equal([55, 57, 59, 60], Pitches(screen, 0));
        Assert.Equal([47, 48, 50, 52], Pitches(screen, 1));
        Assert.Equal([48, 50, 52, 53], Pitches(screen, 2));
    }

    [Fact]
    public void RandomPattern_WithChordNotesOverE5_UsesOnlyEAndB()
    {
        var screen = Open(0);
        var values = ToolValues.Defaults(RandomPatternTool.Fields)
            .With("grid", "1/4").With("density", "100").With("longest", "1").With("source", "Chord tones only").With("seed", "5");

        var result = RandomPatternTool.Run(screen, values);

        Assert.True(result.Success, result.Message);
        var classes = Pitches(screen, 0).Select(pitch => pitch % 12).ToList();
        Assert.NotEmpty(classes);
        Assert.All(classes, pitchClass => Assert.Contains(pitchClass, RootAndFifthOfE));
    }

    [Fact]
    public void FromName_FillsABoxForE5()
    {
        var staff = TestSongs.FromAlphaTex(Song).Tracks[0].Staves[0];

        var box = ChordBox.FromName(staff, "E5");

        var classes = box.Frets.Select((fret, index) => (Fret: fret, Index: index)).Where(entry => entry.Fret >= 0)
            .Select(entry => (OpenStrings[entry.Index] + entry.Fret) % 12).ToList();
        Assert.True(classes.Count > 1);
        Assert.All(classes, pitchClass => Assert.Contains(pitchClass, RootAndFifthOfE));
    }
}
