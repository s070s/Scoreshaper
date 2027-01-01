using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// New part from the selection: the selected music becomes a new song file in the songs folder. The new song is a copy of the open song (written and read back,
/// so the open song never changes) with only the selected tracks, only the bars from the first to the last selected one, and in those bars only the selected
/// notes (every other beat is a rest of the same length, so the music stays in time). A tie between two copied notes is kept; a note whose piece before it
/// is not copied starts a new sound. Repeat signs
/// that the cut leaves without their partner are taken off. The file is named after the song's file, else its title, with its bars ("Song - bars 5-8.gp", "Song - bars 5-8 2.gp" when that exists), so an
/// existing song is never replaced. The save is a Guitar Pro save (<see cref="SongSaver"/>): it rounds MIDI-only values and says so, and the Demo refuses.
/// </summary>
public static class NewPart
{
    private const string UnnamedSong = "Untitled";
    private const string NoFolder = "Choose a songs folder in the settings first: the new song is saved there.";

    /// <summary>Writes the new song; "" in <paramref name="problem"/> and the file's path in <paramref name="path"/> when it worked. <paramref name="warning"/> is the rounding sentence of a Guitar Pro save, or "".</summary>
    public static string Write(Score source, IReadOnlyList<SelectedItem> items, string songsFolder, SongSaver saver, out string path, out string warning,
        AudioCheck? check = null, string openPath = "")
    {
        path = "";
        warning = "";
        if (songsFolder.Length == 0)
        {
            return NoFolder;
        }

        var part = Build(source, items, null, out string problem, out string leftOut);
        if (part is null)
        {
            return problem;
        }

        // Named after the open file; a song that has none goes by its title.
        var (firstBar, lastBar) = BarsToKeep(items, null);
        path = FreePath(songsFolder, EditorAudioExport.ExportName(openPath, part.Title), (firstBar + 1, lastBar + 1));
        problem = saver.Save(part, path, new SaveOptions(AudioCheck: CheckOfPart(part, items, check)), out string rounding);
        warning = string.Join(" ", new[] { leftOut, rounding }.Where(sentence => sentence.Length > 0));
        return problem;
    }

    // The part has only the selected tracks and bars, so the marks take their new numbers.
    private static AudioCheck? CheckOfPart(Score part, IReadOnlyList<SelectedItem> items, AudioCheck? check)
    {
        var tracks = items.Select(item => item.Position.Track).Distinct().Order().ToList();
        int firstBar = items.Min(item => item.Position.Bar);
        int lastBar = items.Max(item => item.Position.Bar);
        return UncheckedNotes.Carried(part, check, mark => tracks.Contains(mark.Track) && mark.Bar >= firstBar && mark.Bar <= lastBar
            ? mark with { Track = tracks.IndexOf(mark.Track), Bar = mark.Bar - firstBar }
            : null);
    }

    /// <summary>The song of the selected music, or null with the plain sentence of why not in <paramref name="problem"/>. The open song is not changed.</summary>
    public static Score? Build(Score source, IReadOnlyList<SelectedItem> items, out string problem) => Build(source, items, null, out problem, out _);

    /// <summary>As <see cref="Build(Score, IReadOnlyList{SelectedItem}, out string)"/>, and the new song holds at least the bars of <paramref name="keptBars"/>, silent ones too.</summary>
    public static Score? Build(Score source, IReadOnlyList<SelectedItem> items, (int First, int Last)? keptBars, out string problem) =>
        Build(source, items, keptBars, out problem, out _);

    private static Score? Build(Score source, IReadOnlyList<SelectedItem> items, (int First, int Last)? keptBars, out string problem, out string leftOut)
    {
        leftOut = "";
        problem = items.Count == 0 ? "Select notes or rests first." : "";
        if (problem.Length > 0)
        {
            return null;
        }

        if (items.All(item => IsEmptySpace(source, item)))
        {
            problem = "Select notes or rests first.";
            return null;
        }

        // Written as a save writes it: a bar that was emptied holds rests in the copy, as long as its empty beats.
        var part = ScoreReader.Load(EmptySpaceFile.Write(source, () => GuitarProWriter.ToBytes(source)));
        EditorExtras.CopyAll(source, part);
        // Before notes and bars are taken out: the MIDI of a selection goes on with a crescendo where the song is.
        Export.HairpinSwell.RememberShares(part);
        // Before the tracks are taken out: a fermata holds as long as it does with the whole band.
        Export.FermataHold.KeepLengths(part);
        // An unused voice of empty beats is not written, so the copy need not have the place of an empty beat.
        bool hasLostABeat = items.Any(item => !IsEmptySpace(source, item) && Selection.Find(part, item.Position) is null);
        problem = hasLostABeat ? "A selected beat is no longer in the song." : "";
        if (problem.Length == 0)
        {
            // Before the bars are cut: the places of the jumps are bar numbers of the whole song.
            var (firstBar, lastBar) = BarsToKeep(items, keptBars);
            leftOut = TakeOutJumpsThatLeave(part, firstBar, lastBar);
            problem = KeepSelectedMusic(part, items, keptBars);
        }

        return problem.Length > 0 ? null : part;
    }

