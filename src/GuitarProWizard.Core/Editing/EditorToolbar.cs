using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Sheets;

namespace GuitarProWizard.Core.Editing;

/// <summary>The words of the status line under the music (VIE-016). <paramref name="Spoken"/> is the sentence a screen reader says when the cursor moves (<see cref="SpokenCursor"/>).</summary>
public sealed record StatusLine(string Bar, string Beat, string Track, string Position, string Typing, string Mode, string UndoSteps, string Text = "", string Voice = "", string Spoken = "")
{
    /// <summary>The tip of the track button: a long name is cut short on the button, so the tip starts with all of it.</summary>
    public string TrackTip => $"{Track}\nChoose the active track".TrimStart();
}

/// <summary>
/// What the Editor's toolbar rows and status line show and do, on one <see cref="EditorScreen"/>: the length, dot, tie and
/// tuplet of the selected note (the cursor's note when nothing is selected), and the clicks on the toggles. A length, dot,
/// tie or tuplet applies to the selected beats, else to the beat under the cursor. Every change is one step of the history.
/// </summary>
public sealed class EditorToolbar(EditorScreen screen)
{
    private const int FirstTupletNotes = 3;
    private const int FirstTupletInTimeOf = 2;
    private const int LongTupletInTimeOf = 4;
    private const int JoinedWithoutSelection = 2;

    private const string NoNote = "Place the cursor on a note or rest first.";

    /// <summary>The lengths with a toggle button: whole to 32nd (64th is typed with its key or the menu).</summary>
    public static readonly IReadOnlyList<Duration> Lengths =
        [Duration.Whole, Duration.Half, Duration.Quarter, Duration.Eighth, Duration.Sixteenth, Duration.ThirtySecond];

    // Where the cursor was spoken last and before that; the sentence says first what changed.
    private SpokenPlace? spokenPlace;
    private SpokenPlace? earlierPlace;
    private bool namesTrack;
    private int? trackSaidWhilePlaying;

    // What the last key did; it is spoken in place of the cursor's place until that place or what stands there changes.
    private string answer = "";
    private (SpokenPlace Place, string Sentence)? answeredAt;
    private bool hasNewAnswer;

    /// <summary>The selected beat, else the beat under the cursor; null at the end of the song.</summary>
    private Beat? Current
    {
        get
        {
            var items = screen.Selection.ItemsInMusicOrder;
            return items.Count == 0 ? screen.Cursor.CurrentBeat : Selection.Find(screen.Score, items[0].Position);
        }
    }

    /// <summary>
    /// The length shown as on: the beat's, or the length the next typed note gets at the end of the song and on a rest under the cursor
    /// (a note typed there gets that length). A selected rest shows its own length: a length button changes the selection.
    /// </summary>
    public Duration Length => ShowsEntry ? screen.Entry.Length : Current!.Duration;

    /// <summary>The buttons show the next typed note: at the end of the song, and on a rest or a voice the bar does not have with nothing selected.</summary>
    private bool ShowsEntry =>
        Current is not { } beat || (screen.Selection.IsEmpty && (beat.Notes.Count == 0 || screen.Cursor.MissingVoiceSentence.Length > 0));

    public bool HasDot => ShownDots > 0;

    private double ShownDots => ShowsEntry ? screen.Entry.Dots : Current!.Dots;

    /// <summary>Every note the tie button works on is tied: the button is lit and takes those ties off.</summary>
    public bool IsTied
    {
        get
        {
            var notes = ChosenNotes().SelectMany(chosen => chosen.Notes).ToList();
            return notes.Count > 0 && notes.All(note => note.IsTieDestination);
        }
    }

    public bool IsTuplet => Current is { } beat && (beat.TupletNumerator > 1 || beat.TupletDenominator > 1);

    /// <summary>The beat is in a tuplet of this many notes (a quintuplet is 5): only that kind is taken off by the same command again.</summary>
    public bool IsTupletOf(int notes) => IsTuplet && Current!.TupletNumerator == notes;

    public bool IsRest => Current is { } beat && beat.Notes.Count == 0;

    /// <summary>The spoken line says what a key did ("" keeps the cursor's place). Another track than the one heard last is named after it.</summary>
    public void Answer(string sentence)
    {
        if (sentence.Length == 0)
        {
            return;
        }

        int track = screen.Cursor.Track;
        bool isNewTrack = HeardTrack is { } heard && heard != track;
        answer = isNewTrack ? $"{sentence}, {TrackWords(track)}" : sentence;
        answeredAt = PlaceNow();
        hasNewAnswer = true;
    }

