using AlphaTab.Model;

namespace GuitarProWizard.Core.Pitch;

using GuitarProWizard.Core.Music;

/// <summary>Major or minor: the second half of a key as it is picked ("A" + Minor).</summary>
public enum KeyQuality
{
    Major,
    Minor,
}

/// <summary>
/// A key as it is picked in every key place: a root note and Major or Minor, shown as "C Major" or "A Minor". It is stored
/// as that text; older settings stored "C/Am", which reads as "C Major". A root without a key signature of its own (D# Major)
/// takes the usual spelling of the same key (Eb Major).
/// </summary>
public readonly record struct KeyPick(string Root, KeyQuality Quality)
{
    private const int MinorAboveRelativeMajor = 9;

    /// <summary>The root of seven flats: the one root a key signature writes and no picker offers.</summary>
    private const string CFlat = "Cb";

    private const int CFlatPitchClass = 11;

    /// <summary>The roots a picker offers, C to B with both spellings of the black keys.</summary>
    public static readonly IReadOnlyList<string> Roots = ["C", "C#", "Db", "D", "D#", "Eb", "E", "F", "F#", "Gb", "G", "G#", "Ab", "A", "A#", "Bb", "B"];

    public static readonly IReadOnlyList<KeyQuality> Qualities = [KeyQuality.Major, KeyQuality.Minor];

    public static KeyPick CMajor => new("C", KeyQuality.Major);

    public bool IsMinor => Quality == KeyQuality.Minor;

    /// <summary>"C Major", "A Minor".</summary>
    public string Text => $"{Root} {Quality}";

    public override string ToString() => Text;

    /// <summary>The key with its signature; A Minor and C Major are the same key (the same seven notes).</summary>
    public MusicalKey Key
    {
        get
        {
            if (KeyNames.TryParse(Root + (IsMinor ? "m" : ""), out var exact))
            {
                return exact;
            }

            // No signature spells this root (D# Major): the usual key of the same notes.
            int rootClass = Root == CFlat ? CFlatPitchClass : KeyNames.PitchClassOf(Root);
            int majorClass = IsMinor ? rootClass - MinorAboveRelativeMajor : rootClass;
            return KeyNames.UsualKey(majorClass);
        }
    }

    /// <summary>Sharps (1 to 7) or flats (-1 to -7) of the key signature.</summary>
    public int Signature => Key.Signature;

    /// <summary>
    /// Reads "C Major", "A Minor", the older "C/Am" (as C Major) and a single key name ("Am", "F#"); null when the text names no key.
    /// </summary>
    public static KeyPick? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        text = LookAlikeLetters.ToLatin(text);
        if (IsPickedForm(text, out string root, out var quality))
        {
            string written = root.Length == 0 ? root : char.ToUpperInvariant(root[0]) + root[1..];
            return Roots.Contains(written) || written == CFlat ? new KeyPick(written, quality) : null;
        }

        if (!KeyNames.TryParse(text, out var key))
        {
            return null;
        }

        // "C/Am" and "C" name the major key first; "Am" alone is the minor key.
        bool isMinorOnly = !text.Contains('/') && !text.Contains('-') && text.Trim().EndsWith('m');
        return isMinorOnly ? new KeyPick(KeyNames.MinorName(key.Signature)[..^1], KeyQuality.Minor) : new KeyPick(KeyNames.MajorName(key.Signature), KeyQuality.Major);
    }

    /// <summary>True for the picked form "Root Quality" (two words, the second Major or Minor), whether or not the root is known.</summary>
    internal static bool IsPickedForm(string text, out string root, out KeyQuality quality)
    {
        string[] words = text.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        root = words.Length == 2 ? words[0] : "";
        quality = KeyQuality.Major;
        return words.Length == 2 && Enum.TryParse(words[1], ignoreCase: true, out quality) && !int.TryParse(words[1], out _);
    }

    /// <summary>The pick for a key signature and its type (as a bar stores them).</summary>
    public static KeyPick Of(int signature, bool isMinor) =>
        isMinor ? new KeyPick(KeyNames.MinorName(signature)[..^1], KeyQuality.Minor) : new KeyPick(KeyNames.MajorName(signature), KeyQuality.Major);
}

/// <summary>The key a song is written in: the key signature and type of its first bar.</summary>
public static class SongKey
{
    public static KeyPick Of(Score score) => OfBar(score, 0);

    /// <summary>The key signature and type of the bar (counted from 0); C major for a bar the song does not have.</summary>
    public static KeyPick OfBar(Score score, int bar)
    {
        if (bar < 0 || bar >= score.MasterBars.Count)
        {
            return KeyPick.CMajor;
        }

        var masterBar = score.MasterBars[bar];
        return KeyPick.Of((int)masterBar.KeySignature, masterBar.KeySignatureType == KeySignatureType.Minor);
    }
}
