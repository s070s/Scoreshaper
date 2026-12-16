using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Gives a keyboard track one staff or two (piano style). Two staves: a second staff with a bass clef is made, the notes from the split pitch up (middle C by default)
/// stay in the first staff and the notes below it go to the second; each staff keeps a rest where its notes left, so both staves have the same beats and every note keeps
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
        var withNotes = pairs.Where(pair => pair.Source.Notes.Count > 0).ToList();
        mergedInto = BeatSnapshot.Take(withNotes.Select(pair => pair.Target));
        foreach (var (target, source) in withNotes)
        {
            // The copy's notes move over; the second staff itself is never changed, so undo can put it back as it was.
            var copy = BeatSnapshot.Copy(source);
            foreach (var note in copy.Notes.ToList())
            {
                copy.RemoveNote(note);
                target.AddNote(note);
            }

            NoteCommand.NumberNotes(target);
            NoteCommand.RenumberCopiedNotes([target]);
        }

        takenOut = second;
        track.Staves.Remove(second);
        AddVoiceCommand.Finish(firstBars);
        return "";
    }

    /// <summary>Lines up the beats of the two bars voice by voice; "" or the sentence for the first bar where they differ.</summary>
    private static string PairBeats(Bar first, Bar second, List<(Beat Target, Beat Source)> pairs)
    {
        string differs = $"Bar {first.Index + 1} has other beats in the two staves, so they cannot be put in one staff.";
        for (int voiceIndex = 0; voiceIndex < second.Voices.Count; voiceIndex++)
        {
            var upper = voiceIndex < first.Voices.Count ? first.Voices[voiceIndex] : null;
            var lower = second.Voices[voiceIndex];
            if (upper is null || upper.Beats.Count != lower.Beats.Count)
            {
                return lower.IsEmpty && upper is null ? "" : differs;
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
        var allBars = Building.ScoreFacts.AllBars(score).ToList();
        double firstBarId = allBars.Select(bar => bar.Id).DefaultIfEmpty(-1).Max() + 1;
        double firstVoiceId = allBars.SelectMany(bar => bar.Voices).Select(voice => voice.Id).DefaultIfEmpty(-1).Max() + 1;
        for (int barIndex = 0; barIndex < first.Bars.Count; barIndex++)
        {
            second.AddBar(TrackLayout.NewBar(score, barIndex, InstrumentFamily.Bass, firstBarId + barIndex, firstVoiceId + barIndex));
        }

        var copies = DuplicateTrackCommand.CopyMusic(score, first, second);
        NoteCommand.RenumberCopiedNotes(copies);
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
