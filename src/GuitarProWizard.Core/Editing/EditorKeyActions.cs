using AlphaTab.Model;
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Runs the rows of <see cref="EditorKeys"/> on one open song: moves the cursor, grows the selection, types, and calls the
/// toolbar's and the history's commands. It holds the copied music (ScoreShaper's own clipboard). Every result goes to the
/// window as it is: a refusal says in plain words why nothing happened.
/// </summary>
public sealed class EditorKeyActions(EditorScreen screen, EditorToolbar toolbar)
{
    private const string NothingHere = "Place the cursor on a note or rest first.";
    private static string EnterOnTheTab => $"Press {EditorKeys.ShortcutOf(EditorAction.SwitchStaff)} to type on the staff, or type a fret.";
    private const string NothingCopied = "Copy or cut some music first.";
    private const string OpenedByTheWindow = "Ctrl+O opens a song from the window.";
    private const string SavedByTheWindow = "Ctrl+S saves from the window.";
    public const string DrumsHaveNoOctaves = "Drums have no octaves: Up and Down choose the drum.";
    public static string NoOctaveOnTab => $"On the tab there is no octave to move. Transpose ({EditorKeys.ShortcutOf(EditorAction.Transpose)}) moves the selected notes by an octave.";

    /// <summary>The copied music; the window keeps it from one song to the next.</summary>
    public ClipboardContent? Clipboard { get; set; }

    /// <summary>Asks which drum piece a pasted melodic rhythm becomes hits of (the window's small "Piece" dialog); null when the musician cancels. Unset, such a paste is refused.</summary>
    public Func<IReadOnlyList<DrumPiece>, DrumPiece?>? ChoosePiece { get; set; }

    /// <summary>Does what the key's row says. <paramref name="keyName"/> is the pressed key (a digit or letter row needs to know which).</summary>
    public EditResult Do(EditorKey key, string keyName)
    {
        var stepBefore = screen.History.LastCommand;
        int staffBefore = screen.Cursor.StaffIndex;
        bool isEntry = key.Action is EditorAction.Letter or EditorAction.EnterNote or EditorAction.Rest;
        var result = isEntry
            ? toolbar.SayingTheEntry(() => Perform(key, keyName), key.Action == EditorAction.Rest)
            : Perform(key, keyName);
        if (result.Success)
        {
            toolbar.Answer(AnswerTo(key.Action, stepBefore, staffBefore));
        }

        return result;
    }

    private EditResult Perform(EditorKey key, string keyName)
    {
        var cursor = screen.Cursor;
        char typed = EditorKeys.Normalize(keyName)[0];
        return key.Action switch
        {
            EditorAction.Fret => TypeFret(typed - '0'),
            EditorAction.Letter => TypeLetter(typed),
            EditorAction.EnterNote => EnterCursorNote(),
            EditorAction.ActiveVoice => screen.ChooseVoice(typed - '0'),
            EditorAction.ShorterNote => ChangeLength(shorter: true),
            EditorAction.LongerNote => ChangeLength(shorter: false),
            EditorAction.Rest => toolbar.Rest(),
            EditorAction.Dot => toolbar.ToggleDot(),
            EditorAction.Triplet => toolbar.Triplet(),
            EditorAction.Tie => toolbar.Tie(),
            EditorAction.SplitNote => toolbar.Split(),
            EditorAction.JoinNotes => toolbar.Join(),
            EditorAction.HalveLengths => toolbar.ScaleLengths(longer: false),
            EditorAction.DoubleLengths => toolbar.ScaleLengths(longer: true),
            EditorAction.DoubleDot => toolbar.ToggleDoubleDot(),
            EditorAction.Quintuplet => toolbar.Tuplet(5),
            EditorAction.Sextuplet => toolbar.Tuplet(6),
            EditorAction.Septuplet => toolbar.Tuplet(7),
            EditorAction.ClearBar => toolbar.ClearBar(),
            EditorAction.InsertMode => ToggleInsertMode(),
            EditorAction.PreviousBeat => MoveCursor(cursor.PreviousBeat),
            EditorAction.NextBeat => MoveCursor(cursor.NextBeat),
            EditorAction.Up => MoveCursor(UpOrDown(1)),
            EditorAction.Down => MoveCursor(UpOrDown(-1)),
            EditorAction.OctaveUp => MoveByOctave(1),
            EditorAction.OctaveDown => MoveByOctave(-1),
            EditorAction.SwitchStaff => SwitchStaff(),
            EditorAction.BarStart => MoveCursor(cursor.BarStart),
            EditorAction.BarEnd => MoveCursor(cursor.BarEnd),
            EditorAction.SongStart => MoveCursor(cursor.FirstItem),
            EditorAction.SongEnd => MoveCursor(cursor.LastItem),
            EditorAction.PageUp => Scroll(-1),
            EditorAction.PageDown => Scroll(1),
            EditorAction.GoToBar => EditResult.Done([]), // the window opens the Go to box, which runs EditorGoTo
            EditorAction.PreviousSection => StepSection(-1),
            EditorAction.NextSection => StepSection(1),
            EditorAction.ExtendLeft => Extend(cursor.PreviousBeat),
            EditorAction.ExtendRight => Extend(cursor.NextBeat),
            EditorAction.SelectAll => SelectAll(),
            EditorAction.SelectionMode => NextSelectionMode(),
            EditorAction.ClearSelection => ClearSelection(),
            EditorAction.Undo => screen.Undo(),
            EditorAction.Redo => screen.Redo(),
            EditorAction.Copy => Copy(),
            EditorAction.Cut => Cut(),
            EditorAction.Paste => Paste(),
            EditorAction.Delete => Delete(),
            EditorAction.OpenSong => EditResult.Refused(OpenedByTheWindow),
            EditorAction.Save => EditResult.Refused(SavedByTheWindow),
            EditorAction.RenameSong => EditResult.Done([]), // the window asks the new name (EditorFileActions)
            EditorAction.ContextMenu => EditResult.Done([]), // the window opens the menu (EditorMenu says what is in it)
            EditorAction.NextToCheck => EditResult.Done([]), // the window goes to the next note to check (AudioReview)
            EditorAction.PlayPause or EditorAction.StopPlay => EditResult.Done([]), // the window plays (EditorTransport)
            EditorAction.PreviousBar => MoveCursor(cursor.PreviousBar),
            EditorAction.NextBar => MoveCursor(cursor.NextBar),
            EditorAction.PreviousTrack => MoveCursor(cursor.PreviousTrack),
            EditorAction.NextTrack => MoveCursor(cursor.NextTrack),
            _ when key.Scope == EditorKeyScope.Roll => EditResult.Done([]), // the piano roll runs it (RollKeyEdits and the roll's view model)
            _ when EditorKeys.IsRunByWindow(key.Action) => EditResult.Done([]), // the window runs it (files, bars, spelling, view, checking)
            _ => throw new ArgumentOutOfRangeException(nameof(key), key.Action, "This key has no command."),
        };
    }

