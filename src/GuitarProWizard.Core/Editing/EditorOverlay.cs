using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Sheets;

namespace GuitarProWizard.Core.Editing;

/// <summary>What an overlay shape stands for; the window gives each kind its colour.</summary>
public enum OverlayKind
{
    BarProblem,

    /// <summary>A whole selected beat (chord or rest): a column over every staff.</summary>
    Selected,

    /// <summary>One selected note of a chord, marked apart from a whole selected beat.</summary>
    SelectedNote,
    CursorColumn,
    CursorNote,
    MatchingNote,
    DragBox,
    HoverNote,
    PlayingNote,
    PlayLine,
    PlayBar,
    UnsureStaffNote,
    UnsureTabNote,
    OutOfRange,

    /// <summary>A beat with a stage 3 mark: draws nothing, only carries the mark's hover tip (<see cref="Stage3Marks.TipFor"/>).</summary>
    MarkTip,

    /// <summary>The loop of bars: one thin band over the bar numbers of the line, from its first bar to its last (SS-ED4-LOOP-BAND).</summary>
    LoopBand,

    /// <summary>The same band after a click on it: it has a ring, and Esc clears the loop.</summary>
    LoopBandFocused,

    /// <summary>A "+" above the bar number: a bar of the Check bar lengths that is too long (SS-ED4-CHECK-BARLEN).</summary>
    BarTooLongMark,

    /// <summary>A "-" above the bar number: a bar of the Check bar lengths that is too short.</summary>
    BarTooShortMark,
}

/// <summary>A rectangle in the window's pixels drawn on top of the music; <see cref="Tip"/> is its tooltip text (may be empty).</summary>
public sealed record OverlayShape(OverlayKind Kind, double X, double Y, double Width, double Height, string Tip = "", int Voice = 0)
{
    public bool Contains(double x, double y) => x >= X && x <= X + Width && y >= Y && y <= Y + Height;
}

/// <summary>
/// Works out the cursor, selection and red bar marks as rectangles over the last drawn bitmap of an
/// <see cref="EditorScreen"/>. It only reads the positions the drawing recorded, so a move of the cursor or the
/// selection never lays the music out again (drawing the shapes is cheap).
/// </summary>
public static class EditorOverlay
{
    /// <summary>What the faint note under the pointer means: a click places no note (tooltip of the ghost and the status line).</summary>
    public const string EmptyStringHint = "Click puts the cursor here, then type a fret.";

    private const string EmptyPitchHint = "Click puts the cursor here, then type a letter A to G.";
    private const string EmptyDrumHint = "Click puts the cursor on this drum, then press a number or click a drum in the Percussion pane (Ctrl+0).";

    private const double PlayLinePixels = 3;
    private const double EndColumnUnits = 12;
    private const double LoopBandHeightUnits = 4;
    private const double LoopBandAboveStaffUnits = 14;
    private const double LengthMarkAboveStaffUnits = 30;
    private const double LengthMarkUnits = 14;

