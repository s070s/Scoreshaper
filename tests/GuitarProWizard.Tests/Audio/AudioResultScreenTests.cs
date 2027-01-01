using AlphaTab.Model;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Audio;

/// <summary>SS-AU-UI-C: the logic of screen 10: numbers, Half / Double, the key to confirm, and the one write when the screen is left.</summary>
public sealed class AudioResultScreenTests : IDisposable
{
    private const double FoundBeat = 0.5; // 120 bpm
    private const double NoteSeconds = 0.4;
    private const int Gmajor = 1;
    private static readonly int[] GMajorScale = [43, 45, 47, 48, 50, 52, 54, 55];

    private readonly TempFolder temp = new("audio-result");

    public void Dispose() => temp.Dispose();

    private static List<double> Beats(int count, double seconds) =>
        Enumerable.Range(0, count).Select(index => index * seconds).ToList();

    /// <summary>A G major scale, one note every half second; the 3rd note is unsure. Half is 60 bpm, Double is 240 bpm.</summary>
    private static AudioJobResult Job()
    {
        var notes = GMajorScale.Select((pitch, index) =>
            new FoundNote(pitch, index * FoundBeat, index * FoundBeat + NoteSeconds, Sure: index != 2, pitch, AfterBend: false)).ToList();
        return new AudioJobResult(notes, Beats(16, FoundBeat), 120,
            new TempoChoice(60, Beats(16, FoundBeat * 2)), new TempoChoice(240, Beats(32, FoundBeat / 2)));
    }

    private static AudioResultScreen Screen() => new(Job(), AudioKind.Guitar, "C:\\music\\Riff take 2.wav");

    private static double WrittenTempo(string path) => ScoreReader.LoadFile(path).MasterBars[0].TempoAutomations[0].Value;

    [Fact]
    public void Numbers_AreFoundSureAndToCheck()
    {
        var screen = Screen();

        Assert.Equal((8, 7, 1), (screen.NotesFound, screen.NotesSure, screen.NotesToCheck));
    }

    private static AudioResultScreen ScreenOf(AudioKind kind, params (int Pitch, bool Sure)[] found)
    {
        var notes = found.Select((note, index) =>
            new FoundNote(note.Pitch, index * FoundBeat, index * FoundBeat + NoteSeconds, note.Sure, note.Pitch, AfterBend: false)).ToList();
        var job = new AudioJobResult(notes, Beats(16, FoundBeat), 120,
            new TempoChoice(60, Beats(16, FoundBeat * 2)), new TempoChoice(240, Beats(32, FoundBeat / 2)));
        return new AudioResultScreen(job, kind, "C:\\music\\Riff take 2.wav");
    }

    [Fact]
    public void Numbers_CountTheNotesOfTheSongAndTheNoticeNamesTheOnesLeftOut()
    {
        var screen = ScreenOf(AudioKind.Guitar, (52, true), (110, false), (55, true));

        Assert.Equal((2, 2, 0), (screen.NotesFound, screen.NotesSure, screen.NotesToCheck));
        Assert.Equal("1 note outside the guitar's range was left out.", screen.LeftOutNotice);
        Assert.Equal("", ScreenOf(AudioKind.Guitar, (52, true)).LeftOutNotice);
    }

    [Fact]
    public void Drums_GiveOneCountOfHitsAndNoCheckCards()
    {
        var drums = ScreenOf(AudioKind.Drums, (36, true), (38, true));

        Assert.True(drums.IsDrums);
        Assert.False(drums.ShowsCheckCards);
        Assert.Equal("drum hits found", drums.FoundLabel);
        Assert.Equal(2, drums.NotesFound);
        Assert.Equal("notes found", Screen().FoundLabel);
        Assert.True(Screen().ShowsCheckCards);
    }

    [Theory]
    [InlineData(AudioTempo.Half, 60)]
    [InlineData(AudioTempo.Found, 120)]
    [InlineData(AudioTempo.Double, 240)]
    public void Tempo_ChosenIsTheTempoWritten(AudioTempo tempo, double expected)
    {
        var screen = Screen();

        Assert.Equal("", screen.ChooseTempo(tempo));
        var result = screen.Leave(temp.Path);

        Assert.Equal(expected, WrittenTempo(result.Path), 0);
    }

    [Fact]
    public async Task ChooseTempoAsync_BuildsTheSongForTheTempoLikeChooseTempo()
    {
        var screen = Screen();

        string problem = await screen.ChooseTempoAsync(AudioTempo.Double);

        Assert.Equal("", problem);
        Assert.Equal(AudioTempo.Double, screen.Tempo);
        Assert.Equal("240 BPM", screen.TempoText);
    }

