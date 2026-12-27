using System.Globalization;
using AlphaTab.Model;
using AlphaTab.Rendering.Utils;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Core.Sheets;

/// <summary>
/// alphaTab writes the marks of the whole band (tempo, endings, jump words, swing, section names) above the first track only. A line that leaves that track out
/// (Hide empty staves) would lose them, so the sheet and the Editor's page write them above the line themselves.
/// </summary>
public static class LineMarks
{
    /// <summary>A mark of a bar, with the bar it belongs to.</summary>
    private sealed record Mark(int Bar, string Text, bool IsBoxed = false);

    /// <summary>The last bar of the line that starts at <paramref name="firstBar"/>: the one before the next line, or the last drawn bar.</summary>
    public static int LastBarOfLine(BoundsLookup lookup, int firstBar, int lastDrawnBar) =>
        lookup.StaffSystems.Select(system => (int)system.Bars[0].Index).Where(start => start > firstBar).DefaultIfEmpty(lastDrawnBar + 1).Min() - 1;

    /// <summary>
    /// The marks to write above a line whose empty staves are hidden, each at its bar's place from the line's left edge. None when the line has the first shown
    /// track (alphaTab writes them there) or when only one track is shown.
    /// </summary>
    /// <param name="bars">The places of the line's drawn bars, in order (a joined rest has the place of its first bar only).</param>
    public static List<SectionLabel> Of(Score score, IReadOnlyList<Track> shownTracks, IList<MasterBarBounds> bars, int lastBar, double left)
    {
        int firstBar = (int)bars[0].Index;
        if (shownTracks.Count < 2 || !IsLeftOut(shownTracks[0], firstBar, lastBar))
        {
            return [];
        }

        return MarksOf(score, shownTracks, firstBar, lastBar)
            .Select(mark => new SectionLabel(bars.Last(bar => (int)bar.Index <= mark.Bar).VisualBounds.X - left, mark.Text) { IsBoxed = mark.IsBoxed })
            .ToList();
    }

    /// <summary>alphaTab's rule for an empty staff; a bar that repeats notes by a sign counts as music.</summary>
    private static bool IsLeftOut(Track track, int firstBar, int lastBar) => track.Staves
        .SelectMany(staff => staff.Bars.Skip(firstBar).Take(lastBar - firstBar + 1))
        .All(bar => (bar.IsEmpty || bar.IsRestOnly) && !SimileRests.RepeatsMusic(bar));

    private static List<Mark> MarksOf(Score score, IReadOnlyList<Track> shownTracks, int firstBar, int lastBar)
    {
        var leftOut = shownTracks.Where(track => IsLeftOut(track, firstBar, lastBar)).ToList();
        var marks = new List<Mark>();
        // The drawing's own rule: a hidden mark and one that only repeats the tempo in force are not written.
        var hidden = TempoMarkRoom.HideForSheet(score);
        foreach (var masterBar in score.MasterBars.Skip(firstBar).Take(lastBar - firstBar + 1))
        {
            int bar = (int)masterBar.Index;
            AddSectionAndSigns(marks, masterBar);
            marks.AddRange(masterBar.TempoAutomations.Where(tempo => tempo.IsVisible).OrderBy(tempo => tempo.RatioPosition).Select(tempo => new Mark(bar, TempoText(tempo))));
            AddSwing(marks, masterBar);
            marks.AddRange(leftOut.SelectMany(track => TextsOf(track, bar)).Distinct().Select(text => new Mark(bar, text)));
        }

        TempoMarkRoom.Restore(hidden);
        return marks;
    }

    private static void AddSectionAndSigns(List<Mark> marks, MasterBar masterBar)
    {
        int bar = (int)masterBar.Index;
        string section = masterBar.Section is null ? "" : SectionMarker.TitleOf(masterBar.Section);
        if (section.Length > 0)
        {
            marks.Add(new Mark(bar, section, IsBoxed: true));
        }

        // The bracket is numbered where it starts.
        int endings = (int)masterBar.AlternateEndings;
        if (endings != 0 && endings != (int)(masterBar.PreviousMasterBar?.AlternateEndings ?? 0))
        {
            marks.Add(new Mark(bar, EndingText(endings)));
        }

        var signs = JumpCheck.Targets.Concat(JumpCheck.Instructions).Where(sign => masterBar.Directions?.Has(sign) == true);
        marks.AddRange(signs.Select(sign => new Mark(bar, JumpCheck.Words(sign))));
    }

    /// <summary>The words of an ending bracket, such as "1. 2.", from the bar's ending numbers (bit 0 is ending 1).</summary>
    internal static string EndingText(int endings) =>
        string.Join(" ", Enumerable.Range(0, 8).Where(round => (endings & (1 << round)) != 0).Select(round => $"{round + 1}."));

    private static string TempoText(Automation tempo)
    {
        string number = tempo.Value.ToString("0.##", CultureInfo.InvariantCulture);
        return string.IsNullOrEmpty(tempo.Text) ? $"Tempo {number}" : $"{tempo.Text}, tempo {number}";
    }

    private static void AddSwing(List<Mark> marks, MasterBar masterBar)
    {
        var before = masterBar.PreviousMasterBar?.TripletFeel ?? TripletFeel.NoTripletFeel;
        if (masterBar.TripletFeel != before)
        {
            marks.Add(new Mark((int)masterBar.Index, SwingWord(masterBar.TripletFeel)));
        }
    }

    private static string SwingWord(TripletFeel feel) => feel switch
    {
        TripletFeel.Triplet8th => "Triplet feel 8ths",
        TripletFeel.Triplet16th => "Triplet feel 16ths",
        TripletFeel.Dotted8th => "Dotted 8ths",
        TripletFeel.Dotted16th => "Dotted 16ths",
        TripletFeel.Scottish8th => "Scottish 8ths",
        TripletFeel.Scottish16th => "Scottish 16ths",
        _ => "No triplet feel",
    };

    /// <summary>The texts written in a left-out track's bar, with the track's short name in front.</summary>
    private static IEnumerable<string> TextsOf(Track track, int bar)
    {
        string name = string.IsNullOrWhiteSpace(track.ShortName) ? track.Name : track.ShortName;
        return track.Staves.SelectMany(staff => staff.Bars[bar].Voices).SelectMany(voice => voice.Beats)
            .Where(beat => !string.IsNullOrWhiteSpace(beat.Text))
            .Select(beat => $"{name}: {beat.Text}");
    }
}