    /// <param name="unsure">The notes of a song made from audio still to check: amber, with a dotted ring on the staff and a dotted box in the tab.</param>
    /// <param name="playing">The beats that sound while playing: their notes light up and the play line or bar is drawn.</param>
    /// <param name="pointer">The pointer over the music (window pixels) when no button is down: the empty spot under it gets a faint preview note.</param>
    /// <param name="loopBars">The first and last bar (counted from 0) of the loop: a thin band over the bar numbers of each line that holds some of them; null for none.</param>
    /// <param name="isLoopBandFocused">The band was clicked: it is drawn with a ring, and Esc clears the loop.</param>
    public static List<OverlayShape> Build(EditorScreen screen, SpotBox? dragBox = null, (double X, double Y)? pointer = null, PlayHighlight? playing = null,
        IReadOnlyList<NoteMark>? unsure = null, (int First, int Last)? loopBars = null, bool isLoopBandFocused = false)
    {
        var shapes = new List<OverlayShape>();
        double scale = screen.DrawScale;
        var selected = screen.Selection.Items;
        var wholeBeats = selected.Where(item => item.IsWholeBeat).Select(item => item.Position).ToHashSet();
        var notes = selected.Where(item => !item.IsWholeBeat).Select(item => (item.Position, item.NoteKey)).ToHashSet();
        var cursorBeat = screen.Cursor.Position;
        var cursorNote = screen.Cursor.MatchingNote;
        var ranges = screen.Score.Tracks.ToDictionary(track => (int)track.Index, TrackRanges.Of);
        foreach (var placed in screen.Placed)
        {
            shapes.AddRange(BarProblems(screen, placed, scale));
            shapes.AddRange(OutOfRange(ranges, placed, scale));
            shapes.AddRange(Selected(placed, scale, wholeBeats, notes));
            shapes.AddRange(Cursor(screen.Cursor, cursorBeat, cursorNote, placed, scale));
            shapes.AddRange(Unsure(screen.Score, unsure, placed, scale));
            shapes.AddRange(Playing(screen.Score, playing, placed, scale));
            shapes.AddRange(MarkTips(placed, scale));
            shapes.AddRange(LoopBand(placed, loopBars, isLoopBandFocused, scale));
            if (screen.ShowsBarLengthMarks)
            {
                shapes.AddRange(BarLengthMarks(screen, placed, scale));
            }
        }

        if (dragBox is { } box)
        {
            shapes.Add(new OverlayShape(OverlayKind.DragBox, box.X, box.Y, box.Width, box.Height));
        }

        if (pointer is { } point && HoverNote(screen, point.X, point.Y, scale) is { } preview)
        {
            shapes.Add(preview);
        }

        return shapes;
    }

    /// <summary>
    /// The loop band of one line: a thin strip over the bar numbers, from the left of the loop's first bar in the line to the right of its last. The band of a loop that goes on over
    /// the next line starts again at the left of that line, so the start and end bars are where the band begins and ends.
    /// </summary>
    private static IEnumerable<OverlayShape> LoopBand(PlacedLine placed, (int First, int Last)? loopBars, bool isFocused, double scale)
    {
        if (loopBars is not { } bars)
        {
            yield break;
        }

        var inLoop = placed.Line.Staves.Where(spot => spot.Bar.Index >= bars.First && spot.Bar.Index <= bars.Last).ToList();
        if (inLoop.Count == 0)
        {
            yield break;
        }

        double left = inLoop.Min(spot => spot.Box.X);
        double right = inLoop.Max(spot => spot.Box.X + spot.Box.Width);
        double top = placed.Line.Staves.Min(spot => spot.Box.Y) - LoopBandAboveStaffUnits;
        string barWords = bars.First == bars.Last ? $"bar {bars.First + 1}" : $"bars {bars.First + 1} to {bars.Last + 1}";
        string tip = isFocused ? $"Loop: {barWords}. Press Esc to clear it." : $"Loop: {barWords}. Click it, then press Esc to clear it, or use Clear the loop in the Play menu.";
        yield return Shape(isFocused ? OverlayKind.LoopBandFocused : OverlayKind.LoopBand, placed, new SpotBox(left, top, right - left, LoopBandHeightUnits), scale, tip);
    }

    /// <summary>The cursor's box among the shapes: the note spot, else the column; null when no cursor is drawn.</summary>
    public static SpotBox? CursorBox(IEnumerable<OverlayShape> shapes)
    {
        var cursor = shapes.FirstOrDefault(shape => shape.Kind == OverlayKind.CursorNote)
            ?? shapes.FirstOrDefault(shape => shape.Kind == OverlayKind.CursorColumn);
        return cursor is null ? null : new SpotBox(cursor.X, cursor.Y, cursor.Width, cursor.Height);
    }

