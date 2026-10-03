using System.Globalization;
using System.Text;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Midi;

/// <summary>
/// Writes a <see cref="MidiSong"/> as alphaTex, alphaTab's text format for music. alphaTab then builds a proper song
/// from it (ties, drum sounds, tunings), so the rest of the app treats it like any Guitar Pro file.
/// </summary>
public static class MidiToAlphaTex
{
    // Note lengths in 32nd-note steps, longest first, as alphaTex durations (1 = whole note).
    private static readonly (int Steps, int Value, bool Dotted)[] NoteLengths =
    [
        (32, 1, false), (24, 2, true), (16, 2, false), (12, 4, true), (8, 4, false),
        (6, 8, true), (4, 8, false), (3, 16, true), (2, 16, false), (1, 32, false),
    ];

    // General MIDI drum sounds alphaTab can write (Acoustic Bass Drum to Open Triangle).
    private const int LowestDrumSound = 35;
    private const int HighestDrumSound = 81;
    private const int StartHandPosition = 3;

    // A setting such as \tuning or \tempo would read a following "(chord)" as more of its own values, so every bar starts
    // with a duration marker after its settings (settings must come before it). Every beat carries its own length anyway.
    private const string BarContentStart = ":4 ";

    public static string Write(MidiSong song, List<string> warnings)
    {
        var parts = song.Parts.Where(part => part.Notes.Count > 0).ToList();
        if (parts.Count == 0)
        {
            throw new InvalidDataException("This MIDI file has no notes.");
        }

        int endStep = parts.SelectMany(part => part.Notes).Max(note => BarLayout.ToStep(note.EndTick, song.TicksPerQuarter));
        var bars = BarLayout.Build(song, endStep, warnings);
        var text = new StringBuilder();
        if (song.Title.Length > 0)
        {
            text.Append($"\\title {Quote(song.Title)} ");
        }

        text.Append($"\\tempo {bars[0].BeatsPerMinute} . ");
        for (int index = 0; index < parts.Count; index++)
        {
            // Time signatures and tempos belong to the whole song; writing them once, in the first track, is enough.
            AppendTrack(text, parts[index], song.TicksPerQuarter, bars, writeBarSettings: index == 0, warnings);
        }

        return text.ToString();
    }

    private static void AppendTrack(StringBuilder text, MidiPart part, int ticksPerQuarter, List<BarSlot> bars, bool writeBarSettings, List<string> warnings)
    {
        var voices = VoiceBuilder.Build(part, ticksPerQuarter, warnings);
        var family = part.IsDrums ? InstrumentFamily.Drums : InstrumentFamilies.OfProgram(part.Program);
        var tuning = part.IsDrums ? new Tuning([]) : TabPlanner.ChooseTuning(family, part.Notes.Min(note => note.Pitch));
        int leftOut = tuning.IsFretted ? PlaceOnStrings(voices, tuning) : 0;
        leftOut += part.IsDrums ? RemoveUnknownDrumSounds(voices) : 0;
        if (leftOut > 0)
        {
            warnings.Add($"{part.Name}: {leftOut} notes could not be written ({DescribeLimit(part, tuning)}) and were left out.");
        }

        text.Append($"\\track {Quote(part.Name)} ");
        text.Append(part.IsDrums ? "\\instrument percussion " : $"\\instrument {part.Program} ");
        if (tuning.IsFretted)
        {
            text.Append($"\\tuning {string.Join(" ", tuning.OpenStrings.Select(NoteNames.ToName))} ");
        }

        for (int voiceIndex = 0; voiceIndex < voices.Count; voiceIndex++)
        {
            if (voiceIndex > 0)
            {
                text.Append("\\voice ");
            }

            AppendVoice(text, voices[voiceIndex], bars, tuning, part.IsDrums, writeBarSettings && voiceIndex == 0);
        }
    }

    private static string DescribeLimit(MidiPart part, Tuning tuning) =>
        part.IsDrums ? "drum sounds alphaTab does not know" : $"outside {tuning.OpenStrings.Length} strings and {TabPlanner.MaxFret} frets";

    /// <summary>Chooses strings and frets chord by chord, keeping the hand close to the last chord. Returns notes left out.</summary>
    private static int PlaceOnStrings(List<List<Chord>> voices, Tuning tuning)
    {
        int leftOut = 0;
        foreach (var voice in voices)
        {
            int hand = StartHandPosition;
            foreach (var chord in voice)
            {
                chord.Places = TabPlanner.PlaceChord(chord.Pitches, tuning, hand);
                hand = TabPlanner.HandPositionAfter(chord.Places, hand);
                leftOut += chord.Places.Count(place => place is null);
            }
        }

        return leftOut;
    }

