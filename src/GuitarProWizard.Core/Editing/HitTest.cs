using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What a click found: the bar and staff kind, the beat, and for a note head the note. On an empty spot of the tab the
/// string, on an empty spot of the standard staff the sounding pitch (null on a percussion staff).
/// </summary>
public sealed record Hit(int Bar, StaffKind Kind, Beat Beat, Note? Note, int? StringNumber, int? Pitch)
{
    /// <summary>Where playback restarts for this click: the beat's time in the whole song (MIDI ticks).</summary>
    public double PlaybackStart => Beat.Voice.Bar.MasterBar.Start + Beat.PlaybackStart;
}

/// <summary>A mark under a click (tempo, time or key signature, tuning, capo, repeat dots): its kind and its bar.</summary>
public sealed record FieldHit(FieldKind Kind, int Bar);

/// <summary>Everything in a rectangle, for box selection: every beat it touches and every note whose head centre is inside.</summary>
public sealed record HitArea(IReadOnlyList<Beat> Beats, IReadOnlyList<Note> Notes);

/// <summary>
/// ScoreShaper's own click lookup on the positions <see cref="EditorPage"/> recorded: the line by height, the bar by
/// width, then the closest note head in all staves of that bar. alphaTab's own lookup picks by width only across all
/// tracks and was wrong for about half of the note heads of a band song. Points are pixels in the picture of a line
/// drawn at a scale (1 = drawing units).
/// </summary>
public static class HitTest
{
    private const int StaffLineCount = 5;
    private const int StepsPerStaffSpace = 2;
    private const int TabReachInLineSpacings = 2;
    private const int StandardReachInLineSpacings = 8;
    private const int DiatonicLetters = 7;
    private const int SemitonesPerOctave = 12;
    private const int MidiOctaveOffset = 1;

    // A note head is about 9 pixels wide at 100 %: a click a little beside it still takes the note. The height stays, so a
    // click a staff step above or below a head still means that pitch.
    private const double LeastNoteWidthPixels = 14;

    // Semitones above C of C D E F G A B, and the order sharps and flats join a key signature (as letters: C = 0 ... B = 6).
    private static readonly int[] LetterSemitones = [0, 2, 4, 5, 7, 9, 11];
    private static readonly int[] SharpLetters = [3, 0, 4, 1, 5, 2, 6];
    private static readonly int[] FlatLetters = [6, 2, 5, 1, 4, 0, 3];

    /// <summary>Finds the line by height among lines drawn one under the other (the point in page pixels), then looks in it.</summary>
    public static Hit? Find(IReadOnlyList<EditorLine> lines, double x, double y, double scale, int activeVoice = 0, bool onlyActiveVoice = false)
    {
        double unitsX = x / scale;
        double unitsY = y / scale;
        var line = lines.FirstOrDefault(candidate => unitsY >= candidate.Top && unitsY < candidate.Top + candidate.Height);
        return line is null ? null : Find(line, (unitsX - line.Left) * scale, (unitsY - line.Top) * scale, scale, activeVoice, onlyActiveVoice);
    }