    /// <summary>
    /// A cursor box in the pixels of its picture as whole pixels of the window, where the Windows caret goes. The picture's own place in the window
    /// is in device independent units, so it is multiplied by the screen's scale.
    /// </summary>
    public static SpotBox InWindowPixels(SpotBox cursor, double originX, double originY, double screenScale) => new(
        Math.Round((originX * screenScale) + cursor.X),
        Math.Round((originY * screenScale) + cursor.Y),
        Math.Max(1, Math.Round(cursor.Width)),
        Math.Max(1, Math.Round(cursor.Height)));

    /// <summary>The tooltip of the first shape under the point, or "" when there is none.</summary>
    public static string TipAt(IEnumerable<OverlayShape> shapes, double x, double y) =>
        shapes.FirstOrDefault(shape => shape.Tip.Length > 0 && shape.Contains(x, y))?.Tip ?? "";

    /// <summary>The faint note under the pointer, snapped to the string line or staff pitch a click would type on; null over a note head, a second voice or off the music.</summary>
    private static OverlayShape? HoverNote(EditorScreen screen, double x, double y, double scale)
    {
        var hit = screen.HitAt(x, y);
        bool hasPitchLine = hit?.StringNumber is not null || hit?.Pitch is not null;
        if (hit is null || hit.Note is not null || hit.Beat.Voice.Index != 0 || !hasPitchLine)
        {
            return null;
        }

        foreach (var placed in screen.Placed)
        {
            var beatSpot = placed.Line.Beats.FirstOrDefault(spot => spot.Beat == hit.Beat && spot.Kind == hit.Kind);
            var staff = placed.Line.Staves.FirstOrDefault(spot => spot.Bar == hit.Beat.Voice.Bar && spot.Kind == hit.Kind);
            if (beatSpot is null || staff is null)
            {
                continue;
            }

            // The string or pitch a click would take, so the faint note stands where the cursor will.
            double middle = beatSpot.Box.X + (beatSpot.Box.Width / 2);
            if (HitTest.CursorBox(staff, middle, hit.StringNumber ?? 0, hit.Pitch ?? 0, hit.Beat.Ottava) is { } box)
            {
                return Shape(OverlayKind.HoverNote, placed, box, scale, HintFor(hit.Beat.Voice.Bar.Staff));
            }
        }

        return null;
    }

    /// <summary>How a note is entered on this staff: frets need strings, and drums are chosen by their key or button.</summary>
    private static string HintFor(Staff staff)
    {
        if (staff.IsPercussion)
        {
            return EmptyDrumHint;
        }

        return staff.IsStringed ? EmptyStringHint : EmptyPitchHint;
    }

    /// <summary>The notes outside the pitch range of their track (<see cref="TrackRanges"/>), on the staff and in the tab; the tooltip says by how much.</summary>
    private static IEnumerable<OverlayShape> OutOfRange(Dictionary<int, PitchRange?> ranges, PlacedLine placed, double scale)
    {
        foreach (var spot in placed.Line.Notes)
        {
            int pitch = TrackRanges.ComparedPitch(spot.Note);
            if (spot.Note.IsDead || ranges[(int)spot.Note.Beat.Voice.Bar.Staff.Track.Index] is not { } range || range.Contains(pitch))
            {
                continue;
            }

            yield return Shape(OverlayKind.OutOfRange, placed, spot.Box, scale, TrackRanges.OutsideSentence(range, pitch, spot.Note.Beat.Voice.Bar));
        }
    }

    /// <summary>One invisible shape over each beat that has a stage 3 mark, for the mark's name in the tooltip.</summary>
    private static IEnumerable<OverlayShape> MarkTips(PlacedLine placed, double scale)
    {
        foreach (var spot in placed.Line.Beats)
        {
            string tip = Stage3Marks.TipFor(spot.Beat);
            if (tip.Length > 0)
            {
                yield return Shape(OverlayKind.MarkTip, placed, spot.Box, scale, tip);
            }
        }
    }

