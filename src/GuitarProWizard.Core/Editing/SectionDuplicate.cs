using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Duplicate section: the section of the cursor's bar (from its marker to the bar before the next marker, or the song's end) is copied in every track right after
/// the section, with its time signatures, keys, tempos and repeat signs. The copy's marker takes the next free letter and the name with " 2" added. The copy has no
/// Segno, Coda, Fine or jump of its own (a second one would make the jumps unclear). One undo step.
/// </summary>
public sealed class DuplicateSectionCommand(int bar) : IEditCommand
{
    private const string NameAddition = " 2";

    private InsertBarsCommand? insert;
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
        string tooLong = marker.Name.Length + NameAddition.Length > SectionMarker.MostNameCharacters ? $"The name \"{marker.Name}\" is too long to add \"{NameAddition.Trim()}\": the name can have at most {SectionMarker.MostNameCharacters} characters." : "";
        string tied = BarLayout.StavesOf(score).Any(staff => staff.Bars[first].Voices.SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).Any(note => note.IsTieDestination && note.TieOrigin?.Beat.Voice.Bar.Index != first))
            ? "A tie reaches into the section from the bar before it: remove the tie first." : "";
        string problem = tooLong.Length > 0 ? tooLong : tied;
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        int count = last - first + 1;
        var copyMarker = new SectionMarker(marker.Letter.Length > 0 ? SectionLetters.NextFree(score) : "", marker.Name.Length > 0 ? marker.Name + NameAddition : "");
        insert = new InsertBarsCommand(last + 1, count);
        var inserted = insert.Apply(score);
        if (!inserted.Success)
        {
            insert = null;
            return inserted;
        }

        for (int step = 0; step < count; step++)
        {
            CopyMasterBar(bars[first + step], bars[last + 1 + step]);
        }

        copyMarker.WriteTo(bars[last + 1]);
        BarLayout.Relink(score);
        CopyMusic(score, first, last, count);
        BarLayout.Settle(score, last + 1, count);
        var newBars = BarLayout.Neighbourhood(score, last + 1, count);
        NoteCommand.RefreshBars(newBars);
        name = $"Duplicate section {(marker.Label.Length > 0 ? marker.Label : $"at bar {first + 1}")}";
        return EditResult.Done(Enumerable.Range(last + 1, count).ToList());
    }

    public void Undo(Score score) => insert?.Undo(score);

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

    /// <summary>What the bar plays and reads like: its time signature, key, tempos, repeat signs and endings (not its marker or jumps).</summary>
    private static void CopyMasterBar(MasterBar from, MasterBar to)
    {
        to.TimeSignatureNumerator = from.TimeSignatureNumerator;
        to.TimeSignatureDenominator = from.TimeSignatureDenominator;
        to.TimeSignatureCommon = from.TimeSignatureCommon;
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
            to.TempoAutomations.Add(new Automation { Type = tempo.Type, Value = tempo.Value, RatioPosition = tempo.RatioPosition, IsLinear = tempo.IsLinear, Text = tempo.Text });
        }
    }

    /// <summary>Every staff's bars of the section are copied into the new bars: clef, key and the beats of every voice (new ids; ties inside the section stay).</summary>
    private static void CopyMusic(Score score, int first, int last, int count)
    {
        var staves = BarLayout.StavesOf(score);
        var ids = new IdSource(score).ScanNow();
        double nextVoiceId = Building.ScoreFacts.AllBars(score).SelectMany(bar => bar.Voices).Select(voice => voice.Id).DefaultIfEmpty(-1).Max() + 1;
        var copies = new List<Beat>();
        foreach (var staff in staves)
        {
            for (int step = 0; step < count; step++)
            {
                var from = staff.Bars[first + step];
                var to = staff.Bars[last + 1 + step];
                to.Clef = from.Clef;
                to.ClefOttava = from.ClefOttava;
                to.KeySignature = from.KeySignature;
                to.KeySignatureType = from.KeySignatureType;
                while (to.Voices.Count < from.Voices.Count)
                {
                    to.AddVoice(new Voice { Id = nextVoiceId++ });
                }

                for (int voiceIndex = 0; voiceIndex < from.Voices.Count; voiceIndex++)
                {
                    CopyVoice(from.Voices[voiceIndex], to.Voices[voiceIndex], ids, copies);
                }
            }
        }

        NoteCommand.RenumberCopiedNotes(copies);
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
    public static EditResult DuplicateRun(EditorScreen screen, ToolValues values) => screen.Apply(new DuplicateSectionCommand(screen.Cursor.Bar));

    public static EditResult RenumberRun(EditorScreen screen, ToolValues values) => screen.Apply(new RenumberMarkersCommand());
}
