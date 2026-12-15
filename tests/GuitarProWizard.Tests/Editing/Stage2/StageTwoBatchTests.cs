using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>
/// SS-ED2-BATCH-KEEP: the batch runs (split, transpose, retune) keep the stage 2 marks over a song that has them. Every pitch change is checked note by note
/// (the app's own pitch check runs inside the batch and fails the song when a note is wrong); here the written files are read again and compared mark by mark.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public sealed class StageTwoBatchTests : IDisposable
{
    private const int BarCount = 8;
    private const int BarsPerPart = 4;
    private const int FirstFret = 3;
    private const int Semitones = 2;
    private const int HarmonicBar = 4;
    private const int HarmonicFret = 12;
    private const int LowestString = 1; // alphaTab counts strings from the lowest
    private const int HighestString = 6;
    private const string LowEHarmonicNote = "12.6"; // alphaTex counts strings from the highest
    private const int BendPeak = 4;
    private const int WhammyDip = -4;
    private const int TremoloMarks = 2;
    private const string HighestStringFret = "22.1";

    private static readonly int[] DropDLowToHigh = [38, 45, 50, 55, 59, 64];

    private readonly TempFolder temp = new("stage2batch");
    private readonly string input;
    private readonly string output;

    public StageTwoBatchTests()
    {
        input = Path.Combine(temp.Path, "in");
        output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
    }

    public void Dispose() => temp.Dispose();

    /// <summary>Eight bars of four notes (a different set of frets in each bar, on the middle strings), then every mark on its own bar.</summary>
    private static Score MarkedSong()
    {
        var bars = Enumerable.Range(0, BarCount).Select(bar => $"{(bar == HarmonicBar ? LowEHarmonicNote : $"{FirstFret + bar}.3")} {FirstFret + bar + 2}.3 {FirstFret + bar}.4 {FirstFret + bar + 4}.4");
        var score = TestSongs.FromAlphaTex($"\\title \"Marks\" . :4 {string.Join(" | ", bars)} |");
        var first = score.Tracks[0].Staves[0].Bars;

        Note NoteAt(int bar, int beat) => first[bar].Voices[0].Beats[beat].Notes[0];
        Beat BeatAt(int bar, int beat) => first[bar].Voices[0].Beats[beat];

        NoteAt(0, 0).IsPalmMute = true;
        NoteAt(0, 1).IsPalmMute = true;
        NoteAt(0, 2).IsLetRing = true;
        NoteAt(1, 0).IsGhost = true;
        NoteAt(1, 1).IsStaccato = true;
        NoteAt(1, 2).Accentuated = AccentuationType.Heavy;
        NoteAt(2, 0).Vibrato = VibratoType.Slight;
        BeatAt(2, 1).Vibrato = VibratoType.Wide;
        foreach (var (offset, value) in new[] { (0, 0), (20, BendPeak), (40, BendPeak), (60, BendPeak) })
        {
            NoteAt(3, 0).AddBendPoint(new BendPoint(offset, value));
        }

        var harmonic = NoteAt(HarmonicBar, 0);
        harmonic.HarmonicType = HarmonicType.Natural;
        harmonic.HarmonicValue = HarmonicFret;
        foreach (var (offset, value) in new[] { (0, 0), (30, WhammyDip), (60, 0) })
        {
            BeatAt(5, 0).AddWhammyBarPoint(new BendPoint(offset, value));
        }

        BeatAt(5, 1).Lyrics = ["la"];
        BeatAt(6, 0).TremoloPicking = new TremoloPickingEffect { Marks = TremoloMarks };
        BeatAt(6, 1).Text = "Chorus riff";
        score.MasterBars[HarmonicBar].Section = new Section { Marker = "Verse", Text = "" };
        return score;
    }

    private string Write(string name, Score score)
    {
        string path = Path.Combine(input, name);
        File.WriteAllBytes(path, TestSongs.ToGuitarProBytes(score));
        return path;
    }

    private WizardSettings Settings(string preset)
    {
        var settings = BuiltInPresets.Create(preset);
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        return settings;
    }

    private static Task<BatchResult> Run(WizardSettings settings) => new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

    private static string Format(double value) => Math.Round(value, 3).ToString(CultureInfo.InvariantCulture);

    /// <summary>Every mark of every beat in song order, written without strings and frets (a pitch change moves those).</summary>
    private static List<string> Marks(IEnumerable<Score> scores) => [.. scores.SelectMany(score => score.Tracks[0].Staves[0].Bars)
        .SelectMany(bar => bar.Voices[0].Beats).Select(MarksOfBeat)];

    private static string MarksOfBeat(Beat beat)
    {
        string whammy = beat.WhammyBarPoints is { Count: > 0 } points ? string.Join(",", points.Select(point => $"{Format(point.Offset)}:{Format(point.Value)}")) : "";
        string beatMarks = $"vib{(int)beat.Vibrato};whammy[{whammy}];lyrics[{string.Join("|", beat.Lyrics ?? [])}];tremolo{beat.TremoloPicking?.Marks};text[{beat.Text}]";
        return beatMarks + "/" + string.Join("+", beat.Notes.Select(MarksOfNote));
    }

    private static string MarksOfNote(Note note)
    {
        string bend = note.BendPoints is { Count: > 0 } points ? $"{Format(points[0].Value)}/{Format(points.Max(point => point.Value))}/{Format(points[^1].Value)}" : "";
        return $"ghost{note.IsGhost};palm{note.IsPalmMute};ring{note.IsLetRing};stac{note.IsStaccato};acc{(int)note.Accentuated};vib{(int)note.Vibrato};harmonic{note.IsHarmonic};bend[{bend}]";
    }

    private static List<int> Sounds(Score score) => [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue)];

    [Fact]
    public async Task SplitAndTranspose_KeepEveryMark_AndEveryNoteSoundsExactlyTwoSemitonesHigher()
    {
        var original = ScoreReader.LoadFile(Write("marks.gp", MarkedSong()));
        var settings = Settings("Every 4 bars");
        settings.Pitch.Mode = TransposeMode.BySemitones;
        settings.Pitch.Semitones = Semitones;

        var file = (await Run(settings)).Files.Single();

        Assert.True(file.Status == FileStatus.Success, file.Reason);
        var parts = file.Parts.Select(part => ScoreReader.LoadFile(part.Outputs.Single(path => path.EndsWith(".gp", StringComparison.OrdinalIgnoreCase)))).ToList();
        Assert.Equal(BarCount / BarsPerPart, parts.Count);
        Assert.Equal(Marks([original]), Marks(parts));
        Assert.Equal(Sounds(original).Select(pitch => pitch + Semitones), parts.SelectMany(Sounds));
        Assert.Contains(parts.SelectMany(part => part.Tracks[0].Staves[0].Bars).SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes), note => note.IsHarmonic);
    }

    [Fact]
    public async Task RetuneToDropD_KeepsEveryMark_AndAHarmonicOnTheLowStringStillSoundsTheSame()
    {
        var original = ScoreReader.LoadFile(Write("marks.gp", MarkedSong()));
        var settings = Settings("Whole song → Guitar Pro");
        settings.Pitch.Retune = RetuneTarget.DropD;

        var file = (await Run(settings)).Files.Single();

        Assert.True(file.Status == FileStatus.Success, file.Reason);
        var retuned = ScoreReader.LoadFile(file.Parts.Single().Outputs.Single());
        Assert.Equal(DropDLowToHigh, Tunings.LowToHigh(retuned.Tracks[0].Staves[0]));
        Assert.Equal(Marks([original]), Marks([retuned]));
        Assert.Equal(Sounds(original), Sounds(retuned));
        var harmonic = retuned.Tracks[0].Staves[0].Bars[HarmonicBar].Voices[0].Beats[0].Notes[0];
        Assert.True(harmonic.IsHarmonic);
        Assert.Equal(LowestString, (int)harmonic.String);
    }

    [Fact]
    public async Task TransposeWithABendOnTheHighestString_KeepsTheBendCurve_AndRefusesTheSongWhenTheNoteWouldPassTheLastFret()
    {
        var score = TestSongs.FromAlphaTex($"\\title \"Bend\" . :4 {HighestStringFret} r r r |");
        foreach (var (offset, value) in new[] { (0, 0), (20, BendPeak), (60, BendPeak) })
        {
            score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].AddBendPoint(new BendPoint(offset, value));
        }

        Write("bend.gp", score);
        var settings = Settings("Whole song → Guitar Pro");
        settings.Pitch.Mode = TransposeMode.BySemitones;
        settings.Pitch.Semitones = Semitones;
        var moved = (await Run(settings)).Files.Single();

        Assert.True(moved.Status == FileStatus.Success, moved.Reason);
        var note = ScoreReader.LoadFile(moved.Parts.Single().Outputs.Single()).Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        Assert.Equal(MusicLimits.HighestFret, (int)note.Fret);
        Assert.Equal(HighestString, (int)note.String);
        Assert.Equal($"0/{BendPeak}/{BendPeak}", $"{Format(note.BendPoints![0].Value)}/{Format(note.BendPoints.Max(point => point.Value))}/{Format(note.BendPoints[^1].Value)}");

        settings.Pitch.Semitones = Semitones + 1;
        Directory.Delete(output, true);
        var refused = (await Run(settings)).Files.Single();

        Assert.Equal(FileStatus.Failed, refused.Status);
        Assert.Contains("would be higher than fret 24", refused.Reason);
        Assert.False(Directory.Exists(output) && Directory.GetFiles(output, "*.gp", SearchOption.AllDirectories).Length > 0);
    }

    [Fact]
    public void TheEditorsRetuneThatKeepsTheSound_KeepsTheMarksAndTheHarmonicPitch()
    {
        var score = MarkedSong();
        var before = Marks([score]);
        var sounds = Sounds(score);

        var result = new SetTuningCommand(0, DropDLowToHigh, 0, TuningKeep.Sound).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(before, Marks([score]));
        Assert.Equal(sounds, Sounds(score));
    }
}
