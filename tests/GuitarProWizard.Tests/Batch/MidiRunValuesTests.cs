using System.IO.Compression;
using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Tests.Batch;

/// <summary>A run from a MIDI song keeps how loud each note is, when it starts and how long it sounds, in every file it writes.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MidiRunValuesTests : IDisposable
{
    private const int Quarter = 480;

    // alphaTab counts 960 ticks to the quarter note, twice as many as the source file.
    private const int SongTicksPerMidiTick = 2;
    private const int BarTicks = 4 * Quarter * SongTicksPerMidiTick;
    private const int BarCount = 3;

    // Every guitar note is higher than this and every bass note lower, in all runs.
    private const int LowestGuitarPitch = 50;

    private readonly record struct Hit(long Time, long Length, int Pitch, int Velocity);

    private readonly TempFolder temp = new("midivalues");

    public void Dispose() => temp.Dispose();

    // A chord, a note held over the first bar line, late starts and short lengths, each note with its own loudness.
    private static readonly Hit[] Guitar =
    [
        new(7, 470, 52, 50),
        new(Quarter + 7, 470, 55, 100),
        new((2 * Quarter) + 7, 470, 57, 70),
        new((2 * Quarter) + 7, 470, 60, 80),
        new(3 * Quarter, 2 * Quarter, 59, 90),
        new((5 * Quarter) + 7, 470, 62, 41),
        new((6 * Quarter) + 7, 470, 64, 42),
        new((7 * Quarter) + 7, 470, 65, 43),
        new((8 * Quarter) + 7, 470, 64, 44),
        new((9 * Quarter) + 7, 470, 62, 45),
        new((10 * Quarter) + 7, 470, 60, 46),
        new((11 * Quarter) + 7, 470, 59, 47),
    ];

    private static readonly Hit[] Bass =
        [.. Enumerable.Range(0, BarCount * 4).Select(number => new Hit((number * Quarter) + 11, 460, 28 + number, 110 - (number * 5)))];

    private static TrackChunk ChunkOf(string name, int channel, int program, Hit[] hits)
    {
        var chunk = hits.Select(hit => new Melanchall.DryWetMidi.Interaction.Note((SevenBitNumber)hit.Pitch, hit.Length, hit.Time)
        {
            Velocity = (SevenBitNumber)hit.Velocity,
            Channel = (FourBitNumber)channel,
        }).ToTrackChunk();
        chunk.Events.Insert(0, new SequenceTrackNameEvent(name));
        chunk.Events.Insert(1, new ProgramChangeEvent((SevenBitNumber)program) { Channel = (FourBitNumber)channel });
        return chunk;
    }

    private static List<Hit> Expected(IEnumerable<Hit> source, int semitones = 0) =>
        [.. source.Select(hit => new Hit(hit.Time * SongTicksPerMidiTick, hit.Length * SongTicksPerMidiTick, hit.Pitch + semitones, hit.Velocity))
            .OrderBy(hit => hit.Time).ThenBy(hit => hit.Pitch)];

    private static List<Hit> Written(string path) =>
        [.. MidiFile.Read(path).GetNotes().Select(note => new Hit(note.Time, note.Length, note.NoteNumber, note.Velocity))
            .OrderBy(hit => hit.Time).ThenBy(hit => hit.Pitch)];

    private async Task<List<string>> Run(Action<WizardSettings> change)
    {
        var settings = BuiltInPresets.Create("Whole songs, one file per track");
        settings.Input.InputFolder = Path.Combine(temp.Path, "in");
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        change(settings);
        Directory.CreateDirectory(settings.Input.InputFolder);
        var file = new MidiFile(ChunkOf("Guitar", 0, 25, Guitar), ChunkOf("Bass", 1, 33, Bass)) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) };
        file.Write(Path.Combine(settings.Input.InputFolder, "band.mid"));

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        Assert.Equal(FileStatus.Success, result.Files.Single().Status);
        return [.. result.Files.Single().Parts.SelectMany(part => part.Outputs)];
    }

    private static List<Hit> WholeSong(List<string> outputs) => Written(Assert.Single(outputs, path => path.EndsWith(".mid", StringComparison.Ordinal)));

    [Fact]
    public async Task OneFilePerTrack_EveryMidiFileKeepsTheValues_AndNoGuitarProFileGetsTheExtraEntry()
    {
        var outputs = await Run(_ => { });

        var written = outputs.Where(path => path.EndsWith(".mid", StringComparison.Ordinal)).Select(Written).OrderBy(hits => hits[0].Pitch).ToList();
        Assert.Equal(2, written.Count);
        Assert.Equal(Expected(Bass), written[0]);
        Assert.Equal(Expected(Guitar), written[1]);
        foreach (string path in outputs.Where(path => path.EndsWith(".gp", StringComparison.Ordinal)))
        {
            using var zip = ZipFile.OpenRead(path);
            Assert.Null(zip.GetEntry(NotePerformanceEntry.EntryName));
        }
    }

    [Fact]
    public async Task ATransposedRun_KeepsTheValues()
    {
        var outputs = await Run(settings =>
        {
            settings.Tracks.OutputFiles = OutputFilesMode.AllTogether;
            settings.Pitch.Mode = TransposeMode.BySemitones;
            settings.Pitch.Semitones = 2;
        });

        Assert.Equal(Expected(Guitar.Concat(Bass), 2), WholeSong(outputs));
    }

    [Fact]
    public async Task TheSpeedUpFile_KeepsTheValuesInEveryRound()
    {
        var outputs = await Run(settings =>
        {
            settings.Tracks.OutputFiles = OutputFilesMode.AllTogether;
            settings.Practice.Speeds = "50, 100";
            settings.Practice.SpeedUpFile = true;
        });

        var rounds = Written(Assert.Single(outputs, path => path.EndsWith("(speed-up).mid", StringComparison.Ordinal)));

        var once = Expected(Guitar.Concat(Bass));
        Assert.Equal(once.Concat(once.Select(hit => hit with { Time = hit.Time + (BarCount * BarTicks) })), rounds);
    }

    [Fact]
    public async Task ASplitByPitchRule_KeepsTheValues()
    {
        var outputs = await Run(settings =>
        {
            settings.Tracks.OutputFiles = OutputFilesMode.AllTogether;
            settings.Tracks.Operations.Add(new TrackOperationSettings { Kind = TrackOperationKind.SplitByPitch, Rule = "#1", SplitNote = "A3" });
        });

        Assert.Equal(Expected(Guitar.Concat(Bass)), WholeSong(outputs));
    }

    [Fact]
    public async Task ARemovedTrack_TheOtherTrackKeepsItsOwnValues()
    {
        var outputs = await Run(settings =>
        {
            settings.Tracks.OutputFiles = OutputFilesMode.AllTogether;
            settings.Tracks.Operations.Add(new TrackOperationSettings { Kind = TrackOperationKind.Remove, Rule = "#1" });
        });

        Assert.Equal(Expected(Bass), WholeSong(outputs));
    }

    // MIDI import makes no grace notes or repeat signs, so this song gets its values by hand.
    private static Score SongWithGraceChordTieAndRepeat()
    {
        var song = TestSongs.FromAlphaTex("\\title \"G\" . \\ro :4 5.6{gr} 7.6 (0.6 2.5) 3.5 5.4 | -.4 2.3 (5.2 5.1) r \\rc 2 |");
        var notes = ScoreFacts.AllNotes(song).ToList();
        for (int index = 0; index < notes.Count; index++)
        {
            NotePerformances.Set(notes[index], new NotePerformance(Velocity: 20 + index, OffsetTicks: index, LengthTicks: 100 + index));
        }

        return song;
    }

    private static List<(int Pitch, int? Velocity, int Offset, int? Length)> ValuesOf(Score score) =>
        [.. ScoreFacts.AllNotes(score).Select(note =>
        {
            var values = NotePerformances.Get(note);
            return ((int)note.RealValue, values?.Velocity, values?.OffsetTicks ?? 0, values?.LengthTicks);
        })];

    [Fact]
    public void ASnapshotAndADeepCopy_GiveEveryNoteItsOwnValues()
    {
        var song = SongWithGraceChordTieAndRepeat();

        var snapshot = ScoreSource.SnapshotOf(song).LoadFresh();

        Assert.Equal(ValuesOf(song), ValuesOf(snapshot));
        Assert.Equal(ValuesOf(song), ValuesOf(ScoreCopier.DeepCopy(song)));
        Assert.Equal(ValuesOf(song), ValuesOf(ScoreCopier.DeepCopy(snapshot)));
    }

    [Fact]
    public void RepeatsWrittenOut_UseEveryBarTwice_AndBothPassesKeepTheValues()
    {
        var song = SongWithGraceChordTieAndRepeat();
        var once = ValuesOf(song);

        var written = RepeatWriter.WriteOut(new BarPool(ScoreSource.SnapshotOf(song)));

        Assert.Equal(once.Concat(once), ValuesOf(written.Score));
        Assert.Equal(once.Concat(once), ValuesOf(written.Source.LoadFresh()));
    }
}
