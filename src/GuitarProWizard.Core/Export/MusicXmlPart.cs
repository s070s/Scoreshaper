using System.Globalization;
using System.Xml;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Maps;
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
    private readonly SongMap map;
    private readonly Dictionary<Beat, ChordMark> printedChords;
    private readonly List<ChordMark> textChords;

    public MusicXmlPart(XmlWriter writer, Score score, Track track, int partNumber, MusicXmlDropped dropped)
    {
        this.writer = writer;
        this.score = score;
        this.partNumber = partNumber;
        this.dropped = dropped;
        staves = [.. track.Staves];
        map = SongMap.Read(score);
        var marks = MapChordNames.Read(score, map.Ruler);
        printedChords = marks.Where(mark => mark.TextPart is null).ToDictionary(mark => mark.Beat);
        textChords = [.. marks.Where(mark => mark.TextPart is not null)];
        var beats = staves.SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats);
        var tempoTicks = Enumerable.Range(0, score.MasterBars.Count).SelectMany(SignsOfPart).Select(sign => sign.Ticks);
        var barTicks = score.MasterBars.Where(masterBar => !masterBar.IsAnacrusis).Select(BarTicksOf);
        var cutRestTicks = Enumerable.Range(0, score.MasterBars.Count).SelectMany(CutRestTicksOf);
        timing = new MusicXmlTiming(beats, barTicks.Concat(cutRestTicks), tempoTicks);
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
        WriteSwing(barIndex);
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
        // The last bar closes the song with its own line, and a repeat or ending draws its own.
        bool isDouble = SetBarlineCommand.IsShownDouble(score, barIndex) && !masterBar.IsRepeatEnd && !endingStops && barIndex < score.MasterBars.Count - 1;
        if (!masterBar.IsRepeatEnd && !endingStops && !isDouble)
        {
            return;
        }

        writer.WriteStartElement("barline");
        writer.WriteAttributeString("location", "right");
        if (masterBar.IsRepeatEnd)
        {
            writer.WriteElementString("bar-style", "light-heavy");
        }

        if (isDouble)
        {
            writer.WriteElementString("bar-style", "light-light");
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

    // ----- Swing -----

    /// <summary>A sign stands where the feel changes: MusicXML keeps it until the next one.</summary>
    private void WriteSwing(int barIndex)
    {
        var feel = score.MasterBars[barIndex].TripletFeel;
        var before = barIndex == 0 ? TripletFeel.NoTripletFeel : score.MasterBars[barIndex - 1].TripletFeel;
        if (feel == before)
        {
            return;
        }

        writer.WriteStartElement("sound");
        writer.WriteStartElement("swing");
        WriteSwingFeel(feel);
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private void WriteSwingFeel(TripletFeel feel)
    {
        var (first, second, type) = feel switch
        {
            TripletFeel.Triplet8th => (2, 1, "eighth"),
            TripletFeel.Dotted8th => (3, 1, "eighth"),
            TripletFeel.Scottish8th => (1, 3, "eighth"),
            TripletFeel.Triplet16th => (2, 1, "16th"),
            TripletFeel.Dotted16th => (3, 1, "16th"),
            TripletFeel.Scottish16th => (1, 3, "16th"),
            _ => (0, 0, ""),
        };
        if (type.Length == 0)
        {
            writer.WriteStartElement("straight");
            writer.WriteEndElement();
            return;
        }

        writer.WriteElementString("first", first.ToString(CultureInfo.InvariantCulture));
        writer.WriteElementString("second", second.ToString(CultureInfo.InvariantCulture));
        writer.WriteElementString("swing-type", type);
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
        first.TimeSignatureNumerator == second.TimeSignatureNumerator && first.TimeSignatureDenominator == second.TimeSignatureDenominator
        && first.TimeSignatureCommon == second.TimeSignatureCommon;

    private static bool KeyChanges(Staff staff, int barIndex) =>
        FileKeyOf(staff.Bars[barIndex]) != FileKeyOf(staff.Bars[barIndex - 1]) || staff.Bars[barIndex].KeySignatureType != staff.Bars[barIndex - 1].KeySignatureType;

    /// <summary>The key the file states for a bar: a staff whose notes are written at another height has its written key, as MusicXML counts.</summary>
    internal static KeySignature FileKeyOf(Bar bar) => MusicXmlNotes.WrittenShiftOf(bar.Staff) != 0 ? WrittenKeySignature.Shown(bar) : bar.KeySignature;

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
        if (masterBar.TimeSignatureCommon)
        {
            // The C sign stands for 4/4, the struck C for 2/2.
            writer.WriteAttributeString("symbol", masterBar.TimeSignatureNumerator == 2 ? "cut" : "common");
        }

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
        var spelled = MusicXmlPitch.Spell(pitch, KeySignature.C, NoteAccidentalMode.Default);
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

    /// <summary>
    /// Every voice of every staff of the bar one after another, each back at the start of the bar; the first part also holds the bar's tempo. Other programs
    /// take a measure to be as long as its content, so it is filled up to the length of its bar; a pickup bar stays as long as its content.
    /// </summary>
    private void WriteVoices(int barIndex)
    {
        var signs = SignsOfPart(barIndex);
        var masterBar = score.MasterBars[barIndex];
        int? barEnd = masterBar.IsAnacrusis ? null : timing.UnitsOf(BarTicksOf(masterBar));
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

                previousLength = WriteVoice(beats, bar, staffIndex, voiceIndex, signs, barEnd);
                if (barEnd is { } end && timing.IsLonger(previousLength, end))
                {
                    dropped.AddLongBar(barIndex + 1);
                }
            }

            CountNotesOfHighVoices(played);
        }

        // The voice written last counts, not the longest: each voice begins with a "backup".
        int voiceEnd = Math.Max(previousLength, 0);
        bool isShort = barEnd is { } wanted && timing.IsLonger(wanted, voiceEnd);
        WriteSignsWithoutBeat(signs, voiceEnd, to: isShort ? barEnd!.Value : voiceEnd);
    }

    private static double BarTicksOf(MasterBar masterBar) => masterBar.CalculateDuration(respectAnacrusis: false);

    /// <summary>MusicXML keeps four voices for a staff here; the notes of any further one are named in the notice.</summary>
    private void CountNotesOfHighVoices(Bar bar)
    {
        foreach (var note in bar.Voices.Skip(VoicesPerStaff).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes))
        {
            dropped.Add(HighVoiceNoteName);
        }
    }

    /// <summary>The beats that are written; the grace notes are counted as left out.</summary>
    private List<Beat> ContentBeatsOf(Voice voice)
    {
        dropped.Add(GraceNoteName, voice.Beats.Count(beat => beat.GraceType != GraceType.None));
        return WrittenBeatsOf(voice);
    }

    /// <summary>The beats of the voice without its grace notes and without empty space at its end.</summary>
    private static List<Beat> WrittenBeatsOf(Voice voice)
    {
        var beats = voice.Beats.Where(beat => beat.GraceType == GraceType.None).ToList();
        while (beats.Count > 0 && beats[^1].IsEmpty)
        {
            beats.RemoveAt(beats.Count - 1);
        }

        return beats;
    }

    // ----- Rests past the end of the bar -----

    // Ticks: less than this is what alphaTab's rounding of a tuplet leaves over.
    private const double SmallestDifference = 2;

    /// <summary>The plain rests that make up these ticks of the rest; none for empty space, for a rest of a tuplet, or when no rests make them up.</summary>
    private static List<(int Ticks, Duration Duration, int Dots)> PlainRestsOf(Beat beat, double ticks)
    {
        if (beat.IsEmpty || beat.HasTuplet)
        {
            return [];
        }

        var pieces = BeatChunker.RestPieces((int)Math.Round(ticks));
        return Math.Abs(pieces.Sum(piece => piece.Ticks) - ticks) < SmallestDifference ? pieces : [];
    }

    /// <summary>The lengths of the plain rests that rests across the end of this bar are cut into: the part's unit has to hold them.</summary>
    private List<double> CutRestTicksOf(int barIndex)
    {
        var masterBar = score.MasterBars[barIndex];
        var lengths = new List<double>();
        if (masterBar.IsAnacrusis)
        {
            return lengths;
        }

        double barTicks = BarTicksOf(masterBar);
        var voices = staves.Where(staff => barIndex < staff.Bars.Count)
            .SelectMany(staff => SimileWriter.PlayedBar(staff.Bars[barIndex]).Voices.Take(VoicesPerStaff));
        foreach (var beats in voices.Select(WrittenBeatsOf))
        {
            int lastNote = beats.FindLastIndex(beat => beat.Notes.Count > 0);
            double position = 0;
            for (int index = 0; index < beats.Count; index++)
            {
                double length = MusicXmlTiming.TicksOf(beats[index]);
                if (index > lastNote && position < barTicks && position + length > barTicks)
                {
                    lengths.AddRange(PlainRestsOf(beats[index], barTicks - position).Select(piece => (double)piece.Ticks));
                }

                position += length;
            }
        }

        return lengths;
    }

    /// <summary>Writes a rest up to the end of the bar: in plain rests, else as empty time.</summary>
    private void WriteCutRest(Beat beat, MusicXmlSlot slot, int units)
    {
        var pieces = PlainRestsOf(beat, timing.TicksOfUnits(units));
        if (pieces.Count == 0)
        {
            WriteDuration("forward", units);
            return;
        }

        foreach (var (ticks, duration, dots) in pieces)
        {
            notes.WritePlainRest(duration, dots, slot with { Duration = timing.UnitsOf(ticks) });
        }
    }

    /// <summary>
    /// Writes the beats of one voice; returns their length in units. Behind the last note, rests and empty space past <paramref name="barEnd"/> are left
    /// out; a rest before a later note stays, or the note would move.
    /// </summary>
    private int WriteVoice(List<Beat> beats, Bar bar, int staffIndex, int voiceIndex, List<BarSign> signs, int? barEnd)
    {
        var slot = new MusicXmlSlot(
            VoiceNumber: staffIndex * VoicesPerStaff + voiceIndex + 1,
            StaffNumber: WritesStaffNumbers ? staffIndex + 1 : 0,
            WrittenBar: bar);
        int lastNote = beats.FindLastIndex(beat => beat.Notes.Count > 0);
        var (tupletStarts, tupletEnds) = TupletEdgesOf(beats, lastNote, barEnd);
        int position = 0;
        for (int index = 0; index < beats.Count; index++)
        {
            var beat = beats[index];
            int duration = timing.DurationOf(beat);
            int? cutAt = index > lastNote ? barEnd : null;
            if (cutAt is { } over && !timing.IsLonger(over, position))
            {
                continue;
            }

            WriteSignsAt(beat, signs);
            WriteChordName(beat, slot);
            if (cutAt is { } end && timing.IsLonger(position + duration, end))
            {
                WriteCutRest(beat, slot, end - position);
                position = end;
                continue;
            }

            WriteBeat(beat, slot with { Duration = duration, StartsTuplet = tupletStarts.Contains(beat), EndsTuplet = tupletEnds.Contains(beat) });
            position += duration;
        }

        return position;
    }

    /// <summary>
    /// The first and the last beat of each tuplet that come out as a note or a rest: empty space is only time, and so is the part of a tuplet
    /// that goes past the end of the bar.
    /// </summary>
    private (HashSet<Beat> Starts, HashSet<Beat> Ends) TupletEdgesOf(List<Beat> beats, int lastNote, int? barEnd)
    {
        var written = new List<Beat>();
        int position = 0;
        for (int index = 0; index < beats.Count; index++)
        {
            position += timing.DurationOf(beats[index]);
            bool isPastEnd = index > lastNote && barEnd is { } end && timing.IsLonger(position, end);
            if (!isPastEnd && !beats[index].IsEmpty)
            {
                written.Add(beats[index]);
            }
        }

        var groups = written.Where(beat => beat.HasTuplet && beat.TupletDenominator > 0).GroupBy(beat => beat.TupletGroup).ToList();
        return (groups.Select(group => group.First()).ToHashSet(), groups.Select(group => group.Last()).ToHashSet());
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

    // ----- Tempo, section, scales and chords -----

    /// <summary>Something the whole song has at a place of the bar, and how it is written; the first part holds it.</summary>
    private readonly record struct BarSign(double Ticks, Action Write);

    private List<BarSign> SignsOfPart(int barIndex)
    {
        if (partNumber != 1)
        {
            return [];
        }

        var section = map.Sections.Where(section => section.Bar == barIndex).Select(section => new BarSign(0, () => WriteDirection("rehearsal", section.Name)));
        var scales = map.Scales.Where(scale => scale.Place.Bar == barIndex).Select(scale => new BarSign(scale.Place.Tick, () => WriteDirection("words", TextOf(scale))));
        // The other chords of the map are the names printed above the beats, which every part writes with its own beats.
        var chords = textChords.Where(mark => mark.Place.Bar == barIndex).Select(mark => new BarSign(mark.Place.Tick, () => WriteHarmony(mark, staves[0], 0)));
        return [.. section, .. TemposOf(barIndex).Select(tempo => new BarSign(tempo.Ticks, () => WriteTempo(tempo))), .. scales, .. chords];
    }

    /// <summary>The scale, with its beat when it does not start with the bar: the reader finds its exact place again, also where no note starts.</summary>
    private string TextOf(MapScale scale)
    {
        double? beat = scale.Place.Tick == 0 ? null : 1 + ((double)scale.Place.Tick / map.Ruler.BeatTicks(scale.Place.Bar));
        return MapScaleText.Format(scale.Choice, beat);
    }

    private void WriteChordName(Beat beat, MusicXmlSlot slot)
    {
        // A bar that repeats the one before it has the names of its own beats only.
        if (beat.Voice.Bar == slot.WrittenBar && printedChords.TryGetValue(beat, out var mark))
        {
            WriteHarmony(mark, beat.Voice.Bar.Staff, slot.StaffNumber);
        }
    }

    private void WriteHarmony(ChordMark mark, Staff staff, int staffNumber)
    {
        bool usesFlats = FileKeyOf(staff.Bars[mark.Place.Bar]) < 0;
        MusicXmlHarmony.Write(writer, mark.Chord, mark.Name, MusicXmlNotes.WrittenShiftOf(staff), usesFlats, staffNumber);
    }

    private void WriteDirection(string element, string text)
    {
        writer.WriteStartElement("direction");
        writer.WriteAttributeString("placement", "above");
        writer.WriteStartElement("direction-type");
        writer.WriteElementString(element, MusicXmlWriter.Text(text));
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private readonly record struct BarTempo(double Ticks, double Bpm, bool IsVisible, string? Words);

    /// <summary>The tempos of the bar with the tick of the bar they start at; a song with no tempo mark in its first bar starts at the song's tempo.</summary>
    private List<BarTempo> TemposOf(int barIndex)
    {
        var masterBar = score.MasterBars[barIndex];
        double barTicks = masterBar.CalculateDuration(respectAnacrusis: false);
        var tempos = masterBar.TempoAutomations.OrderBy(automation => automation.RatioPosition)
            .Select(automation => new BarTempo(automation.RatioPosition * barTicks, automation.Value, automation.IsVisible, automation.Text))
            .ToList();
        if (barIndex == 0 && tempos.Count == 0 && score.Tempo > 0)
        {
            tempos.Add(new BarTempo(0, score.Tempo, IsVisible: true, Words: null));
        }

        return tempos;
    }

    /// <summary>Writes the signs that stand where the beat starts, and takes them out of the list.</summary>
    private static void WriteSignsAt(Beat beat, List<BarSign> signs)
    {
        var here = signs.Where(sign => StandsAt(sign, beat)).ToList();
        foreach (var sign in here)
        {
            sign.Write();
            signs.Remove(sign);
        }
    }

    /// <summary>alphaTab's own start of a beat is a few ticks early behind a group of 7, 9, 11 or 13; a tempo of the beat is kept there or at the written start.</summary>
    private static bool StandsAt(BarSign sign, Beat beat)
    {
        double written = Math.Round(TupletTime.StartInBar(beat));
        return sign.Ticks >= Math.Min(beat.DisplayStart, written) - 0.5 && sign.Ticks <= Math.Max(beat.DisplayStart, written) + 0.5;
    }

    /// <summary>
    /// The signs that no beat starts at, each at its exact place: from where the last voice ended (<paramref name="from"/>, in units; 0 in a bar with
    /// nothing written) the file goes back or forward to it, and ends at <paramref name="to"/>.
    /// </summary>
    private void WriteSignsWithoutBeat(List<BarSign> signs, int from, int to)
    {
        int position = from;
        foreach (var sign in signs.OrderBy(sign => sign.Ticks))
        {
            int place = timing.UnitsOf(sign.Ticks);
            Move(position, place);
            sign.Write();
            position = place;
        }

        if (position < to)
        {
            Move(position, to);
        }
    }

    private void Move(int from, int to)
    {
        if (to != from)
        {
            WriteDuration(to > from ? "forward" : "backup", Math.Abs(to - from));
        }
    }

    /// <summary>The words of a tempo mark ("Moderate"), in a direction of their own before the metronome's; a hidden mark has none.</summary>
    private void WriteTempoWords(BarTempo tempo)
    {
        if (!tempo.IsVisible || string.IsNullOrWhiteSpace(tempo.Words))
        {
            return;
        }

        WriteDirection("words", tempo.Words);
    }

    private void WriteTempo(BarTempo tempo)
    {
        WriteTempoWords(tempo);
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
