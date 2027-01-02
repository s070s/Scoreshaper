using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Midi;

/// <summary>Reads MIDI files (.mid, .midi) as songs: MIDI → alphaTex → alphaTab song → Guitar Pro 7 bytes.</summary>
public static class MidiImporter
{
    /// <summary>True when the bytes start like a Standard MIDI File, whatever the file is called.</summary>
    public static bool IsMidi(byte[] bytes) => FileSignatures.IsMidi(bytes) || FileSignatures.IsRiffMidi(bytes);

    /// <summary>Converts a MIDI file to a finished alphaTab song. Anything changed or left out is added to warnings.</summary>
    public static Score ToScore(byte[] midiBytes, List<string> warnings, SingleLine? singleLine = null, bool finerPlaces = true, int? tuningLowestNote = null)
    {
        var song = MidiFileReader.Read(midiBytes, warnings);
        string alphaTex = MidiToAlphaTex.Write(song, warnings, out var written, singleLine, finerPlaces, tuningLowestNote);
        var score = ReadSongText(alphaTex);
        MidiNoteValues.Attach(score, song, written);
        AddTempoChanges(score, song);
        AddKeys(score, song);
        AddDrumKits(score, song);
        AddInstrumentChanges(score, song);
        AddMixer(score, song);
        MidiMapImport.Add(score, song, warnings);
        return score;
    }

    /// <summary>Reads the song text made from a MIDI file (also the opening for tests).</summary>
    internal static Score ReadSongText(string alphaTex) => ScoreReader.ImportOwnAlphaTex(alphaTex);

    /// <summary>
    /// The volume and pan of each part, in the song's 17 steps. When one part of the file sets a volume, the others play with the start volume of MIDI, so the
    /// tracks keep their relation; a file that sets none keeps the song's own.
    /// </summary>
    private static void AddMixer(Score score, MidiSong song)
    {
        // The same parts, in the same order, as the tracks were written from.
        var parts = song.Parts.Where(part => part.Notes.Count > 0).ToList();
        bool hasVolumes = parts.Any(part => part.Volume != null);
        for (int index = 0; index < parts.Count && index < score.Tracks.Count; index++)
        {
            var sound = score.Tracks[index].PlaybackInfo;
            int? volume = parts[index].Volume ?? (hasVolumes ? MidiChannelLevels.StartVolume : null);
            if (volume is { } loud)
            {
                sound.Volume = LevelOf(loud);
            }

            if (parts[index].Balance is { } pan)
            {
                sound.Balance = LevelOf(pan);
            }
        }
    }

    // A controller value (0-127) as a level of the song (0-16): 8 steps make one level, halves go up.
    private static int LevelOf(int controllerValue) => Math.Clamp((controllerValue + 4) / 8, 0, 16);

    /// <summary>The sound number of the drum channel names the drum kit; alphaTab sets it to 0 while it reads the text.</summary>
    private static void AddDrumKits(Score score, MidiSong song)
    {
        // The same parts, in the same order, as the tracks were written from.
        var parts = song.Parts.Where(part => part.Notes.Count > 0).ToList();
        for (int index = 0; index < parts.Count && index < score.Tracks.Count; index++)
        {
            if (parts[index].IsDrums)
            {
                SetDrumKit(score.Tracks[index], parts[index].Program);
            }
        }
    }