    /// <summary>The unsure notes in view: a ring round the note head on the staff, a box round the fret in the tab.</summary>
    private static IEnumerable<OverlayShape> Unsure(Score score, IReadOnlyList<NoteMark>? unsure, PlacedLine placed, double scale)
    {
        if (unsure is null || unsure.Count == 0)
        {
            yield break;
        }

        var marked = unsure.Select(mark => AudioReview.FindNote(score, mark)).OfType<Note>().Select(note => (BeatPosition.Of(note.Beat), Selection.NoteKey(note))).ToHashSet();
        foreach (var spot in placed.Line.Notes.Where(spot => marked.Contains((BeatPosition.Of(spot.Note.Beat), Selection.NoteKey(spot.Note)))))
        {
            var kind = spot.Kind == StaffKind.Tab ? OverlayKind.UnsureTabNote : OverlayKind.UnsureStaffNote;
            yield return Shape(kind, placed, spot.Box, scale);
        }
    }

    /// <summary>The playing notes, and the play line (a thin line through the sounding beat across the staves of its bar) or the sounding bar.</summary>
    private static IEnumerable<OverlayShape> Playing(Score score, PlayHighlight? playing, PlacedLine placed, double scale)
    {
        if (playing is null)
        {
            yield break;
        }

        var beats = playing.Beats.ToHashSet();
        foreach (var spot in placed.Line.Notes.Where(spot => beats.Contains(BeatPosition.Of(spot.Note.Beat))))
        {
            yield return Shape(OverlayKind.PlayingNote, placed, spot.Box, scale);
        }

        var closedRest = ClosedRestAt(placed.Line, playing.Bar);
        int boxBar = closedRest?.First ?? playing.Bar;
        var staves = placed.Line.Staves.Where(spot => spot.Bar.Index == boxBar && beats.Any(beat => beat.Track == spot.Bar.Staff.Track.Index)).ToList();
        if (staves.Count == 0)
        {
            yield break;
        }

        double top = staves.Min(spot => spot.Box.Y);
        double bottom = staves.Max(spot => spot.Box.Y + spot.Box.Height);
        double left = staves.Min(spot => spot.Box.X);
        double right = staves.Max(spot => spot.Box.X + spot.Box.Width);
        if (playing.Style == PlayLineStyle.Bar)
        {
            yield return Shape(OverlayKind.PlayBar, placed, new SpotBox(left, top, right - left, bottom - top), scale);
            yield break;
        }

        if (closedRest is { } rest)
        {
            double passed = (playing.Bar - rest.First + PartOfBarAt(score, playing.LineBeat)) / (rest.Last - rest.First + 1);
            yield return Shape(OverlayKind.PlayLine, placed, new SpotBox(left + ((right - left) * passed), top, PlayLinePixels / scale, bottom - top), scale);
            yield break;
        }

        var beatSpot = placed.Line.Beats.FirstOrDefault(spot => BeatPosition.Of(spot.Beat) == playing.LineBeat);
        if (beatSpot is not null)
        {
            double middle = beatSpot.Box.X + (beatSpot.Box.Width / 2);
            yield return Shape(OverlayKind.PlayLine, placed, new SpotBox(middle, top, PlayLinePixels / scale, bottom - top), scale);
        }
    }

    /// <summary>The multi-bar rest of the line that holds the bar and is drawn as one box, which is the box of its first bar; null when the bar is drawn on its own.</summary>
    private static (int First, int Last)? ClosedRestAt(EditorLine line, int bar)
    {
        if (bar > line.LastBar)
        {
            return null;
        }

        var boxes = line.Staves.Select(spot => (int)spot.Bar.Index).ToList();
        int first = boxes.Where(box => box <= bar).DefaultIfEmpty(bar).Max();
        int last = boxes.Where(box => box > bar).DefaultIfEmpty(line.LastBar + 1).Min() - 1;
        return last > first ? (first, last) : null;
    }

    /// <summary>How much of its bar has passed when the beat starts, from 0 to 1.</summary>
    private static double PartOfBarAt(Score score, BeatPosition? position) =>
        position is not null && Selection.Find(score, position) is { } beat ? beat.PlaybackStart / beat.Voice.Bar.MasterBar.CalculateDuration() : 0;

