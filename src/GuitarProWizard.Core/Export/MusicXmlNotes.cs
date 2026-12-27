using System.Globalization;
using System.Xml;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Export;

/// <summary>Where a beat is written: its length in units, the voice and staff numbers (0 = the part has one staff), the spelling of its bar and the bar itself (a bar with the percent sign holds beats of another bar).</summary>
internal readonly record struct MusicXmlSlot(int VoiceNumber, int StaffNumber, Bar WrittenBar, int Duration = 0, bool StartsTuplet = false, bool EndsTuplet = false);

/// <summary>The notes and rests of one part (<see cref="MusicXmlWriter"/> says what is written for a note).</summary>
internal sealed class MusicXmlNotes(XmlWriter writer, MusicXmlDropped dropped, int partNumber)
{
    private const int LowestWrittenPitch = 12;
    private const int HighestWrittenPitch = 131;
    private const int OctaveOfMidiZero = -1;
    private const int TopStaffLinePosition = 38;
    private const int DefaultDrumStaffLine = 3;
    private const int StepsPerOctave = 7;
    private const string Steps = "CDEFGAB";
    private const string OutOfRange = "A note in this song is lower than C0 or higher than B9, which MusicXML cannot hold. Nothing was written.";

    /// <summary>How many semitones the staff is written above its sound (its notes are written at the written pitch); 0 for a tab or drum staff.</summary>
    public static int WrittenShiftOf(Staff staff) => MusicXmlPart.IsTabStaff(staff) || staff.IsPercussion ? 0 : -(int)staff.DisplayTranspositionPitch;

