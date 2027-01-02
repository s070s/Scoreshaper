using System.Diagnostics;
using GuitarProWizard.Core.Analyzer;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using Xunit.Abstractions;

namespace GuitarProWizard.Tests.Analyzer;

/// <summary>Counts with one to three rules against songs that were counted by hand.</summary>
[Collection(AlphaTabCollection.Name)]
public class CountEngineTests(ITestOutputHelper output)
{
    /// <summary>C D C E | C (C E) rest D: on the strings 5, 4 and 3; 120 beats per minute, so a bar lasts two seconds.</summary>
    private const string Melody = ":4 3.5 0.4 3.5 2.4 | 3.5 (3.5 2.4) r 0.4";

    private static CountTable Count(string tex, params CountRule[] rules) => Count(tex, new CountRequest(rules));

    private static CountTable Count(string tex, CountRequest request) => CountEngine.Count(NoteTable.Read(TestSongs.FromAlphaTex(tex)), request);

    /// <summary>The rows in words: "C3 C3: 1".</summary>
    private static string[] Words(CountTable table, CountOrder? order = null) => [.. table.List(order ?? new CountOrder()).Lines.Select(line => $"{string.Join(' ', line.Values.Select((value, index) => PropertyText.ValueOf(table.Request.Rules[index].Property, value, table.Song, table.Request.Rules[index].Grouping)))}: {line.Amount}")];

    [Fact]
    public void OneTwoAndThreeRules_CountEveryCombinationThatOccurs()
    {
        Assert.Equal(["C3: 4", "D3: 2", "E3: 2"], Words(Count(Melody, new CountRule(NoteProperty.Pitch))));
        Assert.Equal(["C3 1: 2", "C3 2: 1", "C3 3: 1", "D3 2: 1", "D3 4: 1", "E3 2: 1", "E3 4: 1"],
            Words(Count(Melody, new CountRule(NoteProperty.Pitch), new CountRule(NoteProperty.Beat))));
        Assert.Equal(["C3 1 1: 1", "C3 1 2: 1", "C3 2 2: 1", "C3 3 1: 1", "D3 2 1: 1", "D3 4 2: 1", "E3 2 2: 1", "E3 4 1: 1"],
            Words(Count(Melody, new CountRule(NoteProperty.Pitch), new CountRule(NoteProperty.Beat), new CountRule(NoteProperty.Bar))));
        Assert.Throws<ArgumentException>(() => Count(Melody));
    }

    [Fact]
    public void FollowedBy_TakesTheHighestNoteOfAChord_AndAShortRestDoesNotEndTheLine()
    {
        var followed = Count(Melody, new CountRule(NoteProperty.Pitch), new CountRule(NoteProperty.Pitch, 1));

        // C D, D C, C E, E C, C E (the chord), both notes of the chord D; the last D has nobody after it.
        Assert.Equal(["C3 D3: 2", "C3 E3: 2", "D3 C3: 1", "E3 C3: 1", "E3 D3: 1"], Words(followed));
        Assert.Equal((7L, 1L), (followed.Totals.Notes, followed.Totals.WithoutValue));

        var before = Count(Melody, new CountRule(NoteProperty.Pitch), new CountRule(NoteProperty.Pitch, -1));
        Assert.Equal(["E3 C3: 2", "C3 C3: 1", "C3 D3: 1", "C3 E3: 1", "D3 C3: 1", "D3 E3: 1"], Words(before));
    }

    [Fact]
    public void ARestOfAWholeBar_AndAnotherTrack_AreNoNeighbours()
    {
        var after = new CountRule(NoteProperty.Pitch, 1);

        Assert.Empty(Count(":4 3.5 r.2 r | r.2 0.4", after).Rows);
        Assert.Single(Count(":4 3.5 r.2 r | 0.4 r r.2", after).Rows);
        Assert.Empty(Count("""\track "A" 3.5.1 \track "B" 0.4.1""", after).Rows);
    }

