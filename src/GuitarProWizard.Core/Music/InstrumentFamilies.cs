using System.Text.RegularExpressions;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Midi;

namespace GuitarProWizard.Core.Music;

public enum InstrumentFamily { Guitars, Bass, Drums, Keys, Vocals, Strings, Winds, Synth, Other }

/// <summary>
/// Family from the track's instrument sound (General MIDI program); drum tracks → Drums. A track is Vocals when its
/// name says so ("Lead Vocals", "Voice 2", "BV"), or when its name names no instrument and it uses the "Lead 6 (voice)"
/// sound or sings lyrics (a single-note line with a syllable under most notes). OWNER: module C.
/// </summary>
public static class InstrumentFamilies
{
    // Name parts that mean a singer anywhere in the name ("Lead Vocals", "Voice 2 (Axl, Izzy, Duff)", "Backing Vox").
    // "Choir" is left out: in these files it is nearly always a keyboard choir pad (see ChoirWords).
    private static readonly string[] VocalNameParts = ["vocal", "voice", "vox", "singer", "gesang", "vokal", "vokál", "вокал", "φωνή", "φωνη"];

    // Short names that mean a singer only as a whole word ("Voc.", "BV 1", "Voz"); "Vocoder" or "Chanting" do not count.
    private static readonly string[] VocalNameWords = ["voc", "bv", "bvs", "bgv", "voz", "voix", "voce", "canto", "chant", "coro", "coros"];

    // Name parts that name an instrument ("Lead Guitar", "Rhythm", "Keyboard 2"): such a track keeps its sound's family.
    private static readonly string[] InstrumentNameParts = ["guitar", "gitar", "chitarra", "bass", "drum", "piano", "keyboard", "synth", "rhythm"];

    // Short instrument names that count only as a whole word ("Gtr. 1", "Keys", "Solo Harmony"); "Morgan" is no organ.
    private static readonly string[] InstrumentNameWords = ["gtr", "gtrs", "guit", "keys", "kb", "organ", "perc", "solo", "riff", "sample", "samples",
        // Sound layers ("Background", "Pad", "Ambient FX") are synths or effects even when they use the voice sound;
        // a singer's track says so ("Background Vocals"), and vocal words are checked first.
        "background", "pad", "pads", "ambient", "ambience", "atmo", "atmosphere", "fx", "sfx", "effects",
        // Winds, bowed and plucked instruments: their parts often carry the song's words. "Lead" and "melody" are left out, as singers' tracks carry them.
        "clarinet", "clarinets", "sax", "saxes", "saxophone", "saxophones", "flute", "flutes", "piccolo", "piccolos", "oboe", "oboes", "bassoon", "bassoons",
        "recorder", "recorders", "trumpet", "trumpets", "cornet", "cornets", "trombone", "trombones", "tuba", "tubas", "horn", "horns", "harmonica", "harmonicas",
        "violin", "violins", "fiddle", "fiddles", "viola", "violas", "cello", "cellos", "contrabass", "contrabasses", "strings", "string", "harp", "harps",
        "accordion", "accordions", "ukulele", "ukuleles", "uke", "ukes", "banjo", "banjos", "mandolin", "mandolins"];

    // On a choir or voice sound this word names a keyboard sound, as an instrument name does.
    private static readonly string[] ChoirWords = ["choir"];

    // Winds whose name may hold "bass" ("Bass Clarinet"): a file without instrument numbers gives no tab for them.
    private static readonly string[] WindNameParts = ["clarinet", "trombone", "sax", "flute", "tuba", "bassoon"];

    private static readonly string[] DrumWords = ["drum", "drums", "percussion", "perc"];

    // A tuned instrument, not a drum kit.
    private const string SteelDrum = "steel drum";

    // General MIDI 1 to 8 are the pianos and 17 to 24 the organs (numbered from 0 here).
    private const int LastPianoProgram = 7;
    private const int FirstOrganProgram = 16;
    private const int LastOrganProgram = 23;

