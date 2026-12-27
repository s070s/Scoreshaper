using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Puts a recorded take (<see cref="RollTake"/>) into one voice of the active track as ONE undo step (FR-N18, FR-N23, BR-GH21). The notes already in the
/// recorded time (the take's start up to its end) are replaced (BR-GH22). Every note is written where the grid rounding put it; its exact start, length and
/// velocity are kept as <see cref="NotePerformance"/> values (FR-N32), so playback and MIDI export use the exact take while a Guitar Pro save rounds them with
/// the one existing warning. The written notes, the tied chains over bar lines, the empty bars added at the end of a take that runs past the song and the
/// strings of a guitar or bass (the fret choice, FR-N19, BR-GH19) all come from <see cref="RollChangeCommand"/>; a note that no string can play refuses the
/// whole take, as it does for any note of the roll. On a drum track a key is the General MIDI drum sound of a row of the roll (BR-GH20); keys without a row
/// are left out and <see cref="Notice"/> says so. A note the bar's triplet-feel sign moves gets that much less timing of its own, so it sounds as played. On a keyboard track the sustain pedal of the take is written as the roll's own pedal marks; the other
/// tracks keep no pedal. The take replaces the old pedal of the recorded time too, unless it has no press and another voice
/// of the staff has notes there. A take without notes is refused, so it leaves no undo step.
/// </summary>
public sealed class RollRecordTakeCommand(
    int trackIndex, int staffIndex, int voiceIndex, RollTake take, int gridStepTicks = 0, GridTuplet tripletGrid = default) : IEditCommand
{
    private const string EmptyTake = "Nothing was played, so the song stays as it is.";
    private const string NoDrumRow = "None of the keys played is a drum of this track.";
    private const string NoSuchTrack = "There is no such track in this song.";

    // The model finds notes by their sound: this far around a stretch is looked at for notes written inside it.
    private const long LookAroundTicks = 3840;

    private const int MostKeysNamed = 5;

    private RollChangeCommand? notes;
    private readonly List<SustainPedalCommand> pedals = [];
    private readonly PerformanceChanges swung = new();

    public string Description => "Record a take";

    /// <summary>The track the take is written into.</summary>
    public int TrackIndex => trackIndex;

    /// <summary>The take the command writes.</summary>
    public RollTake Take => take;

    /// <summary>The command for the track at <paramref name="newTrackIndex"/> and <paramref name="newTake"/>: the track or the bars moved while the take ran.</summary>
    public RollRecordTakeCommand For(int newTrackIndex, RollTake newTake) => new(newTrackIndex, staffIndex, voiceIndex, newTake, gridStepTicks, tripletGrid);

    /// <summary>The same take, or <paramref name="newTake"/>, written into another place on the same grid.</summary>
    public RollRecordTakeCommand MovedTo(RollRecordingTarget place, RollTake newTake) =>
        new(place.TrackIndex, place.StaffIndex, place.VoiceIndex, newTake, gridStepTicks, tripletGrid);

    /// <summary>Valid after Apply: "" or one line about what the take could not keep (techniques of replaced notes, keys without a drum, a pedal on a track without one).</summary>
    public string Notice { get; private set; } = "";

    /// <summary>Valid after Apply: how many notes of the take were written (a drum track leaves out keys that are no drum of it).</summary>
    public int WrittenCount { get; private set; }

    /// <summary>Valid after Apply: what the status line says of the written take, then the <see cref="Notice"/>.</summary>
    public string Summary => string.Join(" ", new[] { $"Recorded {(WrittenCount == 1 ? "1 note" : $"{WrittenCount} notes")}.", Notice }.Where(text => text.Length > 0));

    public EditResult Apply(Score score)
    {
        notes = null;
        pedals.Clear();
        swung.Clear();
        Notice = "";
        var staff = score.Tracks.ElementAtOrDefault(trackIndex)?.Staves.ElementAtOrDefault(staffIndex);
        if (staff is null)
        {
            return EditResult.Refused(NoSuchTrack);
        }

        if (take.Notes.Count == 0)
        {
            return EditResult.Refused(EmptyTake);
        }

        var model = RollModel.Build(score, trackIndex, staffIndex, voiceIndex);
        var playable = PlayableNotes(staff, model, out var leftOut);
        if (playable.Count == 0)
        {
            return EditResult.Refused(NoDrumRow);
        }

        var changes = playable.Select(note => ChangeOf(note, RollDrumRows.IsDrumView(staff))).ToList();
        var command = new RollChangeCommand(trackIndex, staffIndex, voiceIndex, RemovalsIn(model, changes), changes, Description, gridStepTicks, tripletGrid, addsBarsAtEnd: true);
        var result = command.Apply(score);
        if (!result.Success)
        {
            return result;
        }

        notes = command;
        WrittenCount = playable.Count;
        TakeOffSignDelays(score, playable);
        var changedBars = result.ChangedBars.ToHashSet();
        string pedalNotice = WritePedals(score, staff, changedBars);
        Notice = string.Join(" ", new[] { command.Notice, DrumNotice(leftOut), pedalNotice }.Where(text => text.Length > 0));
        return EditResult.Done([.. changedBars.Order()]);
    }

    public void Undo(Score score)
    {
        // The pedals were written after the notes (and the bars they may have added), so they go first.
        for (int index = pedals.Count - 1; index >= 0; index--)
        {
            pedals[index].Undo(score);
        }

        pedals.Clear();
        swung.Undo();
        swung.Clear();
        notes?.Undo(score);
        notes = null;
    }

    // ----- Notes -----

    /// <summary>The notes of the take the track can hold: on a drum track only the keys that are a row of the roll (BR-GH20).</summary>
    private List<RecordedNote> PlayableNotes(Staff staff, RollModel model, out List<int> leftOutKeys)
    {
        leftOutKeys = [];
        if (!RollDrumRows.IsDrumView(staff))
        {
            return [.. take.Notes];
        }

        var rows = RollDrumRows.Build(staff, model);
        var onRows = take.Notes.Where(note => rows.SlotOf(note.Pitch) is not null).ToList();
        leftOutKeys = [.. take.Notes.Where(note => rows.SlotOf(note.Pitch) is null).Select(note => note.Pitch)];
        return onRows;
    }

    /// <summary>The note as the roll writes it: exact start, length and velocity for playback, the rounded values for the score.</summary>
    private RollNoteChange ChangeOf(RecordedNote note, bool isDrum)
    {
        int velocity = Math.Clamp(note.Velocity, NotePerformance.MinVelocity, NotePerformance.MaxVelocity);

        // A drum hit is one grid step long (BR-GC17); how long the key was held means nothing for a drum.
        if (isDrum)
        {
            int hitTicks = gridStepTicks > 0 ? gridStepTicks : Math.Max(note.WrittenLengthTicks, 1);
            return new RollNoteChange(note.ExactStartTick, hitTicks, hitTicks, note.Pitch, Velocity: velocity, WrittenStart: note.WrittenStartTick);
        }

        return new RollNoteChange(
            note.ExactStartTick, note.WrittenLengthTicks, note.ExactLengthTicks, note.Pitch, Velocity: velocity, WrittenStart: note.WrittenStartTick)
        {
            PlayedEndTick = note.ExactStartTick + note.TidiedTicks + note.ExactLengthTicks,
        };
    }

    /// <summary>
    /// A triplet-feel sign plays the second note of a pair later (or earlier) than it is written. The take was played along with that, so the delay comes off
    /// the note's own timing; only the written bar shows which beats make a pair. Light tidying snaps to the swung place, where such a note is heard.
    /// </summary>
    private void TakeOffSignDelays(Score score, List<RecordedNote> played)
    {
        if (score.MasterBars.All(bar => bar.TripletFeel == TripletFeel.NoTripletFeel))
        {
            return;
        }

        var written = RollKeyEdits.EditedNotes(RollModel.Build(score, trackIndex, staffIndex, voiceIndex)).ToLookup(note => (note.WrittenStart, note.Pitch), note => note.Item);
        foreach (var taken in played)
        {
            var items = written[(taken.WrittenStartTick, taken.Pitch)].ToList();
            if (VelocityNotes.Collect(score, items, out var found).Length == 0)
            {
                found.ForEach(note => TakeOffSignDelay(note, taken));
            }
        }
    }

    private void TakeOffSignDelay(Note note, RecordedNote taken)
    {
        var sign = note.Beat.Voice.Bar.MasterBar.TripletFeel;
        if (sign == TripletFeel.NoTripletFeel)
        {
            return;
        }

        var (unitTicks, delay) = SwingCommand.PlayOf(sign);
        if (!SwingCommand.MovedBySign(note.Beat.Voice, unitTicks).Contains(note.Beat))
        {
            return;
        }

        long playedStart = taken.ExactStartTick + taken.TidiedTicks;
        int fromSwungPlace = (int)(playedStart - (taken.WrittenStartTick + delay));
        int offset = Math.Abs(fromSwungPlace) <= take.TidyReachTicks ? 0 : fromSwungPlace;
        swung.Write(note, (NotePerformances.Get(note) ?? new NotePerformance()) with { OffsetTicks = offset });
    }

    /// <summary>
    /// The notes of the edited voice that are written in the recorded time, however early or late they sound: the take replaces them (BR-GH22). A new note
    /// rounded to a place just outside that time also replaces the old note of its pitch there. A tie chain is addressed by its first note.
    /// </summary>
    private List<SelectedItem> RemovalsIn(RollModel model, IReadOnlyList<RollNoteChange> changes)
    {
        // A take over a repeat played its bars out of written order: it replaces the notes of the stretches it played, not of the ticks between its ends.
        var spans = take.PlayedSpans ?? [new RollTickSpan(take.StartTick, take.EndTick)];
        var recordedOver = spans.SelectMany(span => NotesAround(model, span.FromTick, span.UntilTick)
            .Where(note => note.WrittenStart >= span.FromTick && note.WrittenStart < span.UntilTick));
        var met = changes.SelectMany(change => NotesAround(model, change.WrittenStart!.Value, change.WrittenStart.Value)
            .Where(note => note.WrittenStart == change.WrittenStart && note.Pitch == change.Pitch));
        return [.. recordedOver.Concat(met).Select(note => note.Item).Distinct()];
    }

    private static IEnumerable<RollNote> NotesAround(RollModel model, long fromTick, long untilTick) =>
        model.NotesIn(fromTick - LookAroundTicks, untilTick + LookAroundTicks, 0, RollViewport.MaxPitch).Where(note => !note.IsFaint);

    /// <summary>How many hits were left out, and the numbers the kit sent for them (the first five), so the person can set the kit or the track up.</summary>
    private static string DrumNotice(List<int> leftOutKeys)
    {
        if (leftOutKeys.Count == 0)
        {
            return "";
        }

        var keys = leftOutKeys.Distinct().Order().ToList();
        string hits = leftOutKeys.Count == 1 ? "hit was" : "hits were";
        string word = keys.Count == 1 ? "key" : "keys";
        return $"{leftOutKeys.Count} {hits} left out: this track has no drum for MIDI {word} {string.Join(", ", keys.Take(MostKeysNamed))}.";
    }

    // ----- Sustain pedal -----

    /// <summary>
    /// Takes the old pedal out of the recorded time and writes the pedal stretches of the take as the roll's pedal marks (keyboard tracks only); returns
    /// the notice for pedals that were dropped.
    /// </summary>
    private string WritePedals(Score score, Staff staff, HashSet<int> changedBars)
    {
        if (!RollSustainPedals.IsKeyboard(staff.Track))
        {
            return take.Pedals.Count == 0 ? "" : "The sustain pedal of the take was not kept: only keyboard tracks have a pedal.";
        }

        var time = RollTimeMap.From(score);
        var spans = take.PlayedSpans ?? [new RollTickSpan(take.StartTick, take.EndTick)];
        // The pedal marks belong to the whole staff: a take without a press keeps them for the notes of another voice.
        if (take.Pedals.Count > 0 || !spans.Any(span => HasNoteOfAnotherVoice(staff, time, span)))
        {
            foreach (var span in spans)
            {
                ClearPedal(score, span, changedBars);
            }
        }

        foreach (var pedal in take.Pedals)
        {
            WritePedal(score, Math.Max(pedal.StartTick, 0), Math.Min(pedal.StartTick + pedal.LengthTicks, time.SongEnd), changedBars);
        }

        return "";
    }

    private bool HasNoteOfAnotherVoice(Staff staff, RollTimeMap time, RollTickSpan span) =>
        staff.Bars.SelectMany(bar => bar.Voices.Where((_, index) => index != voiceIndex))
            .SelectMany(voice => voice.Beats)
            .Where(beat => beat.Notes.Count > 0)
            .Select(beat => time.BarStart((int)beat.Voice.Bar.Index) + (long)Math.Round(beat.DisplayStart))
            .Any(start => start >= span.FromTick && start < span.UntilTick);

    /// <summary>Lifts the pedal for the stretch: an old press that began before it is cut at its start, one that goes on after it begins again at its end.</summary>
    private void ClearPedal(Score score, RollTickSpan span, HashSet<int> changedBars)
    {
        var time = RollTimeMap.From(score);
        var overlapping = RollSustainPedals.SpansOf(score, trackIndex, staffIndex, time)
            .Where(old => old.Start < span.UntilTick && old.EndOrSongEnd(time.SongEnd) > span.FromTick).ToList();
        if (overlapping.Count == 0)
        {
            return;
        }

        RunPedal(score, new SustainPedalCommand(trackIndex, staffIndex, span.FromTick, span.UntilTick, isOn: false), changedBars);
        WritePedal(score, overlapping[0].Start, span.FromTick, changedBars);
        WritePedal(score, span.UntilTick, overlapping[^1].EndOrSongEnd(time.SongEnd), changedBars);
    }

    /// <summary>One press from start to end, not joined with one that only touches it; nothing when the stretch has no time.</summary>
    private void WritePedal(Score score, long start, long end, HashSet<int> changedBars)
    {
        if (end > start)
        {
            RunPedal(score, new SustainPedalCommand(trackIndex, staffIndex, start, end, isOn: true, joinsTouching: false), changedBars);
        }
    }

    private void RunPedal(Score score, SustainPedalCommand command, HashSet<int> changedBars)
    {
        var result = command.Apply(score);
        if (!result.Success)
        {
            return;
        }

        pedals.Add(command);
        changedBars.UnionWith(result.ChangedBars);
    }
}
