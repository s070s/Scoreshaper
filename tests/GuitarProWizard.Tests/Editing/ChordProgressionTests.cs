using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing;

public class ChordProgressionTests
{
    private const int CRoot = 0;
    private const int ARoot = 9;

    private static ScaleChoice Key(string scale, int root) => new(ScaleTable.Find(scale)!, root);

    private static List<string> Names(string typed, ScaleChoice key) =>
        [.. ChordProgression.Parse(typed, key, out _)!.Select(chord => ChordLabel.Name(chord, false))];

    [Fact]
    public void RomanNumerals_InCMajor_GiveCAmFG_AndTheSameWithSpacesOrCommas()
    {
        Assert.Equal(["C", "Am", "F", "G"], Names("I-vi-IV-V", Key("Major", CRoot)));
        Assert.Equal(["C", "Am", "F", "G"], Names("I vi IV V", Key("Major", CRoot)));
        Assert.Equal(["C", "Am", "F", "G7"], Names("I, vi, IV, V7", Key("Major", CRoot)));
    }

    [Fact]
    public void RomanNumerals_InAMinor_FollowTheDegreesOfTheScale_AndCapitalsMakeMajorChords()
    {
        // A natural minor: A B C D E F G. The degree comes from the scale, the capital or small letter says major or minor.
        Assert.Equal(["Am", "F", "C", "G"], Names("i-VI-III-VII", Key("Natural Minor", ARoot)));
        Assert.Equal(["A", "Fm", "D", "E"], Names("I-vi-IV-V", Key("Natural Minor", ARoot)));
        Assert.Equal(["Am", "Dm", "E", "G"], Names("i iv V bVII", Key("Harmonic Minor", ARoot)));
    }

    [Fact]
    public void ChordNamesMixWithNumerals_AndBadWordsAreListed()
    {
        Assert.Equal(["C", "Em7", "F", "G"], Names("I Em7 IV V", Key("Major", CRoot)));

        Assert.Null(ChordProgression.Parse("I-vi-X-V-foo", Key("Major", CRoot), out string problem));
        Assert.Equal("Not a chord in Major: X, foo. Type Roman numerals such as I, vi, IV or V7, or chord names such as Am7.", problem);
    }

    [Fact]
    public void AScaleWithoutSevenNotes_AndAnEmptyText_AreRefused()
    {
        Assert.Null(ChordProgression.Parse("I V", Key("Major Pentatonic", CRoot), out string scaleProblem));
        Assert.Equal("I is a Roman numeral and needs a scale of seven notes: Major Pentatonic has 5. Choose chord names instead.", scaleProblem);
        Assert.Null(ChordProgression.Parse("  ", Key("Major", CRoot), out string emptyProblem));
        Assert.Equal("Add a chord with + Chord.", emptyProblem);
    }

    [Fact]
    public void ChordNames_AreAcceptedInAScaleWithoutSevenNotes_AndANumeralIsNamed()
    {
        var pentatonic = Key("Minor Pentatonic", ARoot);
        Assert.Equal(["Am", "C", "G"], Names("Am C G", pentatonic));

        Assert.Null(ChordProgression.Parse("Am IV", pentatonic, out string problem));

        Assert.Equal("IV is a Roman numeral and needs a scale of seven notes: Minor Pentatonic has 5. Choose chord names instead.", problem);
    }

    [Fact]
    public void EveryChordThatFitsAScale_IsAcceptedInThatScale()
    {
        foreach (var key in ScaleTable.All.SelectMany(scale => Enumerable.Range(0, 12).Select(root => new ScaleChoice(scale, root))))
        {
            string typed = string.Join(" ", ChordFit.For(key).Select(chord => chord.Text));
            if (typed.Length > 0)
            {
                Assert.True(ChordProgression.Parse(typed, key, out string problem) is not null, $"{key.Scale.Name} {key.Root}: {problem}");
            }
        }
    }

    private const string EmptyC = "\\title \"T\" . r.1 | r.1 | r.1 | r.1 |";

    private static (string Preview, IEnumerable<string> Names) Write(string song, params (string Key, string Value)[] changes)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 3);
        var values = changes.Aggregate(ToolValues.Defaults(ProgressionTool.Fields), (current, change) => current.With(change.Key, change.Value));
        string preview = ProgressionTool.Preview(screen, values);
        Assert.True(ProgressionTool.Run(screen, values).Success);
        var staff = screen.Score.Tracks[0].Staves[0];
        return (preview, staff.Bars.SelectMany(bar => bar.Voices[0].Beats).Where(beat => beat.ChordId is not null).Select(beat => staff.Chords!.Get(beat.ChordId!)!.Name).ToList());
    }

    [Fact]
    public void AnEmptySongInEFlat_TakesItsWrittenKeyAsTheSongKey()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(EmptyC), "", SongPlace.New, [], []));
        foreach (var bar in screen.Score.Tracks[0].Staves[0].Bars)
        {
            bar.KeySignature = KeySignature.Eb;
        }

        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 3);

        Assert.Contains("from Eb Cm Ab Bb,", ProgressionTool.Preview(screen, ToolValues.Defaults(ProgressionTool.Fields)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Bb Eb F", "Song key", "Bb Eb F Bb")]
    [InlineData("I-vi-IV-V", "A#/Bb", "Bb Gm Eb F")]
    [InlineData("F# B C#", "Song key", "F# B C# F#")]
    public void TheNamesAboveTheNotes_UseTheSignsOfWhatWasChosen(string chords, string root, string names)
    {
        var written = Write(EmptyC, ("chords", chords), ("root", root));

        Assert.Equal(names.Split(' '), written.Names);
        Assert.Contains($"from {names},", written.Preview, StringComparison.Ordinal);
    }

    [Fact]
    public void ASongInEFlat_WithSongKey_IsSpelledAsBefore()
    {
        var written = Write("\\title \"T\" . \\ks Eb :4 6.5 8.5 10.5 11.5 | 13.5 15.5 17.5 18.5 | r.1 | r.1 |");

        Assert.Equal(["Eb", "Cm", "Ab", "Bb"], written.Names);
    }

    [Fact]
    public void RomanLabels_CountFromTheChosenScale()
    {
        var written = Write(EmptyC, ("chords", "i VI III V"), ("scale", "Harmonic Minor"), ("root", "A"), ("label", "Roman numeral"));

        Assert.Equal(["i", "VI", "III", "V"], written.Names);
    }
}
