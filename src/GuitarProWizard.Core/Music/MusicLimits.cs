namespace GuitarProWizard.Core.Music;

/// <summary>Limits of written music and MIDI, kept in one place so every part of the app agrees.</summary>
public static class MusicLimits
{
    /// <summary>Lowest and highest MIDI number (pitch, instrument, drum sound).</summary>
    public const int LowestMidiNumber = 0;
    public const int HighestMidiNumber = 127;

    public const int SemitonesPerOctave = 12;

    /// <summary>Highest fret a note is placed on.</summary>
    public const int HighestFret = 24;

    /// <summary>Guitar Pro bars hold at most 4 voices.</summary>
    public const int MostVoicesPerBar = 4;
}
