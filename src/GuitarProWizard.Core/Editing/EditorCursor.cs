using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>Which staff of a track typing goes to: the tab (a string and a fret) or the standard staff (a pitch).</summary>
public enum StaffKind
{
    Tab,
    Standard,
}

/// <summary>When the beat under the cursor starts in its bar, and how many grace notes of that moment stand before its main beat from the cursor on.</summary>
internal sealed record CursorMoment(int Bar, double Start, int GraceBeatsAfter);

/// <summary>Where the cursor was: the history keeps one for each change, so an undo or redo can bring the cursor back to it.</summary>
public sealed record CursorPlace(int Track, StaffKind Kind, int Bar, int Beat, int StringNumber, int Pitch, bool IsAtEnd, int Staff, int Voice);

/// <summary>
/// Where typing goes, and every keyboard move of it. It points into the active voice (voice 1 until <see cref="SetVoice"/>; a bar without that voice
/// shows voice 1) of one staff of the track (<see cref="StaffIndex"/>: a piano track can have two), by indexes, so it survives undo. After any change of the song call <see cref="Refresh"/>: the cursor moves to the nearest
/// spot that still exists. Strings are alphaTab's: 1 = lowest string, so "up" on the tab is the next number.
/// </summary>
public sealed class EditorCursor
{
    private const int MiddleC = 60;
    // Room for the start of a note in a triplet, which is not a whole number of ticks.
    private const double HalfTick = 0.5;

    private readonly Score score;
    private bool isAtEnd;
    private int staffPitch;
    // The staff and the string the person chose. A track that cannot show them shows what it can, and the choice stays for the next one.
    private StaffKind chosenKind;
    private int chosenString;
    private int staffIndex;
    // Where the last change of track or voice put the cursor, the moment it looked for and the beat it left: the next change looks for the same
    // moment, so going there and back ends on the same beat.
    private (int Bar, int Beat, double Start, Beat Left)? keptMoment;

    /// <summary>Starts at the chosen spot (clamped into the song). The staff kind stays until <see cref="SwitchStaff"/>.</summary>
    public EditorCursor(Score score, int track, StaffKind kind, int bar, int beat, int stringNumber = 1, int pitch = MiddleC)
    {
        this.score = score;
        Track = Math.Clamp(track, 0, score.Tracks.Count - 1);
        chosenKind = kind;
        isAtEnd = bar >= BarCount();
        Bar = bar;
        Beat = beat;
        chosenString = stringNumber;
        Pitch = pitch;
        Refresh();
    }

    public int Track { get; private set; }

    /// <summary>
    /// The staff of the track the cursor is in: 0 is the upper one, 1 the lower staff of a piano. <see cref="MoveTo"/> sets it, the track keys step through
    /// the staves, another track starts at its upper staff. Always a staff the track has, so a double staff taken back leaves the cursor in the upper one.
    /// </summary>
    public int StaffIndex => Math.Min(staffIndex, score.Tracks[TrackInSong].Staves.Count - 1);

    /// <summary>The staff itself: its strings, clef and notes are the ones typing works with.</summary>
    public Staff CurrentStaff => score.Tracks[TrackInSong].Staves[StaffIndex];

    /// <summary>The staff typing goes to; a track that shows only one of the two staves (a drum or piano track has no tab) always uses that one.</summary>
    public StaffKind Kind => ShownKind(chosenKind);

    /// <summary>The voice typing goes to (0 = voice 1): chosen with <see cref="SetVoice"/>, kept when the cursor moves to another bar.</summary>
    public int ActiveVoice { get; private set; }

    /// <summary>The active voice changed (a key, or a click on a note of another voice): the screen draws the music again when it fades the other voices.</summary>
    public event Action? ActiveVoiceChanged;

    /// <summary>The voice the cursor stands in: the active voice, or voice 1 (0) in a bar that does not have the active voice yet.</summary>
    public int VoiceIndex => isAtEnd ? ActiveVoice : VoiceIndexIn(Bar);

    /// <summary>The bar index; the number of bars when the cursor is at the end.</summary>
    public int Bar { get; private set; }