    /// <summary>Runs an entry; when it moved the cursor on, the spoken line names what was written before the new place.</summary>
    public EditResult SayingTheEntry(Func<EditResult> enter, bool isRest = false)
    {
        var cursor = screen.Cursor;
        var before = cursor.Position;
        var placeBefore = SpokenPlace.Of(cursor);
        var result = enter();
        if (result.Success)
        {
            Answer(SpokenCursor.AfterEntry(screen.Score, cursor, before, placeBefore, isRest, screen.ConcertPitch));
        }

        return result;
    }

    /// <summary>True once after each answer, also when its words are those of the one before: the window then has them spoken again.</summary>
    public bool TakeNewAnswer()
    {
        bool isNew = hasNewAnswer;
        hasNewAnswer = false;
        return isNew;
    }

    private int? HeardTrack => trackSaidWhilePlaying ?? spokenPlace?.Track;

    private (SpokenPlace Place, string Sentence) PlaceNow() => (SpokenPlace.Of(screen.Cursor), SpokenCursor.Sentence(screen.Score, screen.Cursor, concertPitch: screen.ConcertPitch));

    private string TrackWords(int track) => $"Track {track + 1}, {screen.Score.Tracks[track].Name}";

    /// <summary>Blue dot of the file name: the song has changes since it was opened or last saved (undo back to that point is clean).</summary>
    public bool HasUnsavedChanges => screen.History.IsModified;

    public EditResult SetLength(Duration length)
    {
        if (screen.Selection.IsEmpty)
        {
            return screen.Finish(screen.Entry.SetLength(length));
        }

        return Follow(new SetLengthCommand(Targets(), length) { RefusesWhenUnchanged = true });
    }

    public EditResult ToggleDot() => ToggleDots(1);

    public bool HasDoubleDot => ShownDots > 1;

    public EditResult ToggleDoubleDot() => ToggleDots(2);

    /// <summary>With nothing selected, off a note, the dots are those of the next typed note; a rest in a tuplet changes itself, like a selected beat.</summary>
    private EditResult ToggleDots(int dots)
    {
        bool isTupletRest = screen.Cursor.EditBeat is { } rest && VoiceFlow.IsTuplet(rest);
        if (ShowsEntry && screen.Selection.IsEmpty && !isTupletRest)
        {
            return screen.Finish(screen.Entry.SetDots(ShownDots >= dots ? 0 : dots));
        }

        return OnTargets(targets => new DotCommand(targets, Current?.Dots >= dots ? 0 : dots));
    }

    /// <summary>Each selected note (or the cursor's) becomes two of half its length with the same pitches.</summary>
    public EditResult Split() => OnTargets(targets => new SplitCommand(targets));

    /// <summary>The selected notes in a row become one; with nothing selected, the cursor's note and the next one.</summary>
    public EditResult Join() => OnTargets(targets => new JoinCommand(GroupOf(JoinedWithoutSelection, targets)));

    /// <summary>Every selected length halved or doubled; a longer note pushes the music after it on.</summary>
    public EditResult ScaleLengths(bool longer) => OnTargets(targets => new ScaleLengthsCommand(targets, longer));

    /// <summary>A toggle: the beats from the cursor (or the selection) become a tuplet of <paramref name="notes"/> in the time of four, or stop being one. A tuplet of another kind is replaced in one step.</summary>
    public EditResult Tuplet(int notes) => Tuplet(notes, LongTupletInTimeOf);

    /// <summary>The same toggle for any ratio the Other tuplet dialog allows: <paramref name="notes"/> in the time of <paramref name="inTimeOf"/>.</summary>
    public EditResult Tuplet(int notes, int inTimeOf) => OnTargets(targets => TupletStep(notes, inTimeOf, targets));

    /// <summary>The command of a tuplet key: changes a tuplet of another kind into this one, takes the tuplet off when it is the same kind, else makes it.</summary>
    private IEditCommand TupletStep(int notes, int inTimeOf, List<BeatPosition> targets)
    {
        bool isSameKind = IsTupletOf(notes) && Current!.TupletDenominator == inTimeOf;
        // With nothing selected the key on a tuplet of its own kind takes it off, whatever follows the cursor's beat.
        bool isRemoval = isSameKind && screen.Selection.IsEmpty;
        var group = GroupOf(notes, targets);
        if (!isRemoval && group.Any(position => IsOtherTuplet(position, notes, inTimeOf)))
        {
            return new ReplaceTupletCommand(group, notes, inTimeOf);
        }

        return isSameKind ? new RemoveTupletCommand(targets) : new TupletCommand(group, notes, inTimeOf);
    }