    [Fact]
    public void TempoShown_IsTheStartingTempoOfTheBuiltSong_NotTheTempoFound()
    {
        // The beats are 0.52 s apart (about 115 bpm) while the tempo found says 120: the song follows the beats.
        var notes = GMajorScale.Select((pitch, index) =>
            new FoundNote(pitch, index * FoundBeat, index * FoundBeat + NoteSeconds, Sure: true, pitch, AfterBend: false)).ToList();
        var job = new AudioJobResult(notes, Beats(16, 0.52), 120,
            new TempoChoice(60, Beats(16, 1.04)), new TempoChoice(240, Beats(32, 0.26)));
        var screen = new AudioResultScreen(job, AudioKind.Guitar, "C:\\music\\Riff.wav");

        string foundShown = screen.FoundTempoNumber;
        screen.ChooseTempo(AudioTempo.Half);

        Assert.NotEqual("120", foundShown);
        Assert.Equal(foundShown, screen.FoundTempoNumber);
        Assert.Equal(screen.TempoText, $"{Math.Round(WrittenTempo(screen.Leave(temp.Path).Path))} BPM");
    }

    [Fact]
    public void Tempo_DoubleThenHalf_WritesTheHalf()
    {
        var screen = Screen();

        screen.ChooseTempo(AudioTempo.Double);
        screen.ChooseTempo(AudioTempo.Half);

        Assert.Equal(AudioTempo.Half, screen.Tempo);
        Assert.Equal("60 BPM", screen.TempoText);
        Assert.Equal(60, WrittenTempo(screen.Leave(temp.Path).Path), 0);
    }

    [Fact]
    public void Key_IsSuggestedByTheKeyRuleAndWrittenWhenLeft()
    {
        var screen = Screen();

        Assert.Equal("Key: G major / E minor (suggested)", screen.KeyText);
        var reopened = ScoreReader.LoadFile(screen.Leave(temp.Path).Path);

        Assert.Equal(Gmajor, (int)reopened.MasterBars[0].KeySignature);
    }

    [Fact]
    public void Key_ConfirmedByTheUserIsWritten()
    {
        var screen = Screen();

        Assert.True(screen.ChooseKey("D/Bm"));

        Assert.Equal("Key: D Major", screen.KeyText);
        var reopened = ScoreReader.LoadFile(screen.Leave(temp.Path).Path);
        Assert.Equal(KeyNames.TryParse("D/Bm", out var expected) ? expected.Signature : 99, (int)reopened.MasterBars[0].KeySignature);
    }

    [Fact]
    public void Key_NotAKey_IsRefused()
    {
        var screen = Screen();

        Assert.False(screen.ChooseKey("H/Xm"));
        Assert.Equal("Key: G major / E minor (suggested)", screen.KeyText);
        Assert.Null(screen.PickedKey);
    }

    /// <summary>C D E G A: every note is in C, F and G major, so no key is the best one.</summary>
    private static AudioResultScreen TiedKeyScreen()
    {
        int[] pentatonic = [48, 50, 52, 55, 57];
        var notes = pentatonic.Select((pitch, index) =>
            new FoundNote(pitch, index * FoundBeat, index * FoundBeat + NoteSeconds, Sure: true, pitch, AfterBend: false)).ToList();
        var job = new AudioJobResult(notes, Beats(16, FoundBeat), 120,
            new TempoChoice(60, Beats(16, FoundBeat * 2)), new TempoChoice(240, Beats(32, FoundBeat / 2)));
        return new AudioResultScreen(job, AudioKind.Guitar, "C:\\music\\Riff take 2.wav");
    }

    [Fact]
    public void Key_Tied_IsNotClearAndNoKeyIsWrittenUntilTheUserChooses()
    {
        var screen = TiedKeyScreen();

        Assert.Equal("Key: not clear", screen.KeyText);
        Assert.Null(screen.Key);
        Assert.Equal("The song fits C major / A minor, F major / D minor and G major / E minor equally or almost equally well. Choose one, or leave it to the Editor.", screen.KeyHint);
        Assert.Null(screen.PickedKey);
        Assert.Equal(0, (int)ScoreReader.LoadFile(screen.Leave(temp.Path).Path).MasterBars[0].KeySignature);
    }

    [Fact]
    public void Key_APianoRecordingSavedWithAFlatKey_HasItsFlats()
    {
        var screen = ScreenOf(AudioKind.Piano, (65, true), (67, true), (69, true), (70, true));
        Assert.True(screen.ChooseKey("F/Dm"));

        var score = ScoreReader.LoadFile(screen.Leave(temp.Path).Path);

        var note = GuitarProWizard.Core.Building.ScoreFacts.AllNotes(score).Single(found => (int)found.RealValue == 70);
        var name = GuitarProWizard.Core.Music.WrittenNoteNames.Spell(10, note.Beat.Voice.Bar.KeySignature, note.AccidentalMode);
        Assert.Equal(('B', -1), (name.Letter, name.Alter));
    }

    [Fact]
    public void Key_Tied_ChosenByTheUserIsShownAndWritten()
    {
        var screen = TiedKeyScreen();

        Assert.True(screen.ChooseKey("G/Em"));

        Assert.Equal("Key: G Major", screen.KeyText);
        Assert.Equal(Gmajor, (int)ScoreReader.LoadFile(screen.Leave(temp.Path).Path).MasterBars[0].KeySignature);
    }

