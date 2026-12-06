using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Sheets;

namespace GuitarProWizard.Core.Editing;

/// <summary>What an overlay shape stands for; the window gives each kind its colour.</summary>
public enum OverlayKind
{
    BarProblem,
    Selected,
    CursorColumn,
    CursorNote,
    MatchingNote,
    DragBox,
}

/// <summary>A rectangle in the window's pixels drawn on top of the music; <see cref="Tip"/> is its tooltip text (may be empty).</summary>
public sealed record OverlayShape(OverlayKind Kind, double X, double Y, double Width, double Height, string Tip = "")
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
    public static List<OverlayShape> Build(EditorScreen screen, SpotBox? dragBox = null)
    {
        var shapes = new List<OverlayShape>();
        double scale = screen.Zoom * screen.PixelScale;
        var selected = screen.Selection.Items;
        var wholeBeats = selected.Where(item => item.IsWholeBeat).Select(item => item.Position).ToHashSet();
        var notes = selected.Where(item => !item.IsWholeBeat).Select(item => (item.Position, item.NoteKey)).ToHashSet();
        var cursorBeat = screen.Cursor.Position;
        var cursorNote = screen.Cursor.MatchingNote;
        foreach (var placed in screen.Placed)
        {
            shapes.AddRange(BarProblems(screen, placed, scale));
            shapes.AddRange(Selected(placed, scale, wholeBeats, notes));
            shapes.AddRange(Cursor(screen.Cursor, cursorBeat, cursorNote, placed, scale));
        }

        if (dragBox is { } box)
        {
            shapes.Add(new OverlayShape(OverlayKind.DragBox, box.X, box.Y, box.Width, box.Height));
        }

        return shapes;
    }

    /// <summary>The tooltip of the first shape under the point, or "" when there is none.</summary>
    public static string TipAt(IEnumerable<OverlayShape> shapes, double x, double y) =>
        shapes.FirstOrDefault(shape => shape.Tip.Length > 0 && shape.Contains(x, y))?.Tip ?? "";

    private static OverlayShape Shape(OverlayKind kind, PlacedLine placed, SpotBox box, double scale, string tip = "") =>
        new(kind, placed.X + (box.X * scale), placed.Y + (box.Y * scale), box.Width * scale, box.Height * scale, tip);

    private static IEnumerable<OverlayShape> BarProblems(EditorScreen screen, PlacedLine placed, double scale)
    {
        var problems = screen.LengthProblems.Where(item => item.BarIndex >= placed.Line.FirstBar && item.BarIndex <= placed.Line.LastBar);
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

    /// <summary>"Bar 3, Guitar, voice 1: 3.5 of 4 quarter notes (too short)".</summary>
    private static string ProblemTip(EditorScreen screen, BarLengthProblem problem)
    {
        string track = screen.Score.Tracks[problem.TrackIndex].Name;
        string actual = QuarterNotes(problem.ActualTicks);
        string expected = QuarterNotes(problem.ExpectedTicks);
        string verdict = problem.IsTooLong ? "too long" : "too short";
        return $"Bar {problem.BarIndex + 1}, {track}, voice {problem.VoiceIndex + 1}: {actual} of {expected} quarter notes ({verdict})";
    }

    private static string QuarterNotes(double ticks) => (ticks / MeterGrid.QuarterTicks).ToString("0.##", CultureInfo.InvariantCulture);

    private static IEnumerable<OverlayShape> Selected(PlacedLine placed, double scale, HashSet<BeatPosition> wholeBeats, HashSet<(BeatPosition, int?)> notes)
    {
        var beatSpots = placed.Line.Beats.Where(spot => wholeBeats.Count > 0 && wholeBeats.Contains(BeatPosition.Of(spot.Beat)));
        var noteSpots = placed.Line.Notes.Where(spot => notes.Count > 0 && notes.Contains((BeatPosition.Of(spot.Note.Beat), Selection.NoteKey(spot.Note))));
        return beatSpots.Select(spot => spot.Box).Concat(noteSpots.Select(spot => spot.Box)).Select(box => Shape(OverlayKind.Selected, placed, box, scale));
    }

    /// <summary>A light column through the cursor's beat on every staff of its track, and the cursor's note boxed (the same note on the other staff is marked too).</summary>
    private static IEnumerable<OverlayShape> Cursor(EditorCursor cursor, BeatPosition? beat, Note? note, PlacedLine placed, double scale)
    {
        if (beat is null)
        {
            yield break;
        }

        var staves = placed.Line.Staves.Where(spot => spot.Bar.Index == beat.Bar && spot.Bar.Staff.Track.Index == beat.Track).ToList();
        foreach (var spot in placed.Line.Beats.Where(spot => BeatPosition.Of(spot.Beat) == beat))
        {
            var staff = staves.FirstOrDefault(candidate => candidate.Kind == spot.Kind);
            if (staff is not null)
            {
                yield return Shape(OverlayKind.CursorColumn, placed, new SpotBox(spot.Box.X, staff.Box.Y, spot.Box.Width, staff.Box.Height), scale);
            }
        }

        if (note is null)
        {
            yield break;
        }

        int key = Selection.NoteKey(note);
        foreach (var spot in placed.Line.Notes.Where(spot => BeatPosition.Of(spot.Note.Beat) == beat && Selection.NoteKey(spot.Note) == key))
        {
            yield return Shape(spot.Kind == cursor.Kind ? OverlayKind.CursorNote : OverlayKind.MatchingNote, placed, spot.Box, scale);
        }
    }
}
