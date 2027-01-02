using AlphaTab;
using AlphaTab.Midi;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// alphaTab follows ties and legato slides in the written order only. Where the music jumps (a repeat, an ending, a sign), the note held or slid into the
/// bar written next ends at the jump, and a note held or slid into the bar that is played instead is struck there, because nothing sounds that it could
/// go on from. Drums are left alone: a ringing cymbal would be struck again. A song that plays straight through is not touched.
/// </summary>
internal sealed class JumpedTies
{
    private readonly PlayedChains chains;
    private readonly PairedNotesHandler handler;
    private readonly double tickShift;
    private readonly TempoCurve tempo;
    private readonly SlidePlaybackSettings slides = ScoreReader.CreateAlphaTabSettings().Player.Slide;

    // One track at a time: its note-ons by key, its wheel events, and what changes.
    private readonly Dictionary<double, List<NoteOnEvent>> strikes;
    private readonly List<PitchBendEvent> wheel;
    private readonly HashSet<MidiEvent> removed = [];
    private readonly List<MidiEvent> added = [];

    private JumpedTies(Score score, MidiTrack midiTrack, PlayedChains chains, double tickShift, PairedNotesHandler handler)
    {
        this.chains = chains;
        this.handler = handler;
        this.tickShift = tickShift;
        tempo = new TempoCurve(score);
        strikes = midiTrack.Events.OfType<NoteOnEvent>().GroupBy(on => on.NoteKey).ToDictionary(group => group.Key, group => group.ToList());
        wheel = [.. midiTrack.Events.OfType<PitchBendEvent>()];
    }

    public static void Apply(Score score, MidiFile midiFile, MidiTickLookup lookup, double tickShift, PairedNotesHandler handler)
    {
        var chains = new PlayedChains(lookup, new LegatoSlides.Answers());
        if (chains.Jumps.Count == 0)
        {
            return;
        }

        foreach (var track in score.Tracks.Where(track => track.Index < midiFile.Tracks.Count))
        {
            var midiTrack = midiFile.Tracks[(int)track.Index];
            var ties = new JumpedTies(score, midiTrack, chains, tickShift, handler);
            bool isChanged = false;
            // In the order of time: a note struck at one jump may be held over the next one.
            foreach (int place in chains.Jumps)
            {
                foreach (var staff in track.Staves.Where(staff => !staff.IsPercussion))
                {
                    isChanged |= ties.Jump(staff, place);
                }
            }

            if (isChanged)
            {
                NotePerformanceMidi.Rewrite(midiTrack, midiTrack.Events.Where(midiEvent => !ties.removed.Contains(midiEvent)).Concat(ties.added));
            }
        }
    }

    /// <summary>Puts the notes at one jump right; true when something is held or slid over it.</summary>
    private bool Jump(Staff staff, int place)
    {
        double jumpTick = chains.Passes[place].Start + tickShift;
        var heldOut = NotesPlayedAt(staff, place - 1).Where(note => LeavesItsBar(note.TieDestination, note) || LeavesItsBar(LegatoTargetOf(note), note)).ToList();
        var heldIn = NotesPlayedAt(staff, place).Where(note => LeavesItsBar(chains.ComesFrom(note), note)).ToList();
        foreach (var note in heldOut)
        {
            double soundingKey = NotePerformanceMidi.KeyOf(chains.StruckNoteAt(note, place - 1));
            // The same pitch is held into both bars: it rings on.
            var goesOn = heldIn.Find(held => held.IsTieDestination && note.TieDestination is not null
                && held.Beat.Voice.Index == note.Beat.Voice.Index && NotePerformanceMidi.KeyOf(held) == soundingKey);
            double end = goesOn is null ? jumpTick : jumpTick + goesOn.Beat.PlaybackStart + LengthOf(goesOn);
            bool isEnded = EndNotesOver(jumpTick, soundingKey, end);
            if (isEnded && goesOn is not null)
            {
                heldIn.Remove(goesOn);
            }

            if (LegatoTargetOf(note) is not null)
            {
                RemoveGlide(note, chains.Passes[place - 1].Start + tickShift, jumpTick);
            }
        }

        foreach (var note in heldIn)
        {
            Strike(note, jumpTick + note.Beat.PlaybackStart);
        }

        return heldOut.Count > 0 || heldIn.Count > 0;
    }

