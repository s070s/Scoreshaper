using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Pitch;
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

        // The words of an old song that belong to no track stand in the Notice.
        if (!keep.Lyrics)
        {
            OldSongWords.TakeOutOfNotices(score);
        }

        bool keepsEverything = keep.Lyrics && keep.ChordNames && keep.Dynamics && keep.PlayingTechniques && keep.Texts;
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

    /// <summary>
    /// The step a run makes on the whole loaded song, before the pitch change, when playing techniques are switched off. A natural harmonic decides which note
    /// is heard, so it becomes the plain note of that pitch, or keeps its sign when the strings have no place for it. Every other harmonic keeps its fret and
    /// loses its sign, and trills go. Muted notes, drums and tracks without strings stay as they are. True when the song changed.
    /// </summary>
    public static bool TakeOutHarmonicsAndTrills(Score score, List<string> warnings)
    {
        bool changed = false;
        int keptHarmonics = 0;
        foreach (var track in score.Tracks)
        {
            var losses = new HandLosses();
            foreach (var staff in track.Staves.Where(staff => staff.IsStringed && !staff.IsPercussion))
            {
                var notes = NotesOf(staff);
                changed |= TakeOffTrillsAndFrettedHarmonics(notes);
                var naturals = notes.Where(IsNaturalHarmonicToReplace).ToList();
                int replaced = ReplaceByPlainNotes(staff, naturals, losses);
                changed |= replaced > 0;
                keptHarmonics += naturals.Count - replaced;
            }

            string lost = losses.Sentence();
            if (lost.Length > 0)
            {
                warnings.Add($"Track \"{track.Name}\": {lost}");
            }
        }

        if (keptHarmonics > 0)
        {
            warnings.Add(keptHarmonics == 1
                ? "1 natural harmonic has no plain note with the same pitch and was kept."
                : $"{keptHarmonics} natural harmonics have no plain note with the same pitch and were kept.");
        }

        return changed;
    }

    private static List<Note> NotesOf(Staff staff) =>
        staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).ToList();

    private static bool TakeOffTrillsAndFrettedHarmonics(List<Note> notes)
    {
        bool changed = false;
        foreach (var note in notes)
        {
            if (note.TrillValue >= 0)
            {
                note.TrillValue = -1;
                changed = true;
            }

            // The first note of a tie says what is heard, also when only a held part carries a sign.
            var first = SkipRules.FirstOfTie(note);
            if (note.HarmonicType != HarmonicType.None && first.HarmonicType != HarmonicType.Natural && !note.IsDead)
            {
                TakeOffHarmonic(note);
                changed = true;
            }
        }

        return changed;
    }

    // Held parts of a tie are handled with their first note.
    private static bool IsNaturalHarmonicToReplace(Note note) =>
        note.HarmonicType == HarmonicType.Natural && !note.IsDead && SkipRules.FirstOfTie(note) == note;

    private static void TakeOffHarmonic(Note note)
    {
        note.HarmonicType = HarmonicType.None;
        note.HarmonicValue = 0;
    }

    /// <summary>How many of the harmonics found a place. A harmonic that moves away can free the string another one needs, so they are tried until none moves.</summary>
    private static int ReplaceByPlainNotes(Staff staff, List<Note> naturals, HandLosses losses)
    {
        // The highest first: it can stand on the fewest strings.
        var waiting = naturals.OrderByDescending(note => note.RealValue).ToList();
        int replaced = 0;
        int moved;
        do
        {
            moved = waiting.RemoveAll(note => TryReplaceByPlainNote(staff, note, losses));
            replaced += moved;
        }
        while (moved > 0);

        return replaced;
    }

    /// <summary>Puts the harmonic and the notes tied to it on the string with the lowest fret that sounds the same; false when there is none.</summary>
    private static bool TryReplaceByPlainNote(Staff staff, Note harmonic, HandLosses losses)
    {
        var chain = SkipRules.TieOf(harmonic);
        if (FindPlainPlace(staff, harmonic, chain) is not { } place)
        {
            return false;
        }

        var placements = chain.ToDictionary(note => note, _ => place);
        Repitcher.ApplyPlacements(chain.Select(note => note.Beat).Distinct(), placements, trillShift: 0, losses: losses);
        return true;
    }

    private static Placement? FindPlainPlace(Staff staff, Note harmonic, List<Note> chain)
    {
        int heightAboveOpen = (int)Math.Round(harmonic.HarmonicPitch);
        // At the 12th, 19th and 24th fret the plain note sounds the same where it is.
        if (heightAboveOpen == (int)harmonic.Fret)
        {
            return new Placement((int)harmonic.String, heightAboveOpen, HarmonicType.None, 0);
        }

        int[] openPitches = Tunings.LowToHigh(staff);
        int pitch = openPitches[(int)harmonic.String - 1] + heightAboveOpen;
        var taken = StringsTakenDuring(chain);
        int fretLimit = Repitcher.FretLimit(staff);
        return Enumerable.Range(1, openPitches.Length)
            .Select(stringNumber => new Placement(stringNumber, pitch - openPitches[stringNumber - 1], HarmonicType.None, 0))
            .Where(place => !taken.Contains(place.String) && place.Fret >= 0 && place.Fret <= fretLimit)
            .OrderBy(place => place.Fret)
            .FirstOrDefault();
    }

    /// <summary>The strings other notes use from the first to the last beat of the tie.</summary>
    private static HashSet<int> StringsTakenDuring(List<Note> chain)
    {
        var taken = new HashSet<int>();
        for (var beat = chain[0].Beat; beat != null; beat = beat.NextBeat)
        {
            taken.UnionWith(beat.Notes.Where(note => !chain.Contains(note)).Select(note => (int)note.String));
            if (beat == chain[^1].Beat)
            {
                break;
            }
        }

        return taken;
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

        if (!keep.Texts)
        {
            beat.Text = null;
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
            NotePerformances.Set(note, NotePerformances.Get(note)! with { Velocity = null });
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
        // A harmonic that is heard decides the pitch: TakeOutHarmonicsAndTrills has dealt with it on the whole song, and one still there has to stay.
        if (note.IsDead || !note.IsStringed)
        {
            TakeOffHarmonic(note);
        }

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