    /// <summary>The short sentence a screen reader hears after a key that changed something; "" when the cursor's place says it already.</summary>
    private string AnswerTo(EditorAction action, IEditCommand? stepBefore, int staffBefore) => action switch
    {
        EditorAction.InsertMode => screen.Entry.IsInsertMode ? "Insert mode" : "Overwrite mode",
        EditorAction.ActiveVoice => $"Voice {screen.Cursor.ActiveVoice + 1}",
        // A change to another staff of the track is named by the place sentence, which this must not replace.
        EditorAction.SwitchStaff when screen.Cursor.StaffIndex == staffBefore => screen.Cursor.Kind == StaffKind.Tab ? "Tab" : "Staff",
        EditorAction.ExtendLeft or EditorAction.ExtendRight or EditorAction.SelectAll or EditorAction.ClearSelection => SpokenAnswers.OfSelection(screen),
        EditorAction.SelectionMode => SpokenAnswers.OfSelectionMode(screen.Selection.Mode),
        EditorAction.Copy => $"Copied {SpokenAnswers.SizeOf(screen.Score, Targets())}",
        EditorAction.Undo => $"Undone: {stepBefore?.Description}",
        EditorAction.Redo => $"Redone: {screen.History.LastCommand?.Description}",
        _ => "",
    };

    /// <summary>Does what the action's first key does (the context menu's Cut, Copy, Paste and Delete run through here).</summary>
    public EditResult Do(EditorAction action)
    {
        var row = EditorKeys.All.First(candidate => candidate.Action == action);
        return Do(row, EditorKeys.KeysOf(row).First());
    }

    /// <summary>Up (1) or Down (-1): the next string on the tab, the next note of the key on the staff, the next drum of the kit on a drum track.</summary>
    private Action UpOrDown(int direction)
    {
        if (screen.Cursor.IsOnDrums)
        {
            return () => screen.Cursor.DrumStep(direction);
        }

        if (screen.Cursor.Kind == StaffKind.Tab)
        {
            return direction > 0 ? screen.Cursor.StringUp : screen.Cursor.StringDown;
        }

        return () => screen.Cursor.PitchStep(direction);
    }

