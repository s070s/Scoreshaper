using AlphaTab.Midi;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// alphaTab writes a tempo or a sound only where it changes in the written order, so after a repeat or a jump the changed ones would go on. Where a played
/// bar does not follow the bar before it in the written order and has no change of its own at its start, the tempo, instrument, volume and pan in force
/// there as written are set again. A song that plays straight through is not touched.
/// </summary>
internal static class JumpBackChanges
{
    private const double MicrosecondsPerMinute = 60000000.0;
    private const double DefaultBeatsPerMinute = 120;
    private const double TempoTolerance = 0.01;
    private const double HighestMidiValue = 127;

    public static void RestoreTempo(Score score, MidiFile midiFile, MidiTickLookup lookup, double tickShift)
    {
        var jumped = PassesJumpedTo(lookup);
        if (jumped.Count == 0 || midiFile.Tracks.Count == 0)
        {
            return;
        }

        var curve = new TempoCurve(score);
        var tempoTrack = midiFile.Tracks.FirstOrDefault(track => track.Events.OfType<TempoChangeEvent>().Any()) ?? midiFile.Tracks[0];
        var tempos = new SortedList<double, double>();
        foreach (var tempo in midiFile.Tracks.SelectMany(track => track.Events).OfType<TempoChangeEvent>())
        {
            tempos[tempo.Tick] = tempo.BeatsPerMinute;
        }

        foreach (var pass in jumped.Where(pass => BarInfoReader.TempoSetAtStart(pass.MasterBar) is null))
        {
            double tick = pass.Start + tickShift;
            double wanted = curve.At(curve.BarStart((int)pass.MasterBar.Index));
            var before = tempos.LastOrDefault(tempo => tempo.Key <= tick);
            double sounding = before.Value > 0 ? before.Value : DefaultBeatsPerMinute;
            // One tempo at a tick: a gradual change may have written the one that is reached here.
            if (tempos.ContainsKey(tick) || Math.Abs(wanted - sounding) < TempoTolerance)
            {
                continue;
            }

            tempoTrack.AddEvent(new TempoChangeEvent(tick, MicrosecondsPerMinute / wanted));
            tempos[tick] = wanted;
        }
    }

    public static void RestoreSounds(Score score, MidiFile midiFile, MidiTickLookup lookup, double tickShift)
    {
        var jumped = PassesJumpedTo(lookup);
        if (jumped.Count == 0)
        {
            return;
        }

        foreach (var track in score.Tracks.Where(track => track.Index < midiFile.Tracks.Count))
        {
            var midiTrack = midiFile.Tracks[(int)track.Index];
            var events = midiTrack.Events.ToList();
            int countBefore = events.Count;
            var inForce = SoundCarrier.ReadSoundsAtBarStarts(track);
            // A sound that is first changed further on is still the track's own one here.
            var changedKinds = inForce[^1].Keys.Concat(KindsOfLastBar(track)).Distinct().ToList();
            foreach (var pass in lookup.MasterBars.SkipWhile(pass => pass != jumped[0]))
            {
                int barIndex = (int)pass.MasterBar.Index;
                if (jumped.Contains(pass))
                {
                    var sounds = SoundCarrier.WithOwnSounds(inForce[barIndex], changedKinds, track);
                    RestoreAt(track, barIndex, pass.Start + tickShift, sounds, events);
                }

                SetInstrumentsOfTheBar(track, barIndex, pass.Start + tickShift, events);
            }

            if (events.Count > countBefore)
            {
                NotePerformanceMidi.Rewrite(midiTrack, events);
            }
        }
    }

    /// <summary>The played bars that do not follow the bar before them in the written order.</summary>
    private static List<MasterBarTickLookup> PassesJumpedTo(MidiTickLookup lookup) => [.. JumpedTo(lookup).Select(place => lookup.MasterBars[place])];

    /// <summary>The places of those played bars in the played order.</summary>
    internal static List<int> JumpedTo(MidiTickLookup lookup)
    {
        var passes = lookup.MasterBars;
        return [.. Enumerable.Range(0, passes.Count).Where(place => place > 0 && passes[place].MasterBar.Index != passes[place - 1].MasterBar.Index + 1)];
    }

