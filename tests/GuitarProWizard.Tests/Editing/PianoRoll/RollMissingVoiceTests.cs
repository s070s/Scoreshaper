using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Pitch;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollTupletSupport;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>The roll writes into voice 2, 3 or 4 of a track that has one voice: the voice places are made with the notes (R6-G13-001).</summary>
public class RollMissingVoiceTests
{
    private const int Bar = 4 * Quarter;
    private const int Pitch = 52;

    private static EditorScreen Open() => Screen(":4 3.5 5.5 7.5 8.5 | r.1 | r.1");

    private static RollChangeCommand Draw(int voice, long start, int ticks, int pitch = Pitch, bool addsBarsAtEnd = false) =>
        new(0, 0, voice, [], [NewNote(start, ticks, pitch)], "Add note", 240, default, addsBarsAtEnd);

    private static IEditCommand CommandFor(EditorScreen screen, string way, int voice)
    {
        var model = RollModel.Build(screen.Score, 0, 0, voice);
        var context = new RollKeyContext(0, 0, voice, false, 240, default);
        var staff = screen.Score.Tracks[0].Staves[0];
        return way switch
        {
            "drawn" => Draw(voice, Bar + Quarter, 480),
            "stepped" => RollStepEntry.EnterChord(model, context, Bar + Quarter, [Pitch], velocity: 90).Command!,
            "stamped" => RollChordStamp.StampEdit(staff, model, Bar + Quarter, 480, Pitch, RollChordStamp.DefaultType, 0, ChordVoicing.GuitarShape, 240, default)!.Command,
            "pasted" => RollOperations.PasteAt(model, CopiedFirstNote(screen), Bar + Quarter, stepTicks: 240).Command!,
            _ => new RollRecordTakeCommand(0, 0, voice, TakeOverTwoBars(), 240),
        };
    }

    private static IReadOnlyList<RollClipboardNote> CopiedFirstNote(EditorScreen screen)
    {
        var model = RollModel.Build(screen.Score, 0, 0);
        return RollOperations.Copy(screen.Score, model, [model.NotesInBar(0)[0].Item]);
    }

    private static RollTake TakeOverTwoBars() =>
        new(0, 3 * Bar,
            [new RecordedNote(Pitch, 90, Bar + Quarter, 480, Bar + Quarter, 480), new RecordedNote(Pitch, 90, 2 * Bar, 960, 2 * Bar, 960)],
            []);

    /// <summary>The beats with notes of one voice of one bar as "start:pitch count"; "" for a voice without notes.</summary>
    private static string Notes(Score score, int bar, int voice)
    {
        var parts = new List<string>();
        double cursor = 0;
        foreach (var beat in score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats)
        {
            if (beat.Notes.Count > 0)
            {
                parts.Add($"{Math.Round(cursor)}:{beat.Notes.Count}");
            }

            cursor += beat.DisplayDuration;
        }

        return string.Join(" ", parts);
    }

    private static bool IsUnused(Score score, int bar, int voice) => score.Tracks[0].Staves[0].Bars[bar].Voices[voice].IsEmpty;

    private static void AssertOnlyVoiceWritten(Score score, int voice, string firstVoiceBefore, params int[] barsWithNotes)
    {
        Assert.Equal(firstVoiceBefore, Describe(score));
        foreach (var bar in score.Tracks[0].Staves[0].Bars)
        {
            int index = (int)bar.Index;
            Assert.Equal(voice + 1, bar.Voices.Count);
            Assert.Equal(!barsWithNotes.Contains(index), IsUnused(score, index, voice));
            Assert.All(Enumerable.Range(1, voice - 1), between => Assert.True(IsUnused(score, index, between)));
        }
    }

    [Theory]
    [InlineData("drawn", 1)]
    [InlineData("drawn", 2)]
    [InlineData("stepped", 1)]
    [InlineData("stepped", 2)]
    [InlineData("stamped", 1)]
    [InlineData("stamped", 2)]
    [InlineData("pasted", 1)]
    [InlineData("pasted", 2)]
    public void ANoteIntoAVoiceTheTrackDoesNotHave_MakesTheVoiceInItsBarOnly(string way, int voice)
    {
        var screen = Open();
        string firstVoice = Describe(screen.Score);
        var command = CommandFor(screen, way, voice);

        EditTestHelper.AssertUndoAndRedo(screen.Score, command);
        Assert.True(command.Apply(screen.Score).Success);

        Assert.StartsWith("960:", Notes(screen.Score, 1, voice));
        AssertOnlyVoiceWritten(screen.Score, voice, firstVoice, 1);
        Assert.Equal(voice + 1, TestSongs.RoundTrip(screen.Score).Tracks[0].Staves[0].Bars[1].Voices.Count);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ATakeOverSeveralBars_IsWrittenIntoTheNewVoice(int voice)
    {
        var screen = Open();
        string firstVoice = Describe(screen.Score);
        var command = CommandFor(screen, "take", voice);

        EditTestHelper.AssertUndoAndRedo(screen.Score, command);
        Assert.True(command.Apply(screen.Score).Success);

        Assert.Equal("960:1", Notes(screen.Score, 1, voice));
        Assert.Equal("0:1", Notes(screen.Score, 2, voice));
        AssertOnlyVoiceWritten(screen.Score, voice, firstVoice, 1, 2);
    }

    [Fact]
    public void ANoteAfterTheEndOfTheSong_AddsItsBarAndTheVoice_AndOneUndoTakesBoth()
    {
        var screen = Open();
        var command = Draw(1, (3 * Bar) + Quarter, 480, addsBarsAtEnd: true);

        EditTestHelper.AssertUndoRestoresBytes(screen.Score, command);
        Assert.True(command.Apply(screen.Score).Success);

        Assert.Equal(4, screen.Score.MasterBars.Count);
        Assert.Equal("960:1", Notes(screen.Score, 3, 1));
        Assert.True(IsUnused(screen.Score, 0, 1));
    }

    [Fact]
    public void ANoteHeldIntoTheNextBar_IsWrittenInBothBarsOfTheNewVoice()
    {
        var screen = Open();
        var command = Draw(1, Bar + (3 * Quarter), 2 * Quarter);

        EditTestHelper.AssertUndoAndRedo(screen.Score, command);
        Assert.True(command.Apply(screen.Score).Success);

        Assert.Equal("2880:1", Notes(screen.Score, 1, 1));
        Assert.Equal("0:1", Notes(screen.Score, 2, 1));
        Assert.True(IsUnused(screen.Score, 0, 1));
    }

    [Fact]
    public void ARefusedNote_LeavesNoVoicePlaceBehind()
    {
        var screen = Open();
        var saved = EditTestHelper.SavedContent(screen.Score);

        var result = Draw(2, Bar, 480, pitch: 20).Apply(screen.Score);

        Assert.False(result.Success);
        Assert.Equal(saved, EditTestHelper.SavedContent(screen.Score));
        Assert.All(screen.Score.Tracks[0].Staves[0].Bars, bar => Assert.Single(bar.Voices));
    }
}
