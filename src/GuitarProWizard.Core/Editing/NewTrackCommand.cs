using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// New track from the selection: for each selected track, a new track is added at the end of the song with the same sound, the same strings (tuning and
/// capo) and the same bars (time signatures, keys and clefs; the bar lines are the song's own), and the selected notes are copied into it at the same
/// places. In the bars from the first to the last selected one, every beat keeps its length (tuplets and dots too): a selected beat gets copies of its
/// selected notes (with the notes' strings, frets and MIDI values), any other beat becomes a plain rest of the same length that keeps its changes of sound, volume and pan. The other bars are whole-bar rests. Ties are not
/// copied: a copied note starts a new sound. Pitch, string and fret never change, so no note can be left out. A drum track gives a new drum track with
/// the same kit. Refused: a second voice or staff, nothing selected, no free MIDI channel. Undo takes the added tracks out.
/// </summary>
public sealed class NewTrackCommand(IReadOnlyList<SelectedItem> items) : IEditCommand
{
    private const string CopyWord = " copy";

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
        foreach (var trackItems in items.GroupBy(item => item.Position.Track).OrderBy(group => group.Key))
        {
            var result = CopyTrack(score, trackItems.Key, trackItems.ToList());
            if (!result.Success)
            {
                Undo(score);
                return result;
            }

            changedBars.UnionWith(result.ChangedBars);
        }

        return EditResult.Done([.. changedBars]);
    }

    public void Undo(Score score)
    {
        foreach (var command in Enumerable.Reverse(added))
        {
            command.Undo(score);
        }

        added.Clear();
    }

    private EditResult CopyTrack(Score score, int trackIndex, List<SelectedItem> trackItems)
    {
        var source = score.Tracks.ElementAtOrDefault(trackIndex);
        if (source is null || trackItems.Any(item => Selection.Find(score, item.Position) is null))
        {
            return EditResult.Refused("A selected beat is no longer in the song.");
        }

        if (trackItems.Any(item => item.Position.Staff != 0 || item.Position.Voice != 0))
        {
            return EditResult.Refused("Only the first voice of a track can be copied to a new track.");
        }

        int program = (int)source.PlaybackInfo.Program;
        bool isDrums = source.Staves[0].IsPercussion;
        var add = new AddTrackCommand(isDrums ? InstrumentFamily.Drums : InstrumentFamilies.OfProgram(program), program, source.Name + CopyWord);
        var adding = add.Apply(score);
        if (!adding.Success)
        {
            return adding;
        }

        this.added.Add(add);
        var target = score.Tracks[^1].Staves[0];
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
        var copies = new List<Beat>();
        var bars = new List<Bar>();
        var ids = new IdSource(score).ScanNow(); // CopyBar clears the new track's rests, which the highest id may belong to
        // Grouped once: looking through all selected beats for each bar is slow when the whole song is selected.
        var itemsByBar = trackItems.ToLookup(item => item.Position.Bar);
        int lastBar = trackItems.Max(item => item.Position.Bar);
        var faults = BarFaults.Of(source.Staves[0].Bars);
        for (int barIndex = trackItems.Min(item => item.Position.Bar); barIndex <= lastBar; barIndex++)
        {
            faults.TakeOver(source.Staves[0].Bars[barIndex], target.Bars[barIndex]);
            bars.Add(target.Bars[barIndex]);
            CopyBar(source.Staves[0].Bars[barIndex], target.Bars[barIndex], itemsByBar[barIndex].ToList(), copies, ids);
        }

        NoteCommand.RenumberCopiedNotes(copies, ids);
        BarRules.Finish(bars);
        string problem = BarRules.Check(bars, before: faults);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        NoteCommand.RefreshBars(bars);
        return EditResult.Done(bars.Select(bar => (int)bar.Index).ToList());
    }

    /// <summary>The new staff plays and reads like the source staff: the same strings, capo and written pitch.</summary>
    private static void CopyStaff(Staff source, Staff target)
    {
        target.DisplayTranspositionPitch = source.DisplayTranspositionPitch;
        target.ShowTablature = source.ShowTablature;
        DuplicateTrackCommand.CopyStrings(source, target);
    }

    /// <summary>The bar of the new track gets the source bar's clef and key, and its first voice the source voice's beats, as copies or as rests.</summary>
    private static void CopyBar(Bar source, Bar target, List<SelectedItem> barItems, List<Beat> copies, IdSource ids)
    {
        target.Clef = source.Clef;
        var sourceVoice = source.Voices[0];
        if (sourceVoice.IsEmpty)
        {
            return;
        }

        var voice = target.Voices[0];
        voice.Beats.Clear();
        foreach (var beat in sourceVoice.Beats)
        {
            var place = barItems.Where(item => item.Position.Beat == beat.Index).ToList();
            var copy = place.Count == 0 ? RestFor(beat) : SelectedCopy(beat, place);
            copy.Voice = voice;
            copy.Id = ids.TakeBeatId();
            voice.Beats.Add(copy);
            copy.Index = voice.Beats.Count - 1;
            NoteCommand.NumberNotes(copy);
            copies.Add(copy);
        }

        // A grace note whose main note alone was selected has no note left.
        EmptyGraceBeats.Drop(voice.Beats);
    }

    /// <summary>A copy of the beat with its selected notes only.</summary>
    private static Beat SelectedCopy(Beat beat, List<SelectedItem> place)
    {
        var copy = BeatSnapshot.Copy(beat);
        var kept = beat.Notes.Where(note => place.Any(item => item.IsWholeBeat || item.NoteKey == Selection.NoteKey(note))).ToList();
        for (int index = copy.Notes.Count - 1; index >= 0; index--)
        {
            if (!kept.Contains(beat.Notes[index]))
            {
                copy.RemoveNote(copy.Notes[index]);
            }
        }

        foreach (var note in copy.Notes)
        {
            note.IsTieDestination = false;
            note.TieOrigin = null;
            note.TieDestination = null;
        }

        copy.ChordId = null; // a chord diagram belongs to the track it was written in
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
