using System.Globalization;
using System.Xml;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Export;

/// <summary>One part of the MusicXML file: a track, bar by bar (<see cref="MusicXmlWriter"/> says what is written).</summary>
internal sealed class MusicXmlPart
{
    private const int VoicesPerStaff = 4;
    private const int TabClefLine = 5;
    private const string GraceNoteName = "grace note";
    private const string HighVoiceNoteName = "note in voice 5 or higher";

    private readonly XmlWriter writer;
    private readonly Score score;
    private readonly int partNumber;
    private readonly IReadOnlyList<Staff> staves;
    private readonly MusicXmlTiming timing;
    private readonly MusicXmlNotes notes;
    private readonly MusicXmlDropped dropped;
    private readonly int[] endings;

    public MusicXmlPart(XmlWriter writer, Score score, Track track, int partNumber, MusicXmlDropped dropped)
    {
        this.writer = writer;
        this.score = score;
        this.partNumber = partNumber;
        this.dropped = dropped;
        staves = [.. track.Staves];
        var beats = staves.SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats);
        var tempoTicks = Enumerable.Range(0, score.MasterBars.Count).SelectMany(TemposOfPart).Select(tempo => tempo.Ticks);
        timing = new MusicXmlTiming(beats, tempoTicks);
        endings = MusicXmlEndings.Of(score.MasterBars);
        notes = new MusicXmlNotes(writer, dropped, partNumber);
    }

    public static string PartId(int partNumber) => $"P{partNumber}";

    /// <summary>The id of an instrument of a part: "P1-I36" for the drum with General MIDI key 36, "P2-I1" for the one instrument of a track that is no drum.</summary>
    public static string InstrumentId(int partNumber, int sound) => $"{PartId(partNumber)}-I{sound}";

    private bool WritesStaffNumbers => staves.Count > 1;

    public void Write()
    {
        writer.WriteStartElement("part");
        writer.WriteAttributeString("id", PartId(partNumber));
        for (int barIndex = 0; barIndex < score.MasterBars.Count; barIndex++)
        {
            WriteMeasure(barIndex);
        }

        writer.WriteEndElement();
    }

    private void WriteMeasure(int barIndex)
    {
        var masterBar = score.MasterBars[barIndex];
        int firstNumber = score.MasterBars[0].IsAnacrusis ? 0 : 1;
        writer.WriteStartElement("measure");
        writer.WriteAttributeString("number", (firstNumber + barIndex).ToString(CultureInfo.InvariantCulture));
        if (masterBar.IsAnacrusis)
        {
            writer.WriteAttributeString("implicit", "yes");
        }

        WriteLeftBarLine(barIndex);
        WriteAttributes(barIndex);
        WriteVoices(barIndex);
        WriteRightBarLine(barIndex);
        writer.WriteEndElement();
    }

    // ----- Repeat signs and endings -----

    private int EndingsAt(int barIndex) => barIndex < 0 || barIndex >= endings.Length ? 0 : endings[barIndex];

    private void WriteLeftBarLine(int barIndex)
    {
        var masterBar = score.MasterBars[barIndex];
        int endings = EndingsAt(barIndex);
        bool endingStarts = endings != 0 && EndingsAt(barIndex - 1) != endings;
        if (!masterBar.IsRepeatStart && !endingStarts)
        {
            return;
        }

        writer.WriteStartElement("barline");
        writer.WriteAttributeString("location", "left");
        if (masterBar.IsRepeatStart)
        {
            writer.WriteElementString("bar-style", "heavy-light");
        }

        if (endingStarts)
        {
            WriteEnding(endings, "start");
        }

        if (masterBar.IsRepeatStart)
        {
            writer.WriteStartElement("repeat");
            writer.WriteAttributeString("direction", "forward");
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
    }

    private void WriteRightBarLine(int barIndex)
    {
        var masterBar = score.MasterBars[barIndex];
        int endings = EndingsAt(barIndex);
        bool endingStops = endings != 0 && EndingsAt(barIndex + 1) != endings;
        if (!masterBar.IsRepeatEnd && !endingStops)
        {
            return;
        }

        writer.WriteStartElement("barline");
        writer.WriteAttributeString("location", "right");
        if (masterBar.IsRepeatEnd)
        {
            writer.WriteElementString("bar-style", "light-heavy");
        }

        if (endingStops)
        {
            WriteEnding(endings, masterBar.IsRepeatEnd ? "stop" : "discontinue");
        }

        if (masterBar.IsRepeatEnd)
        {
            writer.WriteStartElement("repeat");
            writer.WriteAttributeString("direction", "backward");
            writer.WriteAttributeString("times", ((int)masterBar.RepeatCount).ToString(CultureInfo.InvariantCulture));
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
    }

    /// <summary>"1,2" for an ending played the first and second time.</summary>
    private void WriteEnding(int endings, string type)
    {
        var numbers = Enumerable.Range(0, MusicXmlEndings.HighestEndingBit).Where(bit => (endings & (1 << bit)) != 0).Select(bit => (bit + 1).ToString(CultureInfo.InvariantCulture));
        writer.WriteStartElement("ending");
        writer.WriteAttributeString("number", string.Join(",", numbers));
        writer.WriteAttributeString("type", type);
        writer.WriteEndElement();
    }

    // ----- Attributes: divisions, key, time, clef, tuning -----

    private void WriteAttributes(int barIndex)
    {
        var masterBar = score.MasterBars[barIndex];
        bool isFirst = barIndex == 0;
        bool timeChanges = isFirst || !SameTime(masterBar, score.MasterBars[barIndex - 1]);
        var keyStaves = Enumerable.Range(0, staves.Count).Where(index => HasBar(index, barIndex) && (isFirst || KeyChanges(staves[index], barIndex))).ToList();
        var clefStaves = Enumerable.Range(0, staves.Count).Where(index => HasBar(index, barIndex) && (isFirst || ClefChanges(staves[index], barIndex))).ToList();
        if (!timeChanges && keyStaves.Count == 0 && clefStaves.Count == 0)
        {
            return;
        }

        writer.WriteStartElement("attributes");
        if (isFirst)
        {
            writer.WriteElementString("divisions", timing.Divisions.ToString(CultureInfo.InvariantCulture));
        }

        keyStaves.ForEach(index => WriteKey(index, staves[index].Bars[barIndex]));
        if (timeChanges)
        {
            WriteTime(masterBar);
        }

        if (isFirst && WritesStaffNumbers)
        {
            writer.WriteElementString("staves", staves.Count.ToString(CultureInfo.InvariantCulture));
        }

        clefStaves.ForEach(index => WriteClef(index, ClefOf(staves[index], staves[index].Bars[barIndex])));
        if (isFirst)
        {
            WriteStaffDetails();
            WriteTransposition();
        }

        writer.WriteEndElement();
    }

    private bool HasBar(int staffIndex, int barIndex) => barIndex < staves[staffIndex].Bars.Count;

    private static bool SameTime(MasterBar first, MasterBar second) =>
        first.TimeSignatureNumerator == second.TimeSignatureNumerator && first.TimeSignatureDenominator == second.TimeSignatureDenominator;

    private static bool KeyChanges(Staff staff, int barIndex) =>
        FileKeyOf(staff.Bars[barIndex]) != FileKeyOf(staff.Bars[barIndex - 1]) || staff.Bars[barIndex].KeySignatureType != staff.Bars[barIndex - 1].KeySignatureType;

    /// <summary>The key the file states for a bar: a staff whose notes are written at another height has its written key, as MusicXML counts.</summary>
    private static KeySignature FileKeyOf(Bar bar) => MusicXmlNotes.WrittenShiftOf(bar.Staff) != 0 ? WrittenKeySignature.Shown(bar) : bar.KeySignature;

    private static bool ClefChanges(Staff staff, int barIndex) => ClefOf(staff, staff.Bars[barIndex]) != ClefOf(staff, staff.Bars[barIndex - 1]);

    private void WriteStaffNumber(int staffIndex)
    {
        if (WritesStaffNumbers)
        {
            writer.WriteAttributeString("number", (staffIndex + 1).ToString(CultureInfo.InvariantCulture));
        }
    }

    private void WriteKey(int staffIndex, Bar bar)
    {
        writer.WriteStartElement("key");
        WriteStaffNumber(staffIndex);
        writer.WriteElementString("fifths", ((int)FileKeyOf(bar)).ToString(CultureInfo.InvariantCulture));
        writer.WriteElementString("mode", bar.KeySignatureType == KeySignatureType.Minor ? "minor" : "major");
        writer.WriteEndElement();
    }

    private void WriteTime(MasterBar masterBar)
    {
        writer.WriteStartElement("time");
        writer.WriteElementString("beats", ((int)masterBar.TimeSignatureNumerator).ToString(CultureInfo.InvariantCulture));
        writer.WriteElementString("beat-type", ((int)masterBar.TimeSignatureDenominator).ToString(CultureInfo.InvariantCulture));
        writer.WriteEndElement();
    }

    private readonly record struct ClefMark(string Sign, int Line, int OctaveChange);

    /// <summary>A staff is written as tab when it has strings and its track is played on them.</summary>
    internal static bool IsTabStaff(Staff staff) => staff.IsStringed && InstrumentFamilies.PlaysOnStrings(staff.Track);

    /// <summary>A tab staff has the TAB clef, a drum staff has the percussion clef; any other staff has the clef of its bar.</summary>
    private static ClefMark ClefOf(Staff staff, Bar bar)
    {
        if (IsTabStaff(staff))
        {
            return new ClefMark("TAB", TabClefLine, 0);
        }

        if (staff.IsPercussion)
        {
            return new ClefMark("percussion", 0, 0);
        }

        int octaveChange = bar.ClefOttava switch
        {
            Ottavia._15ma => 2,
            Ottavia._8va => 1,
            Ottavia._8vb => -1,
            Ottavia._15mb => -2,
            _ => 0,
        };
        return bar.Clef switch
        {
            Clef.F4 => new ClefMark("F", 4, octaveChange),
            Clef.C3 => new ClefMark("C", 3, octaveChange),
            Clef.C4 => new ClefMark("C", 4, octaveChange),
            _ => new ClefMark("G", 2, octaveChange),
        };
    }

    private void WriteClef(int staffIndex, ClefMark clef)
    {
        writer.WriteStartElement("clef");
        WriteStaffNumber(staffIndex);
        writer.WriteElementString("sign", clef.Sign);
        if (clef.Line > 0)
        {
            writer.WriteElementString("line", clef.Line.ToString(CultureInfo.InvariantCulture));
        }

        if (clef.OctaveChange != 0)
        {
            writer.WriteElementString("clef-octave-change", clef.OctaveChange.ToString(CultureInfo.InvariantCulture));
        }

        writer.WriteEndElement();
    }

    /// <summary>The strings of each tab staff, the lowest string first (line 1), and its capo.</summary>
    private void WriteStaffDetails()
    {
        for (int staffIndex = 0; staffIndex < staves.Count; staffIndex++)
        {
            var staff = staves[staffIndex];
            if (!IsTabStaff(staff))
            {
                continue;
            }

            writer.WriteStartElement("staff-details");
            WriteStaffNumber(staffIndex);
            writer.WriteElementString("staff-lines", staff.Tuning.Count.ToString(CultureInfo.InvariantCulture));
            for (int line = 1; line <= staff.Tuning.Count; line++)
            {
                WriteTuning(line, (int)staff.Tuning[staff.Tuning.Count - line]);
            }

            if (staff.Capo > 0)
            {
                writer.WriteElementString("capo", ((int)staff.Capo).ToString(CultureInfo.InvariantCulture));
            }

            writer.WriteEndElement();
        }
    }

    private void WriteTuning(int line, int pitch)
    {
        var spelled = MusicXmlPitch.Spell(pitch, useFlats: false);
        writer.WriteStartElement("staff-tuning");
        writer.WriteAttributeString("line", line.ToString(CultureInfo.InvariantCulture));
        writer.WriteElementString("tuning-step", spelled.Step);
        if (spelled.Alter != 0)
        {
            writer.WriteElementString("tuning-alter", spelled.Alter.ToString(CultureInfo.InvariantCulture));
        }

        writer.WriteElementString("tuning-octave", spelled.Octave.ToString(CultureInfo.InvariantCulture));
        writer.WriteEndElement();
    }

    /// <summary>A staff written higher or lower than it sounds (alphaTab's display shift) says so, and its notes are written at the written pitch.</summary>
    private void WriteTransposition()
    {
        for (int staffIndex = 0; staffIndex < staves.Count; staffIndex++)
        {
            // MusicXML adds the transposition to the written pitch to get the sound; WrittenShiftOf goes the other way.
            int shift = -MusicXmlNotes.WrittenShiftOf(staves[staffIndex]);
            if (shift == 0)
            {
                continue;
            }

            writer.WriteStartElement("transpose");
            WriteStaffNumber(staffIndex);
            writer.WriteElementString("chromatic", (shift % MusicLimits.SemitonesPerOctave).ToString(CultureInfo.InvariantCulture));
            writer.WriteElementString("octave-change", (shift / MusicLimits.SemitonesPerOctave).ToString(CultureInfo.InvariantCulture));
            writer.WriteEndElement();
        }
    }

    // ----- Voices -----

    /// <summary>Every voice of every staff of the bar one after another, each back at the start of the bar; the first part also holds the bar's tempo.</summary>
    private void WriteVoices(int barIndex)
    {
        var tempos = TemposOfPart(barIndex);
        int previousLength = -1;
        for (int staffIndex = 0; staffIndex < staves.Count; staffIndex++)
        {
            if (barIndex >= staves[staffIndex].Bars.Count)
            {
                continue;
            }

            var bar = staves[staffIndex].Bars[barIndex];
            // A bar marked "repeat the previous bar" is written with the notes it plays; its key and signs stay its own.
            var played = SimileWriter.PlayedBar(bar);
            for (int voiceIndex = 0; voiceIndex < played.Voices.Count && voiceIndex < VoicesPerStaff; voiceIndex++)
            {
                var beats = ContentBeatsOf(played.Voices[voiceIndex]);
                if (beats.Count == 0)
                {
                    continue;
                }

                if (previousLength >= 0)
                {
                    WriteDuration("backup", previousLength);
                }

                previousLength = WriteVoice(beats, bar, staffIndex, voiceIndex, tempos);
            }

            CountNotesOfHighVoices(played);
        }

        WriteTemposWithoutBeat(tempos, end: Math.Max(previousLength, 0));
    }

    /// <summary>MusicXML keeps four voices for a staff here; the notes of any further one are named in the notice.</summary>
    private void CountNotesOfHighVoices(Bar bar)
    {
        foreach (var note in bar.Voices.Skip(VoicesPerStaff).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes))
        {
            dropped.Add(HighVoiceNoteName);
        }
    }

    /// <summary>The beats that are written: no grace notes (counted as left out) and no empty space at the end of the voice.</summary>
    private List<Beat> ContentBeatsOf(Voice voice)
    {
        var beats = new List<Beat>();
        foreach (var beat in voice.Beats)
        {
            if (beat.GraceType == GraceType.None)
            {
                beats.Add(beat);
            }
            else
            {
                dropped.Add(GraceNoteName);
            }
        }

        while (beats.Count > 0 && beats[^1].IsEmpty)
        {
            beats.RemoveAt(beats.Count - 1);
        }

        return beats;
    }

    /// <summary>Writes the beats of one voice; returns their length in units.</summary>
    private int WriteVoice(List<Beat> beats, Bar bar, int staffIndex, int voiceIndex, List<BarTempo> tempos)
    {
        var slot = new MusicXmlSlot(
            VoiceNumber: staffIndex * VoicesPerStaff + voiceIndex + 1,
            StaffNumber: WritesStaffNumbers ? staffIndex + 1 : 0,
            UsesFlats: (int)FileKeyOf(bar) < 0,
            WrittenBar: bar);
        int position = 0;
        foreach (var beat in beats)
        {
            WriteTemposAt(beat, tempos);
            int duration = timing.DurationOf(beat);
            WriteBeat(beat, slot with { Duration = duration });
            position += duration;
        }

        return position;
    }

    private void WriteBeat(Beat beat, MusicXmlSlot slot)
    {
        if (beat.IsEmpty)
        {
            WriteDuration("forward", slot.Duration);
            return;
        }

        if (beat.Notes.Count == 0)
        {
            notes.WriteRest(beat, slot);
            return;
        }

        for (int index = 0; index < beat.Notes.Count; index++)
        {
            notes.WriteNote(beat, beat.Notes[index], isChord: index > 0, slot);
        }
    }

    private void WriteDuration(string elementName, int duration)
    {
        writer.WriteStartElement(elementName);
        writer.WriteElementString("duration", duration.ToString(CultureInfo.InvariantCulture));
        writer.WriteEndElement();
    }

    // ----- Tempo -----

    private readonly record struct BarTempo(double Ticks, double Bpm, bool IsVisible);

    /// <summary>The tempos of the bar with the tick of the bar they start at; a song with no tempo mark in its first bar starts at the song's tempo.</summary>
    private List<BarTempo> TemposOfPart(int barIndex) => partNumber == 1 ? TemposOf(barIndex) : [];

    private List<BarTempo> TemposOf(int barIndex)
    {
        var masterBar = score.MasterBars[barIndex];
        double barTicks = masterBar.CalculateDuration(respectAnacrusis: false);
        var tempos = masterBar.TempoAutomations.OrderBy(automation => automation.RatioPosition)
            .Select(automation => new BarTempo(automation.RatioPosition * barTicks, automation.Value, automation.IsVisible))
            .ToList();
        if (barIndex == 0 && tempos.Count == 0 && score.Tempo > 0)
        {
            tempos.Add(new BarTempo(0, score.Tempo, IsVisible: true));
        }

        return tempos;
    }

    /// <summary>Writes the tempos that stand where the beat starts, and takes them out of the list.</summary>
    private void WriteTemposAt(Beat beat, List<BarTempo> tempos)
    {
        var here = tempos.Where(tempo => StandsAt(tempo, beat)).ToList();
        foreach (var tempo in here)
        {
            WriteTempo(tempo);
            tempos.Remove(tempo);
        }
    }

    /// <summary>alphaTab's own start of a beat is a few ticks early behind a group of 7, 9, 11 or 13; a tempo of the beat is kept there or at the written start.</summary>
    private static bool StandsAt(BarTempo tempo, Beat beat)
    {
        double written = Math.Round(TupletTime.StartInBar(beat));
        return tempo.Ticks >= Math.Min(beat.DisplayStart, written) - 0.5 && tempo.Ticks <= Math.Max(beat.DisplayStart, written) + 0.5;
    }

    /// <summary>
    /// The tempos that no beat starts at, each at its exact place: the file goes back or forward to it, and ends where the last voice ended
    /// (<paramref name="end"/>, in units; 0 in a bar with nothing written).
    /// </summary>
    private void WriteTemposWithoutBeat(List<BarTempo> tempos, int end)
    {
        int position = end;
        foreach (var tempo in tempos)
        {
            int place = timing.UnitsOf(tempo.Ticks);
            Move(position, place);
            WriteTempo(tempo);
            position = place;
        }

        if (position < end)
        {
            Move(position, end);
        }
    }

    private void Move(int from, int to)
    {
        if (to != from)
        {
            WriteDuration(to > from ? "forward" : "backup", Math.Abs(to - from));
        }
    }

    private void WriteTempo(BarTempo tempo)
    {
        string text = tempo.Bpm.ToString("0.###", CultureInfo.InvariantCulture);
        writer.WriteStartElement("direction");
        writer.WriteAttributeString("placement", "above");
        writer.WriteStartElement("direction-type");
        writer.WriteStartElement("metronome");
        if (!tempo.IsVisible)
        {
            writer.WriteAttributeString("print-object", "no");
        }

        writer.WriteElementString("beat-unit", "quarter");
        writer.WriteElementString("per-minute", text);
        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.WriteStartElement("sound");
        writer.WriteAttributeString("tempo", text);
        writer.WriteEndElement();
        writer.WriteEndElement();
    }
}