    private static bool IsEmptySpace(Score source, SelectedItem item) => Selection.Find(source, item.Position) is { IsEmpty: true };

    /// <summary>The path for the new song: "Song - bars 5-8.gp" in the folder, with " 2", " 3" ... after the bars while that name is taken. The bars count from 1.</summary>
    public static string FreePath(string folder, string songName, (int First, int Last) bars)
    {
        string name = FileNamer.SafeName(string.IsNullOrWhiteSpace(songName) ? UnnamedSong : songName.Trim());
        string barsPart = EditorExport.BarsPart(bars);
        string path = PathOf(folder, name, barsPart);
        for (int number = 2; File.Exists(path); number++)
        {
            path = PathOf(folder, name, string.Create(CultureInfo.InvariantCulture, $"{barsPart} {number}"));
        }

        return path;
    }

    // In a deep folder only the song's name is shortened: the bars and the number tell the files apart.
    private static string PathOf(string folder, string name, string nameEnd)
    {
        string fileEnd = nameEnd + GuitarProWriter.Extension;
        return Path.Combine(folder, FileNamer.FitFileName(folder, name, fileEnd) + fileEnd);
    }

    /// <summary>Takes out the jumps whose way back or target is not in the kept bars; the sentence that names one, or "".</summary>
    private static string TakeOutJumpsThatLeave(Score part, int firstBar, int lastBar)
    {
        var places = JumpFixer.ReadPlaces(part.MasterBars);
        var leftOut = JumpFixer.TakeOutJumps(part, (bar, jump) =>
            bar >= firstBar && bar <= lastBar && places.GetValueOrDefault((bar, jump)) is { } place && place.First >= firstBar && place.Last <= lastBar
            && (!JumpCheck.GoesToStart(jump) || firstBar == 0));
        // A jump outside the kept bars goes with its bar, so only one inside them is worth a sentence.
        var inside = leftOut.Where(found => found.Position >= firstBar && found.Position <= lastBar).ToList();
        if (inside.Count == 0)
        {
            return "";
        }

        var named = JumpFixer.Named(inside);
        return $"{JumpCheck.Words(named.Jump)} at bar {named.Position + 1} {InformationNote.JumpLeftOut}";
    }

    /// <summary>From the first to the last bar of the items, widened to the bars asked for (a held note can go on past them).</summary>
    internal static (int First, int Last) BarsToKeep(IReadOnlyList<SelectedItem> items, (int First, int Last)? keptBars)
    {
        int firstBar = items.Min(item => item.Position.Bar);
        int lastBar = items.Max(item => item.Position.Bar);
        return keptBars is { } kept ? (Math.Min(kept.First, firstBar), Math.Max(kept.Last, lastBar)) : (firstBar, lastBar);
    }

    /// <summary>Takes everything else out of the copy: the other notes, the other tracks, the other bars. "" or the refusal sentence.</summary>
    private static string KeepSelectedMusic(Score part, IReadOnlyList<SelectedItem> items, (int First, int Last)? keptBars)
    {
        var selectedTracks = items.Select(item => item.Position.Track).ToHashSet();
        // Before anything is cleared: a bar with the percent sign whose played bar is not kept needs its notes first.
        items = WriteOutBarsFromBefore(part, items, keptBars);
        var places = items.GroupBy(item => item.Position).ToDictionary(group => group.Key, group => group.ToList());
        foreach (int trackIndex in selectedTracks)
        {
            ClearUnselected(part.Tracks[trackIndex], places);
            DropGraceBeatsLeftEmpty(part.Tracks[trackIndex]);
        }

        var (firstBar, lastBar) = BarsToKeep(items, keptBars);
        var endingRuns = RepeatSignCut.EndingRuns(part);
        RepeatSignCut.MendKept(part, firstBar, lastBar);
        TakeOffLonelyRepeats(part, firstBar, lastBar);
        RepeatSignCut.EndingsWithoutRepeat(endingRuns, masterBar => masterBar.IsRepeatEnd).ForEach(masterBar => masterBar.AlternateEndings = 0);
        var commands = Enumerable.Range(0, part.Tracks.Count).Reverse().Where(index => !selectedTracks.Contains(index)).Select(index => (IEditCommand)new DeleteTrackCommand(index)).ToList();
        commands.AddRange(BarCuts(part, firstBar, lastBar));
        return Apply(part, commands);
    }

