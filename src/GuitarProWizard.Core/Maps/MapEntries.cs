using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Maps;

/// <summary>A tempo from this place on, in beats per minute (quarter notes). A slope goes evenly to the next tempo; any other one jumps.</summary>
public sealed record MapTempo(MapPlace Place, double BeatsPerMinute, bool IsSlope);

/// <summary>A time signature from this bar on: 7/8 has 7 beats of the unit 8.</summary>
public sealed record MapMeter(int Bar, int Beats, int Unit);

/// <summary>A section that starts at this bar, with the name the bar shows.</summary>
public sealed record MapSection(int Bar, string Name);

/// <summary>A scale from this place on.</summary>
public sealed record MapScale(MapPlace Place, ScaleChoice Choice);

/// <summary>A chord from this place on. The name is the one printed above the notes.</summary>
public sealed record MapChord(MapPlace Place, ChordSpec Chord, string Name);
