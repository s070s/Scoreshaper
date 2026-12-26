using System.IO.Compression;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The volume and pan changes inside a song stay in every copy of it, though a Guitar Pro file cannot hold them.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class SongLevelChangesTests : IDisposable
{
    private const int VolumeController = 7;
    private const int PanController = 10;

    private readonly TempFolder folder = new("levels");

    public void Dispose() => folder.Dispose();

    // Volume 13, a change to 8 in bar 3 and a pan change in bar 4 on the first track.
    private static Score Song()
    {
        var score = TestSongs.FromAlphaTex("\\track \"Guitar\" :4 1.6 2.6 3.6 4.6 | 1.6 2.6 3.6 4.6 | 1.6 2.6 3.6 4.6 | 1.6 2.6 3.6 4.6 | "
            + "\\track \"Bass\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |");
        var guitar = score.Tracks[0];
        guitar.PlaybackInfo.Volume = 13;
        var bars = guitar.Staves[0].Bars;
        bars[2].Voices[0].Beats[0].Automations.Add(new Automation { Type = AutomationType.Volume, Value = 8 });
        bars[3].Voices[0].Beats[1].Automations.Add(new Automation { Type = AutomationType.Balance, Value = 3 });
        return score;
    }

    /// <summary>Every volume and pan controller of the first track's channel in the song's MIDI, with its tick.</summary>
    private static List<(long Time, int Controller, int Value)> Levels(Score score) =>
        Levels(MidiWriter.ToBytes(score), (int)score.Tracks[0].PlaybackInfo.PrimaryChannel);

    private static List<(long Time, int Controller, int Value)> Levels(byte[] midi, int channel)
    {
        using var stream = new MemoryStream(midi);
        return MidiFile.Read(stream).GetTimedEvents()
            .Where(timed => timed.Event is ControlChangeEvent change && change.Channel == channel
                && (int)change.ControlNumber is VolumeController or PanController)
            .Select(timed => (timed.Time, (int)((ControlChangeEvent)timed.Event).ControlNumber, (int)((ControlChangeEvent)timed.Event).ControlValue))
            .ToList();
    }

    [Fact]
    public void APart_HasTheSameVolumeAndPanAsTheWholeSong()
    {
        var score = Song();
        Assert.Equal("", SongParts.Add(score, "Guitar", out var part));
        Assert.Equal("", SongParts.SetTrack(part!, score.Tracks[1], false));
        var saver = new SongSaver(path => "", _ => true, null, false);

        var result = EditorExport.Run(score, [], new ExportRequest(ExportFormat.Midi, folder.Path, "Levels", [part]), new SheetSettings(), saver);

        Assert.Equal("", result.Problem);
        byte[] partFile = File.ReadAllBytes(Assert.Single(result.Files));
        Assert.Equal(Levels(score), Levels(partFile, (int)score.Tracks[0].PlaybackInfo.PrimaryChannel));
    }

    [Fact]
    public void SelectionNewPartAndCopies_KeepTheChanges()
    {
        var score = Song();
        var selection = new Selection();
        selection.SelectBars(score, 0, 1, 0, 3);

        var newPart = NewPart.Build(score, selection.Items, out string problem);

        Assert.Equal("", problem);
        Assert.Equal(Levels(score), Levels(newPart!));
        Assert.Equal(Levels(score), Levels(ScoreCopier.DeepCopy(score)));
        Assert.Equal(Levels(score), Levels(ScoreSource.SnapshotOf(score).LoadFresh()));
    }

    [Fact]
    public void EveryRoundOfTheSpeedUp_HasTheChanges()
    {
        var score = Song();
        var pool = new BarPool(ScoreSource.SnapshotOf(score));

        var built = ScoreBuilder.Build(pool, [0, 1, 2, 3, 0, 1, 2, 3], [0, 1], new WizardSettings().Keep, isSpeedUp: true);

        var bars = built.Score.Tracks[0].Staves[0].Bars;
        foreach (int round in new[] { 0, 4 })
        {
            Assert.Contains(bars[round + 2].Voices[0].Beats[0].Automations, change => change.Type == AutomationType.Volume && change.Value == 8);
            Assert.Contains(bars[round + 3].Voices[0].Beats[1].Automations, change => change.Type == AutomationType.Balance && change.Value == 3);
        }
    }

    [Fact]
    public void ARestoredBackup_HasTheChanges()
    {
        var score = Song();
        var copy = EditorBackups.MakeCopy(score);
        string path = Path.Combine(folder.Path, "backup.gp");
        File.WriteAllBytes(path, copy.Bytes!);
        var restored = ScoreReader.Load(copy.Bytes!);

        NotePerformanceEntry.ApplyTo(path, restored);

        Assert.Equal(Levels(score), Levels(restored));
    }

    [Fact]
    public void AnEntryWithoutTheList_StillOpens()
    {
        var score = Song();
        byte[] bytes = GuitarProWriter.ToBytes(score);
        string path = Path.Combine(folder.Path, "old.gp");
        File.WriteAllBytes(path, bytes);
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            using var writer = new StreamWriter(zip.CreateEntry(NotePerformanceEntry.EntryName).Open());
            writer.Write($"{{\"noteCount\":{ScoreFacts.AllNotes(score).Count()},\"notes\":[]}}");
        }

        var reopened = ScoreReader.Load(bytes);
        NotePerformanceEntry.ApplyTo(path, reopened);

        Assert.DoesNotContain(reopened.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Automations),
            change => change.Type is AutomationType.Volume or AutomationType.Balance);
    }
}
