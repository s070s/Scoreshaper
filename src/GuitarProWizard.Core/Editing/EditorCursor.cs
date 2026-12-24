using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>Which staff of a track typing goes to: the tab (a string and a fret) or the standard staff (a pitch).</summary>
public enum StaffKind
{
    Tab,
    Standard,
}

/// <summary>Where the cursor was: the history keeps one for each change, so an undo or redo can bring the cursor back to it.</summary>
public sealed record CursorPlace(int Track, StaffKind Kind, int Bar, int Beat, int StringNumber, int Pitch, bool IsAtEnd);

/// <summary>
/// Where typing goes, and every keyboard move of it. It points into the active voice of the track's first staff (voice 1 until
/// <see cref="SetVoice"/>; a bar without that voice shows voice 1), by indexes, so it survives undo. After any change of the song call <see cref="Refresh"/>: the cursor moves to the nearest
/// spot that still exists. Strings are alphaTab's: 1 = lowest string, so "up" on the tab is the next number.
/// </summary>
public sealed class EditorCursor
{
    private const int MiddleC = 60;

    private readonly Score score;
    private bool isAtEnd;
    private int staffPitch;
    private StaffKind kind;

    /// <summary>Starts at the chosen spot (clamped into the song). The staff kind stays until <see cref="SwitchStaff"/>.</summary>
    public EditorCursor(Score score, int track, StaffKind kind, int bar, int beat, int stringNumber = 1, int pitch = MiddleC)
    {
        this.score = score;
        Track = Math.Clamp(track, 0, score.Tracks.Count - 1);
        Kind = kind;
        isAtEnd = bar >= BarCount();
        Bar = bar;
        Beat = beat;
        StringNumber = stringNumber;
        Pitch = pitch;
        Refresh();
    }

    public int Track { get; private set; }

    /// <summary>The staff typing goes to; a track that shows only one of the two staves (a drum or piano track has no tab) always uses that one.</summary>
    public StaffKind Kind
    {
        get => ShownKind(kind);
        private set => kind = value;
    }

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

    /// <summary>The string for the tab (1 = lowest).</summary>
    public int StringNumber { get; private set; }

    /// <summary>The MIDI pitch for the standard staff; on a drum track the drum sound typing puts in or takes out (a drum of the kit).</summary>
    public int Pitch
    {
        get => IsOnDrums && !IsHitOfTheBeat(staffPitch) ? DrumKit.ChosenSound(score.Tracks[Track].Staves[0], staffPitch) : staffPitch;
        private set => staffPitch = value;
    }

    /// <summary>The cursor may stand on any drum the beat under it plays, also on one the kit pieces leave out.</summary>
    private bool IsHitOfTheBeat(int sound) => CurrentBeat?.Notes.Any(note => SoundOf(note) == sound) == true;

    /// <summary>The cursor is in a drum track.</summary>
    public bool IsOnDrums => score.Tracks[Track].Staves[0].IsPercussion;

    /// <summary>The position after the last beat of the last bar: typing there adds a bar.</summary>
    public bool IsAtEnd => isAtEnd;

    /// <summary>The beat the cursor is on, or null at the end.</summary>
    public BeatPosition? Position => isAtEnd ? null : new BeatPosition(TrackInSong, 0, Bar, VoiceIndexIn(Bar), Beat);

    /// <summary>The chord or rest under the cursor, or null at the end.</summary>
    public Beat? CurrentBeat => Position is null ? null : Selection.Find(score, Position);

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

    /// <summary>Moves to the spot a click found; the string or the pitch only when the click found one.</summary>
    public void MoveTo(Beat beat, StaffKind kind, int? stringNumber, int? pitch)
    {
        Track = (int)beat.Voice.Bar.Staff.Track.Index;
        Kind = kind;
        StringNumber = stringNumber is > 0 ? stringNumber.Value : StringNumber;
        Pitch = pitch ?? Pitch;
        GoTo((int)beat.Voice.Bar.Index, (int)beat.Index);
    }