    [Fact]
    public void Key_ChosenAsAMinorKey_IsWrittenWithItsSignatureAndAsMinor()
    {
        var screen = TiedKeyScreen();

        Assert.True(screen.ChooseKey("E Minor"));

        var first = ScoreReader.LoadFile(screen.Leave(temp.Path).Path).MasterBars[0];
        Assert.Equal("Key: E Minor", screen.KeyText);
        Assert.Equal((Gmajor, KeySignatureType.Minor), ((int)first.KeySignature, first.KeySignatureType));
    }

    [Fact]
    public void Leave_SecondTimeDoesNotWriteAgain()
    {
        var screen = Screen();

        var first = screen.Leave(temp.Path);
        screen.ChooseTempo(AudioTempo.Half);
        var second = screen.Leave(temp.Path);

        Assert.True(first.Saved);
        Assert.Equal(first.Path, second.Path);
        Assert.Single(Directory.GetFiles(Path.Combine(temp.Path, "From audio")));
        Assert.Equal(120, WrittenTempo(first.Path), 0);
    }

    [Fact]
    public void Leave_IntoAFolderThatCannotBeMade_CanBeTriedAgainWithAnotherFolder()
    {
        var screen = Screen();
        string blockingFile = Path.Combine(temp.Path, "not a folder");
        File.WriteAllText(blockingFile, "");

        var failed = screen.Leave(Path.Combine(blockingFile, "songs"));
        var second = screen.Leave(temp.Path);

        Assert.False(failed.Saved);
        Assert.True(second.Saved);
        Assert.Single(Directory.GetFiles(Path.Combine(temp.Path, "From audio")));
    }

    [Fact]
    public void Leave_AfterAChangeOfTheSongsFolder_WritesInTheNewOne()
    {
        var screen = Screen();
        string newFolder = Path.Combine(temp.Path, "new songs");

        var result = screen.Leave(newFolder);

        Assert.Equal(Path.Combine(newFolder, "From audio", "Riff take 2.gp"), result.Path);
        Assert.True(File.Exists(result.Path));
    }

    [Fact]
    public void Leave_ExistingFileWithTheSameNameIsNotOverwritten()
    {
        string folder = Path.Combine(temp.Path, "From audio");
        Directory.CreateDirectory(folder);
        string existing = Path.Combine(folder, "Riff take 2.gp");
        File.WriteAllText(existing, "my own song");

        var result = Screen().Leave(temp.Path);

        Assert.Equal(Path.Combine(folder, "Riff take 2 (2).gp"), result.Path);
        Assert.Equal("my own song", File.ReadAllText(existing));
    }

    [Fact]
    public void Leave_WritesASongThatReopensAndCarriesTheCheckEntryThatKeepsItOutOfRuns()
    {
        var result = Screen().Leave(temp.Path);

        Assert.Equal(8, ScoreReader.LoadFile(result.Path).Tracks[0].Staves[0].Bars.Sum(bar => bar.Voices[0].Beats.Sum(beat => beat.Notes.Count)));
        var check = AudioCheckFile.Read(result.Path);
        Assert.NotNull(check);
        Assert.False(check.Checked);
        Assert.Single(check.UnsureNotes);
        Assert.StartsWith(AudioCheckFile.NeedsCheckingStart, AudioCheckFile.SkipReason(result.Path));
    }

    [Theory]
    [InlineData(8000, AudioKind.Guitar, "Recorded at 8 kHz, so high notes may be missing.")]
    [InlineData(8000, AudioKind.Drums, "Recorded at 8 kHz, so hi-hats cannot be found.")]
    [InlineData(44100, AudioKind.Guitar, "")]
    [InlineData(0, AudioKind.Guitar, "")]
    public void ARecordingAtALowSampleRate_IsToldOnTheResultPage(int sampleRate, AudioKind kind, string notice)
    {
        int pitch = kind == AudioKind.Drums ? 36 : 52;
        var job = Job() with { Notes = [new FoundNote(pitch, 0, NoteSeconds, Sure: true, pitch, AfterBend: false)], SourceSampleRate = sampleRate };

        var screen = new AudioResultScreen(job, kind, "C:\\music\\memo.wav");

        Assert.Equal(notice, screen.LowSampleRateNotice);
    }

    [Fact]
    public void SaveLine_SaysWhereAndThatTheSongStaysOutOfRuns()
    {
        Assert.Equal(
            "Tuning: Standard (6 strings). Later or Check the notes saves it in Your songs \\ From audio as Riff take 2.gp (a number is added when that name is taken). It stays out of runs until its 1 note is checked. To play the recording along with it, use Add audio file with start 0.",
            Screen().SaveLineFor("C:\\songs"));
    }