    /// <summary>
    /// The selected bars with the percent sign that repeat a bar before the kept ones are written out, and every beat they then have is selected, as the sign
    /// stood for the whole bar. With bars asked for, every bar of them in the selected tracks counts as selected. Returns the selection with these beats.
    /// </summary>
    private static List<SelectedItem> WriteOutBarsFromBefore(Score part, IReadOnlyList<SelectedItem> items, (int First, int Last)? keptBars)
    {
        var (firstBar, lastBar) = BarsToKeep(items, keptBars);
        var selectedBars = items.Select(item => part.Tracks[item.Position.Track].Staves[item.Position.Staff].Bars[item.Position.Bar]).ToHashSet();
        if (keptBars is not null)
        {
            var selectedStaves = items.Select(item => item.Position.Track).Distinct().SelectMany(track => part.Tracks[track].Staves);
            selectedBars.UnionWith(selectedStaves.SelectMany(staff => staff.Bars.Skip(firstBar).Take(lastBar - firstBar + 1)));
        }

        var order = Enumerable.Range(firstBar, part.MasterBars.Count - firstBar).Select(index => (int?)index).ToList();
        var staves = BarLayout.StavesOf(part);
        var losing = staves.SelectMany(staff => staff.Bars.Skip(firstBar))
            .Where(bar => selectedBars.Contains(bar) && bar.SimileMark != SimileMark.None && !SimileWriter.KeepsItsSign(bar.Staff, order, (int)bar.Index - firstBar))
            .ToHashSet();
        var written = SimileWriter.WriteOutForNewOrder(staves, [], losing.Contains);
        var beats = written.SelectMany(entry => entry.Bar.Voices).SelectMany(voice => voice.Beats);
        var added = beats.Select(beat => new SelectedItem(BeatPosition.Of(beat), null)).ToList();
        var writtenBars = written.Select(entry => (entry.Bar.Staff.Track.Index, entry.Bar.Staff.Index, entry.Bar.Index)).ToHashSet();
        var others = items.Where(item => !writtenBars.Contains((item.Position.Track, item.Position.Staff, item.Position.Bar)));
        return [.. others, .. added];
    }

    /// <summary>Takes every bar but the first to the last one out of the copy (repeat signs the cut leaves alone go too). "" or the refusal sentence. The song itself is never given.</summary>
    internal static string KeepBars(Score copy, int firstBar, int lastBar)
    {
        TakeOffLonelyRepeats(copy, firstBar, lastBar);
        string problem = Apply(copy, BarCuts(copy, firstBar, lastBar));
        if (problem.Length == 0)
        {
            TakeOffLastSlur(copy);
        }

        return problem;
    }

