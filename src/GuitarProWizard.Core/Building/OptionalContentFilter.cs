using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Building;

/// <summary>Drops optional content the user switched off in "Notation" (spec section 8).</summary>
public static class OptionalContentFilter
{
    public static void Apply(Score score, KeepSettings keep)
    {
        if (!keep.SectionMarkers)
        {
            foreach (var masterBar in score.MasterBars)
            {
                masterBar.Section = null;
            }
        }

        bool keepsEverything = keep.Lyrics && keep.ChordNames && keep.Dynamics && keep.PlayingTechniques;
        if (keepsEverything)
        {
            return;
        }

        foreach (var track in score.Tracks)
        {
            foreach (var staff in track.Staves)
            {
                FilterStaff(staff, keep);
            }
        }
    }

    private static void FilterStaff(Staff staff, KeepSettings keep)
    {
        if (!keep.ChordNames)
        {
            staff.Chords?.Clear();
        }

        foreach (var bar in staff.Bars)
        {
            foreach (var voice in bar.Voices)
            {
                foreach (var beat in voice.Beats)
                {
                    FilterBeat(beat, keep);
                }
            }
        }
    }

    private static void FilterBeat(Beat beat, KeepSettings keep)
    {
        if (!keep.Lyrics)
        {
            beat.Lyrics = null;
        }

        if (!keep.ChordNames)
        {
            beat.ChordId = null;
        }

        if (!keep.Dynamics)
        {
            beat.Dynamics = DynamicValue.F;
            beat.Crescendo = CrescendoType.None;
        }

        if (!keep.PlayingTechniques)
        {
            ClearBeatTechniques(beat);
        }

        foreach (var note in beat.Notes)
        {
            if (!keep.Dynamics)
            {
                note.Dynamics = DynamicValue.F;
                TakeOffFileLoudness(note);
            }

            if (!keep.PlayingTechniques)
            {
                ClearNoteTechniques(note);
            }
        }
    }

    // The loudness an old file gave the note is part of its dynamics; exact values from anywhere else stay.
    private static void TakeOffFileLoudness(Note note)
    {
        if (OldLoudnessFixer.GaveLoudness(note))
        {
            NotePerformances.Set(note, null);
        }
    }

    private static void ClearBeatTechniques(Beat beat)
    {
        beat.IsPalmMute = false;
        beat.IsLetRing = false;
        beat.Vibrato = VibratoType.None;
        beat.WhammyBarPoints?.Clear();
        beat.WhammyBarType = WhammyType.None;
        // Links set when the song was loaded; left in place they point at the removed whammy and alphaTab fails.
        beat.IsContinuedWhammy = false;
        beat.MaxWhammyPoint = null;
        beat.MinWhammyPoint = null;
        beat.TremoloSpeed = null;
        beat.Tap = false;
        beat.Slap = false;
        beat.Pop = false;
        beat.PickStroke = PickStroke.None;
        beat.BrushType = BrushType.None;
        beat.Fade = FadeType.None;
        beat.WahPedal = WahPedal.None;
        beat.Rasgueado = Rasgueado.None;
        beat.Golpe = GolpeType.None;
        beat.IsLegatoOrigin = false;
        beat.IsEffectSlurOrigin = false;
        beat.EffectSlurOrigin = null;
        beat.EffectSlurDestination = null;
    }

    private static void ClearNoteTechniques(Note note)
    {
        note.BendPoints?.Clear();
        note.BendType = BendType.None;
        // A note tied to a bent note keeps a link to that bend; without the bend, alphaTab fails when it finishes the part.
        note.BendOrigin = null;
        note.IsContinuedBend = false;
        note.MaxBendPoint = null;
        note.SlideInType = SlideInType.None;
        note.SlideOutType = SlideOutType.None;
        note.IsHammerPullOrigin = false;
        note.IsPalmMute = false;
        note.HarmonicType = HarmonicType.None;
        note.IsGhost = false;
        note.Accentuated = AccentuationType.None;
        note.IsStaccato = false;
        note.Vibrato = VibratoType.None;
        note.IsLetRing = false;
        note.TrillValue = -1;
        note.IsLeftHandTapped = false;
        note.Ornament = NoteOrnament.None;
        note.IsSlurDestination = false;
        note.SlurOrigin = null;
        note.SlurDestination = null;
        note.HasEffectSlur = false;
        note.IsEffectSlurOrigin = false;
        note.EffectSlurOrigin = null;
        note.EffectSlurDestination = null;
    }
}
