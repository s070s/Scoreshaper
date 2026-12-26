using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Tests.Batch;

/// <summary>A run from a MIDI song marks the loudness of its notes in its Guitar Pro files, says so once, and leaves the sheets and MIDI files alone.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MidiRunLoudnessTests : IDisposable
{
    private const int Quarter = 480;
    private const int Soft = 40;
    private const int Loud = 110;
    private const int Forte = 95;
    private const int BarCount = 24;
    private const string RoundedStart = "Guitar Pro cannot hold the exact MIDI values";

    private readonly TempFolder temp = new("midiloudness");

    public void Dispose() => temp.Dispose();

    private static TrackChunk ChunkOf(string name, int channel, int program, int pitch, int first, int second)
    {
        var notes = Enumerable.Range(0, BarCount * 4).Select(number => new Melanchall.DryWetMidi.Interaction.Note(
            (SevenBitNumber)(pitch + (number / 4 % 5)), Quarter, number * Quarter)
        {
            Velocity = (SevenBitNumber)(number % 2 == 0 ? first : second),
            Channel = (FourBitNumber)channel,
        });
        var chunk = notes.ToTrackChunk();
        chunk.Events.Insert(0, new SequenceTrackNameEvent(name));
        chunk.Events.Insert(1, new ProgramChangeEvent((SevenBitNumber)program) { Channel = (FourBitNumber)channel });
        return chunk;
    }

    private async Task<FileReport> Run(string folder, Action<WizardSettings> change, int first = Soft, int second = Loud)
    {
        var settings = BuiltInPresets.Create("Every 8 bars");
        settings.Input.InputFolder = Path.Combine(temp.Path, folder, "in");
        settings.Output.OutputFolder = Path.Combine(temp.Path, folder, "out");
        settings.Output.Format = OutputFormat.GuitarProAndMidi;
        settings.Tracks.OutputFiles = OutputFilesMode.OnePerTrack;
        change(settings);
        Directory.CreateDirectory(settings.Input.InputFolder);
        var file = new MidiFile(ChunkOf("Guitar", 0, 25, 52, first, second), ChunkOf("Bass", 1, 33, 30, first, second))
        {
            TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter),
        };
        file.Write(Path.Combine(settings.Input.InputFolder, "band.mid"), overwriteFile: true);

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var song = result.Files.Single();
        Assert.Equal(FileStatus.Success, song.Status);
        return song;
    }

    private static List<string> Outputs(FileReport song, string ending) =>
        [.. song.Parts.SelectMany(part => part.Outputs).Where(path => path.EndsWith(ending, StringComparison.Ordinal))];

    private static List<DynamicValue> MarksOf(string path) =>
        [.. ScoreReader.Load(File.ReadAllBytes(path)).Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars)
            .SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).Where(beat => beat.Notes.Count > 0)
            .Select(beat => beat.Dynamics).Distinct().Order()];

    private static List<int> VelocitiesOf(string path) =>
        [.. MidiFile.Read(path).GetNotes().Select(note => (int)note.Velocity).Distinct().Order()];

    private static int RoundingSentences(FileReport song) =>
        song.Warnings.Concat(song.Parts.SelectMany(part => part.Warnings)).Count(warning => warning.StartsWith(RoundedStart, StringComparison.Ordinal));

    [Fact]
    public async Task SoftAndLoudNotes_GetTwoMarksInEveryGuitarProFile_AndStayExactInMidi()
    {
        var song = await Run("marks", _ => { });

        var guitarProFiles = Outputs(song, ".gp");
        Assert.Equal(6, guitarProFiles.Count);
        Assert.All(guitarProFiles, path => Assert.Equal([DynamicValue.P, DynamicValue.FF], MarksOf(path)));
        Assert.All(Outputs(song, ".mid"), path => Assert.Equal([Soft, Loud], VelocitiesOf(path)));
        Assert.Equal(1, RoundingSentences(song));
    }

    [Fact]
    public async Task DynamicsLeftOut_GivesNoMarks_AndTheMidiStaysExact()
    {
        var song = await Run("left-out", settings => settings.Keep.Dynamics = false);

        Assert.All(Outputs(song, ".gp"), path => Assert.Equal([DynamicValue.F], MarksOf(path)));
        Assert.All(Outputs(song, ".mid"), path => Assert.Equal([Soft, Loud], VelocitiesOf(path)));
        Assert.Equal(0, RoundingSentences(song));
    }

    [Fact]
    public async Task OneLoudnessThroughout_GivesNoMarkAndNoWarning()
    {
        var song = await Run("even", _ => { }, Forte, Forte);

        Assert.All(Outputs(song, ".gp"), path => Assert.Equal([DynamicValue.F], MarksOf(path)));
        Assert.Equal(0, RoundingSentences(song));
    }

    [Fact]
    public async Task TheSheetsOfAMidiSong_HaveNoLoudnessMarks()
    {
        var marked = await Run("with", settings => settings.Sheets.MakeSheets = true);
        var plain = await Run("without", settings =>
        {
            settings.Sheets.MakeSheets = true;
            settings.Keep.Dynamics = false;
        });

        var markedSheets = Outputs(marked, ".pdf");
        var plainSheets = Outputs(plain, ".pdf");
        Assert.Equal(6, markedSheets.Count);
        Assert.All(markedSheets.Zip(plainSheets), pair => Assert.Equal(File.ReadAllBytes(pair.Second), File.ReadAllBytes(pair.First)));
    }

    private static Score SongWithOneSofterNote()
    {
        var score = TestSongs.FromAlphaTex(":4 (5.6 5.5) 7.6 5.6 7.6 |");
        var softer = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        NotePerformances.Set(softer, new NotePerformance(Velocity: Soft));
        return score;
    }

    private static List<DynamicValue> MarksInMemory(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Select(beat => beat.Dynamics)];

    [Fact]
    public void AGuitarProSong_WithANoteOfItsOwnLoudness_GetsAnInformationNoteAndKeepsItsMarks()
    {
        var score = SongWithOneSofterNote();

        string note = NotePerformanceRounding.RunSentence(score, isFromMidi: false, keepsDynamics: true);

        Assert.Equal("Guitar Pro has one loudness for all notes of a beat, so 1 note got the loudness of its beat. A MIDI file keeps it.", note);
        Assert.True(InformationNote.Is(note));
        Assert.All(MarksInMemory(score), mark => Assert.Equal(DynamicValue.F, mark));
    }

    [Fact]
    public void TheSentenceForAMidiSong_IsAWarning_AndLeavesTheSongAsItWas()
    {
        var score = SongWithOneSofterNote();

        string warning = NotePerformanceRounding.RunSentence(score, isFromMidi: true, keepsDynamics: true);

        Assert.StartsWith(RoundedStart, warning);
        Assert.False(InformationNote.Is(warning));
        Assert.All(MarksInMemory(score), mark => Assert.Equal(DynamicValue.F, mark));
    }
}