    /// <summary>Typing ends the selection (like a move does), so the next dot, tie or length goes to the beat under the screen.Cursor. On the staff a digit writes that fret on the string nearest the cursor's line or space; on a drum track any digit puts the screen.Cursor's drum in or takes it out.</summary>
    private EditResult TypeFret(int fret)
    {
        if (screen.Cursor.IsOnDrums)
        {
            return PaneEntry.ToggleDrum(screen, screen.Cursor.Pitch);
        }

        bool isStringed = screen.Score.Tracks[screen.Cursor.Track].Staves[0].IsStringed;
        screen.Selection.Clear();
        return screen.Finish(screen.Entry.TypeFret(fret, choosesString: screen.Cursor.Kind == StaffKind.Standard && isStringed));
    }

    /// <summary>Enter: on the staff the note at the cursor's line or space; on a drum track the hit of the cursor's drum (as a digit does); on the tab nothing (the digits write there).</summary>
    private EditResult EnterCursorNote()
    {
        if (screen.Cursor.IsOnDrums)
        {
            return PaneEntry.ToggleDrum(screen, screen.Cursor.Pitch);
        }

        if (screen.Cursor.Kind == StaffKind.Tab)
        {
            return EditResult.Refused(EnterOnTheTab);
        }

        screen.Selection.Clear();
        return screen.Finish(screen.Entry.EnterCursorPitch());
    }

    private EditResult TypeLetter(char letter)
    {
        screen.Selection.Clear();
        return screen.Finish(screen.Entry.TypeLetter(letter));
    }

    /// <summary>One step shorter (a half becomes a quarter) or longer; the toolbar's length command does the change.</summary>
    private EditResult ChangeLength(bool shorter)
    {
        // A selection changes each beat from its own length (as Halve and Double lengths do), not to the first beat's length.
        if (!screen.Selection.IsEmpty)
        {
            return toolbar.ScaleLengths(longer: !shorter);
        }

        int number = (int)toolbar.Length;
        var length = (Duration)(shorter ? number * 2 : number / 2);
        if (length >= Duration.Whole && length <= Duration.SixtyFourth)
        {
            return toolbar.SetLength(length);
        }

        return EditResult.Refused(shorter ? "This is already a 1/64 note, the shortest length." : "This is already a 1/1 note, the longest length.");
    }

    private EditResult ToggleInsertMode()
    {
        screen.Entry.IsInsertMode = !screen.Entry.IsInsertMode;
        return EditResult.Done([]);
    }

    /// <summary>Like a move, but a track with one staff refuses, and then the selection stays.</summary>
    private EditResult SwitchStaff()
    {
        var result = screen.Cursor.SwitchStaff();
        if (!result.Success)
        {
            return result;
        }

        screen.Selection.Clear();
        screen.ShowCursorTrack();
        return result;
    }

    /// <summary>Only the cursor of the standard staff moves by octaves; on a drum track and on the tab nothing changes, the selection included.</summary>
    private EditResult MoveByOctave(int direction)
    {
        if (screen.Cursor.IsOnDrums)
        {
            return EditResult.Refused(DrumsHaveNoOctaves);
        }

        if (screen.Cursor.Kind == StaffKind.Tab)
        {
            return EditResult.Refused(NoOctaveOnTab);
        }

        return MoveCursor(() => screen.Cursor.PitchOctave(direction));
    }

    /// <summary>A plain move ends the selection, so the next change goes to the beat under the cursor.</summary>
    private EditResult MoveCursor(Action move)
    {
        screen.Selection.Clear();
        move();
        screen.ShowCursorTrack();
        return EditResult.Done([]);
    }

    /// <summary>Ctrl+Alt+Left and Ctrl+Alt+Right: the cursor goes to the first beat of the previous or next section marker's bar (and the window scrolls there).</summary>
    private EditResult StepSection(int direction)
    {
        var result = EditorGoTo.Step(screen, direction);
        if (result.Success)
        {
            screen.ShowCursorTrack();
        }

        return result;
    }

    private EditResult Scroll(int direction)
    {
        screen.ScrollLines(direction * Math.Max(1, screen.Placed.Count - 1));
        return EditResult.Done([]);
    }

    /// <summary>
    /// Shift and an arrow: with a selection one step on from its second end (wherever the cursor stands), else from the beat the cursor is on. The column
    /// after the last beat is no beat, so the cursor does not step into it.
    /// </summary>
    private EditResult Extend(Action move)
    {
        if (screen.Selection.SecondEnd(screen.Score) is { } end)
        {
            screen.Cursor.MoveToBeat(end);
        }

        var start = screen.Cursor.CurrentBeat;
        move();
        var target = screen.Cursor.CurrentBeat ?? start;
        if (target is null)
        {
            return EditResult.Refused(NothingHere);
        }

        if (screen.Cursor.CurrentBeat is null)
        {
            screen.Cursor.MoveToBeat(target);
        }

        if (screen.Selection.IsEmpty)
        {
            screen.Selection.SelectBeat(start ?? target);
        }

        screen.Selection.ExtendTo(target, screen.ShownTracks);
        return EditResult.Done([]);
    }

