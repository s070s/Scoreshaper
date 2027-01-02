using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>What the music area shows (the score, the piano roll, or both) and the piano roll that the Editor owns; the Editor is also the roll's host (what it edits, selects, hears and shows).</summary>
public sealed partial class EditorViewModel : IPianoRollHost
{
    private const double SmallestRollShare = 0.2;
    private const double LargestRollShare = 0.8;
    private const int QuarterNoteTicks = 960;

    /// <summary>The score's first bar as the roll last scrolled to it (or the score to the roll), so only a real scroll of the score moves the roll.</summary>
    private int syncedFirstBar = -1;

    /// <summary>The roll's lane and ghost-note tools (FR-K19, FR-L02) that the note menu lists as lines of their own, after the note tools above.</summary>
    private static readonly EditorAction[] RollLaneMenuTools = [EditorAction.GhostNote, EditorAction.CopyLaneValues, EditorAction.PasteLaneValues];

    /// <summary>The roll's own lines for Quantize, Strum and Arpeggio (<see cref="EditorMenu.RollEntryFor"/>), listed after the lines above.</summary>
    private static readonly EditorAction[] RollToolMenuActions =
    [
        EditorAction.RollQuantize, EditorAction.RollQuantizeSettings, EditorAction.RollStrum, EditorAction.RollStrumSettings, EditorAction.Arpeggio,
    ];

    /// <summary>The piano roll: its model and picture follow the open song and its active track.</summary>
    public PianoRollViewModel PianoRoll { get; }

    /// <summary>Score only, piano roll only, or the roll under the score; saved in the settings.</summary>
    public MusicViewKind MusicView
    {
        get => editorSettings().MusicView;
        set
        {
            var settings = editorSettings();
            if (settings.MusicView == value)
            {
                return;
            }

            settings.MusicView = value;
            RememberViewOfOpenSong();
            saveSettings();
            OnPropertyChanged(nameof(MusicView));
            OnPropertyChanged(nameof(IsRollAlone));
            OnPropertyChanged(nameof(ShowsScoreZoom));
            if (screen is not null)
            {
                screen.IsScoreHidden = !ShowsScore;
                ShowScoreAgain();
            }

            PianoRoll.Show(ShowsRoll);
            PublishScoreVoice();
        }
    }

    /// <summary>False with the piano roll alone: the score is then not drawn.</summary>
    private bool ShowsScore => MusicView != MusicViewKind.Roll;

    // Something changed or moved while the score was hidden.
    private bool isScoreDue;

    /// <summary>The score is back: the played bar, else the cursor, is brought into view and the window is drawn once.</summary>
    private void ShowScoreAgain()
    {
        if (!ShowsScore || (!isScoreDue && !screen!.IsRedrawDue))
        {
            return;
        }

        isScoreDue = false;
        if (transport?.IsPlaying == true)
        {
            transport.Follow(isHolding: false);
        }
        else
        {
            screen!.ShowCursor();
        }

        Redraw();
    }

    /// <summary>The zoom percent is the score's: with the roll alone on screen the zoom buttons zoom the roll, and the percent is hidden.</summary>
    public bool ShowsScoreZoom => MusicView != MusicViewKind.Roll;

    /// <summary>The open song's file, with the view it is shown in, goes into the settings' memory of each song's last view (FR-T16); a song without a file is not remembered.</summary>
    private void RememberViewOfOpenSong()
    {
        if (openSong is { FilePath.Length: > 0 } song)
        {
            RollSongViews.Remember(editorSettings(), song.FilePath, MusicView);
        }
    }

    /// <summary>A song that has just opened takes the view it was last edited in (FR-T16); a song with no memory keeps the view that is on now, and is remembered in it.</summary>
    private void ApplyRememberedView(string path)
    {
        if (RollSongViews.ViewOf(editorSettings(), path) is { } remembered)
        {
            MusicView = remembered;
        }

        // Also for a song with a memory: opening it makes it the newest one, so it is not the first to drop off.
        RememberViewOfOpenSong();
        saveSettings();
    }

