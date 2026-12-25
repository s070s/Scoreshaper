using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// alphaTab shapes a bend curve of the kind Custom anew whenever it finishes the note, so an edit would change curves of an opened song that it never
/// touched. Taken before a finishing and put back after it. A command that writes a curve shapes it itself (<see cref="BarRules.ShapeCurve"/>).
/// </summary>
internal sealed class KeptBendCurves
{
    private readonly List<(Note Note, List<(BendPoint Point, double Offset, double Value)> Points)> kept;

    private KeptBendCurves(IEnumerable<Note> notes)
    {
        kept = [.. notes.Where(note => note.BendType == BendType.Custom && note.BendPoints is { Count: > 0 })
            .Select(note => (note, note.BendPoints!.Select(point => (point, point.Offset, point.Value)).ToList()))];
    }

    public static KeptBendCurves Of(IEnumerable<Voice> voices) => new(voices.SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes));

    public static KeptBendCurves Of(Note note) => new([note]);

    public void PutBack()
    {
        foreach (var (note, points) in kept)
        {
            note.BendType = BendType.Custom;
            var curve = note.BendPoints!;
            curve.Clear();
            foreach (var (point, offset, value) in points)
            {
                point.Offset = offset;
                point.Value = value;
                curve.Add(point);
            }
        }
    }
}
