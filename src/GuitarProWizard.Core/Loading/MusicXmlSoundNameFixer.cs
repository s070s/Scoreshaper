using System.Runtime.CompilerServices;
using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Music;
using static GuitarProWizard.Core.Loading.MusicXmlFile;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A MusicXML file may name an instrument in words only (instrument-sound, or just the title of the part). alphaTab reads the MIDI numbers
/// only, so such a part opened as a piano and its drums were silent. The numbers the words stand for are written into the file before it
/// is read. A part that names a MIDI sound of its own is left as it is.
/// </summary>
public static class MusicXmlSoundNameFixer
{
    private const int DrumChannelNumber = 10;
    private const int OpenHiHat = 46;
    private const int ClosedHiHat = 42;
    private const int MiddleTom = 47;

    /// <summary>One score-part; <see cref="Number"/> counts from 1, as the song counts its tracks.</summary>
    private sealed record SourcePart(XElement ScorePart, bool IsDrums, bool NamesSound, string Name, int Number);

    private static readonly ConditionalWeakTable<Score, List<string>> PianoParts = new();

    // The start of an instrument-sound and its General MIDI sound, counted from 0. A longer start stands before a shorter one.
    private static readonly (string Start, int Program)[] Sounds =
    [
        ("pluck.guitar.acoustic", 25), ("pluck.guitar.electric", 27), ("pluck.guitar.nylon", 24), ("pluck.guitar", 25),
        ("pluck.bass.acoustic", 32), ("pluck.bass", 33), ("pluck.banjo", 105), ("pluck.ukulele", 24), ("pluck.mandolin", 25),
        ("pluck.harp", 46), ("pluck.sitar", 104),
        ("keyboard.piano.electric", 4), ("keyboard.piano", 0), ("keyboard.harpsichord", 6), ("keyboard.celesta", 8),
        ("keyboard.organ", 19), ("keyboard.accordion", 21),
        ("pitched-percussion.glockenspiel", 9), ("pitched-percussion.vibraphone", 11), ("pitched-percussion.marimba", 12),
        ("pitched-percussion.xylophone", 13), ("pitched-percussion", 14),
        ("strings.violin", 40), ("strings.viola", 41), ("strings.cello", 42), ("strings.contrabass", 43), ("strings", 48),
        ("voice", 52),
        ("brass.trumpet", 56), ("brass.trombone", 57), ("brass.tuba", 58), ("brass.french-horn", 60), ("brass", 61),
        ("wind.reed.saxophone.soprano", 64), ("wind.reed.saxophone.alto", 65), ("wind.reed.saxophone.tenor", 66),
        ("wind.reed.saxophone.baritone", 67), ("wind.reed.saxophone", 65), ("wind.reed.oboe", 68), ("wind.reed.english-horn", 69),
        ("wind.reed.bassoon", 70), ("wind.reed", 71),
        ("wind.flutes.flute.piccolo", 72), ("wind.flutes.recorder", 74), ("wind.flutes", 73),
        ("synth.pad", 88), ("synth.effects", 96), ("synth", 80),
        ("drum.timpani", 47), ("drum.taiko", 116), ("effect", 122),
    ];

    private static readonly (string Start, int Number)[] DrumSounds =
    [
        ("drum.bass-drum", 36), ("drum.snare-drum", 38), ("drum.tom-tom", MiddleTom), ("metal.hi-hat", ClosedHiHat),
        ("metal.cymbal.crash", 49), ("metal.cymbal.ride", 51), ("metal.cymbal.splash", 55), ("metal.cymbal.chinese", 52),
        ("metal.cymbal", 49), ("metal.bells.cowbell", 56),
    ];

    private static readonly (string Words, int Number)[] DrumNames =
    [
        ("bass drum", 36), ("kick", 36), ("snare", 38), ("open hi", OpenHiHat), ("hi-hat", ClosedHiHat), ("hi hat", ClosedHiHat),
        ("hihat", ClosedHiHat), ("floor tom", 43), ("low tom", 45), ("high tom", 50), ("tom", MiddleTom), ("ride", 51), ("crash", 49),
        ("splash", 55), ("china", 52), ("cowbell", 56), ("cymbal", 49),
    ];

