using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Sound changes that stand inside a bar, on another voice or staff, or repeat an earlier one.</summary>
[Collection(AlphaTabCollection.Name)]
public class InsideSoundChangeTests
{
    private const int Violin = 40;
    private const int Viola = 41;
    private const int Overdriven = 29;
    private const string Bar = "3.6 3.6 3.6 3.6 | ";

    private static EditorScreen Open(Score? score = null)
    {
        score ??= TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 " + string.Concat(Enumerable.Repeat(Bar, 7)));
        return new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
    }

    private static void Add(Score score, int bar, int beat, int program, int voice = 0, int staff = 0) =>
        score.Tracks[0].Staves[staff].Bars[bar].Voices[voice].Beats[beat].Automations.Add(Automation.BuildInstrumentAutomation(false, 0, program));

    /// <summary>Every sound change as "bar.beat:sound", with "v2" for the second voice and "s2" for the second staff.</summary>
    private static string Changes(Score score) => string.Join(" ", score.Tracks[0].Staves.SelectMany((staff, staffIndex) =>
        staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Automations
            .Where(mark => mark.Type == AutomationType.Instrument && beat.Voice.Bar.Index > 0)
            .Select(mark => $"{beat.Voice.Bar.Index + 1}.{beat.Index + 1}:{mark.Value}{(beat.Voice.Index > 0 ? "v2" : "")}{(staffIndex > 0 ? "s2" : "")}"))));

    private static void AssertRun(EditorScreen screen, IEditCommand command, string after)
    {
        var before = EditTestHelper.SavedContent(screen.Score);
        string changesBefore = Changes(screen.Score);

        var result = screen.Apply(command);

        Assert.True(result.Success, result.Message);
        Assert.Equal(after, Changes(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.Equal(changesBefore, Changes(screen.Score));
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    private static string Preview(EditorScreen screen, int bar, string sound)
    {
        screen.Cursor.GoToBar(bar, 0);
        return TrackTools.SoundChangePreview(screen, ToolValues.Defaults(TrackTools.SoundChangeFields).With("sound", sound));
    }

    private static List<int> ProgramChanges(Score score)
    {
        using var stream = new MemoryStream(MidiWriter.ToBytes(score));
        return [.. MidiFile.Read(stream).GetTrackChunks().SelectMany(chunk => chunk.Events).OfType<ProgramChangeEvent>().Select(change => (int)change.ProgramNumber)];
    }

    [Fact]
    public void AChangeOnBeatTwoOnly_IsTakenOff_AlsoInTheMidiFile()
    {
        var screen = Open();
        Add(screen.Score, 1, 1, Violin);

        Assert.Equal("The change on beat 2 is taken off.", Preview(screen, 1, TrackTools.BackToTrackSound));
        AssertRun(screen, new RemoveSoundChangeCommand(0, 1), "");
        Assert.Contains(Violin, ProgramChanges(screen.Score));
        Assert.True(screen.Apply(new RemoveSoundChangeCommand(0, 1)).Success);
        Assert.DoesNotContain(Violin, ProgramChanges(screen.Score));
    }

    [Fact]
    public void TheSameSoundOnTwoBeats_GoesInOneStep()
    {
        var screen = Open();
        Add(screen.Score, 1, 0, Violin);
        Add(screen.Score, 1, 1, Violin);

        AssertRun(screen, new RemoveSoundChangeCommand(0, 1), "");
    }

    private static EditorScreen Repeated()
    {
        var screen = Open();
        Add(screen.Score, 2, 0, Violin);
        Add(screen.Score, 4, 0, Violin);
        Add(screen.Score, 6, 0, Viola);
        return screen;
    }

    [Fact]
    public void TakingOff_AlsoTakesTheRepeats_UpToAnotherSound() => AssertRun(Repeated(), new RemoveSoundChangeCommand(0, 2), "7.1:41");

    [Fact]
    public void ANewSoundOnABarWithoutAChange_AlsoHoldsBehindTheRepeat()
    {
        var screen = Repeated();

        Assert.Equal("A plays Overdriven guitar from bar 4 until bar 7; the name is written above the bar.", Preview(screen, 3, "Overdriven guitar"));
        AssertRun(screen, new SetSoundChangeCommand(0, 3, Overdriven), "3.1:40 4.1:29 5.1:29 7.1:41");
    }

    [Fact]
    public void ANewSound_LeavesAChangeToAnotherSoundInsideTheBar_AndNamesIt()
    {
        var screen = Open();
        Add(screen.Score, 1, 2, Viola);

        Assert.Equal($"A plays Overdriven guitar from bar 2 until beat 3 of this bar, which changes to {InstrumentFamilies.SoundName(Viola)}; the name is written above the bar.",
            Preview(screen, 1, "Overdriven guitar"));
        AssertRun(screen, new SetSoundChangeCommand(0, 1, Overdriven), "2.1:29 2.3:41");
    }

    [Fact]
    public void InTheFirstBar_ALaterChangeIsTakenOff_AndANewOneIsRefused()
    {
        var screen = Open();
        Add(screen.Score, 0, 2, Violin);

        Assert.Equal(SoundChangeSpotFirstBar, screen.Apply(new SetSoundChangeCommand(0, 0, Viola)).Message);
        Assert.Equal("The change on beat 3 is taken off.", Preview(screen, 0, TrackTools.BackToTrackSound));
        Assert.True(screen.Apply(new RemoveSoundChangeCommand(0, 0)).Success);
        Assert.Equal(SoundChangeSpotFirstBar, screen.Apply(new RemoveSoundChangeCommand(0, 0)).Message);
    }

    private const string SoundChangeSpotFirstBar = "The first bar has the track's own sound: change it with Sound in the track's menu.";

    [Fact]
    public void AChangeInVoiceTwo_IsFound()
    {
        var screen = Open();
        Assert.True(new MoveToVoiceCommand([new SelectedItem(new BeatPosition(0, 0, 1, 0, 1), null)], 2).Apply(screen.Score).Success);
        Add(screen.Score, 1, 1, Violin, voice: 1);

        AssertRun(screen, new RemoveSoundChangeCommand(0, 1), "");
    }

    [Fact]
    public void AChangeOnTheSecondStaff_IsFound()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"P\" \\instrument piano \\tuning E4 B3 G3 D3 A2 E2 :4 " + Bar + Bar);
        Assert.True(new SetStavesCommand(0, true).Apply(score).Success);
        var screen = Open(score);
        Add(score, 1, 0, Violin, staff: 1);

        AssertRun(screen, new RemoveSoundChangeCommand(0, 1), "");
    }

    [Fact]
    public void ADrumTrack_HasNoSoundChangeToTakeOff()
    {
        var screen = Open(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 42 38 42 | 36 42 38 42 |"));

        Assert.Equal("A drum track has no strings, tuning or sound to change.", screen.Apply(new RemoveSoundChangeCommand(0, 1)).Message);
    }
}
