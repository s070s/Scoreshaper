using GuitarProWizard.Core.Help;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>The keys the window runs itself (EditorKeys.IsRunByWindow): files, bars, spelling, views and checking. Each one does what its button or menu line does.</summary>
public sealed partial class EditorViewModel
{
    /// <summary>Runs the action of a key of the window. Nothing happens when its button would be off (no song, the Demo) or no song is open.</summary>
    public void RunWindowAction(EditorAction action)
    {
        if (ActOnRollAlone(action))
        {
            return;
        }

        switch (action)
        {
            case EditorAction.NewSong:
                NewSong();
                return;
            case EditorAction.ToggleFiles:
                IsFilesPanelShown = !IsFilesPanelShown;
                return;
            case EditorAction.ToggleFullScreen:
                IsFullScreen = !IsFullScreen;
                return;
        }

        if (screen is null)
        {
            return;
        }

        switch (action)
        {
            case EditorAction.SaveAs:
                RunIfEnabled(SaveAsCommand);
                break;
            case EditorAction.SaveCopy:
                RunIfEnabled(SaveCopyCommand);
                break;
            case EditorAction.Print:
                OpenPrint();
                break;
            case EditorAction.CloseSong:
                CloseSong();
                break;
            case EditorAction.DeleteSong:
                RunIfEnabled(DeleteSongCommand);
                break;
            case EditorAction.ShowInFolder:
                RunIfEnabled(ShowSongInFolderCommand);
                break;
            case EditorAction.ZoomIn:
                ChangeZoom(1);
                break;
            case EditorAction.ZoomOut:
                ChangeZoom(-1);
                break;
            case EditorAction.ToggleLayout:
                IsPageLayout = !IsPageLayout;
                break;
            case EditorAction.ToggleDetails:
                IsSidePanelShown = !IsSidePanelShown;
                break;
            case EditorAction.ToggleFretboard:
                IsFretboardShown = !IsFretboardShown;
                break;
            case EditorAction.TogglePercussion:
                IsPercussionShown = !IsPercussionShown;
                break;
            case EditorAction.ToggleMixer:
                IsMixerShown = !IsMixerShown;
                break;
            case EditorAction.SwitchPianoRoll:
                SwitchPianoRoll();
                break;
            case EditorAction.SplitPianoRoll:
                ToggleSplitPianoRoll();
                break;
            case EditorAction.Follow:
                FollowPlay();
                break;
            case EditorAction.NextToCheck:
                NextToCheck();
                break;
            case EditorAction.PreviousToCheck:
                PreviousToCheck();
                break;
            case EditorAction.KeepUnsure:
                KeepUnsure();
                break;
            case EditorAction.DeleteUnsure:
                DeleteUnsure();
                break;
            case EditorAction.AcceptAllUnsure:
                AcceptAllUnsure();
                break;
            case EditorAction.CheckBarLengths:
                RunCheckBarLengths();
                break;
            case EditorAction.CheckSong:
                OpenSongCheck(onlyBarLengths: false);
                break;
            case EditorAction.FindTool:
                OpenToolFinder();
                break;
            case EditorAction.AddTrack:
                OpenAddTrack();
                break;
            case EditorAction.SelectAlternating:
                RunSelectEveryNth();
                break;
            case EditorAction.PlaySelection:
                PlaySelectionOrTime();
                break;
            case EditorAction.ToggleLoop:
                PlayLoops = !PlayLoops;
                SayAnswer(PlaySettingWords.Loop(PlayLoops));
                break;
            case EditorAction.ToggleMetronome:
                HasMetronome = !HasMetronome;
                SayAnswer(PlaySettingWords.Metronome(HasMetronome));
                break;
            case EditorAction.ToggleCountIn:
                HasCountIn = !HasCountIn;
                SayAnswer(PlaySettingWords.CountIn(HasCountIn));
                break;
            case EditorAction.SlowerPlay:
                StepSpeed(-1);
                break;
            case EditorAction.FasterPlay:
                StepSpeed(1);
                break;
            case EditorAction.SpeedTrainer:
                OpenSpeedTrainer();
                break;
            case EditorAction.SelectBar:
                RunMenuLine(action);
                SayAnswer(SpokenAnswers.OfSelection(screen));
                break;
            default:
                RunMenuLine(action);
                break;
        }
    }

    /// <summary>Ctrl+Shift+L: the Select with offset dialog, opened with Pick set to Every Nth and Offset 0 (Every, Grid and Select keep their saved values).</summary>
    private void RunSelectEveryNth()
    {
        toolRunner.StartNextRunWith(GridSelect.EveryNthStart);
        RunMenuLine(EditorAction.SelectWithOffset);
        toolRunner.StartNextRunWith(); // a line that did not reach the runner must not leave these values for a later run
    }

