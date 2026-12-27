using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A .gp3, .gp4 or .gp5 file can write a held note some beats or bars after the note it is held from, and Guitar Pro fills the gap. alphaTab looks back
/// three bars only (further it strikes the note again, mostly as an open string) and leaves the beats in between without the note.
/// </summary>
internal static class OldHeldNoteFixer
{
    // The kinds of a note in the file.
    private const int NoKind = 0;
    private const int TiedKind = 2;

    /// <summary>Ties every held note of the file that alphaTab struck to the last note on its string in its voice, however far back that is.</summary>
    public static void LinkHeldNotes(OldFileSong song)
    {
        var lastOnString = new Dictionary<(Staff Staff, int Voice, int String), Note>();
        // The beats of the file are in time order for each voice of a track.
        foreach (var fileNote in song.Beats.SelectMany(beat => beat.Notes).Where(entry => entry.Kind != NoKind))
        {
            var note = fileNote.Note;
            var staff = note.Beat.Voice.Bar.Staff;
            if (!note.IsStringed || IsOnDrums(staff))
            {
                continue;
            }

            var place = (staff, (int)note.Beat.Voice.Index, (int)note.String);
            if (fileNote.Kind == TiedKind && !note.IsTieDestination && lastOnString.TryGetValue(place, out var before))
            {
                note.IsTieDestination = true;
                note.TieOrigin = before;
                // alphaTab's own linking copies the fret and the bend.
                note.Chain(new AlphaTab.Collections.Map<string, object?>());
            }

            lastOnString[place] = note;
        }
    }

    /// <summary>Puts a held piece of the note into every beat and rest between a held note and the note it is held from.</summary>
    public static void FillHeldNotes(Score score)
    {
        var ids = new IdSource(score);
        var held = score.Tracks.SelectMany(track => track.Staves)
            .Where(staff => staff.IsStringed && !IsOnDrums(staff))
            .SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)
            .Where(note => note.IsStringed && note.IsTieDestination && note.TieOrigin is not null)
            .ToList();
        var changed = new HashSet<Bar>();
        foreach (var note in held)
        {
            changed.UnionWith(Fill(note, ids));
        }

        if (changed.Count > 0)
        {
            BarRules.Finish(changed);
        }
    }

    /// <summary>Returns the bars that got a new piece.</summary>
    private static List<Bar> Fill(Note held, IdSource ids)
    {
        var between = BeatsBetween(held.TieOrigin!.Beat, held.Beat, ids);
        // A beat that has a note on the string already is not a gap.
        if (between.Count == 0 || between.Exists(beat => beat.GetNoteOnString(held.String) is not null))
        {
            return [];
        }

        var previous = held.TieOrigin!;
        foreach (var beat in between)
        {
            previous = AddPiece(beat, previous, ids);
        }

        held.TieOrigin = previous;
        previous.TieDestination = held;
        return between.ConvertAll(beat => beat.Voice.Bar);
    }

    private static Note AddPiece(Beat beat, Note previous, IdSource ids)
    {
        var piece = new Note
        {
            Id = ids.TakeNoteId(),
            String = previous.String,
            Fret = previous.Fret,
            Dynamics = beat.Dynamics,
            IsTieDestination = true,
            TieOrigin = previous,
        };
        previous.TieDestination = piece;
        beat.IsEmpty = false;
        beat.AddNote(piece);
        NoteCommand.NumberNotes(beat);
        return piece;
    }

    /// <summary>The beats of the voice after <paramref name="start"/> and before <paramref name="end"/>, without grace beats.</summary>
    private static List<Beat> BeatsBetween(Beat start, Beat end, IdSource ids)
    {
        var staff = end.Voice.Bar.Staff;
        int voiceIndex = (int)end.Voice.Index;
        int firstBar = (int)start.Voice.Bar.Index;
        int barCount = (int)end.Voice.Bar.Index - firstBar + 1;
        var beats = Enumerable.Range(firstBar, barCount).SelectMany(bar => VoiceWithBeats(staff.Bars[bar], voiceIndex, ids).Beats);
        return beats.SkipWhile(beat => beat != start).Skip(1)
            .TakeWhile(beat => beat != end)
            .Where(beat => beat.GraceType == GraceType.None)
            .ToList();
    }

    /// <summary>The voice of the bar; an empty one first gets the rests of the whole bar.</summary>
    private static Voice VoiceWithBeats(Bar bar, int voiceIndex, IdSource ids)
    {
        if (bar.Voices.Count <= voiceIndex)
        {
            int voiceCount = bar.Staff.Bars.Max(other => other.Voices.Count);
            VoicelessBarFixer.AddEmptyVoices(bar, voiceCount - bar.Voices.Count);
        }

        var voice = bar.Voices[voiceIndex];
        if (!voice.Beats.All(beat => beat.IsEmpty))
        {
            return voice;
        }

        voice.Beats.Clear();
        foreach (var piece in Building.BeatChunker.RestPieces((int)bar.MasterBar.CalculateDuration()))
        {
            RhythmCommand.InsertRest(voice, voice.Beats.Count, piece.Duration, piece.Dots, ids);
        }

        return voice;
    }

    // A track marked only by its channel is made a drum track later.
    private static bool IsOnDrums(Staff staff) => staff.IsPercussion || DrumKitFixer.IsUnmarkedDrumTrack(staff.Track);
}