    private EditResult SelectAll()
    {
        screen.Selection.SelectSong(screen.Score);
        return EditResult.Done([]);
    }

    /// <summary>Esc: nothing is selected any more (the cursor stays where it is).</summary>
    private EditResult ClearSelection()
    {
        screen.Selection.Clear();
        return EditResult.Done([]);
    }

    /// <summary>The mode switch one step on: New, Add, Subtract, and New again. The selection itself is not changed.</summary>
    private EditResult NextSelectionMode()
    {
        var selection = screen.Selection;
        selection.Mode = (SelectionMode)(((int)selection.Mode + 1) % Enum.GetValues<SelectionMode>().Length);
        return EditResult.Done([]);
    }

    /// <summary>The selection, else the note under the cursor (on a chord the cursor's string), else the beat.</summary>
    private List<SelectedItem> Targets()
    {
        if (!screen.Selection.IsEmpty)
        {
            return screen.Selection.Items.ToList();
        }

        var position = screen.Cursor.EditPosition;
        var note = screen.Cursor.MatchingNote;
        return position is null ? [] : [new SelectedItem(position, note is null ? null : Selection.NoteKey(note))];
    }

    /// <summary>Why a key found nothing to work on: the chosen voice the bar lacks, else the problem of the copy, else no beat here.</summary>
    private string WhyNothing(string problem)
    {
        string missingVoice = screen.Selection.IsEmpty ? screen.Cursor.MissingVoiceSentence : "";
        if (missingVoice.Length > 0)
        {
            return missingVoice;
        }

        return problem.Length > 0 ? problem : NothingHere;
    }

    private EditResult Copy()
    {
        var targets = Targets();
        var copied = ClipboardContent.Copy(screen.Score, targets, out string problem);
        NoteUnchecked(copied, targets);
        Clipboard = copied ?? Clipboard;
        return copied is null ? EditResult.Refused(WhyNothing(problem)) : EditResult.Done([]);
    }

    private EditResult Cut()
    {
        var targets = Targets();
        var copied = ClipboardContent.Copy(screen.Score, targets, out string problem);
        if (copied is null)
        {
            return EditResult.Refused(WhyNothing(problem));
        }

        NoteUnchecked(copied, targets); // before the cut takes the marks off the notes
        var result = screen.Apply(new CutCommand(targets));
        Clipboard = result.Success ? copied : Clipboard;
        return result;
    }

    private EditResult Paste()
    {
        if (Clipboard is null)
        {
            return EditResult.Refused(NothingCopied);
        }

        var position = PastePosition();
        DrumPiece? piece = null;
        if (Clipboard.PieceStaff(screen.Score, position) is { } drumStaff && ChoosePiece is not null)
        {
            piece = ChoosePiece(DrumKit.PiecesOf(drumStaff));
            if (piece is null)
            {
                return EditResult.Done([]); // the musician cancelled the Piece dialog
            }
        }

        var result = screen.Apply(new PasteCommand(Clipboard, position, piece, screen.Cursor.ActiveVoice));
        string unchecked_ = UncheckedNotes.Sentence(Clipboard.UncheckedCount, "song");
        return result.Success && unchecked_.Length > 0 ? result with { Message = $"{result.Message} {unchecked_}".TrimStart() } : result;
    }

    /// <summary>
    /// The paste starts at the cursor; when the cursor stands in a marked passage, at the first beat of that passage on its topmost track. A passage the
    /// cursor has left (after playing or an undo) does not count.
    /// </summary>
    private BeatPosition PastePosition()
    {
        // After the last bar the cursor is on no beat: the paste adds the bars it needs there and starts at the first of them.
        var cursor = screen.Cursor;
        var position = cursor.Position ?? new BeatPosition(cursor.Track, cursor.StaffIndex, cursor.Bar, cursor.ActiveVoice, 0);
        var marked = screen.Selection.Items.Select(item => item.Position).Distinct().ToList();
        if (marked.Count < 2 || !marked.Contains(position))
        {
            return position;
        }

        return marked.OrderBy(place => place.Track).ThenBy(place => place.Staff).ThenBy(place => place.Bar)
            .ThenBy(place => Selection.Find(screen.Score, place)?.DisplayStart ?? 0).ThenBy(place => place.Beat)
            .First();
    }

    private void NoteUnchecked(ClipboardContent? copied, IReadOnlyList<SelectedItem> targets)
    {
        if (copied is not null)
        {
            copied.UncheckedCount = UncheckedNotes.CountAmong(screen.Score, screen.Review, targets);
        }
    }

    private EditResult Delete()
    {
        var targets = Targets();
        return targets.Count == 0 ? EditResult.Refused(WhyNothing("")) : screen.Apply(new DeleteSelectionCommand(targets));
    }
}
