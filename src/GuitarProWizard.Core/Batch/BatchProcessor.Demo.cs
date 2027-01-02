using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Batch;

/// <summary>
/// A run of the Demo. Process makes every song that has a place in <see cref="DemoSongCount"/> and new songs by name while there are places left.
/// Damaged songs and songs with nothing to save take no place, so the new songs go in rounds of the places still left. The places of a round are
/// taken before it starts, so two windows never save more songs than there are places; the ones not used are given back. Preview reads the first
/// songs by name and marks the ones Process has no place for.
/// </summary>
public sealed partial class BatchProcessor
{
    /// <summary>The reason of a song there is no place for.</summary>
    internal static string OverTheLimitReason(int places) => $"{OverTheLimitStart}: the Demo saves {places} songs in total.";

    /// <summary>The reason of a song the Demo's Preview does not read.</summary>
    internal static string NotInPreviewReason { get; } = $"Not looked at: a Preview of the Demo covers the first {DemoLimits.SongsInPreview} songs.";

    private sealed partial class BatchRun
    {
        /// <summary>Null in the full version.</summary>
        private readonly DemoSongCount? demo;
        /// <summary>The count at the start of the run.</summary>
        private DemoCount placesBefore = new([], 0, "");
        private readonly Dictionary<int, string> songIds = [];
        private readonly HashSet<string> placesTakenNow = [];
        private int leftOutByLimit;
        private int notPreviewed;
        private int? demoSongsToMake;
        /// <summary>True when no place is left and no song of the folder has one: then nothing is read, moved or written.</summary>
        private bool isDemoUsedUp;
        /// <summary>The settings ask for each riff once in all songs, which the Demo does not have.</summary>
        private readonly bool isWithoutRiffLibrary;

        /// <summary>Reads the count. False when the run ends here, before copies are moved or anything is written.</summary>
        private bool DemoCanStart()
        {
            if (demo == null || reports.Length == 0)
            {
                return true;
            }

            placesBefore = demo.Read();
            if (previewOnly)
            {
                return true;
            }

            if (placesBefore.Problem.Length > 0)
            {
                StopTheRun(placesBefore.Problem);
                Enumerable.Range(0, reports.Length).ToList().ForEach(index => ProcessUnlessStopped(index, 0));
                return false;
            }

            isDemoUsedUp = placesBefore.Left == 0 && !reports.Any(report => placesBefore.Has(report.SourcePath));
            if (isDemoUsedUp)
            {
                LeaveOutSongs(Enumerable.Range(0, reports.Length).OrderBy(index => reports[index].RelativePath, Library.ShownText.Order).ToList());
            }

            return !isDemoUsedUp;
        }

        private void ProcessDemoSongs(List<string> files, long[] sizes, List<int> byName)
        {
            var (known, others) = (byName.Where(HadPlace).ToList(), byName.Where(index => !HadPlace(index)).ToList());
            int left = placesBefore.Left;
            demoSongsToMake = known.Count + Math.Min(left, others.Count);
            // The songs past the limit are out of the time estimate until a round reaches them, so the bar moves sensibly.
            estimator.ChangeTotalWork(-others.Skip(left).Sum(index => sizes[index]));
            ProcessAll(files, sizes, known);
            int used = 0;
            int next = 0;
            while (used < left && next < others.Count)
            {
                var round = others.Skip(next).Take(left - used).ToList();
                if (next >= left)
                {
                    estimator.ChangeTotalWork(round.Sum(index => sizes[index]));
                }

                ProcessAll(files, sizes, WithPlaces(round));
                GiveBackUnusedPlaces();
                next += round.Count;
                used = PlacesUsed(others.Take(next));
            }

            var rest = others.Skip(next).ToList();
            if (stoppedBecause == demo!.Problem)
            {
                // The list of the saved songs is the reason here, not the limit.
                rest.ForEach(index => ProcessUnlessStopped(index, sizes[index]));
                return;
            }

            // A copy of a song saved just now has that song's place.
            DemoCount now = rest.Count > 0 ? demo.Read() : placesBefore;
            var copies = rest.Where(index => now.Has(reports[index].SourcePath)).ToList();
            estimator.ChangeTotalWork(copies.Sum(index => sizes[index]));
            ProcessAll(files, sizes, copies);
            LeaveOutSongs(rest.Except(copies).ToList());
        }

        private bool HadPlace(int index) => placesBefore.Has(reports[index].SourcePath);

