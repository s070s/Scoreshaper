using AlphaTab.Model;
using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Duplicate section: the section of the cursor's bar (from its marker to the bar before the next marker, or the song's end) is copied in every track right after
/// the section, with its time signatures (a pickup bar gets the one of its length), keys, tempos, fermatas, pedal marks and repeat signs (those of a repeat that goes past the section are left out). The copy's marker takes the next free letter and the name with " 2" added. The copy has no
/// Segno, Coda, Fine or jump of its own (a second one would make the jumps unclear). A note held into the section is struck at the start of the copy; a note
/// held out of the section is held from the copy. One undo step.
/// </summary>
public sealed class DuplicateSectionCommand(int bar) : IEditCommand, ICarriesMarks
{
    private const string NameAddition = " 2";
    private const string RepeatNotCopied = "The repeat that goes past this section was not copied.";

    private InsertBarsCommand? insert;
    private PartedJoins? edge;
    private Action? takeBackBeamGroups;
    private string name = "Duplicate section";

    public string Description => name;

    public EditResult Apply(Score score)
    {
        var bars = score.MasterBars;
        if (bar < 0 || bar >= bars.Count)
        {
            return EditResult.Refused(BarLayout.NoSuchBar(score));
        }

        int first = FirstBarOfSection(score);
        if (first < 0)
        {
            return EditResult.Refused($"Bar {bar + 1} is not in a section. Give the first bar of the section a marker first (Bar menu, Section).");
        }

        int last = LastBarOfSection(score, first);
        var marker = SectionMarker.Of(bars[first]);
        if (marker.Name.Length + NameAddition.Length > SectionMarker.MostNameCharacters)
        {
            return EditResult.Refused($"The name \"{marker.Name}\" is too long to add \"{NameAddition.Trim()}\": the name can have at most {SectionMarker.MostNameCharacters} characters.");
        }

        if (bars[first].IsAnacrusis && PickupSignature(bars[first]) is null)
        {
            return EditResult.Refused("No time signature can show the length of the pickup bar, so the section was not duplicated.");
        }

        int count = last - first + 1;
        var copyMarker = new SectionMarker(marker.Letter.Length > 0 ? SectionLetters.NextFree(score) : "", marker.Name.Length > 0 ? marker.Name + NameAddition : "");
        // Read before the copy goes in: the copy starts with what the section starts with, not with what is in force where the section ends.
        double tempoAtStart = BarInfoReader.TempoSetAtStart(bars[first]) ?? BarLayout.TempoBefore(score, first);
        double tempoAtEnd = BarLayout.TempoBefore(score, last + 1);
        var leftOut = SignsThatGoPast(score, first, last);
        // The slides and hammer-ons that lead out of the section: the copy stands behind them now.
        edge = PartedJoins.OverTheEdge(BarLayout.StavesOf(score).Select(staff => staff.Bars[last]));
        insert = new InsertBarsCommand(last + 1, count, cutsHeldNotes: true);
        var inserted = insert.Apply(score);
        if (!inserted.Success)
        {
            insert = null;
            return inserted;
        }

        // The bar behind the copy stands after other music now, so it keeps its own beam groups.
        var behind = bars.ElementAtOrDefault(last + 1 + count);
        takeBackBeamGroups = behind is null ? null : BeamGroups.KeepOwnOf(behind);
        for (int step = 0; step < count; step++)
        {
            var copy = bars[last + 1 + step];
            CopyMasterBar(bars[first + step], copy);
            leftOut[step].TakeOffFrom(copy);
        }

        string repeatLeftOut = leftOut.Any(signs => signs != default) ? RepeatNotCopied : "";

        copyMarker.WriteTo(bars[last + 1]);
        StartAtSectionTempo(bars[last + 1], tempoAtStart, tempoAtEnd);
        BarLayout.Relink(score);
        insert.GiveBackMarksBefore();
        CopyMusic(score, first, last, count);
        CarriedSounds.Carry(score, last + 1, CarriedSounds.ReadForCopy(score, first, last + 1));
        var struck = StrikeHeldIntoCopy(score, first, count);
        KeepCutTies(insert.Cuts, first, last, count);
        BarLayout.Settle(score, last + 1, count);
        edge.JudgeOverTheEdge();
        BarLayout.Settle(score, last + 1, count);
        string droppedMarks = LooseJoins.Sentence(edge.Count);
        var newBars = BarLayout.Neighbourhood(score, last + 1, count);
        NoteCommand.RefreshBars(newBars);
        name = $"Duplicate section {(marker.Label.Length > 0 ? marker.Label : $"at bar {first + 1}")}";
        return EditResult.Done(Enumerable.Range(last + 1, count).ToList()) with { Message = string.Join(" ", new[] { StruckSentence(struck), repeatLeftOut, droppedMarks }.Where(part => part.Length > 0)) };
    }

