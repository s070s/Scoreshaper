using AlphaTab.Exporter;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// The probe of SS-ED4-PROBE: one song carries the items below, is saved as .gp through the app's save path and read back;
/// every test pins what alphaTab 1.8.4 really keeps ("Kept") or drops ("Lost") so later features build only on what survives.
/// </summary>
public class WriterProbeTests
{
    private const string ProbeSong = "\\title \"Probe\" \\tempo 120 . \\track \"A\" :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | 7.6 7.6 7.6 7.6 | ";
    // The track's own values differ from the first beat's change, so it shows which of the two the file keeps.
    private const double ProbeVolume = 9;
    private const double ProbeBalance = 3;
    private const double FirstProgram = 25;
    private const double LaterProgram = 40;
    private const string BarText = "Probe text";
    private const double VolumeAutomationValue = 5;
    private const double PanAutomationValue = 12;
    private const double LaterTempo = 90;
    private const int LaterBarIndex = 1;

    private static Score Probe()
    {
        var score = TestSongs.FromAlphaTex(ProbeSong);
        var track = score.Tracks[0];
        track.PlaybackInfo.Volume = ProbeVolume;
        track.PlaybackInfo.Balance = ProbeBalance;
        track.PlaybackInfo.Program = FirstProgram;

        var bars = track.Staves[0].Bars;
        var firstBeatOfLaterBar = bars[LaterBarIndex].Voices[0].Beats[0];
        firstBeatOfLaterBar.Automations.Add(Automation.BuildInstrumentAutomation(false, 0, LaterProgram));
        firstBeatOfLaterBar.Text = BarText;

        var firstBeat = bars[0].Voices[0].Beats[0];
        firstBeat.Automations.Add(new Automation { Type = AutomationType.Volume, Value = VolumeAutomationValue, RatioPosition = 0 });
        firstBeat.Automations.Add(new Automation { Type = AutomationType.Balance, Value = PanAutomationValue, RatioPosition = 0 });

        score.MasterBars[2].TempoAutomations.Add(Automation.BuildTempoAutomation(false, 0, LaterTempo, 2));
        return score;
    }

    private static Score SavedAndReadBack()
    {
        using var folder = new TempFolder("probe");
        string target = Path.Combine(folder.Path, "probe.gp");
        var saver = new SongSaver(_ => "", _ => true, null, false);

        string message = saver.Save(Probe(), target);

        Assert.Equal("", message);
        return ScoreReader.LoadFile(target);
    }

    private static List<Automation> BeatAutomations(Score score, AutomationType type) =>
        score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Automations).Where(automation => automation.Type == type).ToList();

    [Fact]
    public void VolumeAndBalanceOfAFirstBeatChange_AreKeptAsTheTracksOwn()
    {
        var info = SavedAndReadBack().Tracks[0].PlaybackInfo;

        Assert.Equal(VolumeAutomationValue, info.Volume);
        Assert.Equal(PanAutomationValue, info.Balance);
    }

    [Fact]
    public void InstrumentChangeAtALaterBar_Kept()
    {
        var score = SavedAndReadBack();

        Assert.Equal(FirstProgram, score.Tracks[0].PlaybackInfo.Program);
        // The writer also adds the track's own instrument at the first beat (and a bank entry at the change); the change itself is in the later bar.
        var laterBar = score.Tracks[0].Staves[0].Bars[LaterBarIndex];
        var laterChanges = laterBar.Voices[0].Beats.SelectMany(beat => beat.Automations).Where(automation => automation.Type == AutomationType.Instrument).ToList();
        Assert.Equal(LaterProgram, laterChanges.Single().Value);
    }

    [Fact]
    public void TrackProgramOverdrivenGuitar_ChangedBySoundTable()
    {
        // The writer stores a track's instrument through its sound table: program 29 (overdriven guitar) comes back as 25 (steel guitar).
        var track = Probe().Tracks[0];
        track.PlaybackInfo.Program = 29;
        var score = track.Score;

        using var folder = new TempFolder("probe");
        string target = Path.Combine(folder.Path, "program.gp");
        Assert.Equal("", new SongSaver(_ => "", _ => true, null, false).Save(score, target));

        Assert.Equal(25, ScoreReader.LoadFile(target).Tracks[0].PlaybackInfo.Program);
    }

    [Fact]
    public void TextAboveABar_Kept()
    {
        var beats = SavedAndReadBack().Tracks[0].Staves[0].Bars[LaterBarIndex].Voices[0].Beats;

        Assert.Equal(BarText, beats[0].Text);
    }

    [Fact]
    public void VolumeAutomation_Lost()
    {
        Assert.Empty(BeatAutomations(SavedAndReadBack(), AutomationType.Volume));
    }

    [Fact]
    public void PanAutomation_Lost()
    {
        Assert.Empty(BeatAutomations(SavedAndReadBack(), AutomationType.Balance));
    }

    [Fact]
    public void TempoAutomations_Kept()
    {
        var score = SavedAndReadBack();

        Assert.Equal(120, score.Tempo);
        Assert.Empty(score.MasterBars[1].TempoAutomations);
        Assert.Equal(LaterTempo, score.MasterBars[2].TempoAutomations.Single().Value);
    }

    [Fact]
    public void HighestFretPerTrack_NotInAlphaTab()
    {
        // alphaTab has no such property to set, so nothing can be saved: only a note's own fret exists.
        var holders = new[] { typeof(Track), typeof(Staff), typeof(PlaybackInformation), typeof(Score) };

        var fretProperties = holders.SelectMany(type => type.GetProperties()).Where(property => property.Name.Contains("Fret", StringComparison.OrdinalIgnoreCase));

        Assert.Empty(fretProperties);
    }

    [Fact]
    public void MusicXmlWriter_NotInAlphaTab()
    {
        // alphaTab 1.8.4 reads MusicXML (MusicXmlImporter) but its exporters are only AlphaTex and Guitar Pro 7 (Gp7Exporter).
        var types = typeof(ScoreExporter).Assembly.GetTypes();

        Assert.Contains(types, type => type.Name == "MusicXmlImporter");
        Assert.DoesNotContain(types, type => type.Name.Contains("MusicXml", StringComparison.OrdinalIgnoreCase) && !type.Name.Contains("Importer", StringComparison.Ordinal));
        var exporters = types.Where(type => type.Namespace == "AlphaTab.Exporter" && type.IsPublic).Select(type => type.Name);
        Assert.DoesNotContain(exporters, name => name.Contains("Xml", StringComparison.OrdinalIgnoreCase));
    }
}
