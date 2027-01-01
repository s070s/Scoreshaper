using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Editing;

/// <summary>What Export as audio renders (<see cref="EditorTransport.ExportStart"/>): the song as it plays, without starting anything.</summary>
public sealed class ExportAudioStartTests
{
    private const double OneMillisecond = 1;

    // Each bar holds four quarter notes; the repeat plays bars 2 and 3 four times in all (as in the playback tests).
    private const string Repeats = "\\tempo 100 . :4 1.6 1.6 1.6 1.6 | \\ro 2.6 2.6 2.6 2.6 | \\rc 3 3.6 3.6 3.6 3.6 | 4.6 4.6 4.6 4.6 |";
    private const string Tempos = "\\tempo 120 . :4 1.6 1.6 1.6 1.6 | \\tempo 60 2.6 2.6 2.6 2.6 | \\tempo 200 3.6 3.6 3.6 3.6 |";
    private const string TwoTracks = "\\title \"Two\" . \\track \"Lead\" :4 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 | " +
        "\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 0.4 0.4 0.4 | 3.4 3.4 3.4 3.4 |";

    private static EditorScreen OpenScreen(string alphaTex) =>
        new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static int NoteOns(PlayStart start) => start.Sound.Events.Count(message => message.IsNoteOn && message.Chunk != ClickTrack.ClickChunk);

    [Fact]
    public void WholeSong_PlaysTheRepeatsAsWritten_AndStraightThroughWhenThatSwitchIsOff()
    {
        using var screen = OpenScreen(Repeats);
        using var transport = new EditorTransport(screen);

        var (written, problem) = transport.ExportStart(selectedBarsOnly: false);
        Assert.True(written is not null, problem);
        transport.PlaysRepeats = false;
        var (straight, straightProblem) = transport.ExportStart(selectedBarsOnly: false);
        Assert.True(straight is not null, straightProblem);

        Assert.Equal(32, NoteOns(written!));
        Assert.Equal(16, NoteOns(straight!));
        Assert.Equal(0, written!.Milliseconds);
        Assert.Null(written.Until);
        Assert.Null(written.Loop);
        Assert.False(transport.IsPlaying);
    }

    [Fact]
    public void Metronome_AddsItsClicks_OnlyWhenItIsOn()
    {
        using var screen = OpenScreen(Tempos);
        using var transport = new EditorTransport(screen);

        var (without, _) = transport.ExportStart(false);
        transport.HasMetronome = true;
        var (with, _) = transport.ExportStart(false);

        Assert.DoesNotContain(without!.Sound.Events, message => message.Chunk == ClickTrack.ClickChunk);
        Assert.Contains(with!.Sound.Events, message => message.Chunk == ClickTrack.ClickChunk && message.IsNoteOn);
    }

    [Fact]
    public void CountIn_IsThereOnlyWhenItIsOn_AsLongAsItsBars()
    {
        using var screen = OpenScreen(Tempos);
        using var transport = new EditorTransport(screen);

        var (without, _) = transport.ExportStart(false);
        transport.HasCountIn = true;
        var (one, _) = transport.ExportStart(false);
        transport.CountInBars = ClickSounds.TwoBars;
        var (two, _) = transport.ExportStart(false);

        Assert.Null(without!.CountIn);
        Assert.Equal(2000, one!.CountIn!.LengthMilliseconds, OneMillisecond);
        Assert.Equal(4000, two!.CountIn!.LengthMilliseconds, OneMillisecond);
    }

    [Fact]
    public void MutedTracks_AreSilent_AsInPlay()
    {
        using var screen = OpenScreen(TwoTracks);
        using var transport = new EditorTransport(screen);
        screen.Mixer.SetMuted(0, true);

        var (start, _) = transport.ExportStart(false);

        Assert.Equal([PlaybackMix.ChunkOf(0)], start!.SilentChunks);
        Assert.Equal([(1, "Bass")], EditorAudioExport.AudibleTracks(screen.Score, start.SilentChunks));
    }

