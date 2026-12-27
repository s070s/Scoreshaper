using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>How the fretboard and the keyboard mark a pitch: a note of the scale, the scale's root, a tone of the chord, the chord's root.</summary>
public enum PaneMark
{
    None,
    Scale,
    ScaleRoot,
    Chord,
    ChordRoot,
}

/// <summary>
/// The scale and the chord the fretboard and the keyboard show (Smart Scale and the chord view). A chord mark wins over a scale mark, and a root
/// over another tone. The same pitch classes mark every octave.
/// </summary>
public sealed class PaneHighlight
{
    /// <summary>The "scale" choice that shows no scale (and the "chord" choice that shows no chord).</summary>
    public const string Off = ScaleCatalog.OffWord;

    /// <summary>The scale choice for the song's key: the major scale of the key the notes suggest.</summary>
    public const string SongKey = ScaleCatalog.SongKeyWord;

    /// <summary>The scale choice for the selected notes: the notes themselves, as a scale on the lowest of them (none while no note is selected).</summary>
    public const string SelectedNotes = ScaleCatalog.SelectedNotesWord;

    /// <summary>Nothing marked.</summary>
    public static readonly PaneHighlight None = new(null, null);

    /// <summary>The scale names a drop-down lists: Off, the song's key, the selected notes, then every scale (the saved ones of My scales last).</summary>
    public static IReadOnlyList<string> ScaleChoices { get; } = ScaleCatalog.Listed([Off, SongKey, SelectedNotes], []);

    /// <summary>The chord names a drop-down lists: Off, then the chord kinds.</summary>
    public static IReadOnlyList<string> ChordChoices { get; } = [Off, .. ChordQualities.All.Select(quality => quality.Name)];

    /// <summary>The twelve root notes, C first; a black key under both spellings.</summary>
    public static IReadOnlyList<string> RootChoices { get; } = [.. Enumerable.Range(0, KeyNames.KeyCount).Select(KeyNames.PitchClassNameBothWays)];

    private readonly ScaleChoice? scale;
    private readonly ChordSpec? chord;
    private readonly HashSet<int> chordClasses;

    private PaneHighlight(ScaleChoice? scale, ChordSpec? chord)
    {
        this.scale = scale;
        this.chord = chord;
        chordClasses = chord is null ? [] : [.. ChordTones.PitchClasses(chord)];
    }

    /// <summary>
    /// The highlight for the choices of the drop-downs. <paramref name="songScale"/> is what "Song key" shows (<see cref="DiatonicStep.SongScaleOf"/>, worked out
    /// once, since it reads the whole song). <paramref name="selectedScale"/> is what "Selected notes" shows (<see cref="ScaleFinder.ScaleOfNotes"/>; null shows nothing).
    /// A scale or chord name that is not listed shows nothing.
    /// </summary>
    public static PaneHighlight Build(string scaleName, int scaleRoot, ScaleChoice songScale, string chordName, int chordRoot, ScaleChoice? selectedScale = null)
    {
        ScaleChoice? chosenScale = ScaleOf(scaleName, scaleRoot, songScale, selectedScale);
        var quality = ChordQualities.Find(chordName);
        return new PaneHighlight(chosenScale, quality is null ? null : new ChordSpec(chordRoot, quality));
    }

    /// <summary>The scale a scale choice stands for: the song's key, the selected notes' scale, or the named scale on the root; null for Off and for a name that is not listed.</summary>
    public static ScaleChoice? ScaleOf(string scaleName, int scaleRoot, ScaleChoice songScale, ScaleChoice? selectedScale) => scaleName switch
    {
        SongKey => songScale,
        SelectedNotes => selectedScale,
        _ => ScaleCatalog.Find(scaleName) is { } found ? new ScaleChoice(found, scaleRoot) : null,
    };

    /// <summary>The choice to keep when the Scale list is read again: a scale that is gone from it (renamed or deleted in My scales) gives way to Song key.</summary>
    public static string StillListed(string scaleName)
    {
        string listed = ScaleCatalog.Find(scaleName)?.Name ?? scaleName; // a rename of capitals only keeps the scale, in its spelling of now
        return ScaleChoices.Contains(listed) ? listed : SongKey;
    }

    /// <summary>The root (0-11, C = 0) of a root name of <see cref="RootChoices"/>, or of one of its two names alone; C for any other text.</summary>
    public static int RootOf(string name) => Math.Max(0, RootChoices.ToList().FindIndex(choice => choice == name || choice.Split('/').Contains(name)));

    public PaneMark MarkOf(int pitch)
    {
        int pitchClass = KeyNames.Modulo(pitch, MusicLimits.SemitonesPerOctave);
        if (chord is not null && chordClasses.Contains(pitchClass))
        {
            return pitchClass == chord.Root ? PaneMark.ChordRoot : PaneMark.Chord;
        }

        if (scale is { } choice && choice.Scale.Contains(choice.Root, pitch))
        {
            return pitchClass == choice.Root ? PaneMark.ScaleRoot : PaneMark.Scale;
        }

        return PaneMark.None;
    }
}