    /// <summary>The cursor's bar, or the last bar at the end: the bar a tool of the Bar menu works on.</summary>
    public int BarInSong => Math.Min(Bar, BarCount() - 1);

    public int Beat { get; private set; }

    /// <summary>The string for the tab (1 = lowest): the chosen one, or the nearest the staff has.</summary>
    public int StringNumber => Math.Clamp(chosenString, 1, Math.Max(1, StringCount()));

    /// <summary>The MIDI pitch for the standard staff; on a drum track the drum sound typing puts in or takes out (a drum of the kit).</summary>
    public int Pitch
    {
        get => IsOnDrums && !IsHitOfTheBeat(staffPitch) ? DrumKit.ChosenSound(CurrentStaff, staffPitch) : staffPitch;
        private set => staffPitch = value;
    }

    /// <summary>The cursor may stand on any drum the beat under it plays, also on one the kit pieces leave out.</summary>
    private bool IsHitOfTheBeat(int sound) => CurrentBeat?.Notes.Any(note => SoundOf(note) == sound) == true;

    /// <summary>The cursor is in a drum track.</summary>
    public bool IsOnDrums => CurrentStaff.IsPercussion;

    /// <summary>The position after the last beat of the last bar: typing there adds a bar.</summary>
    public bool IsAtEnd => isAtEnd;

    /// <summary>The beat the cursor is on, or null at the end.</summary>
    public BeatPosition? Position => isAtEnd ? null : new BeatPosition(TrackInSong, StaffIndex, Bar, VoiceIndexIn(Bar), Beat);

    /// <summary>The chord or rest under the cursor, or null at the end.</summary>
    public Beat? CurrentBeat => Position is null ? null : Selection.Find(score, Position);

    /// <summary>
    /// The place a command changes: <see cref="Position"/> when the bar has the chosen voice, else null. The voice-1 beat the cursor then stands
    /// on belongs to the moment only (moving, playing, chord names), not to the voice the musician chose.
    /// </summary>
    public BeatPosition? EditPosition => Position is { } place && HasActiveVoiceIn(Bar) ? place : null;

    /// <summary>The beat at <see cref="EditPosition"/>.</summary>
    public Beat? EditBeat => EditPosition is null ? null : CurrentBeat;

    /// <summary>Why a command has no beat here although the cursor shows one; "" when the bar has the chosen voice.</summary>
    public string MissingVoiceSentence =>
        Position is not null && EditPosition is null ? $"Bar {Bar + 1} has no voice {ActiveVoice + 1} yet: type a note or a rest first." : "";

    /// <summary>The note under the cursor (by string on the tab, by pitch on the staff). It is the same note on the other staff of the track, for the highlight there; null when the spot has none.</summary>
    public Note? MatchingNote =>
        CurrentBeat?.Notes.FirstOrDefault(note => Kind == StaffKind.Tab ? note.String == StringNumber : SoundOf(note) == Pitch);

    /// <summary>What the cursor's pitch means for a note: its sounding pitch, or its drum sound on a drum track.</summary>
    public static int SoundOf(Note note) => note.IsPercussion ? MusicReader.SoundingPitch(note) : (int)note.RealValue;

    public void NextBeat()
    {
        if (isAtEnd)
        {
            return;
        }

        keptMoment = null;
        if (Beat + 1 < BeatCount(Bar))
        {
            Beat++;
        }
        else if (Bar + 1 < BarCount())
        {
            GoTo(Bar + 1, 0);
        }
        else
        {
            isAtEnd = true;
            Refresh();
        }
    }

    public void PreviousBeat()
    {
        if (isAtEnd)
        {
            GoToLastBeat();
        }
        else if (Beat > 0)
        {
            keptMoment = null;
            Beat--;
        }
        else if (Bar > 0)
        {
            GoTo(Bar - 1, BeatCount(Bar - 1) - 1);
        }
    }

    /// <summary>The start of the next bar; stays in the last bar.</summary>
    public void NextBar()
    {
        if (!isAtEnd && Bar + 1 < BarCount())
        {
            GoTo(Bar + 1, 0);
        }
    }