    /// <summary>
    /// Beats every half second up to 9.5 s and again from the given time on, with a note at 9 s and one at 80 s. Half is every other
    /// beat and Double has a beat between each two, as the add-on works them out from the beats it found.
    /// </summary>
    private static AudioResultScreen ScreenWithAHole(double secondStart)
    {
        List<double> found = [.. Beats(20, FoundBeat), .. Enumerable.Range(0, 40).Select(index => secondStart + index * FoundBeat)];
        var half = found.Where((_, index) => index % 2 == 0).ToList();
        var twice = found.SelectMany((beat, index) => index + 1 < found.Count ? new[] { beat, (beat + found[index + 1]) / 2 } : [beat]).ToList();
        FoundNote[] notes = [new(52, 9.0, 9.4, Sure: true, 52, AfterBend: false), new(55, 18.0, 18.4, Sure: true, 55, AfterBend: false)];
        var job = new AudioJobResult(notes, found, 120, new TempoChoice(60, half), new TempoChoice(240, twice));
        return new AudioResultScreen(job, AudioKind.Guitar, "C:\\music\\Riff take 2.wav");
    }

    // The quarter note of the song (counted from 0, in 4/4) each pitch starts on.
    private static List<double> QuartersOf(string path) =>
        [.. ScoreReader.LoadFile(path).Tracks[0].Staves[0].Bars
            .SelectMany(bar => bar.Voices[0].Beats)
            .Where(beat => beat.Notes.Count > 0 && !beat.Notes[0].IsTieDestination)
            .Select(beat => (beat.Voice.Bar.MasterBar.Start + beat.PlaybackStart) / NoteMark.TicksPerQuarter)];

    [Theory]
    [InlineData(AudioTempo.Found, 120, new[] { 18.0, 36.0 })]
    [InlineData(AudioTempo.Half, 60, new[] { 9.0, 18.0 })]
    [InlineData(AudioTempo.Double, 240, new[] { 36.0, 72.0 })]
    public void Holes_HalfAndDoubleAreWorkedOutFromTheFilledBeats(AudioTempo tempo, double written, double[] quarters)
    {
        var screen = ScreenWithAHole(17.5);

        Assert.Equal("", screen.ChooseTempo(tempo));
        string path = screen.Leave(temp.Path).Path;

        Assert.Equal(written, WrittenTempo(path), 0);
        Assert.Equal(quarters, QuartersOf(path));
    }

    [Theory]
    [InlineData(AudioTempo.Half)]
    [InlineData(AudioTempo.Double)]
    public void Holes_LongerThanAMidiTempoCanHold_StillMakeASong(AudioTempo tempo)
    {
        var screen = ScreenWithAHole(79.5);

        Assert.Equal("", screen.ChooseTempo(tempo));
        Assert.Equal(tempo == AudioTempo.Half ? "60 BPM" : "240 BPM", screen.TempoText);
        Assert.Equal("", screen.ChooseTimeSignature(2));
    }

    [Fact]
    public void Holes_ThePageSaysThatPartOfTheSongHadNoClearBeat()
    {
        Assert.Equal("Part of the song had no clear beat, so beats were filled in there at the speed around it.", ScreenWithAHole(17.5).TempoNote);
        Assert.Equal("", Screen().TempoNote);
    }

    // --- SS-AU2-TIMESIG: the time signature list ---

    private const double BeatSeconds = 0.5;

    /// <summary>The G major scale of <see cref="Job"/>, with a time signature and the bar start the add-on found.</summary>
    private static AudioResultScreen ScreenIn(int beatsInBar, int unit, double? firstBarStart = null, bool mixed = false, bool tempoUnsure = false, bool tempoUnknown = false)
    {
        var notes = GMajorScale.Select((pitch, index) =>
            new FoundNote(pitch, index * FoundBeat, index * FoundBeat + NoteSeconds, Sure: true, pitch, AfterBend: false)).ToList();
        List<double> beats = tempoUnknown ? [] : Beats(16, BeatSeconds);
        var job = new AudioJobResult(notes, beats, 120, new TempoChoice(60, tempoUnknown ? [] : Beats(16, BeatSeconds * 2)), new TempoChoice(240, tempoUnknown ? [] : Beats(32, BeatSeconds / 2)),
            beatsInBar, unit, tempoUnsure || tempoUnknown, firstBarStart, mixed);
        return new AudioResultScreen(job, AudioKind.Guitar, "C:\\music\\Riff take 2.wav");
    }

    private static List<(int Beats, int Unit)> WrittenBars(string path) =>
        [.. ScoreReader.LoadFile(path).MasterBars.Select(bar => ((int)bar.TimeSignatureNumerator, (int)bar.TimeSignatureDenominator))];

    [Fact]
    public void TimeSignature_TheFoundOneIsMarkedAndChosen_AndWritten()
    {
        var screen = ScreenIn(3, 4);

        Assert.Equal(["4/4", "3/4 (found)", "6/8"], screen.TimeSignatureNames);
        Assert.Equal((1, 1), (screen.TimeSignatureIndex, screen.FoundTimeSignatureIndex));
        Assert.All(WrittenBars(screen.Leave(temp.Path).Path), bar => Assert.Equal((3, 4), bar));
    }

