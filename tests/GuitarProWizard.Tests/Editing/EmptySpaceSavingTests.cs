using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Empty space is the editor's own state: every save (Guitar Pro, MIDI, backup) writes it as rests of the right lengths and leaves the open song as it is.</summary>
[Collection(AlphaTabCollection.Name)]
public class EmptySpaceSavingTests
{
    // Bar 1: a gap in the middle and one at the end; bar 2: a whole-bar gap; bar 3: a gap of a half note; bar 4 stays as it is.
    private const string Bars = "\\tempo 120 . :4 0.6 r 2.6 r | r.1 | 0.6.4 r.2 0.6.4 | 7.6 7.6 7.6 7.6 |";

    private const string TwoTracks = "\\tempo 120 . \\track \"Gaps\" :4 0.6 r 2.6 r | r.1 | 0.6.4 r.2 0.6.4 | 7.6 7.6 7.6 7.6 | \\track \"Other\" :4 5.6 5.6 5.6 5.6 | 5.6 5.6 5.6 5.6 | 5.6 5.6 5.6 5.6 | 5.6 5.6 5.6 5.6 |";

    private static readonly BeatPosition[] GapPlaces = [new(0, 0, 0, 0, 1), new(0, 0, 0, 0, 3), new(0, 0, 1, 0, 0), new(0, 0, 2, 0, 1)];

    private static Score SongWithGaps(string alphaTex = Bars)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        var gaps = GapPlaces.Select(place => new SelectedItem(place, null)).ToList();
        foreach (var gap in gaps)
        {
            Assert.True(new DeleteSelectionCommand([gap]).Apply(score).Success);
        }