    public void Undo(Score score)
    {
        takeBackBeamGroups?.Invoke();
        edge?.Restore();
        insert?.Undo(score);
    }

    /// <summary>The signs a copied bar does not take over.</summary>
    private record struct LeftOutSigns(bool Start, bool End, bool Ending)
    {
        public readonly void TakeOffFrom(MasterBar copy)
        {
            copy.IsRepeatStart &= !Start;
            copy.RepeatCount = End ? 0 : copy.RepeatCount;
            copy.AlternateEndings = Ending ? (byte)0 : copy.AlternateEndings;
        }
    }

    /// <summary>For each bar of the section the signs of a repeat that begins before the section or ends after it: the copy would have only half of it.</summary>
    private static List<LeftOutSigns> SignsThatGoPast(Score score, int first, int last)
    {
        var barInfos = BarInfoReader.Read(score);
        var blocks = RepeatBlockFinder.Find(barInfos);
        var startOfEachEnd = RepeatBlockFinder.FindStartOfEachEnd(barInfos);
        var startsGoingPast = blocks.Where(block => (block.StartBar < first && block.EndBar >= first) || (block.StartBar <= last && block.EndBar > last))
            .Select(block => block.StartBar).ToHashSet();
        return Enumerable.Range(first, last - first + 1).Select(index =>
        {
            var masterBar = score.MasterBars[index];
            bool start = masterBar.IsRepeatStart && startsGoingPast.Contains(index);
            bool end = startOfEachEnd.TryGetValue(index, out int startBar) && startsGoingPast.Contains(startBar);
            // The blocks are listed inner first, so an ending belongs to the first block that holds its bar.
            var own = blocks.FirstOrDefault(block => block.StartBar <= index && index <= block.EndBar);
            bool ending = masterBar.AlternateEndings != 0 && own is not null && startsGoingPast.Contains(own.StartBar);
            return new LeftOutSigns(start, end, ending);
        }).ToList();
    }

    /// <summary>The copies of the notes held into the section: another bar stands before them now, so they are struck. Returns these copies.</summary>
    private static List<Note> StrikeHeldIntoCopy(Score score, int first, int count)
    {
        var heldIn = BarLayout.StavesOf(score).SelectMany(staff => staff.Bars[first].Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)
            .Where(note => note.IsTieDestination && note.TieOrigin?.Beat.Voice.Bar.Index < first);
        var copies = new List<Note>();
        foreach (var note in heldIn.ToList())
        {
            var copy = CopyOf(note, count);
            TieRelease.KeepVelocity(SkipRules.FirstOfTie(note), copy);
            copy.IsTieDestination = false;
            NoteLength.ForgetExactLength(copy);
            copies.Add(copy);
        }

        return copies;
    }

    /// <summary>A note held out of the section is held from the copy now, and the copy of its first note has the exact values the original had.</summary>
    private static void KeepCutTies(CutTies? cuts, int first, int last, int count)
    {
        if (cuts is null)
        {
            return;
        }

        foreach (var (note, values) in cuts.FirstNotes)
        {
            double bar = note.Beat.Voice.Bar.Index;
            if (bar >= first && bar <= last)
            {
                NotePerformances.Set(CopyOf(note, count), values);
            }
        }

        cuts.HoldAgain();
    }

    /// <summary>The note at the same place as this one, so many bars later.</summary>
    private static Note CopyOf(Note note, int count)
    {
        var beat = note.Beat;
        var voice = beat.Voice;
        var bar = voice.Bar.Staff.Bars[(int)voice.Bar.Index + count];
        return bar.Voices[(int)voice.Index].Beats[(int)beat.Index].Notes[(int)note.Index];
    }

