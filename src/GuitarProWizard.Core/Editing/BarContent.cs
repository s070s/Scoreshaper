using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>What a bar of a staff holds besides its beats; Duplicate track and Duplicate section copy it here, so neither forgets a part of it.</summary>
internal static class BarContent
{
    /// <summary>Clef, octave sign, key, bar lines, repeat-the-bar sign and sustain pedal marks.</summary>
    public static void Copy(Bar from, Bar to)
    {
        to.Clef = from.Clef;
        to.ClefOttava = from.ClefOttava;
        to.KeySignature = from.KeySignature;
        to.KeySignatureType = from.KeySignatureType;
        to.BarLineLeft = from.BarLineLeft;
        to.BarLineRight = from.BarLineRight;
        to.SimileMark = from.SimileMark;
        to.SustainPedals.Clear();
        foreach (var pedal in from.SustainPedals)
        {
            to.SustainPedals.Add(new SustainPedalMarker { Bar = to, PedalType = pedal.PedalType, RatioPosition = pedal.RatioPosition });
        }
    }
}
