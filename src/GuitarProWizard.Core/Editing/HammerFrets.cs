using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>The one rule about the two frets of a hammer-on or pull-off, for the command that sets it and for Check song.</summary>
public static class HammerFrets
{
    /// <summary>True when the note it goes to is on the same fret, so there is nothing to hammer on or pull off to.</summary>
    public static bool GoesToSameFret(Note from, Note? to) => to?.Fret == from.Fret;
}
