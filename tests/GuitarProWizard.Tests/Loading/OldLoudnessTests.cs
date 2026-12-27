using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Loading;

/// <summary>The loudness an old Guitar Pro file gives each note: the beat gets the most frequent one, every other note an exact velocity.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class OldLoudnessTests : IDisposable
{
    private const byte DrumFlag = 0x01;
    private const byte Tied = 2;
    private const byte Kick = 36;
    private const byte HiHat = 42;

    // The loudness values of the file: 1 is ppp, 8 is fff.
    private const byte Piano = 3;
    private const byte MezzoForte = 5;
    private const byte Forte = 6;
    private const byte Fortissimo = 7;

    private readonly TempFolder temp = new("oldloudness");

    public void Dispose() => temp.Dispose();

    private static TestNote Loud(int line, byte fret, byte loudness) => new(line, fret) { Loudness = loudness };

    private static byte[] Song(params TestNote[] notes) => new OldSongBuilder().Build([[new TestBeat { Notes = notes }]]);

    private static byte[] DrumSong(byte kick, byte hiHat) =>
        new OldSongBuilder { Tracks = [new TestTrack("Drums", DrumFlag) { Channel = 10 }] }
            .Build([[new TestBeat { Notes = [Loud(6, Kick, kick), Loud(3, HiHat, hiHat)] }]]);

    private static Beat BeatAt(Score score, int beat) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat];

    private static List<int?> Exact(Beat beat) => [.. beat.Notes.OrderBy(note => note.String).Select(note => NotePerformances.Get(note)?.Velocity)];

    private static List<int> MidiVelocities(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().Select(note => (int)note.Velocity).Order()];

    /// <summary>The song saved as a Guitar Pro file, which rounds the exact values, and opened again.</summary>
    private Score Saved(Score score)
    {
        string path = Path.Combine(temp.Path, "saved.gp");
        Assert.Equal("", VelocityTestSong.SaveAs(score, path, out _));
        return ScoreReader.LoadFile(path);
    }

    [Fact]
    public void AKickAtFortissimoAndAHiHatAtPiano_KeepTheirOwnLoudness()
    {
        var score = ScoreReader.Load(DrumSong(Fortissimo, Piano));

        Assert.Equal(DynamicValue.FF, BeatAt(score, 0).Dynamics);
        Assert.Equal([47, 111], MidiVelocities(score));
    }

    [Fact]
    public void AChordWithEqualValues_GetsNoExactValues()
    {
        var beat = BeatAt(ScoreReader.Load(Song(Loud(1, 0, MezzoForte), Loud(2, 2, MezzoForte))), 0);

        Assert.Equal(DynamicValue.MF, beat.Dynamics);
        Assert.Equal([null, null], Exact(beat));
    }

    [Fact]
    public void ThreeNotesAtForteAndOneAtPiano_AreSavedAsForte_WithOneNoteNamed()
    {
        var score = ScoreReader.Load(Song(Loud(1, 0, Forte), Loud(2, 2, Forte), Loud(3, 2, Piano), Loud(4, 0, Forte)));

        Assert.Equal([null, null, 47, null], Exact(BeatAt(score, 0)));
        Assert.Contains("velocity became dynamics (1 note)", NotePerformances.RoundingWarning(score), StringComparison.Ordinal);
        Assert.Equal(DynamicValue.F, BeatAt(Saved(score), 0).Dynamics);
    }

    [Theory]
    [InlineData(95, 47, DynamicValue.F)]
    [InlineData(110, 40, DynamicValue.FF)]
    public void WhenHalfTheNotesHaveAValue_TheLoudestNoteDecidesTheSavedMark(int first, int second, DynamicValue mark)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 (5.6 5.5) r r r |");
        var notes = BeatAt(score, 0).Notes;
        NotePerformances.Set(notes[1], new NotePerformance(Velocity: second));
        if (first != 95)
        {
            NotePerformances.Set(notes[0], new NotePerformance(Velocity: first));
        }

        Assert.Equal(mark, BeatAt(Saved(score), 0).Dynamics);
    }

    [Fact]
    public void AnAccentAGhostAndAHammerOn_GetTheStepsAlphaTabAdds()
    {
        byte[] bytes = new OldSongBuilder().Build(
        [[
            new TestBeat { Notes = [Loud(1, 0, MezzoForte), Loud(3, 2, MezzoForte), Loud(4, 2, Piano) with { HasAccent = true }] },
            new TestBeat { Notes = [Loud(1, 0, MezzoForte), Loud(3, 2, MezzoForte), Loud(4, 2, Piano) with { IsGhost = true }] },
            new TestBeat { Notes = [Loud(2, 5, MezzoForte) with { IsHammerOn = true }] },
            new TestBeat { Notes = [Loud(1, 0, MezzoForte), Loud(2, 7, Piano), Loud(3, 2, MezzoForte)] },
        ]]);

        var score = ScoreReader.Load(bytes);

        Assert.Equal([null, null, 63], Exact(BeatAt(score, 0)));
        Assert.Equal([null, null, 31], Exact(BeatAt(score, 1)));
        Assert.Equal([null, 31, null], Exact(BeatAt(score, 3)));
    }

    [Fact]
    public void AHeldNote_GetsNoValue_AndDoesNotCountForTheMark()
    {
        byte[] bytes = new OldSongBuilder().Build(
        [[
            new TestBeat { Notes = [Loud(1, 0, Forte)] },
            new TestBeat { Notes = [Loud(1, 0, Piano) with { Kind = Tied }, Loud(2, 2, Forte)] },
        ]]);

        var beat = BeatAt(ScoreReader.Load(bytes), 1);

        Assert.Equal(DynamicValue.F, beat.Dynamics);
        Assert.Equal([null, null], Exact(beat));
    }

    [Fact]
    public void ASongFromAGuitarProSevenFile_GetsNoValues()
    {
        var score = TestSongs.RoundTrip(TestSongs.FromAlphaTex("\\title \"T\" . :4 (5.6 5.5) r r r |"));

        Assert.Equal([null, null], Exact(BeatAt(score, 0)));
    }

    [Fact]
    public void DynamicsLeftOut_TakesTheLoudnessOfTheFileAway_AndKeepsValuesFromElsewhere()
    {
        var score = ScoreReader.Load(Song(Loud(1, 0, Forte), Loud(2, 2, Forte), Loud(3, 2, Piano)));
        Note other = BeatAt(score, 0).Notes.First(note => !NotePerformances.Has(note));
        NotePerformances.Set(other, new NotePerformance(Velocity: 20));

        OptionalContentFilter.Apply(score, new KeepSettings { Dynamics = false });

        Assert.Equal([20], BeatAt(score, 0).Notes.Select(note => NotePerformances.Get(note)?.Velocity).OfType<int>());
    }

    [Fact]
    public void ACopyOfTheChangedSong_KeepsTheValuesAndTheMarkOfTheBeat()
    {
        var score = ScoreReader.Load(Song(Loud(1, 0, Piano), Loud(2, 2, Piano), Loud(3, 2, Forte), Loud(4, 0, Fortissimo)));
        ScoreCopier.ForgetSourceBytes(score);

        var copy = ScoreCopier.DeepCopy(score);

        Assert.Equal(DynamicValue.P, BeatAt(copy, 0).Dynamics);
        Assert.Equal(Exact(BeatAt(score, 0)), Exact(BeatAt(copy, 0)));
    }

    private async Task<FileReport> Run(string preset, Action<WizardSettings> change)
    {
        var settings = BuiltInPresets.Create(preset);
        settings.Input.InputFolder = Path.Combine(temp.Path, "in");
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        settings.Output.Format = OutputFormat.GuitarProAndMidi;
        change(settings);
        Directory.CreateDirectory(settings.Input.InputFolder);
        byte[] bytes = new OldSongBuilder().Build([[new TestBeat { Notes = [Loud(1, 0, Fortissimo), Loud(2, 2, Piano)] }]]);
        File.WriteAllBytes(Path.Combine(settings.Input.InputFolder, "band.gp5"), bytes);

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        return result.Files.Single();
    }

    private static List<int> VelocitiesOfTheMidiFile(FileReport report)
    {
        string path = report.Parts.SelectMany(part => part.Outputs).Single(output => output.EndsWith(".mid", StringComparison.Ordinal));
        return [.. MidiFile.Read(path).GetNotes().Select(note => (int)note.Velocity).Order()];
    }

    [Fact]
    public async Task ConvertOnly_GivesAPlainDoneWithOneInformationNote_AndTheExactValuesInTheMidiFile()
    {
        var report = await Run(BuiltInPresets.ConvertOnlyPresetName, _ => { });

        Assert.Equal(FileStatus.Success, report.Status);
        Assert.StartsWith(InformationNote.OwnLoudnessStart, Assert.Single(report.Warnings), StringComparison.Ordinal);
        Assert.Equal([47, 111], VelocitiesOfTheMidiFile(report));
    }

    [Fact]
    public async Task OneFilePerTrackAndATransposedRun_KeepTheValues()
    {
        var report = await Run(BuiltInPresets.ConvertOnlyPresetName, settings =>
        {
            settings.Tracks.OutputFiles = OutputFilesMode.OnePerTrack;
            settings.Pitch.Mode = TransposeMode.BySemitones;
            settings.Pitch.Semitones = 2;
        });

        Assert.Equal([47, 111], VelocitiesOfTheMidiFile(report));
    }
    private const int LowestLine = 1;

    private static TestBeat Struck(byte loudness) => new() { Notes = [Loud(LowestLine, 3, loudness)] };

    private static List<DynamicValue> BeatLoudness(Score score, int voice = 0) =>
        [.. score.Tracks[0].Staves[0].Bars[0].Voices[voice].Beats.Select(beat => beat.Dynamics)];

    private static BeatPosition Place(int beat) => new(0, 0, 0, 0, beat);

    [Theory]
    [InlineData(300)]
    [InlineData(406)]
    [InlineData(510)]
    public void ANoteTypedOnARestBetweenMezzoForteNotes_IsMezzoForte(int version)
    {
        var score = ScoreReader.Load(new OldSongBuilder { Version = version }.Build([[Struck(MezzoForte), new TestBeat(), Struck(MezzoForte), Struck(MezzoForte)]]));

        var result = new SetFretCommand(Place(1), LowestLine, 5).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.All(BeatLoudness(score), loudness => Assert.Equal(DynamicValue.MF, loudness));
    }

    [Fact]
    public void PianissimoOnTheFirstNote_ReachesTheNotesBehindTheRest()
    {
        var score = ScoreReader.Load(new OldSongBuilder().Build([[Struck(MezzoForte), new TestBeat(), Struck(MezzoForte), Struck(MezzoForte)]]));

        var result = new DynamicCommand([new SelectedItem(Place(0), null)], DynamicValue.PP).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(DynamicValue.PP, BeatAt(score, 2).Dynamics);
        Assert.Equal(DynamicValue.PP, BeatAt(score, 3).Dynamics);
    }

    [Fact]
    public void NoneBehindARest_TakesTheLoudnessOfTheNoteBefore()
    {
        var score = ScoreReader.Load(new OldSongBuilder().Build([[Struck(MezzoForte), new TestBeat(), Struck(Fortissimo)]]));

        var result = new DynamicCommand([new SelectedItem(Place(2), null)], null).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(DynamicValue.MF, BeatAt(score, 2).Dynamics);
    }

    [Fact]
    public void RestsAtTheStartAndInASecondVoice_TakeTheLoudnessOfTheirOwnVoice()
    {
        var builder = new OldSongBuilder { SecondVoice = [new TestBeat(), Struck(MezzoForte)] };

        var score = ScoreReader.Load(builder.Build([[new TestBeat(), Struck(Piano), new TestBeat(), new TestBeat()]]));

        Assert.All(BeatLoudness(score), loudness => Assert.Equal(DynamicValue.P, loudness));
        Assert.All(BeatLoudness(score, voice: 1), loudness => Assert.Equal(DynamicValue.MF, loudness));
    }

    [Fact]
    public void TheLoudnessOfRests_ChangesNeitherTheNotesNorTheMidiFile()
    {
        var score = ScoreReader.Load(new OldSongBuilder().Build([[Struck(Piano), new TestBeat(), Struck(Fortissimo), new TestBeat()]]));
        byte[] opened = MidiWriter.ToBytes(score);

        BeatAt(score, 1).Dynamics = DynamicValue.F;
        BeatAt(score, 3).Dynamics = DynamicValue.F;

        Assert.Equal(opened, MidiWriter.ToBytes(score));
        Assert.Equal(DynamicValue.P, BeatAt(score, 0).Dynamics);
        Assert.Equal(DynamicValue.FF, BeatAt(score, 2).Dynamics);
    }

    [Fact]
    public void ASongAtForteThroughout_StaysAsItIs()
    {
        var score = ScoreReader.Load(new OldSongBuilder().Build([[new TestBeat(), Struck(Forte), new TestBeat(), Struck(Forte)]]));

        Assert.All(BeatLoudness(score), loudness => Assert.Equal(DynamicValue.F, loudness));
    }

    [Fact]
    public void ARestOfAGuitarProSevenFile_KeepsWhatItsFileSays()
    {
        var made = TestSongs.FromAlphaTex("\\title \"T\" . :4 3.6{dy mf} r 3.6{dy mf} 3.6{dy mf} |");
        made.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Dynamics = DynamicValue.PPP;

        var score = TestSongs.RoundTrip(made);

        Assert.Equal(DynamicValue.PPP, BeatAt(score, 1).Dynamics);
    }

}
