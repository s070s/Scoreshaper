using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Gives a keyboard track one staff or two (piano style). Two staves: a second staff with a bass clef is made, the notes from the split pitch up (middle C by default)
/// stay in the first staff and the notes below it go to the second (chord names, text and lyrics stay with the first); each staff keeps a rest where its notes left, so both staves have the same beats and every note keeps
/// its time and pitch. One staff: the notes of the second staff go back into the first, which works while both staves still have the same beats (a staff that was
/// edited into other beats refuses with a sentence). A track that already has two staves and is asked for two again is merged and split again at the new pitch.
/// Refused, with nothing changed: a track that is not a keyboard track, a pitch outside the MIDI range, a track that already has one staff when one is asked for.
/// A Guitar Pro save keeps both staves and their notes; where a note goes is only the split of this command (the file stores no split pitch). One undo step.
/// </summary>
public sealed class SetStavesCommand(int trackIndex, bool isDouble, int splitPitch = SetStavesCommand.MiddleC) : IEditCommand
{
    public const int MiddleC = 60;

    private Staff? takenOut;
    private BeatSnapshot? mergedInto;
    private Staff? added;
    private BeatSnapshot? firstBefore;
    private List<(Voice Voice, List<Beat> Beats)> voiceBeats = [];
    private List<Bar> firstBars = [];
    private readonly List<string> addedChords = [];
    private List<(Bar Bar, List<SustainPedalMarker> Pedals)> pedalsBefore = [];
    private readonly SortedSet<int> barsWithLostMarks = [];

    public string Description => isDouble ? "Make two staves" : "Make one staff";

    /// <summary>Whether the track is one a double staff makes sense for: a keyboard instrument (piano, organ, synth keys) with notation only.</summary>
    public static bool IsKeyboard(Track track) => !track.IsPercussion && !track.Staves[0].IsStringed && InstrumentFamilies.Of(track) == InstrumentFamily.Keys;

    public EditResult Apply(Score score)
    {
        Forget();
        string problem = Check(score);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var track = score.Tracks[trackIndex];
        if (track.Staves.Count == 2)
        {
            problem = Merge(track);
            if (problem.Length > 0)
            {
                return EditResult.Refused(problem);
            }
        }

        if (isDouble)
        {
            Split(score, track);
        }

        string made = isDouble
            ? $"{track.Name} has two staves: from {NoteNames.ToName(splitPitch)} up in the upper staff, the rest in the lower."
            : $"{track.Name} has one staff.";
        if (barsWithLostMarks.Count > 0)
        {
            made += $" Some marks of the lower staff were not kept, because the upper staff has its own: bar {string.Join(", ", barsWithLostMarks)}.";
        }

        return EditResult.Done([.. Enumerable.Range(0, score.MasterBars.Count)]) with { Message = made };
    }

    public void Undo(Score score)
    {
        var track = score.Tracks[trackIndex];
        if (added is not null)
        {
            voiceBeats.ForEach(entry => VoiceSlots.Place(entry.Voice, entry.Beats));
            firstBefore?.Restore();
            track.Staves.Remove(added);
            AddVoiceCommand.Finish(firstBars);
        }

        if (takenOut is not null)
        {
            mergedInto?.Restore();
            addedChords.ForEach(id => track.Staves[0].Chords!.Delete(id));
            RestorePedals();
            track.AddStaff(takenOut);
            AddVoiceCommand.Finish(firstBars);
        }

        Forget();
    }

    private void Forget()
    {
        takenOut = null;
        mergedInto = null;
        added = null;
        firstBefore = null;
        voiceBeats = [];
        firstBars = [];
        addedChords.Clear();
        pedalsBefore = [];
        barsWithLostMarks.Clear();
    }

