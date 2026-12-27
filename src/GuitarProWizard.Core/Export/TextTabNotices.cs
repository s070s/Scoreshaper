using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Export;

/// <summary>For each note a text tab could not take, the number of its bar.</summary>
internal sealed class TextTabLostNotes
{
    /// <summary>Notes that found their line taken by another voice's fret.</summary>
    public List<int> SecondVoice { get; } = [];

    /// <summary>Notes with a fret below 0.</summary>
    public List<int> BelowOpenString { get; } = [];

    /// <summary>The track of each written note above the highest fret that can be opened again.</summary>
    public List<Track> AboveHighestFret { get; } = [];

    /// <summary>The song's own number of each bar of the score; null when the score's own numbers are the song's.</summary>
    public IReadOnlyList<int>? SongBars { get; init; }

    public int NumberOf(Bar bar) => SongBars?[(int)bar.Index] ?? (int)bar.Index + 1;
}

/// <summary>What a text tab cannot hold of the staves it is written from, counted for the sentences that tell the musician.</summary>
internal static class TextTabNotices
{
    private const string GraceNotesSentence = "Grace notes stand in the text like ordinary notes.";

    public static List<string> For(Score score, IReadOnlyList<Staff> staves, TextTabLostNotes lostNotes)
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

        if (lostNotes.SecondVoice.Count > 0)
        {
            notices.Add(SecondVoiceSentence(lostNotes.SecondVoice));
        }

        if (lostNotes.BelowOpenString.Count > 0)
        {
            notices.Add(BelowOpenStringSentence(lostNotes.BelowOpenString));
        }

        notices.AddRange(lostNotes.AboveHighestFret.GroupBy(track => track).Select(track => AboveHighestFretSentence(track.Key, track.Count())));

        return notices;
    }

    private static string SecondVoiceSentence(List<int> barsWithLostNotes)
    {
        int count = barsWithLostNotes.Count;
        string notes = count == 1 ? "1 note of a second voice is" : $"{count} notes of a second voice are";
        return $"{notes} not in the text tab, because another note stands on the same string at the same time (first in bar {barsWithLostNotes.Min()}).";
    }

    private static string BelowOpenStringSentence(List<int> barsWithLostNotes)
    {
        int count = barsWithLostNotes.Count;
        string notes = count == 1 ? "1 note lies" : $"{count} notes lie";
        return $"{notes} below the open string and cannot be shown in a text tab (first in bar {barsWithLostNotes.Min()}).";
    }

    private static string AboveHighestFretSentence(Track track, int count) =>
        $"{TextTabWriter.HeadingOf(track)} has {Counts.Of(count, "note")} above fret {MusicLimits.HighestFret}, " +
        "so ScoreShaper cannot open this text tab again. Keep the Guitar Pro file.";

    /// <summary>The repeat signs, endings and jump marks of one bar.</summary>
    private static int SignsOf(MasterBar bar) =>
        (bar.IsRepeatStart ? 1 : 0) + (bar.RepeatCount > 0 ? 1 : 0) + (bar.AlternateEndings != 0 ? 1 : 0) + (bar.Directions?.Count() ?? 0);
}