        return score;
    }

    /// <summary>Per beat of the first voice of each bar: empty or not, rest or not, length, dots, start.</summary>
    private static List<string> Layout(Score score) =>
        score.Tracks[0].Staves[0].Bars.SelectMany((bar, index) => bar.Voices[0].Beats.Select(beat =>
            $"{index}:{(beat.IsEmpty ? "empty" : beat.IsRest ? "rest" : "note")} 1/{(int)beat.Duration}+{beat.Dots} @{beat.PlaybackStart}")).ToList();

    private static List<string> WithoutEmptyMarks(List<string> layout) => layout.Select(line => line.Replace(":empty ", ":rest ")).ToList();

    private static void AssertRests(Score reopened, List<string> openLayout)
    {
        Assert.DoesNotContain(reopened.Tracks[0].Staves[0].Bars, BarRules.HasEmptySpace);
        Assert.All(reopened.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats), beat => Assert.False(beat.IsEmpty));
        Assert.Equal(WithoutEmptyMarks(openLayout), Layout(reopened));
    }

    [Fact]
    public void SaveAsGuitarPro_WritesEveryEmptySpaceAsRests_AndTheOpenSongKeepsItsEmptySpace()
    {
        using var folder = new TempFolder("gap-save");
        var score = SongWithGaps();
        var openLayout = Layout(score);
        string path = Path.Combine(folder.Path, "song.gp");

        Assert.Equal("", new SongSaver(isDemo: false).Save(score, path));

        Assert.Equal(openLayout, Layout(score));
        Assert.Contains(openLayout, line => line.Contains(":empty "));
        AssertRests(ScoreReader.LoadFile(path), openLayout);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SaveAsMidi_KeepsEveryNoteAtItsStart_AndTheOpenSongKeepsItsEmptySpace(bool leaveOutHiddenTracks)
    {
        using var folder = new TempFolder("gap-save");
        var score = SongWithGaps();
        var openLayout = Layout(score);
        var noteStarts = score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Where(beat => beat.Notes.Count > 0).Select(beat => beat.AbsolutePlaybackStart).ToList();
        string path = Path.Combine(folder.Path, "song.mid");

        Assert.Equal("", new SongSaver(isDemo: false).Save(score, path, new SaveOptions(LeaveOutHiddenTracks: leaveOutHiddenTracks)));

        Assert.Equal(openLayout, Layout(score));
        var file = MidiFile.Read(path);
        double ticksPerQuarter = ((TicksPerQuarterNoteTimeDivision)file.TimeDivision).TicksPerQuarterNote;
        var written = file.GetNotes().Select(note => note.Time * 960d / ticksPerQuarter).Distinct().Order().ToList();
        Assert.Equal(noteStarts.Distinct().Order().ToList(), written);
    }

    [Fact]
    public void Backup_WritesEveryEmptySpaceAsRests_AndTheOpenSongKeepsItsEmptySpace()
    {
        var score = SongWithGaps();
        var openLayout = Layout(score);

        var copy = EditorBackups.MakeCopy(score);

        Assert.Equal("", copy.Problem);
        Assert.Equal(openLayout, Layout(score));
        AssertRests(ScoreReader.Load(copy.Bytes!), openLayout);
    }

    [Fact]
    public void Export_OfAPart_WritesEveryEmptySpaceAsRests_AndTheOpenSongKeepsItsEmptySpace()
    {
        using var folder = new TempFolder("gap-export");
        SongParts.Store = new PartStore(folder.Path);
        var score = SongWithGaps(TwoTracks);
        var openLayout = Layout(score);
        Assert.Equal("", SongParts.Add(score, "Gaps only", out var part));
        Assert.Equal("", SongParts.SetTrack(part!, score.Tracks[1], false));
        string output = Directory.CreateDirectory(Path.Combine(folder.Path, "out")).FullName;
        var request = new ExportRequest(ExportFormat.GuitarPro, output, "Song", [null, part]);

        var exported = EditorExport.Run(score, [], request, new SheetSettings(), new SongSaver(isDemo: false));

        Assert.Equal("", exported.Problem);
        Assert.Equal(2, exported.Files.Count);
        Assert.Equal(openLayout, Layout(score));
        Assert.All(exported.Files, file => AssertRests(ScoreReader.LoadFile(file), openLayout));
    }

    [Fact]
    public void Save_PutsTheEmptyBarOfTheOpenSongBackAsItWas()
    {
        using var folder = new TempFolder("gap-save");
        var score = SongWithGaps();
        var emptyBars = score.Tracks[0].Staves[0].Bars.Select(bar => bar.Voices[0].IsEmpty).ToList();

        Assert.Equal("", new SongSaver(isDemo: false).Save(score, Path.Combine(folder.Path, "song.gp")));

        Assert.Equal([false, true, false, false], emptyBars);
        Assert.Equal(emptyBars, score.Tracks[0].Staves[0].Bars.Select(bar => bar.Voices[0].IsEmpty).ToList());
    }

    /// <summary>Voices 2 to 4 hold only empty beats: four quarters in bar 1 and 3, the one placeholder of a file in the 1/4 bar. Voice 1 of bar 3 is a whole-bar gap.</summary>
    private static Score SongWithUnusedVoices()
    {
        const string unused = " \\voice r.4 r r r | r.4 | r.4 r r r |";
        var score = TestSongs.FromAlphaTex("\\title \"V\" . :4 0.6 0.6 0.6 0.6 | \\ts 1 4 0.6 | \\ts 4 4 r.1 |" + unused + unused + unused);
        foreach (var voice in score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices.Skip(1)))
        {
            foreach (var beat in voice.Beats)
            {
                beat.IsEmpty = true;
            }

            BarRules.Finish([voice.Bar]);
        }

        Assert.True(new DeleteSelectionCommand([new SelectedItem(new BeatPosition(0, 0, 2, 0, 0), null)]).Apply(score).Success);
        return score;
    }

    private static void AssertUnusedVoicesStayEmpty(Score reopened)
    {
        var bars = reopened.Tracks[0].Staves[0].Bars;
        Assert.All(bars.SelectMany(bar => bar.Voices.Skip(1)).SelectMany(voice => voice.Beats), beat => Assert.True(beat.IsEmpty));
        Assert.All(bars[2].Voices[0].Beats, beat => Assert.False(beat.IsEmpty));
    }

    [Fact]
    public void SaveBackupAndPartExport_LeaveUnusedVoicesEmpty_AndWriteTheGapOfVoice1AsRests()
    {
        using var folder = new TempFolder("unused-voices");
        SongParts.Store = new PartStore(folder.Path);
        var score = SongWithUnusedVoices();
        Assert.All(score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices.Skip(1)), voice => Assert.True(BarRebuild.IsUnused(voice)));
        string path = Path.Combine(folder.Path, "song.gp");
        string output = Directory.CreateDirectory(Path.Combine(folder.Path, "out")).FullName;

        Assert.Equal("", new SongSaver(isDemo: false).Save(score, path));
        var copy = EditorBackups.MakeCopy(score);
        var exported = EditorExport.Run(score, [], new ExportRequest(ExportFormat.GuitarPro, output, "Song", [null]), new SheetSettings(), new SongSaver(isDemo: false));

        AssertUnusedVoicesStayEmpty(ScoreReader.LoadFile(path));
        Assert.Equal("", copy.Problem);
        AssertUnusedVoicesStayEmpty(ScoreReader.Load(copy.Bytes!));
        Assert.Equal("", exported.Problem);
        AssertUnusedVoicesStayEmpty(ScoreReader.LoadFile(Assert.Single(exported.Files)));
    }
}