    private string Check(Score score)
    {
        string problem = TrackLayout.CheckPitched(score, trackIndex);
        if (problem.Length > 0)
        {
            return problem;
        }

        var track = score.Tracks[trackIndex];
        if (!IsKeyboard(track))
        {
            return "Only a keyboard track (piano, organ or synth keys) can have two staves.";
        }

        if (!isDouble && track.Staves.Count == 1)
        {
            return "The track has one staff already.";
        }

        bool isOutside = splitPitch < MusicLimits.LowestMidiNumber || splitPitch > MusicLimits.HighestMidiNumber;
        return isDouble && isOutside
            ? $"Choose a split pitch between {NoteNames.ToName(MusicLimits.LowestMidiNumber)} and {NoteNames.ToName(MusicLimits.HighestMidiNumber)}."
            : "";
    }

    /// <summary>The second staff's notes go into the first staff's beats, and the second staff leaves the track. "" or why it cannot (the two staves no longer have the same beats).</summary>
    private string Merge(Track track)
    {
        var first = track.Staves[0];
        var second = track.Staves[1];
        var pairs = new List<(Beat Target, Beat Source)>();
        for (int barIndex = 0; barIndex < first.Bars.Count; barIndex++)
        {
            string problem = PairBeats(first.Bars[barIndex], second.Bars[barIndex], pairs);
            if (problem.Length > 0)
            {
                return problem;
            }
        }

        firstBars = [.. first.Bars];
        // Every upper beat can get notes or marks, so all of them are saved for Undo.
        mergedInto = BeatSnapshot.Take(pairs.Select(pair => pair.Target));
        var ids = new IdSource(track.Score);
        foreach (var (target, source) in pairs)
        {
            GiveMarks(source, target);
        }

        var wholeRestBars = pairs.Where(pair => pair.Target.IsFullBarRest && pair.Source.Notes.Count > 0).Select(pair => pair.Target.Voice.Bar).ToList();
        foreach (var (target, source) in pairs.Where(pair => pair.Source.Notes.Count > 0))
        {
            // The copy's notes move over; the second staff itself is never changed, so undo can put it back as it was.
            NoteCommand.MoveNotes(BeatSnapshot.Copy(source), target);
            NoteCommand.NumberNotes(target);
            NoteCommand.RenumberCopiedNotes([target], ids);
        }

        // Every bar, not only those that get a pedal: alphaTab goes on with a pedal that stays down in the bars after it.
        pedalsBefore = [.. firstBars.Select(bar => (bar, bar.SustainPedals.ToList()))];
        for (int barIndex = 0; barIndex < first.Bars.Count; barIndex++)
        {
            MovePedals(second.Bars[barIndex], first.Bars[barIndex]);
        }

        takenOut = second;
        track.Staves.Remove(second);
        AddVoiceCommand.Finish(firstBars);
        // Only where a whole-bar rest took notes: another odd bar was so before and is no reason to refuse.
        string barProblem = BarRules.Check(wholeRestBars, mergedInto.PickupTicks);
        if (barProblem.Length > 0)
        {
            Undo(track.Score);
        }

        return barProblem;
    }

    /// <summary>Gives the upper beat the marks of the lower one that it does not have itself; the bars where a mark cannot move are noted.</summary>
    private void GiveMarks(Beat source, Beat target)
    {
        bool isRest = target.Notes.Count == 0;
        bool isLoudnessLost = !isRest && source.Notes.Count > 0 && source.Dynamics != target.Dynamics;
        if (isLoudnessLost || JoinedBeatMarks.Differ(source, target))
        {
            barsWithLostMarks.Add((int)target.Voice.Bar.Index + 1);
        }

        bool takesChordName = !string.IsNullOrEmpty(source.ChordId) && string.IsNullOrEmpty(target.ChordId);
        JoinedBeatMarks.Give(source, target);
        if (takesChordName)
        {
            GiveChordEntry(source, target);
        }

        if (isRest)
        {
            target.Dynamics = source.Dynamics;
        }
    }

    /// <summary>A chord name points into its staff's chord list, so the upper staff needs the entry too.</summary>
    private void GiveChordEntry(Beat source, Beat target)
    {
        var upper = target.Voice.Bar.Staff;
        if (source.Chord is not { } chord)
        {
            return;
        }

        string id = source.ChordId!;
        if (upper.Chords is not null && upper.HasChord(id))
        {
            if (upper.GetChord(id)!.Name == chord.Name)
            {
                return;
            }

            // The upper staff uses this id for another chord.
            id = $"{id}-lower";
            target.ChordId = id;
            if (upper.HasChord(id))
            {
                return;
            }
        }

        upper.AddChord(id, DuplicateTrackCommand.CopyChord(chord));
        addedChords.Add(id);
    }

