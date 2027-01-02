using System.Text.RegularExpressions;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Pitch;

/// <summary>
/// A key as musicians write it, with the major key first: "C/Am". A major key and its relative minor use the same seven
/// notes, so they are one key here. Class = pitch class (0 = C … 11 = B) of the major key's first note.
/// Signature = sharps (1 to 7) or flats (-1 to -7) of the key signature, which decides the spelling (F#/D#m or Gb/Ebm).
/// </summary>
public readonly record struct MusicalKey(int Class, int Signature)
{
    public string Text => KeyNames.MajorName(Signature) + "/" + KeyNames.MinorName(Signature);

    /// <summary>The key in a sentence or hint: "C major / A minor" (the short <see cref="Text"/> is for narrow columns).</summary>
    public string SentenceText => $"{KeyNames.MajorName(Signature)} major / {KeyNames.MinorName(Signature)[..^1]} minor";

    /// <summary>The key for a file name: "C-Am" ("/" cannot be used in file names).</summary>
    public string FileNameText => KeyNames.MajorName(Signature) + "-" + KeyNames.MinorName(Signature);
}

public static partial class KeyNames
{
    public const int KeyCount = 12;
    private const int MostAccidentals = 7;
    private const int SixAccidentals = 6;
    /// <summary>One sharp more moves the major key up a fifth (7 semitones).</summary>
    private const int SemitonesPerSharp = 7;

    // Index = signature + 7, from 7 flats to 7 sharps.
    private static readonly string[] MajorNames =
        ["Cb", "Gb", "Db", "Ab", "Eb", "Bb", "F", "C", "G", "D", "A", "E", "B", "F#", "C#"];

    private static readonly string[] MinorNames =
        ["Abm", "Ebm", "Bbm", "Fm", "Cm", "Gm", "Dm", "Am", "Em", "Bm", "F#m", "C#m", "G#m", "D#m", "A#m"];

    /// <summary>The usual signature for each key class: never more than 6 accidentals, F# (6 sharps) for class 6.</summary>
    private static readonly int[] UsualSignatures = [0, -5, 2, -3, 4, -1, 6, 1, -4, 3, -2, 5];

    /// <summary>The seven notes of a major scale, in semitones above its first note.</summary>
    private static readonly int[] MajorScaleSteps = [0, 2, 4, 5, 7, 9, 11];

    [GeneratedRegex(@"^([A-G][#b]?)(m?)$")]
    private static partial Regex KeyPartPattern();

    public static string MajorName(int signature) => MajorNames[signature + MostAccidentals];

    public static string MinorName(int signature) => MinorNames[signature + MostAccidentals];

    /// <summary>The key class a key signature belongs to (0 sharps = C/Am, 1 sharp = G/Em, 1 flat = F/Dm …).</summary>
    public static int ClassOfSignature(int signature) => Modulo(signature * SemitonesPerSharp, KeyCount);

    public static MusicalKey UsualKey(int keyClass) => new(Modulo(keyClass, KeyCount), UsualSignatures[Modulo(keyClass, KeyCount)]);

    /// <summary>True when the pitch class (0-11) is one of the seven notes of the key.</summary>
    public static bool Contains(int keyClass, int pitchClass)
    {
        int step = Modulo(pitchClass - keyClass, KeyCount);
        return MajorScaleSteps.Contains(step);
    }

    /// <summary>
    /// The key a whole song moves to when every note moves by the given semitones. With two spellings (F# or Gb), the
    /// side of the old key signature is kept (sharps stay sharps).
    /// </summary>
    public static MusicalKey Shift(MusicalKey key, int semitones)
    {
        int newClass = Modulo(key.Class + semitones, KeyCount);
        int usual = UsualSignatures[newClass];
        // Only F#/Gb has two spellings with the same number of accidentals (6); the others keep their usual one.
        bool hasTwoEqualSpellings = Math.Abs(usual) == SixAccidentals;
        bool oldKeyUsesFlats = key.Signature < 0;
        int signature = hasTwoEqualSpellings && oldKeyUsesFlats ? -SixAccidentals : usual;
        return new MusicalKey(newClass, signature);
    }

