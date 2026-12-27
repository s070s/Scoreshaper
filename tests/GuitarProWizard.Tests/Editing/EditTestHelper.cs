using System.IO.Compression;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A command for tests: runs the given change on one beat of the first staff's first voice.</summary>
public sealed class TestEditCommand(int trackIndex, int barIndex, int beatIndex, Action<Beat> change, string description) : IEditCommand
{
    private BeatSnapshot? snapshot;

    public string Description => description;

    public EditResult Apply(Score score)
    {
        var beat = score.Tracks[trackIndex].Staves[0].Bars[barIndex].Voices[0].Beats[beatIndex];
        snapshot = BeatSnapshot.Take([beat]);
        change(beat);
        return BarRules.FinishAndCheck(snapshot);
    }

    public void Undo(Score score)
    {
        snapshot!.Restore();
        BarRules.Finish(snapshot.Bars);
    }
}

/// <summary>Save, reopen and compare for edit tests: what the editor shows must be what the saved file holds.</summary>
public static class EditTestHelper
{
    private const string MidiValuesEntry = "midi-values";
    private const string RangesEntry = "track-ranges";
    private const string KeyswitchMapsEntry = "keyswitch-maps";

    /// <summary>Applies the command, saves as Guitar Pro, reopens, and compares note by note and beat by beat with the expected alphaTex song.</summary>
    public static void AssertSavedAs(Score score, IEditCommand command, string expectedAlphaTex)
    {
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);

