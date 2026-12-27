using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>Where the cursor is, as far as the spoken sentence cares: <paramref name="Spot"/> is the string on the tab, else the pitch or the drum.</summary>
public sealed record SpokenPlace(int Track, int Voice, StaffKind Kind, int Bar, int Beat, bool IsAtEnd, int Spot, int Staff)
{
    public static SpokenPlace Of(EditorCursor cursor) =>
        new(cursor.Track, cursor.ActiveVoice, cursor.Kind, cursor.Bar, cursor.Beat, cursor.IsAtEnd, cursor.Kind == StaffKind.Tab ? cursor.StringNumber : cursor.Pitch, cursor.StaffIndex);

    /// <summary>Only the string, pitch or drum is another one than in <paramref name="earlier"/>.</summary>
    public bool HasOnlyChangedItsSpot(SpokenPlace earlier) => Spot != earlier.Spot && this with { Spot = earlier.Spot } == earlier;
}

/// <summary>
/// The sentence a screen reader says when the cursor moves (the status line's live region): "Bar 3, beat 2, string 4, fret 5, quarter note, C sharp".
/// The order is place (bar, beat, which of the beat's notes, voice, then string, pitch or drum), fret, length, name and extras. A rest says its length, and
/// so does empty space ("quarter of empty space"); a staff says the pitch with its octave instead of a string, a drum track the drum. When only the string,
/// pitch or drum changed, that comes first and bar and beat come last. What begins at the beat (<see cref="BarWords"/>) follows the bar number. A track with more staves says "Upper staff" or "Lower staff" first whenever the staff
/// is another one than before. The strings are counted as Guitar Pro does (1 = the highest), like the status line.
/// </summary>
public static class SpokenCursor
{
    public const string EndOfSong = "End of song";

    private const string NoNoteHere = "no note here";

    /// <summary>
    /// The words for the spot the cursor is on; "End of song" after the last beat. <paramref name="earlier"/> is where it was before its last
    /// move. On a track with a written pitch the notes have the names the staff shows, unless <paramref name="concertPitch"/>.
    /// </summary>
    public static string Sentence(Score score, EditorCursor cursor, SpokenPlace? earlier = null, bool concertPitch = false) =>
        StaffWords(score, cursor, earlier) + PlaceSentence(score, cursor, earlier, concertPitch);

    /// <summary>
    /// The beat the key entered its note on, <paramref name="before"/> being the cursor's place before the key: that beat, except at the end of the song
    /// (null) and in a voice the bar did not have (the place was then a beat of voice 1).
    /// </summary>
    public static Beat? EnteredBeat(Score score, EditorCursor cursor, BeatPosition? before)
    {
        int voice = cursor.ActiveVoice;
        if (before is not null && before.Voice == voice)
        {
            return Selection.Find(score, before);
        }

        var bars = score.Tracks[cursor.Track].Staves[cursor.StaffIndex].Bars;
        if (before is not null)
        {
            // A voice just made holds rests and the new note only.
            return NotesBeats(bars[before.Bar], voice).FirstOrDefault() ?? Selection.Find(score, before);
        }

        // At the end of the song it is the last note that was struck: a long note goes on as held ones in the bars behind it.
        return Enumerable.Reverse(bars)
            .SelectMany(bar => NotesBeats(bar, voice).Reverse())
            .FirstOrDefault(beat => beat.Notes.Any(note => !note.IsTieDestination));
    }

    private static IEnumerable<Beat> NotesBeats(Bar bar, int voice) =>
        voice < bar.Voices.Count ? bar.Voices[voice].Beats.Where(beat => beat.Notes.Count > 0) : [];

    /// <summary>
    /// What an entry that moved the cursor on wrote, before the new place: "C 4. Bar 1, beat 2, ..." or "Rest. ...". "" when the cursor stayed on the
    /// entered beat, whose own sentence names the note. <paramref name="before"/> and <paramref name="placeBefore"/> are the cursor's place before the key.
    /// </summary>
    public static string AfterEntry(Score score, EditorCursor cursor, BeatPosition? before, SpokenPlace placeBefore, bool isRest,
        bool concertPitch = false)
    {
        if (isRest)
        {
            bool hasMoved = before is null || cursor.Position != before;
            return hasMoved ? $"Rest. {Sentence(score, cursor, placeBefore, concertPitch)}" : "";
        }

        var entered = EnteredBeat(score, cursor, before);
        if (entered is null || entered == cursor.CurrentBeat)
        {
            return "";
        }

        return $"{NotesOf(cursor, entered, concertPitch)}. {Sentence(score, cursor, placeBefore, concertPitch)}";
    }