    /// <summary>
    /// Reads "C/Am", "C", "Am", "Gb/Ebm" or "F#m"; "C-Am" (the form file names use) is read as "C/Am". Both halves of "X/Ym"
    /// must name the same key. A picked key ("C Major", "A Minor") reads too: A Minor is the same key as C Major.
    /// </summary>
    public static bool TryParse(string? text, out MusicalKey key)
    {
        key = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        text = LookAlikeLetters.ToLatin(text);
        if (KeyPick.IsPickedForm(text, out _, out _))
        {
            var pick = KeyPick.Parse(text);
            key = pick?.Key ?? default;
            return pick is not null;
        }

        string[] halves = text.Replace(" ", "").Replace('-', '/').Split('/');
        if (halves.Length > 2)
        {
            return false;
        }

        int? signature = null;
        foreach (string half in halves)
        {
            int? halfSignature = SignatureOf(half);
            if (halfSignature == null || (signature != null && signature != halfSignature))
            {
                return false;
            }

            signature = halfSignature;
        }

        key = new MusicalKey(ClassOfSignature(signature!.Value), signature.Value);
        return true;
    }

    /// <summary>Reads a list such as "C/Am, G/Em"; an empty text gives an empty list.</summary>
    public static bool TryParseList(string? text, out List<MusicalKey> keys, out string error)
    {
        keys = [];
        error = "";
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        foreach (string part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!TryParse(part, out MusicalKey key))
            {
                error = $"\"{part}\" is not a key. Write keys like C/Am, G/Em or Bb/Gm.";
                return false;
            }

            keys.Add(key);
        }

        return true;
    }

    private static int? SignatureOf(string name)
    {
        var match = KeyPartPattern().Match(CapitalizeLetter(name));
        if (!match.Success)
        {
            return null;
        }

        string[] names = match.Groups[2].Value.Length > 0 ? MinorNames : MajorNames;
        int index = Array.IndexOf(names, match.Value);
        return index < 0 ? null : index - MostAccidentals;
    }

    private static string CapitalizeLetter(string name) =>
        name.Length == 0 ? name : char.ToUpperInvariant(name[0]) + name[1..];

    /// <summary>The pitch class (0-11) of a note name such as "C#" or "Bb"; -1 for a text that is no note name.</summary>
    public static int PitchClassOf(string noteName)
    {
        int sharp = Array.IndexOf(SharpNames, noteName);
        return sharp >= 0 ? sharp : Array.IndexOf(FlatNames, noteName);
    }

    /// <summary>Note name of a pitch class with sharps or flats, e.g. 10 → "A#" or "Bb".</summary>
    public static string PitchClassName(int pitchClass, bool useFlats) =>
        (useFlats ? FlatNames : SharpNames)[Modulo(pitchClass, MusicLimits.SemitonesPerOctave)];

    /// <summary>Note name of a pitch class for a list that has one entry for it: both spellings of a black key ("A#/Bb"), the plain name of a white key ("A").</summary>
    public static string PitchClassNameBothWays(int pitchClass)
    {
        string sharpName = PitchClassName(pitchClass, useFlats: false);
        string flatName = PitchClassName(pitchClass, useFlats: true);
        return sharpName == flatName ? sharpName : $"{sharpName}/{flatName}";
    }

    private static readonly string[] SharpNames = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];
    private static readonly string[] FlatNames = ["C", "Db", "D", "Eb", "E", "F", "Gb", "G", "Ab", "A", "Bb", "B"];

    /// <summary>Remainder that is never negative: Modulo(-1, 12) = 11.</summary>
    public static int Modulo(int value, int divisor) => ((value % divisor) + divisor) % divisor;
}
