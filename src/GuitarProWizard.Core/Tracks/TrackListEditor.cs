using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Tracks;

/// <summary>Shared helpers for track operations: rule checks, track selection and replacing the track list.</summary>
internal static class TrackListEditor
{
    /// <summary>Returns "" when the rule is valid, else the rule's problem.</summary>
    public static string RuleProblem(string rule)
    {
        _ = TrackRule.TryParse(rule, out _, out string error);
        return error;
    }

    /// <summary>Indexes of tracks matching the row's rule; adds a warning when none match.</summary>
    public static HashSet<int> SelectTracks(Score score, TrackOperationSettings settings, List<string> warnings)
    {
        var selected = new HashSet<int>(TrackRule.Parse(settings.Rule).Select(score));
        if (selected.Count == 0)
        {
            warnings.Add($"{TrackOperationNames.Of(settings.Kind)}: no tracks match \"{settings.Rule}\", {UnchangedNote.NothingChanged}");
        }

        return selected;
    }

    /// <summary>
    /// Names to build new track names from. A name used by several selected tracks is numbered in song order
    /// ("Guitar 1", "Guitar 2") so the new tracks never share a name; other names stay as they are.
    /// </summary>
    public static Dictionary<int, string> BaseNames(Score score, HashSet<int> selected, TrackOperationKind kind, List<string> warnings)
    {
        var useCounts = selected.GroupBy(index => score.Tracks[index].Name ?? "").ToDictionary(group => group.Key, group => group.Count());
        var takenNames = score.Tracks.Select(track => track.Name ?? "").ToHashSet();
        var nextNumbers = new Dictionary<string, int>();
        var newNames = new Dictionary<string, List<string>>();
        var baseNames = new Dictionary<int, string>();
        foreach (int index in selected.Order())
        {
            string name = score.Tracks[index].Name ?? "";
            if (useCounts[name] == 1)
            {
                baseNames[index] = name;
                continue;
            }

            // A number may already be part of another track's name ("Guitar 1"): take the next free one.
            int number = nextNumbers.GetValueOrDefault(name, 1);
            while (takenNames.Contains($"{name} {number}"))
            {
                number++;
            }

            nextNumbers[name] = number + 1;
            baseNames[index] = $"{name} {number}";
            takenNames.Add(baseNames[index]);
            newNames.TryAdd(name, []);
            newNames[name].Add($"\"{baseNames[index]}\"");
        }

        foreach (var (name, numbered) in newNames)
        {
            string list = string.Join(", ", numbered[..^1]) + " and " + numbered[^1];
            warnings.Add($"{TrackOperationNames.Of(kind)}: {numbered.Count} tracks are named \"{name}\", so they are now {list}.");
        }

        return baseNames;
    }

    /// <summary>Makes tracks the score's track list (tracks may come from a copied score) and finishes the score.</summary>
    public static void SetTracks(Score score, IReadOnlyList<Track> tracks, TrackOperationKind kind)
    {
        if (tracks.Count == 0)
        {
            throw new TrackOperationException($"{TrackOperationNames.Of(kind)}: no tracks would be left in the song.", leavesNoTracks: true);
        }

        score.Tracks.Clear();
        for (int index = 0; index < tracks.Count; index++)
        {
            var track = tracks[index];
            track.Score = score;
            track.Index = index;
            score.Tracks.Add(track);
        }

        Building.ScoreFacts.FinishChanges(score);
    }

    /// <summary>
    /// Every alphaTab load restarts its id counters, so tracks taken from copies repeat ids, and the
    /// Guitar Pro writer links bars, voices, beats and notes by id. Links between notes are object references.
    /// </summary>
    /// <summary>Each alphaTab load numbers from zero, so mixed copies need fresh unique numbers before export.</summary>
    public static void RenumberIds(Score score)
    {
        var bars = Building.ScoreFacts.AllBars(score).ToList();
        var voices = bars.SelectMany(bar => bar.Voices).ToList();
        var beats = voices.SelectMany(voice => voice.Beats).ToList();
        var notes = beats.SelectMany(beat => beat.Notes).ToList();
        for (int index = 0; index < bars.Count; index++)
        {
            bars[index].Id = index;
        }

        for (int index = 0; index < voices.Count; index++)
        {
            voices[index].Id = index;
        }

        for (int index = 0; index < beats.Count; index++)
        {
            beats[index].Id = index;
        }

        for (int index = 0; index < notes.Count; index++)
        {
            notes[index].Id = index;
        }
    }

    /// <summary>Keeps the tracks whose index passes keep, in their current order.</summary>
    public static void KeepTracks(Score score, Func<int, bool> keep, TrackOperationKind kind)
    {
        var kept = new List<Track>();
        for (int index = 0; index < score.Tracks.Count; index++)
        {
            if (keep(index))
            {
                kept.Add(score.Tracks[index]);
            }
        }

        SetTracks(score, kept, kind);
    }
}
