using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Midi;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The result of reading a .mid file for the roll: the song, or a plain sentence saying why not.
/// <paramref name="Warning"/> is what the reading had to say about the song ("" for nothing).
/// </summary>
public sealed record RollMidiRead(MidiSong? Song, string Problem, string Warning = "");

/// <summary>
/// Notes of a MIDI file into the roll (FR-N21 drop a .mid on the roll, FR-N22 merge a MIDI file into the track), without any window. The notes keep their
/// pitch and loudness; starts and lengths are put on the roll's grid so the written bars stay clean, and each clip is one <see cref="RollChangeCommand"/>,
/// so one undo step. The file's tempo and time signature are not used: its beats are the song's beats.
/// </summary>
public static class RollMidiImport
{
    private const string NoNotes = "This MIDI file has no notes for this track.";
    private const string NoNotesAtAll = "This MIDI file has no notes.";
    private const string NoDrumChannel =
        "This MIDI file has several parts and none of them is on the drum channel (10), so ScoreShaper cannot tell which one is the drums.";
    private const string AllThere = "These notes are already in the track.";
    private const string Changes = "Add notes from a MIDI file";
    private const int DefaultStepTicks = 240;
    private const string ReadAsPlayed = "The file was read with the repeats written out, as the song plays.";

    private sealed record ClipNote(long Start, long Length, int Pitch, int Velocity);

    /// <summary>True for a file the roll takes as MIDI by its ending (a drag over the roll only accepts these; the Editor opens any other song file).</summary>
    public static bool HasMidiEnding(string path) => Path.GetExtension(path).ToLowerInvariant() is ".mid" or ".midi" or ".rmi" or ".kar";

    /// <summary>Reads the file; a file that is not a MIDI file, is damaged or cannot be opened gives a plain sentence and no song.</summary>
    public static RollMidiRead Read(string path)
    {
        try
        {
            var warnings = new List<string>();
            var song = MidiFileReader.Read(ScoreReader.ReadSongFile(path), warnings);
            return new RollMidiRead(song, "", string.Join(" ", warnings));
        }
        catch (Exception error)
        {
            return new RollMidiRead(null, NoticeNames.About(path, ReadFailures.DescribeAndLog(error, path, Path.GetFileName(path))));
        }
    }

    /// <summary>The line after the notes of a file went in, with what the reading warned about behind it.</summary>
    public static string AddedLine(int count, string path, string warning)
    {
        string fileName = Path.GetFileName(path);
        string added = NoticeNames.WithName($"Added {count} {(count == 1 ? "note" : "notes")} from {fileName}.", fileName);
        return warning.Length == 0 ? added : $"{added} {warning}";
    }

    /// <summary>
    /// What Merge MIDI and a dropped file hand back for the message line: the refusal of the edit as it is, else what the edit said and how many notes went in.
    /// </summary>
    public static EditResult AddedResult(bool isDone, string editSentence, int count, string path, string warning)
    {
        if (!isDone)
        {
            return EditResult.Refused(editSentence);
        }

        string added = count == 0 ? "" : AddedLine(count, path, warning);
        return EditResult.Done([]) with { Message = RollEditorKeys.JoinedMessage(editSentence, added) };
    }

    /// <summary>
    /// FR-N22: the notes of every part of the file that fits the track (<see cref="PartsFor"/>) go in at the time the file has them. A MIDI file made
    /// from a song has its repeats written out, so the file's time is counted along the bars of <paramref name="score"/> as they are played.
    /// </summary>
    public static RollKeyEdit Merge(RollModel model, RollKeyContext context, MidiSong song, Score score) =>
        Add(model, context, song, firstPartOnly: false, dropTick: null, PlayedBarsOf(score));

    /// <summary>FR-N21: the notes of the file's first part that fits the track go in with the first note at <paramref name="dropTick"/>, the others after it as in the file.</summary>
    public static RollKeyEdit Drop(RollModel model, RollKeyContext context, MidiSong song, long dropTick) => Add(model, context, song, firstPartOnly: true, dropTick, playedBars: null);

