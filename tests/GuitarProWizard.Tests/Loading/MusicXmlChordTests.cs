using System.Text;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>The chord names of a MusicXML file keep their bass note and are written in words the chord tools read.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlChordTests
{
    private static string Root(string step, int alter = 0) => $"<root><root-step>{step}</root-step><root-alter>{alter}</root-alter></root>";

    private static string Bass(string step, int alter = 0) => $"<bass><bass-step>{step}</bass-step><bass-alter>{alter}</bass-alter></bass>";

    private static string Degree(int value, string type, int alter = 0, string extra = "") =>
        $"<degree{extra}><degree-value>{value}</degree-value><degree-alter>{alter}</degree-alter><degree-type>{type}</degree-type></degree>";

    private static string Chord(string value, string degrees = "", string bass = "", string attributes = "", string? root = null) =>
        $"<harmony>{root ?? Root("C")}<kind{attributes}>{value}</kind>{bass}{degrees}</harmony>";

    /// <summary>One bar for each harmony element, each with a whole note.</summary>
    private static byte[] Song(IReadOnlyList<string> harmonies)
    {
        var bars = harmonies.Select((harmony, index) =>
            $"<measure number=\"{index + 1}\">{(index == 0 ? "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>" : "")}" +
            $"{harmony}<note><pitch><step>C</step><octave>4</octave></pitch><duration>4</duration><type>whole</type></note></measure>");
        return Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\"><part-list><score-part id=\"P1\"><part-name>Guitar</part-name></score-part></part-list>" +
            $"<part id=\"P1\">{string.Concat(bars)}</part></score-partwise>");
    }

    private static List<string> Names(IReadOnlyList<string> harmonies)
    {
        var score = ScoreReader.Load(Song(harmonies));
        return score.Tracks[0].Staves[0].Bars.Select(bar => bar.Voices[0].Beats[0].Chord?.Name ?? "").ToList();
    }

    [Fact]
    public void SlashChords_KeepTheirBass()
    {
        var names = Names(
        [
            Chord("major", bass: Bass("G")),
            Chord("major", bass: Bass("F", 1), root: Root("D")),
            Chord("major", bass: Bass("D"), root: Root("B", -1)),
            Chord("minor-seventh", bass: Bass("G"), root: Root("A")),
            Chord("dominant", Degree(9, "add", -1), Bass("E")),
            Chord("dominant", Degree(9, "add", -1, " print-object=\"no\""), attributes: " text=\"7b9\""),
        ]);

        Assert.Equal(["C/G", "D/F#", "Bb/D", "Am7/G", "C7(b9)/E", "C7b9"], names);
    }

    [Fact]
    public void Degrees_AreWrittenInTheAppsWords()
    {
        var harmonies = new[]
        {
            Chord("major", Degree(9, "add")),
            Chord("suspended-fourth", Degree(7, "add")),
            Chord("major", Degree(3, "subtract")),
            Chord("major", Degree(5, "subtract")),
            Chord("minor-seventh", Degree(5, "alter", -1)),
            Chord("major", Degree(9, "add"), attributes: " text=\"add9\""),
            Chord("none", root: "<root><root-step text=\"\">C</root-step></root>"),
        };

        var names = Names(harmonies);

        Assert.Equal(["Cadd9", "C7sus4", "C(no3)", "C(no5)", "Cm7b5", "Cadd9", "N.C."], names);
        Assert.All(names.Take(6), name =>
        {
            Assert.NotNull(BarChords.Parse(name));
            Assert.StartsWith("D", ChordNames.Transpose(name, 2, false), StringComparison.Ordinal);
        });
    }

    [Fact]
    public void EveryKindThatNamesAChord_GivesANameThatMoves()
    {
        string[] kinds =
        [
            "major", "minor", "augmented", "diminished", "dominant", "major-seventh", "minor-seventh", "diminished-seventh", "augmented-seventh",
            "half-diminished", "major-minor", "major-sixth", "minor-sixth", "dominant-ninth", "major-ninth", "minor-ninth", "dominant-11th",
            "major-11th", "minor-11th", "dominant-13th", "major-13th", "minor-13th", "suspended-second", "suspended-fourth", "power",
        ];

        var names = Names(kinds.Select(kind => Chord(kind)).ToList());

        Assert.All(names, name => Assert.StartsWith("D", ChordNames.Transpose(name, 2, false), StringComparison.Ordinal));
        Assert.Equal(["Cdim", "Cm7b5", "Cmaj7"], [names[3], names[9], names[5]]);
        Assert.All(new[] { names[3], names[9], names[5] }, name => Assert.NotNull(BarChords.Parse(name)));
    }

    [Fact]
    public void SymbolsAndSigns_BecomeWords()
    {
        var names = Names(
        [
            Chord("diminished-seventh", attributes: " use-symbols=\"yes\" text=\"7\""),
            Chord("none"),
            Chord("major", attributes: " text=\"\u25CB\""),
        ]);

        Assert.Equal(["Cdim7", "N.C.", "Cdim"], names);
    }

    [Fact]
    public void AFileWithoutAChord_IsGivenToAlphaTabUnchanged()
    {
        byte[] bytes = Song([""]);

        Assert.Same(bytes, MusicXmlHarmonyFixer.Fix(bytes));
    }
}