    private bool IsOtherTuplet(BeatPosition position, int notes, int inTimeOf) =>
        Selection.Find(screen.Score, position) is { } beat && VoiceFlow.IsTuplet(beat)
        && (beat.TupletNumerator != notes || beat.TupletDenominator != inTimeOf);

    /// <summary>The bars of the selection (or the cursor's bar) become whole-bar rests.</summary>
    public EditResult ClearBar() => OnTargets(targets => new ClearBarsCommand(targets));

    /// <summary>A toggle: ties the chosen notes to the notes before (each takes their string and fret), or takes their ties off.</summary>
    public EditResult Tie() => OnTargets(targets => IsTied ? new UntieCommand(targets, ChosenItems()) : TieOfChosen());

    /// <summary>
    /// The notes of each beat the tie button works on: the selected notes, else the cursor's note, else (a whole beat selected, or no note under the
    /// cursor) all notes of the beat.
    /// </summary>
    private IEnumerable<(BeatPosition Position, Beat Beat, List<Note> Notes)> ChosenNotes()
    {
        var selected = screen.Selection.Items.ToLookup(item => item.Position);
        foreach (var position in Targets())
        {
            if (Selection.Find(screen.Score, position) is { } beat)
            {
                yield return (position, beat, NotesChosenIn(beat, selected[position]));
            }
        }
    }

    private List<Note> NotesChosenIn(Beat beat, IEnumerable<SelectedItem> selected)
    {
        if (screen.Selection.IsEmpty)
        {
            var atCursor = screen.Cursor.MatchingNote;
            return atCursor is null ? [.. beat.Notes] : [atCursor];
        }

        var keys = selected.Select(item => item.NoteKey).ToList();
        return keys.Contains(null) ? [.. beat.Notes] : [.. beat.Notes.Where(note => keys.Contains(Selection.NoteKey(note)))];
    }

    private List<SelectedItem> ChosenItems() =>
        [.. ChosenNotes().SelectMany(chosen => chosen.Notes.Select(note => new SelectedItem(chosen.Position, Selection.NoteKey(note))))];

    /// <summary>Ties the chosen notes that are not tied yet; a tie that is there (also one to a note further back) stays as it is.</summary>
    private TieCommand TieOfChosen()
    {
        var positions = new List<BeatPosition>();
        var strings = new Dictionary<BeatPosition, IReadOnlyCollection<int>>();
        foreach (var (position, beat, notes) in ChosenNotes())
        {
            var untied = notes.Where(note => !note.IsTieDestination).ToList();
            bool isTiedAlready = beat.Notes.Count > 0 && untied.Count == 0;
            if (isTiedAlready)
            {
                continue;
            }

            positions.Add(position);
            if (untied.Count < beat.Notes.Count)
            {
                strings[position] = [.. untied.Select(Selection.NoteKey)];
            }
        }

        return new TieCommand(positions, null, strings);
    }

    /// <summary>
    /// A toggle: makes a triplet, or takes the tuplet off. With nothing selected a triplet is the beat under the cursor and
    /// the two after it; at the end of the song, where there is no beat yet, it is three new beats of the current length.
    /// </summary>
    public EditResult Triplet()
    {
        if (screen.Selection.IsEmpty && screen.Cursor.IsAtEnd)
        {
            return NewTriplet();
        }

        return Tuplet(FirstTupletNotes, FirstTupletInTimeOf);
    }

    /// <summary>With a selection every selected beat becomes a rest of its own length; else a rest of the current length goes in at the cursor.</summary>
    public EditResult Rest()
    {
        if (screen.Selection.IsEmpty)
        {
            return screen.Finish(screen.Entry.EnterRest());
        }

        var targets = GraceNotesBefore.AddTo(screen.Score, [.. Targets().Select(position => new SelectedItem(position, null))]);
        bool areRests = targets.All(item => Selection.Find(screen.Score, item.Position) is { IsEmpty: false } beat && LengthenIntoGapsCommand.HasNothingToPlay(beat));
        if (areRests)
        {
            return screen.Finish(EditResult.Refused("The selected beats are rests already."));
        }

        return Follow(DeleteBeatsCommand.LeaveRests([.. targets.Select(item => item.Position)]));
    }

