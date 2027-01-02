using GuitarProWizard.Core.Analyzer;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Tests.Editing.Stage2;
using GuitarProWizard.Tests.Tracks;
using Xunit.Abstractions;

namespace GuitarProWizard.Tests.Analyzer;

/// <summary>Where the phrases of a melody begin, and why.</summary>
[Collection(AlphaTabCollection.Name)]
public class PhraseTests(ITestOutputHelper output)
{
    private static List<Phrase> Find(string tex, int track = 0)
    {
        var score = TestSongs.FromAlphaTex(tex);
        return PhraseFinder.Find(NoteTable.Read(score), track, SongMap.Read(score));
    }

    private static PhraseGap Gap(string tex, int index)
    {
        var score = TestSongs.FromAlphaTex(tex);
        return PhraseSigns.Read(NoteTable.Read(score), 0, SongMap.Read(score))[index];
    }

    [Theory]
    [InlineData(":4 1.3 2.3 r 3.3", 2, PhraseSign.Rest)]
    [InlineData(":4 1.3 2.3.2 3.3.4 | 4.3 5.3 4.3 5.3", 2, PhraseSign.LongNote)]
    [InlineData(":4 1.3 2.3 9.3 8.3", 2, PhraseSign.Leap)]
    [InlineData(":4 1.3{h} 2.3 3.3 4.3", 2, PhraseSign.SlurEnd)]
    [InlineData(":4 1.3 2.3 3.3 4.3 | 5.3 6.3 7.3 8.3", 4, PhraseSign.BarLine)]
    [InlineData(":4 1.3 3.3 4.3 1.3 | 2.3 6.3 1.3 3.3 | 4.3 1.3 2.3 6.3", 6, PhraseSign.RepeatedRun)]
    public void EachSign_GivesAStrength(string tex, int index, PhraseSign sign)
    {
        var gap = Gap(tex, index);
        Assert.Equal([sign], gap.Signs);
        Assert.InRange(gap.Strength, 0.05, 0.5);
        Assert.False(gap.IsFixed);
    }

    [Fact]
    public void WithoutASign_AGapHasNoStrength()
    {
        Assert.Equal(0, Gap(":4 1.3 2.3 3.3 4.3", 2).Strength);
        Assert.Equal([PhraseSign.TrackStart, PhraseSign.BarLine], Gap("3.3.1", 0).Signs);
        Assert.Equal([PhraseSign.LongRest, PhraseSign.BarLine], Gap("3.3.1 | r.1 | 3.3.1", 1).Signs.Where(sign => sign != PhraseSign.Rest));
    }

    [Theory]
    // Two bars each, held at the end.
    [InlineData(2, 4, ":8 1.3 3.3 4.3 6.3 4.3 3.3 1.3 3.3 | 4.3 4.3 3.3 1.3 3.3.2 | :8 4.3 6.3 8.3 9.3 8.3 6.3 4.3 6.3 | 8.3 8.3 6.3 4.3 1.3.2")]
    // Two bars each, with a rest at the end and a pickup of a quarter.
    [InlineData(2, 4, "\\ac \\ts 4 4 :8 1.3 3.3 | 4.3 6.3 4.3 3.3 1.3 3.3 4.3 6.3 | 8.3 6.3 4.3 3.3.4 :8 r 1.3 3.3 | 4.3 8.3 4.3 3.3 1.3 3.3 4.3 9.3 | 6.3 6.3 4.3 1.3.4 :8 r 1.3 3.3")]
    // Four bars each.
    [InlineData(4, 4, ":4 1.3 3.3 4.3 6.3 | 4.3 3.3 1.3 3.3 | 4.3 6.3 8.3 6.3 | 4.3 3.3.2{d} | :4 8.3 6.3 8.3 9.3 | 8.3 6.3 4.3 6.3 | 4.3 3.3 1.3 3.3 | 4.3 1.3.2{d}")]
    public void AMelodyWithClearPhrases_IsCutThere(double bars, int times, string tex)
    {
        // The second time a pickup bar is part of the last bar.
        bool hasPickup = tex.StartsWith("\\ac", StringComparison.Ordinal);
        string again = hasPickup ? tex[(tex.IndexOf('|', StringComparison.Ordinal) + 1)..] : tex;
        var phrases = Find(tex + " | " + again);

        Assert.Equal(times, phrases.Count);
        Assert.All(phrases, phrase => Assert.InRange(phrase.Bars, bars - 0.01, bars + 0.3));
        Assert.Equal(bars, PhraseFinder.MostCommonBars(phrases));
        Assert.All(phrases, phrase => Assert.NotEmpty(phrase.Signs));
    }

    [Fact]
    public void ASection_AlwaysBeginsAPhrase_AlsoWhenItBeginsWithARest()
    {
        var phrases = Find(""":4 1.3 2.3 1.3 2.3 | \section "B" 1.3 2.3 1.3 2.3 | 1.3 2.3 1.3 2.3 | \section "C" r 2.3 1.3 2.3""");

        Assert.Equal([0, 1, 3], phrases.Select(phrase => phrase.Bar));
        Assert.Contains(PhraseSign.Section, phrases[1].Signs);
        Assert.Contains(PhraseSign.Section, phrases[2].Signs);
        Assert.Equal("It begins with a section, at a bar line.", phrases[1].Reason);
    }

    [Fact]
    public void ALongStretchWithoutSigns_IsCutAtBarLines_IntoAtMostEightBars()
    {
        var phrases = Find(string.Join(" | ", Enumerable.Repeat(":8 1.3 1.3 1.3 1.3 1.3 1.3 1.3 1.3", 24)));
        Assert.All(phrases, phrase => Assert.InRange(phrase.Bars, 1, 8.5));
    }

    [Fact]
    public void Drums_AndAnEmptyTrack_HaveNoPhrases()
    {
        const string tex = """\track "D" \instrument percussion :4 36 38 36 38 \track "E" r.1""";
        Assert.Empty(Find(tex));
        Assert.Empty(Find(tex, track: 1));
        Assert.Null(PhraseFinder.MostCommonBars([]));
    }

    [LibraryFact]
    public void RealSongs_AreCutCompletely_WithAReasonForEachBorder()
    {
        string library = Environment.GetEnvironmentVariable(LibraryFactAttribute.EnvironmentVariable)!;
        foreach (string path in Directory.EnumerateFiles(library, "*", SearchOption.AllDirectories)
            .Where(file => Path.GetExtension(file).StartsWith(".gp", StringComparison.OrdinalIgnoreCase)))
        {
            var score = ScoreReader.Load(File.ReadAllBytes(path));
            var table = NoteTable.Read(score);
            var map = SongMap.Read(score);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int track = 0; track < table.Song.TrackNames.Count; track++)
            {
                var phrases = PhraseFinder.Find(table, track, map);
                Assert.All(phrases, phrase => Assert.NotEmpty(phrase.Signs));
                Assert.All(phrases.Zip(phrases.Skip(1)), pair => Assert.True(pair.First.End <= pair.Second.Start));
                output.WriteLine($"PHR {track}: {phrases.Count} phrases, usual {PhraseFinder.MostCommonBars(phrases)} bars, longest {phrases.Select(phrase => phrase.Bars).DefaultIfEmpty(0).Max():0.0}");
            }

            output.WriteLine($"PHR took {watch.ElapsedMilliseconds} ms");
        }
    }
}
