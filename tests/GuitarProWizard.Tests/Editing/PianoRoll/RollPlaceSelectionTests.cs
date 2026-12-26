using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>Notes chosen for a stretch of time count from their written place when they sound a little early (SS-QB5-C11-B02).</summary>
public class RollPlaceSelectionTests
{
    private const int Quarter = 960;
    private const int BarTicks = 3840;
    private const int Kick = 36;
    private const int Snare = 38;
    private const int ShortHit = 5;
    private static readonly RollTimeRange SecondBar = new(BarTicks, 2 * BarTicks);

    // A kick on the first beat of each of three bars; a snare on the second beat.
    private const string Song = "\\track \"Drums\" \\instrument percussion :4 36 38 r r | 36 38 r r | 36 38 r r | \\track \"Keys\" \\instrument piano \\tuning piano :4 c4 r r r | d4 r r r | e4 r r r |";

    private static RollSaveRig SongWithKicksAt(int offset, int? length)
    {
        var rig = new RollSaveRig(Song);
        foreach (var bar in rig.Score.Tracks[0].Staves[0].Bars)
        {
            NotePerformances.Set(bar.Voices[0].Beats[0].Notes[0], new NotePerformance(OffsetTicks: offset, LengthTicks: length));
        }

        return rig;
    }

    private static List<long> WrittenStarts(RollModel model, IEnumerable<SelectedItem> items) =>
        [.. items.Select(item => model.Find(item)!).Where(note => note.Pitch == Kick).Select(note => note.WrittenStart)];

    private static byte[] Export(RollSaveRig rig, RollMidiExportTracks tracks, IReadOnlyList<SelectedItem> selection, RollTimeRange? time)
    {
        var range = time is null ? RollMidiExportRange.SelectedNotes : RollMidiExportRange.TimeSelection;
        var part = RollMidiExport.Build(rig.Score, selection, time, 0, new RollMidiExportOptions(range, tracks, false), out string problem);
        Assert.True(part is not null, problem);
        string path = Path.Combine(rig.FolderPath, "stretch.mid");
        Assert.Equal("", RollSaveRig.Saver().Save(part!, path));
        return File.ReadAllBytes(path);
    }

    [Theory]
    [InlineData(-10, null)]
    [InlineData(10, null)]
    [InlineData(-10, ShortHit)]
    [InlineData(10, ShortHit)]
    public void ABarHoldsItsOwnKickAndNotTheNextOne(int offset, int? length)
    {
        using var rig = SongWithKicksAt(offset, length);
        var model = rig.Model();

        var byRuler = RollSelectionExtras.NotesOfBarAt(model, BarTicks + Quarter);
        var byTime = RollLoopRules.NotesIn(model, SecondBar);

        Assert.Equal([BarTicks], WrittenStarts(model, byRuler));
        Assert.Equal([BarTicks], WrittenStarts(model, byTime));
        Assert.Equal(2, byTime.Count);
    }

    [Theory]
    [InlineData(RollMidiExportTracks.ActiveTrack, -10, null)]
    [InlineData(RollMidiExportTracks.AllTracks, -10, null)]
    [InlineData(RollMidiExportTracks.ActiveTrack, -10, ShortHit)]
    [InlineData(RollMidiExportTracks.AllTracks, 10, ShortHit)]
    public void TheExportOfABar_HoldsOneKickAndNothingOfTheNextBar(RollMidiExportTracks tracks, int offset, int? length)
    {
        using var rig = SongWithKicksAt(offset, length);

        byte[] midi = Export(rig, tracks, [], SecondBar);

        var notes = RollSaveRig.MidiNotes(midi);
        Assert.Single(notes, note => note.Pitch == Kick);
        Assert.Single(notes, note => note.Pitch == Snare);
        Assert.All(notes, note => Assert.True(note.Time < 2 * Quarter, $"{note.Pitch} at {note.Time}"));
        Assert.Equal(tracks == RollMidiExportTracks.AllTracks, notes.Any(note => note.Pitch == 62));
    }

    [Theory]
    [InlineData(-10)]
    [InlineData(10)]
    public void TheExportOfTheSelectedNotesOfAllTracks_TakesTheWrittenBeatOfTheOtherTracks(int offset)
    {
        using var rig = SongWithKicksAt(offset, null);
        var chosen = RollSelectionExtras.NotesOfBarAt(rig.Model(), BarTicks);

        byte[] midi = Export(rig, RollMidiExportTracks.AllTracks, chosen, null);

        var notes = RollSaveRig.MidiNotes(midi);
        Assert.Single(notes, note => note.Pitch == 62);
        Assert.Single(notes, note => note.Pitch == Kick);
    }

    [Fact]
    public void TheFirstKickOfTheSongSoundingEarly_IsInBarOne()
    {
        using var rig = SongWithKicksAt(-10, null);
        var model = rig.Model();

        var chosen = RollSelectionExtras.NotesOfBarAt(model, 0);

        Assert.Equal([0L], WrittenStarts(model, chosen));
    }

    [Fact]
    public void ASwungEighth_IsChosenWhereItIsDrawn()
    {
        using var rig = new RollSaveRig(":8 0.6 2.6 r r r r r r |");
        NotePerformances.Set(rig.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0], new NotePerformance(OffsetTicks: 240));
        var model = rig.Model();

        Assert.Single(RollLoopRules.NotesIn(model, new RollTimeRange(720, 960)));
        Assert.Empty(RollLoopRules.NotesIn(model, new RollTimeRange(480, 720)));
    }
}