    [Fact]
    public void TimeSignature_ChoosingAnotherBuildsTheSongAgainAndWritesIt()
    {
        var screen = ScreenIn(4, 4);

        Assert.Equal("", screen.ChooseTimeSignature(2));
        string path = screen.Leave(temp.Path).Path;

        Assert.Equal(2, screen.TimeSignatureIndex);
        Assert.Equal(0, screen.FoundTimeSignatureIndex);
        Assert.All(WrittenBars(path), bar => Assert.Equal((6, 8), bar));
        Assert.Equal(180, WrittenTempo(path), 0); // each beat of a song counted in four is three eighth notes
    }

    [Fact]
    public async Task TimeSignature_ChoosingAsync_AndAfterATempoChoice_KeepsBothChoices()
    {
        var screen = ScreenIn(4, 4);

        Assert.Equal("", await screen.ChooseTimeSignatureAsync(1));
        Assert.Equal("", screen.ChooseTempo(AudioTempo.Double));
        string path = screen.Leave(temp.Path).Path;

        Assert.Equal((1, AudioTempo.Double), (screen.TimeSignatureIndex, screen.Tempo));
        Assert.All(WrittenBars(path), bar => Assert.Equal((3, 4), bar));
        Assert.Equal(240, WrittenTempo(path), 0);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    [InlineData(0)]
    public void TimeSignature_AnOutOfRangeOrTheSameChoice_ChangesNothing(int index)
    {
        var screen = ScreenIn(4, 4);

        Assert.Equal("", screen.ChooseTimeSignature(index));

        Assert.Equal(0, screen.TimeSignatureIndex);
    }

    [Fact]
    public void TimeSignature_AfterTheLeave_CannotBeChanged()
    {
        var screen = ScreenIn(4, 4);
        screen.Leave(temp.Path);

        screen.ChooseTimeSignature(1);

        Assert.Equal(0, screen.TimeSignatureIndex);
    }

    [Fact]
    public void TimeSignature_AnUnknownOneIsShownAsFourFour()
    {
        var screen = ScreenIn(5, 4);

        Assert.Equal(0, screen.TimeSignatureIndex);
    }

    [Fact]
    public void TimeSignatureNote_SaysTheMostCommonOneIsUsed_OnlyWhenTheBarsWereMixed()
    {
        Assert.Equal("", ScreenIn(3, 4).TimeSignatureNote);
        var mixed = ScreenIn(3, 4, mixed: true);

        Assert.Equal("The bars are not all alike, so 3/4, the most common, is used for the whole song.", mixed.TimeSignatureNote);
        Assert.True(mixed.HasTimeSignatureNote);
    }

    [Fact]
    public void ThePickup_FirstDownbeatOnTheThirdBeat_MakesAShortFirstBar()
    {
        var screen = ScreenIn(4, 4, firstBarStart: 2 * BeatSeconds);

        var bars = WrittenBars(screen.Leave(temp.Path).Path);

        Assert.Equal((2, 4), bars[0]);
        Assert.All(bars.Skip(1), bar => Assert.Equal((4, 4), bar));
    }

    // --- SS-AU2-BT-TEMPO: the unsure and unknown lines ---

    [Fact]
    public void TempoNote_IsEmptyWhenSure_AndAsksToCheckWhenUnsure()
    {
        Assert.Equal("", ScreenIn(4, 4).TempoNote);
        var unsure = ScreenIn(4, 4, tempoUnsure: true);

        Assert.Equal("ScoreShaper is not sure of this tempo, so check it. Half or Double may be the right one.", unsure.TempoNote);
        Assert.True(unsure.HasTempoNote);
        Assert.False(unsure.TempoIsUnknown);
        Assert.Equal("120 BPM", unsure.TempoText);
    }

    [Fact]
    public void TempoUnknown_ShowsTheTempoAsUnknownWith120Used_AndStillBuildsTheSong()
    {
        var screen = ScreenIn(4, 4, tempoUnknown: true);

        Assert.True(screen.TempoIsUnknown);
        Assert.Equal("unknown (120 BPM used)", screen.TempoText);
        Assert.Equal("No steady beat was found, so the tempo is a guess. Change it in the Editor if it sounds wrong.", screen.TempoNote);
        Assert.Equal(120, WrittenTempo(screen.Leave(temp.Path).Path), 0);
    }

    // --- Half keeps the beats on which the bars begin ---

    [Theory]
    [InlineData(1.0)] // two beats before the first bar
    [InlineData(0.5)] // the first bar on the first beat
    [InlineData(2.0)] // the first bar on the fourth beat
    public void Half_KeepsTheBeatsCountedFromTheFirstDownbeat(double firstBar)
    {
        double[] starts = [firstBar, firstBar + 2, firstBar + 4, firstBar + 6];
        var screen = ScreenWithBeatsFromHalfASecond(firstBar, starts);

        Assert.Equal("", screen.ChooseTempo(AudioTempo.Half));
        var quarters = QuartersOf(screen.Leave(temp.Path).Path);

        Assert.Equal(starts.Length, quarters.Count);
        Assert.All(quarters, quarter => Assert.Equal(Math.Round(quarter), quarter));
    }

    [Fact]
    public void Half_WithNoDownbeatKeepsTheBeatsOfTheAddOn()
    {
        var screen = ScreenWithBeatsFromHalfASecond(null, [1.5, 3.5]);

        Assert.Equal("", screen.ChooseTempo(AudioTempo.Half));
        var quarters = QuartersOf(screen.Leave(temp.Path).Path);

        Assert.All(quarters, quarter => Assert.Equal(Math.Round(quarter), quarter));
        Assert.Equal(2, quarters[1] - quarters[0]);
    }

    // Beats every half second from 0.5 s on; Half is every other one of them, as the add-on works it out.
    private static AudioResultScreen ScreenWithBeatsFromHalfASecond(double? firstBar, double[] noteStarts)
    {
        List<double> beats = [.. Beats(20, FoundBeat).Select(beat => beat + FoundBeat)];
        var half = beats.Where((_, index) => index % 2 == 0).ToList();
        var job = new AudioJobResult(ShortNotesAt(noteStarts), beats, 120, new TempoChoice(60, half), new TempoChoice(240, beats),
            FirstBarStartSeconds: firstBar);
        return new AudioResultScreen(job, AudioKind.Guitar, "C:\\music\\Riff take 2.wav");
    }

    private static List<FoundNote> ShortNotesAt(double[] starts) =>
        [.. starts.Select(start => new FoundNote(52, start, start + 0.2, Sure: true, 52, AfterBend: false))];

    // --- Another time signature keeps the length of the bars ---

    private const int FourFourChoice = 0;
    private const int ThreeFourChoice = 1;
    private const int SixEightChoice = 2;

    /// <summary>12 seconds of even beats; a note on each of the first four bar starts found, the first of them the first downbeat.</summary>
    private static AudioResultScreen ScreenOfBars(double beatSeconds, int beatsInBar, int unit, int commonBarBeats, double firstBar = 0)
    {
        double barSeconds = beatSeconds * commonBarBeats;
        double[] starts = [.. Enumerable.Range(0, 4).Select(bar => firstBar + bar * barSeconds)];
        List<double> beats = Beats((int)(12 / beatSeconds), beatSeconds);
        var half = beats.Where((_, index) => index % 2 == 0).ToList();
        var job = new AudioJobResult(ShortNotesAt(starts), beats, 60 / beatSeconds, new TempoChoice(30 / beatSeconds, half),
            new TempoChoice(120 / beatSeconds, beats), beatsInBar, unit, FirstBarStartSeconds: firstBar, CommonBarBeats: commonBarBeats);
        return new AudioResultScreen(job, AudioKind.Guitar, "C:\\music\\Riff take 2.wav");
    }

    [Theory]
    // 3/4 to 6/8: a beat between each two, a bar stays 1.5 s.
    [InlineData(0.5, 3, 4, 3, SixEightChoice, "120 BPM", new[] { 0.0, 3, 6, 9 })]
    // 6/8 to 3/4: every other beat.
    [InlineData(0.25, 6, 8, 6, ThreeFourChoice, "120 BPM", new[] { 0.0, 3, 6, 9 })]
    // 4/4 counted in four, to 6/8: each beat cut in three, a 6/8 bar holds two of the beats found.
    [InlineData(0.5, 4, 4, 4, SixEightChoice, "180 BPM", new[] { 0.0, 6, 12, 18 })]
    // 4/4 counted in two, to 6/8: cut in three, a bar stays 1 s.
    [InlineData(0.5, 4, 4, 2, SixEightChoice, "180 BPM", new[] { 0.0, 3, 6, 9 })]
    // 4/4 as the fallback with most bars of three: a 6/8 bar lasts as long as three of the beats found.
    [InlineData(0.5, 4, 4, 3, SixEightChoice, "120 BPM", new[] { 0.0, 3, 6, 9 })]
    // 4/4 as the fallback with most bars of six: the beats are eighth notes already and stay.
    [InlineData(0.25, 4, 4, 6, SixEightChoice, "120 BPM", new[] { 0.0, 3, 6, 9 })]
    public void AnotherTimeSignature_KeepsTheLengthOfTheBars(double beatSeconds, int beatsInBar, int unit, int common, int choice, string tempo, double[] quarters)
    {
        var screen = ScreenOfBars(beatSeconds, beatsInBar, unit, common);

        Assert.Equal("", screen.ChooseTimeSignature(choice));

        Assert.Equal(tempo, screen.TempoText);
        Assert.Equal(quarters, QuartersOf(screen.Leave(temp.Path).Path));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.25)] // the beats kept are counted from the first downbeat, not from the first beat
    public void SixEightToThreeFour_CountsFromTheFirstDownbeat(double firstBar)
    {
        var screen = ScreenOfBars(0.25, 6, 8, 6, firstBar);

        Assert.Equal("", screen.ChooseTimeSignature(ThreeFourChoice));
        var quarters = QuartersOf(screen.Leave(temp.Path).Path);

        Assert.Equal([0.0, 3, 6, 9], quarters.Select(quarter => quarter - quarters[0]));
        Assert.All(quarters, quarter => Assert.Equal(Math.Round(quarter), quarter));
    }