    private static void SetDrumKit(Track track, int kit)
    {
        track.PlaybackInfo.Program = kit;
        // The text's own mark would take over from the kit when the song plays.
        var marks = track.Staves.SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats)
            .SelectMany(beat => beat.Automations)
            .Where(automation => automation.Type == AutomationType.Instrument);
        foreach (var mark in marks)
        {
            mark.Value = kit;
        }
    }

    /// <summary>A key holds from the bar its change falls in, in every track, until the next one.</summary>
    private static void AddKeys(Score score, MidiSong song)
    {
        double scale = Building.BeatChunker.TicksPerQuarter / (double)song.TicksPerQuarter;
        var staves = score.Tracks.SelectMany(track => track.Staves).ToList();
        foreach (var key in song.Keys)
        {
            double tick = key.Tick * scale;
            var first = score.MasterBars.LastOrDefault(bar => bar.Start <= tick);
            // A change after the last bar has no place in the song.
            if (first == null || tick >= first.Start + first.CalculateDuration())
            {
                continue;
            }

            var signature = (KeySignature)key.Sharps;
            var type = key.IsMinor ? KeySignatureType.Minor : KeySignatureType.Major;
            foreach (var masterBar in score.MasterBars.Skip((int)first.Index))
            {
                (masterBar.KeySignature, masterBar.KeySignatureType) = (signature, type);
                staves.ForEach(staff => SetKey(staff.Bars[(int)masterBar.Index], signature, type));
            }
        }
    }

    private static void SetKey(Bar bar, KeySignature signature, KeySignatureType type) => (bar.KeySignature, bar.KeySignatureType) = (signature, type);

    /// <summary>Each later change goes on the first beat with notes that starts at or after it: there the new sound is heard first.</summary>
    private static void AddInstrumentChanges(Score score, MidiSong song)
    {
        // A change written a moment after its note still belongs to that note.
        const double Slack = Building.BeatChunker.TicksPerQuarter / 24.0;
        double scale = Building.BeatChunker.TicksPerQuarter / (double)song.TicksPerQuarter;
        // The same parts, in the same order, as the tracks were written from.
        var parts = song.Parts.Where(part => part.Notes.Count > 0).ToList();
        for (int index = 0; index < parts.Count && index < score.Tracks.Count; index++)
        {
            var beats = score.Tracks[index].Staves[0].Bars
                .SelectMany(bar => bar.Voices)
                .SelectMany(voice => voice.Beats)
                .Where(beat => beat.Notes.Count > 0)
                .OrderBy(beat => beat.AbsolutePlaybackStart)
                .ToList();
            foreach (var change in parts[index].ProgramChanges)
            {
                SetInstrument(beats.FirstOrDefault(beat => beat.AbsolutePlaybackStart >= (change.Tick * scale) - Slack), change.Program);
            }
        }
    }

    private static void SetInstrument(Beat? beat, int program)
    {
        if (beat == null)
        {
            return;
        }

        // Of two changes that reach the same beat, the later one counts.
        foreach (var earlier in beat.Automations.Where(automation => automation.Type == AutomationType.Instrument).ToList())
        {
            beat.Automations.Remove(earlier);
        }

        beat.Automations.Add(new Automation { Type = AutomationType.Instrument, Value = program, RatioPosition = 0, IsLinear = false });
    }

    /// <summary>
    /// The alphaTex text sets only the first tempo. Every later change of the MIDI file is put at its place here in one
    /// pass, on a bar line or inside a bar, so each change is compared with the tempo really in force before it.
    /// </summary>
    private static void AddTempoChanges(Score score, MidiSong song)
    {
        const double SamePlace = 1e-6;
        // A change under one beat a minute is kept for the timing but shows no mark, or a file that breathes a little would be full of them.
        const double SmallestShownStep = 1 - 1e-6;
        double tempoInForce = score.Tempo;
        double shownTempo = score.Tempo;
        foreach (var change in song.Tempos.Where(change => change.Tick > 0))
        {
            double tick = change.Tick * (double)Building.BeatChunker.TicksPerQuarter / song.TicksPerQuarter;
            var masterBar = score.MasterBars.LastOrDefault(bar => bar.Start <= tick);
            if (masterBar == null)
            {
                continue;
            }

            double ratio = (tick - masterBar.Start) / masterBar.CalculateDuration();
            double beatsPerMinute = Math.Round(change.BeatsPerMinute, 2);
            // A change after the last bar has no place in the song.
            if (ratio >= 1 || beatsPerMinute == tempoInForce)
            {
                continue;
            }

            bool isShown = Math.Abs(beatsPerMinute - shownTempo) >= SmallestShownStep;
            masterBar.TempoAutomations.Add(new Automation
            {
                Type = AutomationType.Tempo,
                Value = beatsPerMinute,
                RatioPosition = ratio < SamePlace ? 0 : ratio,
                IsLinear = false,
                IsVisible = isShown,
            });
            tempoInForce = beatsPerMinute;
            shownTempo = isShown ? beatsPerMinute : shownTempo;
        }
    }
}