    [Fact]
    public void SelectedBars_StartWhereTheFirstSelectedBarStarts_AndEndWhereTheLastEnds()
    {
        using var screen = OpenScreen(Tempos);
        screen.Selection.SelectBars(screen.Score, 0, 0, 1, 1);
        using var transport = new EditorTransport(screen);

        var (start, problem) = transport.ExportStart(selectedBarsOnly: true);

        Assert.True(start is not null, problem);
        Assert.True(transport.HasBarSelection);
        Assert.Equal(2000, start!.Milliseconds, OneMillisecond);
        Assert.Equal(6000, start.Until!.Value, OneMillisecond);
    }

    [Fact]
    public void SelectedBars_WithNothingSelected_RefuseWithASentence_AndTheWholeSongStillWorks()
    {
        using var screen = OpenScreen(Tempos);
        using var transport = new EditorTransport(screen);

        var (none, sentence) = transport.ExportStart(selectedBarsOnly: true);
        var (whole, _) = transport.ExportStart(selectedBarsOnly: false);

        Assert.Null(none);
        Assert.Equal("Select the bars to export first.", sentence);
        Assert.False(transport.HasBarSelection);
        Assert.NotNull(whole);
    }

    [Fact]
    public void Plan_NamesTheFiles_AfterTheSong_ThenTheTrack_AndKeepBothTakesTheFirstFreeNumber()
    {
        using var folder = new TempFolder("audio-plan");
        var tracks = new List<(int Track, string Name)> { (0, "Lead"), (1, "Lead"), (2, "Bass/Low") };

        var one = EditorAudioExport.Plan(folder.Path, "My: song", eachTrack: false, tracks);
        var each = EditorAudioExport.Plan(folder.Path, "My song", eachTrack: true, tracks);

        Assert.Equal([Path.Combine(folder.Path, "My_ song.wav")], one.Select(file => file.Path));
        Assert.Equal(["My song - Lead.wav", "My song - Lead 2.wav", "My song - Bass_Low.wav"], each.Select(file => Path.GetFileName(file.Path)));
        Assert.Equal([0, 1, 2], each.Select(file => file.Track!.Value));

        File.WriteAllText(each[1].Path, "old");
        Assert.Equal([each[1].Path], EditorAudioExport.Taken(each));
        File.WriteAllText(Path.Combine(folder.Path, "My song 2 - Lead.wav"), "old");
        var kept = EditorAudioExport.KeepBoth(folder.Path, "My song", eachTrack: true, tracks);
        Assert.Equal("My song 3 - Lead.wav", Path.GetFileName(kept[0].Path));
        Assert.Equal("My song.wav", EditorAudioExport.SuggestedName("My song"));
        Assert.Equal("Untitled.wav", EditorAudioExport.SuggestedName("  "));
    }

    [Fact]
    public void TheDemo_DoesNotExportAudio_AndTheFullVersionDoes()
    {
        Assert.Equal(EditorAudioExport.DemoLine, EditorAudioExport.Check(isDemo: true));
        Assert.Equal("", EditorAudioExport.Check(isDemo: false));
    }


    [Fact]
    public void TheWindow_SaysWhetherTheRepeatsAreInTheSoundFile()
    {
        Assert.Equal("The song from the first bar to the last, with its repeats as written.", EditorAudioExport.WholeSongTip(true));
        Assert.Equal("", EditorAudioExport.RepeatsNote(true));
        Assert.Equal("The song from the first bar to the last, straight through: Play repeats is off.", EditorAudioExport.WholeSongTip(false));
        Assert.Equal("Play repeats is off, so the repeats are left out.", EditorAudioExport.RepeatsNote(false));
    }
    [Fact]
    public void TheSuggestedName_IsTheOpenFilesName_ElseTheTitle_WithTheChosenBars()
    {
        static string Suggested(string path, (int First, int Last)? bars = null) =>
            EditorAudioExport.SuggestedName(EditorAudioExport.ExportName(path, "Song", bars));

        Assert.Equal("Song - 04 - Chorus 1 (70%).wav", Suggested("C:\\songs\\Song - 04 - Chorus 1 (70%).gp"));
        Assert.Equal("Song.wav", Suggested(""));
        Assert.Equal("Song - bars 45-52.wav", Suggested("", (45, 52)));

        string app = AppSource.File("ViewModels", "EditorViewModel.Export.cs");
        Assert.Equal(4, app.Split("EditorAudioExport.ExportName(").Length - 1);
        Assert.Contains("songName + EditorExport.BarsPart(bars)", app);
    }

}
