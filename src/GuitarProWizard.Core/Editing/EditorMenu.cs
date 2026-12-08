using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>What a right-click menu belongs to: a note (or rest), a bar, or a track.</summary>
public enum MenuTarget
{
    Note,
    Bar,
    Track,
}

/// <summary>
/// One line of a context menu: its words, the key that does the same, and what it does. A line either runs an edit
/// (<paramref name="Run"/>), opens a field of the side panel (<paramref name="Opens"/>), or holds a submenu (<paramref name="Children"/>).
/// </summary>
public sealed record MenuEntry(string Label, string Shortcut = "", Func<EditResult>? Run = null, PanelField? Opens = null, IReadOnlyList<MenuEntry>? Children = null, EditorAction? Action = null);

/// <summary>
/// The context menus of the Editor (VIE-018, NOT-023) on one <see cref="EditorScreen"/>: which target a click or the menu
/// key means, and which lines each target's menu has. The lines reuse the toolbar, the key actions and the commands, so
/// a menu line does exactly what its key does. The window only shows the lines.
/// </summary>
public sealed class EditorMenu(EditorScreen screen, EditorToolbar toolbar, EditorKeyActions keys)
{
    private const string NoNote = "Place the cursor on a note first.";

    private EditorCursor Cursor => screen.Cursor;

    /// <summary>The last bar when the cursor is at the end of the song.</summary>
    private int Bar => Math.Min(Cursor.Bar, screen.Score.MasterBars.Count - 1);

    /// <summary>
    /// A right-click: puts the cursor (and a note's selection) where the click was and says which menu opens, or null when
    /// the click was off the music. A click on a note already selected keeps the whole selection, so the menu acts on all of it.
    /// </summary>
    public MenuTarget? Select(Hit? hit, int? track)
    {
        if (hit is null)
        {
            if (track is null)
            {
                return null;
            }

            screen.Selection.Clear();
            Cursor.GoToBar(Bar, track);
            return MenuTarget.Track;
        }

        if (hit.Beat.Voice.Index == 0)
        {
            Cursor.MoveTo(hit.Beat, hit.Kind, hit.StringNumber, hit.Pitch);
        }

        if (hit.Note is null)
        {
            screen.Selection.Clear();
            return MenuTarget.Bar;
        }

        bool isSelected = screen.Selection.Items.Any(item => item.Position == BeatPosition.Of(hit.Beat) && (item.NoteKey is null || item.NoteKey == Selection.NoteKey(hit.Note)));
        if (!isSelected)
        {
            screen.Selection.SelectNote(hit.Note);
        }

        return MenuTarget.Note;
    }

    /// <summary>The menu key or Shift+F10: the menu of the selected item; of the beat under the cursor when nothing is selected (a rest is a note item); of the track at the end of the song.</summary>
    public MenuTarget TargetAtCursor()
    {
        if (!screen.Selection.IsEmpty)
        {
            return MenuTarget.Note;
        }

        var beat = Cursor.CurrentBeat;
        if (beat is null)
        {
            return MenuTarget.Track;
        }

        return beat.Notes.Count == 0 || Cursor.MatchingNote is not null ? MenuTarget.Note : MenuTarget.Bar;
    }

    public IReadOnlyList<MenuEntry> Items(MenuTarget target) => target switch
    {
        MenuTarget.Note => NoteItems(),
        MenuTarget.Bar => BarItems(),
        _ => TrackItems(),
    };

    private List<MenuEntry> NoteItems() =>
    [
        Key("Cut", EditorAction.Cut),
        Key("Copy", EditorAction.Copy),
        Key("Paste", EditorAction.Paste),
        Key("Delete", EditorAction.Delete),
        new("Add", Children:
        [
            new("Rest", EditorKeys.ShortcutOf(EditorAction.Rest), toolbar.Rest),
            new(toolbar.IsTied ? "Untie" : "Tie", EditorKeys.ShortcutOf(EditorAction.Tie), toolbar.Tie),
            new(toolbar.HasDot ? "Remove dot" : "Dot", EditorKeys.ShortcutOf(EditorAction.Dot), toolbar.ToggleDot),
            new(toolbar.IsTuplet ? "Remove tuplet" : "Tuplet", EditorKeys.ShortcutOf(EditorAction.Triplet), toolbar.Triplet),
            new("Accidental", Children:
            [
                Key("Sharp", EditorAction.SpellSharp, () => Spell(NoteAccidentalMode.ForceSharp)),
                Key("Flat", EditorAction.SpellFlat, () => Spell(NoteAccidentalMode.ForceFlat)),
                Key("Natural", EditorAction.SpellNatural, () => Spell(NoteAccidentalMode.ForceNatural)),
                Key("Automatic", EditorAction.SpellAutomatic, () => Spell(NoteAccidentalMode.Default)),
            ]),
        ]),
    ];

    /// <summary>The line of the menu that does this action (a key that has a line in a menu), or null. Bar and note actions work on the cursor's bar and note, so the window runs the line whatever menu is open.</summary>
    public MenuEntry? EntryFor(EditorAction action) => Flatten(BarItems().Concat(NoteItems())).FirstOrDefault(entry => entry.Action == action);

    /// <summary>The line of the cursor's track menu with this label (the menu bar's track lines), or null when the track has none (Tuning on a drum track).</summary>
    public MenuEntry? TrackEntry(string label) => Flatten(TrackItems()).FirstOrDefault(entry => entry.Label == label);