    /// <summary>
    /// The mark (tempo, time or key signature, tuning, capo, repeat dots) under the point in page pixels, or null. A note
    /// head wins over a mark under it. The tuning's box lies above the first line, so every line is asked, not the one under the point.
    /// </summary>
    public static FieldHit? FindField(IReadOnlyList<EditorLine> lines, double x, double y, double scale)
    {
        foreach (var line in lines)
        {
            var found = FindField(line, (x / scale) - line.Left, (y / scale) - line.Top);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>The mark under a point given in the line's own drawing units (from its top left corner), or null; a note head wins over a mark under it.</summary>
    public static FieldHit? FindField(EditorLine line, double lineX, double lineY)
    {
        var field = line.Fields.FirstOrDefault(spot => spot.Box.Contains(lineX, lineY));
        bool isOnNote = line.Notes.Any(spot => spot.Box.Contains(lineX, lineY));
        return field is null || isOnNote ? null : new FieldHit(field.Kind, field.Bar);
    }

    /// <summary>
    /// The note head under the point, else the string or staff pitch under it; null when the point is off the music. An empty spot finds a beat of the active voice
    /// (voice 1 in a bar without it). With <paramref name="onlyActiveVoice"/> (Edit one voice) the notes of other voices are not found either.
    /// </summary>
    public static Hit? Find(EditorLine line, double x, double y, double scale, int activeVoice = 0, bool onlyActiveVoice = false)
    {
        double unitsX = x / scale;
        double unitsY = y / scale;
        var bar = line.Bars.FirstOrDefault(spot => unitsX >= spot.Box.X && unitsX <= spot.Box.X + spot.Box.Width);
        if (bar is null)
        {
            return null;
        }

        var noteSpot = line.Notes
            .Where(spot => spot.Note.Beat.Voice.Bar.MasterBar.Index == bar.Bar && Reachable(spot.Box, scale).Contains(unitsX, unitsY))
            .Where(spot => !onlyActiveVoice || spot.Note.Beat.Voice.Index == EditorPage.VoiceShownIn(spot.Note.Beat.Voice.Bar, activeVoice))
            .MinBy(spot => Math.Abs(CenterX(spot.Box) - unitsX) + Math.Abs(CenterY(spot.Box) - unitsY));
        if (noteSpot is not null)
        {
            var note = noteSpot.Note;
            return new Hit(bar.Bar, noteSpot.Kind, note.Beat, note, (int)note.String, EditorCursor.SoundOf(note));
        }

        var staff = line.Staves
            .Where(spot => spot.Bar.MasterBar.Index == bar.Bar && DistanceToStaff(spot, unitsY) <= Reach(spot))
            .MinBy(spot => DistanceToStaff(spot, unitsY));
        if (staff is null)
        {
            return null;
        }

        int voice = EditorPage.VoiceShownIn(staff.Bar, activeVoice);
        var beat = NearestBeat(line, staff, unitsX, voice);
        return beat is null ? OnCollapsedRest(bar.Bar, staff, voice, unitsY) : OnEmptyStaff(bar.Bar, staff, beat, unitsY);
    }

    /// <summary>A click on a drawn multi-bar rest: alphaTab records no beat for it, so the click means the first beat of the run's first bar (the run then opens bar by bar).</summary>
    private static Hit? OnCollapsedRest(int bar, StaffSpot staff, int voice, double unitsY)
    {
        var firstBeat = staff.Bar.Voices[voice].Beats.FirstOrDefault();
        if (firstBeat is null)
        {
            return null;
        }

        return OnEmptyStaff(bar, staff, new BeatSpot(firstBeat, staff.Kind, staff.Box), unitsY);
    }

    /// <summary>The box a click finds a note head in: at least <see cref="LeastNoteWidthPixels"/> wide on screen, centred on the head.</summary>
    private static SpotBox Reachable(SpotBox box, double scale)
    {
        double width = Math.Max(box.Width, LeastNoteWidthPixels / scale);
        return box with { X = CenterX(box) - (width / 2), Width = width };
    }

    /// <summary>Every beat the rectangle touches and every note whose head centre is inside it, on the one line.</summary>
    public static HitArea Inside(EditorLine line, SpotBox rectangle, double scale)
    {
        var area = new SpotBox(rectangle.X / scale, rectangle.Y / scale, rectangle.Width / scale, rectangle.Height / scale);
        var beats = line.Beats.Where(spot => Touches(spot.Box, area)).Select(spot => spot.Beat).Distinct().ToList();
        var notes = line.Notes.Where(spot => area.Contains(CenterX(spot.Box), CenterY(spot.Box))).Select(spot => spot.Note).Distinct().ToList();
        return new HitArea(beats, notes);
    }

    /// <summary>The square of the faint preview note: one line spacing wide, on the string line (tab) or staff line or space (standard) nearest the point, centred on the beat.</summary>
    public static SpotBox PreviewBox(StaffSpot staff, BeatSpot beat, double unitsY)
    {
        double lineSpacing = LineSpacing(staff);
        double step = staff.Kind == StaffKind.Tab ? lineSpacing : lineSpacing / StepsPerStaffSpace;
        double firstLineY = FirstLineY(staff);
        double lineY = firstLineY + (Math.Round((unitsY - firstLineY) / step) * step);
        return new SpotBox(CenterX(beat.Box) - (lineSpacing / 2), lineY - (lineSpacing / 2), lineSpacing, lineSpacing);
    }

    /// <summary>
    /// The square of the cursor on its own line when no note is there: on the string line (tab) or the staff line or space of the
    /// pitch (standard; a pitch the key does not spell sits on the nearest one), centred on <paramref name="centerX"/>. Null on a staff with no such line.
    /// </summary>
    public static SpotBox? CursorBox(StaffSpot staff, double centerX, int stringNumber, int pitch, Ottavia octaveLine = Ottavia.Regular)
    {
        double lineSpacing = LineSpacing(staff);
        double lineY;
        if (staff.Kind == StaffKind.Tab)
        {
            int stringCount = staff.Bar.Staff.Tuning.Count;
            if (stringCount == 0)
            {
                return null;
            }

            lineY = staff.Box.Y + ((stringCount - Math.Clamp(stringNumber, 1, stringCount)) * lineSpacing);
        }
        else
        {
            int? halfSpaces = staff.Bar.Staff.IsPercussion ? DrumKit.StaffLineOf(staff.Bar.Staff, pitch) : HalfSpacesOf(staff, pitch, octaveLine);
            if (halfSpaces is null)
            {
                return null;
            }

            lineY = FirstLineY(staff) + (halfSpaces.Value * (lineSpacing / StepsPerStaffSpace));
        }

        return new SpotBox(centerX - (lineSpacing / 2), lineY - (lineSpacing / 2), lineSpacing, lineSpacing);
    }

    /// <summary>The half spaces below the top line where the pitch is shown (the nearest spot when the key does not spell it); null on a staff whose clef names no pitches.</summary>
    private static int? HalfSpacesOf(StaffSpot staff, int pitch, Ottavia octaveLine)
    {
        if (PitchOnStaff(staff, 0, octaveLine) is null)
        {
            return null;
        }

        int reach = StandardReachInLineSpacings * StepsPerStaffSpace;
        return Enumerable.Range(-reach, (2 * reach) + StaffLineCount * StepsPerStaffSpace)
            .MinBy(halfSpaces => Math.Abs(pitch - (PitchOnStaff(staff, halfSpaces, octaveLine) ?? int.MaxValue / 2)));
    }

    private static Hit OnEmptyStaff(int bar, StaffSpot staff, BeatSpot beat, double unitsY)
    {
        double lineSpacing = LineSpacing(staff);
        if (staff.Kind == StaffKind.Tab)
        {
            int stringCount = staff.Bar.Staff.Tuning.Count;
            int fromTop = (int)Math.Round((unitsY - staff.Box.Y) / lineSpacing);
            return new Hit(bar, staff.Kind, beat.Beat, null, Math.Clamp(stringCount - fromTop, 1, stringCount), null);
        }

        int halfSpaces = (int)Math.Round((unitsY - FirstLineY(staff)) / (lineSpacing / StepsPerStaffSpace));
        int? pitch = staff.Bar.Staff.IsPercussion ? DrumKit.SoundAt(staff.Bar.Staff, halfSpaces) : PitchOnStaff(staff, halfSpaces, beat.Beat.Ottava);
        return new Hit(bar, staff.Kind, beat.Beat, null, null, pitch);
    }

    /// <summary>The sounding pitch <paramref name="halfSpaces"/> below the top line: the clef names the top line, the key adds its sharps and flats, the octave shifts of the clef and of the beat's octave line and the staff's display shift are taken off again.</summary>
    private static int? PitchOnStaff(StaffSpot staff, int halfSpaces, Ottavia octaveLine)
    {
        var bar = staff.Bar;
        int? topLine = bar.Clef switch
        {
            Clef.G2 => (5 * DiatonicLetters) + 3,
            Clef.F4 => (3 * DiatonicLetters) + 5,
            Clef.C3 => (4 * DiatonicLetters) + 4,
            Clef.C4 => (4 * DiatonicLetters) + 2,
            _ => null,
        };
        if (topLine is null)
        {
            return null;
        }

        int position = topLine.Value - halfSpaces;
        int letter = ((position % DiatonicLetters) + DiatonicLetters) % DiatonicLetters;
        int octave = (position - letter) / DiatonicLetters;
        int shown = ((octave + MidiOctaveOffset) * SemitonesPerOctave) + LetterSemitones[letter] + KeyShift((int)WrittenKeySignature.Shown(bar, staff.ConcertPitch), letter);
        return shown + (staff.ConcertPitch ? 0 : (int)bar.Staff.DisplayTranspositionPitch) + OctaveSignShift(bar.ClefOttava) + OctaveSignShift(octaveLine);
    }

    /// <summary>A clef or an octave line with 8vb sounds an octave below what it shows, one with 8va an octave above (15mb and 15ma two octaves).</summary>
    private static int OctaveSignShift(Ottavia ottava) => ottava switch
    {
        Ottavia._8vb => -SemitonesPerOctave,
        Ottavia._8va => SemitonesPerOctave,
        Ottavia._15mb => -2 * SemitonesPerOctave,
        Ottavia._15ma => 2 * SemitonesPerOctave,
        _ => 0,
    };

    /// <summary>+1 when the key signature (sharps positive, flats negative) sharpens the letter, -1 when it flattens it.</summary>
    internal static int KeyShift(int keySignature, int letter)
    {
        if (keySignature > 0)
        {
            return SharpLetters.Take(keySignature).Contains(letter) ? 1 : 0;
        }

        return FlatLetters.Take(-keySignature).Contains(letter) ? -1 : 0;
    }

    private static BeatSpot? NearestBeat(EditorLine line, StaffSpot staff, double unitsX, int voice) =>
        line.Beats
            .Where(spot => spot.Kind == staff.Kind && spot.Beat.Voice.Bar == staff.Bar && spot.Beat.Voice.Index == voice)
            .MinBy(spot => Math.Max(0, Math.Max(spot.Box.X - unitsX, unitsX - (spot.Box.X + spot.Box.Width))));

    /// <summary>Where the first drawn line is: alphaTab draws the lines of a staff with fewer than five in the middle of its box.</summary>
    private static double FirstLineY(StaffSpot staff)
    {
        if (staff.Kind == StaffKind.Tab)
        {
            return staff.Box.Y;
        }

        int missingLines = Math.Max(0, StaffLineCount - (int)staff.Bar.Staff.StandardNotationLineCount);
        return staff.Box.Y + (missingLines * LineSpacing(staff) / 2);
    }

    /// <summary>The distance between two lines (strings, or a line and the next on the standard staff).</summary>
    private static double LineSpacing(StaffSpot staff)
    {
        // A staff of fewer than five lines has the height of five.
        int lines = staff.Kind == StaffKind.Tab ? staff.Bar.Staff.Tuning.Count : Math.Max(StaffLineCount, (int)staff.Bar.Staff.StandardNotationLineCount);
        return staff.Box.Height / Math.Max(1, lines - 1);
    }

    /// <summary>How far above or below the lines a click still counts: notes sit on ledger lines far from the standard staff.</summary>
    private static double Reach(StaffSpot staff) =>
        LineSpacing(staff) * (staff.Kind == StaffKind.Tab ? TabReachInLineSpacings : StandardReachInLineSpacings);

    private static double DistanceToStaff(StaffSpot staff, double unitsY) =>
        Math.Max(0, Math.Max(staff.Box.Y - unitsY, unitsY - (staff.Box.Y + staff.Box.Height)));

    private static bool Touches(SpotBox box, SpotBox area) =>
        box.X <= area.X + area.Width && area.X <= box.X + box.Width && box.Y <= area.Y + area.Height && area.Y <= box.Y + box.Height;

    private static double CenterX(SpotBox box) => box.X + (box.Width / 2);

    private static double CenterY(SpotBox box) => box.Y + (box.Height / 2);
}
