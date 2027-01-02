using AlphaTab.Midi;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// Puts the pitch wheel right around legato slides. alphaTab moves the wheel for the second note (slides on, vibrato) from the middle, which is the pitch of
/// the first note; here those movements are moved to the second note's pitch. No wheel value leaves what a MIDI file can hold. A song without either is not
/// touched.
/// </summary>
internal static class LegatoSlideWheel
{
    private const double PositionsPerSemitone = 512;
    private const double WheelCentre = 8192;
    private const double HighestWheel = 16383;

    public static void Apply(Score score, MidiFile midiFile, MidiTickLookup lookup, double tickShift, Dictionary<PitchBendEvent, double> wheelKeys)
    {
        var moved = new HashSet<PitchBendEvent>();
        var answers = new LegatoSlides.Answers();
        var chains = new PlayedChains(lookup, answers);
        foreach (var target in ScoreFacts.AllNotes(score).Where(note => IsReachedByTheWheel(note, answers)))
        {
            int track = (int)target.Beat.Voice.Bar.Staff.Track.Index;
            if (track < midiFile.Tracks.Count)
            {
                MoveEvents(target, chains, midiFile.Tracks[track], tickShift, wheelKeys, moved);
            }
        }

        // A value outside the range would be written as another one, far on the other side.
        foreach (var bend in midiFile.Tracks.SelectMany(midiTrack => midiTrack.Events).OfType<PitchBendEvent>())
        {
            bend.Value = Math.Clamp(bend.Value, 0, HighestWheel);
        }
    }

    private static bool IsReachedByTheWheel(Note note, LegatoSlides.Answers answers) =>
        LegatoSlides.IsTarget(note) && !note.IsTieDestination && !note.IsPercussion && !LegatoSlides.StartsOwnNote(note, answers);

    /// <summary>Moves the wheel events the note and its tied pieces made, each time they are played.</summary>
    private static void MoveEvents(Note target, PlayedChains chains, MidiTrack midiTrack, double tickShift,
        Dictionary<PitchBendEvent, double> wheelKeys, HashSet<PitchBendEvent> moved)
    {
        var pieces = LegatoSlides.TiedPieces(target);
        double key = NotePerformanceMidi.KeyOf(target);
        double length = pieces[^1].Beat.AbsolutePlaybackStart + pieces[^1].Beat.PlaybackDuration - target.Beat.AbsolutePlaybackStart;
        bool isStruckAgainAtItsEnd = pieces[^1].Beat.NextBeat?.Notes.Any(next => NotePerformanceMidi.KeyOf(next) == key && NoteEvents.HasOwnStart(next)) == true;
        for (int place = 0; place < chains.Passes.Count; place++)
        {
            var pass = chains.Passes[place];
            double offset = pass.MasterBar == target.Beat.Voice.Bar.MasterBar ? chains.DistanceAt(target, place) * PositionsPerSemitone : 0;
            if (offset == 0)
            {
                continue;
            }

            double start = pass.Start + target.Beat.PlaybackStart + tickShift;
            double end = start + length;
            // At its end lies the end of its own glide, unless the same key is struck there: then the event is that note's.
            var own = TrackEvents.Between(midiTrack, start, end + 1).OfType<PitchBendEvent>()
                .Where(bend => bend.Tick < end || (bend.Tick == end && !isStruckAgainAtItsEnd))
                .Where(bend => wheelKeys.TryGetValue(bend, out double of) && of == key && moved.Add(bend))
                .ToList();
            foreach (var bend in own)
            {
                bend.Value += offset;
            }

            if (own.Count > 0 && own.All(bend => bend.Tick > start))
            {
                var first = new PitchBendEvent(midiTrack.Events[0].Track, start, own[0].Channel, WheelCentre + offset);
                midiTrack.AddEvent(first);
                wheelKeys[first] = key;
            }
        }
    }
}