    private static OverlayShape Shape(OverlayKind kind, PlacedLine placed, SpotBox box, double scale, string tip = "") =>
        new(kind, placed.X + (box.X * scale), placed.Y + (box.Y * scale), box.Width * scale, box.Height * scale, tip);

    private static IEnumerable<OverlayShape> BarProblems(EditorScreen screen, PlacedLine placed, double scale)
    {
        // The same bars the Song check names, so a short bar that is allowed stays unmarked.
        var problems = screen.BarLengthMarks.Where(item => item.BarIndex >= placed.Line.FirstBar && item.BarIndex <= placed.Line.LastBar);
        foreach (var problem in problems)
        {
            string tip = ProblemTip(screen, problem);
            var staves = placed.Line.Staves.Where(spot => spot.Bar.Index == problem.BarIndex
                && spot.Bar.Staff.Track.Index == problem.TrackIndex && spot.Bar.Staff.Index == problem.StaffIndex);
            foreach (var staff in staves)
            {
                yield return Shape(OverlayKind.BarProblem, placed, staff.Box, scale, tip);
            }
        }
    }

    /// <summary>
    /// The Check bar lengths marks of one line: a "+" (too long) or "-" (too short) above the number of each bar that has a wrong voice, on the top staff shown for that bar;
    /// a bar that is too long in one voice and too short in another gets the "+". The tip names every wrong voice of the bar.
    /// </summary>
    private static IEnumerable<OverlayShape> BarLengthMarks(EditorScreen screen, PlacedLine placed, double scale)
    {
        var inLine = screen.BarLengthMarks.Where(item => item.BarIndex >= placed.Line.FirstBar && item.BarIndex <= placed.Line.LastBar).GroupBy(item => item.BarIndex);
        foreach (var bar in inLine)
        {
            var top = placed.Line.Staves.Where(spot => spot.Bar.Index == bar.Key).OrderBy(spot => spot.Box.Y).FirstOrDefault();
            if (top is null)
            {
                continue;
            }

            string tip = string.Join("\n", bar.Select(item => $"Bar {item.BarIndex + 1}, {screen.Score.Tracks[item.TrackIndex].Name}, voice {item.VoiceIndex + 1}: {item.Detail}"));
            var kind = bar.Any(item => item.IsTooLong) ? OverlayKind.BarTooLongMark : OverlayKind.BarTooShortMark;
            yield return Shape(kind, placed, new SpotBox(top.Box.X, top.Box.Y - LengthMarkAboveStaffUnits, LengthMarkUnits, LengthMarkUnits), scale, tip);
        }
    }

    /// <summary>"Bar 3, Guitar, voice 1: 3.5 of 4 quarter notes (too short)".</summary>
    private static string ProblemTip(EditorScreen screen, SongCheckProblem problem)
    {
        string track = screen.Score.Tracks[problem.TrackIndex].Name;
        string actual = QuarterNotes(problem.ActualTicks);
        string expected = QuarterNotes(problem.ExpectedTicks);
        string verdict = problem.IsTooLong ? "too long" : "too short";
        return $"Bar {problem.BarIndex + 1}, {track}, voice {problem.VoiceIndex + 1}: {actual} of {expected} quarter notes ({verdict})";
    }

    private static string QuarterNotes(double ticks) => SongCheck.QuarterNotes(ticks);

    private static IEnumerable<OverlayShape> Selected(PlacedLine placed, double scale, HashSet<BeatPosition> wholeBeats, HashSet<(BeatPosition, int?)> notes)
    {
        var beatSpots = placed.Line.Beats.Where(spot => wholeBeats.Count > 0 && wholeBeats.Contains(BeatPosition.Of(spot.Beat)));
        var noteSpots = placed.Line.Notes.Where(spot => notes.Count > 0 && notes.Contains((BeatPosition.Of(spot.Note.Beat), Selection.NoteKey(spot.Note))));
        return beatSpots.Select(spot => Shape(OverlayKind.Selected, placed, spot.Box, scale))
            .Concat(noteSpots.Select(spot => Shape(OverlayKind.SelectedNote, placed, spot.Box, scale)));
    }

