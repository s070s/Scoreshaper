using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Validation;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Export;

/// <summary>The whole-song file carries every change of the run: key move, kept tracks and after-split track operations.</summary>
public sealed class DragWholeSongChangesTests : IDisposable
{
    private const int BarTicks = 3840;
    private const int BarsPerPart = 8;
    private const int SongBars = 24;
    private const string LeadName = "Lead";
    private const string BassName = "Bass";

    // Three bars of G major, repeated: a guitar line and a bass line, 4 notes a bar.
    private const string LeadBars = "3.6 5.6 2.5 3.5 | 5.5 2.4 4.4 5.4 | 0.3 2.3 3.3 0.2 |";
    private const string BassBars = "3.4 3.4 0.3 0.3 | 2.3 2.3 0.3 0.3 | 3.4 0.3 3.4 0.3 |";

    private readonly TempFolder temp = new("dragchanges");

    public void Dispose() => temp.Dispose();

    private string Input => Path.Combine(temp.Path, "in");

    private string Output => Path.Combine(temp.Path, "out");

    private static string Repeated(string bars) => string.Join(" ", Enumerable.Repeat(bars, SongBars / 3));

    private static string SongText => "\\title \"Changes\" . " +
        $"\\track \"{LeadName}\" \\instrument 25 :4 {Repeated(LeadBars)} " +
        $"\\track \"{BassName}\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 {Repeated(BassBars)}";

    private WizardSettings Settings(Action<WizardSettings> change)
    {
        var settings = BuiltInPresets.Create("Every 8 bars");
        settings.Input.InputFolder = Input;
        settings.Output.OutputFolder = Output;
        change(settings);
        return settings;
    }

    private (FileReport Report, List<MidiNote> Original, List<MidiNote> Whole, List<MidiNote> Parts) Run(WizardSettings settings)
    {
        Directory.CreateDirectory(Input);
        string path = Path.Combine(Input, "song.gp");
        var score = TestSongs.FromAlphaTex(SongText);
        File.WriteAllBytes(path, TestSongs.ToGuitarProBytes(score));
        var original = MidiNotes.Of(MidiWriter.ToBytes(score));
        var report = new SongProcessor(settings, false, new HashSet<string>()).Process(path, "song.gp", _ => { }, CancellationToken.None);
        Assert.True(report.Status == FileStatus.Success, report.Reason);
        Assert.Equal(SongBars / BarsPerPart, report.Parts.Count);

        var job = new DragJob(settings, Output, DateTime.UtcNow.AddMinutes(-5));
        bool made = DragSelection.TryGetWholeSong(DragRow.ForSong(report.Status, path, "song.gp"), job, out string? wholePath, out string problem);
        Assert.True(made, problem);
        byte[] wholeBytes = File.ReadAllBytes(wholePath!);
        Assert.Equal("", OutputValidator.CheckMidi(wholeBytes));
        var parts = MidiNotes.Sorted(report.Parts.SelectMany((part, index) => MidiNotes.Shifted(
            MidiNotes.Of(File.ReadAllBytes(part.Outputs.Single(output => output.EndsWith(".mid", StringComparison.OrdinalIgnoreCase)))),
            (long)index * BarsPerPart * BarTicks)));
        return (report, original, MidiNotes.Of(wholeBytes), parts);
    }

    [Fact]
    public void WholeSong_MovedToAnotherKey_HasTheMovedPitchesOfEveryNote()
    {
        var settings = Settings(change =>
        {
            change.Pitch.Mode = TransposeMode.ToKey;
            change.Pitch.TargetKey = "C/Am";
        });

        var (report, original, whole, parts) = Run(settings);

        Assert.Equal("C/Am", report.KeyAfter);
        Assert.Equal(parts, whole);
        Assert.Equal(original.Count, whole.Count);
        int shift = whole[0].Pitch - original[0].Pitch;
        Assert.Contains(shift, new[] { 5, -7 });
        Assert.Equal(original.Select(note => note with { Pitch = note.Pitch + shift }), whole);
    }

    [Fact]
    public void WholeSong_WithOnlySomeTracksKept_HasOnlyThoseTracks_WithTheirOriginalNotes()
    {
        var settings = Settings(change => change.Tracks.KeepTracks = BassName);

        var (_, original, whole, parts) = Run(settings);

        Assert.Equal(parts, whole);
        Assert.Equal(original.Where(note => note.Track == BassName), whole);
        Assert.Equal(SongBars * 4, whole.Count);
    }

    [Fact]
    public void WholeSong_WithAnAfterSplitRemoveOperation_HasNoNotesOfTheRemovedTrack()
    {
        var settings = Settings(change => change.Tracks.Operations.Add(
            new TrackOperationSettings { Kind = TrackOperationKind.Remove, Rule = BassName, When = OperationTiming.AfterSplit }));

        var (_, original, whole, parts) = Run(settings);

        Assert.Equal(parts, whole);
        Assert.Equal(original.Where(note => note.Track == LeadName), whole);
    }

    [Fact]
    public void WholeSong_WithAnAfterSplitRenameOperation_HasTheNewTrackNameAndTheSameNotes()
    {
        var settings = Settings(change => change.Tracks.Operations.Add(new TrackOperationSettings
        {
            Kind = TrackOperationKind.Rename,
            Rule = "Guitars",
            ReplaceText = LeadName,
            WithText = "Solo",
            When = OperationTiming.AfterSplit,
        }));

        var (_, original, whole, parts) = Run(settings);

        Assert.Equal(parts, whole);
        Assert.Equal(["Bass", "Solo"], whole.Select(note => note.Track).Distinct().Order());
        var renamed = original.Select(note => note.Track == LeadName ? note with { Track = "Solo" } : note);
        Assert.Equal(MidiNotes.Sorted(renamed), whole);
    }
}