        /// <summary>The songs of the round that got a place. Another window may have taken the last one in the meantime.</summary>
        private List<int> WithPlaces(List<int> round)
        {
            var withPlaces = round.Where(TakesPlace).ToList();
            LeaveOutSongs(round.Except(withPlaces).ToList());
            return withPlaces;
        }

        /// <summary>False when no place is left. A count that cannot be kept stops the run, so the song is then marked as stopped and not made.</summary>
        private bool TakesPlace(int index)
        {
            if (token.IsCancellationRequested)
            {
                return true;
            }

            string id = IdOf(index);
            PlaceTaken taken = demo!.Take(id);
            if (taken == PlaceTaken.CountNotKept)
            {
                StopTheRun(demo.Problem);
            }

            if (taken == PlaceTaken.New)
            {
                placesTakenNow.Add(id);
            }

            return taken != PlaceTaken.None;
        }

        private string IdOf(int index)
        {
            if (!songIds.TryGetValue(index, out string? id))
            {
                id = DemoSongCount.IdOf(reports[index].SourcePath);
                songIds[index] = id;
            }

            return id;
        }

        /// <summary>A song of the second pass: it has a place, or takes one that was given back.</summary>
        private bool HasPlaceInTheDemo(int index)
        {
            if (demo == null || HadPlace(index) || WroteFiles(reports[index]))
            {
                return true;
            }

            return previewOnly
                ? PlacesUsed(Enumerable.Range(0, reports.Length).Where(other => !HadPlace(other))) < placesBefore.Left
                : TakesPlace(index);
        }

        /// <summary>Files of the song are saved by this run (Preview: would be), also by one that was stopped or failed half way.</summary>
        private static bool WroteFiles(FileReport report) =>
            report.Status == FileStatus.Success || report.Parts.Any(part => part.Status == FileStatus.Success);

        /// <summary>
        /// The places these songs use. A stopped song keeps its place, as it would have been tried without the Stop; else the run would go on to the
        /// last song and none would be named as past the limit.
        /// </summary>
        private int PlacesUsed(IEnumerable<int> indexes) =>
            indexes.Where(index => WroteFiles(reports[index]) || reports[index].Status == FileStatus.Cancelled).Select(PlaceKeyOf).Distinct().Count();

        /// <summary>What makes two songs one for the limit: their music with "Skip same music", else what is in their files.</summary>
        private string PlaceKeyOf(int index)
        {
            string fingerprint = reports[index].Facts?.MusicFingerprint ?? "";
            return sameMusicClaims != null && fingerprint.Length > 0 ? fingerprint : IdOf(index);
        }

        /// <summary>
        /// Gives back the places of songs that saved nothing, and with "Skip same music" those of twins: one place is enough, as the check after the
        /// run takes the others out again.
        /// </summary>
        private void GiveBackUnusedPlaces()
        {
            var used = new HashSet<string>();
            var music = new HashSet<string>();
            foreach (var (index, id) in songIds.Where(song => WroteFiles(reports[song.Key])).OrderBy(song => sameMusicRanks[song.Key]))
            {
                if (music.Add(PlaceKeyOf(index)))
                {
                    used.Add(id);
                }
            }

            foreach (string id in placesTakenNow.Except(used).ToList())
            {
                demo!.GiveBack(id);
                placesTakenNow.Remove(id);
            }
        }

        /// <summary>After the last look at the songs with the same music: the one that stayed may be another one than the one that kept the place.</summary>
        private void KeepPlacesOfSavedSongs()
        {
            if (demo == null || previewOnly)
            {
                return;
            }

            GiveBackUnusedPlaces();
            songIds.Where(song => WroteFiles(reports[song.Key])).ToList().ForEach(song => demo.Keep(song.Value));
        }

        private void LeaveOutPastTheLimit(int index)
        {
            var report = reports[index];
            report.Status = FileStatus.Skipped;
            report.Reason = OverTheLimitReason(placesBefore.Places);
            report.LeftOutByLimit = true;
            report.SameMusicAs = "";
            report.Parts = [];
            leftOutByLimit++;
        }

        private void LeaveOutSongs(List<int> leftOut)
        {
            if (leftOut.Count == 0)
            {
                return;
            }

            leftOut.ForEach(LeaveOutPastTheLimit);
            notProcessed.UnionWith(leftOut);
            filesDone += leftOut.Count;
            log.Write($"Demo version: {Counts.Of(leftOut.Count, "song")} left out (at most {placesBefore.Places} in total).");

            // log.txt holds only their number.
            SendSkippedLines(leftOut, listsInView: true);
        }