    private static int RemoveUnknownDrumSounds(List<List<Chord>> voices)
    {
        int removed = 0;
        foreach (var chord in voices.SelectMany(voice => voice))
        {
            removed += chord.Pitches.RemoveAll(pitch => pitch < LowestDrumSound || pitch > HighestDrumSound);
        }

        return removed;
    }

    private static void AppendVoice(StringBuilder text, List<Chord> voice, List<BarSlot> bars, Tuning tuning, bool isDrums, bool writeBarSettings)
    {
        int chordIndex = 0;
        BarSlot? previous = null;
        foreach (var bar in bars)
        {
            if (writeBarSettings)
            {
                AppendBarSettings(text, bar, previous);
            }

            text.Append(BarContentStart);
            chordIndex = AppendBar(text, voice, chordIndex, bar, tuning, isDrums);
            text.Append("| ");
            previous = bar;
        }
    }

    private static void AppendBarSettings(StringBuilder text, BarSlot bar, BarSlot? previous)
    {
        bool newSignature = previous is null
            ? bar.Numerator != 4 || bar.Denominator != 4
            : bar.Numerator != previous.Numerator || bar.Denominator != previous.Denominator;
        if (newSignature)
        {
            text.Append($"\\ts {bar.Numerator} {bar.Denominator} ");
        }

        bool newTempo = previous is not null && bar.BeatsPerMinute != previous.BeatsPerMinute;
        if (newTempo)
        {
            text.Append($"\\tempo {bar.BeatsPerMinute} ");
        }
    }

    /// <summary>Writes one bar of one voice and returns the first chord that is not finished yet.</summary>
    private static int AppendBar(StringBuilder text, List<Chord> voice, int chordIndex, BarSlot bar, Tuning tuning, bool isDrums)
    {
        int cursor = bar.Start;
        while (chordIndex < voice.Count && voice[chordIndex].Start < bar.End)
        {
            var chord = voice[chordIndex];
            int pieceStart = Math.Max(chord.Start, cursor);
            int pieceEnd = Math.Min(chord.End, bar.End);
            AppendRests(text, pieceStart - cursor);
            AppendChord(text, chord, pieceEnd - pieceStart, tiedFromBefore: chord.Start < bar.Start, tuning, isDrums);
            cursor = Math.Max(cursor, pieceEnd);
            if (chord.End > bar.End)
            {
                // The chord carries on into the next bar, where it continues as tied notes.
                return chordIndex;
            }

            chordIndex++;
        }

        AppendRests(text, bar.End - cursor);
        return chordIndex;
    }

    private static void AppendRests(StringBuilder text, int steps)
    {
        foreach (var length in SplitLength(steps))
        {
            AppendBeat(text, "r", length);
        }
    }

    /// <summary>A chord longer than one written note is written as several notes tied together.</summary>
    private static void AppendChord(StringBuilder text, Chord chord, int steps, bool tiedFromBefore, Tuning tuning, bool isDrums)
    {
        bool tied = tiedFromBefore;
        foreach (var length in SplitLength(steps))
        {
            string notes = isDrums && tied ? "" : ChordNotes(chord, tied, tuning, isDrums);
            AppendBeat(text, notes.Length == 0 ? "r" : $"({notes})", length);
            tied = true;
        }
    }

    private static string ChordNotes(Chord chord, bool tied, Tuning tuning, bool isDrums)
    {
        if (isDrums)
        {
            return string.Join(" ", chord.Pitches);
        }

        if (!tuning.IsFretted)
        {
            return string.Join(" ", chord.Pitches.Select(pitch => NoteNames.ToName(pitch) + (tied ? "{t}" : "")));
        }

        var places = chord.Places.Where(place => place is not null).Select(place => place!);
        return string.Join(" ", places.Select(place => tied ? $"-.{place.String}" : $"{place.Fret}.{place.String}"));
    }

    private static void AppendBeat(StringBuilder text, string content, (int Value, bool Dotted) length)
    {
        text.Append(content).Append('.').Append(length.Value.ToString(CultureInfo.InvariantCulture));
        text.Append(length.Dotted ? " {d} " : " ");
    }

    /// <summary>Splits a length into written note lengths, longest first (5 sixteenths = quarter + sixteenth).</summary>
    private static List<(int Value, bool Dotted)> SplitLength(int steps)
    {
        var lengths = new List<(int Value, bool Dotted)>();
        int left = steps;
        foreach (var length in NoteLengths)
        {
            while (left >= length.Steps)
            {
                lengths.Add((length.Value, length.Dotted));
                left -= length.Steps;
            }
        }

        return lengths;
    }

    private static string Quote(string text) => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
}
