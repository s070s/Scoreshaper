using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class ChangeDurationCommandTests
{
    private const string FourQuarters = "1.6 2.6 3.6 4.6 |";
    private const int Quarter = 960;
    private const int Eighth = 480;

    private static ChangeDurationCommand SetLength(int ticks, params int[] beats) => new(Items(beats), false, ticks, false);

    private static ChangeDurationCommand Percent(int percent, params int[] beats) => new(Items(beats), true, percent, false);

    private static List<SelectedItem> Items(int[] beats) => [.. beats.Select(beat => new SelectedItem(Beat(0, beat), null))];

    /// <summary>The MIDI sound length of each note of the first track, in order; null = the note has no value of its own.</summary>
    private static List<int?> SoundLengths(Score score) => [.. ScoreFacts.AllNotes(score).Select(note => NotePerformances.Get(note)?.LengthTicks)];

    [Fact]
    public void SetLength_GivesEverySelectedNoteThatSoundLength_AndLeavesTheOthersAndTheNotation()
    {
        var score = TestSongs.FromAlphaTex(Song(FourQuarters));
        var notation = EditTestHelper.NoteFacts(score);

        var result = SetLength(Eighth, 0, 2).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal([Eighth, null, Eighth, null], SoundLengths(score));
        Assert.Equal(notation, EditTestHelper.NoteFacts(score));
    }

    [Fact]
    public void Percent_ScalesTheSoundLengthTheNoteHasNow()
    {
        var score = TestSongs.FromAlphaTex(Song(FourQuarters));

        Assert.True(Percent(50, 0, 1, 2, 3).Apply(score).Success);
        Assert.Equal([Eighth, Eighth, Eighth, Eighth], SoundLengths(score));

        Assert.True(Percent(50, 0).Apply(score).Success);
        Assert.Equal(Eighth / 2, SoundLengths(score)[0]);
    }

    [Fact]
    public void WithoutOverlap_TheSoundStopsAtTheNextNoteStart_InTheSameVoiceAndInOtherVoices()
    {
        // Voice 1 holds a whole note; voice 2 plays a note on the second beat, so the whole note is cut there. The note of voice 2 has room (the next note starts in the next bar) and keeps the length asked for.
        var score = TestSongs.FromAlphaTex(Song("1.6.1 | 2.6.1 | \\voice r.4 5.5.4 r.2 | 7.5.1 |"));
        var wholeNote = new SelectedItem(Beat(0, 0), null);
        var voiceTwoNote = new SelectedItem(new BeatPosition(0, 0, 0, 1, 1), null);

        var result = new ChangeDurationCommand([wholeNote, voiceTwoNote], false, 2 * Quarter, false).Apply(score);

        Assert.True(result.Success, result.Message);
        var bar = score.Tracks[0].Staves[0].Bars[0];
        Assert.Equal(Quarter, NotePerformances.Get(bar.Voices[0].Beats[0].Notes[0])!.LengthTicks);
        Assert.Equal(2 * Quarter, NotePerformances.Get(bar.Voices[1].Beats[1].Notes[0])!.LengthTicks);
    }

    [Fact]
    public void WithoutOverlap_AClampedLengthThatEqualsTheWrittenLengthStoresNothing()
    {
        var score = TestSongs.FromAlphaTex(Song(FourQuarters));

        Assert.True(SetLength(5 * Quarter, 0, 3).Apply(score).Success);

        Assert.Equal([null, null, null, 5 * Quarter], SoundLengths(score));
    }

    [Fact]
    public void ANoteTiedFromAnotherNoteIsLeft_TheOriginCarriesTheWholeSound()
    {
        var score = TestSongs.FromAlphaTex(Song("1.6 -.6 3.6 4.6 |"));

        Assert.True(SetLength(Eighth, 0, 1).Apply(score).Success);

        Assert.Equal([Eighth, null, null, null], SoundLengths(score));
    }

    [Fact]
    public void ASoundLengthIsExactInAMidiSave()
    {
        var score = TestSongs.FromAlphaTex(Song(FourQuarters));
        Assert.True(SetLength(Eighth, 1).Apply(score).Success);

        var lengths = MidiFile.Read(new MemoryStream(GuitarProWizard.Core.Export.MidiWriter.ToBytes(score))).GetNotes().OrderBy(note => note.Time).Select(note => (int)note.Length).ToList();

        Assert.Equal([Quarter, Eighth, Quarter, Quarter], lengths);
    }

    [Fact]
    public void WithOverlap_TheSoundRunsPastTheNextNote_ExactInAMidiSave()
    {
        var score = TestSongs.FromAlphaTex(Song(FourQuarters));

        Assert.True(new ChangeDurationCommand(Items([0]), false, 3 * Quarter, true).Apply(score).Success);

        Assert.Equal([3 * Quarter, null, null, null], SoundLengths(score));
        var notes = MidiFile.Read(new MemoryStream(GuitarProWizard.Core.Export.MidiWriter.ToBytes(score))).GetNotes().OrderBy(note => note.Time).ToList();
        Assert.Equal(3 * Quarter, notes[0].Length);
        Assert.Equal(Quarter, notes[1].Time);
    }

    [Fact]
    public void WithOverlap_AGuitarProSaveSetsLetRingAndWarnsOnce_WhileTheEditorKeepsTheExactLength()
    {
        using var folder = new TempFolder("changeduration");
        var score = TestSongs.FromAlphaTex(Song(FourQuarters));
        Assert.True(new ChangeDurationCommand(Items([0, 1]), false, 3 * Quarter, true).Apply(score).Success);
        string target = Path.Combine(folder.Path, "song.gp");
        var saver = new SongSaver(path => { File.Delete(path); return ""; }, _ => true, null, false);

        Assert.Equal("", saver.Save(score, target, null, out string warning));

        var reopened = ScoreFacts.AllNotes(ScoreReader.LoadFile(target)).ToList();
        Assert.Equal([true, true, false, false], reopened.Select(note => note.IsLetRing));
        Assert.Equal(1, warning.Split("let ring").Length - 1);
        Assert.Contains("longer sound became let ring (2 notes)", warning, StringComparison.Ordinal);
        var first = ScoreFacts.AllNotes(score).First();
        Assert.Equal(3 * Quarter, NotePerformances.Get(first)!.LengthTicks);
        Assert.False(first.IsLetRing);
    }

    [Fact]
    public void Refuses_AnEmptySelection_AGivenLengthOfZero_AndASettingThatChangesNothing()
    {
        AssertRefused(Song(FourQuarters), SetLength(Eighth), "Nothing is selected.");
        AssertRefused(Song(FourQuarters), SetLength(0, 0), "Give a length of 1 tick or more (960 = one beat).");
        AssertRefused(Song(FourQuarters), Percent(0, 0), "Give a percentage of 1 or more.");
        AssertRefused(Song(FourQuarters), SetLength(Quarter, 0), "No selected note changes with these settings.");
        AssertRefused(Song(FourQuarters), Percent(100, 0, 1), "No selected note changes with these settings.");
    }

    [Fact]
    public void Undo_RestoresTheSongExactly_AndRedoRepeatsTheChange()
    {
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(Song(FourQuarters)), SetLength(Eighth, 0, 1));
        EditTestHelper.AssertRedoRepeatsApply(TestSongs.FromAlphaTex(Song(FourQuarters)), Percent(50, 0, 1));
    }
}
