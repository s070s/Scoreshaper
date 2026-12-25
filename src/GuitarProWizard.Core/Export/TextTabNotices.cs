using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Export;

/// <summary>What a text tab cannot hold of the staves it is written from, counted for the sentences that tell the musician.</summary>
internal static class TextTabNotices
{
    private const string GraceNotesSentence = "Grace notes stand in the text like ordinary notes.";

    public static List<string> For(Score score, IReadOnlyList<Staff> staves)
    {
        if (staves.Count == 0)
        {
            return [];
        }

        var voices = staves.SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).ToList();
        var beats = voices.SelectMany(voice => voice.Beats).ToList();
        var counts = new (string What, int Count)[]
        {
            ("tuplets", voices.Sum(voice => TupletGroups.Of(voice.Beats).Count)),
            ("repeats and jumps", score.MasterBars.Sum(SignsOf)),
            ("lyrics", beats.Count(beat => beat.Lyrics is { Count: > 0 })),
        };
        var notices = new List<string>();
        var found = counts.Where(item => item.Count > 0).Select(item => $"{item.What} ({item.Count})").ToList();
        if (found.Count > 0)
        {
            notices.Add($"The text tab does not hold: {string.Join(", ", found)}.");
        }

        if (beats.Any(beat => beat.GraceType != GraceType.None))
        {
            notices.Add(GraceNotesSentence);
        }

        return notices;
    }

    /// <summary>The repeat signs, endings and jump marks of one bar.</summary>
    private static int SignsOf(MasterBar bar) =>
        (bar.IsRepeatStart ? 1 : 0) + (bar.RepeatCount > 0 ? 1 : 0) + (bar.AlternateEndings != 0 ? 1 : 0) + (bar.Directions?.Count() ?? 0);
}