    // General MIDI 53 to 55 (numbered from 0: 52 Choir Aahs, 53 Voice Oohs, 54 Synth Voice).
    private const int FirstChoirProgram = 52;
    private const int LastChoirProgram = 54;

    // General MIDI 85 "Lead 6 (voice)" sits among the synth sounds, but Guitar Pro files mostly use it for the singer.
    private const int VoiceLeadProgram = 85;

    // The sounds played on strings with frets: guitars and basses (24 to 39) and the plucked ones from sitar to koto.
    private const int FirstGuitarProgram = 24;
    private const int LastBassProgram = 39;
    private const int FirstPluckedProgram = 104;
    private const int LastPluckedProgram = 107;

    // A sung line has a syllable under most of its notes; lyrics copied onto a busy instrument part run out early.
    private const double MinimumLyricShare = 0.5;

    // A sung line may hold a short two-note harmony now and then; strummed parts hold chords on most beats.
    private const double MaximumChordShare = 0.1;

    // General MIDI program groups: last program number of each group and its family.
    // 0-23 piano, chromatic percussion, organ; 24-31 guitar; 32-39 bass; 40-51 strings and ensembles;
    // 52 choir pad; 53-54 voice; 55 orchestra hit; 56-79 brass, reed, pipe; 80-103 synth; 104-127 ethnic, percussive, effects.
    private static readonly (int LastProgram, InstrumentFamily Family)[] ProgramGroups =
    [
        (23, InstrumentFamily.Keys),
        (31, InstrumentFamily.Guitars),
        (39, InstrumentFamily.Bass),
        (51, InstrumentFamily.Strings),
        (52, InstrumentFamily.Synth),
        (54, InstrumentFamily.Vocals),
        (55, InstrumentFamily.Other),
        (79, InstrumentFamily.Winds),
        (103, InstrumentFamily.Synth),
        (127, InstrumentFamily.Other),
    ];

    // Words for "<word> sound" in the remark on a track whose name and sound disagree. Only these families get a remark:
    // names like "Bassoon" or "Bass Clarinet" name winds, and strings, winds and "other" sounds are too varied to compare.
    private static readonly Dictionary<InstrumentFamily, string> SoundWords = new()
    {
        [InstrumentFamily.Guitars] = "guitar",
        [InstrumentFamily.Bass] = "bass",
        [InstrumentFamily.Drums] = "drum",
        [InstrumentFamily.Keys] = "keyboard",
        [InstrumentFamily.Synth] = "synth",
    };

    public static InstrumentFamily Of(Track track) => FamilyOf(track, readsLyrics: true);

    /// <summary>The rules of <see cref="Of"/> without the song's words: what an instrument can play does not change with them.</summary>
    internal static InstrumentFamily OfNameAndSound(Track track) => FamilyOf(track, readsLyrics: false);

    private static InstrumentFamily FamilyOf(Track track, bool readsLyrics)
    {
        if (track.IsPercussion)
        {
            return InstrumentFamily.Drums;
        }

        string name = track.Name ?? "";
        if (NameHas(name, VocalNameParts, VocalNameWords))
        {
            return InstrumentFamily.Vocals;
        }

        int program = (int)track.PlaybackInfo.Program;
        var soundFamily = OfProgram(program);
        bool isVoiceSound = program is >= FirstChoirProgram and <= LastChoirProgram or VoiceLeadProgram;
        bool namesInstrument = NameHas(name, InstrumentNameParts, InstrumentNameWords)
            || (isVoiceSound && NameHas(name, [], ChoirWords));
        if (namesInstrument && isVoiceSound)
        {
            // Sung words still say it is a singer; else it is a keyboard or a sound layer.
            return readsLyrics && SingsLyrics(track) ? InstrumentFamily.Vocals : InstrumentFamily.Synth;
        }

        if (namesInstrument || soundFamily == InstrumentFamily.Vocals)
        {
            return soundFamily;
        }

        // Guitar Pro has no real voice sound, so many files store the singer's melody with another sound.
        bool singsMelody = program == VoiceLeadProgram || (readsLyrics && SingsLyrics(track));
        return singsMelody ? InstrumentFamily.Vocals : soundFamily;
    }