    private void MovePedals(Bar lower, Bar upper)
    {
        if (lower.SustainPedals.Count == 0)
        {
            return;
        }

        if (upper.SustainPedals.Count > 0)
        {
            bool isSame = upper.SustainPedals.Select(pedal => (pedal.PedalType, pedal.RatioPosition))
                .SequenceEqual(lower.SustainPedals.Select(pedal => (pedal.PedalType, pedal.RatioPosition)));
            if (!isSame)
            {
                barsWithLostMarks.Add((int)upper.Index + 1);
            }

            return;
        }

        foreach (var pedal in lower.SustainPedals)
        {
            upper.SustainPedals.Add(new SustainPedalMarker { Bar = upper, PedalType = pedal.PedalType, RatioPosition = pedal.RatioPosition });
        }
    }

    private void RestorePedals()
    {
        foreach (var (bar, pedals) in pedalsBefore)
        {
            bar.SustainPedals.Clear();
            pedals.ForEach(bar.SustainPedals.Add);
        }
    }

    /// <summary>Lines up the beats of the two bars voice by voice; "" or the sentence for the first bar where they differ.</summary>
    private static string PairBeats(Bar first, Bar second, List<(Beat Target, Beat Source)> pairs)
    {
        string differs = $"Bar {first.Index + 1} has other beats in the two staves, so they cannot be put in one staff.";
        for (int voiceIndex = 0; voiceIndex < second.Voices.Count; voiceIndex++)
        {
            var upper = voiceIndex < first.Voices.Count ? first.Voices[voiceIndex] : null;
            var lower = second.Voices[voiceIndex];
            if (upper is null && lower.IsEmpty)
            {
                continue;
            }

            if (upper is null || upper.Beats.Count != lower.Beats.Count)
            {
                return differs;
            }

            for (int beatIndex = 0; beatIndex < lower.Beats.Count; beatIndex++)
            {
                var (top, bottom) = (upper.Beats[beatIndex], lower.Beats[beatIndex]);
                bool sameTime = Math.Round(top.DisplayStart) == Math.Round(bottom.DisplayStart) && Math.Round(top.DisplayDuration) == Math.Round(bottom.DisplayDuration);
                if (!sameTime)
                {
                    return differs;
                }

                pairs.Add((top, bottom));
            }
        }

        return "";
    }

    /// <summary>Makes the second staff as a copy of the first with a bass clef, then each staff keeps its side of the split pitch.</summary>
    private void Split(Score score, Track track)
    {
        var first = track.Staves[0];
        firstBars = [.. first.Bars];
        voiceBeats = [.. firstBars.SelectMany(bar => bar.Voices).Select(voice => (voice, VoiceSlots.Beats(voice)))];
        firstBefore = BeatSnapshot.Take(voiceBeats.SelectMany(entry => entry.Beats).Where(beat => beat.Notes.Count > 0));

        var second = new Staff
        {
            ShowTablature = false,
            ShowStandardNotation = true,
            TranspositionPitch = first.TranspositionPitch,
            DisplayTranspositionPitch = first.DisplayTranspositionPitch,
        };
        track.AddStaff(second);
        TrackLayout.AddBars(score, second, InstrumentFamily.Bass);
        var copies = DuplicateTrackCommand.CopyMusic(score, first, second);
        copies.ForEach(DuplicateTrackCommand.RemoveBeatWords);
        NoteCommand.RenumberCopiedNotes(copies, new IdSource(score));
        foreach (var bar in second.Bars)
        {
            bar.Clef = Clef.F4;
            bar.ClefOttava = Ottavia.Regular;
        }

        BarRules.Finish(second.Bars);
        NoteCommand.RefreshBars(second.Bars);
        added = second;

        TrackSplitting.KeepNotes(first, sounds => sounds >= splitPitch);
        TrackSplitting.KeepNotes(second, sounds => sounds < splitPitch);
    }
}
