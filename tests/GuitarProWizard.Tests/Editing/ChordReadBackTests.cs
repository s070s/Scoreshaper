using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Every chord name and numeral that ScoreShaper writes is read back by its chord tools.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class ChordReadBackTests
{
    private const int KeyOfC = 0;
    private static readonly ScaleChoice CMajor = new(ScaleTable.Find("Major")!, KeyOfC);

    private static string Notes(ChordSpec spec) => $"{string.Join(" ", ChordTones.PitchClasses(spec).Order())} over {ChordVoicings.BassClass(spec)}";

    /// <summary>Every kind with every added note, every set of left-out tones and with and without a slash bass, as far as it can be built.</summary>
    private static IEnumerable<ChordSpec> AllChords() =>
        from quality in ChordQualities.All
        from added in ChordQualities.AdditionNames
        from omitted in Enumerable.Range(0, 8)
        from bass in new int?[] { null, 7 }
        let spec = new ChordSpec(2, quality)
        {
            Added = added,
            OmitRoot = (omitted & 1) != 0,
            OmitThird = (omitted & 2) != 0,
            OmitFifth = (omitted & 4) != 0,
            Bass = bass,
        }
        where spec.Problem().Length == 0
        select spec;

    [Fact]
    public void EveryWrittenName_AndNumeral_IsReadBackWithTheSameNotes()
    {
        var wrong = new List<string>();
        foreach (var spec in AllChords())
        {
            foreach (string written in new[] { ChordLabel.Name(spec, false), ChordLabel.Roman(spec, CMajor, false) })
            {
                var read = BarChords.Parse(written, KeyOfC);
                if (read is null || Notes(read) != Notes(spec))
                {
                    wrong.Add(written);
                }
            }
        }

        Assert.Empty(wrong);
    }

    [Theory]
    [InlineData("E5", 4)]
    [InlineData("G5", 7)]
    [InlineData("A5/E", 9)]
    public void APowerChord_IsTheRootAndTheFifth(string name, int root)
    {
        var spec = BarChords.Parse(name);

        Assert.NotNull(spec);
        Assert.Equal([root, (root + 7) % 12], ChordTones.PitchClasses(spec));
        Assert.Null(ChordToken.Parse(name));
    }

    [Theory]
    [InlineData("C7(no5)")]
    [InlineData("C7(no1,no5)")]
    [InlineData("Cadd9(no3)")]
    [InlineData("I/E")]
    public void AWordTheChordRowsCannotShow_HasNoToken(string word)
    {
        Assert.NotNull(BarChords.Parse(word, KeyOfC));
        Assert.Null(ChordToken.Parse(word));
    }

    [Fact]
    public void ASongWithTheNoChordMark_ListsNothingAsUnknown()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 {ch \"Am\"} 2.6 3.6 5.6 | 0.6 {ch \"N.C.\"} 2.6 3.6 5.6 |");
        var unknown = new List<string>();

        var chords = BarChords.Read(score, score.Tracks[0].Staves[0], 0, 2, "", unknown);

        Assert.Empty(unknown);
        Assert.Null(chords[1]);
        Assert.Null(BarChords.Parse("N.C."));
    }
}
