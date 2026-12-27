using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Midi;

/// <summary>
/// Keeps what the written music cannot hold when a MIDI file is read: the exact velocity, how far a note starts off the
/// grid, how long it really sounds and its pitch-wheel curve, as per-note values (<see cref="NotePerformances"/>). The notes still snap to the
/// grid, so the bars and rhythm are the same as without these values.
/// - Velocity is kept for every note when the file uses more than one velocity; a file with one velocity throughout
///   (a flat file) gets no velocity values.
/// - Offset is kept when the note starts off its grid step; length when it sounds for another time than the written
///   note (not for drums: a hit's length means nothing).
/// A note that is only the tied continuation of another note carries no values: the first note of the tie does.
/// </summary>
internal static class MidiNoteValues
{
    private const int TicksPerStep = BeatChunker.TicksPerQuarter / BarLayout.StepsPerQuarter;

    public static void Attach(Score score, MidiSong song, IReadOnlyList<WrittenTrack> written)
    {
        bool isVaried = song.Parts.SelectMany(part => part.Notes).Select(note => note.Velocity).Distinct().Skip(1).Any();
        double scale = BeatChunker.TicksPerQuarter / (double)song.TicksPerQuarter;
        for (int trackIndex = 0; trackIndex < written.Count && trackIndex < score.Tracks.Count; trackIndex++)
        {
            var staff = score.Tracks[trackIndex].Staves[0];
            var track = written[trackIndex];
            for (int voiceIndex = 0; voiceIndex < track.Voices.Count; voiceIndex++)
            {
                var beats = BeatsByStart(staff, voiceIndex);
                // The first note of a tie has the values, so the held rest of a cut chord gets none.
                foreach (var chord in track.Voices[voiceIndex].Where(chord => !chord.IsHeldOn))
                {
                    if (beats.TryGetValue(chord.Start * TicksPerStep, out var beat))
                    {
                        AttachToBeat(beat, chord, track, scale, isVaried);
                    }
                }
            }
        }
    }

    private static Dictionary<long, Beat> BeatsByStart(Staff staff, int voiceIndex)
    {
        var beats = new Dictionary<long, Beat>();
        foreach (var beat in staff.Bars.Select(bar => bar.Voices.ElementAtOrDefault(voiceIndex)).OfType<Voice>().SelectMany(voice => voice.Beats))
        {
            beats.TryAdd((long)Math.Round(beat.AbsolutePlaybackStart), beat);
        }

        return beats;
    }

    private static void AttachToBeat(Beat beat, Chord chord, WrittenTrack track, double scale, bool isVaried)
    {
        // The beat's notes are in the order the chord was written: its pitches, without the ones that were left out.
        var written = track.IsFretted ? chord.Pitches.Where((_, index) => chord.Places[index] is not null).ToList() : chord.Pitches;
        if (written.Count != beat.Notes.Count)
        {
            return;
        }

        for (int index = 0; index < written.Count; index++)
        {
            var note = beat.Notes[index];
            bool isSameNote = track.IsDrums || (int)note.RealValue == written[index];
            if (isSameNote)
            {
                NotePerformances.Set(note, ValuesOf(chord.Sources[written[index]], chord, track.IsDrums, scale, isVaried));
            }
        }
    }

    /// <summary>Where the written note of this pitch ends: also over the chords it is tied to after a cut.</summary>
    private static int WrittenEnd(Chord chord, int pitch)
    {
        while (chord.GoesOnAs is { } rest && rest.Pitches.Contains(pitch))
        {
            chord = rest;
        }

        return chord.End;
    }

    private static NotePerformance ValuesOf(MidiNote source, Chord chord, bool isDrums, double scale, bool isVaried)
    {
        double exactStart = source.StartTick * scale;
        int offset = (int)Math.Round(exactStart - (chord.Start * TicksPerStep));
        double exactLength = (source.EndTick - source.StartTick) * scale;
        double writtenLength = (WrittenEnd(chord, source.Pitch) - chord.Start) * TicksPerStep;
        bool hasOwnLength = !isDrums && Math.Abs(exactLength - writtenLength) >= 1;
        return new NotePerformance(
            Velocity: isVaried ? Math.Clamp(source.Velocity, NotePerformance.MinVelocity, NotePerformance.MaxVelocity) : null,
            OffsetTicks: offset,
            LengthTicks: hasOwnLength ? Math.Max(1, (int)Math.Round(exactLength)) : null,
            PitchWheel: source.Wheel.Count > 0 ? source.Wheel : null);
    }
}
