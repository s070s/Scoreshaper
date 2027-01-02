using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// New track from the selection: for each selected track, a new track is added at the end of the song with the same sound, the same strings (tuning and
/// capo) and the same bars (time signatures, keys and clefs; the bar lines are the song's own), and the selected notes are copied into it at the same
/// places. In the bars from the first to the last selected one, every beat keeps its length (tuplets and dots too): a selected beat gets copies of its
/// selected notes (with the notes' strings, frets and MIDI values), any other beat becomes a plain rest of the same length that keeps its changes of sound, volume and pan. A beat with all its notes copied keeps its chord name and box. The other bars are whole-bar rests. A tie is
/// kept when both of its notes are copied; a note held from one that is not copied starts a new sound, and a hammer-on or slide to a note
/// that is not copied is dropped (the message counts them). Pitch, string and fret never change, so no note can be left out. A drum track gives a new drum track with
/// the same kit. Refused: a second voice or staff, nothing selected, no free MIDI channel. Undo takes the added tracks out.
/// </summary>
public sealed class NewTrackCommand(IReadOnlyList<SelectedItem> items) : IEditCommand
{
    private const string CopyWord = " copy";

    private static readonly AutomationType[] SoundTypes = [AutomationType.Instrument, AutomationType.Bank, AutomationType.Volume, AutomationType.Balance];

    private readonly List<AddTrackCommand> added = [];

    public string Description => "New track from selection";

    public EditResult Apply(Score score)
    {
        added.Clear();
        if (items.Count == 0)
        {
            return EditResult.Refused("Select notes or rests first.");
        }

        var changedBars = new SortedSet<int>();
        int droppedJoins = 0;
        foreach (var trackItems in items.GroupBy(item => item.Position.Track).OrderBy(group => group.Key))
        {
            var result = CopyTrack(score, trackItems.Key, trackItems.ToList(), ref droppedJoins);
            if (!result.Success)
            {
                Undo(score);
                return result;
            }

            changedBars.UnionWith(result.ChangedBars);
        }

        return EditResult.Done([.. changedBars]) with { Message = LooseJoins.Sentence(droppedJoins) };
    }

    /// <summary>A hammer-on, pull-off or slide that leads from a copied note to one that stays behind.</summary>
    internal static bool LeadsOutOf(Note note, HashSet<Note> copied) => LooseJoins.TargetOf(note) is { } target && !copied.Contains(target);

    /// <summary>A part of the note's tie that comes after it stays behind.</summary>
    internal static bool IsHeldOutOf(Note note, HashSet<Note> copied)
    {
        for (var held = note.TieDestination; held is not null; held = held.TieDestination)
        {
            if (!copied.Contains(held))
            {
                return true;
            }
        }

        return false;
    }

    public void Undo(Score score)
    {
        foreach (var command in Enumerable.Reverse(added))
        {
            command.Undo(score);
        }

        added.Clear();
    }