    /// <summary>The same for notes the piano roll placed: their names, or "Rest" when there are none, before the cursor's place.</summary>
    public static string AfterPlaced(Score score, EditorCursor cursor, IReadOnlyList<SelectedItem> placed, bool concertPitch = false)
    {
        var sounds = new List<int>();
        Bar? bar = null;
        foreach (var item in placed)
        {
            if (Selection.Find(score, item.Position) is { } beat && item.NoteKey is { } key && Selection.NoteByKey(beat, key) is { } note)
            {
                sounds.Add(EditorCursor.SoundOf(note));
                bar = beat.Voice.Bar;
            }
        }

        string words = "Rest";
        if (bar is not null)
        {
            var staff = bar.Staff;
            words = string.Join(", ", sounds.Order().Select(sound => staff.IsPercussion ? DrumKit.NameOf(staff, sound) : OctaveName(sound, bar, concertPitch)));
        }

        return $"{words}. {Sentence(score, cursor, concertPitch: concertPitch)}";
    }

    /// <summary>"Lower staff, " when the track has more than one staff and the cursor changed it; else nothing, so a track with one staff keeps its sentence.</summary>
    private static string StaffWords(Score score, EditorCursor cursor, SpokenPlace? earlier)
    {
        bool isNewStaff = cursor.StaffIndex != (earlier?.Staff ?? 0);
        if (!isNewStaff || score.Tracks[cursor.Track].Staves.Count == 1)
        {
            return "";
        }

        return cursor.StaffIndex switch { 0 => "Upper staff, ", 1 => "Lower staff, ", _ => $"Staff {cursor.StaffIndex + 1}, " };
    }

    private static string PlaceSentence(Score score, EditorCursor cursor, SpokenPlace? earlier, bool concertPitch)
    {
        if (cursor.IsAtEnd || cursor.CurrentBeat is not { } beat)
        {
            return cursor.ActiveVoice == 0 ? EndOfSong : $"{EndOfSong}, voice {cursor.ActiveVoice + 1}";
        }

        var when = WhenWords(cursor, beat);
        var what = WhatWords(cursor, beat, concertPitch);
        // Last, so a user who moves on quickly is not held up.
        var marks = PlayingMarks.WordsOf(beat, cursor.MatchingNote);
        bool isOnlySpotChanged = earlier is not null && SpokenPlace.Of(cursor).HasOnlyChangedItsSpot(earlier);
        if (!isOnlySpotChanged)
        {
            // Right after "Bar n". Left out after Up and Down, which stay in the place where it was said.
            when.InsertRange(1, BarWords.At(score, beat));
            return string.Join(", ", when.Concat(what).Concat(marks));
        }

        string place = $"bar {string.Join(", ", when)["Bar ".Length..]}";
        return string.Join(", ", what.Append(place).Concat(marks));
    }

    /// <summary>Bar, beat, "2 of 4" when more beats of the voice start in that beat, and the voice.</summary>
    private static List<string> WhenWords(EditorCursor cursor, Beat beat)
    {
        var words = new List<string> { $"Bar {cursor.Bar + 1}", $"beat {EditorToolbar.BeatNumber(beat)}" };
        var (number, count) = EditorToolbar.PlaceInBeat(beat);
        if (count > 1)
        {
            words.Add($"{number} of {count}");
        }

        int voiceNumber = cursor.ActiveVoice + 1;
        if (cursor.ActiveVoice > 0)
        {
            words.Add(cursor.HasActiveVoiceIn(cursor.Bar) ? $"voice {voiceNumber}" : $"voice {voiceNumber}, not in this bar yet");
        }
        else if (beat.Voice.Bar.Voices.Skip(1).Any(voice => !voice.IsEmpty))
        {
            words.Add("voice 1");
        }

        return words;
    }

    /// <summary>The string, pitch or drum of the cursor and what stands there.</summary>
    private static List<string> WhatWords(EditorCursor cursor, Beat beat, bool concertPitch)
    {
        var words = new List<string> { PlaceWords(cursor, beat, concertPitch) };
        // A bar with a percent sign shows nothing of its own, yet it sounds: "empty bar" would be wrong.
        var bar = beat.Voice.Bar;
        if (beat.Notes.Count == 0 && SimileWriter.RepeatsAnotherBar(bar))
        {
            words.Add(bar.SimileMark == SimileMark.Simple ? "repeats the bar before" : "repeats the two bars before");
            return words;
        }

        if (BarRebuild.IsUnused(beat.Voice))
        {
            words.Add("empty bar");
            return words;
        }

        // Empty space (left by Delete on a rest) has no rest sign, so it is not called a rest.
        if (beat.IsEmpty)
        {
            words.Add($"{LengthWords(beat)} of empty space");
            return words;
        }

        if (beat.Notes.Count == 0)
        {
            words.Add($"{LengthWords(beat)} rest");
            return words;
        }

        AddNoteWords(words, cursor, beat, concertPitch);
        // Named notes say how many there are themselves.
        if (beat.Notes.Count > 1 && !NamesTheNotes(cursor))
        {
            words.Add($"chord of {beat.Notes.Count}");
        }

        return words;
    }

    private static void AddNoteWords(List<string> words, EditorCursor cursor, Beat beat, bool concertPitch)
    {
        if (cursor.MatchingNote is not { } note)
        {
            words.Add(NoNoteHere);
            if (NamesTheNotes(cursor))
            {
                words.Add($"the beat has {NotesOf(cursor, beat, concertPitch)}");
            }

            words.Add(NoteWords(beat));
            return;
        }

        bool isOnTab = cursor.Kind == StaffKind.Tab;
        if (isOnTab)
        {
            words.Add($"fret {note.Fret}");
        }

        string held = note.IsTieDestination ? "held " : "";
        words.Add($"{held}{NoteWords(beat)}");
        if (note.IsDead)
        {
            words.Add("dead note");
        }
        else
        {
            AddNameWords(words, note, isOnTab, concertPitch);
        }
    }