    /// <summary>The start of the previous bar; from the end, the start of the last bar.</summary>
    public void PreviousBar()
    {
        if (isAtEnd)
        {
            GoTo(BarCount() - 1, 0);
        }
        else if (Bar > 0)
        {
            GoTo(Bar - 1, 0);
        }
    }

    /// <summary>The start of the next line; <paramref name="lineFirstBars"/> are the first bar of each line, from the page layout. Stays when there is no next line.</summary>
    public void NextLine(IReadOnlyList<int> lineFirstBars)
    {
        var next = lineFirstBars.Where(firstBar => firstBar > Bar && firstBar < BarCount()).Order().Cast<int?>().FirstOrDefault();
        if (!isAtEnd && next is not null)
        {
            GoTo(next.Value, 0);
        }
    }

    /// <summary>The start of the line before the one the cursor is in; stays on the first line.</summary>
    public void PreviousLine(IReadOnlyList<int> lineFirstBars)
    {
        var previous = lineFirstBars.Where(firstBar => firstBar < Bar).Order().Cast<int?>().LastOrDefault();
        if (previous is not null)
        {
            GoTo(previous.Value, 0);
        }
    }

    /// <summary>
    /// Moves to the spot a click found; the string or the pitch only when the click found one. A caller that does not choose a staff gives none
    /// (<paramref name="kind"/> is null), and the choice stays.
    /// </summary>
    public void MoveTo(Beat beat, StaffKind? kind, int? stringNumber, int? pitch)
    {
        Track = (int)beat.Voice.Bar.Staff.Track.Index;
        staffIndex = (int)beat.Voice.Bar.Staff.Index;
        // A click on a track with one staff says nothing about the choice between the two.
        if (ShowsBothStaves)
        {
            chosenKind = kind ?? chosenKind;
        }

        if (StringCount() > 0 && stringNumber is > 0)
        {
            chosenString = stringNumber.Value;
        }

        Pitch = pitch ?? Pitch;
        GoTo((int)beat.Voice.Bar.Index, (int)beat.Index);
    }

    /// <summary>
    /// Moves to the spot a click found, in its voice: a note of any voice, or a beat found in voice 2 to 4, makes that voice the active one; an empty spot
    /// of voice 1's fallback keeps the active voice.
    /// </summary>
    public void MoveToHit(Hit hit)
    {
        if (hit.Note is not null || hit.Beat.Voice.Index > 0)
        {
            SetVoice((int)hit.Beat.Voice.Index + 1);
        }

        MoveTo(hit.Beat, hit.Kind, hit.StringNumber, hit.Pitch);
    }

    /// <summary>Puts the cursor on exactly this beat; the active voice changes only when the beat cannot be reached in it.</summary>
    public void MoveToBeat(Beat beat)
    {
        MoveTo(beat, null, null, null);
        if (CurrentBeat != beat)
        {
            SetVoice((int)beat.Voice.Index + 1);
            MoveTo(beat, null, null, null);
        }
    }

    /// <summary>Moves to the first beat of the bar (clamped into the song), and to the track and its staff when they are given.</summary>
    public void GoToBar(int bar, int? track = null, int? staff = null)
    {
        ChangeTrack(track ?? Track);
        staffIndex = staff ?? staffIndex;
        GoTo(Math.Clamp(bar, 0, BarCount() - 1), 0);
    }

    /// <summary>The first beat of the bar the cursor is in; from the end, of the last bar.</summary>
    public void BarStart()
    {
        if (isAtEnd)
        {
            PreviousBar();
            return;
        }

        GoTo(Bar, 0);
    }

    /// <summary>The last beat of the bar the cursor is in; stays at the end of the song.</summary>
    public void BarEnd()
    {
        if (!isAtEnd)
        {
            GoTo(Bar, BeatCount(Bar) - 1);
        }
    }

    public void FirstItem() => GoTo(0, 0);

    public void LastItem() => GoToLastBeat();

