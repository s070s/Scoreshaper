namespace GuitarProWizard.Core.Pitch;

/// <summary>A note that cannot be placed after transposing or retuning; the song fails with this reason.</summary>
public sealed class PitchException(string message, int barNumber = 0, int pitch = 0) : Exception(message)
{
    /// <summary>The bar and sounding pitch of the note that cannot be placed; 0 when the message is about something else.</summary>
    public int BarNumber { get; } = barNumber;

    public int Pitch { get; } = pitch;
}

/// <summary>A new tuning for one staff (lowest string first, without capo) and its plain name.</summary>
public sealed record NewTuning(int[] LowToHigh, string Name)
{
    /// <summary>The strings of a track nobody plays on strings: they move by the song's semitones, and no change is reported.</summary>
    public bool GoesWithSong { get; init; }
}

/// <summary>
/// What a pitch change does to a song: every pitched note moves by Semitones, and the staves listed in NewTunings get
/// that tuning (their notes keep sounding the same, only frets and strings change). The UnsavedTracks stay as they are.
/// </summary>
public sealed class PitchPlan
{
    public int Semitones { get; init; }

    /// <summary>Track and staff index → new tuning; staves not listed keep theirs. A track with two tab staves can hold two different tunings.</summary>
    public IReadOnlyDictionary<(int Track, int Staff), NewTuning> NewTunings { get; init; } = new Dictionary<(int Track, int Staff), NewTuning>();

    /// <summary>Indexes of the tracks that no saved file holds: they keep their notes and tuning, so a note of theirs cannot stop the song.</summary>
    public IReadOnlySet<int> UnsavedTracks { get; init; } = new HashSet<int>();

    /// <summary>When moving to a chosen key: the song's key and the key it moves to (which also gives the spelling).</summary>
    public MusicalKey? FromKey { get; init; }
    public MusicalKey? ToKey { get; init; }

    /// <summary>True for "Move to key": the sheet must show the chosen key. A move by semitones also fills <see cref="ToKey"/>, but only moves what is there.</summary>
    public bool IsKeyAsked { get; init; }

    public bool ChangesAnything => Semitones != 0 || NewTunings.Count > 0;

    /// <summary>True when written notes change name (a move by whole octaves keeps every note name).</summary>
    public bool ChangesNoteNames => KeyNames.Modulo(Semitones, KeyNames.KeyCount) != 0;
}
