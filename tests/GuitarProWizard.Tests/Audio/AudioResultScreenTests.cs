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

    private AudioResultScreen Screen(int? songLimit = null) => new(Job(), AudioKind.Guitar, "C:\\music\\Riff take 2.wav", temp.Path, songLimit);

    private static double WrittenTempo(string path) => ScoreReader.LoadFile(path).MasterBars[0].TempoAutomations[0].Value;

    [Fact]
    public void Numbers_AreFoundSureAndToCheck()
    {
        var screen = Screen();

        Assert.Equal((8, 7, 1), (screen.NotesFound, screen.NotesSure, screen.NotesToCheck));
    }

    private AudioResultScreen ScreenOf(AudioKind kind, params (int Pitch, bool Sure)[] found)
    {
        var notes = found.Select((note, index) =>
            new FoundNote(note.Pitch, index * FoundBeat, index * FoundBeat + NoteSeconds, note.Sure, note.Pitch, AfterBend: false)).ToList();
        var job = new AudioJobResult(notes, Beats(16, FoundBeat), 120,
            new TempoChoice(60, Beats(16, FoundBeat * 2)), new TempoChoice(240, Beats(32, FoundBeat / 2)));
        return new AudioResultScreen(job, kind, "C:\\music\\Riff take 2.wav", temp.Path);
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
        var result = screen.Leave();

        Assert.Equal(expected, WrittenTempo(result.Path), 0);
    }

    [Fact]
    public async Task ChooseTempoAsync_BuildsTheSongForTheTempoLikeChooseTempo()
    {
        var screen = Screen();

        string problem = await screen.ChooseTempoAsync(AudioTempo.Double);

        Assert.Equal("", problem);
        Assert.Equal(AudioTempo.Double, screen.Tempo);
        Assert.Equal("240 bpm", screen.TempoText);
    }

    [Fact]
    public void TempoShown_IsTheStartingTempoOfTheBuiltSong_NotTheTempoFound()
    {
        // The beats are 0.52 s apart (about 115 bpm) while the tempo found says 120: the song follows the beats.
        var notes = GMajorScale.Select((pitch, index) =>
            new FoundNote(pitch, index * FoundBeat, index * FoundBeat + NoteSeconds, Sure: true, pitch, AfterBend: false)).ToList();
        var job = new AudioJobResult(notes, Beats(16, 0.52), 120,
            new TempoChoice(60, Beats(16, 1.04)), new TempoChoice(240, Beats(32, 0.26)));
        var screen = new AudioResultScreen(job, AudioKind.Guitar, "C:\\music\\Riff.wav", temp.Path);

        string foundShown = screen.FoundTempoNumber;
        screen.ChooseTempo(AudioTempo.Half);

        Assert.NotEqual("120", foundShown);
        Assert.Equal(foundShown, screen.FoundTempoNumber);
        Assert.Equal(screen.TempoText, $"{Math.Round(WrittenTempo(screen.Leave().Path))} bpm");
    }

    [Fact]
    public void Tempo_DoubleThenHalf_WritesTheHalf()
    {
        var screen = Screen();

        screen.ChooseTempo(AudioTempo.Double);
        screen.ChooseTempo(AudioTempo.Half);

        Assert.Equal(AudioTempo.Half, screen.Tempo);
        Assert.Equal("60 bpm", screen.TempoText);
        Assert.Equal(60, WrittenTempo(screen.Leave().Path), 0);
    }

    [Fact]
    public void Key_IsSuggestedByTheKeyRuleAndWrittenWhenLeft()
    {
        var screen = Screen();

        Assert.Equal("Key: G Major or E Minor (suggested)", screen.KeyText);
        var reopened = ScoreReader.LoadFile(screen.Leave().Path);

        Assert.Equal(Gmajor, (int)reopened.MasterBars[0].KeySignature);
    }

    [Fact]
    public void Key_ConfirmedByTheUserIsWritten()
    {
        var screen = Screen();

        Assert.True(screen.ChooseKey("D/Bm"));

        Assert.Equal("Key: D Major", screen.KeyText);
        var reopened = ScoreReader.LoadFile(screen.Leave().Path);
        Assert.Equal(KeyNames.TryParse("D/Bm", out var expected) ? expected.Signature : 99, (int)reopened.MasterBars[0].KeySignature);
    }

    [Fact]
    public void Key_NotAKey_IsRefused()
    {
        var screen = Screen();

        Assert.False(screen.ChooseKey("H/Xm"));
        Assert.Equal("Key: G Major or E Minor (suggested)", screen.KeyText);
        Assert.Null(screen.PickedKey);
    }

    /// <summary>C D E G A: every note is in C, F and G major, so no key is the best one.</summary>
    private AudioResultScreen TiedKeyScreen()
    {
        int[] pentatonic = [48, 50, 52, 55, 57];
        var notes = pentatonic.Select((pitch, index) =>
            new FoundNote(pitch, index * FoundBeat, index * FoundBeat + NoteSeconds, Sure: true, pitch, AfterBend: false)).ToList();
        var job = new AudioJobResult(notes, Beats(16, FoundBeat), 120,
            new TempoChoice(60, Beats(16, FoundBeat * 2)), new TempoChoice(240, Beats(32, FoundBeat / 2)));
        return new AudioResultScreen(job, AudioKind.Guitar, "C:\\music\\Riff take 2.wav", temp.Path);
    }

    [Fact]
    public void Key_Tied_IsNotClearAndNoKeyIsWrittenUntilTheUserChooses()
    {
        var screen = TiedKeyScreen();

        Assert.Equal("Key: not clear", screen.KeyText);
        Assert.Null(screen.Key);
        Assert.Equal("The song fits C Major or A Minor, F Major or D Minor and G Major or E Minor equally. Choose one, or leave it to the editor.", screen.KeyHint);
        Assert.Null(screen.PickedKey);
        Assert.Equal(0, (int)ScoreReader.LoadFile(screen.Leave().Path).MasterBars[0].KeySignature);
    }

    [Fact]
    public void Key_Tied_ChosenByTheUserIsShownAndWritten()
    {
        var screen = TiedKeyScreen();

        Assert.True(screen.ChooseKey("G/Em"));

        Assert.Equal("Key: G Major", screen.KeyText);
        Assert.Equal(Gmajor, (int)ScoreReader.LoadFile(screen.Leave().Path).MasterBars[0].KeySignature);
    }

    [Fact]
    public void Key_ChosenAsAMinorKey_IsWrittenWithItsSignatureAndAsMinor()
    {
        var screen = TiedKeyScreen();

        Assert.True(screen.ChooseKey("E Minor"));

        var first = ScoreReader.LoadFile(screen.Leave().Path).MasterBars[0];
        Assert.Equal("Key: E Minor", screen.KeyText);
        Assert.Equal((Gmajor, KeySignatureType.Minor), ((int)first.KeySignature, first.KeySignatureType));
    }

    [Fact]
    public void Leave_SecondTimeDoesNotWriteAgain()
    {
        var screen = Screen();

        var first = screen.Leave();
        screen.ChooseTempo(AudioTempo.Half);
        var second = screen.Leave();

        Assert.True(first.Saved);
        Assert.Equal(first.Path, second.Path);
        Assert.Single(Directory.GetFiles(Path.Combine(temp.Path, "From audio")));
        Assert.Equal(120, WrittenTempo(first.Path), 0);
    }

    [Fact]
    public void Leave_ExistingFileWithTheSameNameIsNotOverwritten()
    {
        string folder = Path.Combine(temp.Path, "From audio");
        Directory.CreateDirectory(folder);
        string existing = Path.Combine(folder, "Riff take 2.gp");
        File.WriteAllText(existing, "my own song");

        var result = Screen().Leave();

        Assert.Equal(Path.Combine(folder, "Riff take 2 (2).gp"), result.Path);
        Assert.Equal("my own song", File.ReadAllText(existing));
    }

    [Fact]
    public void Leave_WritesASongThatReopensAndCarriesTheCheckEntryThatKeepsItOutOfRuns()
    {
        var result = Screen().Leave();

        Assert.Equal(8, ScoreReader.LoadFile(result.Path).Tracks[0].Staves[0].Bars.Sum(bar => bar.Voices[0].Beats.Sum(beat => beat.Notes.Count)));
        var check = AudioCheckFile.Read(result.Path);
        Assert.NotNull(check);
        Assert.False(check.Checked);
        Assert.Single(check.UnsureNotes);
        Assert.StartsWith(AudioCheckFile.NeedsCheckingStart, AudioCheckFile.SkipReason(result.Path));
    }

    [Fact]
    public void Leave_OverTheDemoLimit_IsNotAWriteAndCanBeTriedAgain()
    {
        var screen = Screen(songLimit: 0);

        var result = screen.Leave();

        Assert.False(result.Saved);
        Assert.NotEqual("", result.Problem);
        Assert.False(Directory.Exists(Path.Combine(temp.Path, "From audio")));
    }

    [Fact]
    public void SaveLine_SaysWhereAndThatTheSongStaysOutOfRuns()
    {
        Assert.Equal(
            "Later or Check the notes saves it in Your songs \\ From audio as Riff take 2.gp (a number is added when that name is taken). It stays out of runs until its 1 note is checked.",
            Screen().SaveLine);
    }
}
