using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The words for how a note is played and what is written at its beat, in the words of the Technique menu; only what is there. The spoken cursor says them at
/// the end of its sentence. Stems, beams, forced accidentals and the circled string number are not said.
/// </summary>
internal static class PlayingMarks
{
    /// <summary>The marks of the note (null when the cursor has none), then those of the beat, the fingers, the barre line, the text and the chord name.</summary>
    public static List<string> WordsOf(Beat beat, Note? note)
    {
        var words = new List<string>();
        if (note is not null)
        {
            AddNoteMarks(words, note);
        }

        AddBeatMarks(words, beat);
        if (note is not null)
        {
            AddArticulations(words, note);
        }

        AddSigns(words, beat);
        if (note is not null)
        {
            AddFingers(words, note);
        }

        AddWritten(words, beat);
        return words;
    }

    private static void AddNoteMarks(List<string> words, Note note)
    {
        // "dead note" is said with the length already.
        var switches = NoteFlag.All.Where(mark => mark != NoteFlag.DeadNote && mark.Has(note));
        words.AddRange(switches.Select(mark => mark.Name.ToLowerInvariant()));
        AddIf(words, note.IsHammerPullOrigin, "hammer-on or pull-off");
        AddIf(words, note.SlideInType == SlideInType.IntoFromBelow, "slide in from below");
        AddIf(words, note.SlideInType == SlideInType.IntoFromAbove, "slide in from above");
        AddIf(words, note.SlideOutType != SlideOutType.None, SlideOutWords(note.SlideOutType));
        AddIf(words, note.BendType != BendType.None, "bend");
        AddIf(words, note.Vibrato != VibratoType.None || note.Beat.Vibrato != VibratoType.None, "vibrato");
        AddIf(words, note.HarmonicType != HarmonicType.None, HarmonicWords(note.HarmonicType));
        AddIf(words, note.IsTrill, "trill");
        AddIf(words, note.IsLeftHandTapped, "left-hand tap");
        AddIf(words, note.Ornament != NoteOrnament.None, OrnamentWords(note.Ornament));
    }

    private static void AddBeatMarks(List<string> words, Beat beat)
    {
        AddIf(words, beat.WhammyBarType != WhammyType.None || beat.WhammyBarPoints is { Count: > 0 }, "whammy bar");
        AddIf(words, beat.TremoloPicking is not null, "tremolo picking");
        AddIf(words, beat.Tap, "tapping");
        AddIf(words, beat.Slap, "slap");
        AddIf(words, beat.Pop, "pop");
        AddIf(words, beat.DeadSlapped, "dead slap");
        AddIf(words, beat.PickStroke != PickStroke.None, beat.PickStroke == PickStroke.Up ? "pick stroke up" : "pick stroke down");
        AddIf(words, beat.BrushType != BrushType.None, BrushWords(beat.BrushType));
        AddIf(words, beat.Fade != FadeType.None, FadeWords(beat.Fade));
    }

    private static void AddArticulations(List<string> words, Note note) =>
        words.AddRange(NoteFlag.Articulations.Where(mark => mark.Has(note)).Select(mark => mark.Name.ToLowerInvariant()));

    /// <summary>The signs of the beat that the Details panel does not list.</summary>
    private static void AddSigns(List<string> words, Beat beat)
    {
        AddIf(words, beat.Ottava != Ottavia.Regular, beat.Ottava.ToString().TrimStart('_'));
        AddIf(words, beat.Crescendo != CrescendoType.None, beat.Crescendo == CrescendoType.Crescendo ? "crescendo" : "diminuendo");
        AddIf(words, beat.WahPedal != WahPedal.None, beat.WahPedal == WahPedal.Open ? "wah open" : "wah closed");
        AddIf(words, beat.Golpe != GolpeType.None, "golpe");
        AddIf(words, beat.HasRasgueado, "rasgueado");
        AddIf(words, beat.Fermata is not null, "fermata");
    }

    private static void AddFingers(List<string> words, Note note)
    {
        if (note.LeftHandFinger is not (Fingers.Unknown or Fingers.NoOrDead))
        {
            words.Add(LeftFingerWords(note));
        }

        string? right = note.RightHandFinger switch
        {
            Fingers.Thumb => "p",
            Fingers.IndexFinger => "i",
            Fingers.MiddleFinger => "m",
            Fingers.AnnularFinger => "a",
            Fingers.LittleFinger => "c",
            _ => null,
        };
        AddIf(words, right is not null, $"right hand {right}");
    }

    /// <summary>The number that is drawn: 1 to 5 from the thumb on a piano or organ, else the thumb and 1 to 4.</summary>
    private static string LeftFingerWords(Note note)
    {
        var track = note.Beat.Voice.Bar.Staff.Track;
        if (!track.IsPercussion && InstrumentFamilies.CountsThumbAsOne((int)track.PlaybackInfo.Program))
        {
            return $"finger {(int)note.LeftHandFinger + 1}";
        }

        return note.LeftHandFinger == Fingers.Thumb ? "thumb" : $"finger {(int)note.LeftHandFinger}";
    }

    private static void AddWritten(List<string> words, Beat beat)
    {
        AddIf(words, beat.BarreShape != BarreShape.None, $"{(beat.BarreShape == BarreShape.Half ? "half barre" : "barre")} fret {(int)beat.BarreFret}");
        AddIf(words, !string.IsNullOrWhiteSpace(beat.Text), $"text: {beat.Text}");
        AddIf(words, beat.HasChord, $"chord {beat.Chord?.Name}");
    }

    private static string SlideOutWords(SlideOutType slide) => slide switch
    {
        SlideOutType.Shift => "shift slide",
        SlideOutType.Legato => "legato slide",
        SlideOutType.OutUp => "slide out up",
        SlideOutType.OutDown => "slide out down",
        SlideOutType.PickSlideUp => "pick slide up",
        _ => "pick slide down",
    };

    private static string HarmonicWords(HarmonicType harmonic) => harmonic switch
    {
        HarmonicType.Natural => "natural harmonic",
        HarmonicType.Artificial => "artificial harmonic",
        HarmonicType.Pinch => "pinch harmonic",
        HarmonicType.Tap => "tapped harmonic",
        HarmonicType.Semi => "semi harmonic",
        _ => "feedback harmonic",
    };

    private static string OrnamentWords(NoteOrnament ornament) => ornament switch
    {
        NoteOrnament.Turn => "turn",
        NoteOrnament.InvertedTurn => "inverted turn",
        NoteOrnament.UpperMordent => "upper mordent",
        _ => "lower mordent",
    };

    private static string BrushWords(BrushType brush) => brush switch
    {
        BrushType.BrushUp => "brush up",
        BrushType.BrushDown => "brush down",
        BrushType.ArpeggioUp => "arpeggio up",
        _ => "arpeggio down",
    };

    private static string FadeWords(FadeType fade) => fade switch
    {
        FadeType.FadeIn => "fade in",
        FadeType.FadeOut => "fade out",
        _ => "volume swell",
    };

    private static void AddIf(List<string> words, bool isThere, string word)
    {
        if (isThere)
        {
            words.Add(word);
        }
    }
}