    private EditResult CopyTrack(Score score, int trackIndex, List<SelectedItem> trackItems, ref int droppedJoins)
    {
        var source = score.Tracks.ElementAtOrDefault(trackIndex);
        if (source is null || trackItems.Any(item => Selection.Find(score, item.Position) is null))
        {
            return EditResult.Refused("A selected beat is no longer in the song.");
        }

        if (trackItems.Any(item => item.Position.Staff != 0))
        {
            return EditResult.Refused("New track copies only the upper staff of a track. Select notes of the upper staff only.");
        }

        if (trackItems.Any(item => item.Position.Voice != 0))
        {
            return EditResult.Refused("Only the first voice of a track can be copied to a new track.");
        }

        int firstBar = trackItems.Min(item => item.Position.Bar);
        var marks = SoundMarks(source);
        var soundsInForce = marks.Where(mark => mark.Beat.Voice.Bar.Index < firstBar)
            .GroupBy(mark => mark.Change.Type).ToDictionary(kind => kind.Key, kind => kind.Last().Change.Value);
        int program = soundsInForce.Remove(AutomationType.Instrument, out double sound) ? (int)sound : SetInstrumentCommand.StartingSound(source);
        bool isDrums = source.Staves[0].IsPercussion;
        var add = new AddTrackCommand(isDrums ? InstrumentFamily.Drums : InstrumentFamilies.OfProgram(program), program, AddTrackChoices.FreeName(score, source.Name + CopyWord));
        var adding = add.Apply(score);
        if (!adding.Success)
        {
            return adding;
        }

        this.added.Add(add);
        var target = score.Tracks[^1].Staves[0];
        target.Track.PlaybackInfo.Volume = source.PlaybackInfo.Volume;
        target.Track.PlaybackInfo.Balance = source.PlaybackInfo.Balance;
        if (isDrums)
        {
            // The copied hits point into the source's drum kit, so the new track gets the same kit.
            target.Track.PercussionArticulations.Clear();
            foreach (var articulation in source.PercussionArticulations)
            {
                target.Track.PercussionArticulations.Add(articulation);
            }
        }

        CopyStaff(source.Staves[0], target);
        // Every bar, not only the selected ones: a clef holds on until the next one.
        foreach (var (from, to) in source.Staves[0].Bars.Zip(target.Bars))
        {
            DuplicateTrackCommand.CopyClef(from, to);
        }

        var copies = new List<Beat>();
        var bars = new List<Bar>();
        var ids = new IdSource(score).ScanNow(); // CopyBar clears the new track's rests, which the highest id may belong to
        // Grouped once: looking through all selected beats for each bar is slow when the whole song is selected.
        var itemsByBar = trackItems.ToLookup(item => item.Position.Bar);
        int lastBar = trackItems.Max(item => item.Position.Bar);
        var faults = BarFaults.Of(source.Staves[0].Bars);
        // All chosen notes are read first: a hammer-on or slide may lead into a later bar.
        var chosen = trackItems.GroupBy(item => item.Position)
            .SelectMany(place => ChosenNotes(Selection.Find(score, place.Key)!, [.. place]))
            .ToHashSet();
        droppedJoins += chosen.Count(note => LeadsOutOf(note, chosen));
        for (int barIndex = firstBar; barIndex <= lastBar; barIndex++)
        {
            faults.TakeOver(source.Staves[0].Bars[barIndex], target.Bars[barIndex]);
            bars.Add(target.Bars[barIndex]);
            CopyBar(source.Staves[0].Bars[barIndex], target.Bars[barIndex], itemsByBar[barIndex].ToList(), chosen, copies, ids);
        }

        NoteCommand.RenumberCopiedNotes(copies, ids);
        BarRules.Finish(bars);
        string problem = BarRules.Check(bars, before: faults);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        // After the finish, which gives the new beats their times.
        CarryOtherVoices(marks, target, firstBar, lastBar);
        // A volume or pan changed before the selection is still in force there, unless a change of the first bar took its place.
        SoundCarrier.CarryIntoBar(target.Track, firstBar, startsAfterGap: true, soundsInForce, []);
        NoteCommand.RefreshBars(bars);
        return EditResult.Done(bars.Select(bar => (int)bar.Index).ToList());
    }

    /// <summary>The sound, volume and pan changes of the track that are heard, of every staff and voice, in order of time.</summary>
    private static List<(Beat Beat, Automation Change)> SoundMarks(Track track) =>
        [.. track.Staves.SelectMany(staff => staff.Bars)
            .SelectMany(bar => bar.Voices.Where(voice => !voice.IsEmpty || SoundPlace.HeardBeat(bar)?.Voice == voice))
            .SelectMany(voice => voice.Beats)
            .SelectMany(beat => beat.Automations.Where(change => SoundTypes.Contains(change.Type) && !SoundCarrier.IsEmptyInstrumentChange(change))
                .Select(change => (Beat: beat, Change: change)))
            .OrderBy(mark => mark.Beat.Voice.Bar.Index).ThenBy(mark => mark.Beat.PlaybackStart)];