    /// <summary>
    /// The Files panel's "Open in the piano roll" and the tool of the same name (FR-T15): the song opens and the roll shows alone. Nothing changes when the song did not open (the unsaved song stays, a question was answered No).
    /// With <paramref name="place"/> (a track and a bar, both 0-based; the Compare window gives one) the cursor goes there and the roll shows it.
    /// </summary>
    public void OpenPathInRoll(string path, (int Track, int Bar)? place = null)
    {
        // A place in the open song is only a jump: opening it again would ask to save and forget what Undo could take back.
        if (place is not null && IsOpenSong(path))
        {
            JumpInOpenSong(place);
            return;
        }

        // The song is read in the background, so the roll is chosen when the song has shown.
        OpenPath(path, () =>
        {
            if (IsOpenSong(path))
            {
                MusicView = MusicViewKind.Roll;
                MoveCursorTo(place);
            }
        });
    }

    private bool IsOpenSong(string path) => EditorSongs.IsSameSong(openSong?.FilePath ?? "", path);

    private void JumpInOpenSong((int Track, int Bar)? place)
    {
        // A song still being read would replace this one when it arrives.
        openings.DropAll();
        IsOpening = false;
        MusicView = MusicViewKind.Roll;
        MoveCursorTo(place);
        ShowCursorTrackAgain();
    }

    /// <summary>A song that opens shows all its tracks; in the open one the track the cursor went to may be hidden.</summary>
    private void ShowCursorTrackAgain()
    {
        if (screen is null || screen.ShownTracks.Contains(screen.Cursor.Track))
        {
            return;
        }

        screen.ShowCursorTrack();
        ShowTrackStates();
        UpdateSilentTracks();
        Redraw();
        ScrollRollToCursor();
    }

    private void MoveCursorTo((int Track, int Bar)? place)
    {
        if (place is not { } target || screen is null)
        {
            return;
        }

        screen.Selection.Clear();
        screen.Cursor.GoToBar(target.Bar, target.Track);
        ShowCursorMove();
        ScrollRollToCursor();
    }

    /// <summary>Shape in piano roll: only the score on screen becomes the score with the roll under it; the roll alone and the split view stay as they are.</summary>
    public void ShowRollForShaping()
    {
        if (MusicView == MusicViewKind.Score)
        {
            MusicView = MusicViewKind.Split;
        }
    }

    /// <summary>The tool Open in roll: the file dialog, then <see cref="OpenPathInRoll"/>.</summary>
    public void OpenSongInRoll()
    {
        string? path = Dialogs.PickSongFile("Open in piano roll", FolderPaths.Clean(folders().SongsFolder));
        if (path is not null)
        {
            OpenPathInRoll(path);
        }
    }

    /// <summary>The toolbar's piano roll button: on while the roll is alone on screen, as the tick of the View menu; it switches as F3 does.</summary>
    public bool IsRollAlone
    {
        get => MusicView == MusicViewKind.Roll;
        set => MusicView = value ? MusicViewKind.Roll : MusicViewKind.Score;
    }

    public bool ShowsRoll => MusicView != MusicViewKind.Score;

    /// <summary>The share of the music area's height that the roll has in the split view, kept between a fifth and four fifths so neither part is lost.</summary>
    public double RollSplitShare
    {
        get => Math.Clamp(editorSettings().RollSplitShare, SmallestRollShare, LargestRollShare);
        set
        {
            editorSettings().RollSplitShare = Math.Clamp(value, SmallestRollShare, LargestRollShare);
            saveSettings();
            OnPropertyChanged(nameof(RollSplitShare));
        }
    }

    public int PencilTicks => screen is null ? QuarterNoteTicks : RollChoices.PencilTicks(screen.Entry.Length);

