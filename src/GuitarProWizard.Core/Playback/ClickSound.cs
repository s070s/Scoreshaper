namespace GuitarProWizard.Core.Playback;

/// <summary>The sound of the metronome and the count-in: both play on the drum channel (General MIDI percussion keys).</summary>
public enum ClickSound
{
    /// <summary>The usual click: a high and a low wood block key.</summary>
    Click,

    /// <summary>Claves, a sharp wooden knock: the claves key on every beat, the first beat louder.</summary>
    WoodBlock,
}

/// <summary>What the beat dot in the play row shows: dark between beats, lit on a beat, brighter on the first beat of a bar.</summary>
public enum ClickBeat
{
    None,
    Beat,
    FirstBeat,
}

public static class ClickSounds
{
    public const int ClavesKey = 75;

    /// <summary>The count-in lengths the More menu offers, in bars.</summary>
    public const int OneBar = 1;
    public const int TwoBars = 2;

    /// <summary>The name in the More menu's Metronome sound list.</summary>
    public static string Label(ClickSound sound) => sound == ClickSound.WoodBlock ? "Claves" : "Click";

    /// <summary>The name of a choice of the Count-in length list: "1 bar", "2 bars".</summary>
    public static string CountInLabel(int bars) => bars == OneBar ? "1 bar" : $"{bars} bars";

    /// <summary>The key of the first beat of a bar.</summary>
    public static int FirstBeatKeyOf(ClickSound sound) => sound == ClickSound.WoodBlock ? ClavesKey : ClickTrack.FirstBeatKey;

    /// <summary>The key of the other beats.</summary>
    public static int BeatKeyOf(ClickSound sound) => sound == ClickSound.WoodBlock ? ClavesKey : ClickTrack.BeatKey;

    /// <summary>A saved count-in length that is not one of the choices counts as one bar.</summary>
    public static int CountInBarsOf(int saved) => saved == TwoBars ? TwoBars : OneBar;
}