    /// <summary>
    /// The file with the MIDI numbers filled in (the same bytes when there is nothing to fill in), and the names of the parts that stay
    /// a piano because neither words nor numbers name their instrument.
    /// </summary>
    public static (byte[] Bytes, List<string> PianoNames) Fix(byte[] fileBytes)
    {
        var document = TryRead(fileBytes);
        if (document is null)
        {
            return (fileBytes, []);
        }

        bool isChanged = false;
        var pianoNames = new List<string>();
        foreach (var part in PartsOf(document))
        {
            // Every drum instrument needs its own number, also in a part that names a sound.
            if (part.IsDrums)
            {
                isChanged |= GiveDrumNumbers(part.ScorePart);
                continue;
            }

            if (part.NamesSound)
            {
                continue;
            }

            if (StaysPiano(part))
            {
                // The name the song shows for a track without one.
                pianoNames.Add(part.Name.Length > 0 ? part.Name : $"Track {part.Number}");
            }

            isChanged |= GiveSounds(part);
        }

        return (isChanged ? ToBytes(document) : fileBytes, pianoNames);
    }

    /// <summary>Keeps the names for <see cref="WarningsFor"/> with the song that was read.</summary>
    public static void Remember(Score score, List<string> pianoNames)
    {
        if (pianoNames.Count > 0)
        {
            PianoParts.AddOrUpdate(score, pianoNames);
        }
    }

    /// <summary>What to tell the user about the instruments of a loaded song: nothing, or one sentence that names the parts.</summary>
    public static IEnumerable<string> WarningsFor(Score score) =>
        PianoParts.TryGetValue(score, out var names) ? [MidiFileReader.UnknownInstrumentSentence(names)] : [];

    // A part named for the keys is meant to play as a piano.
    private static bool StaysPiano(SourcePart part) =>
        ProgramOfFirst(part) is null && InstrumentFamilies.FamilyNamedBy(part.Name) != InstrumentFamily.Keys;

    private static List<SourcePart> PartsOf(XDocument document)
    {
        var bodies = Named(document.Root!.Elements(), "part").ToList();
        var parts = new List<SourcePart>();
        foreach (var scorePart in Named(document.Root.Descendants(), "score-part"))
        {
            var first = Named(scorePart.Elements(), "score-instrument").FirstOrDefault();
            var midi = MidiOf(scorePart, IdOf(first));
            bool namesSound = midi is not null && Child(midi, "midi-program") is not null;
            string name = Child(scorePart, "part-name")?.Value ?? "";
            string plainName = string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            var body = bodies.Find(part => IdOf(part) == IdOf(scorePart));
            parts.Add(new SourcePart(scorePart, IsDrumPart(scorePart, body), namesSound, plainName, parts.Count + 1));
        }

        return parts;
    }

    private static bool IsDrumPart(XElement scorePart, XElement? body)
    {
        bool hasDrumNumber = Named(scorePart.Elements(), "midi-instrument")
            .Any(midi => Child(midi, "midi-unpitched") is not null || Value(midi, "midi-channel") == DrumChannelNumber);
        var inside = body?.Descendants() ?? [];
        return hasDrumNumber || Named(inside, "unpitched").Any() || Named(inside, "sign").Any(sign => sign.Value.Trim() == "percussion");
    }

    private static bool GiveDrumNumbers(XElement scorePart)
    {
        bool isChanged = false;
        foreach (var instrument in Named(scorePart.Elements(), "score-instrument").ToList())
        {
            var midi = MidiOf(scorePart, IdOf(instrument));
            if (midi is not null && Child(midi, "midi-unpitched") is not null)
            {
                continue;
            }

            if (DrumNumberOf(instrument) is not { } number)
            {
                continue;
            }

            midi ??= AddMidi(scorePart, IdOf(instrument));
            if (Child(midi, "midi-channel") is null)
            {
                AddValue(midi, "midi-channel", DrumChannelNumber);
            }

            // The file counts from 1.
            AddValue(midi, "midi-unpitched", number + 1);
            isChanged = true;
        }

        return isChanged;
    }

