using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Tracks;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Gives a keyboard track one staff or two (piano style). Two staves: a second staff with a bass clef is made, the notes from the split pitch up (middle C by default)
/// stay in the first staff and the notes below it go to the second (chord names, text and lyrics stay with the first); each staff keeps a rest where its notes left, so both staves have the same beats (grace notes aside) and every note keeps
/// its time and pitch. Sound, volume and pan marks stay on the first staff only. One staff: the notes of the second staff go back into the first, which works while both staves still have the same beats (a staff that was
/// edited into other beats refuses with a sentence). A track that already has two staves and is asked for two again is merged and split again at the new pitch.
/// A staff with strings (every pitched track of a Guitar Pro file has them) becomes a staff of notes first: tab, strings and frets go, the pitches stay.
/// Refused, with nothing changed: two staves for a track that is not a keyboard track, a drum track, a pitch outside the MIDI range, a track that already has one staff when one is asked for.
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
    private List<(Voice Voice, List<Beat> Beats)> mergedVoices = [];
    private List<Bar> firstBars = [];
    private readonly List<string> addedChords = [];
    private List<(Bar Bar, List<SustainPedalMarker> Pedals)> pedalsBefore = [];
    private readonly SortedSet<int> barsWithLostMarks = [];
    private readonly List<StringedStaff> unstrung = [];
    private readonly List<string> droppedMarks = [];
    private List<(Bar Bar, Clef Clef, Ottavia Ottava)> clefsBefore = [];

    public string Description => isDouble ? "Make two staves" : "Make one staff";

    /// <summary>Whether the track is one a double staff makes sense for: a keyboard instrument (piano, organ, synth keys), with or without strings.</summary>
    public static bool IsKeyboard(Track track) => !track.IsPercussion && InstrumentFamilies.Of(track) is InstrumentFamily.Keys or InstrumentFamily.Synth;

    public EditResult Apply(Score score)
    {
        Forget();
        string problem = Check(score);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var track = score.Tracks[trackIndex];
        bool hadOneStaff = track.Staves.Count == 1;
        TakeOffStrings(track);
        if (track.Staves.Count == 2)
        {
            problem = Merge(track);
            if (problem.Length > 0)
            {
                Undo(score);
                return EditResult.Refused(problem);
            }
        }

        if (isDouble)
        {
            Split(score, track);
        }

        // A track that had two staves keeps the clefs its user gave the upper one.
        if (isDouble && hadOneStaff)
        {
            MakeBassClefsTreble(track.Staves[0]);
        }

        string made = isDouble
            ? $"{track.Name} has two staves: from {NoteNames.ToName(splitPitch)} up in the upper staff, the rest in the lower."
            : $"{track.Name} has one staff.";
        if (barsWithLostMarks.Count > 0)
        {
            made += $" Some marks of the lower staff were not kept, because the upper staff has its own: bar {string.Join(", ", barsWithLostMarks)}.";
        }

        if (droppedMarks.Count > 0)
        {
            made += $" {PasteCommand.DroppedSentence(droppedMarks)}";
        }

        return EditResult.Done([.. Enumerable.Range(0, score.MasterBars.Count)]) with { Message = made };
    }

    public void Undo(Score score)
    {
        var track = score.Tracks[trackIndex];
        clefsBefore.ForEach(old => (old.Bar.Clef, old.Bar.ClefOttava) = (old.Clef, old.Ottava));
        if (added is not null)
        {
            voiceBeats.ForEach(entry => VoiceSlots.Place(entry.Voice, entry.Beats));
            firstBefore?.Restore();
            track.Staves.Remove(added);
            AddVoiceCommand.Finish(firstBars);
        }

        if (takenOut is not null)
        {
            // The lists first: the record of the beats finds each one by its place in its voice.
            mergedVoices.ForEach(entry => VoiceSlots.Place(entry.Voice, entry.Beats));
            mergedInto?.Restore();
            addedChords.ForEach(id => track.Staves[0].Chords!.Delete(id));
            RestorePedals();
            track.AddStaff(takenOut);
            AddVoiceCommand.Finish(firstBars);
        }

        // Last, as the strings came off before anything else.
        unstrung.ForEach(PutStringsBack);
        Forget();
    }

    private void Forget()
    {
        takenOut = null;
        mergedInto = null;
        added = null;
        firstBefore = null;
        voiceBeats = [];
        mergedVoices = [];
        firstBars = [];
        addedChords.Clear();
        pedalsBefore = [];
        barsWithLostMarks.Clear();
        unstrung.Clear();
        droppedMarks.Clear();
        clefsBefore = [];
    }

    private void MakeBassClefsTreble(Staff upper)
    {
        clefsBefore = [.. upper.Bars.Where(bar => bar.Clef == Clef.F4).Select(bar => (bar, bar.Clef, bar.ClefOttava))];
        clefsBefore.ForEach(old => (old.Bar.Clef, old.Bar.ClefOttava) = (Clef.G2, Ottavia.Regular));
        NoteCommand.RefreshBars([.. clefsBefore.Select(old => old.Bar)]);
    }

    /// <summary>A staff as it was before its strings came off.</summary>
    private sealed record StringedStaff(Staff Staff, Tuning Tuning, double Capo, bool ShowsTab, bool ShowsStandard, BeatSnapshot Beats);

    private void TakeOffStrings(Track track)
    {
        foreach (var staff in track.Staves.Where(staff => staff.IsStringed).ToList())
        {
            var beats = staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).Where(beat => beat.Notes.Count > 0).ToList();
            unstrung.Add(new StringedStaff(staff, staff.StringTuning, staff.Capo, staff.ShowTablature, staff.ShowStandardNotation, BeatSnapshot.Take(beats)));
            // All pitches are read before the strings go: a note's pitch comes from them.
            var pitched = beats.Select(beat => (Beat: beat, Notes: beat.Notes.Select(note => (Note: note, Pitch: SoundingHeight(note))).ToList())).ToList();
            staff.StringTuning = new Tuning(string.Empty, [], false);
            staff.Capo = 0;
            staff.ShowTablature = false;
            staff.ShowStandardNotation = true;
            // Named before the marks come off.
            droppedMarks.AddRange(pitched.SelectMany(entry => entry.Notes).SelectMany(entry => StringMarksOf(entry.Note)).ToList());
            pitched.ForEach(entry => WritePitches(entry.Beat, entry.Notes, staff));
            AddVoiceCommand.Finish([.. staff.Bars]);
        }
    }

    /// <summary>The pitch that is heard: a harmonic sounds above the string (natural) or above the fretted note (the other kinds).</summary>
    private static int SoundingHeight(Note note)
    {
        int fretted = (int)note.RealValueWithoutHarmonic;
        if (StaffPitch.IsPlain(note))
        {
            return fretted;
        }

        int fromFret = note.HarmonicType == HarmonicType.Natural ? (int)note.Fret : 0;
        return fretted - fromFret + (int)Math.Round(note.HarmonicPitch);
    }

    /// <summary>The marks of the note that only work along a string.</summary>
    private static IEnumerable<string> StringMarksOf(Note note)
    {
        if (!StaffPitch.IsPlain(note))
        {
            yield return "harmonic";
        }

        if (note.IsHammerPullOrigin)
        {
            yield return "hammer-on or pull-off";
        }

        if (note.SlideOutType is SlideOutType.Shift or SlideOutType.Legato)
        {
            yield return "slide";
        }

        if (note.ShowStringNumber)
        {
            yield return "circled string number";
        }
    }

    /// <summary>Two notes of one beat that sound the same on two strings become one: a tied one first, then the louder.</summary>
    private static void WritePitches(Beat beat, List<(Note Note, int Pitch)> notes, Staff staff)
    {
        var kept = notes.GroupBy(entry => entry.Pitch)
            .Select(same => same.OrderByDescending(entry => entry.Note.IsTieOrigin || entry.Note.IsTieDestination).ThenByDescending(entry => entry.Note.Dynamics).First())
            .ToList();
        notes.ForEach(entry => beat.RemoveNote(entry.Note));
        foreach (var (note, pitch) in kept)
        {
            StaffPitch.TakeOffStrings(note, staff, pitch);
            beat.AddNote(note);
        }

        NoteCommand.NumberNotes(beat);
    }

    private static void PutStringsBack(StringedStaff old)
    {
        old.Staff.StringTuning = old.Tuning;
        old.Staff.Capo = old.Capo;
        old.Staff.ShowTablature = old.ShowsTab;
        old.Staff.ShowStandardNotation = old.ShowsStandard;
        old.Beats.Restore();
        AddVoiceCommand.Finish([.. old.Staff.Bars]);
    }

    private string Check(Score score)
    {
        string problem = TrackLayout.CheckPitched(score, trackIndex);
        if (problem.Length > 0)
        {
            return problem;
        }

        var track = score.Tracks[trackIndex];
        if (track.Staves.Count > 2)
        {
            return $"{ArrangeIntoBarsCommand.NameOf(track)} has {track.Staves.Count} staves. Double staff works on a track with one or two.";
        }

        // One staff is for any pitched track with two: a sound changed since must not keep them apart.
        if (isDouble && !IsKeyboard(track))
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
        var loneGraces = new List<LoneGrace>();
        for (int barIndex = 0; barIndex < first.Bars.Count; barIndex++)
        {
            string problem = PairBeats(first.Bars[barIndex], second.Bars[barIndex], pairs, loneGraces);
            if (problem.Length > 0)
            {
                return problem;
            }
        }

        firstBars = [.. first.Bars];
        mergedVoices = [.. firstBars.SelectMany(bar => bar.Voices).Select(voice => (voice, VoiceSlots.Beats(voice)))];
        // Every upper beat can get notes or marks, so all of them are saved for Undo.
        mergedInto = BeatSnapshot.Take(pairs.Select(pair => pair.Target));
        var ids = new IdSource(track.Score);
        foreach (var (target, source) in pairs)
        {
            GiveMarks(source, target);
        }

        var addedHere = new HashSet<Note>();
        var wholeRestBars = pairs.Where(pair => pair.Target.IsFullBarRest && pair.Source.Notes.Count > 0).Select(pair => pair.Target.Voice.Bar).ToList();
        foreach (var (target, source) in pairs.Where(pair => pair.Source.Notes.Count > 0))
        {
            // The copy's notes move over; the second staff itself is never changed, so undo can put it back as it was.
            var copy = BeatSnapshot.Copy(source);
            NoteFilledParts(target, copy, addedHere);
            NoteCommand.MoveNotes(copy, target);
            NoteCommand.NumberNotes(target);
            NoteCommand.RenumberCopiedNotes([target], ids);
        }

        PutLoneGraces(loneGraces, ids);

        // Every bar, not only those that get a pedal: alphaTab goes on with a pedal that stays down in the bars after it.
        pedalsBefore = [.. firstBars.Select(bar => (bar, bar.SustainPedals.ToList()))];
        for (int barIndex = 0; barIndex < first.Bars.Count; barIndex++)
        {
            MovePedals(second.Bars[barIndex], first.Bars[barIndex]);
        }

        takenOut = second;
        track.Staves.Remove(second);
        AddVoiceCommand.Finish(firstBars);
        // After the finish, which links the held notes of the joined beats.
        TakeHeldRingingOff(first, addedHere);
        // Only where a whole-bar rest took notes: another odd bar was so before and is no reason to refuse.
        string barProblem = BarRules.Check(wholeRestBars, mergedInto.PickupTicks, mergedInto.Faults);
        if (barProblem.Length > 0)
        {
            Undo(track.Score);
        }

        return barProblem;
    }

    /// <summary>Notes the held parts that a split may have written: they are all their staff has on a beat where the other staff has a note.</summary>
    private static void NoteFilledParts(Beat upper, Beat lower, HashSet<Note> addedHere)
    {
        if (upper.Notes.Count == 0 || lower.Notes.Count == 0)
        {
            return;
        }

        foreach (var staffBeat in new[] { upper, lower })
        {
            if (staffBeat.Notes.All(note => note.IsTieDestination && note.IsLetRing))
            {
                addedHere.UnionWith(staffBeat.Notes);
            }
        }
    }

    /// <summary>Takes off the held notes that a split added to let a note ring on: in one staff it rings by itself again.</summary>
    private static void TakeHeldRingingOff(Staff staff, HashSet<Note> addedHere)
    {
        var struck = staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)
            .Where(RingingNotes.CanRing)
            .ToList();
        // All are judged before any goes, on the same beats.
        var added = struck.Select(note => (Note: note, Parts: HeldParts(note))).Where(entry => IsAddedRinging(entry.Note, entry.Parts, addedHere)).ToList();
        if (added.Count == 0)
        {
            return;
        }

        foreach (var (note, parts) in added)
        {
            note.TieDestination = null;
            parts.ForEach(part => part.Beat.RemoveNote(part));
            parts.ForEach(part => NoteCommand.NumberNotes(part.Beat));
        }

        AddVoiceCommand.Finish([.. staff.Bars]);
    }

    private static List<Note> HeldParts(Note note)
    {
        var parts = new List<Note>();
        for (var part = note.TieDestination; part is not null; part = part.TieDestination)
        {
            parts.Add(part);
        }

        return parts;
    }

    /// <summary>
    /// Whether the held parts end where the note would stop ringing without them, all in its bar and with let ring, and at least one was written
    /// by a split. Parts that end earlier or go on over the bar line are the player's own.
    /// </summary>
    private static bool IsAddedRinging(Note note, List<Note> parts, HashSet<Note> addedHere)
    {
        var voice = note.Beat.Voice;
        if (parts.Count == 0 || !parts.All(part => part.IsLetRing && part.Beat.Voice == voice) || !parts.Any(addedHere.Contains))
        {
            return false;
        }

        var lastRung = voice.Beats.Skip((int)note.Beat.Index + 1)
            .TakeWhile(beat => IsRungOver(beat, note, parts))
            .LastOrDefault(beat => beat.GraceType == GraceType.None);
        return parts[^1].Beat == lastRung;
    }

    private static bool IsRungOver(Beat beat, Note note, List<Note> parts)
    {
        var others = beat.Notes.Where(other => !parts.Contains(other)).ToList();
        return others.Count > 0 && !others.Any(other => RingingNotes.IsSamePlace(other, note));
    }

    /// <summary>A grace note of the lower staff that no upper one stands beside: it goes before <paramref name="Next"/>, or to the end of the voice.</summary>
    private sealed record LoneGrace(Voice Upper, Beat? Next, Beat Grace);

    /// <summary>A beat that is no grace note with the grace notes before it; no main beat for grace notes at the end of a voice.</summary>
    private sealed record GraceGroup(List<Beat> Graces, Beat? Main);

    private void PutLoneGraces(List<LoneGrace> loneGraces, IdSource ids)
    {
        var copies = new List<Beat>();
        foreach (var (upper, next, grace) in loneGraces)
        {
            var copy = BeatSnapshot.Copy(grace);
            foreach (var note in copy.Notes)
            {
                // A tie must not point back into the staff that goes.
                note.TieOrigin = null;
                note.TieDestination = null;
            }

            copy.Voice = upper;
            copy.Id = ids.TakeBeatId();
            int index = next is null ? upper.Beats.Count : upper.Beats.IndexOf(next);
            upper.Beats.Insert(index, copy);
            RhythmCommand.Renumber(upper, index);
            NoteCommand.NumberNotes(copy);
            if (!string.IsNullOrEmpty(grace.ChordId))
            {
                GiveChordEntry(grace, copy);
            }

            copies.Add(copy);
        }

        NoteCommand.RenumberCopiedNotes(copies, ids);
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
    private static string PairBeats(Bar first, Bar second, List<(Beat Target, Beat Source)> pairs, List<LoneGrace> loneGraces)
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

            if (upper is null || !TryPairVoice(upper, lower, pairs, loneGraces))
            {
                return differs;
            }
        }

        return "";
    }

    /// <summary>
    /// Beats that are no grace notes pair by their start and length. The grace notes before the same beat join from the last one backwards, because only
    /// one of the two staves may have had a grace note there.
    /// </summary>
    private static bool TryPairVoice(Voice upper, Voice lower, List<(Beat Target, Beat Source)> pairs, List<LoneGrace> loneGraces)
    {
        var tops = GraceGroups(upper);
        var bottoms = GraceGroups(lower);
        if (tops.Count != bottoms.Count)
        {
            return false;
        }

        for (int index = 0; index < tops.Count; index++)
        {
            var (top, bottom) = (tops[index], bottoms[index]);
            if (top.Main is not null && bottom.Main is not null)
            {
                bool sameTime = Math.Round(top.Main.DisplayStart) == Math.Round(bottom.Main.DisplayStart)
                    && Math.Round(top.Main.DisplayDuration) == Math.Round(bottom.Main.DisplayDuration);
                if (!sameTime)
                {
                    return false;
                }

                pairs.Add((top.Main, bottom.Main));
            }

            int shared = Math.Min(top.Graces.Count, bottom.Graces.Count);
            for (int fromEnd = 1; fromEnd <= shared; fromEnd++)
            {
                pairs.Add((top.Graces[^fromEnd], bottom.Graces[^fromEnd]));
            }

            var next = top.Graces.FirstOrDefault() ?? top.Main;
            loneGraces.AddRange(bottom.Graces.Take(bottom.Graces.Count - shared).Select(grace => new LoneGrace(upper, next, grace)));
        }

        return true;
    }

    private static List<GraceGroup> GraceGroups(Voice voice)
    {
        var groups = new List<GraceGroup>();
        var graces = new List<Beat>();
        foreach (var beat in voice.Beats)
        {
            if (beat.GraceType != GraceType.None)
            {
                graces.Add(beat);
                continue;
            }

            groups.Add(new GraceGroup(graces, beat));
            graces = [];
        }

        // Always one group for what stands at the end, so a staff with grace notes there still pairs.
        groups.Add(new GraceGroup(graces, null));
        return groups;
    }

    /// <summary>Gives the track a second staff without tablature, written like the first, with one bar with a bass clef and no beats for every bar of the song.</summary>
    internal static Staff AddEmptyLowerStaff(Score score, Track track)
    {
        var first = track.Staves[0];
        var second = new Staff
        {
            ShowTablature = false,
            ShowStandardNotation = true,
            TranspositionPitch = first.TranspositionPitch,
            DisplayTranspositionPitch = first.DisplayTranspositionPitch,
        };
        track.AddStaff(second);
        TrackLayout.AddBars(score, second, InstrumentFamily.Bass);
        return second;
    }

    /// <summary>Makes the second staff as a copy of the first with a bass clef, then each staff keeps its side of the split pitch.</summary>
    private void Split(Score score, Track track)
    {
        var first = track.Staves[0];
        firstBars = [.. first.Bars];
        voiceBeats = [.. firstBars.SelectMany(bar => bar.Voices).Select(voice => (voice, VoiceSlots.Beats(voice)))];
        firstBefore = BeatSnapshot.Take(voiceBeats.SelectMany(entry => entry.Beats).Where(beat => beat.Notes.Count > 0));

        var second = AddEmptyLowerStaff(score, track);
        var copies = DuplicateTrackCommand.CopyMusic(score, first, second);
        copies.ForEach(DuplicateTrackCommand.RemoveBeatWords);
        // Every sound tool reads the first staff; a mark left on the second one would go on sounding after a change.
        copies.ForEach(copy => copy.Automations.Clear());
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
