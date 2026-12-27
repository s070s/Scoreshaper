using AlphaTab.Model;
using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Duplicates;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Splitting;
using GuitarProWizard.Core.Tracks;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Core.Batch;

/// <summary>The plan for one output track group of a song: analysis plus its parts.</summary>
public sealed class SongJob
{
    public required TrackGroup Group { get; init; }
    public required SongAnalysis Analysis { get; init; }
    public List<PartPlan> Parts { get; set; } = [];
    /// <summary>
    /// The instrument family of each output track, decided on the whole song: a singer is partly found by lyrics,
    /// which a part may no longer carry (printed sheets use this to choose tab).
    /// </summary>
    public IReadOnlyList<InstrumentFamily> TrackFamilies { get; init; } = [];
    /// <summary>Repeats left out of the whole song before splitting.</summary>
    public List<RemovedRepeat> WholeSongRemoved { get; } = [];
    public List<string> Warnings { get; } = [];
    /// <summary>The group's tracks as the track changes after the split leave them; null when the files are planned without them.</summary>
    public Score? ChangedLater { get; set; }
    /// <summary>Why those changes leave no part to write, or "".</summary>
    public string ChangeProblem { get; set; } = "";
    /// <summary>True when the changes leave no track, so the parts are skipped; else the problem fails them.</summary>
    public bool ChangesLeaveNoTracks { get; set; }
}

/// <summary>A planning rule was broken (bar lost or doubled); the file fails with this reason.</summary>
public sealed class PlanException(string message) : Exception(message);

/// <summary>Pipeline steps 4–7 (spec section 11): analyze, remove duplicates, split.</summary>
public static class SongPlanner
{
    /// <summary>The start of the note about a track whose bars were all left out as repeats.</summary>
    public const string LeftOutAsRepeats = "All bars with notes were left out as repeats";

    /// <param name="comparingMusic">Every N beats: the music to compare when it is not read from the cut song itself.</param>
    /// <param name="sharedSections">The sections all output files of the song have in common; null = found for this group.</param>
    public static SongJob Plan(
        Score score, BarPool pool, TrackGroup group, WizardSettings settings,
        SongMusic? comparingMusic = null, List<Analysis.Section>? sharedSections = null)
    {
        var analysis = Analyze(score, pool, group, settings, comparingMusic, sharedSections);
        PrintedWords.CountWhenPrinted(analysis, score, group.TrackIndexes, settings);
        var families = group.TrackIndexes.Select(index => InstrumentFamilies.Of(score.Tracks[index])).ToList();
        var job = new SongJob { Group = group, Analysis = analysis, TrackFamilies = families };
        var removedOnPurpose = new HashSet<int>();
        var bars = Enumerable.Range(0, pool.BarCount).ToList();
        var mode = settings.Duplicates.Mode;
        if (mode is DuplicateRemovalMode.InWholeSong or DuplicateRemovalMode.Both)
        {
            var removal = DuplicateRemover.RemoveRepeats(bars, analysis, settings.Match, settings.Duplicates);
            removedOnPurpose.UnionWith(bars.Except(removal.KeptBars));
            job.WholeSongRemoved.AddRange(removal.Removed);
            bars = removal.KeptBars;
        }

        var split = Splitter.Split(analysis, bars, settings.Split);
        job.Parts = split.Parts;
        job.Warnings.AddRange(split.Warnings);
        if (settings.Split.LeaveOutSilentParts)
        {
            removedOnPurpose.UnionWith(LeaveOutSilentParts(job.Parts, analysis, score, group.TrackIndexes));
        }

        SayWhenRepeatsLeftNothing(job, score, settings.Tracks);

        if (mode is DuplicateRemovalMode.AfterSplitting or DuplicateRemovalMode.Both or DuplicateRemovalMode.RepeatedParts)
        {
            var barsBefore = job.Parts.SelectMany(part => part.Bars).ToHashSet();
            bool insideParts = mode != DuplicateRemovalMode.RepeatedParts;
            DuplicateRemover.RemoveAfterSplitting(job.Parts, analysis, settings.Match, settings.Duplicates, insideParts);
            DuplicateRemover.NumberWrittenParts(job.Parts);
            barsBefore.ExceptWith(job.Parts.SelectMany(part => part.Bars));
            removedOnPurpose.UnionWith(barsBefore);
        }

        string problem = PlanChecker.Check(pool.BarCount, job.Parts, removedOnPurpose, analysis.EmptyInOutputTracks);
        if (problem.Length > 0)
        {
            throw new PlanException(problem);
        }

        if (settings.Duplicates.AcrossSongs)
        {
            MarkPartMusic(score, group, job.Parts, settings.Match);
        }

        return job;
    }

    /// <summary>
    /// A section is a place in the song, so when "Look for repeats in" is the saved tracks and they go into more than
    /// one file, the sections are found once from all of them. Null = each group has its own list.
    /// </summary>
    public static List<Analysis.Section>? FindSharedSections(Score score, BarPool pool, IReadOnlyList<TrackGroup> groups, WizardSettings settings)
    {
        if (groups.Count < 2 || settings.Tracks.AnalysisMode != AnalysisTracksMode.OutputTracks)
        {
            return null;
        }

        var allSavedTracks = new TrackGroup("", groups.SelectMany(group => group.TrackIndexes).Order().ToList());
        return Analyze(score, pool, allSavedTracks, settings, null, null).Sections;
    }

