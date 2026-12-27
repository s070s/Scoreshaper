using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Builds the tempo marks of a bar with several tempo changes of an old Guitar Pro file anew, from the bytes of the file.
/// </summary>
/// <remarks>
/// The fault of alphaTab 1.8.4 (Gp3To5Importer.ReadMixTableChange): it keeps a tempo mark only when its bar has no mark with the same place and number.
/// While it reads, no mark has its place yet, so a return to a tempo the bar already had is lost and the tempo between goes on.
/// When a later version finds the places first, this class can go, but for the hidden marks.
/// </remarks>
internal static class OldTempoFixer
{
    private sealed record Change(double Start, double Place, int Tempo, bool IsHidden, string Words);

    public static void Fix(Score score, OldFileSong song, int pcCodePage)
    {
        var words = WordsOf(song, pcCodePage);
        var changesByBar = song.Beats.Where(beat => beat.Mix?.Tempo is not null).ToLookup(beat => (int)beat.Beat.Voice.Bar.Index);
        foreach (var bar in changesByBar)
        {
            var masterBar = score.MasterBars[bar.Key];
            var changes = bar.Select(beat => ChangeOf(beat, masterBar, words.GetValueOrDefault(beat.Beat, ""))).ToList();
            // The start tempo of the song stands first in bar 1; a change on the first beat replaces it.
            if (bar.Key == 0 && song.StartTempo > 0)
            {
                changes.Insert(0, new Change(0, 0, song.StartTempo, song.IsStartTempoHidden, ""));
            }

            // One change alone is read right by alphaTab, which only drops that it is hidden.
            if (changes.Count > 1)
            {
                SetMarks(masterBar, changes);
            }
            else
            {
                HideMarks(masterBar, changes[0]);
                GiveWords(masterBar, changes[0]);
            }
        }

        // With a change in bar 1, the start tempo is one of the changes above.
        if (!changesByBar.Contains(0))
        {
            HideMarks(score.MasterBars[0], new Change(0, 0, song.StartTempo, song.IsStartTempoHidden, ""));
        }
    }

    /// <summary>The words of the tempo changes by the beat that holds them, with the letters of the file's alphabet.</summary>
    private static Dictionary<Beat, string> WordsOf(OldFileSong song, int pcCodePage)
    {
        var beats = song.Beats.Where(beat => beat.Mix?.Tempo is not null && beat.TempoWords.Length > 0).ToList();
        var texts = OldSongWords.Decode(beats.ConvertAll(beat => beat.TempoWords), pcCodePage);
        return beats.Zip(texts).Where(pair => !string.IsNullOrWhiteSpace(pair.Second)).ToDictionary(pair => pair.First.Beat, pair => pair.Second);
    }

    private static void GiveWords(MasterBar masterBar, Change change)
    {
        if (change.Words.Length == 0)
        {
            return;
        }

        foreach (var mark in masterBar.TempoAutomations.Where(mark => mark.Value == change.Tempo))
        {
            mark.Text = change.Words;
        }
    }

    /// <summary>Hides every mark of the bar with this tempo (alphaTab puts the start tempo there twice); the tempo still plays.</summary>
    private static void HideMarks(MasterBar masterBar, Change change)
    {
        if (!change.IsHidden)
        {
            return;
        }

        foreach (var mark in masterBar.TempoAutomations.Where(mark => mark.Value == change.Tempo))
        {
            mark.IsVisible = false;
        }
    }

    private static Change ChangeOf(OldFileBeat beat, MasterBar masterBar, string words)
    {
        double start = beat.Beat.PlaybackStart;
        // The place as alphaTab works it out: the start of the beat over the length of the bar.
        double place = start / masterBar.CalculateDuration(respectAnacrusis: false);
        return new Change(Math.Round(start), place, beat.Mix!.Tempo!.Value, beat.Mix.IsTempoHidden, words);
    }

    private static void SetMarks(MasterBar masterBar, List<Change> changes)
    {
        // The words of the start tempo stand on the first mark.
        string words = masterBar.TempoAutomations.FirstOrDefault()?.Text ?? "";
        masterBar.TempoAutomations.Clear();
        foreach (var samePlace in changes.GroupBy(change => change.Start).OrderBy(group => group.Key))
        {
            // At one place the last change of the file counts.
            var change = samePlace.Last();
            // Of several tracks at this place the first word counts.
            string wordsHere = samePlace.Select(other => other.Words).FirstOrDefault(text => text.Length > 0) ?? "";
            if (masterBar.TempoAutomations.Count > 0 && masterBar.TempoAutomations[^1].Value == change.Tempo && wordsHere.Length == 0)
            {
                continue;
            }

            masterBar.TempoAutomations.Add(new Automation
            {
                Type = AutomationType.Tempo,
                Value = change.Tempo,
                RatioPosition = change.Place,
                IsVisible = samePlace.Any(other => other.Tempo == change.Tempo && !other.IsHidden),
                IsLinear = false,
                Text = wordsHere.Length > 0 || masterBar.TempoAutomations.Count > 0 ? wordsHere : words,
            });
        }
    }
}
