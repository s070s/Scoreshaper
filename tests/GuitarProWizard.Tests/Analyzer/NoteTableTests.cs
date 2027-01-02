using System.Diagnostics;
using AlphaTab.Model;
using GuitarProWizard.Core.Analyzer;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing.Stage2;
using GuitarProWizard.Tests.Tracks;
using Xunit.Abstractions;

namespace GuitarProWizard.Tests.Analyzer;

/// <summary>The table with one row for each sounding note, which everything in the Analyzer is counted from.</summary>
[Collection(AlphaTabCollection.Name)]
public class NoteTableTests(ITestOutputHelper output)
{
    private const int X = NoteTable.None;

    private static NoteTable Table(string tex, bool asPlayed = false) => NoteTable.Read(TestSongs.FromAlphaTex(tex), new NoteTableOptions(asPlayed));

    private static int[] Column(NoteTable table, NoteProperty property) => table.Column(property).ToArray();

    [Fact]
    public void RowsAreSorted_AndMissingValuesAreNone()
    {
        var builder = new NoteTableBuilder();
        foreach (var (track, start, pitch) in new[] { (1, 0, 60), (0, 960, 64), (0, 960, 55), (0, 0, 70) })
        {
            int row = builder.Add();
            builder[row, NoteProperty.Track] = track;
            builder[row, NoteProperty.Start] = start;
            builder[row, NoteProperty.Pitch] = pitch;
        }

        var table = builder.Build();

        Assert.Equal(4, table.RowCount);
        Assert.Equal([70, 55, 64, 60], Column(table, NoteProperty.Pitch));
        Assert.Equal([0, 0, 0, 1], Column(table, NoteProperty.Track));
        Assert.Equal(X, table.Value(NoteProperty.Fret, 0));
        // Nothing of the song is kept: the table could be read on any thread, and stored.
        Assert.DoesNotContain(typeof(NoteTable).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic),
            field => field.FieldType.Namespace!.StartsWith("AlphaTab", StringComparison.Ordinal));
    }

    [Fact]
    public void ATie_IsOneNote_AlsoOverTheBarLine_AndADrumHasAPieceInsteadOfAPitch()
    {
        var table = Table("""\track "G" :4 3.5 -.5 2.5 3.5 | -.5 3.5{d} r.2 \track "D" \instrument percussion :4 36 38 r 42 | r.1""");

        Assert.Equal([0, 1920, 2880, 4800, 0, 960, 2880], Column(table, NoteProperty.Start));
        Assert.Equal([1920, 960, 1920, 1440, 960, 960, 960], Column(table, NoteProperty.Length));
        Assert.Equal([48, 47, 48, 48, X, X, X], Column(table, NoteProperty.Pitch));
        Assert.Equal([X, X, X, X, 36, 38, 42], Column(table, NoteProperty.DrumPiece));
        Assert.Equal([0, 0, 0, 1, 0, 0, 0], Column(table, NoteProperty.Bar));
        Assert.Equal([5, 5, 5, 5, X, X, X], Column(table, NoteProperty.String));
        Assert.Equal([3, 2, 3, 3, X, X, X], Column(table, NoteProperty.Fret));
    }

    [Fact]
    public void Intervals_GoFromTheHighestNoteToTheNextHighest_AndStartAnewInEachTrack()
    {
        var table = Table("""\track "A" :4 3.5 (3.5 0.3) r 2.4 | x.4 3.4 r.2 \track "B" :1 0.6 | r""");

        Assert.Equal([48, 48, 55, 52, X, 53, 40], Column(table, NoteProperty.Pitch));
        Assert.Equal([X, X, 7, -3, X, 1, X], Column(table, NoteProperty.Interval));
        Assert.Equal([0, 0, 7, 4, X, 5, 4], Column(table, NoteProperty.NoteName));
        Assert.Equal([3, 3, 3, 3, X, 3, 2], Column(table, NoteProperty.Octave));
    }

    [Fact]
    public void Triplets_DottedNotes_AndAPickupBar_HaveTheRightPlaceAndBeat()
    {
        var table = Table("""\ac :4 3.5 | :8 3.5{tu 3} 3.5{tu 3} 3.5{tu 3} :4 3.5{d} :8 3.5 :16 3.5{tu 5} 3.5{tu 5} 3.5{tu 5} 3.5{tu 5} 3.5{tu 5} | \ts 7 8 :8 3.5 3.5 r r r r 3.5""");

        Assert.Equal([2880, 0, 320, 640, 960, 2400, 2880], Column(table, NoteProperty.PlaceInBar)[..7]);
        Assert.Equal([4, 1, 1, 1, 2, 3, 4, 4, 4, 4, 4, 1, 2, 7], Column(table, NoteProperty.Beat));
        Assert.Equal([0, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], Column(table, NoteProperty.IsTriplet));
        Assert.Equal([960, 320, 320, 320, 1440, 480], Column(table, NoteProperty.Length)[..6]);
        Assert.Equal((960, 4800), (table.Value(NoteProperty.Start, 1), table.Value(NoteProperty.Start, 11)));
        Assert.Equal(((4, 4), (7, 8)), (NoteTable.MeterOf(table.Value(NoteProperty.Meter, 0)), NoteTable.MeterOf(table.Value(NoteProperty.Meter, 13))));
    }

    [Fact]
    public void OnATempoSlope_ANoteHasTheTempoOfItsStart()
    {
        var score = TestSongs.FromAlphaTex("\\tempo 100 . :4 3.5 3.5 3.5 3.5 | 3.5 3.5 3.5 3.5 | 3.5 r.2");
        score.MasterBars[0].TempoAutomations[0].IsLinear = true;
        score.MasterBars[1].TempoAutomations.Add(Automation.BuildTempoAutomation(false, 0, 140, 2));

        Assert.Equal([100, 110, 120, 130, 140, 140, 140, 140, 140], Column(NoteTable.Read(score), NoteProperty.Tempo));
    }

    [Fact]
    public void Techniques_AreFlags_OfTheNoteAndItsBeat()
    {
        var table = Table(""":4 3.3{b (0 4)} 3.3{sl} 5.3{pm} 5.3{h} | 7.3{v pm} 7.3{nh} :2 7.3 | -.3{v} r""");

        NoteTechnique[] expected =
        [
            NoteTechnique.Bend, NoteTechnique.Slide, NoteTechnique.PalmMute, NoteTechnique.HammerOnOrPullOff, NoteTechnique.Vibrato | NoteTechnique.PalmMute | NoteTechnique.HammerOnOrPullOff,
            NoteTechnique.Harmonic, NoteTechnique.Vibrato,
        ];
        Assert.Equal(expected, Column(table, NoteProperty.Technique).Select(value => (NoteTechnique)value));
        Assert.All(Column(table, NoteProperty.Loudness), loudness => Assert.InRange(loudness, 1, 127));
    }

    [Fact]
    public void ScaleStepsChangeAtTheExactBeat_AndWithoutAnEntryThereIsNoValue()
    {
        var score = TestSongs.FromAlphaTex(""":4 3.5 3.5 3.5 {ch "Am7"} 3.5 | \section "Verse" 3.5 4.5 r.2""");
        var bare = NoteTable.Read(score);
        Assert.All(Column(bare, NoteProperty.ScaleStep), step => Assert.Equal(X, step));
        Assert.Equal([X, X, 9, 9, 9, 9], Column(bare, NoteProperty.ChordRoot));
        Assert.Equal([X, X, X, X, 0, 0], Column(bare, NoteProperty.Section));
        Assert.Equal(["Verse"], bare.Song.SectionNames);

        Assert.True(new SetMapScaleCommand(new MapPlace(0, 960), new ScaleChoice(ScaleTable.Find("Major")!, 0)).Apply(score).Success);
        Assert.True(new SetMapScaleCommand(new MapPlace(0, 2880), new ScaleChoice(ScaleTable.Find("Natural Minor")!, 9)).Apply(score).Success);
        var filled = bare.WithMap(SongMap.Read(score));

        Assert.Equal([X, 1, 1, 3, 3, 0], Column(filled, NoteProperty.ScaleStep));
        Assert.Equal(Column(bare, NoteProperty.Pitch), Column(filled, NoteProperty.Pitch));
        Assert.Equal(X, bare.Value(NoteProperty.ScaleStep, 1));
    }

    [Fact]
    public void TheNotesOfAPickupBar_TakeTheMapWhereTheyStand()
    {
        var score = TestSongs.FromAlphaTex("""\ac :8 3.5 3.5 | :1 3.5""");
        Assert.True(new SetMapScaleCommand(new MapPlace(0, 480), new ScaleChoice(ScaleTable.Find("Major")!, 0)).Apply(score).Success);

        Assert.Equal([X, 1, 1], Column(NoteTable.Read(score), NoteProperty.ScaleStep));
    }

    [Fact]
    public void AsPlayed_RepeatsAndEndingsArePlayedOut_AndTheBarNumbersStayAsWritten()
    {
        const string song = """\ro :2 3.5 2.5 | \ae 1 \rc 2 :2 0.5 1.5 | \ae 2 :1 5.5 | 7.5""";

        Assert.Equal([0, 0, 1, 1, 2, 3], Column(Table(song), NoteProperty.Bar));
        var played = Table(song, asPlayed: true);
        Assert.Equal([0, 0, 1, 1, 0, 0, 2, 3], Column(played, NoteProperty.Bar));
        Assert.Equal([0, 1920, 3840, 5760, 7680, 9600, 11520, 15360], Column(played, NoteProperty.Start));
        Assert.Equal([X, -1, -2, 1, 2, -1, 3, 2], Column(played, NoteProperty.Interval));
    }

    [Fact]
    public void AsPlayed_ATieOverTheRepeatSign_IsHeldOnlyWhereItsOwnBarCameBefore()
    {
        var table = Table("""\ro :1 3.5 | \rc 2 -.5""", asPlayed: true);
        Assert.Equal([(0, 7680), (7680, 7680)], Column(table, NoteProperty.Start).Zip(Column(table, NoteProperty.Length)));

        // The second time the bar of the tie comes after itself, not after the note it was held from.
        var cut = Table("""3.5.1 | \ro \rc 2 -.5.1""", asPlayed: true);
        Assert.Equal([(0, 7680), (7680, 3840)], Column(cut, NoteProperty.Start).Zip(Column(cut, NoteProperty.Length)));
    }

    /// <summary>Two guitars and drums with triplets, ties, chords, muted notes, rests, tempo changes, two voices and every technique that is compared.</summary>
    private const string BandSong = """
        \tempo 150 .
        \track "Lead" :8 12.1{b (0 4)} 10.1 :8 9.2{tu 3} 8.2{tu 3} 7.2{tu 3} :4 5.3{nh} -.3 | :16 5.3{h} 7.3 5.3{pm} x.3 :4 (3.5 5.4 5.3){d} :8 r :4 7.2{sl} |
            \tempo 90 :2 12.2 :4 -.2 r | :1 r
        \track "Rhythm" :8 0.6{pm} 0.6{pm} (3.6 5.5 5.4) 0.6 :4 3.6 1.6 | :1 (1.6 3.5) | -.6 | (-.6 3.5)
        \track "Drums" \instrument percussion :8 36 42 38 42 (36 42) 42 38 42 | :8 36 42 38 42 36 42 38 42 | :1 36 | r
        """;

    [Fact]
    public void ABandSong_AgreesWithTheMusicReaderAndTheSongFacts() => AssertAgrees(TestSongs.FromAlphaTex(BandSong));

    [LibraryFact]
    public void EverySongOfTheLibrary_AgreesWithTheMusicReaderAndTheSongFacts()
    {
        string library = Environment.GetEnvironmentVariable(LibraryFactAttribute.EnvironmentVariable)!;
        foreach (string file in Directory.EnumerateFiles(library, "*", SearchOption.AllDirectories)
            .Where(file => Path.GetExtension(file).StartsWith(".gp", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase))
        {
            var score = ScoreReader.Load(File.ReadAllBytes(file));
            output.WriteLine($"{Path.GetFileName(file)}: {NoteTable.Read(score).RowCount} notes");
            AssertAgrees(score);
        }
    }

    private static void AssertAgrees(Score score)
    {
        NotesPitchesAndLengthsAgree(score);
        SpeedTemposAndTechniquesAgree(score);
    }

    private static void NotesPitchesAndLengthsAgree(Score score)
    {
        var table = NoteTable.Read(score);
        var music = MusicReader.Read(score, [.. Enumerable.Range(0, score.Tracks.Count)], CompareMode.Exact);

        foreach (var track in music.Tracks)
        {
            var notes = track.Bars.SelectMany(bar => bar.Notes).ToList();
            var struck = notes.Where(note => !note.Technique.Contains(MusicReader.HeldOverMark) && !note.Technique.Contains(MusicReader.TiedMark)).ToList();
            var rows = Enumerable.Range(0, table.RowCount).Where(row => table.Value(NoteProperty.Track, row) == track.TrackIndex).ToList();
            var pitches = rows.Select(row => track.IsDrums ? table.Value(NoteProperty.DrumPiece, row) : table.Value(NoteProperty.Pitch, row)).Select(pitch => pitch == X ? NoteEvent.MutedPitch : pitch);

            Assert.Equal(struck.Count, rows.Count);
            Assert.Equal(struck.Select(note => note.Pitch).Order(), pitches.Order());
            if (notes.Count == struck.Count)
            {
                Assert.Equal(struck.Sum(note => (long)note.Duration), rows.Sum(row => (long)table.Value(NoteProperty.Length, row)));
            }
        }
    }

    private static void SpeedTemposAndTechniquesAgree(Score score)
    {
        var table = NoteTable.Read(score);
        var facts = SongFacts.Read(score);
        var timing = SongTiming.Read(score);
        var pitched = Enumerable.Range(0, table.RowCount).Where(row => table.Value(NoteProperty.DrumPiece, row) == X).ToList();

        double speed = pitched.GroupBy(row => table.Value(NoteProperty.Track, row))
            .Select(track => Sustained([.. track.GroupBy(row => table.Value(NoteProperty.Bar, row))
                .Select(bar => bar.Select(row => table.Value(NoteProperty.Start, row)).Distinct().Count() / timing.BarSeconds[bar.Key])]))
            .DefaultIfEmpty(0).Max();
        Assert.Equal(facts.NotesPerSecond, speed, 1);
        Assert.All(Column(table, NoteProperty.Tempo), tempo => Assert.InRange(tempo, facts.LowestTempo, facts.HighestTempo));

        int all = pitched.Aggregate(0, (found, row) => found | table.Value(NoteProperty.Technique, row));
        foreach (var (name, flag) in new[] { ("Bends", NoteTechnique.Bend), ("Slides", NoteTechnique.Slide), ("Palm mute", NoteTechnique.PalmMute), ("Hammer-ons", NoteTechnique.HammerOnOrPullOff), ("Harmonics", NoteTechnique.Harmonic) })
        {
            Assert.Equal(facts.Techniques.Contains(name), ((NoteTechnique)all).HasFlag(flag));
        }
    }

    private static double Sustained(List<double> rates)
    {
        rates.Sort();
        return rates[(int)Math.Ceiling(0.9 * rates.Count) - 1];
    }

    [Fact]
    public void TwentyThousandNotes_AreReadQuickly()
    {
        const int bars = 313;
        string bar = ":16 " + string.Join(' ', Enumerable.Range(0, 16).Select(note => $"{note % 9}.{1 + (note % 6)}"));
        string tracks = string.Join(' ', Enumerable.Range(0, 4).Select(track => $"\\track \"T{track}\" " + string.Join(" | ", Enumerable.Repeat(bar, bars))));
        var score = TestSongs.FromAlphaTex(tracks);
        NoteTable.Read(score);

        double best = Enumerable.Range(0, 5).Min(_ =>
        {
            var watch = Stopwatch.StartNew();
            Assert.Equal(4 * bars * 16, NoteTable.Read(score).RowCount);
            return watch.Elapsed.TotalMilliseconds;
        });

        output.WriteLine($"{4 * bars * 16} notes in {best:0.0} ms");
        // Far above the measured time, so that a busy PC does not fail it; it only catches a reader that got many times slower.
        Assert.InRange(best, 0, 1000);
    }
}
