using System.Runtime.CompilerServices;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using Note = AlphaTab.Model.Note;
using Tuning = GuitarProWizard.Core.Midi.Tuning;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Guitar Pro 6 can store a guitar's notes by name and octave only. Every tool of a staff with a tuning works with strings, so such notes get a string
/// and a fret of the same pitch, as the notes of a MIDI file do. A note that fits on no string stays as it is.
/// </summary>
internal static class MissingStringsFixer
{
    private static readonly ConditionalWeakTable<Score, List<string>> Chosen = new();

    public static void Fix(Score score)
    {
        foreach (var track in score.Tracks)
        {
            var staves = track.Staves.Where(staff => staff.IsStringed && !staff.IsPercussion).ToList();
            var named = staves.SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats)
                .SelectMany(beat => beat.Notes).Where(HasNoString).ToList();
            if (named.Count == 0)
            {
                continue;
            }

            staves.ForEach(PlaceNotes);
            Chosen.GetOrCreateValue(score).Add(Sentence(track.Name, named.Count, named.Count(HasNoString)));
        }
    }

    public static IReadOnlyList<string> WarningsFor(Score score) => Chosen.TryGetValue(score, out var warnings) ? warnings : [];

    private static bool HasNoString(Note note) => !note.IsStringed && note.IsPiano;

    private static string Sentence(string track, int found, int left)
    {
        const string ChosenForYou = "written without strings, so strings and frets were chosen for you";
        if (left == 0)
        {
            return $"{track}: {ChosenForYou}.";
        }

        string stay = left == 1 ? "1 note fits on no string and stays as it is" : $"{left} notes fit on no string and stay as they are";
        return left == found ? $"{track}: written without strings; {stay}." : $"{track}: {ChosenForYou}; {stay}.";
    }

    private static void PlaceNotes(Staff staff)
    {
        // Highest string first, as the planner wants them; a capo raises every string.
        var tuning = new Tuning([.. Tunings.LowToHigh(staff).Reverse().Select(pitch => pitch + (int)staff.Capo)]);
        int highestFret = Repitcher.FretLimit(staff);
        int handPosition = 0;
        var beats = staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).Where(beat => beat.Notes.Any(HasNoString));
        foreach (var beat in beats.ToList())
        {
            handPosition = PlaceBeat(beat, tuning, handPosition, highestFret);
        }
    }

    /// <summary>Puts the beat's notes on strings and returns where the hand is after it.</summary>
    private static int PlaceBeat(Beat beat, Tuning tuning, int handPosition, int highestFret)
    {
        var notes = beat.Notes.ToList();
        var taken = notes.Where(note => note.IsStringed).Select(note => (int)note.String).ToHashSet();
        var places = new Dictionary<Note, (int String, int Fret)>();
        var struck = new List<Note>();
        foreach (var note in notes.Where(HasNoString))
        {
            var held = MusicReader.TieStart(note);
            if (held == note)
            {
                struck.Add(note);
            }
            else if (held.IsStringed && taken.Add((int)held.String))
            {
                // A tied note stays where the note it holds is.
                places[note] = ((int)held.String, (int)held.Fret);
            }
        }

        // alphaTab counts the strings from the lowest (1), the planner from the highest.
        int stringCount = tuning.OpenStrings.Length;
        var free = Enumerable.Range(0, stringCount).Where(index => !taken.Contains(stringCount - index)).ToList();
        var pitches = struck.Select(note => ((int)note.Octave * MusicLimits.SemitonesPerOctave) + (int)note.Tone).ToList();
        var freeTuning = new Tuning([.. free.Select(index => tuning.OpenStrings[index])]);
        var planned = TabPlanner.PlaceChord(pitches, freeTuning, handPosition, highestFret: highestFret);
        for (int index = 0; index < struck.Count; index++)
        {
            if (planned[index] is { } place)
            {
                places[struck[index]] = (stringCount - free[place.String - 1], place.Fret);
            }
        }

        Put(beat, notes, places);
        return TabPlanner.HandPositionAfter(planned, handPosition);
    }

    /// <summary>The notes are taken out and put back, because a beat looks its notes up by string.</summary>
    private static void Put(Beat beat, List<Note> notes, Dictionary<Note, (int String, int Fret)> places)
    {
        notes.ForEach(beat.RemoveNote);
        foreach (var note in notes)
        {
            if (places.TryGetValue(note, out var place))
            {
                Give(note, place.String, place.Fret);
            }

            beat.AddNote(note);
        }
    }

    /// <summary>Only when the note then sounds at the very same pitch (a harmonic can sound elsewhere on a string).</summary>
    private static void Give(Note note, int stringNumber, int fret)
    {
        var before = (note.RealValue, note.Octave, note.Tone);
        (note.String, note.Fret, note.Octave, note.Tone) = (stringNumber, fret, -1, -1);
        if (!note.IsTieDestination && note.RealValue != before.RealValue)
        {
            (note.String, note.Fret, note.Octave, note.Tone) = (-1, -1, before.Octave, before.Tone);
        }
    }
}
