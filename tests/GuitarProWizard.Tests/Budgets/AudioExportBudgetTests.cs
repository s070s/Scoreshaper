using System.Diagnostics;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Playback;
using MeltySynth;
using Xunit.Abstractions;

namespace GuitarProWizard.Tests.Budgets;

/// <summary>
/// Budget (E4-0250): a song of 4 minutes renders to a WAV file in under 20 seconds on this PC. The song has six tracks (guitar, bass, keys, drums, guitar, keys) of 120 bars at 120 beats a
/// minute, so the sound is as busy as a full band. The time is the render and the file write (reading the bank, about a second, is not in it).
/// </summary>
[Collection(BudgetCollection.Name)]
[Trait("Category", "Budget")]
public sealed class AudioExportBudgetTests(ITestOutputHelper output)
{
    private const double BudgetMilliseconds = 20_000;
    private const int Bars = 120;
    private const string GuitarBar = ":8 0.6 2.6 3.5 0.4 2.4 3.3 0.2 2.2";
    private const string BassBar = ":4 0.4 3.4 2.3 0.3";
    private const string KeysBar = ":4 (C4 E4 G4) (D4 F4 A4) (E4 G4 B4) (C4 E4 G4)";
    private const string DrumsBar = ":16 (36 42) 42 38 42 36 42 (38 42) 42 (36 42) 42 38 42 36 46 (38 49) 42";

    private static string Track(string name, string instrument, string bar) =>
        $"\\track \"{name}\" {instrument}{string.Join(" | ", Enumerable.Repeat(bar, Bars))} | ";

    private static string FourMinuteSong() =>
        "\\title \"Four minutes\" . \\tempo 120 . " + Track("Guitar", "", GuitarBar) + Track("Bass", "\\instrument 33 \\tuning G2 D2 A1 E1 ", BassBar)
        + Track("Keys", "\\instrument 0 ", KeysBar) + Track("Drums", "\\instrument percussion ", DrumsBar) + Track("Guitar 2", "", GuitarBar) + Track("Keys 2", "\\instrument 0 ", KeysBar);

    [BudgetFact]
    public void AFourMinuteSong_RendersToAWavFileInUnder20Seconds()
    {
        BudgetSupport.UseNormalPriority();
        SoundFont bank = SampledSynth.LoadBank(RepositoryFile.Path("release", "Sounds", "GeneralUser-GS.sf2"));
        using var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(FourMinuteSong()), "", SongPlace.New, [], []));
        using var transport = new EditorTransport(screen);
        using var folder = new TempFolder("audio-budget");
        var (start, problem) = transport.ExportStart(selectedBarsOnly: false);
        Assert.True(start is not null, problem);
        string path = Path.Combine(folder.Path, "Four minutes.wav");

        long begun = Stopwatch.GetTimestamp();
        var result = AudioExportJob.Run(bank, [new AudioExportItem(path, start!)], null, CancellationToken.None);
        double milliseconds = Stopwatch.GetElapsedTime(begun).TotalMilliseconds;

        Assert.Equal("", result.Problem);
        double songSeconds = (start!.Sound.LengthMilliseconds + AudioRender.TailMilliseconds) / 1000;
        output.WriteLine($"Rendered {songSeconds:0.0} s of sound ({new FileInfo(path).Length / 1048576.0:0.0} MB) in {milliseconds / 1000:0.00} s");
        Assert.True(songSeconds >= 240, $"the song is only {songSeconds} s long");
        Assert.True(milliseconds < BudgetMilliseconds, $"the render took {milliseconds:0} ms; the budget is {BudgetMilliseconds:0} ms");
    }
}