    /// <summary>An edit of the roll runs like any other edit of the Editor; the notes it placed are selected afterwards (the same notes, in their new place).</summary>
    public bool ApplyRollEdit(IRollEditCommand command, bool cursorFollows = false)
    {
        if (screen is null)
        {
            return false;
        }

        bool wasPlaying = transport?.IsPlaying == true;
        var result = screen.Apply(command);

        // A change that dropped techniques says so (FR-Q33, BR-GB46); the roll shows the same sentence on its own status line.
        ShowRollResult(result, command.Notice);
        if (!result.Success)
        {
            return false;
        }

        screen.Selection.Clear();
        ChangeSelection(command.Placed, SelectionMode.Add);
        if (cursorFollows)
        {
            // Before Finished, so the status line is made and spoken once, from the new place.
            toolbar?.Answer(RollKeyFollow.Follow(screen, command.Placed, wasPlaying));
        }

        Finished(result);
        PlayAgainIfWasPlaying(wasPlaying);
        if (result.Message.Length > 0)
        {
            ShowRollResult(result, command.Notice);
        }

        return true;
    }

    public void SayEnteredNotes(IReadOnlyList<SelectedItem> placed)
    {
        if (screen is not null)
        {
            SayAnswer(SpokenCursor.AfterPlaced(screen.Score, screen.Cursor, placed, screen.ConcertPitch));
        }
    }

    public void SayEditedNotes(Action edit, Func<IReadOnlyList<SelectedItem>> notes, string did)
    {
        if (screen is null)
        {
            edit();
            return;
        }

        var history = screen.History;
        bool hasChanged = false;
        void Note() => hasChanged = true;
        history.Changed += Note;
        edit();
        history.Changed -= Note;
        if (hasChanged && screen is not null)
        {
            SayAnswer(SpokenAnswers.OfNotes(screen, notes(), did));
        }
    }

    public string RollEditSentence { get; private set; } = "";

    /// <summary>A roll edit says its own notice and the warning of the edit, such as notes now outside the track's range.</summary>
    private void ShowRollResult(EditResult result, string notice)
    {
        RollEditSentence = result.Success ? $"{notice} {result.Message}".Trim() : result.Message;
        ShowResult(RollEditSentence, result.Success);
    }

    /// <summary>A finished take (FR-N06) runs like any other edit of the Editor: one undo step, redrawn, marked unsaved; the Demo records too, only saving is off (FR-N20).</summary>
    public bool ApplyRollTake(RollRecordTakeCommand command)
    {
        if (screen is null)
        {
            return false;
        }

        // A take ended by another speed or bar is written while the music plays again: writing it stops the sound.
        bool wasPlaying = transport?.IsPlaying == true;
        var result = screen.Apply(command);
        ShowRollResult(result, command.Notice);
        if (!result.Success)
        {
            return false;
        }

        Finished(result);
        PlayAgainIfWasPlaying(wasPlaying);
        return true;
    }

    /// <summary>An edit made while playing stops the sound with the change; the same kind of play starts again so the new music is heard at once (FR-M14, BR-GL19, BR-GL51).</summary>
    private void PlayAgainIfWasPlaying(bool wasPlaying)
    {
        if (wasPlaying && transport?.IsPlaying == false)
        {
            var replay = transport.Replay();
            Play(timeSelection: replay?.Stretch, fromCursorInStretch: replay is { FromRangeStart: false }, continues: true, keepsMessage: true);
        }
    }

    /// <summary>A drag in the roll's velocity lane runs like any other edit; the selection is not changed.</summary>
    public void ApplyRollVelocity(SetVelocitiesCommand command)
    {
        if (screen is null)
        {
            return;
        }

        bool wasPlaying = transport?.IsPlaying == true;
        var result = screen.Apply(command);
        ShowResult(result);
        if (result.Success)
        {
            Finished(result);
            PlayAgainIfWasPlaying(wasPlaying);
            ShowWarningAgain(result);
        }
    }