    /// <summary>A written pitch gives the note two names: the one of the staff, then what sounds.</summary>
    private static void AddNameWords(List<string> words, Note note, bool isOnTab, bool concertPitch)
    {
        var bar = note.Beat.Voice.Bar;
        int sound = EditorCursor.SoundOf(note);
        var shown = WrittenKeySignature.NoteShown(bar, sound, concertPitch);
        // A staff has said the name already, as its place.
        if (isOnTab)
        {
            words.Add(shown is { } written ? SaidName(written.Name) : NameWords(sound, bar));
        }

        if (shown is not null)
        {
            words.Add($"sounds {NameWords(sound, bar)}");
        }
    }

    /// <summary>On a staff or the drums with no note at the cursor the notes of the beat are named; a tab is walked string by string.</summary>
    private static bool NamesTheNotes(EditorCursor cursor) => cursor.Kind != StaffKind.Tab && cursor.MatchingNote is null;

    /// <summary>The notes of the beat, lowest first: pitches with their octave, or the drums of the kit.</summary>
    private static string NotesOf(EditorCursor cursor, Beat beat, bool concertPitch)
    {
        var sounds = beat.Notes.Select(EditorCursor.SoundOf).Order();
        var names = sounds.Select(sound => cursor.IsOnDrums ? DrumKit.NameOf(cursor.CurrentStaff, sound) : OctaveName(sound, beat.Voice.Bar, concertPitch));
        return string.Join(", ", names);
    }

    /// <summary>The string on the tab, the pitch with its octave on a staff, the drum on a drum track.</summary>
    private static string PlaceWords(EditorCursor cursor, Beat beat, bool concertPitch)
    {
        var staff = cursor.CurrentStaff;
        if (cursor.IsOnDrums)
        {
            return DrumKit.NameOf(staff, cursor.Pitch);
        }

        return cursor.Kind == StaffKind.Tab ? $"string {staff.Tuning.Count - cursor.StringNumber + 1}" : OctaveName(cursor.Pitch, beat.Voice.Bar, concertPitch);
    }

    /// <summary>A grace note takes no time of its own, so its written length would mislead: it is said without one.</summary>
    private static string NoteWords(Beat beat) => beat.GraceType == GraceType.None ? $"{LengthWords(beat)} note" : "grace note";

    /// <summary>"quarter", "dotted eighth", "triplet sixteenth": the beat's length as it is said.</summary>
    private static string LengthWords(Beat beat)
    {
        string length = beat.Duration switch
        {
            Duration.QuadrupleWhole => "quadruple whole",
            Duration.DoubleWhole => "double whole",
            Duration.Whole => "whole",
            Duration.Half => "half",
            Duration.Quarter => "quarter",
            Duration.Eighth => "eighth",
            Duration.Sixteenth => "sixteenth",
            Duration.ThirtySecond => "thirty-second",
            Duration.SixtyFourth => "sixty-fourth",
            Duration.OneHundredTwentyEighth => "one hundred twenty-eighth",
            _ => "two hundred fifty-sixth",
        };
        string dots = beat.Dots switch { 0 => "", 1 => "dotted ", _ => "double dotted " };
        return $"{TupletWords(beat)}{dots}{length}";
    }

    /// <summary>The group the beat is in, with its blank ("sextuplet "); "" for a beat outside a group.</summary>
    private static string TupletWords(Beat beat)
    {
        if (!beat.HasTuplet)
        {
            return "";
        }

        return (beat.TupletNumerator, beat.TupletDenominator) switch
        {
            (3, 2) => "triplet ",
            (5, _) => "quintuplet ",
            (6, _) => "sextuplet ",
            (7, _) => "septuplet ",
            var (notes, inTimeOf) => $"{notes} in the time of {inTimeOf} ",
        };
    }

    /// <summary>
    /// A note name with its octave as it is said: "C sharp 4", on a track with a written pitch the note of the staff. The bar spellings have no B sharp
    /// or C flat, so the octave is the pitch's own.
    /// </summary>
    internal static string OctaveName(int pitch, Bar bar, bool concertPitch = false) =>
        WrittenKeySignature.NoteShown(bar, pitch, concertPitch) is { } written
            ? $"{SaidName(written.Name)} {written.Octave}"
            : $"{NameWords(pitch, bar)} {KeySpelling.OctaveOf(pitch)}";

    /// <summary>The note name as it is said, spelled for the bar's key: "C sharp", "B flat", "A".</summary>
    private static string NameWords(int pitch, Bar bar) => SaidName(KeySpelling.NameOf(pitch, bar));

    private static string SaidName(string name) => name.Replace("#", " sharp", StringComparison.Ordinal).Replace("b", " flat", StringComparison.Ordinal);
}
