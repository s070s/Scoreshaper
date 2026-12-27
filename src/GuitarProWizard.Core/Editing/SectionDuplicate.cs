using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Duplicate section: the section of the cursor's bar (from its marker to the bar before the next marker, or the song's end) is copied in every track right after
/// the section, with its time signatures (a pickup bar gets the one of its length), keys, tempos, fermatas, pedal marks and repeat signs (those of a repeat that goes past the section are left out). The copy's marker takes the next free letter and the name with " 2" added, or the next free number. The copy has no
/// Segno, Coda, Fine or jump of its own (a second one would make the jumps unclear). A note held into the section is struck at the start of the copy; a note
/// held out of the section is held from the copy. One undo step.
/// </summary>
public sealed class DuplicateSectionCommand(int bar) : IEditCommand, ICarriesMarks
{
    private const int FirstNameNumber = 2;
    private const string RepeatNotCopied = "The repeat that goes past this section was not copied.";

    private BarsCopiedBehind? copiedBars;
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
        string addition = NameAddition(score, marker.Name);
        if (marker.Name.Length + addition.Length > SectionMarker.MostNameCharacters)
        {
            return EditResult.Refused($"The name \"{marker.Name}\" is too long to add \"{addition.Trim()}\": the name can have at most {SectionMarker.MostNameCharacters} characters.");
        }

        if (BarsCopiedBehind.HasUnwritablePickup(bars[first]))
        {
            return EditResult.Refused("No time signature can show the length of the pickup bar, so the section was not duplicated.");
        }

        int count = last - first + 1;
        var copyMarker = new SectionMarker(marker.Letter.Length > 0 ? SectionLetters.NextFree(score) : "", marker.Name.Length > 0 ? marker.Name + addition : "");
        var leftOut = SignsThatGoPast(score, first, last);
        var copier = new BarsCopiedBehind(first, count, copies: 1);
        var copied = copier.Apply(score, (copy, step) => leftOut[step].TakeOffFrom(copy));
        if (!copied.Success)
        {
            return copied;
        }