    private static void RestoreAt(Track track, int barIndex, double tick, Dictionary<AutomationType, double> sounds, List<MidiEvent> events)
    {
        var channels = ChannelsOf(track);
        foreach (var (kind, value) in sounds.Where(sound => !ChangesAtStart(track, barIndex, sound.Key)))
        {
            foreach (double channel in channels)
            {
                SetWhenDifferent(track, events, tick, channel, kind, value);
            }
        }
    }

    // alphaTab leaves a program out that it believes is set already, which it may not be after one set here.
    private static void SetInstrumentsOfTheBar(Track track, int barIndex, double barTick, List<MidiEvent> events)
    {
        var changes = track.Staves.SelectMany(staff => staff.Bars[barIndex].Voices)
            .SelectMany(voice => voice.Beats)
            .SelectMany(beat => beat.Automations.Select(automation => (beat.PlaybackStart, Change: automation)))
            .Where(found => found.Change.Type == AutomationType.Instrument && !SoundCarrier.IsEmptyInstrumentChange(found.Change))
            .OrderBy(found => found.PlaybackStart);
        foreach (var (start, change) in changes)
        {
            foreach (double channel in ChannelsOf(track))
            {
                SetWhenDifferent(track, events, barTick + start, channel, AutomationType.Instrument, change.Value);
            }
        }
    }

    private static List<double> ChannelsOf(Track track) =>
        [.. new[] { track.PlaybackInfo.PrimaryChannel, track.PlaybackInfo.SecondaryChannel }.Distinct()];

    // What holds at the start of the last bar is every kind changed before it, so only its own changes are missing there.
    private static IEnumerable<AutomationType> KindsOfLastBar(Track track) =>
        track.Staves[0].Bars[^1].Voices.SelectMany(voice => voice.Beats).SelectMany(beat => beat.Automations)
            .Select(automation => automation.Type)
            .Where(type => type is AutomationType.Instrument or AutomationType.Volume or AutomationType.Balance);

    private static bool ChangesAtStart(Track track, int barIndex, AutomationType kind) =>
        track.Staves.SelectMany(staff => staff.Bars[barIndex].Voices)
            .SelectMany(voice => voice.Beats)
            .Where(beat => beat.PlaybackStart <= 0)
            .SelectMany(beat => beat.Automations)
            .Any(automation => automation.Type == kind && !SoundCarrier.IsEmptyInstrumentChange(automation));

    private static void SetWhenDifferent(Track track, List<MidiEvent> events, double tick, double channel, AutomationType kind, double songValue)
    {
        double wanted = kind switch
        {
            AutomationType.Instrument => songValue,
            AutomationType.Volume => MixerChanges.VolumeMessage(track, songValue),
            _ => MixerChanges.PanMessage(track, songValue),
        };
        var controller = kind == AutomationType.Volume ? ControllerType.VolumeCoarse : ControllerType.PanCoarse;
        bool isInstrument = kind == AutomationType.Instrument;
        double? sounding = isInstrument ? ProgramAt(events, tick, channel) : ControlAt(events, tick, channel, controller);
        if (sounding == wanted)
        {
            return;
        }

        MidiEvent change = isInstrument
            ? new ProgramChangeEvent(track.Index, tick, channel, wanted)
            : new ControlChangeEvent(track.Index, tick, channel, controller, wanted);
        // In front of the notes of its tick, so they sound with it, and behind what is already set there.
        int place = events.FindIndex(other => other.Tick > tick || (other.Tick == tick && other is NoteOnEvent));
        events.Insert(place < 0 ? events.Count : place, change);
    }

    private static double? ControlAt(List<MidiEvent> events, double tick, double channel, ControllerType controller)
    {
        var last = events.OfType<ControlChangeEvent>()
            .LastOrDefault(change => change.Tick <= tick && change.Channel == channel && change.Controller == controller);
        return last is null ? null : Math.Clamp(last.Value, 0, HighestMidiValue);
    }

    private static double? ProgramAt(List<MidiEvent> events, double tick, double channel) =>
        events.OfType<ProgramChangeEvent>().LastOrDefault(change => change.Tick <= tick && change.Channel == channel)?.Program;
}