    /// <summary>A tap tempo set the tempo of a bar: it runs like the Editor's own Tempo, as one undo step; playing starts again so the new tempo is heard.</summary>
    public void ApplyRollTempo(TempoCommand command)
    {
        if (screen is null)
        {
            return;
        }

        bool wasPlaying = transport?.IsPlaying == true;
        var result = screen.Apply(command);
        ShowResult(result);
        if (result.Success)
        {
            Finished(result);
            PlayAgainIfWasPlaying(wasPlaying);
            ShowWarningAgain(result);
        }
    }

    /// <summary>FR-M09: the cursor goes to the first beat of the bar and the sound starts there.</summary>
    public void PlayFromBar(int bar)
    {
        if (screen is null)
        {
            return;
        }

        screen.Selection.Clear();
        screen.Cursor.GoToBar(bar);
        ShowCursorMove();
        Play(atCursor: true);
    }

    public void ShowMessage(string message) => ShowResult(message, success: false);

    // The copied music lives as long as the Editor: with the open song's keys, and here while no song is open.
    private ClipboardContent? keptClipboard;

    // The copied lane values live as long: with the open song's screen, and here while no song is open.
    private IReadOnlyList<int> keptLaneValues = [];

    public ClipboardContent? EditorClipboard
    {
        get => keys?.Clipboard ?? keptClipboard;
        set
        {
            keptClipboard = value;
            if (keys is not null)
            {
                keys.Clipboard = value;
            }
        }
    }

    public void RunTool(EditorAction action) => RunFromRoll(() => RunMenuLine(action));

    public void RunToolAtBar(EditorAction action, int bar)
    {
        string barNumber = (bar + 1).ToString(System.Globalization.CultureInfo.InvariantCulture); // the dialog counts bars from 1, as the ruler does
        toolRunner.StartNextRunWith([(RollBarTools.BarKey, barNumber)]);
        RunFromRoll(() => RunMenuLine(action));
        toolRunner.StartNextRunWith(); // a line that did not reach the runner must not leave the bar for a later run
    }

    public void RunRollTool(EditorAction action)
    {
        if (menu?.RollEntryFor(action) is { } entry)
        {
            RunRollMenu(entry);
        }
    }

    public void RunRollMenu(MenuEntry entry) => RunFromRoll(() => RunMenu(entry));

    /// <summary>
    /// A change made from the roll without a window is heard at once: the song plays on. A run that changed nothing (Stop all sound comes this way too)
    /// starts nothing, and one that showed a window leaves the sound stopped.
    /// </summary>
    private void RunFromRoll(Action run)
    {
        bool wasPlaying = transport?.IsPlaying == true;
        int revision = screen?.History.SongRevision ?? 0;
        toolRunner.ForgetWindow();
        run();
        if (screen is not null && screen.History.SongRevision != revision && !toolRunner.OpenedWindow)
        {
            PlayAgainIfWasPlaying(wasPlaying);
        }
    }

    public bool PlayLineIsBar => IsBarPlayLine;

    public bool IsLooping => PlayLoops;


    public void MovePlayPosition(BeatPosition position)
    {
        if (screen is null)
        {
            return;
        }

        // The position comes from the roll's own model of this score, so the bar and beat exist.
        var bar = screen.Score.Tracks[position.Track].Staves[position.Staff].Bars[position.Bar];
        screen.Cursor.MoveTo(bar.Voices[position.Voice].Beats[position.Beat], null, null, null);
        // A click on the roll's own ruler: the roll must not jump under the mouse.
        ShowCursorMoveInScore();
        PlayFromNewPlace();
    }

    public void RollScrolledByHand(int firstVisibleBar)
    {
        PauseFollowing();
        ScrollScoreWithRoll(firstVisibleBar);
    }

    /// <summary>In the split view the score scrolls to the bar at the roll's left edge (FR-T02); the roll is not told back, so the two never chase each other.</summary>
    private void ScrollScoreWithRoll(int bar)
    {
        if (screen is null || MusicView != MusicViewKind.Split)
        {
            return;
        }

        int before = screen.FirstBar;
        screen.ScrollToBar(bar);
        syncedFirstBar = screen.FirstBar;
        if (screen.FirstBar != before)
        {
            Redraw();
        }
    }