        var expected = TestSongs.FromAlphaTex(expectedAlphaTex);
        var content = new ExpectedContent(expected.MasterBars.Count, expected.Tracks.Count, ScoreFacts.CountNotes(expected));
        string problem = OutputValidator.CheckGuitarPro(GuitarProWriter.ToBytes(score), content, out var reopened);
        Assert.Equal("", problem);
        Assert.Equal(NoteFacts(expected), NoteFacts(reopened!));
        Assert.Equal(BeatFacts(expected), BeatFacts(reopened!));
    }

    /// <summary>Applies the command and checks that the song still saves as a MIDI file that opens.</summary>
    public static void AssertSavesAsMidi(Score score, IEditCommand command)
    {
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
        Assert.Equal("", OutputValidator.CheckMidi(MidiWriter.ToBytes(score)));
    }

    /// <summary>Applies, undoes and redoes with a history: the saved content and the next free note id must be the same as after the first apply.</summary>
    public static void AssertRedoRepeatsApply(Score score, IEditCommand command)
    {
        var history = new EditHistory(score);
        var result = history.Do(command);
        Assert.True(result.Success, result.Message);
        var afterApply = SavedContent(score);
        double nextIdAfterApply = NextNoteId(score);

        history.Undo();
        Assert.True(history.Redo().Success);

        Assert.Equal(afterApply, SavedContent(score));
        Assert.Equal(nextIdAfterApply, NextNoteId(score));
    }

    private static double NextNoteId(Score score) => ScoreFacts.AllNotes(score).Select(note => note.Id).DefaultIfEmpty(-1).Max() + 1;

    /// <summary>Applies and undoes the command; the saved Guitar Pro content must be the same as before.</summary>
    public static void AssertUndoRestoresBytes(Score score, IEditCommand command)
    {
        var before = SavedContent(score);
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
        command.Undo(score);
        Assert.Equal(before, SavedContent(score));
    }

    /// <summary>
    /// The saved Guitar Pro file as its zip entries (name, content). The zip headers hold the save time, so two saves
    /// of the same song differ in their bytes; the content of the entries is what must stay the same. The note ids in it come from alphaTab's one
    /// shared counter, which any test that creates notes at the same moment moves: compare it only with a save of the same song object (before an
    /// edit and after its undo), and two separately opened songs with <see cref="NoteFacts"/>.
    /// </summary>
    public static Dictionary<string, string> SavedContent(Score score)
    {
        using var zip = new ZipArchive(new MemoryStream(GuitarProWriter.ToBytes(score)));
        var content = new Dictionary<string, string>();
        foreach (var entry in zip.Entries)
        {
            using var reader = new StreamReader(entry.Open());
            content[entry.FullName] = reader.ReadToEnd();
        }

        // The exact MIDI values are not in the Guitar Pro file (it rounds them at save), so they are listed here: a change of them is a change of the song.
        content[MidiValuesEntry] = string.Join(";", ScoreFacts.AllNotes(score).Select(note => NotePerformances.Get(note)).Select(values =>
            values is null ? "-" : $"{values.Velocity}/{values.OffsetTicks}/{values.LengthTicks}/{values.Keyswitch}/{string.Join(",", values.Wheel)}"));
        // The pitch ranges of the tracks are not in the file either (they are kept beside it), so they are listed too.
        content[RangesEntry] = string.Join(";", score.Tracks.Select(track => $"{track.Index}:{(TrackRanges.Custom(track) is { } range ? $"{range.Low}-{range.High}" : "-")}"));
        content[KeyswitchMapsEntry] = string.Join(";", score.Tracks.Select(track => KeyswitchMaps.Of(track) is { } map ? $"{map.Text}/{map.LeadTicks}" : "-"));
        return content;
    }

    /// <summary>Every note's tie: the mark, and a link to the note before (&lt;) and to the note after (&gt;).</summary>
    public static string TieLinks(Score score) => string.Join(" ", ScoreFacts.AllNotes(score).Select(note =>
        $"{(note.TieOrigin is null ? "" : "<")}{(note.IsTieDestination ? "t" : ".")}{(note.TieDestination is null ? "" : ">")}"));

    /// <summary>Apply, Undo, Redo and Undo again: every Undo gives the old song back with both links of every tie, Redo gives the changed one again.</summary>
    public static void AssertUndoAndRedo(Score score, IEditCommand command)
    {
        var history = new EditHistory(score);
        var before = SavedContent(score);
        string tiesBefore = TieLinks(score);
        var result = history.Do(command);
        Assert.True(result.Success, result.Message);
        var after = SavedContent(score);
        string tiesAfter = TieLinks(score);

        Assert.True(history.Undo().Success);
        Assert.Equal(before, SavedContent(score));
        Assert.Equal(tiesBefore, TieLinks(score));
        Assert.True(history.Redo().Success);
        Assert.Equal(after, SavedContent(score));
        Assert.Equal(tiesAfter, TieLinks(score));
        Assert.True(history.Undo().Success);
        Assert.Equal(before, SavedContent(score));
        Assert.Equal(tiesBefore, TieLinks(score));
    }

    /// <summary>Every note with its place, string, fret, sounding pitch and length.</summary>
    public static List<(int Track, int Bar, int Voice, int Beat, double String, double Fret, double Pitch, int Duration)> NoteFacts(Score score)
    {
        var facts = new List<(int, int, int, int, double, double, double, int)>();
        foreach (var track in score.Tracks)
        {
            foreach (var voice in track.Staves.SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices))
            {
                facts.AddRange(voice.Beats.SelectMany(beat => beat.Notes.Select(note =>
                    ((int)track.Index, (int)voice.Bar.Index, (int)voice.Index, (int)beat.Index, note.String, note.Fret, note.RealValue, (int)beat.Duration))));
            }
        }

        return facts;
    }

    /// <summary>Every beat with its place, start, played and written length, dots, tuplet ratio, rest or not, and the strings of its tied notes.</summary>
    private static List<(int Track, int Staff, int Bar, int Voice, int Beat, double Start, double PlayedLength, int WrittenLength, int Dots, double Numerator, double Denominator, bool IsRest, string TiedStrings)> BeatFacts(Score score)
    {
        var facts = new List<(int, int, int, int, int, double, double, int, int, double, double, bool, string)>();
        foreach (var staff in score.Tracks.SelectMany(track => track.Staves))
        {
            // The file does not keep the length of a voice that holds nothing at all, so such a voice is left out.
            var usedVoices = staff.Bars.SelectMany(bar => bar.Voices).Where(voice => !voice.IsEmpty);
            facts.AddRange(usedVoices.SelectMany(voice => voice.Beats).Select(beat =>
                ((int)staff.Track.Index, (int)staff.Index, (int)beat.Voice.Bar.Index, (int)beat.Voice.Index, (int)beat.Index, beat.AbsolutePlaybackStart,
                    beat.PlaybackDuration, (int)beat.Duration, (int)beat.Dots, beat.TupletNumerator, beat.TupletDenominator, beat.Notes.Count == 0, TiedStrings(beat))));
        }

        return facts;
    }

    // One text, so that two beats compare by their content.
    private static string TiedStrings(Beat beat) => string.Join(",", beat.Notes.Where(note => note.IsTieDestination).Select(note => note.String).Order());
}
