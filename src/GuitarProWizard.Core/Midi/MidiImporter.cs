using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Midi;

/// <summary>Reads MIDI files (.mid, .midi) as songs: MIDI → alphaTex → alphaTab song → Guitar Pro 7 bytes.</summary>
public static class MidiImporter
{
    /// <summary>True when the bytes start like a Standard MIDI File, whatever the file is called.</summary>
    public static bool IsMidi(byte[] bytes) => FileSignatures.IsMidi(bytes);

    /// <summary>
    /// Converts a MIDI file to Guitar Pro 7 bytes, so splitting, Patterns and writing work exactly as for Guitar Pro
    /// files. Anything that had to be changed or left out is added to warnings.
    /// </summary>
    public static byte[] ToGuitarProBytes(byte[] midiBytes, List<string> warnings) =>
        GuitarProWriter.ToBytes(ToScore(midiBytes, warnings));

    /// <summary>Converts a MIDI file to a finished alphaTab song. Anything changed or left out is added to warnings.</summary>
    public static Score ToScore(byte[] midiBytes, List<string> warnings)
    {
        var song = MidiFileReader.Read(midiBytes);
        string alphaTex = MidiToAlphaTex.Write(song, warnings);
        var score = ScoreReader.ImportAlphaTex(alphaTex);
        AddTempoChangesInsideBars(score, song);
        return score;
    }

    /// <summary>
    /// The alphaTex text sets tempos at bar lines only; a tempo change inside a bar (a slow-down at the end of a song)
    /// is added at its place in the bar, so the song keeps the MIDI file's timing.
    /// </summary>
    private static void AddTempoChangesInsideBars(Score score, MidiSong song)
    {
        const double SamePlace = 1e-6;
        foreach (var change in song.Tempos.Where(change => change.Tick > 0))
        {
            double tick = change.Tick * (double)Building.BeatChunker.TicksPerQuarter / song.TicksPerQuarter;
            var masterBar = score.MasterBars.LastOrDefault(bar => bar.Start <= tick);
            if (masterBar == null)
            {
                continue;
            }

            double ratio = (tick - masterBar.Start) / masterBar.CalculateDuration();
            bool insideBar = ratio > SamePlace && ratio < 1;
            bool alreadyThere = masterBar.TempoAutomations.Any(automation => Math.Abs(automation.RatioPosition - ratio) < SamePlace);
            if (!insideBar || alreadyThere)
            {
                continue;
            }

            masterBar.TempoAutomations.Add(new Automation
            {
                Type = AutomationType.Tempo,
                Value = Math.Round(change.BeatsPerMinute),
                RatioPosition = ratio,
                IsLinear = false,
            });
        }
    }
}