    /// <summary>Moves to the first beat of the bar (clamped into the song), and to the track when one is given.</summary>
    public void GoToBar(int bar, int? track = null)
    {
        Track = track is null ? Track : Math.Clamp(track.Value, 0, score.Tracks.Count - 1);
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

    /// <summary>The next track, same bar and beat; stays in the last track (like the bar moves stay at the ends).</summary>
    public void NextTrack() => GoToTrack(Track + 1);

    /// <summary>The track before, same bar and beat; stays in the first track.</summary>
    public void PreviousTrack() => GoToTrack(Track - 1);

    /// <summary>Where the cursor is now.</summary>
    public CursorPlace Place => new(Track, Kind, Bar, Beat, StringNumber, Pitch, isAtEnd);

    /// <summary>Puts the cursor back on a place of <see cref="Place"/>, or the nearest spot that still exists.</summary>
    public void Restore(CursorPlace place)
    {
        Track = place.Track;
        Kind = place.Kind;
        StringNumber = place.StringNumber;
        Pitch = place.Pitch;
        isAtEnd = place.IsAtEnd;
        Bar = place.Bar;
        Beat = place.Beat;
        Refresh();
    }

    /// <summary>Chooses the voice typing goes to, 1 to 4; refused outside that.</summary>
    public EditResult SetVoice(int voiceNumber)
    {
        if (voiceNumber < 1 || voiceNumber > AddVoiceCommand.MostVoices)
        {
            return EditResult.Refused("A staff has voices 1 to 4.");
        }

        bool isChange = ActiveVoice != voiceNumber - 1;
        ActiveVoice = voiceNumber - 1;
        Refresh();
        if (isChange)
        {
            ActiveVoiceChanged?.Invoke();
        }

        return EditResult.Done([]);
    }

    /// <summary>The bar has the active voice with music or rests in it (voice 1 always).</summary>
    public bool HasActiveVoiceIn(int bar) => VoiceIndexIn(bar) == ActiveVoice;

    /// <summary>Changes where typing goes between the tab and the standard staff; the spot stays.</summary>
    public void SwitchStaff() => Kind = Kind == StaffKind.Tab ? StaffKind.Standard : StaffKind.Tab;

    private StaffKind ShownKind(StaffKind wanted)
    {
        var staff = score.Tracks[Track].Staves[0];
        bool hasTab = staff.IsStringed && staff.ShowTablature;
        if (!hasTab)
        {
            return StaffKind.Standard;
        }

        return staff.ShowStandardNotation ? wanted : StaffKind.Tab;
    }

    public void StringUp() => StringNumber = Math.Min(StringNumber + 1, StringCount());

    public void StringDown() => StringNumber = Math.Max(StringNumber - 1, 1);

    /// <summary>The next note of the bar's key above or below the pitch; stays at the end of the MIDI range.</summary>
    public void PitchStep(int direction)
    {
        int keySignature = (int)score.Tracks[Track].Staves[0].Bars[Math.Min(Bar, BarCount() - 1)].KeySignature;
        Pitch = PitchInput.StepInKey(Pitch, direction, keySignature) ?? Pitch;
    }

    /// <summary>The same note an octave higher (direction 1) or lower (direction -1); stays at the end of the MIDI range.</summary>
    public void PitchOctave(int direction) => Pitch = PitchInput.StepOctave(Pitch, direction) ?? Pitch;

    /// <summary>On a drum track: the next drum of the kit (direction 1) or the one before (-1).</summary>
    public void DrumStep(int direction) => Pitch = DrumKit.StepFrom(score.Tracks[Track].Staves[0], Pitch, direction, CurrentBeat);

    /// <summary>Moves the cursor to the nearest spot that still exists after a change or an undo. A cursor at the end stays at the (new) end.</summary>
    public void Refresh()
    {
        Track = Math.Clamp(Track, 0, score.Tracks.Count - 1);
        StringNumber = Math.Clamp(StringNumber, 1, Math.Max(1, StringCount()));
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

    /// <summary>Moves to the track (clamped), keeping the bar and the beat; the first beat of the bar when the other track has no such beat.</summary>
    public void GoToTrack(int track)
    {
        Track = Math.Clamp(track, 0, score.Tracks.Count - 1);
        bool hasBeat = !isAtEnd && Bar < BarCount() && Beat < BeatCount(Bar);
        Beat = hasBeat ? Beat : 0;
        Refresh();
    }

    // A track can leave the song before Refresh runs; reading the cursor then must not fail.
    private int TrackInSong => Math.Min(Track, score.Tracks.Count - 1);

    private int BarCount() => score.Tracks[TrackInSong].Staves[0].Bars.Count;

    private int BeatCount(int bar) => score.Tracks[Track].Staves[0].Bars[bar].Voices[VoiceIndexIn(bar)].Beats.Count;

    private int VoiceIndexIn(int bar)
    {
        var voices = score.Tracks[TrackInSong].Staves[0].Bars[Math.Min(bar, BarCount() - 1)].Voices;
        return ActiveVoice < voices.Count && !voices[ActiveVoice].IsEmpty ? ActiveVoice : 0;
    }

    private int StringCount() => score.Tracks[Track].Staves[0].Tuning.Count;
}
