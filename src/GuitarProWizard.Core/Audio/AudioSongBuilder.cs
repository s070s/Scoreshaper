using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Core.Audio;

/// <summary>
/// What the add-on was unsure of (or heard differently) at one note of the song. It is a plain value (track, bar, place in the
/// bar, pitch, string), so the song file can store it and find the note again.
/// </summary>
/// <param name="Track">Track index in the song.</param>
/// <param name="Bar">Bar index, counted from 0.</param>
/// <param name="TickInBar">Where the note starts in the bar, in song ticks (<see cref="TicksPerQuarter"/> to a quarter note).</param>
/// <param name="Pitch">The MIDI pitch of the song note (the General MIDI drum number for drums).</param>
/// <param name="String">alphaTab's string number of the note, 0 for a note without a string.</param>
/// <param name="Sure">False when any found note that became this song note was unsure.</param>
public sealed record NoteMark(int Track, int Bar, int TickInBar, int Pitch, int String, bool Sure, int HeardAsPitch, bool AfterBend)
{
    public const int TicksPerQuarter = BeatChunker.TicksPerQuarter;

    /// <summary>The beat in the bar the note starts on, counted from 1 (2.5 = the "and" of beat 2).</summary>
    public double Beat => (double)TickInBar / TicksPerQuarter + 1;
}

/// <summary>
/// The song made from a job, the marks of its notes, and the key suggestion (shown for the user to confirm, never written into the song).
/// LeftOutNotice is a sentence about found notes that have no place on the instrument and were left out, or "" when none were.
/// RecordingStartSeconds is the start to give the sound file when it is added to the song (seconds after the start of bar 1).
/// </summary>
public sealed record AudioSong(Score Score, IReadOnlyList<NoteMark> Marks, KeyResult KeySuggestion, string LeftOutNotice = "", double RecordingStartSeconds = 0)
{
    public IEnumerable<NoteMark> UnsureMarks => Marks.Where(mark => !mark.Sure);
}

/// <summary>
/// Makes a song from what a job found: MIDI (<see cref="AudioMidiWriter"/>), the normal MIDI import (which also chooses strings
/// and frets for guitar and bass), the marks put on the notes, and a key suggestion. Pitch must be 100 % right: the song is saved as
/// Guitar Pro and reopened. A note with no place on the instrument is left out and told; a bar with too much in it refuses the whole song.
/// </summary>
public static class AudioSongBuilder
{
    private const int SongTicksPerQuarter = BeatChunker.TicksPerQuarter;

    // A found note belongs to the song note of its pitch that lies within half of the widest grid step (a 16th-note triplet,
    // 8 of the 48 steps of a quarter note) of its time: that is the note it was rounded to.
    private const int MatchToleranceTicks = SongTicksPerQuarter * RhythmGrid.TripletStep / BarLayout.StepsPerQuarter / 2 + 1;

    // A single line can be rounded to 16th notes, so a note can lie half a 16th from its song note.
    private const int LineToleranceTicks = SongTicksPerQuarter / 8 + 1;

    // A note of a single line can stand one place (at most a 16th) from the one it was rounded to.
    private const int MovedToleranceTicks = LineToleranceTicks + (SongTicksPerQuarter / 4);

    // So many notes, and this share of all notes, must lie below the normal lowest string before an unsure one of them decides the tuning.
    private const int FewestLowNotes = 3;
    private const int LowNotesPercent = 2;

    public static AudioSong Build(AudioJobResult result, AudioKind kind)
    {
        if (result.Notes.Count == 0)
        {
            throw new InvalidDataException(kind == AudioKind.Drums ? AudioFailures.NoDrumHits : AudioFailures.NoNotes);
        }

        var timeline = AudioTimeline.Build(result, result.Notes.Max(note => note.EndSeconds));
        byte[] midi = AudioMidiWriter.ToBytes(result, kind, timeline);
        // These kinds play one note at a time, so two notes never stand on one place.
        var singleLine = kind is AudioKind.Guitar or AudioKind.Bass or AudioKind.Voice ? new SingleLine() : null;
        // A recording's times are not exact enough for places finer than a 32nd note or a 16th-note triplet.
        var score = MidiImporter.ToScore(midi, [], singleLine, finerPlaces: false, TuningLowestNote(result, kind));
        var songNotes = SongNotes(score);
        var marks = MarkNotes(result, timeline, songNotes, singleLine);
        // Only chords and piano: their finder is the one that measures how strongly each note was played.
        if (kind is AudioKind.Chords or AudioKind.Piano)
        {
            SetDynamics(score.Tracks[0], marks.Velocities);
        }

        Prove(score, kind);
        string[] sentences = [LeftOutSentence(kind, marks.Unmatched), NoRoomSentence(singleLine?.LeftOut.Count ?? 0)];
        string leftOut = string.Join(" ", sentences.Where(sentence => sentence.Length > 0));
        return new AudioSong(score, marks.Marks, KeyFinder.Find(score), leftOut, timeline.RecordingStartSeconds);
    }