    public void WriteRest(Beat beat, MusicXmlSlot slot)
    {
        writer.WriteStartElement("note");
        WriteEmpty("rest");
        WriteNumber("duration", slot.Duration);
        WriteShape(beat, slot);
        if (slot.StartsTuplet || slot.EndsTuplet)
        {
            writer.WriteStartElement("notations");
            WriteTupletSigns(slot.StartsTuplet, slot.EndsTuplet);
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
    }

    // The sign of a tuplet on the page; its length is in time-modification.
    private void WriteTupletSigns(bool starts, bool ends)
    {
        WriteTupletSign(starts, "start");
        WriteTupletSign(ends, "stop");
    }

    private void WriteTupletSign(bool isThere, string type)
    {
        if (!isThere)
        {
            return;
        }

        writer.WriteStartElement("tuplet");
        writer.WriteAttributeString("type", type);
        writer.WriteEndElement();
    }

    /// <summary>A rest of a plain length, in place of a longer one.</summary>
    public void WritePlainRest(Duration length, int dots, MusicXmlSlot slot)
    {
        writer.WriteStartElement("note");
        WriteEmpty("rest");
        WriteNumber("duration", slot.Duration);
        WriteWrittenLength(length, dots, slot);
        WriteStaff(slot);
        writer.WriteEndElement();
    }

    public void WriteNote(Beat beat, Note note, bool isChord, MusicXmlSlot slot)
    {
        CountLeftOut(beat, note, isFirstNote: !isChord);
        // A tied note sounds as the note it is tied from, whatever fret a file gives it.
        var sounding = MusicReader.TieStart(note);
        writer.WriteStartElement("note");
        if (isChord)
        {
            WriteEmpty("chord");
        }

        if (note.IsPercussion)
        {
            // The drum of the first hit, so both ends of a tie stand on one line.
            WriteUnpitched(sounding);
        }
        else
        {
            // A tied note is spelled as the note it is tied from, also across a change of key.
            WritePitch(sounding, note.IsTieDestination ? sounding.Beat.Voice.Bar : slot.WrittenBar);
        }

        WriteNumber("duration", slot.Duration);
        var ties = (Stops: PlayedTies.IsHeldFromBefore(slot.WrittenBar, note) && IsWritten(note.TieOrigin),
            Starts: PlayedTies.IsHeldIntoNext(slot.WrittenBar, note) && IsWritten(note.TieDestination));
        WriteTies(ties);
        if (note.IsPercussion)
        {
            writer.WriteStartElement("instrument");
            writer.WriteAttributeString("id", MusicXmlPart.InstrumentId(partNumber, MusicReader.SoundingPitch(sounding)));
            writer.WriteEndElement();
        }

        var drum = RimShots.DrumOf(note);
        WriteShape(beat, slot, drum is null ? null : KitMap.MusicXmlHeadOf(drum));
        WriteNotations(note, sounding, ties, (Starts: slot.StartsTuplet && !isChord, Ends: slot.EndsTuplet && !isChord));
        writer.WriteEndElement();
    }

    private void WriteEmpty(string name)
    {
        writer.WriteStartElement(name);
        writer.WriteEndElement();
    }

    private void WriteNumber(string name, int number) => writer.WriteElementString(name, number.ToString(CultureInfo.InvariantCulture));

    // ----- Pitch -----

    private void WritePitch(Note sounding, Bar keyBar)
    {
        int pitch = (int)sounding.RealValue + WrittenShiftOf(sounding.Beat.Voice.Bar.Staff);
        if (pitch < LowestWrittenPitch || pitch > HighestWrittenPitch)
        {
            throw new InvalidDataException(OutOfRange);
        }

        var spelled = MusicXmlPitch.Spell(pitch, MusicXmlPart.FileKeyOf(keyBar), sounding.AccidentalMode);
        writer.WriteStartElement("pitch");
        writer.WriteElementString("step", spelled.Step);
        if (spelled.Alter != 0)
        {
            WriteNumber("alter", spelled.Alter);
        }

        WriteNumber("octave", spelled.Octave);
        writer.WriteEndElement();
    }

    /// <summary>A drum note stands where its drum is drawn on the drum staff (the top line is F5); the instrument id names the drum.</summary>
    private void WriteUnpitched(Note note)
    {
        var articulations = note.Beat.Voice.Bar.Staff.Track.PercussionArticulations;
        int index = (int)note.PercussionArticulation;
        int staffLine = index >= 0 && index < articulations.Count ? (int)Math.Round(articulations[index].StaffLine) : DefaultDrumStaffLine;
        int position = Math.Max(0, TopStaffLinePosition - staffLine);
        writer.WriteStartElement("unpitched");
        writer.WriteElementString("display-step", Steps.Substring(position % StepsPerOctave, 1));
        WriteNumber("display-octave", position / StepsPerOctave);
        writer.WriteEndElement();
    }

    // ----- Length, ties -----

    /// <summary>The voice, the kind of note, its dots, its tuplet, its head and its staff, in the order the format asks for.</summary>
    private void WriteShape(Beat beat, MusicXmlSlot slot, string? noteHead = null)
    {
        WriteWrittenLength(beat.Duration, (int)beat.Dots, slot);
        if (beat.HasTuplet && beat.TupletDenominator > 0)
        {
            writer.WriteStartElement("time-modification");
            WriteNumber("actual-notes", (int)beat.TupletNumerator);
            WriteNumber("normal-notes", (int)beat.TupletDenominator);
            writer.WriteEndElement();
        }

        if (noteHead is not null)
        {
            writer.WriteElementString("notehead", noteHead);
        }

        WriteStaff(slot);
    }

    private void WriteWrittenLength(Duration length, int dots, MusicXmlSlot slot)
    {
        WriteNumber("voice", slot.VoiceNumber);
        writer.WriteElementString("type", TypeNameOf(length));
        for (int dot = 0; dot < dots; dot++)
        {
            WriteEmpty("dot");
        }
    }

    private void WriteStaff(MusicXmlSlot slot)
    {
        if (slot.StaffNumber > 0)
        {
            WriteNumber("staff", slot.StaffNumber);
        }
    }

    private static string TypeNameOf(Duration duration) => (int)duration switch
    {
        -4 => "long",
        -2 => "breve",
        1 => "whole",
        2 => "half",
        4 => "quarter",
        8 => "eighth",
        16 => "16th",
        32 => "32nd",
        64 => "64th",
        128 => "128th",
        256 => "256th",
        _ => "quarter",
    };

    private void WriteTies((bool Stops, bool Starts) ties)
    {
        WriteTie(ties.Stops, "stop");
        WriteTie(ties.Starts, "start");
    }

    private void WriteTie(bool isTied, string type)
    {
        if (!isTied)
        {
            return;
        }

        writer.WriteStartElement("tie");
        writer.WriteAttributeString("type", type);
        writer.WriteEndElement();
    }

    // ----- Notations: ties, slides, technical marks -----

    private void WriteNotations(Note note, Note sounding, (bool Stops, bool Starts) ties, (bool Starts, bool Ends) tuplet)
    {
        bool isTied = ties.Stops || ties.Starts;
        var arriving = note.SlideOrigin is { } from && IsSlideStart(from) ? from : null;
        bool hasSlide = IsSlideStart(note) || arriving is not null;
        var technical = TechnicalMarksOf(note, sounding);
        if (!isTied && !hasSlide && technical.Count == 0 && !tuplet.Starts && !tuplet.Ends)
        {
            return;
        }

        writer.WriteStartElement("notations");
        WriteTied(ties.Stops, "stop");
        WriteTied(ties.Starts, "start");
        WriteTupletSigns(tuplet.Starts, tuplet.Ends);
        // The slide that arrives ends before the next one starts: in a run of slides both have the same number.
        WriteSlide(arriving, "stop");
        WriteSlide(IsSlideStart(note) ? note : null, "start");
        // A slur over the two notes makes a slide a legato slide (the second note is not struck); it has the slide's number.
        WriteSlur(IsLegato(arriving) ? arriving : null, "stop");
        WriteSlur(IsSlideStart(note) && IsLegato(note) ? note : null, "start");
        if (technical.Count > 0)
        {
            writer.WriteStartElement("technical");
            technical.ForEach(mark => mark());
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
    }

    private void WriteTied(bool isTied, string type)
    {
        if (!isTied)
        {
            return;
        }

        writer.WriteStartElement("tied");
        writer.WriteAttributeString("type", type);
        writer.WriteEndElement();
    }

    /// <summary>
    /// A grace note is not written, so a slide, hammer-on, pull-off or tie to or from one would have only one of its two ends in the file.
    /// Without a note there is nothing to leave out.
    /// </summary>
    private static bool IsWritten(Note? note) => note is null || note.Beat.GraceType == GraceType.None;

    /// <summary>A slide between two notes of the file; an end without its other end would join another slide.</summary>
    private static bool IsSlideStart(Note note) =>
        note.SlideOutType is SlideOutType.Shift or SlideOutType.Legato && note.SlideTarget is { } target
        && IsWritten(note) && IsWritten(target);

    /// <summary>The number that joins the two ends of a slide, hammer-on or pull-off: the string of the note it starts on (without strings, its place in the chord).</summary>
    private static int MarkNumberOf(Note start) => start.IsStringed ? (int)start.String : start.Beat.Notes.IndexOf(start) + 1;

    private void WriteSlide(Note? start, string type)
    {
        if (start is null)
        {
            return;
        }

        writer.WriteStartElement("slide");
        writer.WriteAttributeString("type", type);
        writer.WriteAttributeString("number", MarkNumberOf(start).ToString(CultureInfo.InvariantCulture));
        if (type == "start")
        {
            writer.WriteAttributeString("line-type", "solid");
        }

        writer.WriteEndElement();
    }

    private static bool IsLegato(Note? note) => note?.SlideOutType == SlideOutType.Legato;

    private void WriteSlur(Note? start, string type)
    {
        if (start is null)
        {
            return;
        }

        writer.WriteStartElement("slur");
        writer.WriteAttributeString("type", type);
        writer.WriteAttributeString("number", MarkNumberOf(start).ToString(CultureInfo.InvariantCulture));
        writer.WriteEndElement();
    }

    /// <summary>What goes into the note's technical element, each as the call that writes it: the string and fret of a tab note, hammer-on, pull-off, bend and harmonic.</summary>
    private List<Action> TechnicalMarksOf(Note note, Note sounding)
    {
        var marks = new List<Action>();
        var staff = sounding.Beat.Voice.Bar.Staff;
        int stringNumber = staff.Tuning.Count - (int)sounding.String + 1;
        // A file can give a fret below 0, which MusicXML cannot hold: the pitch stays, and another program finds a place for it.
        if (MusicXmlPart.IsTabStaff(staff) && sounding.IsStringed && stringNumber >= 1 && stringNumber <= staff.Tuning.Count && sounding.Fret >= 0)
        {
            marks.Add(() => WriteNumber("string", stringNumber));
            marks.Add(() => WriteNumber("fret", (int)sounding.Fret));
        }

        if (note.HammerPullOrigin is { } origin && IsWritten(origin))
        {
            marks.Add(() => WriteHammerOrPull(HammerPullName(origin, note), "stop", MarkNumberOf(origin)));
        }

        if (note.IsHammerPullOrigin && note.HammerPullDestination is { } target && IsWritten(target))
        {
            marks.Add(() => WriteHammerOrPull(HammerPullName(note, target), "start", MarkNumberOf(note)));
        }

        marks.AddRange(BendStepsOf(note).Select(step => (Action)(() => WriteBend(step))));
        if (note.HarmonicType != HarmonicType.None)
        {
            marks.Add(() => WriteHarmonic(note.HarmonicType));
        }

        return marks;
    }

    /// <summary>"pull-off" when the note it goes to is lower, else "hammer-on".</summary>
    private static string HammerPullName(Note from, Note to) =>
        MusicReader.SoundingPitch(to) < MusicReader.SoundingPitch(from) ? "pull-off" : "hammer-on";

    private void WriteHammerOrPull(string name, string type, int number)
    {
        writer.WriteStartElement(name);
        writer.WriteAttributeString("type", type);
        writer.WriteAttributeString("number", number.ToString(CultureInfo.InvariantCulture));
        writer.WriteEndElement();
    }

    private void WriteHarmonic(HarmonicType type)
    {
        writer.WriteStartElement("harmonic");
        WriteEmpty(type == HarmonicType.Natural ? "natural" : "artificial");
        writer.WriteEndElement();
    }

    private readonly record struct BendStep(double Semitones, bool IsPreBend, bool IsRelease);

    /// <summary>
    /// The bend as steps one after another: a bend that starts raised is a pre-bend, then each rise is a bend and each fall a release (the points are in quarter tones,
    /// MusicXML counts semitones). Where in the note each step happens is not written. A tied note goes on from where the bend before it ends.
    /// </summary>
    private static List<BendStep> BendStepsOf(Note note)
    {
        var steps = new List<BendStep>();
        var points = note.BendPoints?.OrderBy(point => point.Offset).ToList() ?? [];
        double? heldFrom = note.IsTieDestination ? Loading.MusicXmlHeldBendFixer.HeightBefore(note) : null;
        double level = heldFrom ?? 0;
        for (int index = 0; index < points.Count; index++)
        {
            double change = points[index].Value - level;
            level = points[index].Value;
            if (change == 0)
            {
                continue;
            }

            bool isPreBend = index == 0 && change > 0 && heldFrom is null;
            // MusicXML gives the way down a negative number.
            steps.Add(new BendStep(change / 2, isPreBend, IsRelease: change < 0));
        }

        return steps;
    }

    private void WriteBend(BendStep step)
    {
        writer.WriteStartElement("bend");
        writer.WriteElementString("bend-alter", step.Semitones.ToString("0.##", CultureInfo.InvariantCulture));
        if (step.IsPreBend)
        {
            WriteEmpty("pre-bend");
        }

        if (step.IsRelease)
        {
            WriteEmpty("release");
        }

        writer.WriteEndElement();
    }

    // ----- What is left out -----

    /// <summary>Counts what the note and its beat carry that the file does not hold (the beat's marks are counted once, with its first note).</summary>
    private void CountLeftOut(Beat beat, Note note, bool isFirstNote)
    {
        CountIf(note.IsPalmMute, "palm mute");
        CountIf(note.IsLetRing, "let ring");
        CountIf(note.IsStaccato, "staccato");
        CountIf(note.Accentuated != AccentuationType.None, "accent");
        CountIf(note.Vibrato != VibratoType.None, "vibrato");
        CountIf(note.IsGhost, "ghost note");
        CountIf(note.IsDead, "dead note");
        CountIf(note.TrillValue >= 0, "trill");
        CountIf(note.Ornament != NoteOrnament.None, "ornament");
        CountIf(note.IsLeftHandTapped, "left-hand tap");
        CountIf(note.IsSlurOrigin, "slur");
        CountIf(note.LeftHandFinger is not (Fingers.Unknown or Fingers.NoOrDead), "fingering");
        CountIf(note.RightHandFinger is not (Fingers.Unknown or Fingers.NoOrDead), "fingering");
        CountIf(note.HarmonicType is not (HarmonicType.None or HarmonicType.Natural or HarmonicType.Artificial), "kind of harmonic (written as artificial)");
        CountIf(note.SlideInType != SlideInType.None, "slide into a note");
        CountIf(note.SlideOutType != SlideOutType.None && !IsSlideStart(note), "slide out of a note");
        // Their General MIDI numbers are those of the open hi-hat and the snare, so another program plays those.
        CountIf(HiHatStates.Of(note) == HiHatState.HalfOpen, "half-open hi-hat");
        CountIf(RimShots.IsRimShotHit(note), "rim shot");
        if (!isFirstNote)
        {
            return;
        }

        CountIf(beat.Vibrato != VibratoType.None, "vibrato");
        // The notes' own marks are counted above; a beat has them too, so only a mark that stands on the beat alone counts here.
        CountIf(beat.IsPalmMute && !beat.Notes.Any(marked => marked.IsPalmMute), "palm mute");
        CountIf(beat.IsLetRing && !beat.Notes.Any(marked => marked.IsLetRing), "let ring");
        CountIf(beat.Slap || beat.Pop || beat.Tap, "slap, pop or tap");
        CountIf(beat.HasWhammyBar, "whammy bar");
        CountIf(beat.BrushType != BrushType.None, "brush or arpeggio");
        CountIf(beat.IsTremolo, "tremolo picking");
        CountIf(beat.FadeIn, "fade in");
        CountIf(beat.PickStroke != PickStroke.None, "pick stroke");
        CountIf(beat.BarreShape != BarreShape.None, "barre line");
        CountIf(beat.Golpe != GolpeType.None, "golpe");
        CountIf(beat.Rasgueado != Rasgueado.None, "rasgueado");
        CountIf(beat.WahPedal != WahPedal.None, "wah");
        CountIf(beat.Fade == FadeType.FadeOut, "fade out");
        CountIf(beat.Fade == FadeType.VolumeSwell, "volume swell");
        // Slurs of Guitar Pro songs and of the Editor: a run of slurred beats is one slur.
        CountIf(StartsSlurRun(beat), "slur");
    }

    private static bool StartsSlurRun(Beat beat)
    {
        if (!beat.IsLegatoOrigin)
        {
            return false;
        }

        var before = BarRules.BeatBefore(beat);
        while (before is not null && before.GraceType != GraceType.None)
        {
            before = BarRules.BeatBefore(before);
        }

        return before is not { IsLegatoOrigin: true };
    }

    private void CountIf(bool isLeftOut, string name)
    {
        if (isLeftOut)
        {
            dropped.Add(name);
        }
    }
}