    [Fact]
    public void Groups_PutABorderValueIntoTheUpperStep()
    {
        static int Step(CountGrouping grouping, int value) => CountGroups.StepOf(grouping, value);
        static string Mark(int velocity) => PropertyText.ValueOf(NoteProperty.Loudness, Step(CountGrouping.LoudnessMark, velocity), NoteTableSong.Empty, CountGrouping.LoudnessMark);
        static string Value(int ticks) => PropertyText.ValueOf(NoteProperty.Length, Step(CountGrouping.NoteValue, ticks), NoteTableSong.Empty);

        Assert.Equal((95, 100, 100), (Step(CountGrouping.Tempo5, 99), Step(CountGrouping.Tempo5, 100), Step(CountGrouping.Tempo5, 104)));
        Assert.Equal((110, 120, 120), (Step(CountGrouping.Tempo10, 119), Step(CountGrouping.Tempo10, 120), Step(CountGrouping.Tempo10, 129)));
        Assert.Equal((100, 120), (Step(CountGrouping.Tempo20, 119), Step(CountGrouping.Tempo20, 120)));
        // pp is 31 and p is 47: 39 lies in the middle.
        Assert.Equal(("ppp", "pp", "p", "fff", "ppp"), (Mark(15), Mark(38), Mark(39), Mark(127), Mark(1)));
        Assert.Equal(("1/4", "1/2 triplet", "1/8 triplet", "1/8", "1/64 triplet", "Whole dotted"), (Value(960), Value(1200), Value(320), Value(470), Value(1), Value(30000)));
        // 1/8 (480) and 1/4 triplet (640): the border is where 480 * 640 = length * length.
        Assert.Equal((480, 640), (CountGroups.StepOf(CountGrouping.NoteValue, 554), CountGroups.StepOf(CountGrouping.NoteValue, 555)));
        Assert.Equal("120 to 129", PropertyText.ValueOf(NoteProperty.Tempo, 120, NoteTableSong.Empty, CountGrouping.Tempo10));
    }

    [Fact]
    public void Filters_AndTheScope_LeaveOutTheOtherNotes()
    {
        var pitch = new CountRule(NoteProperty.Pitch);
        string[] With(params CountFilter[] filters) => Words(Count(Melody, new CountRequest([pitch]) { Filters = filters }));

        Assert.Equal(["C3: 4"], With(new CountFilter(NoteProperty.Pitch, CountTest.OneOf, [48, 60])));
        Assert.Equal(["D3: 2", "E3: 2"], With(new CountFilter(NoteProperty.Pitch, CountTest.NotOneOf, [48])));
        Assert.Equal(["C3: 2", "D3: 1", "E3: 1"], With(new CountFilter(NoteProperty.Beat, CountTest.Between, [2, 3])));
        Assert.Equal(["C3: 2", "D3: 1", "E3: 1"], With(new CountFilter(NoteProperty.Beat, CountTest.NotBetween, [2, 3])));
        Assert.Equal(["C3: 1", "E3: 1"], With(new CountFilter(NoteProperty.Beat, CountTest.OneOf, [2]), new CountFilter(NoteProperty.Pitch, CountTest.OneOf, [48], -1), new CountFilter(NoteProperty.Bar, CountTest.OneOf, [1])));

        var secondBar = Count(Melody, new CountRequest([pitch]) { Scope = new CountScope(FirstBar: 1) });
        Assert.Equal(["C3: 2", "D3: 1", "E3: 1"], Words(secondBar));
        Assert.Equal((1, 2.0), (secondBar.Totals.Bars, secondBar.Totals.Seconds));
        const string twoTracks = """\track "A" 3.5.1 \track "B" 0.4.1""";
        Assert.Equal(["D3: 1"], Words(Count(twoTracks, new CountRequest([pitch]) { Scope = new CountScope(Tracks: [1]) })));
    }

    [Fact]
    public void ANoteWithTwoTechniques_CountsUnderEachOfThem()
    {
        var table = Count(":4 3.3{pm v} 3.3{pm} 3.3 3.3{v}", new CountRule(NoteProperty.Technique));

        Assert.Equal(["Palm mute: 2", "Vibrato: 2", "Plain: 1"], Words(table).OrderByDescending(word => word.Last()).ThenBy(word => word));
        Assert.Equal(4, table.Totals.Notes);
        Assert.Equal(50, table.List(new CountOrder()).Lines[0].Percentage);
        Assert.Equal(["C: 1"], Words(Count(":4 5.3{pm v} 3.3", new CountRequest([new CountRule(NoteProperty.NoteName)]) { Filters = [new CountFilter(NoteProperty.Technique, CountTest.OneOf, [(int)NoteTechnique.Vibrato])] })));
    }

    [Fact]
    public void Amounts_AreGivenAsPercentageRatioPerSecondAndPerBar_AndTheRestAsOthers()
    {
        var table = Count(Melody, new CountRule(NoteProperty.Pitch));

        var top = table.List(new CountOrder(Most: 1));
        Assert.Equal(new CountLine(top.Lines[0].Values, 4, 50, 1, 1, 2), top.Lines[0]);
        Assert.Equal((4L, 50.0), (top.Others!.Amount, top.Others.Percentage));
        var bottom = table.List(new CountOrder(IsRising: true, Most: 2));
        Assert.Equal([50, 52], bottom.Lines.Select(line => line.Values[0]));
        Assert.Equal(100, bottom.Lines.Sum(line => line.Percentage) + bottom.Others!.Percentage);
        Assert.Null(table.List(new CountOrder()).Others);
        Assert.Equal([52, 50, 48], table.List(new CountOrder(Column: 1)).Lines.Select(line => line.Values[0]));

        var byTime = Count("3.5.2 0.4.4 0.4.4", new CountRequest([new CountRule(NoteProperty.Pitch)]) { By = CountBy.SoundingTime }).List(new CountOrder());
        Assert.Equal([(48, 1920L), (50, 1920L)], byTime.Lines.Select(line => (line.Values[0], line.Amount)));
        Assert.Empty(Count("r.1", new CountRule(NoteProperty.Pitch)).List(new CountOrder(Most: 5)).Lines);
    }