    private static IEnumerable<MenuEntry> Flatten(IEnumerable<MenuEntry> entries) =>
        entries.SelectMany(entry => new[] { entry }.Concat(Flatten(entry.Children ?? [])));

    private List<MenuEntry> BarItems()
    {
        int bar = Bar;
        int track = Cursor.Track;
        return
        [
            Key("Paste", EditorAction.Paste),
            Key("Select bar", EditorAction.SelectBar, () => SelectBar(track, bar)),
            Key("Insert bar", EditorAction.InsertBar, () => ApplyBarChange(new InsertBarsCommand(bar, 1))),
            Key("Delete bar", EditorAction.DeleteBar, () => ApplyBarChange(new DeleteBarsCommand(bar, bar))),
            new("Add", Children:
            [
                Key("Time", EditorAction.TimeSignature, opens: PanelField.TimeSignature),
                Key("Key", EditorAction.KeySignature, opens: PanelField.Key),
                Key("Tempo", EditorAction.Tempo, opens: PanelField.Tempo),
                Key("Repeat", EditorAction.Repeat, opens: PanelField.Repeat),
                EndingItem(bar),
            ]),
        ];
    }

    /// <summary>"Ending" makes the bar a first ending; on a bar that has one the same place says "Remove ending" and takes it off.</summary>
    private MenuEntry EndingItem(int bar)
    {
        bool hasEnding = screen.Score.MasterBars[bar].AlternateEndings != 0;
        return hasEnding
            ? Key("Remove ending", EditorAction.Ending, () => screen.Apply(new EndingCommand(bar, bar, 0)))
            : Key("Ending", EditorAction.Ending, () => screen.Apply(new EndingCommand(bar, bar, 1)));
    }

    /// <summary>A bar put in or taken out moves the bars after it, so it waits while notes of a song made from audio are still to check (their marks are found by bar).</summary>
    private EditResult ApplyBarChange(IEditCommand command)
    {
        string refusal = screen.Review?.BarChangeRefusal ?? "";
        return refusal.Length > 0 ? EditResult.Refused(refusal) : screen.Apply(command);
    }

    private List<MenuEntry> TrackItems()
    {
        int track = Cursor.Track;
        bool isStringed = screen.Score.Tracks[track].Staves[0].IsStringed;
        var items = new List<MenuEntry> { new("Rename", Opens: PanelField.TrackName) };
        if (isStringed)
        {
            items.Add(new("Tuning", Opens: PanelField.Tuning));
            items.Add(new("Capo", Opens: PanelField.Capo));
        }

        var views = new List<MenuEntry> { new("Staff only", Run: () => SetView(track, true, false)) };
        if (isStringed)
        {
            views.Add(new("Tab only", Run: () => SetView(track, false, true)));
            views.Add(new("Staff and tab", Run: () => SetView(track, true, true)));
        }

        items.Add(new("Show", Children: views));
        items.Add(Key("Previous track", EditorAction.PreviousTrack));
        items.Add(Key("Next track", EditorAction.NextTrack));
        items.Add(new("Move up", Run: () => screen.Apply(new MoveTrackCommand(track, -1))));
        items.Add(new("Move down", Run: () => screen.Apply(new MoveTrackCommand(track, 1))));
        items.Add(new("Delete track", Run: () => screen.Apply(new DeleteTrackCommand(track))));
        return items;
    }

    /// <summary>A line with its key shown at the right. It runs <paramref name="run"/>, or opens a side-panel field, or (neither given) does what the key does.</summary>
    private MenuEntry Key(string label, EditorAction action, Func<EditResult>? run = null, PanelField? opens = null) =>
        new(label, EditorKeys.ShortcutOf(action), opens is null ? run ?? (() => keys.Do(action)) : null, opens, Action: action);

    private EditResult SelectBar(int track, int bar)
    {
        screen.Selection.SelectBars(screen.Score, track, track, bar, bar);
        return EditResult.Done([]);
    }

    /// <summary>Shows the track as the standard staff, the tab or both; typing moves to a staff that is still shown.</summary>
    private EditResult SetView(int track, bool showStandard, bool showTab)
    {
        var result = screen.Apply(new SetStaffViewCommand(track, showStandard, showTab));
        bool isHidden = Cursor.Kind == StaffKind.Tab ? !showTab : !showStandard;
        if (result.Success && isHidden)
        {
            Cursor.SwitchStaff();
        }

        return result;
    }

    /// <summary>Spells the selected notes (else the note under the cursor) as sharp, flat or natural; the sound stays the same.</summary>
    private EditResult Spell(NoteAccidentalMode mode)
    {
        var targets = screen.Selection.Items.Where(item => item.NoteKey is not null).Select(item => (item.Position, String: item.NoteKey!.Value)).ToList();
        var note = Cursor.MatchingNote;
        if (targets.Count == 0 && note is not null)
        {
            targets.Add((BeatPosition.Of(note.Beat), (int)note.String));
        }

        if (targets.Count == 0)
        {
            return EditResult.Refused(NoNote);
        }

        var steps = targets.Select(target => (IEditCommand)new SpellingCommand(target.Position, target.String, mode)).ToList();
        return screen.Apply(new EntryCommand(steps));
    }
}
