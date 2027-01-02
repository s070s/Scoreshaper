namespace GuitarProWizard.Core.Analyzer;

/// <summary>What the note table knows about a note. Every value is a whole number; <see cref="NoteTable.None"/> stands where a note has none.</summary>
public enum NoteProperty
{
    /// <summary>Ticks from the start of the song, in the order the bars of the table come in (a quarter note is 960).</summary>
    Start,

    /// <summary>The ticks it sounds, with everything tied to it.</summary>
    Length,

    /// <summary>The sounding MIDI pitch; none for a drum hit and a muted note (x).</summary>
    Pitch,

    /// <summary>The pitch without its octave: 0 = C to 11 = B.</summary>
    NoteName,

    /// <summary>The octave as the app names it: middle C (60) is C4.</summary>
    Octave,

    /// <summary>Semitones from the highest note of the start before it in the track; only the highest note of a chord has one.</summary>
    Interval,

    /// <summary>The step in the scale of the song map, from 1; 0 = not in the scale.</summary>
    ScaleStep,

    /// <summary>The root of the chord of the song map: 0 = C to 11 = B.</summary>
    ChordRoot,

    /// <summary>The kind of that chord: its place in <see cref="NoteTable.ChordKinds"/>.</summary>
    ChordKind,

    /// <summary>Ticks from the start of the measure. The notes of a pickup bar stand at the end of their measure.</summary>
    PlaceInBar,

    /// <summary>The beat of the time signature it starts in, from 1.</summary>
    Beat,

    /// <summary>1 for a note of a triplet (three in the time of two, or a doubled one), else 0.</summary>
    IsTriplet,

    /// <summary>The MIDI velocity, 1 to 127.</summary>
    Loudness,

    /// <summary>The string, counted as players do: 1 is the highest.</summary>
    String,

    Fret,

    /// <summary>The playing techniques as <see cref="Editing.NoteTechnique"/> flags; 0 = plain.</summary>
    Technique,

    Track,

    /// <summary>The bar as written, from 0.</summary>
    Bar,

    /// <summary>The place in <see cref="NoteTableSong.SectionNames"/>; none before the first section.</summary>
    Section,

    /// <summary>Beats per minute where it starts, rounded.</summary>
    Tempo,

    /// <summary>The time signature: see <see cref="NoteTable.MeterOf"/>.</summary>
    Meter,

    /// <summary>The General MIDI sound number of a drum hit; none for a pitched note.</summary>
    DrumPiece,
}