    /// <summary>The next staff down, same bar and beat: the lower staff of a piano, then the next track; stays at the bottom (like the bar moves stay at the ends).</summary>
    public void NextTrack()
    {
        if (StaffIndex + 1 < score.Tracks[Track].Staves.Count)
        {
            GoToStaff(StaffIndex + 1);
            return;
        }

        GoToTrack(Track + 1);
    }

    /// <summary>The next staff up, same bar and beat: of the track, then the lowest staff of the track before; stays at the top.</summary>
    public void PreviousTrack()
    {
        if (StaffIndex > 0)
        {
            GoToStaff(StaffIndex - 1);
        }
        else if (Track > 0)
        {
            GoToTrack(Track - 1);
            GoToStaff(score.Tracks[Track].Staves.Count - 1);
        }
    }

    /// <summary>Where the cursor is now, with the chosen staff and string (not only what this track shows of them).</summary>
    public CursorPlace Place => new(Track, chosenKind, Bar, Beat, chosenString, Pitch, isAtEnd, StaffIndex, ActiveVoice);

    /// <summary>Puts the cursor back on a place of <see cref="Place"/>, or the nearest spot that still exists.</summary>
    public void Restore(CursorPlace place)
    {
        int voiceBefore = ActiveVoice;
        PutOn(place);
        if (ActiveVoice != voiceBefore)
        {
            ActiveVoiceChanged?.Invoke();
        }
    }

    /// <summary>The moment of a kept place in the song as it is now; the cursor and its voice stay as they are, and nothing is told.</summary>
    internal CursorMoment? MomentOf(CursorPlace place)
    {
        var current = Place;
        PutOn(place);
        var moment = Moment();
        PutOn(current);
        return moment;
    }

    private void PutOn(CursorPlace place)
    {
        Track = place.Track;
        staffIndex = place.Staff;
        chosenKind = place.Kind;
        chosenString = place.StringNumber;
        Pitch = place.Pitch;
        isAtEnd = place.IsAtEnd;
        Bar = place.Bar;
        Beat = place.Beat;
        // Before Refresh, which cuts the beat to the number of beats of the active voice.
        ActiveVoice = place.Voice;
        Refresh();
    }

    /// <summary>Chooses the voice typing goes to, 1 to 4; refused outside that.</summary>
    public EditResult SetVoice(int voiceNumber)
    {
        if (voiceNumber < 1 || voiceNumber > AddVoiceCommand.MostVoices)
        {
            return EditResult.Refused("A staff has voices 1 to 4.");
        }

        if (ActiveVoice == voiceNumber - 1)
        {
            Refresh();
            return EditResult.Done([]);
        }

        KeepMoment(() => ActiveVoice = voiceNumber - 1);
        ActiveVoiceChanged?.Invoke();
        return EditResult.Done([]);
    }

    /// <summary>The bar has the active voice with music or rests in it (voice 1 always).</summary>
    public bool HasActiveVoiceIn(int bar) => VoiceIndexIn(bar) == ActiveVoice;

    private const string NoTabToSwitchTo = "This track has no tab, so typing goes to the staff.";
    private const string OnlyTabIsShown = "This track shows only the tab, so typing goes there.";

    /// <summary>The track shows both the standard staff and the tab, so typing can go to either.</summary>
    public bool ShowsBothStaves => HasTab && CurrentStaff.ShowStandardNotation;

    private bool HasTab => CurrentStaff.IsStringed && CurrentStaff.ShowTablature;

    /// <summary>
    /// Changes where typing goes between the tab and the standard staff; the spot stays. Refused on a track that shows only one of them, and the choice
    /// made for the other tracks stays.
    /// </summary>
    public EditResult SwitchStaff()
    {
        if (!ShowsBothStaves)
        {
            return EditResult.Refused(HasTab ? OnlyTabIsShown : NoTabToSwitchTo);
        }

        chosenKind = Kind == StaffKind.Tab ? StaffKind.Standard : StaffKind.Tab;
        return EditResult.Done([]);
    }