        /// <summary>Plans the first songs by name; the rest are listed and not read.</summary>
        private void PlanDemoSongs(List<string> files, long[] sizes, List<int> byName)
        {
            var notRead = byName.Skip(DemoLimits.SongsInPreview).ToList();
            estimator.ChangeTotalWork(-notRead.Sum(index => sizes[index]));
            foreach (int index in notRead)
            {
                reports[index].Status = FileStatus.Skipped;
                reports[index].Reason = NotInPreviewReason;
                reports[index].LeftOutByLimit = true;
            }

            notPreviewed = notRead.Count;
            filesDone += notRead.Count;
            demoSongsToMake = byName.Count - notRead.Count;
            var planned = byName.Take(DemoLimits.SongsInPreview).ToList();
            ProcessAll(files, sizes, planned);
            SendSkippedLines(notRead, listsInView: true);
            MarkSongsPastTheLimitInPreview(planned);
        }

        /// <summary>The songs Process has no place for are marked, the rest stay "Ready".</summary>
        private void MarkSongsPastTheLimitInPreview(List<int> planned)
        {
            var taken = new HashSet<string>();
            foreach (int index in planned.Where(index => WroteFiles(reports[index]) && !HadPlace(index)))
            {
                string place = PlaceKeyOf(index);
                if (taken.Contains(place))
                {
                    continue;
                }

                if (taken.Count < placesBefore.Left)
                {
                    taken.Add(place);
                    continue;
                }

                LeaveOutOfThePlan(reports[index], OverTheLimitReason(placesBefore.Places));
                leftOutByLimit++;
            }
        }

        /// <summary>The song keeps its parts, so the buyer sees how it would be cut, but none of them is planned or names a file.</summary>
        private static void LeaveOutOfThePlan(FileReport report, string reason)
        {
            report.Status = FileStatus.Skipped;
            report.Reason = reason;
            report.SongSheet = "";
            // A part left out as a repeat keeps its own reason: the full version leaves it out too.
            foreach (var part in report.Parts.Where(part => part.Status == FileStatus.Pending || part.Reason == PartWriter.ExistsReason))
            {
                part.Status = FileStatus.Skipped;
                part.Reason = reason;
                part.Outputs.Clear();
            }
        }

        private void AddDemoNotices(BatchResult result)
        {
            if (isWithoutRiffLibrary)
            {
                result.AddNotice($"This run was made without a setting of the full version. {DemoLimits.FeatureSentence(FullVersionFeature.RiffLibrary)}", NoticeAction.Buy);
            }

            if (previewOnly && placesBefore.Problem.Length > 0)
            {
                result.Notices.Add(placesBefore.Problem);
            }

            if (leftOutByLimit + notPreviewed > 0)
            {
                result.AddNotice(previewOnly ? DemoPreviewNotice() : DemoRunNotice(result), NoticeAction.Buy);
            }
        }

        private string DemoPreviewNotice()
        {
            string looked = notPreviewed > 0
                ? $"the songs folder has {Counts.Of(reports.Length, "song")}, and this Preview covers the first {DemoLimits.SongsInPreview} by name. "
                : "";
            string marked = leftOutByLimit > 0 ? $"The songs past that are marked \"{OverTheLimitStart}\". " : "";
            string limit = $"{(looked.Length > 0 ? "The" : "the")} Demo saves {placesBefore.Places} songs in total ({placesBefore.Used} used so far). ";
            return $"Demo version: {looked}{limit}{marked}{DemoLimits.FullVersionSentence("previews and processes every song")}";
        }

        /// <summary>Says what was really saved and what was not.</summary>
        private string DemoRunNotice(BatchResult result)
        {
            if (isDemoUsedUp)
            {
                return $"Demo version: the {placesBefore.Places} songs of the Demo are used, and none of them is in this songs folder, so nothing was made. " +
                    DemoLimits.FullVersionSentence("processes every song");
            }

            var counts = new List<string> { $"{Counts.Of(result.Successful, "song")} saved" };
            int existing = result.Files.Count(file =>
                file.Status == FileStatus.Skipped && file.Parts.Any(part => part.Reason == PartWriter.ExistsReason));
            if (existing > 0)
            {
                counts.Add($"{existing} already in the save folder");
            }

            if (result.Failed > 0)
            {
                counts.Add($"{result.Failed} could not be made");
            }

            counts.Add($"{leftOutByLimit} not tried because of the Demo limit");
            return $"Demo version: {string.Join("; ", counts)} ({DemoLimits.UsedText(demo!.Read().Used, placesBefore.Places)}). " +
                $"{DemoLimits.AgainSentence} {DemoLimits.FullVersionSentence("processes every song")}";
        }
    }
}