    /// <summary>
    /// The new track has the first voice of the first staff only, so the changes of the other voices and staves go to its beats: each to the first beat
    /// that starts at its time or later, as the notes that started before it keep the old sound. A change of the first voice itself is there already.
    /// </summary>
    private static void CarryOtherVoices(List<(Beat Beat, Automation Change)> marks, Staff target, int firstBar, int lastBar)
    {
        var carried = new HashSet<Automation>();
        var others = marks.Where(mark => mark.Beat.Voice.Index > 0 || mark.Beat.Voice.Bar.Staff.Index > 0);
        foreach (var (source, change) in others)
        {
            int barIndex = (int)source.Voice.Bar.Index;
            if (barIndex < firstBar || barIndex > lastBar)
            {
                continue;
            }

            var beat = target.Bars[barIndex].Voices[0].Beats.FirstOrDefault(other => other.PlaybackStart >= source.PlaybackStart)
                ?? (barIndex < lastBar ? SoundPlace.HeardBeat(target.Bars[barIndex + 1]) : null);
            if (beat is not null)
            {
                Carry(beat, change, carried);
            }
        }
    }

    private static void Carry(Beat beat, Automation change, HashSet<Automation> carried)
    {
        var there = beat.Automations.FirstOrDefault(own => own.Type == change.Type);
        if (there is null)
        {
            var added = new Automation { Type = change.Type, Value = change.Value, RatioPosition = 0, IsLinear = false };
            beat.Automations.Add(added);
            carried.Add(added);
        }
        else if (carried.Contains(there))
        {
            there.Value = change.Value;
        }
    }

    /// <summary>The new staff plays and reads like the source staff: the same strings, capo and written pitch.</summary>
    private static void CopyStaff(Staff source, Staff target)
    {
        target.DisplayTranspositionPitch = source.DisplayTranspositionPitch;
        DuplicateTrackCommand.CopyShownStaves(source, target);
        DuplicateTrackCommand.CopyStrings(source, target);
    }

    /// <summary>The first voice of the new track's bar gets the source voice's beats, as copies or as rests.</summary>
    private static void CopyBar(Bar source, Bar target, List<SelectedItem> barItems, HashSet<Note> chosen, List<Beat> copies, IdSource ids)
    {
        // A bar with a percent sign has no notes of its own: the bar it plays is copied, whole when any part of it is selected.
        var played = SimileWriter.PlayedBar(source);
        bool isRepeat = played != source;
        var sourceVoice = played.Voices[0];
        if (sourceVoice.IsEmpty)
        {
            return;
        }

        var voice = target.Voices[0];
        voice.Beats.Clear();
        foreach (var beat in sourceVoice.Beats)
        {
            var place = barItems.Where(item => item.Position.Beat == beat.Index).ToList();
            Beat copy;
            if (isRepeat)
            {
                copy = barItems.Count == 0 ? RestFor(beat) : PlayedCopy(beat);
            }
            else
            {
                copy = place.Count == 0 ? RestFor(beat) : SelectedCopy(beat, place, chosen);
            }

            copy.Voice = voice;
            bool isSelected = isRepeat ? barItems.Count > 0 : place.Count > 0;
            if (isSelected)
            {
                CarryChord(beat, copy, target.Staff);
            }

            copy.Id = ids.TakeBeatId();
            voice.Beats.Add(copy);
            copy.Index = voice.Beats.Count - 1;
            NoteCommand.NumberNotes(copy);
            copies.Add(copy);
        }

        // A grace note whose main note alone was selected has no note left.
        EmptyGraceBeats.Drop(voice.Beats);
    }