    private StaffKind ShownKind(StaffKind wanted)
    {
        if (!HasTab)
        {
            return StaffKind.Standard;
        }

        return CurrentStaff.ShowStandardNotation ? wanted : StaffKind.Tab;
    }

    public void StringUp() => ChooseString(StringNumber + 1);

    public void StringDown() => ChooseString(StringNumber - 1);

    // Up and Down start from the string that is shown, and do nothing on a staff without strings.
    private void ChooseString(int wanted)
    {
        if (StringCount() > 0)
        {
            chosenString = Math.Clamp(wanted, 1, StringCount());
        }
    }

    /// <summary>
    /// The next note of the bar's key above or below the pitch, or a note of the beat that comes before it (one outside the key); stays at the end of the
    /// MIDI range.
    /// </summary>
    public void PitchStep(int direction)
    {
        int keySignature = (int)CurrentStaff.Bars[Math.Min(Bar, BarCount() - 1)].KeySignature;
        int? inKey = PitchInput.StepInKey(Pitch, direction, keySignature);
        var places = (CurrentBeat?.Notes.Select(SoundOf) ?? []).Where(sound => Math.Sign(sound - Pitch) == Math.Sign(direction)).ToList();
        if (inKey is { } step)
        {
            places.Add(step);
        }

        Pitch = places.Count > 0 ? places.MinBy(place => Math.Abs(place - Pitch)) : Pitch;
    }

    /// <summary>The same note an octave higher (direction 1) or lower (direction -1); stays at the end of the MIDI range.</summary>
    public void PitchOctave(int direction) => Pitch = PitchInput.StepOctave(Pitch, direction) ?? Pitch;

    /// <summary>On a drum track: the next drum of the kit (direction 1) or the one before (-1).</summary>
    public void DrumStep(int direction) => Pitch = DrumKit.StepFrom(CurrentStaff, Pitch, direction, CurrentBeat);

    /// <summary>Moves the cursor to the nearest spot that still exists after a change or an undo. A cursor at the end stays at the (new) end.</summary>
    public void Refresh()
    {
        keptMoment = null;
        StayInTheSong();
    }

    private void StayInTheSong()
    {
        Track = Math.Clamp(Track, 0, score.Tracks.Count - 1);
        staffIndex = StaffIndex;
        if (isAtEnd || BarCount() == 0)
        {
            isAtEnd = true;
            Bar = BarCount();
            Beat = 0;
            return;
        }

        Bar = Math.Clamp(Bar, 0, BarCount() - 1);
        Beat = Math.Clamp(Beat, 0, Math.Max(0, BeatCount(Bar) - 1));
    }

    private void GoTo(int bar, int beat)
    {
        isAtEnd = false;
        Bar = bar;
        Beat = beat;
        Refresh();
    }

    private void GoToLastBeat()
    {
        int lastBar = BarCount() - 1;
        GoTo(lastBar, BeatCount(lastBar) - 1);
    }

    /// <summary>Moves to the track (clamped), to the beat of the same bar that sounds at the same moment.</summary>
    public void GoToTrack(int track)
    {
        if (Math.Clamp(track, 0, score.Tracks.Count - 1) != Track)
        {
            KeepMoment(() => ChangeTrack(track));
        }
    }

    private void GoToStaff(int staff) => KeepMoment(() => staffIndex = staff);

    /// <summary>Another track starts at its upper staff; the same track keeps the staff.</summary>
    private void ChangeTrack(int track)
    {
        int inSong = Math.Clamp(track, 0, score.Tracks.Count - 1);
        staffIndex = inSong == Track ? staffIndex : 0;
        Track = inSong;
    }

    /// <summary>Changes the track, the staff or the voice and stays at the moment of the bar.</summary>
    private void KeepMoment(Action change)
    {
        var moment = MomentOfCursor();
        change();
        StayInTheSong();
        if (moment is null || isAtEnd)
        {
            keptMoment = null;
            return;
        }

        Beat = BeatAt(moment.Value.Start, moment.Value.Left);
        keptMoment = (Bar, Beat, moment.Value.Start, moment.Value.Left);
    }