    /// <summary>In the split view the roll scrolls to the bar at the score's top, when the score was scrolled (by its bar, the wheel, the cursor or the song strip: FR-T02).</summary>
    private void ScrollRollWithScore()
    {
        if (screen is null || MusicView != MusicViewKind.Split || screen.FirstBar == syncedFirstBar)
        {
            return;
        }

        syncedFirstBar = screen.FirstBar;
        PianoRoll.ScrollToBar(screen.FirstBar);
    }

    public void RunEditorAction(EditorAction action) => RunAction(action);

    public bool IsPlayOptionOn(EditorAction action) => action switch
    {
        EditorAction.ToggleLoop => PlayLoops,
        EditorAction.ToggleMetronome => HasMetronome,
        EditorAction.ToggleCountIn => HasCountIn,
        _ => false,
    };

    /// <summary>Ctrl+Space: with a time selection in the roll's ruler it plays that time (FR-M02), else the selected music as before.</summary>
    private void PlaySelectionOrTime()
    {
        if (ShowsRoll && PianoRoll.TimeSelection is { } range)
        {
            Play(timeSelection: range);
            return;
        }

        Play(selectionOnly: true);
    }

    public void SelectFromRoll(IReadOnlyList<SelectedItem> items, SelectionMode mode)
    {
        if (screen is null)
        {
            return;
        }

        if (mode == SelectionMode.New)
        {
            screen.Selection.Clear();
        }

        ChangeSelection(items, mode);
        UpdateOverlay();
    }

    public void ActivateTrackFromRoll(int track) => GoToTrack(track, scrollsRoll: false, scrollsScore: false);

    public void ShowCursorFromRoll() => UpdateOverlay();

    /// <summary>An eye of the roll's track list was clicked: the check box of that track in the track strip changes, so the score and the roll follow.</summary>
    public void ToggleTrackShownFromRoll(int track)
    {
        if (screen is null || track < 0 || track >= TrackChoices.Count)
        {
            return;
        }

        var shown = RollTrackList.Toggled(screen.ShownTracks, track, screen.Cursor.Track, TrackChoices.Count);
        TrackChoices[track].IsShown = shown.Contains(track);
    }

    public void ClearSelectionFromRoll()
    {
        screen?.Selection.Clear();
        UpdateOverlay();
    }

    /// <summary>The roll's notes join or leave the shared selection: the roll's keeper maps them to the score's notes (a tie chain is selected whole).</summary>
    private void ChangeSelection(IReadOnlyList<SelectedItem> items, SelectionMode mode)
    {
        if (screen is null || items.Count == 0)
        {
            return;
        }

        if (screen.RollSync is { } sync)
        {
            sync.SelectFromRoll(items, mode);
            return;
        }

        var combine = mode == SelectionMode.Subtract ? SelectionCombine.Subtract : SelectionCombine.Add;
        screen.Selection.Combine(screen.Score, items, combine);
    }

    public void HearPitches(int track, IReadOnlyList<int> pitches, bool isDrums, int? velocity, long tick, bool isRequested = false)
    {
        bool isHeard = transport is { IsPlaying: false } && (isRequested || transport.HearsEntries);
        if (isHeard)
        {
            PlayPreview(track, pitches, isDrums, velocity, tick);
        }
    }

    public string HearChord(int track, IReadOnlyList<int> pitches, long tick)
    {
        if (transport?.IsPlaying == true)
        {
            return "Stop playing to hear the chord.";
        }

        PlayPreview(track, pitches, isDrums: false, velocity: null, tick);
        return "";
    }