        copiedBars = copier;
        string repeatLeftOut = leftOut.Any(signs => signs != default) ? RepeatNotCopied : "";
        copyMarker.WriteTo(bars[last + 1]);
        var newBars = BarLayout.Neighbourhood(score, last + 1, count);
        NoteCommand.RefreshBars(newBars);
        name = $"Duplicate section {(marker.Label.Length > 0 ? marker.Label : $"at bar {first + 1}")}";
        string message = string.Join(" ", new[] { copier.StruckSentence, repeatLeftOut, copier.DroppedSentence }.Where(part => part.Length > 0));
        return copied with { Message = message };
    }

    public void Undo(Score score) => copiedBars?.Undo(score);

    /// <summary>The first number from 2 on that gives a name no section of the song has, capitals aside.</summary>
    private static string NameAddition(Score score, string name)
    {
        var taken = score.MasterBars.Select(masterBar => SectionMarker.Of(masterBar).Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int number = FirstNameNumber;
        while (taken.Contains($"{name} {number.ToString(CultureInfo.InvariantCulture)}"))
        {
            number++;
        }

        return $" {number.ToString(CultureInfo.InvariantCulture)}";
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
}

/// <summary>
/// The bars from <paramref name="first"/> on, <paramref name="length"/> of them, put in again right behind themselves, <paramref name="copies"/> times, in
/// every track: their time signatures, keys, tempos, fermatas, pedal marks, signs and music. Each copy starts with the tempo and sounds the first bar starts
/// with. A note held into the bars is struck at the start of each copy; a note held out of them is held from the last one. A sustain pedal that is still
/// down where the bars end comes up there and at the end of each copy. What Duplicate section and Repeat selected share.
/// </summary>
internal sealed class BarsCopiedBehind(int first, int length, int copies)
{
    private InsertBarsCommand? insert;
    private PartedJoins? edge;
    private Action? takeBackBeamGroups;

    /// <summary>The pedal marks of the two bars next to the place the copies go in, as they were.</summary>
    private List<(Bar Bar, List<SustainPedalMarker> Marks)> pedalsBefore = [];

    /// <summary>After Apply: "" or how many held notes are struck again in a copy.</summary>
    public string StruckSentence { get; private set; } = "";

    /// <summary>After Apply: "" or how many slides and hammer-ons were taken off at the edges of the copies.</summary>
    public string DroppedSentence { get; private set; } = "";

    /// <summary>A pickup bar is copied with the time signature of its length, which not every length has.</summary>
    public static bool HasUnwritablePickup(MasterBar bar) => bar.IsAnacrusis && PickupSignature(bar) is null;

    /// <summary>Puts the copies in. <paramref name="fitCopy"/> gets every new bar with the place in the copied bars it comes from.</summary>
    public EditResult Apply(Score score, Action<MasterBar, int> fitCopy)
    {
        var bars = score.MasterBars;
        int last = first + length - 1;
        int added = length * copies;
        // Read before the copies go in: each starts with what the first bar starts with, not with what is in force where the bars end.
        double tempoAtStart = BarInfoReader.TempoSetAtStart(bars[first]) ?? BarLayout.TempoBefore(score, first);
        double tempoAtEnd = BarLayout.TempoBefore(score, last + 1);
        // The slides and hammer-ons that lead out of the bars: the first copy stands behind them now.
        edge = PartedJoins.OverTheEdge(BarLayout.StavesOf(score).Select(staff => staff.Bars[last]));
        pedalsBefore = [.. BarLayout.StavesOf(score).SelectMany(staff => staff.Bars.Skip(last).Take(2)).Select(bar => (bar, bar.SustainPedals.ToList()))];
        insert = new InsertBarsCommand(last + 1, added, cutsHeldNotes: true);
        var inserted = insert.Apply(score);
        if (!inserted.Success)
        {
            insert = null;
            return inserted;
        }

        // The bar behind the copies stands after other music now, so it keeps its own beam groups.
        var behind = bars.ElementAtOrDefault(last + 1 + added);
        takeBackBeamGroups = behind is null ? null : BeamGroups.KeepOwnOf(behind);
        for (int step = 0; step < added; step++)
        {
            var copy = bars[last + 1 + step];
            CopyMasterBar(bars[first + (step % length)], copy);
            fitCopy(copy, step % length);
        }

        var copyStarts = Enumerable.Range(1, copies).Select(number => first + (length * number)).ToList();
        copyStarts.ForEach(start => StartAtSectionTempo(bars[start], tempoAtStart, tempoAtEnd));
        BarLayout.Relink(score);
        insert.GiveBackMarksBefore();
        CopyMusic(score);
        copyStarts.ForEach(start => CarriedSounds.Carry(score, start, CarriedSounds.ReadForCopy(score, first, start)));
        // Every copy strikes the same notes, so the sentence counts those of the first one.
        var struck = StrikeHeldIntoCopy(score, length);
        for (int number = 2; number <= copies; number++)
        {
            StrikeHeldIntoCopy(score, length * number);
        }

        KeepCutTies(insert.Cuts, added);
        BarLayout.Settle(score, last + 1, added);
        edge.JudgeOverTheEdge();
        edge.JudgeInCopies(length, copies);
        BarLayout.Settle(score, last + 1, added);
        KeepPedals(score);
        StruckSentence = SentenceOfStruck(struck);
        DroppedSentence = LooseJoins.Sentence(edge.Count);
        return EditResult.Done(Enumerable.Range(last + 1, added).ToList());
    }

    public void Undo(Score score)
    {
        // While the bars are all there still.
        foreach (var (bar, marks) in pedalsBefore)
        {
            bar.SustainPedals.Clear();
            marks.ForEach(bar.SustainPedals.Add);
        }

        takeBackBeamGroups?.Invoke();
        edge?.Restore();
        insert?.Undo(score);
    }

    /// <summary>
    /// Each copy starts with the pedal as the first bar does, and a pedal that is still down where the bars end comes up there and at the end of each copy.
    /// The music behind the last copy was under that pedal, so it is pressed again for it.
    /// </summary>
    private void KeepPedals(Score score)
    {
        foreach (var staff in BarLayout.StavesOf(score))
        {
            var isDown = PedalCuts.DownAtBarStarts(staff);
            if (isDown[first + length])
            {
                PedalCuts.Mend(staff.Bars[first + length - 1], null, true, false, false);
            }

            for (int copy = 1; copy <= copies; copy++)
            {
                PedalCuts.Mend(null, staff.Bars[first + (length * copy)], false, isDown[first], false);
                PedalCuts.Mend(staff.Bars[first + (length * (copy + 1)) - 1], null, isDown[first + length], false, false);
            }

            var behind = staff.Bars.ElementAtOrDefault(first + (length * (copies + 1)));
            PedalCuts.Mend(null, behind, false, isDown[first + length], false);
        }
    }

    /// <summary>
    /// A copy follows the end of the copied bars. When that has another tempo than their start, the copy gets the start's tempo; when it has the same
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
    private void CopyMusic(Score score)
    {
        var staves = BarLayout.StavesOf(score);
        var ids = new IdSource(score).ScanNow();
        double nextVoiceId = Building.ScoreFacts.AllBars(score).SelectMany(bar => bar.Voices).Select(voice => voice.Id).DefaultIfEmpty(-1).Max() + 1;
        var copiedBeats = new List<Beat>();
        var copiedOrder = Enumerable.Range(first, length).Select(index => (int?)index).ToList();
        foreach (var staff in staves)
        {
            for (int step = 0; step < length * copies; step++)
            {
                var from = staff.Bars[first + (step % length)];
                var to = staff.Bars[first + length + step];
                BarContent.Copy(from, to);
                // Another bar stands before the copy, so a percent sign that leads out of the section would play the wrong notes there.
                bool isWrittenOut = from.SimileMark != SimileMark.None && !SimileWriter.KeepsItsSign(staff, copiedOrder, step % length);
                var source = isWrittenOut ? SimileWriter.PlayedBar(from) : from;
                while (to.Voices.Count < source.Voices.Count)
                {
                    to.AddVoice(new Voice { Id = nextVoiceId++ });
                }

                for (int voiceIndex = 0; voiceIndex < source.Voices.Count; voiceIndex++)
                {
                    CopyVoice(source.Voices[voiceIndex], to.Voices[voiceIndex], ids, copiedBeats);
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

        NoteCommand.RenumberCopiedNotes(copiedBeats, ids);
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

    /// <summary>The copies of the notes held into the section: another bar stands before them now, so they are struck. Returns these copies.</summary>
    private List<Note> StrikeHeldIntoCopy(Score score, int barsLater)
    {
        var heldIn = BarLayout.StavesOf(score).SelectMany(staff => staff.Bars[first].Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)
            .Where(note => note.IsTieDestination && note.TieOrigin?.Beat.Voice.Bar.Index < first);
        var struckCopies = new List<Note>();
        foreach (var note in heldIn.ToList())
        {
            var copy = CopyOf(note, barsLater);
            TieRelease.KeepVelocity(SkipRules.FirstOfTie(note), copy);
            copy.IsTieDestination = false;
            NoteLength.ForgetExactLength(copy);
            HeldBend.KeepHeight(copy, HeldBend.Read(note));
            struckCopies.Add(copy);
        }

        return struckCopies;
    }

    /// <summary>A note held out of the section is held from the copy now, and the copy of its first note has the exact values the original had.</summary>
    private void KeepCutTies(CutTies? cuts, int barsLater)
    {
        if (cuts is null)
        {
            return;
        }

        foreach (var (note, values) in cuts.FirstNotes)
        {
            double bar = note.Beat.Voice.Bar.Index;
            if (bar >= first && bar < first + length)
            {
                NotePerformances.Set(CopyOf(note, barsLater), values);
            }
        }

        cuts.HoldAgain();
    }

    /// <summary>The note at the same place as this one, so many bars later.</summary>
    private static Note CopyOf(Note note, int barsLater)
    {
        var beat = note.Beat;
        var voice = beat.Voice;
        var bar = voice.Bar.Staff.Bars[(int)voice.Bar.Index + barsLater];
        return bar.Voices[(int)voice.Index].Beats[(int)beat.Index].Notes[(int)note.Index];
    }

    private static string SentenceOfStruck(List<Note> struck)
    {
        if (struck.Count == 0)
        {
            return "";
        }

        string what = struck.Count == 1 ? "1 held note is" : $"{struck.Count} held notes are";
        return $"{what} struck again at the start of the copy ({CutTies.TrackNames(struck)}).";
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