    /// <summary>
    /// Bar and beat, track, string and fret, where typing goes, the number of undo steps and the active voice (the voice box). While the song plays the
    /// place is not spoken (it comes once at pause or stop); the answer to a key is.
    /// </summary>
    public StatusLine Status(bool isPlaying = false)
    {
        var cursor = screen.Cursor;
        var score = screen.Score;
        int steps = screen.History.UndoSteps;
        string typing = cursor.Kind == StaffKind.Tab ? "Typing goes to the tab" : "Typing goes to the staff";
        string undo = steps == 1 ? "1 undo step" : $"{steps} undo steps";
        string mode = screen.Entry.IsInsertMode ? "Insert mode" : "Overwrite mode";
        string voice = $"Voice {cursor.ActiveVoice + 1}";
        if (cursor.IsAtEnd)
        {
            return new StatusLine("End of song", "", ShownTrackNames.Of(score.Tracks[cursor.Track]), "", typing, mode, undo, Voice: voice, Spoken: SpokenSentence(isPlaying));
        }

        return new StatusLine($"Bar {cursor.Bar + 1} of {score.MasterBars.Count}", $"Beat {BeatNumber(cursor.CurrentBeat)}", ShownTrackNames.Of(score.Tracks[cursor.Track]), StringAndFret(), typing, mode, undo, TextOf(cursor.CurrentBeat), voice, SpokenSentence(isPlaying));
    }

    /// <summary>The answer to the last key, else the sentence of the cursor's place; a second call without a change gives the same words.</summary>
    private string SpokenSentence(bool isPlaying)
    {
        if (isPlaying)
        {
            return SentenceWhilePlaying();
        }

        trackSaidWhilePlaying = null;
        var place = SpokenPlace.Of(screen.Cursor);
        bool hasMoved = place != spokenPlace;
        if (hasMoved)
        {
            namesTrack = spokenPlace is not null && spokenPlace.Track != place.Track;
            earlierPlace = spokenPlace;
            spokenPlace = place;
        }

        if (answeredAt == PlaceNow())
        {
            return answer;
        }

        // A change at the same place after an answer speaks the place without naming the track once more.
        if (answeredAt is not null && !hasMoved)
        {
            namesTrack = false;
        }

        answeredAt = null;
        string sentence = SpokenCursor.Sentence(screen.Score, screen.Cursor, earlierPlace, screen.ConcertPitch);
        return namesTrack ? $"{TrackWords(place.Track)}, {sentence}" : sentence;
    }

    /// <summary>While the song plays only answers are spoken: what a key did, or the track the musician went to.</summary>
    private string SentenceWhilePlaying()
    {
        int track = screen.Cursor.Track;
        if (HeardTrack is { } heard && heard != track)
        {
            trackSaidWhilePlaying = track;
            answer = TrackWords(track);
            answeredAt = null;
        }

        return answeredAt is null && trackSaidWhilePlaying is null ? "" : answer;
    }

    /// <summary>"Text: ..." with the beat's free text cut to 30 characters; "" when the beat has none.</summary>
    private static string TextOf(Beat? beat) => string.IsNullOrEmpty(beat?.Text) ? "" : $"Text: {BeatText.Shortened(beat.Text)}";

    /// <summary>Three new beats of the current length as a triplet in a new bar at the end of the song; the cursor goes on behind them.</summary>
    private EditResult NewTriplet()
    {
        var cursor = screen.Cursor;
        var staff = cursor.CurrentStaff;
        int bar = screen.Score.MasterBars.Count;
        var place = new BeatPosition(cursor.Track, cursor.StaffIndex, bar, cursor.ActiveVoice, 0);
        var result = screen.Apply(new NewTripletCommand(place, screen.Entry.Length));
        if (result.Success)
        {
            cursor.MoveToBeat(staff.Bars[bar].Voices[place.Voice].Beats[FirstTupletNotes - 1]);
            cursor.NextBeat();
        }

        return result;
    }

    /// <summary>The beat of the bar the beat starts on, counted by the time signature's beat (a quarter in 4/4, a dotted quarter in 6/8: eighth notes give 1, 1, 1, 2, 2, 2).</summary>
    internal static int BeatNumber(Beat? beat)
    {
        if (beat is null)
        {
            return 1;
        }

        // A pickup is the end of a bar. A tuplet group adds fractions of ticks, so half a tick keeps a note on a beat from coming out a hair before it.
        double start = PianoRoll.TupletTime.StartInMeasure(beat) + 0.5;
        return (int)(start / MeterGrid.BeatTicks(beat.Voice.Bar.MasterBar)) + 1;
    }