    /// <summary>
    /// The lowest note the tuning must reach: the lowest sure one. A lower unsure note counts only when several notes lie below the normal
    /// lowest string, because a single one is mostly a note heard an octave too low. Null for a kind without strings.
    /// </summary>
    private static int? TuningLowestNote(AudioJobResult result, AudioKind kind)
    {
        if (kind is not (AudioKind.Guitar or AudioKind.Bass or AudioKind.Chords))
        {
            return null;
        }

        var family = kind == AudioKind.Bass ? InstrumentFamily.Bass : InstrumentFamily.Guitars;
        int normalLowest = TabPlanner.ChooseTuning(family, MusicLimits.HighestMidiNumber).OpenStrings[^1];
        int lowNotes = result.Notes.Count(note => note.Pitch < normalLowest);
        if (lowNotes >= FewestLowNotes && lowNotes * 100 >= result.Notes.Count * LowNotesPercent)
        {
            return result.Notes.Min(note => note.Pitch);
        }

        return result.Notes.Where(note => note.Sure).Select(note => note.Pitch).Append(normalLowest).Min();
    }

    /// <summary>A note of the built song with its place; the first note of a tie only (a tied note is the same sound).</summary>
    private sealed record SongNote(Note Note, int Bar, int TickInBar, int Pitch)
    {
        public double AbsoluteTick => Note.Beat.Voice.Bar.MasterBar.Start + TickInBar;
    }

    private static List<SongNote> SongNotes(Score score)
    {
        var songNotes = new List<SongNote>();
        foreach (var beat in ScoreFacts.AllBeats(score.Tracks[0]))
        {
            foreach (var note in beat.Notes.Where(note => !note.IsTieDestination))
            {
                songNotes.Add(new SongNote(note, (int)beat.Voice.Bar.Index, (int)beat.PlaybackStart, PitchOf(score.Tracks[0], note)));
            }
        }

        return songNotes;
    }

    private static int PitchOf(Track track, Note note)
    {
        if (!note.IsPercussion)
        {
            return (int)note.RealValue;
        }

        int articulation = (int)note.PercussionArticulation;
        return articulation >= 0 && articulation < track.PercussionArticulations.Count ? (int)track.PercussionArticulations[articulation].OutputMidiNumber : -1;
    }

    /// <summary>
    /// Each found note goes to the song note of its pitch nearest to its time, within the rounding. Found notes that round to the
    /// same song note merge into one mark: unsure when any of them was, heard as what the first unsure one was heard as.
    /// Found notes with no song note are returned as unmatched (those that had no room in a single line are counted apart, not here).
    /// Velocities has the strongest velocity found for each song note.
    /// </summary>
    private static (List<NoteMark> Marks, int Unmatched, Dictionary<Note, int> Velocities) MarkNotes(AudioJobResult result, AudioTimeline timeline, List<SongNote> songNotes,
        SingleLine? singleLine)
    {
        var foundBySongNote = new Dictionary<SongNote, List<FoundNote>>();
        int toleranceTicks = singleLine is null ? MatchToleranceTicks : LineToleranceTicks;
        int unmatched = 0;
        foreach (var found in result.Notes)
        {
            long midiTick = timeline.ToTick(found.StartSeconds);
            if (singleLine?.LeftOut.Any(note => note.Pitch == found.Pitch && note.StartTick == midiTick) == true)
            {
                continue;
            }

            long tick = midiTick * SongTicksPerQuarter / AudioTimeline.TicksPerQuarter;
            var songNote = Nearest(songNotes, found.Pitch, tick, toleranceTicks);
            if (songNote is null && singleLine is not null)
            {
                songNote = Nearest(songNotes, found.Pitch, tick, MovedToleranceTicks);
            }

            if (songNote is null)
            {
                unmatched++;
                continue;
            }

            if (!foundBySongNote.TryGetValue(songNote, out var group))
            {
                group = [];
                foundBySongNote[songNote] = group;
            }

            group.Add(found);
        }

        var marks = foundBySongNote.Select(pair => MergedMark(pair.Key, pair.Value))
            .OrderBy(mark => mark.Bar).ThenBy(mark => mark.TickInBar).ThenBy(mark => mark.Pitch).ToList();
        var velocities = foundBySongNote.ToDictionary(pair => pair.Key.Note, pair => pair.Value.Max(note => note.Velocity));
        return (marks, unmatched, velocities);
    }

    private static SongNote? Nearest(List<SongNote> songNotes, int pitch, long tick, int toleranceTicks) =>
        songNotes.Where(candidate => candidate.Pitch == pitch && Math.Abs(candidate.AbsoluteTick - tick) <= toleranceTicks)
            .MinBy(candidate => Math.Abs(candidate.AbsoluteTick - tick));

