using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// What a .gp3, .gp4 or .gp5 file says and alphaTab throws away or changes. Every value is tied to the track, beat or note of alphaTab's song,
/// so it stays with it when a later repair takes notes out or joins grace notes.
/// </summary>
/// <param name="Version">100 times the first number of the version plus the second: 300, 406, 500, 510.</param>
/// <param name="Beats">Every beat of the file in the order of the file: bar by bar, track by track, voice by voice.</param>
internal sealed record OldFileSong(
    int Version, int KeyNumber, int StartTempo, bool IsStartTempoHidden, IReadOnlyList<OldFileTrack> Tracks, IReadOnlyList<OldFileBeat> Beats)
{
    /// <summary>The first bar (from 0) that names a key of its own; the number of bars when none does.</summary>
    public int FirstKeyBar { get; init; }

    /// <summary>Versions 3 and 4: for each bar the highest number of its ending, 0 for none. Version 5 gives only zeros.</summary>
    public IReadOnlyList<int> HighestEndings { get; init; } = [];

    /// <summary>Version 5: for each bar the four beam groups, in eighths, of its new time signature; empty for a bar without one.</summary>
    public IReadOnlyList<byte[]> BeamGroups { get; init; } = [];
}

internal sealed record OldFileTrack(Track Track, bool IsMute, bool IsSolo);

/// <summary>A change of the mix table. A value is null when the change leaves it as it is; the lengths count quarter notes.</summary>
/// <param name="AllTracks">The bits that say which of the changes are for all tracks.</param>
internal sealed record OldFileMix(
    int? Tempo, int TempoLength, bool IsTempoHidden, int? Volume, int VolumeLength, int? Pan, int PanLength, int AllTracks);

internal sealed record OldFileBeat(Beat Beat, IReadOnlyList<OldFileNote> Notes)
{
    public OldFileMix? Mix { get; init; }

    /// <summary>Version 3 only: bit 1 and bit 2 of the beat effects, the two kinds of vibrato.</summary>
    public int VibratoBits { get; init; }

    /// <summary>Version 3 only: how deep the whammy bar goes, 100 for a whole tone.</summary>
    public int? DiveDepth { get; init; }

    /// <summary>The last byte of a chord box, which switches the box on or off; null for a chord that has none.</summary>
    public byte? ChordBoxSwitch { get; init; }

    /// <summary>Versions 4 and 5: the highest vibrato value (0 to 3) of the points of the whammy bar curve.</summary>
    public int DiveVibrato { get; init; }

    /// <summary>Version 5: the letters of the word of a tempo change, as the file holds them; empty for none.</summary>
    public byte[] TempoWords { get; init; } = [];
}

/// <param name="StringLine">The string as alphaTab counts it, 1 for the lowest; drum notes lose it in alphaTab's song.</param>
internal sealed record OldFileNote(Note Note, int StringLine)
{
    /// <summary>1 a normal note, 2 held from the note before, 3 muted; 0 when the file gives the note effects only.</summary>
    public int Kind { get; init; }

    /// <summary>The loudness the file gives this note (1 to 8), null when it gives none.</summary>
    public int? Loudness { get; init; }

    /// <summary>Bit 0x40, a normal accent. alphaTab drops it beside the bit 0x02.</summary>
    public bool HasAccentBit { get; init; }

    /// <summary>Versions 3 and 4: the sounding length of the note's own, as note value (-2 whole, 0 quarter, 1 eighth) and tuplet; else null.</summary>
    public (int Value, int Tuplet)? OwnLength { get; init; }

    /// <summary>Version 5: the sounding length of the note's own as a share of the written one; else null.</summary>
    public double? OwnShare { get; init; }

    public OldFileGrace? Grace { get; init; }

    public OldFileHarmonic? Harmonic { get; init; }

    /// <summary>The bend as it stands in the file: places from 0 to 60 and heights of 100 for a whole tone.</summary>
    public IReadOnlyList<(int Offset, int Value)> BendPoints { get; init; } = [];

    /// <summary>The highest vibrato value (0 to 3) of the points of the bend.</summary>
    public int BendVibrato { get; init; }
}

/// <summary>The grace note before a note, and how it goes over into it: 0 none, 1 slide, 2 bend, 3 hammer-on.</summary>
internal sealed record OldFileGrace(Note Note, int Transition);

/// <summary>Version 5 only: the sounding note of an artificial harmonic.</summary>
internal sealed record OldFileHarmonic(byte Note, byte Accidental, byte Octave);