    [Fact]
    public void SixEightToFourFour_EverySecondOldDownbeatStartsABar()
    {
        var screen = ScreenOfBars(0.25, 6, 8, 6);

        Assert.Equal("", screen.ChooseTimeSignature(FourFourChoice));
        Assert.Equal("80 BPM", screen.TempoText); // a bar of 4/4 lasts 3 s: two of the bars found
        string path = screen.Leave(temp.Path).Path;

        Assert.All(WrittenBars(path), bar => Assert.Equal((4, 4), bar));
        Assert.Equal([0.0, 2, 4, 6], QuartersOf(path));
    }

    [Fact]
    public void SixEightAgainAfterFourFour_GivesTheFirstSongBack()
    {
        var screen = ScreenOfBars(0.25, 6, 8, 6);

        Assert.Equal("", screen.ChooseTimeSignature(FourFourChoice));
        Assert.Equal("", screen.ChooseTimeSignature(SixEightChoice));

        Assert.Equal("120 BPM", screen.TempoText);
        Assert.Equal([0.0, 3, 6, 9], QuartersOf(screen.Leave(temp.Path).Path));
    }

    // --- The line about bars that are not all alike ---

    [Fact]
    public void TimeSignatureNote_DoesNotCallFourFourTheMostCommonWhenItIsOnlyTheFallback()
    {
        var job = Job() with { TimeSignatureMixed = true, CommonBarBeats = 3 };
        var screen = new AudioResultScreen(job, AudioKind.Guitar, "C:\\music\\Riff take 2.wav");

        Assert.Equal("The bars are not all alike, so check the time signature. The whole song gets the one chosen here.", screen.TimeSignatureNote);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(7)]
    public void TimeSignatureNote_FiveOrSevenBeats_SaysSoAndMarksNoneAsFound(int beatsInBar)
    {
        var screen = new AudioResultScreen(Job() with { CommonBarBeats = beatsInBar }, AudioKind.Guitar, "C:\\music\\Riff take 2.wav");

        Assert.Equal(["4/4", "3/4", "6/8"], screen.TimeSignatureNames);
        Assert.Equal($"Most bars seem to have {beatsInBar} beats. ScoreShaper writes a recording in 4/4, 3/4 or 6/8 only, so set the time signature in the Editor.", screen.TimeSignatureNote);
        Assert.Equal("", screen.ChooseTimeSignature(ThreeFourChoice));
        Assert.Equal("", screen.TimeSignatureNote);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(12)]
    public void TimeSignatureNote_MultiplesOfThreeOrFour_StayFoundAndSilent(int beatsInBar)
    {
        var screen = new AudioResultScreen(Job() with { CommonBarBeats = beatsInBar }, AudioKind.Guitar, "C:\\music\\Riff take 2.wav");

        Assert.Equal("4/4 (found)", screen.TimeSignatureNames[0]);
        Assert.Equal("", screen.TimeSignatureNote);
    }