    /// <summary>The bar and spelling keys do what the line of the right-click menu does (EditorMenu.EntryFor).</summary>
    private void RunMenuLine(EditorAction action)
    {
        if (menu?.EntryFor(action) is { } entry)
        {
            RunMenu(entry);
        }
    }

    private static void RunIfEnabled(IRelayCommand command)
    {
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }
    }

    /// <summary>What the menu bar needs to switch its lines on or off. Asked when a menu opens, never while drawing.</summary>
    public EditorMenuState MenuBarState() => new(
        HasSong,
        CanSave,
        HasOpenFile,
        CanChangeOpenFile,
        CanUndo,
        CanRedo,
        // The menu lines stay after the check bar has gone: Undo can bring notes to check back.
        screen?.Review is not null,
        HasCurrentUnsure,
        screen is not null && screen.Score.Tracks[screen.Cursor.Track].Staves[0].IsStringed,
        screen is not null && !screen.Selection.IsEmpty,
        toolRunner.LastToolNeeds,
        screen is not null && screen.LaneClipboard.Count > 0,
        IsPageLayout,
        screen is not null && screen.Score.Tracks[screen.Cursor.Track].Staves[0].IsPercussion,
        screen is not null && !IsRollTheMusicPart && TechniqueMenu.HasItemUnderCursor(screen.Cursor),
        screen is not null && screen.Cursor.Kind == StaffKind.Tab,
        PianoRoll.CanLockScale);

    /// <summary>The part of the music that had the keyboard last; the view says so (an open menu takes the keyboard itself).</summary>
    public MusicPart LastMusicPart { get; set; } = MusicPart.Score;

    private bool IsRollTheMusicPart => MusicFocus.PartFor(MusicView, LastMusicPart, isClickFromRoll: false) == MusicPart.Roll;

    /// <summary>The words of a mark's line for what it would do now ("Remove palm mute", "Join beam here"), else the line's own words.</summary>
    public string MarkLineLabel(MenuBarItem item) =>
        screen is not null && item.Action is { } action && EditorTools.Registry.ForAction(action) is { } tool
            ? tool.MenuLabelFor(screen, takesCursorNote: !IsRollTheMusicPart)
            : item.Label;

    /// <summary>The words of the Selection mode line: the mode that is on.</summary>
    public string SelectionModeLine => EditorMenuBar.SelectionModeLine(screen?.Selection.Mode ?? SelectionMode.New);

    /// <summary>Whether a checkable line of the menu bar is on.</summary>
    public bool IsSettingOn(MenuSetting setting) => setting switch
    {
        MenuSetting.PlayLineAsBar => IsBarPlayLine,
        MenuSetting.HearEnteredNotes => HearsEnteredNotes,
        MenuSetting.MuteHiddenTracks => MutesHiddenTracks,
        MenuSetting.PlayRepeats => PlayRepeats,
        MenuSetting.FitWidth => FitsWidth,
        MenuSetting.PlayLoops => PlayLoops,
        MenuSetting.Metronome => HasMetronome,
        MenuSetting.CountIn => HasCountIn,
        MenuSetting.PianoRoll => MusicView == MusicViewKind.Roll,
        MenuSetting.PianoRollSplit => MusicView == MusicViewKind.Split,
        MenuSetting.VelocityLane => PianoRoll.IsLaneShown,
        MenuSetting.RollSnap => PianoRoll.SnapsToGrid,
        MenuSetting.RollScaleLock => PianoRoll.IsScaleLocked,
        MenuSetting.RollDegrees => PianoRoll.ShowsDegrees,
        MenuSetting.RollStampPreview => PianoRoll.IsStampPreviewOn,
        MenuSetting.MuteTrack => screen is not null && screen.Mixer.IsMuted(screen.Cursor.Track),
        MenuSetting.SoloTrack => screen is not null && screen.Mixer.IsSoloed(screen.Cursor.Track),
        MenuSetting.InsertMode => screen?.Entry.IsInsertMode == true,
        MenuSetting.FilesPanel => IsFilesPanelShown,
        MenuSetting.DetailsPanel => IsSidePanelShown,
        MenuSetting.FullScreen => IsFullScreen,
        MenuSetting.Fretboard => IsFretboardShown,
        MenuSetting.Percussion => IsPercussionShown,
        MenuSetting.Mixer => IsMixerShown,
        MenuSetting.PageLayout => IsPageLayout,
        MenuSetting.ColourVoices => ColourVoices,
        MenuSetting.EditOneVoice => EditOneVoice,
        MenuSetting.HideEmptyRests => HideEmptyRests,
        MenuSetting.HideEmptyStaves => HideEmptyStaves,
        MenuSetting.MultiBarRests => MultiBarRests,
        MenuSetting.ConcertPitch => ConcertPitch,
        MenuSetting.ShowDynamics => screen is not null && !screen.Score.Stylesheet.HideDynamics,
        MenuSetting.MidiKeyboard => MidiKeyboardEntry,
        MenuSetting.Record => scoreTake.IsRecording || PianoRoll.IsRecording,
        _ => false,
    };

    /// <summary>Whether a line of the menu bar is on: its setting, or for a line of a list whether it is the choice in use.</summary>
    public bool IsLineOn(MenuBarItem item) => item.Choice is { } choice ? choice == ChoiceInUse(item.Setting) : IsSettingOn(item.Setting);

    private int? ChoiceInUse(MenuSetting list) => list switch
    {
        MenuSetting.LineDelay => LineDelayMilliseconds,
        MenuSetting.MetronomeVolume => MetronomeVolumePercent,
        MenuSetting.MetronomeSound => (int)MetronomeSound,
        MenuSetting.CountInLength => CountInBars,
        _ => null,
    };

    private void Choose(MenuSetting list, int choice)
    {
        switch (list)
        {
            case MenuSetting.LineDelay:
                LineDelayMilliseconds = choice;
                break;
            case MenuSetting.MetronomeVolume:
                MetronomeVolumePercent = choice;
                break;
            case MenuSetting.MetronomeSound:
                MetronomeSound = (ClickSound)choice;
                break;
            case MenuSetting.CountInLength:
                CountInBars = choice;
                break;
        }
    }

    /// <summary>Whether the voice (1 to 4) is the one typing goes to now: the Voice menu ticks it.</summary>
    public bool IsActiveVoice(int voice) => screen is not null && screen.Cursor.ActiveVoice == voice - 1;

    /// <summary>A line of the menu bar was chosen: it does what its key (or its line of the track menu) does.</summary>
    public void RunMenuBarItem(MenuBarItem item)
    {
        TakeTypedValue();
        if (item.Choice is { } choice)
        {
            Choose(item.Setting, choice);
        }
        else if (item.Setting != MenuSetting.None && !EditorMenuBar.IsTickOnly(item.Setting))
        {
            SwitchSetting(item.Setting);
        }
        else if (item.Voice > 0)
        {
            PickStatus(StatusPickKind.Voice, item.Voice - 1);
        }
        else if (item.Action is { } action)
        {
            RunAction(action);
        }
        else if (item.App is AppKeyAction.Shortcuts)
        {
            Dialogs.ShowShortcuts();
        }
        else if (menu?.TrackEntry(item.TrackLine) is { } entry)
        {
            RunMenu(entry);
        }
    }

    private void SwitchSetting(MenuSetting setting)
    {
        switch (setting)
        {
            case MenuSetting.PlayLineAsBar:
                IsBarPlayLine = !IsBarPlayLine;
                break;
            case MenuSetting.HearEnteredNotes:
                HearsEnteredNotes = !HearsEnteredNotes;
                break;
            case MenuSetting.MuteHiddenTracks:
                MutesHiddenTracks = !MutesHiddenTracks;
                break;
            case MenuSetting.PlayRepeats:
                PlayRepeats = !PlayRepeats;
                break;
            case MenuSetting.FitWidth:
                FitsWidth = !FitsWidth;
                break;
            case MenuSetting.ColourVoices:
                ColourVoices = !ColourVoices;
                break;
            case MenuSetting.EditOneVoice:
                EditOneVoice = !EditOneVoice;
                break;
            case MenuSetting.HideEmptyRests:
                HideEmptyRests = !HideEmptyRests;
                break;
            case MenuSetting.HideEmptyStaves:
                HideEmptyStaves = !HideEmptyStaves;
                break;
            case MenuSetting.MultiBarRests:
                MultiBarRests = !MultiBarRests;
                break;
            case MenuSetting.ConcertPitch:
                ConcertPitch = !ConcertPitch;
                break;
            case MenuSetting.PartsWindow:
                OpenParts();
                break;
            case MenuSetting.ExportWindow:
                OpenExport();
                break;
            case MenuSetting.TextTabExport:
                ExportTextTab();
                break;
            case MenuSetting.TextTabCopy:
                CopyTextTab();
                break;
            case MenuSetting.MusicXmlExport:
                ExportMusicXml();
                break;
            case MenuSetting.AudioExport:
                ExportAudio();
                break;
            case MenuSetting.SaveTemplate:
                SaveAsTemplate();
                break;
            case MenuSetting.ShowDynamics when screen is not null:
                Apply(new ShowDynamicsCommand(screen.Score.Stylesheet.HideDynamics));
                break;
            case MenuSetting.PlayLoops:
                PlayLoops = !PlayLoops;
                break;
            case MenuSetting.MidiKeyboard:
                MidiKeyboardEntry = !MidiKeyboardEntry;
                break;
            case MenuSetting.Record:
                ToggleScoreRecording();
                break;
            case MenuSetting.WriteLastTake:
                WriteLastTake();
                break;
            case MenuSetting.BackingAudio:
                AddBackingAudio();
                break;
            case MenuSetting.Metronome:
                HasMetronome = !HasMetronome;
                break;
            case MenuSetting.CountIn:
                HasCountIn = !HasCountIn;
                break;
            case MenuSetting.PianoRoll:
                SwitchPianoRoll();
                break;
            case MenuSetting.PianoRollSplit:
                ToggleSplitPianoRoll();
                break;
            case MenuSetting.VelocityLane:
                PianoRoll.IsLaneShown = !PianoRoll.IsLaneShown;
                break;
            case MenuSetting.RollSnap:
                PianoRoll.SnapsToGrid = !PianoRoll.SnapsToGrid;
                break;
            case MenuSetting.RollScaleLock:
                PianoRoll.IsScaleLocked = !PianoRoll.IsScaleLocked;
                break;
            case MenuSetting.RollDegrees:
                PianoRoll.ShowsDegrees = !PianoRoll.ShowsDegrees;
                break;
            case MenuSetting.RollStampPreview:
                PianoRoll.IsStampPreviewOn = !PianoRoll.IsStampPreviewOn;
                break;
            case MenuSetting.MuteTrack when screen is not null:
                screen.Mixer.SetMuted(screen.Cursor.Track, !screen.Mixer.IsMuted(screen.Cursor.Track));
                break;
            case MenuSetting.SoloTrack when screen is not null:
                screen.Mixer.SetSoloed(screen.Cursor.Track, !screen.Mixer.IsSoloed(screen.Cursor.Track));
                break;
        }
    }

    /// <summary>With the roll alone on screen, Select all and Zoom of the menus and buttons work on the roll. False for every other case.</summary>
    private bool ActOnRollAlone(EditorAction action)
    {
        if (!RollEditorKeys.MenuActsOnRoll(MusicView, action))
        {
            return false;
        }

        if (action == EditorAction.SelectAll)
        {
            PianoRoll.SelectAllNotes();
            return true;
        }

        PianoRoll.ZoomTime(action == EditorAction.ZoomIn);
        return true;
    }

    /// <summary>The window's own actions run as their buttons do; every other action runs the row of its key, so a menu line and its key cannot differ.</summary>
    private void RunAction(EditorAction action)
    {
        if (ActOnRollAlone(action))
        {
            return;
        }

        switch (action)
        {
            case EditorAction.OpenSong:
                RunIfEnabled(OpenSongCommand);
                return;
            case EditorAction.Save:
                RunIfEnabled(SaveCommand);
                return;
            case EditorAction.OpenSongInRoll:
                // Needs no song (and no roll): the file is picked and opened here, so the line works in an empty Editor too.
                OpenSongInRoll();
                return;
            case EditorAction.RenameSong:
                RenameOpenSong();
                return;
        }

        if (EditorKeys.IsRunAsMenuLine(action))
        {
            RunWindowAction(action);
            return;
        }

        var row = EditorKeys.All.First(candidate => candidate.Action == action);
        RunKeyRow(row, EditorKeys.KeysOf(row).First());
    }

    /// <summary>The lines of the list a status line item opens (StatusPicks); none with no song.</summary>
    public IReadOnlyList<StatusPickChoice> StatusChoices(StatusPickKind kind) => screen is null ? [] : StatusPicks.Choices(screen, kind);

    /// <summary>A line of a status line list was chosen (Bar opens the Go to box instead). The track goes through the Active track box's own path, so a hidden track is shown and the music scrolls to it.</summary>
    public void PickStatus(StatusPickKind kind, int index)
    {
        TakeTypedValue();
        if (screen is null)
        {
            return;
        }

        if (kind == StatusPickKind.Bar)
        {
            OpenGoTo();
            return;
        }

        if (kind == StatusPickKind.Track)
        {
            if (index >= 0 && index < TrackChoices.Count)
            {
                GoToTrack(index);
                ShowTrackStates();
            }

            return;
        }

        var result = StatusPicks.Pick(screen, kind, index);
        ShowResult(result);
        UpdateOverlay();
    }

    /// <summary>The Insert button: the same switch as the Insert key.</summary>
    private void ToggleInsertMode()
    {
        if (screen is null)
        {
            return;
        }

        screen.Entry.IsInsertMode = !screen.Entry.IsInsertMode;
        RefreshToolbar();
    }
}
