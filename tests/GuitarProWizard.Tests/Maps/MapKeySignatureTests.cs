using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Maps;

/// <summary>The key signature that fits a scale, and how the scales of the map set it in the bars.</summary>
[Collection(AlphaTabCollection.Name)]
public class MapKeySignatureTests
{
    private const string FourBars = "3.3.1 | 3.3.1 | 3.3.1 | 3.3.1";

    private static ScaleChoice Scale(string text) => MapScaleText.Parse(text)!.Value.Choice;

    private static int[] Signatures(Score score) => [.. score.MasterBars.Select(bar => (int)bar.KeySignature)];

    private static EditHistory Do(Score score, params IEditCommand[] commands)
    {
        var history = new EditHistory(score);
        foreach (var command in commands)
        {
            var result = history.Do(command);
            Assert.True(result.Success, result.Message);
        }

        return history;
    }

    // C, Db, D, Eb, E, F, F#, G, Ab, A, Bb, B
    [Theory]
    [InlineData("Major", 0, -5, 2, -3, 4, -1, 6, 1, -4, 3, -2, 5)]
    [InlineData("Dorian", -2, 5, 0, -5, 2, -3, 4, -1, 6, 1, -4, 3)]
    [InlineData("Phrygian", -4, 3, -2, 5, 0, -5, 2, -3, 4, -1, 6, 1)]
    [InlineData("Lydian", 1, -4, 3, -2, 5, 0, -5, 2, -3, 4, -1, 6)]
    [InlineData("Mixolydian", -1, 6, 1, -4, 3, -2, 5, 0, -5, 2, -3, 4)]
    [InlineData("Natural Minor", -3, 4, -1, 6, 1, -4, 3, -2, 5, 0, -5, 2)]
    [InlineData("Locrian", -5, 2, -3, 4, -1, 6, 1, -4, 3, -2, 5, 0)]
    public void AMode_HasTheSignatureOfItsMajorScale(string mode, params int[] expected)
    {
        var scale = ScaleTable.Find(mode)!;

        Assert.Equal(expected, Enumerable.Range(0, 12).Select(root => MapKeySignature.For(new ScaleChoice(scale, root))));
    }

    [Theory]
    [InlineData("A Harmonic Minor", 0, true)]
    [InlineData("E Harmonic Minor", 1, true)]
    [InlineData("A Minor Pentatonic", 0, true)]
    [InlineData("E Minor Pentatonic", 1, true)]
    [InlineData("C Minor Pentatonic", -3, true)]
    [InlineData("G Major Pentatonic", 1, false)]
    [InlineData("A Blues", 0, true)]
    [InlineData("E Blues", 1, true)]
    [InlineData("E Phrygian Dominant", 0, false)]
    [InlineData("C Chromatic", 0, false)]
    public void AnyOtherScale_HasTheNearestSignature(string scale, int signature, bool isMinor)
    {
        Assert.Equal(signature, MapKeySignature.For(Scale(scale)));
        Assert.Equal(isMinor, MapKeySignature.IsMinor(Scale(scale)));
    }

    [Theory]
    [InlineData("E Lydian", false)]
    [InlineData("F Lydian", false)]
    [InlineData("Gb Lydian", true)]
    [InlineData("D Dorian", false)]
    [InlineData("C Dorian", true)]
    [InlineData("A Harmonic Minor", false)]
    public void BlackKeys_AreNamedAsTheScaleSpellsThem(string scale, bool useFlats) => Assert.Equal(useFlats, MapKeySignature.UseFlats(Scale(scale)));

    [Fact]
    public void Notes_AreNamedByTheScaleAtTheirPlace_AndWithoutOneByTheKeySignature()
    {
        var score = TestSongs.FromAlphaTex("""\ks Bb 3.3.1 | 3.3.1 | 3.3.1""");
        Do(score, new SetMapScaleCommand(new MapPlace(1, 0), Scale("E Lydian")), new SetMapScaleCommand(new MapPlace(1, 1920), Scale("Gb Lydian")), new SetMapScaleCommand(new MapPlace(2, 0), Scale("F Lydian")));
        const int BlackKey = 70;
        const int BNatural = 71;

        var map = SongMap.Read(score);

        Assert.Equal(["Bb", "A#", "Bb"], new[] { default, new MapPlace(1, 1919), new MapPlace(1, 1920) }.Select(place => map.NoteNameAt(place, BlackKey)));
        Assert.Equal("B", map.NoteNameAt(new MapPlace(2, 0), BNatural));
        Assert.Equal("Bb", KeySpelling.NameOf(BlackKey, score.Tracks[0].Staves[0].Bars[1]));
    }

    [Fact]
    public void AScaleInsideABar_SetsTheSignatureAtTheStartOfThatBar_UpToTheNextScale()
    {
        var score = TestSongs.FromAlphaTex(FourBars);

        var history = Do(score, new SetMapScaleCommand(new MapPlace(3, 0), Scale("C Major")), new SetMapScaleCommand(new MapPlace(1, 1920), Scale("E Lydian")));

        Assert.Equal([0, 5, 5, 0], Signatures(score));
        Assert.Equal([0, 5, 5, 0], score.Tracks[0].Staves[0].Bars.Select(bar => (int)bar.KeySignature));
        history.Undo();
        Assert.Equal([0, 0, 0, 0], Signatures(score));
    }

    [Fact]
    public void OfTwoScalesInOneBar_TheLastOneCounts()
    {
        var score = TestSongs.FromAlphaTex(FourBars);

        Do(score, new SetMapScaleCommand(new MapPlace(1, 1920), Scale("E Lydian")), new SetMapScaleCommand(new MapPlace(1, 0), Scale("F Major")));
        Assert.Equal([0, 5, 5, 5], Signatures(score));

        Do(score, new RemoveMapScaleCommand(new MapPlace(1, 1920)));
        Assert.Equal([0, -1, -1, -1], Signatures(score));
    }

    [Fact]
    public void ADeletedOrMovedScale_BringsBackTheSignatureOfTheScaleBefore()
    {
        var score = TestSongs.FromAlphaTex(FourBars);
        Do(score, new SetMapScaleCommand(default, Scale("G Major")), new SetMapScaleCommand(new MapPlace(1, 0), Scale("E Natural Minor")));
        Assert.Equal([1, 1, 1, 1], Signatures(score));
        Assert.Equal([KeySignatureType.Major, KeySignatureType.Minor], score.MasterBars.Take(2).Select(bar => bar.KeySignatureType));

        Do(score, new SetMapScaleCommand(new MapPlace(1, 0), Scale("E Lydian")), new MoveMapScaleCommand(new MapPlace(1, 0), new MapPlace(2, 960)));
        Assert.Equal([1, 1, 5, 5], Signatures(score));

        Do(score, new RemoveMapScaleCommand(new MapPlace(2, 960)));
        Assert.Equal([1, 1, 1, 1], Signatures(score));
    }

    [Fact]
    public void ASongWithoutAScaleBefore_KeepsItsFirstSignature_AndLaterOnesStay()
    {
        var score = TestSongs.FromAlphaTex("""\ks D 3.3.1 | 3.3.1 | \ks F 3.3.1 | 3.3.1""");

        Do(score, new SetMapScaleCommand(new MapPlace(1, 0), Scale("E Lydian")));
        Assert.Equal([2, 5, -1, -1], Signatures(score));

        Do(score, new RemoveMapScaleCommand(new MapPlace(1, 0)));
        Assert.Equal([2, 2, -1, -1], Signatures(score));
    }
}