    private static int? DrumNumberOf(XElement instrument)
    {
        string sound = SoundNameOf(instrument);
        string name = (Child(instrument, "instrument-name")?.Value ?? "").ToLowerInvariant();
        int? fromSound = DrumSounds.Where(entry => sound.StartsWith(entry.Start, StringComparison.Ordinal)).Select(entry => (int?)entry.Number).FirstOrDefault();
        int? fromName = DrumNames.Where(entry => name.Contains(entry.Words, StringComparison.Ordinal)).Select(entry => (int?)entry.Number).FirstOrDefault();
        // The sound names know no open hi-hat and no single tom; the instrument name does.
        return fromSound is ClosedHiHat or MiddleTom ? fromName ?? fromSound : fromSound ?? fromName;
    }

    private static bool GiveSounds(SourcePart part)
    {
        var instruments = Named(part.ScorePart.Elements(), "score-instrument").ToList();
        if (instruments.Count == 0)
        {
            return GiveNewInstrument(part);
        }

        bool isChanged = false;
        foreach (var instrument in instruments)
        {
            var midi = MidiOf(part.ScorePart, IdOf(instrument));
            int? program = instrument == instruments[0] ? ProgramOfFirst(part) : ProgramOfSound(instrument);
            if (program is not { } found || (midi is not null && Child(midi, "midi-program") is not null))
            {
                continue;
            }

            AddValue(midi ?? AddMidi(part.ScorePart, IdOf(instrument)), "midi-program", found + 1);
            isChanged = true;
        }

        return isChanged;
    }

    /// <summary>A part with a title only gets an instrument to carry the sound its title names.</summary>
    private static bool GiveNewInstrument(SourcePart part)
    {
        if (ProgramOfFirst(part) is not { } program)
        {
            return false;
        }

        var space = part.ScorePart.Name.Namespace;
        string id = $"{IdOf(part.ScorePart)}-I1";
        part.ScorePart.Add(new XElement(space + "score-instrument", new XAttribute("id", id), new XElement(space + "instrument-name", part.Name)));
        AddValue(AddMidi(part.ScorePart, id), "midi-program", program + 1);
        return true;
    }

    /// <summary>By the sound name of the first instrument, else by the title of the part.</summary>
    private static int? ProgramOfFirst(SourcePart part)
    {
        var first = Named(part.ScorePart.Elements(), "score-instrument").FirstOrDefault();
        int? bySound = first is null ? null : ProgramOfSound(first);
        return bySound ?? MidiFileReader.ProgramNamedBy(part.Name);
    }

    private static int? ProgramOfSound(XElement instrument)
    {
        string sound = SoundNameOf(instrument);
        return Sounds.Where(entry => sound.StartsWith(entry.Start, StringComparison.Ordinal)).Select(entry => (int?)entry.Program).FirstOrDefault();
    }

    private static string SoundNameOf(XElement instrument) => Child(instrument, "instrument-sound")?.Value.Trim() ?? "";

    private static string? IdOf(XElement? element) => element?.Attribute("id")?.Value;

    private static XElement? MidiOf(XElement scorePart, string? id) =>
        Named(scorePart.Elements(), "midi-instrument").FirstOrDefault(midi => id is null || IdOf(midi) == id);

    private static XElement AddMidi(XElement scorePart, string? id)
    {
        var midi = new XElement(scorePart.Name.Namespace + "midi-instrument", new XAttribute("id", id ?? ""));
        scorePart.Add(midi);
        return midi;
    }

    private static void AddValue(XElement midi, string name, int value) => midi.Add(new XElement(midi.Name.Namespace + name, value));
}
