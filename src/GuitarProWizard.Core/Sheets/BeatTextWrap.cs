using AlphaTab.Model;
using AlphaTab.Rendering.Utils;

namespace GuitarProWizard.Core.Sheets;

/// <summary>
/// alphaTab writes a beat's text on one line however long it is. After a first drawing has told where each beat stands, a text that
/// would run into the next one or off the line is broken at its word gaps; the sheet is then drawn again.
/// </summary>
internal static class BeatTextWrap
{
    private const double GapToNextText = 4;

    /// <summary>
    /// Breaks the texts of the drawn score that have too little room, but never to less than <paramref name="narrowest"/>.
    /// Returns each changed beat with its own text, for <see cref="Restore"/>.
    /// </summary>
    /// <param name="rightEdge">Where a line of music ends at the latest, in drawing units.</param>
    /// <param name="measure">The drawn width of a piece of text.</param>
    public static List<(Beat Beat, string Text)> Wrap(BoundsLookup lookup, double rightEdge, double narrowest, Func<string, double> measure)
    {
        var changed = new List<(Beat Beat, string Text)>();
        foreach (var system in lookup.StaffSystems)
        {
            // A beat shown on two staves has two bounds; its text stands above the first.
            var texts = system.Bars.SelectMany(masterBar => masterBar.Bars).SelectMany(bar => bar.Beats)
                .Where(bounds => !string.IsNullOrEmpty(bounds.Beat.Text))
                .DistinctBy(bounds => bounds.Beat)
                .Select(bounds => (bounds.Beat, X: bounds.OnNotesX))
                .ToList();
            foreach (var sameTrack in texts.GroupBy(text => text.Beat.Voice.Bar.Staff.Track))
            {
                foreach (var (beat, x) in sameTrack)
                {
                    double end = sameTrack.Where(other => other.X > x).Select(other => other.X - GapToNextText).DefaultIfEmpty(rightEdge).Min();
                    string broken = Break(beat.Text!, Math.Max(end - x, narrowest), measure);
                    if (broken != beat.Text)
                    {
                        changed.Add((beat, beat.Text!));
                        beat.Text = broken;
                    }
                }
            }
        }

        return changed;
    }

    public static void Restore(List<(Beat Beat, string Text)> changed) => changed.ForEach(item => item.Beat.Text = item.Text);

    /// <summary>The text in lines no wider than the room, broken at spaces only; a single longer word keeps its own line.</summary>
    internal static string Break(string text, double room, Func<string, double> measure) =>
        string.Join("\n", text.Split('\n').Select(line => BreakLine(line, room, measure)));

    private static string BreakLine(string line, double room, Func<string, double> measure)
    {
        if (measure(line) <= room)
        {
            return line;
        }

        var lines = new List<string>();
        string current = "";
        foreach (string word in line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string candidate = current.Length == 0 ? word : current + " " + word;
            if (current.Length > 0 && measure(candidate) > room)
            {
                lines.Add(current);
                candidate = word;
            }

            current = candidate;
        }

        lines.Add(current);
        return string.Join("\n", lines);
    }
}