    private static RollKeyEdit Add(
        RollModel model, RollKeyContext context, MidiSong song, bool firstPartOnly, long? dropTick, List<int>? playedBars)
    {
        var parts = PartsFor(song, context.IsDrumStaff);
        if (parts.Count == 0)
        {
            return RollKeyEdit.Refused(NothingFits(song, context.IsDrumStaff));
        }

        var chosen = firstPartOnly ? parts.Take(1) : parts;
        int stepTicks = context.GridStepTicks > 0 ? context.GridStepTicks : DefaultStepTicks;
        var fileNotes = chosen.SelectMany(part => part.Notes).ToList();
        double exactStepTicks = context.TripletGrid.ExactStepTicks(stepTicks);
        var placed = InRollTicks(song, fileNotes, dropTick);
        var otherPasses = new List<MidiNote>();
        if (playedBars is not null)
        {
            (placed, otherPasses) = AlongWrittenBars(model.Time, playedBars, placed, exactStepTicks);
        }

        var clip = ClipNotes(model.Time, placed, exactStepTicks);
        var added = clip.Where(note => !model.HasNoteWrittenAt(note.Start, note.Pitch)).ToList();
        if (added.Count == 0)
        {
            return RollKeyEdit.Refused(AllThere);
        }

        var changes = added.Select(note => new RollNoteChange(note.Start, (int)note.Length, (int)note.Length, note.Pitch, Velocity: note.Velocity)).ToList();
        var command = new RollChangeCommand(
            context.TrackIndex, context.StaffIndex, context.VoiceIndex, [], changes, Changes, context.GridStepTicks, context.TripletGrid, addsBarsAtEnd: true);
        var area = new RollArea(added.Min(note => note.Start), added.Max(note => note.Start + note.Length), added.Min(note => note.Pitch), added.Max(note => note.Pitch));
        string message = playedBars is null ? "" : RepeatsSentence(LeftOutCount(model.Time, clip, otherPasses, exactStepTicks));
        return new RollKeyEdit(command, message, area);
    }

    /// <summary>The bars in the order they are played; null for a song that is played simply once from first to last.</summary>
    private static List<int>? PlayedBarsOf(Score score)
    {
        var played = PlayedBarOrder.Read(score);
        return played.SequenceEqual(Enumerable.Range(0, score.MasterBars.Count)) ? null : played;
    }

    /// <summary>The file's notes in the roll's ticks; a drop moves them so the first one stands at <paramref name="dropTick"/>.</summary>
    private static List<MidiNote> InRollTicks(MidiSong song, List<MidiNote> notes, long? dropTick)
    {
        double toRoll = (double)BeatChunker.TicksPerQuarter / song.TicksPerQuarter;
        long firstStart = (long)Math.Round(notes.Min(note => note.StartTick) * toRoll);
        long shift = dropTick is { } drop ? drop - firstStart : 0;
        return [.. notes.Select(note =>
        {
            long start = Math.Max(0, (long)Math.Round(note.StartTick * toRoll) + shift);
            long length = (long)Math.Round((note.EndTick - note.StartTick) * toRoll);
            return note with { StartTick = start, EndTick = start + length };
        })];
    }

    /// <summary>
    /// Notes timed along the played bars, moved to the written bars. A bar that is played several times takes its notes from the first pass that has
    /// any: two different passes on top of each other would give chords nobody played. The notes of the other passes are handed back too.
    /// </summary>
    private static (List<MidiNote> Taken, List<MidiNote> OtherPasses) AlongWrittenBars(
        RollTimeMap time, List<int> playedBars, List<MidiNote> notes, double stepTicks)
    {
        var playedStarts = new long[playedBars.Count + 1];
        for (int index = 0; index < playedBars.Count; index++)
        {
            int bar = playedBars[index];
            playedStarts[index + 1] = playedStarts[index] + time.BarEnd(bar) - time.BarStart(bar);
        }

        var moved = notes.Select(note => ToWrittenPlace(time, playedBars, playedStarts, note, stepTicks)).ToList();
        var firstPasses = moved.GroupBy(entry => entry.Bar).ToDictionary(group => group.Key, group => group.Min(entry => entry.PlayedIndex));
        var taken = moved.Where(entry => entry.PlayedIndex == firstPasses[entry.Bar]).Select(entry => entry.Note).ToList();
        var others = moved.Where(entry => entry.PlayedIndex != firstPasses[entry.Bar]).Select(entry => entry.Note).ToList();
        return (taken, others);
    }