    /// <summary>
    /// Every N beats, before the song is cut: the music of the tracks "Look for repeats in" names, which the cut copy no
    /// longer holds. Null when they are the saved tracks.
    /// </summary>
    public static SongMusic? ReadComparingMusic(Score score, TrackGroup group, WizardSettings settings)
    {
        if (settings.Tracks.AnalysisMode == AnalysisTracksMode.OutputTracks)
        {
            return null;
        }

        return MusicReader.Read(score, ChooseAnalysisTracks(score, group, settings.Tracks), settings.Match.Compare);
    }

    /// <summary>
    /// Removes the parts in which the output tracks play no note, and one-bar parts in which a note only rings on, numbers
    /// the rest again and returns their bars.
    /// </summary>
    private static List<int> LeaveOutSilentParts(List<PartPlan> parts, SongAnalysis analysis, Score score, IReadOnlyList<int> trackIndexes)
    {
        // A longer part with a held chord is something the player reads and holds, so only single bars are asked.
        bool IsSilent(PartPlan part) => part.Bars.All(bar => bar < analysis.EmptyInOutputTracks.Length && analysis.EmptyInOutputTracks[bar])
            || (part.Bars.Count == 1 && OnlyRingsOn(score, trackIndexes, part.Bars[0]));
        var silentBars = parts.Where(IsSilent).SelectMany(part => part.Bars).ToList();
        parts.RemoveAll(IsSilent);
        for (int index = 0; index < parts.Count; index++)
        {
            parts[index].PartNumber = index + 1;
        }

        return silentBars;
    }

    /// <summary>True when the bar has notes and each of them is tied to a note before it, so nothing new begins in it.</summary>
    private static bool OnlyRingsOn(Score score, IReadOnlyList<int> trackIndexes, int barIndex)
    {
        var notes = trackIndexes.SelectMany(index => score.Tracks[index].Staves)
            .Where(staff => barIndex < staff.Bars.Count)
            .SelectMany(staff => SimileWriter.PlayedBar(staff.Bars[barIndex]).Voices)
            .SelectMany(voice => voice.Beats)
            .SelectMany(beat => beat.Notes)
            .ToList();
        return notes.Count > 0 && notes.All(note => note.IsTieDestination && note.TieOrigin != null);
    }

    /// <summary>Gives every kept part its instrument and music keys, so the run can find the same part in other songs.</summary>
    public static void MarkPartMusic(Score score, TrackGroup group, List<PartPlan> parts, MatchSettings match)
    {
        // Read before any part is built: building moves bars out of the song.
        var music = MusicReader.Read(score, group.TrackIndexes, match.Compare);
        foreach (var part in parts.Where(part => !part.IsDropped))
        {
            // A track that is silent in the part adds no instrument to it.
            var playing = music.TracksWithNotes(part.Bars).Select(track => track.TrackIndex).ToList();
            part.InstrumentKey = PartFingerprint.InstrumentKey(score, playing);
            part.MusicKey = PartFingerprint.MusicKey(music, part.Bars, score, match);
        }
    }

    private static SongAnalysis Analyze(
        Score score, BarPool pool, TrackGroup group, WizardSettings settings, SongMusic? comparingMusic, List<Analysis.Section>? sharedSections)
    {
        var analysisMusic = comparingMusic
            ?? MusicReader.Read(score, ChooseAnalysisTracks(score, group, settings.Tracks), settings.Match.Compare);
        var outputMusic = MusicReader.Read(score, group.TrackIndexes, CompareMode.NotesAndRhythm);
        // One matcher per song: Pattern finding, sections and duplicate removal share its bar keys.
        var matcher = new PatternMatcher(analysisMusic, settings.Match);
        var analysis = new SongAnalysis
        {
            Bars = pool.BarInfos,
            AnalysisMusic = analysisMusic,
            OutputMusic = outputMusic,
            Comparer = matcher,
        };
        analysis.EmptyBars = EmptyBarFinder.Find(analysisMusic);
        analysis.EmptyInOutputTracks = EmptyBarFinder.Find(outputMusic);
        analysis.RepeatBlocks = RepeatBlockFinder.Find(pool.BarInfos);
        analysis.Patterns = PatternFinder.Find(analysisMusic, settings.Match, matcher);
        analysis.Sections = sharedSections ?? SectionFinder.Find(analysis, settings.Split, settings.Match);
        return analysis;
    }

    /// <summary>A track with notes can lose them all as repeats of the searched tracks; that is not "no notes".</summary>
    private static void SayWhenRepeatsLeftNothing(SongJob job, Score score, TrackSettings tracks)
    {
        bool lostItsNotes = job.Parts.Count == 0 && job.WholeSongRemoved.Count > 0 && job.Analysis.EmptyInOutputTracks.Contains(false);
        if (!lostItsNotes)
        {
            return;
        }

        bool searchedItself = ChooseAnalysisTracks(score, job.Group, tracks).SequenceEqual(job.Group.TrackIndexes);
        string why = searchedItself ? "." : ", because repeats are looked for in other tracks (Tracks > Look for repeats in).";
        job.Warnings.Remove(Splitter.NoNotesNote);
        job.Warnings.Add(LeftOutAsRepeats + why);
    }

    private static IReadOnlyList<int> ChooseAnalysisTracks(Score score, TrackGroup group, TrackSettings tracks)
    {
        if (tracks.AnalysisMode == AnalysisTracksMode.AllTracks)
        {
            return Enumerable.Range(0, score.Tracks.Count).ToList();
        }

        if (tracks.AnalysisMode == AnalysisTracksMode.OutputTracks)
        {
            return group.TrackIndexes;
        }

        var chosen = KeptTracks.SelectForSearch(score, TrackRule.Parse(tracks.AnalysisRule));
        // A rule that matches nothing in this song falls back to the output tracks.
        return chosen.Count > 0 ? chosen : group.TrackIndexes;
    }
}
