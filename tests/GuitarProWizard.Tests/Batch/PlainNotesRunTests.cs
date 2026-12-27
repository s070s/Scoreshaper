using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>Runs with playing techniques switched off: the harmonics go, the pitches stay.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class PlainNotesRunTests : IDisposable
{
    private const string PlainNotesPreset = "Whole songs, plain notes only";

    private readonly TempFolder temp = new("plain-notes");

    public void Dispose() => temp.Dispose();

    private async Task<FileReport> Run(string bar, Action<WizardSettings> change)
    {
        var settings = BuiltInPresets.Create(PlainNotesPreset);
        settings.Input.InputFolder = Path.Combine(temp.Path, "in");
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        settings.Output.Format = OutputFormat.GuitarPro;
        change(settings);
        Directory.CreateDirectory(settings.Input.InputFolder);
        File.WriteAllBytes(Path.Combine(settings.Input.InputFolder, "song.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex($"\\title \"T\" . {bar} |")));
        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);
        return result.Files.Single();
    }

    private static List<Note> Written(FileReport report) => ScoreReader.LoadFile(report.Parts.Single().Outputs.Single())
        .Tracks[0].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes).ToList();

    [Fact]
    public async Task ThePreset_KeepsTheSoundingPitchOfEveryNaturalHarmonic()
    {
        var report = await Run(":4 5.6{nh} 7.6{nh} 4.6{nh} 12.6{nh}", _ => { });

        Assert.Equal(FileStatus.Success, report.Status);
        Assert.Equal([64, 59, 68, 52], Written(report).Select(note => (int)note.RealValue));
        Assert.All(Written(report), note => Assert.False(note.IsHarmonic));
    }

    [Fact]
    public async Task AHarmonicWithoutAPlace_IsKeptAndSaidOnce_AlsoWithTwoFiles()
    {
        var report = await Run(":4 (0.1 0.2 0.3 0.4 0.5 4.6{nh}) r r r", settings => settings.Output.Format = OutputFormat.GuitarProAndMidi);

        var outputs = report.Parts.Single().Outputs;
        Assert.Equal(2, outputs.Count);
        Assert.Single(report.Warnings, "1 natural harmonic has no plain note with the same pitch and was kept.");
        var kept = ScoreReader.LoadFile(outputs[0]).Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes.Single(note => note.IsHarmonic);
        Assert.Equal(68, (int)kept.RealValue);
    }

    [Theory]
    [InlineData(0, 59)]
    [InlineData(-2, 57)]
    public async Task ADStandardRun_WritesTheHarmonicAsAPlainNote(int semitones, int pitch)
    {
        var report = await Run(":4 7.6{nh} r r r", settings =>
        {
            settings.Pitch.Mode = semitones == 0 ? TransposeMode.Off : TransposeMode.BySemitones;
            settings.Pitch.Semitones = semitones;
            settings.Pitch.Retune = RetuneTarget.DStandard;
        });

        var note = Written(report).Single();
        Assert.Equal((pitch, false), ((int)note.RealValue, note.IsHarmonic));
    }

    [Theory]
    [InlineData(false, FileStatus.Success)]
    [InlineData(true, FileStatus.Failed)]
    public async Task ATrillToTheLastFret_StopsAMoveOnlyWhileTechniquesStay(bool keepsTechniques, FileStatus status)
    {
        var report = await Run(":4 0.1{tr 24 16} r r r", settings =>
        {
            settings.Keep.PlayingTechniques = keepsTechniques;
            settings.Pitch.Mode = TransposeMode.BySemitones;
            settings.Pitch.Semitones = 2;
        });

        Assert.Equal(status, report.Status);
    }

    [Fact]
    public async Task WithTechniquesKept_AHarmonicStaysAsItIs()
    {
        var report = await Run(":4 7.6{nh} r r r", settings => settings.Keep.PlayingTechniques = true);

        var note = Written(report).Single();
        Assert.Equal((59, 7, HarmonicType.Natural), ((int)note.RealValue, (int)note.Fret, note.HarmonicType));
    }
}
