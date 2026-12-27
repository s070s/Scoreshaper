using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Pitch;

/// <summary>How moved chord names are spelled by the bars that use them (SS-QB18-C03-C01) and which ones are named as unreadable (SS-QB8-C03-C01).</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class ChordNameMoveTests
{
    private const int AFlat = -4;
    private const int EMajor = 4;
    private static readonly MusicalKey AFlatKey = new(8, AFlat);
    private const string NotMoved = "These chord names were not moved, because ScoreShaper cannot read them: Hm, Dm7/(G).";

    /// <summary>Sixteen bars of one note: eight in A flat, then eight in E, with a chord name on the given bars.</summary>
    private static Score TwoKeys(params (int Bar, string Name)[] names)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . " + string.Join(" ", Enumerable.Repeat(":1 3.3 |", 16)));
        var bars = score.Tracks[0].Staves[0].Bars;
        for (int bar = 0; bar < bars.Count; bar++)
        {
            bars[bar].KeySignature = (KeySignature)(bar < 8 ? AFlat : EMajor);
        }

        foreach (var (bar, name) in names)
        {
            var beat = bars[bar].Voices[0].Beats[0];
            beat.ChordId = ChordNaming.IdFor(beat, name, []);
        }

        return score;
    }

    private static string NameIn(Score score, int bar) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[0].Chord!.Name;

    private static PitchPlan Move(int semitones, MusicalKey to) => new() { Semitones = semitones, FromKey = AFlatKey, ToKey = to };

    [Fact]
    public void EachNameIsSpelledByTheNewSignatureOfTheBarsThatUseIt()
    {
        var toC = TwoKeys((0, "Ab"), (8, "B"));
        var toDFlat = TwoKeys((0, "Ab"), (8, "C#m"));

        Repitcher.Apply(toC, Move(4, new MusicalKey(0, 0)));
        Repitcher.Apply(toDFlat, Move(5, new MusicalKey(1, -5)));

        Assert.Equal(("C", "Eb"), (NameIn(toC, 0), NameIn(toC, 8)));
        // The main key has flats, the second part has sharps.
        Assert.Equal(("Db", "F#m"), (NameIn(toDFlat, 0), NameIn(toDFlat, 8)));
    }

    [Theory]
    [InlineData(1, 3, "F#")]
    [InlineData(3, 1, "Gb")]
    public void AChordOfBothParts_TakesTheKindWithMoreBeats(int flatBeats, int sharpBeats, string expected)
    {
        var names = Enumerable.Range(0, flatBeats).Concat(Enumerable.Range(8, sharpBeats)).Select(bar => (bar, "C#")).ToArray();
        var score = TwoKeys(names);

        Repitcher.Apply(score, Move(5, new MusicalKey(1, -5)));

        Assert.Equal(expected, NameIn(score, 0));
    }

    [Fact]
    public void ASongInOneKey_GetsTheSameNamesAsBefore()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\ks Ab :1 3.3 | 3.3 |");
        var beat = score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0];
        beat.ChordId = ChordNaming.IdFor(beat, "Ab", []);

        Repitcher.Apply(score, Move(5, new MusicalKey(1, -5)));

        Assert.Equal("Db", NameIn(score, 1));
    }

    [Theory]
    [InlineData("Hm", true)]
    [InlineData("Dm7/(G)", true)]
    [InlineData("Em (Aeolian)", true)]
    [InlineData("Harp tone", false)]
    [InlineData("Hold", false)]
    [InlineData("Bridge", false)]
    [InlineData("Big words", false)]
    [InlineData("feed on the pain", false)]
    [InlineData("N.C.", false)]
    [InlineData("Am7", false)]
    [InlineData("C/G", false)]
    [InlineData("I/E", false)]
    public void OnlyANameThatLooksLikeAChordAndCannotBeMoved_IsUnread(string name, bool isUnread)
    {
        Assert.Equal(isUnread, ChordNames.CannotMove(name));
    }

    [Theory]
    [InlineData("I/E", 2, false, "I/F#")]
    [InlineData("vi7/G", 5, true, "vi7/C")]
    [InlineData("bVII", 2, false, "bVII")]
    [InlineData("V/V", 2, false, "V/V")]
    [InlineData("Verse/E", 2, false, "Verse/E")]
    public void ANumeralMovesOnlyItsBassNote(string name, int semitones, bool useFlats, string expected)
    {
        Assert.Equal(expected, ChordNames.Transpose(name, semitones, useFlats));
        Assert.False(ChordNames.CannotMove(name));
    }

    private static Score FourNames(string second, string third)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 3.3 3.3 3.3 3.3 |");
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        string[] names = ["Em", second, third, "Em"];
        for (int index = 0; index < names.Length; index++)
        {
            beats[index].ChordId = ChordNaming.IdFor(beats[index], names[index], []);
        }

        return score;
    }

    private static List<string> Names(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Select(beat => beat.Chord!.Name)];

    [Fact]
    public void ARunNamesTheUnreadChordsOnce_AndASongWhoseNamesAllMoveGivesNoWarning()
    {
        var unread = FourNames("Hm", "Dm7/(G)");
        var read = FourNames("Am", "D");

        var warnings = Repitcher.Apply(unread, new PitchPlan { Semitones = 2 });

        Assert.Equal(NotMoved, Assert.Single(warnings));
        Assert.Equal(["F#m", "Hm", "Dm7/(G)", "F#m"], Names(unread));
        Assert.Empty(Repitcher.Apply(read, new PitchPlan { Semitones = 2 }));
    }

    [Fact]
    public void TransposeInTheEditor_NamesThem()
    {
        var screen = new EditorScreen(new EditorSong(FourNames("Hm", "Dm7/(G)"), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        var result = TransposeTool.Run(screen, ToolValues.Defaults(TransposeTool.Fields).With("semitones", "2"));

        Assert.True(result.Success, result.Message);
        Assert.Contains(NotMoved, result.Message, StringComparison.Ordinal);
        Assert.Equal(["F#m", "Hm", "Dm7/(G)", "F#m"], Names(screen.Score));
    }
}