    /// <summary>
    /// True when the track is played on strings, so that a string and a fret mean something to its player: its sound is a guitar, a bass or a plucked
    /// instrument, or its name says guitar or bass. Guitar Pro files give strings to pianos and singers too.
    /// </summary>
    public static bool PlaysOnStrings(Track track) =>
        (int)track.PlaybackInfo.Program is >= FirstGuitarProgram and <= LastBassProgram or >= FirstPluckedProgram and <= LastPluckedProgram
        || FamilyNamedBy(track.Name ?? "") is InstrumentFamily.Guitars or InstrumentFamily.Bass;

    /// <summary>True for a piano or organ sound, whose fingers are counted 1 to 5 from the thumb; the others count the thumb apart and then 1 to 4.</summary>
    public static bool CountsThumbAsOne(int program) => program is >= 0 and <= LastPianoProgram or >= FirstOrganProgram and <= LastOrganProgram;

    /// <summary>Family of a General MIDI program number (0-127); not for drum tracks.</summary>
    public static InstrumentFamily OfProgram(int program)
    {
        foreach (var group in ProgramGroups)
        {
            if (program <= group.LastProgram)
            {
                return group.Family;
            }
        }

        return InstrumentFamily.Other;
    }

    /// <summary>The 16 families of the General MIDI sounds, in order: each holds 8 programs in a row (program 0 to 7 are the pianos).</summary>
    public static IReadOnlyList<string> SoundFamilies { get; } =
    [
        "Piano", "Chromatic percussion", "Organ", "Guitar", "Bass", "Strings", "Ensemble", "Brass",
        "Reed", "Pipe", "Synth lead", "Synth pad", "Synth effects", "Ethnic", "Percussive", "Sound effects",
    ];

    /// <summary>The sounds of each family of <see cref="SoundFamilies"/>.</summary>
    public const int SoundsPerFamily = 8;

    /// <summary>The 128 General MIDI sounds by program number, in sentence case ("Acoustic guitar (steel)"); "FX" stays as it is.</summary>
    public static IReadOnlyList<string> SoundNames { get; } = [.. MidiFileReader.GeneralMidiInstruments.Select(SentenceCase)];

    /// <summary>The name of the sound of a General MIDI program (0-127), in sentence case; "Sound {program}" for a number outside the list.</summary>
    public static string SoundName(int program) => program >= 0 && program < SoundNames.Count ? SoundNames[program] : $"Sound {program}";

    /// <summary>The family (of <see cref="SoundFamilies"/>) of a General MIDI program (0-127).</summary>
    public static string SoundFamilyOf(int program) => SoundFamilies[program / SoundsPerFamily];

    private static string SentenceCase(string name)
    {
        const string KeptCapitals = "FX";
        string lower = name.ToLowerInvariant();
        string sentence = char.ToUpperInvariant(lower[0]) + lower[1..];
        return sentence.StartsWith(KeptCapitals, StringComparison.OrdinalIgnoreCase) ? KeptCapitals + sentence[KeptCapitals.Length..] : sentence;
    }

    /// <summary>Accepts family names in any case, singular or plural ("guitars", "Guitar", "Bass", "basses").</summary>
    public static bool TryParse(string text, out InstrumentFamily family)
    {
        string trimmed = (text ?? "").Trim();
        foreach (var candidate in Enum.GetValues<InstrumentFamily>())
        {
            if (Spellings[candidate].Any(spelling => string.Equals(spelling, trimmed, StringComparison.OrdinalIgnoreCase)))
            {
                family = candidate;
                return true;
            }
        }

        family = InstrumentFamily.Other;
        return false;
    }

    /// <summary>
    /// Says when the track's name names one instrument but its sound is another family ("guitar sound" for a track
    /// named "Bass Guitar" with a guitar sound); "" when they agree or the name names no instrument.
    /// </summary>
    public static string SoundRemark(Track track)
    {
        if (track.IsPercussion)
        {
            return "";
        }

        var nameFamily = FamilyNamedBy(track.Name ?? "");
        var family = Of(track);
        if (nameFamily == null || nameFamily == family || !SoundWords.TryGetValue(family, out string? soundWord))
        {
            return "";
        }

        return $"{soundWord} sound";
    }