    /// <summary>
    /// The chord name and box go into the new staff's list, once for equal chords. A beat of which only some notes are copied gets none: the name would no
    /// longer be true. The chords go with the track when it is undone.
    /// </summary>
    private static void CarryChord(Beat source, Beat copy, Staff target)
    {
        if (source.Chord is { } chord && copy.Notes.Count == source.Notes.Count)
        {
            copy.ChordId = PasteCommand.BoxIdFor(target, chord, []);
        }
    }

    /// <summary>A copy of a beat of a repeated bar with all its notes. A tie that came into that bar is not copied: the note starts a new sound.</summary>
    private static Beat PlayedCopy(Beat beat)
    {
        List<SelectedItem> whole = [new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null)];
        var notesOfBar = beat.Voice.Beats.SelectMany(other => other.Notes).ToHashSet();
        return SelectedCopy(beat, whole, notesOfBar);
    }

    private static List<Note> ChosenNotes(Beat beat, List<SelectedItem> place) =>
        [.. beat.Notes.Where(note => place.Any(item => item.IsWholeBeat || item.NoteKey == Selection.NoteKey(note)))];

    /// <summary>The note is held from a note that is copied too.</summary>
    private static bool IsHeldFrom(Note note, HashSet<Note> copied) => note.TieOrigin is { } origin && copied.Contains(origin);

    /// <summary>A copy of the beat with its selected notes only.</summary>
    private static Beat SelectedCopy(Beat beat, List<SelectedItem> place, HashSet<Note> chosen)
    {
        var copy = BeatSnapshot.Copy(beat);
        var kept = ChosenNotes(beat, place);
        for (int index = copy.Notes.Count - 1; index >= 0; index--)
        {
            if (!kept.Contains(beat.Notes[index]))
            {
                copy.RemoveNote(copy.Notes[index]);
            }
        }

        for (int index = 0; index < copy.Notes.Count; index++)
        {
            var note = copy.Notes[index];
            // The finish of the bars links a kept tie to the copy of the note before.
            note.IsTieDestination = IsHeldFrom(kept[index], chosen);
            note.TieOrigin = null;
            note.TieDestination = null;
        }

        // Before the bars are finished: alphaTab would join the mark to whatever note comes next on the string.
        for (int index = 0; index < copy.Notes.Count; index++)
        {
            if (LeadsOutOf(kept[index], chosen))
            {
                LooseJoins.Cut(copy.Notes[index]);
            }
        }

        // A held note whose beginning stays behind is struck in the new track.
        for (int index = 0; index < copy.Notes.Count; index++)
        {
            if (kept[index].IsTieDestination && !IsHeldFrom(kept[index], chosen))
            {
                HeldBend.Strike(copy.Notes[index], HeldBend.Read(kept[index]));
            }

            // The exact length stood for the whole tie.
            if (IsHeldOutOf(kept[index], chosen))
            {
                NoteLength.ForgetExactLength(copy.Notes[index]);
            }
        }

        copy.ChordId = null; // the id belongs to the chord list of the old staff (CarryChord)
        return copy;
    }

    /// <summary>
    /// A rest in the place of a beat that is not selected: the same length and loudness and its changes of sound, volume and pan; its text, lyrics, chord name
    /// and swell sign stay behind. A grace beat stays one, so it is dropped with the empty grace beats and hands its changes to the beat behind it.
    /// </summary>
    private static Beat RestFor(Beat beat)
    {
        var rest = new Beat
        {
            Duration = beat.Duration,
            Dots = beat.Dots,
            TupletNumerator = beat.TupletNumerator,
            TupletDenominator = beat.TupletDenominator,
            Dynamics = beat.Dynamics,
            GraceType = beat.GraceType,
            IsEmpty = beat.IsEmpty,
        };
        var changes = BeatSnapshot.Copy(beat).Automations
            .Where(change => change.Type is AutomationType.Instrument or AutomationType.Bank or AutomationType.Volume or AutomationType.Balance);
        foreach (var change in changes)
        {
            rest.Automations.Add(change);
        }

        return rest;
    }
}