    private List<Note> NotesPlayedAt(Staff staff, int place) =>
        [.. SimileWriter.PlayedBar(staff.Bars[(int)chains.Passes[place].MasterBar.Index]).Voices.SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)];

    private static Note? LegatoTargetOf(Note note) => note.SlideOutType == SlideOutType.Legato ? note.SlideTarget : null;

    private static bool LeavesItsBar(Note? other, Note note) => other is not null && PlayedChains.BarIndexOf(other) != PlayedChains.BarIndexOf(note);

    /// <summary>Gives the sounding notes of a key that reach over the jump a new end; false when there are none.</summary>
    private bool EndNotesOver(double jumpTick, double key, double end)
    {
        var over = (strikes.GetValueOrDefault(key) ?? [])
            .Where(on => on.Tick < jumpTick && handler.Pairs.TryGetValue(on, out var off) && off.Tick > jumpTick)
            .ToList();
        foreach (var on in over)
        {
            handler.Pairs[on].Tick = end;
        }

        return over.Count > 0;
    }

    /// <summary>Takes the glide to a note out that is not played: the wheel stays at the note's own pitch.</summary>
    private void RemoveGlide(Note note, double barTick, double jumpTick)
    {
        double key = NotePerformanceMidi.KeyOf(note);
        double glideStart = LeftOutMarks.GlideStart(barTick + note.Beat.PlaybackStart, note.Beat.PlaybackDuration, slides);
        bool isStruckAgain = (strikes.GetValueOrDefault(key) ?? []).Exists(on => on.Tick == jumpTick);
        removed.UnionWith(wheel.Where(bend => bend.Tick > glideStart && (bend.Tick < jumpTick || (bend.Tick == jumpTick && !isStruckAgain))
            && handler.WheelKeys.TryGetValue(bend, out double of) && of == key));
    }

    private void Strike(Note note, double start)
    {
        double key = NotePerformanceMidi.KeyOf(note);
        double length = LengthOf(note);
        var info = note.Beat.Voice.Bar.Staff.Track.PlaybackInfo;
        var sound = HeldBend.Read(note);
        double height = (note.BendPoints is { Count: > 0 } bend ? bend[0].Value : sound.BendQuarters)
            + (note.Beat.WhammyBarPoints is { Count: > 0 } whammy ? whammy[0].Value : sound.WhammyQuarters);
        // Where its own wheel events are, else as alphaTab chooses it: moved notes on the second channel, so the others keep their pitch.
        double? ownChannel = wheel.Find(own => own.Tick >= start && own.Tick < start + length && !removed.Contains(own)
            && handler.WheelKeys.TryGetValue(own, out double of) && of == key)?.Channel;
        bool isMoved = height != 0 || note.HasBend || note.Beat.HasWhammyBar || note.Beat.Vibrato != VibratoType.None;
        double channel = ownChannel ?? (isMoved ? info.SecondaryChannel : info.PrimaryChannel);

        double track = note.Beat.Voice.Bar.Staff.Track.Index;
        double velocity = VelocityNotes.Of(note);
        var wheelStart = new PitchBendEvent(track, start, channel, LeftOutMarks.WheelAt(height));
        var on = new NoteOnEvent(track, start, channel, key, velocity);
        var off = new NoteOffEvent(track, start + length, channel, key, velocity);
        handler.WheelKeys[wheelStart] = key;
        handler.Pairs[on] = off;
        added.AddRange([wheelStart, on, off]);
        if (!strikes.TryGetValue(key, out var sameKey))
        {
            sameKey = [];
            strikes[key] = sameKey;
        }

        sameKey.Add(on);
    }

    /// <summary>From the start of the note to the end of what it is held or slid to, in the written order.</summary>
    private double LengthOf(Note note)
    {
        var last = note;
        while (chains.GoesTo(last) is { } next)
        {
            last = next;
        }

        double written = last.Beat.AbsolutePlaybackStart + last.Beat.PlaybackDuration - note.Beat.AbsolutePlaybackStart;
        return NoteStrokes.SoundingTicks(note, tempo, written);
    }
}