    [Fact]
    public void TimeSignatureNote_NamesTheBarAroundWhichTheLinesMayBeOff()
    {
        // The 35th beat (17 s) is in bar 9 of a song in 4/4 that starts on its first beat.
        var job = Job() with { BeatSeconds = Beats(72, FoundBeat), BarsShiftSeconds = 34 * FoundBeat };
        var screen = new AudioResultScreen(job, AudioKind.Guitar, "C:\\music\\Riff take 2.wav");

        Assert.Equal("Around bar 9 a bar seems to be shorter or longer than the others. From there the bar lines may be off: give that bar its own time signature in the Editor.", screen.TimeSignatureNote);
        Assert.Equal("4/4 (found)", screen.TimeSignatureNames[0]);
        Assert.Equal("", screen.ChooseTimeSignature(ThreeFourChoice));
        Assert.Equal("", screen.TimeSignatureNote);
    }

    [Fact]
    public void FoundTempoNumber_FollowsSixEightChosenForASongFoundInFourFour()
    {
        var screen = Screen();

        Assert.Equal("", screen.ChooseTimeSignature(SixEightChoice));

        Assert.Equal($"{screen.FoundTempoNumber} BPM", screen.TempoText);
    }

    [Fact]
    public void FoundTempoNumber_IsTheFoundTempoWhileAnotherTempoIsChosen()
    {
        var screen = Screen();
        Assert.Equal("", screen.ChooseTempo(AudioTempo.Double));

        Assert.Equal("", screen.ChooseTimeSignature(SixEightChoice));
        string shownOnTheButton = screen.FoundTempoNumber;
        Assert.Equal("", screen.ChooseTempo(AudioTempo.Found));

        Assert.Equal($"{shownOnTheButton} BPM", screen.TempoText);
    }

    [Fact]
    public void FoundTempoNumber_SongFoundInSixEight_IsTheLineNumber()
    {
        var screen = ScreenIn(6, 8);

        Assert.Equal($"{screen.FoundTempoNumber} BPM", screen.TempoText);
    }