    private static string StruckSentence(List<Note> struck)
    {
        if (struck.Count == 0)
        {
            return "";
        }

        string what = struck.Count == 1 ? "1 held note is" : $"{struck.Count} held notes are";
        return $"{what} struck again at the start of the copy ({CutTies.TrackNames(struck)}).";
    }

    /// <summary>The nearest bar at or before the cursor's bar that has a marker (a letter or a name; a sign alone is no section); -1 when there is none.</summary>
    private int FirstBarOfSection(Score score)
    {
        for (int index = bar; index >= 0; index--)
        {
            if (SectionMarker.Of(score.MasterBars[index]).HasSection)
            {
                return index;
            }
        }

        return -1;
    }

    private static int LastBarOfSection(Score score, int first)
    {
        int next = first + 1;
        while (next < score.MasterBars.Count && !SectionMarker.Of(score.MasterBars[next]).HasSection)
        {
            next++;
        }

        return next - 1;
    }

    /// <summary>
    /// The copy follows the section's end. When that has another tempo than the section's start, the copy gets the start's tempo; when it has the same
    /// one, a mark at the start of the copy would only stop a tempo typed earlier in the song, so it goes.
    /// </summary>
    private static void StartAtSectionTempo(MasterBar firstCopied, double tempoAtStart, double tempoAtEnd)
    {
        if (tempoAtStart != tempoAtEnd)
        {
            BarLayout.KeepTempo(firstCopied, tempoAtStart);
            return;
        }

        var startMarks = firstCopied.TempoAutomations.Where(mark => mark.RatioPosition <= 0).ToList();
        startMarks.ForEach(mark => firstCopied.TempoAutomations.Remove(mark));
    }

    /// <summary>What the bar plays and reads like: its time signature, key, tempos, repeat signs and endings (not its marker or jumps).</summary>
    private static void CopyMasterBar(MasterBar from, MasterBar to)
    {
        to.TimeSignatureNumerator = from.TimeSignatureNumerator;
        to.TimeSignatureDenominator = from.TimeSignatureDenominator;
        to.TimeSignatureCommon = from.TimeSignatureCommon;
        // Only the first bar of a song can be a pickup: the copy stands later, so its time signature says its length.
        if (from.IsAnacrusis)
        {
            (to.TimeSignatureNumerator, to.TimeSignatureDenominator) = PickupSignature(from)!.Value;
            to.TimeSignatureCommon = false;
        }

        CopyFermatas(from, to);
        to.IsFreeTime = from.IsFreeTime;
        SetBarlineCommand.SetDouble(to, SetBarlineCommand.IsDouble(from));
        to.TripletFeel = from.TripletFeel;
        to.KeySignature = from.KeySignature;
        to.KeySignatureType = from.KeySignatureType;
        to.IsRepeatStart = from.IsRepeatStart;
        to.RepeatCount = from.RepeatCount;
        to.AlternateEndings = from.AlternateEndings;
        to.TempoAutomations.Clear();
        foreach (var tempo in from.TempoAutomations)
        {
            to.TempoAutomations.Add(new Automation
            {
                Type = tempo.Type,
                Value = tempo.Value,
                RatioPosition = tempo.RatioPosition,
                IsLinear = tempo.IsLinear,
                IsVisible = tempo.IsVisible,
                Text = tempo.Text,
            });
        }

        BeamGroups.Copy(from, to);
    }

    private static (int Numerator, int Denominator)? PickupSignature(MasterBar pickup) =>
        BeatChunker.TimeSignatureFor((int)BarRules.LengthOf(pickup), (int)pickup.TimeSignatureDenominator);

    private static void CopyFermatas(MasterBar from, MasterBar to)
    {
        foreach (double offset in from.Fermata?.Keys().ToList() ?? [])
        {
            var fermata = from.Fermata!.Get(offset)!;
            to.AddFermata(offset, new Fermata { Type = fermata.Type, Length = fermata.Length });
        }
    }