    private static string NoRoomSentence(int count) => count switch
    {
        0 => "",
        1 => "1 very short note had no room beside its neighbour and was left out.",
        _ => $"{count} very short notes had no room beside their neighbour and were left out.",
    };

    // Each beat gets the loudness of its loudest note, so one dynamic mark stands for the chord.
    private static void SetDynamics(Track track, Dictionary<Note, int> velocities)
    {
        var beats = ScoreFacts.AllBeats(track).ToList();
        foreach (var beat in beats.Where(beat => beat.Notes.Count > 0))
        {
            int loudest = beat.Notes.Max(note => velocities.GetValueOrDefault(FirstOfTie(note)));
            if (loudest > 0)
            {
                SetLoudness(beat, Editing.NotePerformanceRounding.NearestDynamics(loudest));
            }
        }

        // After the notes, so a rest is as loud as the music in front of it and shows no mark of its own.
        foreach (var rest in beats.Where(beat => beat.Notes.Count == 0))
        {
            SetLoudness(rest, Editing.RestLoudness.At(rest.Voice, (int)rest.Index));
        }
    }

    private static void SetLoudness(Beat beat, DynamicValue dynamics)
    {
        beat.Dynamics = dynamics;
        foreach (var note in beat.Notes)
        {
            note.Dynamics = dynamics;
        }
    }

    // A tied note is the same sound as the note it carries on, so it is as loud.
    private static Note FirstOfTie(Note note)
    {
        while (note.IsTieDestination && note.TieOrigin is not null)
        {
            note = note.TieOrigin;
        }

        return note;
    }

    private static NoteMark MergedMark(SongNote songNote, List<FoundNote> found)
    {
        var firstUnsure = found.FirstOrDefault(note => !note.Sure);
        int heardAs = (firstUnsure ?? found[0]).HeardAsPitch;
        int songString = songNote.Note.IsStringed ? (int)songNote.Note.String : 0;
        return new NoteMark(0, songNote.Bar, songNote.TickInBar, songNote.Pitch, songString, firstUnsure is null, heardAs, found.Any(note => note.AfterBend));
    }

    private static string LeftOutSentence(AudioKind kind, int unmatched)
    {
        if (unmatched == 0)
        {
            return "";
        }

        string notes = unmatched == 1 ? "1 note" : $"{unmatched} notes";
        string was = unmatched == 1 ? "was" : "were";
        if (kind == AudioKind.Drums)
        {
            return $"{notes} {(unmatched == 1 ? "is" : "are")} not a drum sound ScoreShaper can write and {was} left out.";
        }

        // Chords: a note outside the strings, or a chord of more notes than the guitar has strings (the planner leaves the extra one out).
        if (kind == AudioKind.Chords)
        {
            return $"{notes} the guitar has no place for {was} left out.";
        }

        string instrument = kind == AudioKind.Guitar ? "guitar" : kind == AudioKind.Bass ? "bass" : "instrument";
        return $"{notes} outside the {instrument}'s range {was} left out.";
    }

    /// <summary>Saves the song as Guitar Pro, reopens it and compares every note; refuses an overfull bar.</summary>
    private static void Prove(Score score, AudioKind kind)
    {
        foreach (var bar in ScoreFacts.AllBars(score))
        {
            double barLength = bar.MasterBar.CalculateDuration();
            if (bar.Voices.Any(voice => voice.Beats.Sum(beat => beat.PlaybackDuration) > barLength))
            {
                throw new InvalidDataException($"Bar {bar.Index + 1} would hold more music than fits in it, so no song was made.{OverfullHint(kind)}");
            }
        }

        byte[] bytes = GuitarProWriter.ToBytes(score);
        var expected = new ExpectedContent(score.MasterBars.Count, score.Tracks.Count, ScoreFacts.CountNotes(score));
        string problem = OutputValidator.CheckGuitarPro(bytes, expected, out var reopened);
        if (problem.Length == 0 && !SameNotes(score, reopened!))
        {
            problem = "A note changed when the song was saved as Guitar Pro and opened again.";
        }

        if (problem.Length > 0)
        {
            throw new InvalidDataException($"{problem} No song was made.");
        }
    }

    // Chords and piano: a bar with too many notes is refused like any other, and the chords can be tried again with half the length.
    private static string OverfullHint(AudioKind kind) => kind is AudioKind.Chords or AudioKind.Piano ? " Try the chords again with half of the recording." : "";

    private static bool SameNotes(Score first, Score second) =>
        Facts(first).SequenceEqual(Facts(second));

    private static List<(int Bar, int Beat, int Voice, double String, double Fret, int Pitch)> Facts(Score score) =>
        ScoreFacts.AllBeats(score.Tracks[0])
            .SelectMany(beat => beat.Notes.Select(note =>
                ((int)beat.Voice.Bar.Index, (int)beat.Index, (int)beat.Voice.Index, note.String, note.Fret, PitchOf(score.Tracks[0], note))))
            .ToList();
}
