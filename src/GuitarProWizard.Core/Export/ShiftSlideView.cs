using System.Runtime.CompilerServices;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// A light second song for alphaTab's writer in which some legato slides are shift slides. Nothing of the song itself changes, because the window may draw
/// or save it while the MIDI is made. Only the notes of these slides are new, and what leads to them from the track down; a copy of the whole song made
/// with alphaTab took longer than writing it and changed bends elsewhere in songs from .gp5 files.
/// </summary>
internal static class ShiftSlideView
{
    /// <param name="targets">The second notes of the legato slides that become shift slides.</param>
    public static Score Of(Score song, IReadOnlyCollection<Note> targets)
    {
        var notes = CopiesOf(targets);
        foreach (var target in targets)
        {
            notes[target.SlideOrigin!].SlideOutType = SlideOutType.Shift;
        }

        var changedStaves = notes.Keys.Select(note => note.Beat.Voice.Bar.Staff).ToHashSet();
        var view = new Score();
        foreach (var masterBar in song.MasterBars)
        {
            // Straight into the list: AddMasterBar would link the song's own bars anew.
            view.MasterBars.Add(masterBar);
        }

        foreach (var track in song.Tracks)
        {
            view.Tracks.Add(TrackOf(view, track, changedStaves, notes));
        }

        return view;
    }

    /// <summary>
    /// The notes of the slides and all notes tied to them, each with its copy. The copies know each other; the writer goes along these links to find how long
    /// a note sounds and whether it is struck.
    /// </summary>
    private static Dictionary<Note, Note> CopiesOf(IEnumerable<Note> targets)
    {
        var copies = new Dictionary<Note, Note>();
        var waiting = new Stack<Note>(targets);
        while (waiting.TryPop(out var note))
        {
            if (copies.ContainsKey(note))
            {
                continue;
            }

            copies[note] = ShallowCopy(note);
            foreach (var linked in new[] { note.TieOrigin, note.TieDestination, note.SlideOrigin, note.SlideTarget }.OfType<Note>())
            {
                waiting.Push(linked);
            }
        }

        foreach (var (note, copy) in copies)
        {
            copy.TieOrigin = CopyOf(note.TieOrigin, copies);
            copy.TieDestination = CopyOf(note.TieDestination, copies);
            copy.SlideOrigin = CopyOf(note.SlideOrigin, copies);
            copy.SlideTarget = CopyOf(note.SlideTarget, copies);
        }

        return copies;
    }

    private static Note? CopyOf(Note? note, Dictionary<Note, Note> copies) => note is null ? null : copies[note];

    private static Track TrackOf(Score view, Track track, HashSet<Staff> changedStaves, Dictionary<Note, Note> notes)
    {
        var copy = new Track { Score = view, Index = track.Index, Name = track.Name, PlaybackInfo = track.PlaybackInfo };
        foreach (var staff in track.Staves)
        {
            var staffCopy = new Staff { Track = copy, Index = staff.Index };
            foreach (var bar in changedStaves.Contains(staff) ? BarsOf(staff, notes) : staff.Bars)
            {
                staffCopy.Bars.Add(bar);
            }

            copy.Staves.Add(staffCopy);
        }

        return copy;
    }

    /// <summary>All bars of the staff are new, so a bar with a percent sign finds the new bar before it.</summary>
    private static List<Bar> BarsOf(Staff staff, Dictionary<Note, Note> notes)
    {
        var beatsWithCopies = notes.Keys.Select(note => note.Beat).ToHashSet();
        var bars = staff.Bars.Select(bar =>
        {
            var copy = ShallowCopy(bar);
            copy.Voices = [.. bar.Voices.Select(voice => voice.Beats.Any(beatsWithCopies.Contains) ? VoiceOf(voice, beatsWithCopies, notes) : voice)];
            return copy;
        }).ToList();
        for (int index = 1; index < bars.Count; index++)
        {
            bars[index].PreviousBar = bars[index - 1];
            bars[index - 1].NextBar = bars[index];
        }

        return bars;
    }

    private static Voice VoiceOf(Voice voice, HashSet<Beat> beatsWithCopies, Dictionary<Note, Note> notes)
    {
        var copy = ShallowCopy(voice);
        copy.Beats = [.. voice.Beats.Select(beat => beatsWithCopies.Contains(beat) ? BeatOf(beat, notes) : beat)];
        return copy;
    }

    private static Beat BeatOf(Beat beat, Dictionary<Note, Note> notes)
    {
        var copy = ShallowCopy(beat);
        copy.Notes = [.. beat.Notes.Select(note => notes.GetValueOrDefault(note, note))];
        return copy;
    }

    private static T ShallowCopy<T>(T item)
        where T : class => (T)MemberwiseClone(item);

    /// <summary>.NET's own copy of all fields of an object, also those alphaTab worked out when it read the song.</summary>
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "MemberwiseClone")]
    private static extern object MemberwiseClone(object item);
}