    private void PlayPreview(int track, IReadOnlyList<int> pitches, bool isDrums, int? velocity, long tick)
    {
        if (screen is null || track < 0 || track >= screen.Score.Tracks.Count)
        {
            return;
        }

        byte[]? bytes = EditorPlayback.PreviewPitchesMidi(screen.Score.Tracks[track], pitches, isDrums, velocity, tick: tick);
        if (bytes is not null)
        {
            entryPlayer.Play(SoundTimeline.From(bytes), TimeSpan.Zero, []);
        }
    }

    public void StopAllSound()
    {
        entryPlayer.Stop();
        backingPlayer.Stop();
        if (transport?.IsPlaying == true)
        {
            PauseByPerson();
        }

        // A player sends its own all-notes-off only while it owns the sound; the keyboard's live notes and the pedal are let go here.
        MidiInputHub.ReleaseAll();
        SoundDevice.StopEverything();
    }

    /// <summary>
    /// The note menu is the Editor's own lines for a note (Delete, Copy, Cut, Paste, Select all), the roll's note tools (FR-E36) and the Tools submenu;
    /// the empty menu is Paste, Select all, Remove duplicate notes (the whole track) and Chord progression. Set velocity, Build chord, Chord progression and Harmonize are the tools of FR-E45, B22 and I18. The roll swaps Copy, Cut, Paste and Select all for its own.
    /// </summary>
    public IReadOnlyList<MenuEntry> RollMenuEntries(bool onNote)
    {
        if (menu is null)
        {
            return [];
        }

        EditorAction[] actions = onNote
            ? [EditorAction.Delete, EditorAction.Copy, EditorAction.Cut, EditorAction.Paste, EditorAction.SelectAll, .. NoteMenuLineActions(), .. RollLaneMenuTools]
            : [EditorAction.Paste, EditorAction.SelectAll, EditorAction.RemoveDuplicates, EditorAction.ChordProgression, EditorAction.HearStampChord];
        var entries = actions.Select(menu.EntryFor).OfType<MenuEntry>().ToList();
        if (!onNote)
        {
            return entries;
        }

        entries.AddRange(NoteMenuSubmenus(menu));
        entries.AddRange(RollToolMenuActions.Select(menu.RollEntryFor).OfType<MenuEntry>());
        var tools = menu.Items(MenuTarget.Note).FirstOrDefault(entry => entry.Label == EditorMenuBar.ToolsMenuTitle);
        if (tools is not null)
        {
            entries.Add(tools);
        }

        return entries;
    }

    /// <summary>The note tools that are lines of the note menu itself: those whose group is not one of the submenus of <see cref="NoteMenuSubmenus"/>.</summary>
    private static IEnumerable<EditorAction> NoteMenuLineActions() =>
        RollNoteTools.NoteMenuActions.Where(action => !RollNoteTools.NoteMenuSubmenuGroups.Contains(GroupOf(action)));

    /// <summary>The note tools of the Roll rhythm, Pitch and Pitch bend groups as one submenu each, named like the Tools menu's groups; an empty group has none.</summary>
    private static IEnumerable<MenuEntry> NoteMenuSubmenus(EditorMenu menu)
    {
        foreach (string group in RollNoteTools.NoteMenuSubmenuGroups)
        {
            var lines = RollNoteTools.NoteMenuActions.Where(action => GroupOf(action) == group).Select(menu.EntryFor).OfType<MenuEntry>().ToList();
            if (lines.Count > 0)
            {
                yield return new MenuEntry(group, Children: lines);
            }
        }
    }

    private static string? GroupOf(EditorAction action) => EditorTools.Registry.ForAction(action)?.Group;

    /// <summary>F3 and the Piano roll line: the roll alone (from the score or the split view), or the score again when the roll is alone.</summary>
    private void SwitchPianoRoll() => MusicView = MusicView == MusicViewKind.Roll ? MusicViewKind.Score : MusicViewKind.Roll;

    /// <summary>The Split view line: the roll goes under the score, or away again.</summary>
    private void ToggleSplitPianoRoll() => MusicView = MusicView == MusicViewKind.Split ? MusicViewKind.Score : MusicViewKind.Split;
}