    [Fact]
    public void SectionsOfOneName_AreCountedTogether()
    {
        Assert.Equal(["Verse: 2", "Chorus: 1"], Words(Count("""\section "Verse" 3.5.1 | \section "Chorus" 3.5.1 | \section "Verse" 3.5.1""", new CountRule(NoteProperty.Section))));
    }

    [Fact]
    public void AFolder_IsTheSumOfItsSongs_InAnyOrder_WithTracksAddedUpByName()
    {
        string[] songs = [Melody, """\track "Bass" 3.5.1 \track "Lead" 0.4.1""", """\track "Lead" 3.5.1 \track "Bass" (3.5 2.4).1"""];
        CountTable SumOf(IEnumerable<string> order, CountRequest request)
        {
            var sum = new CountSum(request);
            foreach (string song in order)
            {
                sum.Add(Count(song, request));
            }

            return sum.ToTable();
        }

        var byPitch = new CountRequest([new CountRule(NoteProperty.Pitch), new CountRule(NoteProperty.Beat)]);
        Assert.Equal(Words(SumOf(songs, byPitch)), Words(SumOf(songs.Reverse(), byPitch)));
        Assert.Equal(13, SumOf(songs, byPitch).Totals.Notes);
        Assert.Equal(4, SumOf(songs, byPitch).Totals.Bars);

        var byTrack = new CountRequest([new CountRule(NoteProperty.Track)]);
        Assert.Equal(["Bass: 3", "Lead: 2"], Words(SumOf(songs.Skip(1), byTrack)));
    }

    [Fact]
    public void TheAnswerForASong_IsKeptInTheStore_UnderTheTextOfTheRequest()
    {
        using var folder = new TempFolder("count-store");
        using var store = AnalysisStore.Open(folder.Path);
        var song = new SongStamp("a", 1, DateTime.UnixEpoch, new SongId(1, 2));
        int asked = 0;
        NoteTable Notes()
        {
            asked++;
            return NoteTable.Read(TestSongs.FromAlphaTex("""\track "Ä" 3.5.1 \track "B" (0.4 2.4).1"""));
        }

        var request = new CountRequest([new CountRule(NoteProperty.Track), new CountRule(NoteProperty.Interval)]);
        var byPitch = new CountRequest([new CountRule(NoteProperty.Pitch), new CountRule(NoteProperty.Track)]) { Filters = [new CountFilter(NoteProperty.Pitch, CountTest.Between, [48, 50])] };
        foreach (var question in new[] { request, byPitch })
        {
            var first = CountStore.Count(store, song, question, Notes);
            var second = CountStore.Count(store, song, question, Notes);
            Assert.Equal(Words(first), Words(second));
            Assert.Equal(first.Totals, second.Totals);
        }

        Assert.Equal(2, asked);
        Assert.Equal(["C3 Ä: 1", "D3 B: 1"], Words(CountStore.Count(store, song, byPitch, Notes)));
        string text = CountStore.TextOf(byPitch);
        Assert.All(
            [byPitch with { By = CountBy.SoundingTime }, byPitch with { Filters = [] }, byPitch with { Scope = new CountScope(1) }, byPitch with { Scope = new CountScope(Tracks: [1]) }, request],
            other => Assert.NotEqual(text, CountStore.TextOf(other)));
    }

    [Fact]
    public void ThreeRulesOverTwentyThousandNotes_AreCountedQuickly()
    {
        string bar = ":16 " + string.Join(' ', Enumerable.Range(0, 16).Select(note => $"{note % 9}.{1 + (note % 6)}"));
        var table = NoteTable.Read(TestSongs.FromAlphaTex(string.Join(" | ", Enumerable.Repeat(bar, 1250))));
        var request = new CountRequest([new CountRule(NoteProperty.Pitch), new CountRule(NoteProperty.Pitch, 1), new CountRule(NoteProperty.Bar)]);

        double best = Enumerable.Range(0, 5).Min(_ =>
        {
            var watch = Stopwatch.StartNew();
            CountEngine.Count(table, request);
            return watch.Elapsed.TotalMilliseconds;
        });

        output.WriteLine($"{table.RowCount} notes counted in {best:0.0} ms");
        // Far above the measured time, so that a busy PC does not fail it.
        Assert.InRange(best, 0, 1000);
    }
}