    /// <summary>Where a note head of the beat stands on this staff (the other notes of the chord), so the empty box lines up with them; the middle of the beat's box when it has none (a rest).</summary>
    private static double HeadCenterX(PlacedLine placed, BeatPosition beat, BeatSpot spot)
    {
        var head = placed.Line.Notes.FirstOrDefault(candidate => candidate.Kind == spot.Kind && BeatPosition.Of(candidate.Note.Beat) == beat);
        return head is null ? spot.Box.X + (spot.Box.Width / 2) : head.Box.X + (head.Box.Width / 2);
    }

    /// <summary>The cursor at the end of the song: a narrow column after the last bar of its track, with the box on its string or pitch.</summary>
    private static IEnumerable<OverlayShape> SongEnd(EditorCursor cursor, PlacedLine placed, double scale)
    {
        if (!cursor.IsAtEnd)
        {
            yield break;
        }

        var lastBars = placed.Line.Staves.Where(spot => spot.Bar.Staff == cursor.CurrentStaff && spot.Bar.Index == cursor.Bar - 1);
        foreach (var staff in lastBars)
        {
            double left = staff.Box.X + staff.Box.Width;
            yield return Shape(OverlayKind.CursorColumn, placed, new SpotBox(left, staff.Box.Y, EndColumnUnits, staff.Box.Height), scale);
            if (staff.Kind == cursor.Kind && HitTest.CursorBox(staff, left + (EndColumnUnits / 2), cursor.StringNumber, cursor.Pitch) is { } box)
            {
                yield return Shape(OverlayKind.CursorNote, placed, box, scale);
            }
        }
    }

    /// <summary>
    /// A light column through the cursor's beat on the staff it is in (notes and tab), and the cursor's note boxed (the same note on the other staff is marked too).
    /// With no note there, the box stands on the cursor's string or pitch line alone; at the end of the song the column stands after the last bar.
    /// </summary>
    private static IEnumerable<OverlayShape> Cursor(EditorCursor cursor, BeatPosition? beat, Note? note, PlacedLine placed, double scale)
    {
        if (beat is null)
        {
            foreach (var shape in SongEnd(cursor, placed, scale))
            {
                yield return shape;
            }

            yield break;
        }

        var staves = placed.Line.Staves
            .Where(spot => spot.Bar.Index == beat.Bar && spot.Bar.Staff.Track.Index == beat.Track && spot.Bar.Staff.Index == beat.Staff).ToList();
        foreach (var spot in placed.Line.Beats.Where(spot => BeatPosition.Of(spot.Beat) == beat))
        {
            var staff = staves.FirstOrDefault(candidate => candidate.Kind == spot.Kind);
            if (staff is not null)
            {
                yield return Shape(OverlayKind.CursorColumn, placed, new SpotBox(spot.Box.X, staff.Box.Y, spot.Box.Width, staff.Box.Height), scale) with { Voice = cursor.ActiveVoice };
                if (note is null && staff.Kind == cursor.Kind && HitTest.CursorBox(staff, HeadCenterX(placed, beat, spot), cursor.StringNumber, cursor.Pitch, spot.Beat.Ottava) is { } box)
                {
                    yield return Shape(OverlayKind.CursorNote, placed, box, scale) with { Voice = cursor.ActiveVoice };
                }
            }
        }

        if (note is null)
        {
            yield break;
        }

        int key = Selection.NoteKey(note);
        foreach (var spot in placed.Line.Notes.Where(spot => BeatPosition.Of(spot.Note.Beat) == beat && Selection.NoteKey(spot.Note) == key))
        {
            yield return Shape(spot.Kind == cursor.Kind ? OverlayKind.CursorNote : OverlayKind.MatchingNote, placed, spot.Box, scale) with { Voice = cursor.ActiveVoice };
        }
    }
}
