using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A drop voicing has an inner tone lowest, so no slash from the inversion stands in its name (SS-QB9-C03-C05).</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class DropChordNameTests
{
    private const int LowE = 4;
    private const int LowG = 7;

    /// <summary>Builds C on a bar's only beat and gives the name written there and the pitch class of the lowest note.</summary>
    private static (string Name, int Lowest) Build(string quality, string inversion, string voicing, string label = "Chord name")
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . r.1 |"), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var values = ToolValues.Defaults(ChordBuilderTool.Fields)
            .With("root", "C").With("quality", quality).With("inversion", inversion).With("voicing", voicing).With("label", label);

        var result = ChordBuilderTool.Run(screen, values);

        Assert.True(result.Success, result.Message);
        var beat = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        return (beat.Chord!.Name, beat.Notes.Min(note => (int)note.RealValue) % 12);
    }

    [Theory]
    [InlineData("0", "Drop 2", "C", LowE)]
    [InlineData("1", "Drop 2", "C", LowG)]
    // A triad cannot be a Drop 3: it is written as a guitar shape, with its E at the bottom.
    [InlineData("1", "Drop 3", "C/E", LowE)]
    [InlineData("1", "Close", "C/E", LowE)]
    [InlineData("1", "Open", "C/E", LowE)]
    public void TheNameFollowsTheVoicingThatIsWritten(string inversion, string voicing, string name, int lowest)
    {
        Assert.Equal((name, lowest), Build("Major", inversion, voicing));
    }

    [Fact]
    public void AMajorSeventhAsDrop3_HasNoSlash()
    {
        Assert.Equal(("Cmaj7", LowG), Build("Major 7", "1", "Drop 3"));
    }

    [Fact]
    public void ARomanNumeral_HasNoSlashEither()
    {
        Assert.Equal(("I", LowG), Build("Major", "1", "Drop 2", "Roman numeral"));
    }

    [Fact]
    public void ABassThePersonChose_KeepsItsSlash()
    {
        var spec = new ChordSpec(0, ChordQualities.All[0]) { Voicing = ChordVoicing.Drop2, Bass = 7 };

        Assert.Equal("C/G", ChordLabel.Name(spec, useFlats: false));
    }

    [Theory]
    [InlineData("C^1", "Drop 2", "C")]
    [InlineData("C^1", "Drop 3", "C/E")]
    public void TheChordProgression_NamesEachChordByItsWrittenVoicing(string chord, string voicing, string name)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . r.1 |"), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var values = ToolValues.Defaults(ProgressionTool.Fields).With("chords", chord).With("voicing", voicing);
        string preview = ProgressionTool.Preview(screen, values);

        Assert.True(ProgressionTool.Run(screen, values).Success);

        var written = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.First(beat => beat.ChordId is not null);
        Assert.Equal(name, written.Chord!.Name);
        Assert.Contains($"from {name},", preview, StringComparison.Ordinal);
    }

    [Fact]
    public void TheInversionSaysWhatADropVoicingDoes()
    {
        var field = ChordBuilderTool.Fields.First(field => field.Key == "inversion");

        Assert.Equal("0 = root position. Drop 2 and Drop 3 then move an inner tone to the bottom.", field.Explanation);
    }
}