    /// <summary>All family names joined with commas, for error messages.</summary>
    public static string NameList() => string.Join(", ", Enum.GetNames<InstrumentFamily>());

    /// <summary>True when the name says that the track is sung or played on a wind instrument.</summary>
    internal static bool NamesSingerOrWind(string name) =>
        NameHas(name, VocalNameParts, VocalNameWords) || NameHas(name, [], ChoirWords) || NameHas(name, WindNameParts, []);

    /// <summary>True when the name is that of a drum or percussion track.</summary>
    internal static bool NamesDrums(string name) => NameHas(name, [], DrumWords) && !name.Contains(SteelDrum, StringComparison.OrdinalIgnoreCase);

    /// <summary>The family a track name names ("Bass Guitar" is Bass), or null when it names no instrument clearly.</summary>
    internal static InstrumentFamily? FamilyNamedBy(string name)
    {
        // "bass" is a whole word only: "Bassoon" and "Contrabassoon" are winds.
        if (NameHas(name, [], ["bass", "basses"]))
        {
            return InstrumentFamily.Bass;
        }

        if (NameHas(name, ["guitar", "gitar", "chitarra"], ["gtr", "gtrs", "guit"]))
        {
            return InstrumentFamily.Guitars;
        }

        if (NameHas(name, ["piano", "keyboard"], ["keys", "kb"]))
        {
            return InstrumentFamily.Keys;
        }

        return NameHas(name, ["synth"], []) ? InstrumentFamily.Synth : null;
    }

    /// <summary>The spellings a rule accepts for each family (any case): the family name and its other number.</summary>
    private static readonly Dictionary<InstrumentFamily, string[]> Spellings = new()
    {
        [InstrumentFamily.Guitars] = ["Guitars", "Guitar"],
        [InstrumentFamily.Bass] = ["Bass", "Basses"],
        [InstrumentFamily.Drums] = ["Drums", "Drum"],
        [InstrumentFamily.Keys] = ["Keys", "Key"],
        [InstrumentFamily.Vocals] = ["Vocals", "Vocal"],
        [InstrumentFamily.Strings] = ["Strings", "String"],
        [InstrumentFamily.Winds] = ["Winds", "Wind"],
        [InstrumentFamily.Synth] = ["Synth", "Synths"],
        [InstrumentFamily.Other] = ["Other", "Others"],
    };

    /// <summary>True when the name contains one of the parts, or one of its words (letters only) is one of the words.</summary>
    private static bool NameHas(string name, string[] parts, string[] words)
    {
        foreach (string part in parts)
        {
            if (name.Contains(part, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        string[] nameWords = Regex.Split(name, @"[^\p{L}]+");
        return nameWords.Any(nameWord => words.Contains(nameWord, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    /// True for a mostly single-note line with lyrics under at least half of its notes. Lyrics alone are not enough:
    /// many files put the song's words on the rhythm guitar, which plays chords.
    /// </summary>
    private static bool SingsLyrics(Track track)
    {
        int beatsWithNotes = 0;
        int beatsWithLyrics = 0;
        int beatsWithChords = 0;
        foreach (var beat in ScoreFacts.AllBeats(track))
        {
            if (beat.Notes.Count == 0)
            {
                continue;
            }

            beatsWithNotes++;
            if (beat.Notes.Count > 1)
            {
                beatsWithChords++;
            }

            if (HasLyric(beat))
            {
                beatsWithLyrics++;
            }
        }

        bool mostlyLyrics = beatsWithLyrics > 0 && beatsWithLyrics >= beatsWithNotes * MinimumLyricShare;
        bool mostlySingleNotes = beatsWithChords <= beatsWithNotes * MaximumChordShare;
        return mostlyLyrics && mostlySingleNotes;
    }

    private static bool HasLyric(Beat beat) => beat.Lyrics != null && beat.Lyrics.Any(line => !string.IsNullOrWhiteSpace(line));
}
