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
    public static Score ToScore(byte[] midiBytes, List<string> warnings)
    {
        var song = MidiFileReader.Read(midiBytes, warnings);
        string alphaTex = MidiToAlphaTex.Write(song, warnings, out var written);
        var score = ScoreReader.ImportAlphaTex(alphaTex);
        MidiNoteValues.Attach(score, song, written);
        AddTempoChanges(score, song);
        return score;
    }

    /// <summary>
    /// The alphaTex text sets only the first tempo. Every later change of the MIDI file is put at its place here in one
    /// pass, on a bar line or inside a bar, so each change is compared with the tempo really in force before it.
    /// </summary>
    private static void AddTempoChanges(Score score, MidiSong song)
    {
        const double SamePlace = 1e-6;
        double tempoInForce = score.Tempo;
        foreach (var change in song.Tempos.Where(change => change.Tick > 0))
        {
            double tick = change.Tick * (double)Building.BeatChunker.TicksPerQuarter / song.TicksPerQuarter;
            var masterBar = score.MasterBars.LastOrDefault(bar => bar.Start <= tick);
            if (masterBar == null)
            {
                continue;
            }

            double ratio = (tick - masterBar.Start) / masterBar.CalculateDuration();
            double beatsPerMinute = Math.Round(change.BeatsPerMinute);
            // A change after the last bar has no place in the song.
            if (ratio >= 1 || beatsPerMinute == tempoInForce)
            {
                continue;
            }

            masterBar.TempoAutomations.Add(new Automation
            {
                Type = AutomationType.Tempo,
                Value = beatsPerMinute,
                RatioPosition = ratio < SamePlace ? 0 : ratio,
                IsLinear = false,
            });
            tempoInForce = beatsPerMinute;
        }
    }
}