    /// <summary>The written bar of a note, its place among the played bars, and the note moved there; behind the last played bar it follows the last written one.</summary>
    private static (int Bar, int PlayedIndex, MidiNote Note) ToWrittenPlace(
        RollTimeMap time, List<int> playedBars, long[] playedStarts, MidiNote note, double stepTicks)
    {
        // A note a hair early snaps onto the next bar line, and the bar played next may be another than the one written next.
        long snapsTo = note.StartTick + (long)(stepTicks / 2);
        int found = Array.BinarySearch(playedStarts, snapsTo);
        int index = found >= 0 ? found : ~found - 1;
        bool isBehindTheEnd = index >= playedBars.Count;
        int bar = isBehindTheEnd ? time.BarCount : playedBars[index];
        long writtenStart = isBehindTheEnd ? time.SongEnd : time.BarStart(bar);
        long playedStart = isBehindTheEnd ? playedStarts[^1] : playedStarts[index];
        long start = writtenStart + Math.Max(0, note.StartTick - playedStart);
        return (bar, index, note with { StartTick = start, EndTick = start + note.EndTick - note.StartTick });
    }

    /// <summary>The notes of later passes that no note taken stands for (same start on the grid and same pitch).</summary>
    private static int LeftOutCount(RollTimeMap time, List<ClipNote> taken, List<MidiNote> otherPasses, double stepTicks)
    {
        var takenPlaces = taken.Select(note => (note.Start, note.Pitch)).ToHashSet();
        return otherPasses.Select(note => OnGrid(time, note, stepTicks)).Count(note => !takenPlaces.Contains((note.Start, note.Pitch)));
    }

    private static string RepeatsSentence(int leftOut)
    {
        if (leftOut == 0)
        {
            return ReadAsPlayed;
        }

        string what = leftOut == 1 ? "note of later repeats was different and was left out. To keep it" : "notes of later repeats were different and were left out. To keep them";
        return $"{ReadAsPlayed} {leftOut} {what}, write the repeats out first with the preset Whole songs, repeat signs written out.";
    }

    /// <summary>
    /// Drum parts (channel 10) for a drum track, the others for the rest. A music program writes a drum clip on channel 1: on a drum track the only
    /// part of a file without a drum channel is read as drum numbers (R2-U07-002).
    /// </summary>
    private static List<MidiPart> PartsFor(MidiSong song, bool isDrumStaff)
    {
        var withNotes = song.Parts.Where(part => part.Notes.Count > 0).ToList();
        var fitting = withNotes.Where(part => part.IsDrums == isDrumStaff).ToList();
        bool isDrumClip = isDrumStaff && fitting.Count == 0 && withNotes.Count == 1;
        return isDrumClip ? withNotes : fitting;
    }

    private static string NothingFits(MidiSong song, bool isDrumStaff)
    {
        if (!isDrumStaff)
        {
            return NoNotes;
        }

        return song.Parts.Any(part => part.Notes.Count > 0) ? NoDrumChannel : NoNotesAtAll;
    }

    /// <summary>
    /// The notes in the roll's ticks, on the grid, one per start and pitch (the longest wins, then the loudest), and no note running into the next note
    /// of its own pitch.
    /// </summary>
    private static List<ClipNote> ClipNotes(RollTimeMap time, List<MidiNote> notes, double stepTicks)
    {
        var onGrid = notes
            .Select(note => OnGrid(time, note, stepTicks))
            .Where(note => note.Pitch is >= 0 and <= RollViewport.MaxPitch)
            .GroupBy(note => (note.Start, note.Pitch))
            .Select(group => group.OrderByDescending(note => note.Length).ThenByDescending(note => note.Velocity).First())
            .ToList();

        var result = new List<ClipNote>();
        foreach (var pitchNotes in onGrid.GroupBy(note => note.Pitch))
        {
            var ordered = pitchNotes.OrderBy(note => note.Start).ToList();
            for (int index = 0; index < ordered.Count; index++)
            {
                long room = index + 1 < ordered.Count ? ordered[index + 1].Start - ordered[index].Start : long.MaxValue;
                result.Add(ordered[index] with { Length = Math.Min(ordered[index].Length, room) });
            }
        }

        return [.. result.Where(note => note.Length > 0).OrderBy(note => note.Start).ThenBy(note => note.Pitch)];
    }

    private static ClipNote OnGrid(RollTimeMap time, MidiNote note, double stepTicks)
    {
        long start = note.StartTick;
        long length = note.EndTick - note.StartTick;
        long steps = Math.Max(1, (long)Math.Round(length / stepTicks));
        long snappedStart = time.BarCount == 0 ? start : RollGrid.Snap(time, start, stepTicks, allowsPastEnd: true);
        int velocity = Math.Clamp(note.Velocity, NotePerformance.MinVelocity, NotePerformance.MaxVelocity);
        return new ClipNote(snappedStart, (long)Math.Round(steps * stepTicks), note.Pitch, velocity);
    }
}