    /// <summary>When the beat under the cursor starts in its bar, or the moment the last change looked for while the cursor did not move; null at the end.</summary>
    private (double Start, Beat Left)? MomentOfCursor()
    {
        if (keptMoment is { } kept && kept.Bar == Bar && kept.Beat == Beat)
        {
            return (kept.Start, kept.Left);
        }

        if (isAtEnd || Bar >= BarCount() || Beat >= BeatCount(Bar))
        {
            return null;
        }

        var beats = CurrentStaff.Bars[Bar].Voices[VoiceIndexIn(Bar)].Beats;
        // A grace note has no time of its own: it stands for the beat it leads into.
        var sounding = beats.Skip(Beat).FirstOrDefault(beat => beat.GraceType == GraceType.None) ?? beats[Beat];
        return (TupletTime.StartInBar(sounding), beats[Beat]);
    }

    /// <summary>The beat of the cursor's bar that sounds at this start: the beat left before, else the last that starts there or earlier, else the first.</summary>
    private int BeatAt(double start, Beat? left)
    {
        var beats = CurrentStaff.Bars[Bar].Voices[VoiceIndexIn(Bar)].Beats;
        if (left is not null && beats.Contains(left))
        {
            return beats.IndexOf(left);
        }

        var withTime = beats.Where(beat => beat.GraceType == GraceType.None).ToList();
        var sounding = withTime.LastOrDefault(beat => TupletTime.StartInBar(beat) <= start + HalfTick) ?? withTime.FirstOrDefault();
        return sounding is null ? 0 : beats.IndexOf(sounding);
    }

    /// <summary>The moment of the beat under the cursor, to find it again after an edit that makes more or fewer beats before it; null at the end.</summary>
    internal CursorMoment? Moment()
    {
        if (isAtEnd || Bar >= BarCount() || Beat >= BeatCount(Bar))
        {
            return null;
        }

        var beats = CurrentStaff.Bars[Bar].Voices[VoiceIndexIn(Bar)].Beats;
        // A grace note begins with the beat it leads into: how far before that beat it stands is kept too.
        var sounding = beats.Skip(Beat).FirstOrDefault(beat => beat.GraceType == GraceType.None) ?? beats[Beat];
        return new CursorMoment(Bar, TupletTime.StartInBar(sounding), (int)sounding.Index - Beat);
    }

    /// <summary>
    /// Puts the cursor on the beat of its voice that begins at the moment (or as many grace notes before it as it stood), else on the last beat that
    /// begins before it. A cursor at the end, or now in another bar, stays.
    /// </summary>
    internal void ReturnTo(CursorMoment? moment)
    {
        if (moment is null || isAtEnd || Bar != moment.Bar || BeatCount(Bar) == 0)
        {
            return;
        }

        var beats = CurrentStaff.Bars[Bar].Voices[VoiceIndexIn(Bar)].Beats;
        int main = BeatAt(moment.Start, left: null);
        bool beginsThere = Math.Abs(TupletTime.StartInBar(beats[main]) - moment.Start) <= HalfTick;
        int first = main;
        while (first > 0 && beats[first - 1].GraceType != GraceType.None)
        {
            first--;
        }

        Beat = beginsThere ? Math.Max(main - moment.GraceBeatsAfter, first) : main;
        keptMoment = null;
    }

    // A track can leave the song before Refresh runs; reading the cursor then must not fail.
    private int TrackInSong => Math.Min(Track, score.Tracks.Count - 1);

    private int BarCount() => score.Tracks[TrackInSong].Staves[0].Bars.Count;

    private int BeatCount(int bar) => CurrentStaff.Bars[bar].Voices[VoiceIndexIn(bar)].Beats.Count;

    private int VoiceIndexIn(int bar)
    {
        var voices = CurrentStaff.Bars[Math.Min(bar, BarCount() - 1)].Voices;
        return ActiveVoice < voices.Count && !voices[ActiveVoice].IsEmpty ? ActiveVoice : 0;
    }

    private int StringCount() => CurrentStaff.Tuning.Count;
}