    /// <summary>A slur to the next beat (Guitar Pro "legato") at the end of the last bar has no beat to lead to, and alphaTab cannot draw it.</summary>
    internal static void TakeOffLastSlur(Score copy)
    {
        var lastBeats = copy.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars.Skip(staff.Bars.Count - 1)).SelectMany(bar => bar.Voices).Select(voice => voice.Beats.LastOrDefault());
        foreach (var beat in lastBeats.OfType<Beat>())
        {
            beat.IsLegatoOrigin = false;
        }
    }

    /// <summary>The commands that delete the bars after the last kept one and the bars before the first (in that order, so the numbers stay right).</summary>
    private static List<IEditCommand> BarCuts(Score part, int firstBar, int lastBar)
    {
        var commands = new List<IEditCommand>();
        commands.AddRange(lastBar < part.MasterBars.Count - 1 ? [new DeleteBarsCommand(lastBar + 1, part.MasterBars.Count - 1)] : []);
        commands.AddRange(firstBar > 0 ? [new DeleteBarsCommand(0, firstBar - 1)] : []);
        return commands;
    }

    private static string Apply(Score part, IEnumerable<IEditCommand> commands)
    {
        foreach (var command in commands)
        {
            var result = command.Apply(part);
            if (!result.Success)
            {
                return result.Message;
            }
        }

        // The cut takes repeat signs away: a mark of the recording for a round that is gone would stop the save.
        SyncPointRule.Apply(part);
        return "";
    }

    /// <summary>
    /// In the track, every note that is not selected is taken out (a beat left with no note is a rest) and the ties, slides and hammer-ons to and from such
    /// notes go; a beat that is not selected keeps no mark, text, chord name, chord box or lyrics.
    /// </summary>
    private static void ClearUnselected(Track track, Dictionary<BeatPosition, List<SelectedItem>> places)
    {
        var beats = track.Staves.SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).ToList();
        foreach (var beat in beats)
        {
            places.TryGetValue(BeatPosition.Of(beat), out var place);
            if (place is null)
            {
                beat.Text = null; // the text, chord name and box and lyrics of a beat that is not selected stay behind
                beat.ChordId = null;
                beat.Lyrics = null;
                TakeOffBeatMarks(beat);
            }

            for (int index = beat.Notes.Count - 1; index >= 0; index--)
            {
                var note = beat.Notes[index];
                bool isSelected = place is not null && place.Any(item => item.IsWholeBeat || item.NoteKey == Selection.NoteKey(note));
                if (!isSelected)
                {
                    beat.RemoveNote(note);
                }
            }
        }

        // Only now are all the pieces that go gone, also those in later beats.
        TakeOffCutLinks(beats.SelectMany(beat => beat.Notes));
    }

    private static void TakeOffBeatMarks(Beat beat)
    {
        BeatEffects.ClearNoteMarks(beat);
        // These belong to the time and not to the notes, but the music they were written for is not copied.
        beat.Crescendo = CrescendoType.None;
        beat.Ottava = Ottavia.Regular;
        beat.IsLegatoOrigin = false;
    }

    /// <summary>A note whose piece before it is gone starts a new sound; a note whose next piece is gone holds on to nothing.</summary>
    private static void TakeOffCutLinks(IEnumerable<Note> notes)
    {
        foreach (var note in notes)
        {
            TakeOffCutSlidesAndHammerOns(note);
            if (note.IsTieDestination && !IsStillThere(note.TieOrigin))
            {
                var sound = HeldBend.Read(note);
                note.IsTieDestination = false;
                note.TieOrigin = null;
                HeldBend.Strike(note, sound);
            }

            if (note.TieDestination is not null && !IsStillThere(note.TieDestination))
            {
                NoteLength.ForgetExactLength(SkipRules.FirstOfTie(note));
                note.TieDestination = null;
            }
        }
    }

    /// <summary>
    /// A slide or hammer-on to a note that was taken out goes, and one that came from such a note is forgotten, so this note sounds by itself. It is done here:
    /// finishing the bar would look for another note on the string and slide to one the song never slid to.
    /// </summary>
    private static void TakeOffCutSlidesAndHammerOns(Note note)
    {
        if (note.SlideTarget is not null && !IsStillThere(note.SlideTarget))
        {
            note.SlideOutType = SlideOutType.None;
            note.SlideTarget = null;
        }

        if (note.HammerPullDestination is not null && !IsStillThere(note.HammerPullDestination))
        {
            note.IsHammerPullOrigin = false;
            note.HammerPullDestination = null;
        }

        note.SlideOrigin = IsStillThere(note.SlideOrigin) ? note.SlideOrigin : null;
        note.HammerPullOrigin = IsStillThere(note.HammerPullOrigin) ? note.HammerPullOrigin : null;
    }

    private static bool IsStillThere(Note? note) => note?.Beat.Notes.Contains(note) == true;

    /// <summary>A grace note whose main note alone was selected has no note left. Done after all beats are cleared, so the places name the right beats.</summary>
    private static void DropGraceBeatsLeftEmpty(Track track)
    {
        foreach (var staff in track.Staves)
        {
            EmptyGraceBeats.Drop(staff);
            AddVoiceCommand.Finish([.. staff.Bars]);
        }
    }

    /// <summary>The bars outside the kept ones go, with their repeat signs: a repeat start in the kept bars that has no end after it there would be left alone, so it is taken off.</summary>
    private static void TakeOffLonelyRepeats(Score part, int firstBar, int lastBar)
    {
        bool hasEndAfter = false;
        for (int index = part.MasterBars.Count - 1; index >= 0; index--)
        {
            var masterBar = part.MasterBars[index];
            bool isKept = index >= firstBar && index <= lastBar;
            hasEndAfter = hasEndAfter || (isKept && masterBar.RepeatCount > 0);
            if (!isKept)
            {
                (masterBar.IsRepeatStart, masterBar.RepeatCount, masterBar.AlternateEndings) = (false, 0, 0);
            }
            else if (masterBar.IsRepeatStart && !hasEndAfter)
            {
                masterBar.IsRepeatStart = false;
            }
        }
    }
}