    /// <summary>Every staff's bars of the section are copied into the new bars: what belongs to the bar (see <see cref="BarContent"/>) and the beats of every voice (new ids; ties inside the section stay).</summary>
    private static void CopyMusic(Score score, int first, int last, int count)
    {
        var staves = BarLayout.StavesOf(score);
        var ids = new IdSource(score).ScanNow();
        double nextVoiceId = Building.ScoreFacts.AllBars(score).SelectMany(bar => bar.Voices).Select(voice => voice.Id).DefaultIfEmpty(-1).Max() + 1;
        var copies = new List<Beat>();
        var sectionOrder = Enumerable.Range(first, count).Select(index => (int?)index).ToList();
        foreach (var staff in staves)
        {
            for (int step = 0; step < count; step++)
            {
                var from = staff.Bars[first + step];
                var to = staff.Bars[last + 1 + step];
                BarContent.Copy(from, to);
                // Another bar stands before the copy, so a percent sign that leads out of the section would play the wrong notes there.
                bool isWrittenOut = from.SimileMark != SimileMark.None && !SimileWriter.KeepsItsSign(staff, sectionOrder, step);
                var source = isWrittenOut ? SimileWriter.PlayedBar(from) : from;
                while (to.Voices.Count < source.Voices.Count)
                {
                    to.AddVoice(new Voice { Id = nextVoiceId++ });
                }

                for (int voiceIndex = 0; voiceIndex < source.Voices.Count; voiceIndex++)
                {
                    CopyVoice(source.Voices[voiceIndex], to.Voices[voiceIndex], ids, copies);
                }

                if (isWrittenOut)
                {
                    to.SimileMark = SimileMark.None;
                    PartFixer.ClearTieDestinations(to);
                    var ownBeats = from.Voices.SelectMany(voice => voice.Beats).Select(BeatSnapshot.Copy).ToList();
                    SimileWriter.KeepOwnSounds(ownBeats, SoundPlace.HeardBeat(to));
                }
            }
        }

        NoteCommand.RenumberCopiedNotes(copies, ids);
    }

    private static void CopyVoice(Voice from, Voice to, IdSource ids, List<Beat> copies)
    {
        to.Beats.Clear();
        foreach (var beat in from.Beats)
        {
            var copy = BeatSnapshot.Copy(beat);
            foreach (var note in copy.Notes)
            {
                // Ties are marked again by the bars' finishing; a tie to a note outside the copy must not point back into the original.
                note.TieOrigin = null;
                note.TieDestination = null;
            }

            copy.Voice = to;
            copy.Id = ids.TakeBeatId();
            to.Beats.Add(copy);
            copy.Index = to.Beats.Count - 1;
            NoteCommand.NumberNotes(copy);
            copies.Add(copy);
        }
    }
}

/// <summary>Renumber markers: the letters of the markers become A, B, C and on (then AA, AB), in the order of the bars; names and signs stay. One undo step.</summary>
public sealed class RenumberMarkersCommand : IEditCommand
{
    private List<(MasterBar Bar, string Letter)> before = [];

    public string Description => "Renumber markers";

    public EditResult Apply(Score score)
    {
        var lettered = score.MasterBars.Where(masterBar => !string.IsNullOrWhiteSpace(masterBar.Section?.Marker)).ToList();
        before = [.. lettered.Select(masterBar => (masterBar, masterBar.Section!.Marker))];
        var wanted = lettered.Select((_, place) => SectionLetters.At(place + 1)).ToList();
        if (lettered.Count == 0)
        {
            return EditResult.Refused("No bar has a marker letter.");
        }

        if (lettered.Select(masterBar => masterBar.Section!.Marker).SequenceEqual(wanted))
        {
            return EditResult.Refused("The marker letters are in order already.");
        }

        for (int place = 0; place < lettered.Count; place++)
        {
            lettered[place].Section!.Marker = wanted[place];
        }

        return EditResult.Done([.. lettered.Select(masterBar => (int)masterBar.Index)]);
    }

    public void Undo(Score score) => before.ForEach(entry => entry.Bar.Section!.Marker = entry.Letter);
}

/// <summary>The run of the two Bar menu lines that have no dialog: Duplicate section (the section of the cursor's bar) and Renumber markers.</summary>
public static class SectionDuplicateTool
{
    public static EditResult DuplicateRun(EditorScreen screen, ToolValues values) => screen.Apply(new DuplicateSectionCommand(screen.Cursor.BarInSong));

    public static EditResult RenumberRun(EditorScreen screen, ToolValues values) => screen.Apply(new RenumberMarkersCommand());
}