    [Fact]
    public void TimeSignatureNote_IsGoneOnceATimeSignatureIsChosen()
    {
        var screen = ScreenIn(4, 4, mixed: true);

        Assert.Equal("", screen.ChooseTimeSignature(ThreeFourChoice));

        Assert.Equal("", screen.TimeSignatureNote);
        Assert.False(screen.HasTimeSignatureNote);
    }

    // --- the title, the button and the three numbers follow what there is to check ---

    private const string SavedWhere = " saves it in Your songs \\ From audio as Riff take 2.gp (a number is added when that name is taken).";

    [Fact]
    public void TitleAndButton_AskToCheckTheNotes_WhenSomeAreUnsure()
    {
        var screen = Screen();

        Assert.Equal(("Riff take 2 is ready to check", "Check the notes"), (screen.Title, screen.OpenButtonText));
    }

    [Theory]
    [InlineData(AudioKind.Drums, 36, 38)]
    [InlineData(AudioKind.Guitar, 52, 55)]
    public void TitleButtonAndSaveLine_OfferTheEditor_WhenThereIsNothingToCheck(AudioKind kind, int first, int second)
    {
        var screen = ScreenOf(kind, (first, true), (second, true));

        Assert.Equal(("Riff take 2 is ready", "Open in the Editor"), (screen.Title, screen.OpenButtonText));
        string tuning = kind == AudioKind.Drums ? "" : "Tuning: Standard (6 strings). ";
        Assert.Equal($"{tuning}Later or Open in the Editor{SavedWhere} To play the recording along with it, use Add audio file with start 0.", screen.SaveLineFor("C:\\songs"));
    }

    [Fact]
    public void Numbers_FollowHalf()
    {
        // 50 ms apart: two 32nd notes at 120 bpm, one at 60.
        var notes = new[]
        {
            new FoundNote(52, 1.0, 1.4, Sure: true, 52, AfterBend: false),
            new FoundNote(52, 1.05, 1.4, Sure: false, 52, AfterBend: false),
            new FoundNote(55, 2.0, 2.4, Sure: true, 55, AfterBend: false),
        };
        var job = new AudioJobResult(notes, Beats(16, FoundBeat), 120,
            new TempoChoice(60, Beats(16, FoundBeat * 2)), new TempoChoice(240, Beats(32, FoundBeat / 2)));
        var screen = new AudioResultScreen(job, AudioKind.Chords, "C:\\music\\Riff take 2.wav");
        Assert.Equal((3, 2, 1), (screen.NotesFound, screen.NotesSure, screen.NotesToCheck));

        Assert.Equal("", screen.ChooseTempo(AudioTempo.Half));

        Assert.Equal((2, 1, 1), (screen.NotesFound, screen.NotesSure, screen.NotesToCheck));
    }

    private static string AppFile(params string[] path)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "GuitarProWizard.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        return File.ReadAllText(Path.Combine([folder.FullName, "src", "GuitarProWizard.App", .. path]));
    }

    [Fact]
    public void ResultPage_AnnouncesAndBindsTheNumbersTheTitleAndTheButton()
    {
        string code = AppFile("ViewModels", "AudioViewModel.Result.cs");
        int from = code.IndexOf("private void ShowChoices()", StringComparison.Ordinal);
        string showChoices = code[from..code.IndexOf("[RelayCommand]", from, StringComparison.Ordinal)];
        string xaml = AppFile("AudioView.xaml");
        string[] names = ["NotesFound", "NotesSure", "NotesToCheck", "ResultTitle", "OpenButtonText"];

        foreach (string name in names)
        {
            Assert.Contains($"OnPropertyChanged(nameof({name}));", showChoices, StringComparison.Ordinal);
            Assert.Contains($"{{Binding Audio.{name}}}", xaml, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void SaveLine_GivesTheStartForAddingTheRecording()
    {
        var notes = new List<FoundNote> { new(52, 0.3, 0.7, Sure: true, 52, AfterBend: false) };
        var beats = Enumerable.Range(0, 16).Select(index => 0.3 + index * 0.65).ToList();
        var job = new AudioJobResult(notes, beats, 60 / 0.65, new TempoChoice(30 / 0.65, beats), new TempoChoice(120 / 0.65, beats));

        var screen = new AudioResultScreen(job, AudioKind.Guitar, "C:\\music\\Riff take 2.wav");

        Assert.EndsWith(" To play the recording along with it, use Add audio file with start 0.35.", screen.SaveLineFor("C:\\songs"), StringComparison.Ordinal);
    }
    [Fact]
    public void TheLineUnderTheKey_SaysWhetherTheUserChoseIt()
    {
        var clear = Screen();
        Assert.StartsWith("From the notes found.", clear.KeyHint);
        Assert.True(clear.ChooseKey("D/Bm"));
        Assert.StartsWith("Chosen by you.", clear.KeyHint);

        var tied = TiedKeyScreen();
        Assert.True(tied.ChooseKey("G/Em"));
        Assert.StartsWith("Chosen by you.", tied.KeyHint);
    }

}