    /// <summary>
    /// Which of the notes and rests that start in its beat this one is (from 1) and how many there are. Counted from the beats of the voice, not from the
    /// time, because grace notes share one start time.
    /// </summary>
    internal static (int Number, int Count) PlaceInBeat(Beat beat)
    {
        int beatNumber = BeatNumber(beat);
        var sharing = beat.Voice.Beats.Where(other => BeatNumber(other) == beatNumber).ToList();
        return (sharing.IndexOf(beat) + 1, sharing.Count);
    }

    /// <summary>The words a message names a beat by: "bar 1, beat 3", with the voice when it is not voice 1.</summary>
    internal static string PlaceWords(Beat beat)
    {
        string voice = beat.Voice.Index == 0 ? "" : $", voice {beat.Voice.Index + 1}";
        return $"bar {beat.Voice.Bar.Index + 1}, beat {BeatNumber(beat)}{voice}";
    }

    /// <summary>The places of the beats, each named once, at most <paramref name="most"/> of them and then "and 5 more".</summary>
    internal static string PlaceList(IEnumerable<Beat> beats, int most)
    {
        var places = beats.Select(PlaceWords).Distinct().ToList();
        // A semicolon between the places: each place has a comma of its own.
        string listed = string.Join("; ", places.Take(most));
        return places.Count > most ? $"{listed} and {places.Count - most} more" : listed;
    }

    /// <summary>"String 3, fret 7" as Guitar Pro numbers strings (1 = highest); the fret only when the cursor is on a note.</summary>
    private string StringAndFret()
    {
        var cursor = screen.Cursor;
        int stringCount = cursor.CurrentStaff.Tuning.Count;
        if (stringCount == 0)
        {
            return "";
        }

        var note = cursor.MatchingNote;
        // On the staff the cursor stands on a pitch, not on a string.
        if (note is null && cursor.Kind != StaffKind.Tab)
        {
            return KeySpelling.NameWithOctave(cursor.Pitch, cursor.CurrentStaff.Bars[cursor.Bar]);
        }

        int stringNumber = note is null ? cursor.StringNumber : (int)note.String;
        string text = $"String {stringCount - stringNumber + 1}";
        return note is null ? text : $"{text}, fret {note.Fret}";
    }

    private List<BeatPosition> Targets()
    {
        var selected = screen.Selection.Items.Select(item => item.Position).Distinct().ToList();
        return selected.Count > 0 || screen.Cursor.EditPosition is not { } place ? selected : [place];
    }

    /// <summary>
    /// The selection, or with nothing selected the cursor's beat and the beats after it, <paramref name="count"/> in all. A grace note takes no time, so
    /// it comes along without being counted.
    /// </summary>
    private List<BeatPosition> GroupOf(int count, List<BeatPosition> targets)
    {
        if (!screen.Selection.IsEmpty)
        {
            return targets;
        }

        var group = new List<BeatPosition>();
        int counted = 0;
        for (var position = targets[0]; counted < count && Selection.Find(screen.Score, position) is { } beat; position = position with { Beat = position.Beat + 1 })
        {
            group.Add(position);
            counted += beat.GraceType == GraceType.None ? 1 : 0;
        }

        return group;
    }

    private EditResult OnTargets(Func<List<BeatPosition>, IEditCommand> makeCommand)
    {
        var targets = Targets();
        if (targets.Count > 0)
        {
            return Follow(makeCommand(targets));
        }

        string missingVoice = screen.Cursor.MissingVoiceSentence;
        return EditResult.Refused(missingVoice.Length > 0 ? missingVoice : NoNote);
    }

    /// <summary>Applies the command; after a length change the selection follows the changed beats to where they are now (<see cref="FollowedSelection"/>).</summary>
    private EditResult Follow(IEditCommand command)
    {
        var followed = FollowedSelection.Capture(screen.Score, screen.Selection);
        bool hadSelection = !screen.Selection.IsEmpty;
        var result = screen.Apply(command);
        if (result.Success && hadSelection && command is RhythmCommand { ChangedPositions.Count: > 0 } rhythm)
        {
            followed.Select(screen.Selection, rhythm.ChangedPositions);
        }

        return result;
    }
}
