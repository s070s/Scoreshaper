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
public sealed record MenuEntry(string Label, string Shortcut = "", Func<EditResult>? Run = null, PanelField? Opens = null, IReadOnlyList<MenuEntry>? Children = null, EditorAction? Action = null, bool IsEnabled = true);

/// <summary>
/// The context menus of the Editor (VIE-018, NOT-023) on one <see cref="EditorScreen"/>: which target a click or the menu
/// key means, and which lines each target's menu has. The lines reuse the toolbar, the key actions and the commands, so
/// a menu line does exactly what its key does. The window only shows the lines.
/// </summary>
/// <param name="confirm">Asks a yes or no question (Delete track); null asks nothing and says yes.</param>
/// <param name="askBarCount">Asks how many bars Insert bar after puts in (the box has 1 filled in); returns null after Esc or Cancel. Null asks nothing and means 1.</param>
/// <param name="askSound">Asks which sound a pitched track gets (the Sound list, for the track given); returns the General MIDI program, or null after Esc or Cancel. Null refuses the Sound line.</param>
/// <param name="askEnding">Shows the Ending window and returns the ticks, or null after Esc or Cancel. Null refuses the Ending line.</param>
/// <param name="tools">Runs the score tools of the Tools submenu; null leaves the submenu out.</param>
/// <param name="registry">The tools to list; the registered ones (<see cref="EditorTools.Registry"/>) when null.</param>
public sealed class EditorMenu(EditorScreen screen, EditorToolbar toolbar, EditorKeyActions keys, Func<string, bool>? confirm = null, ToolRunner? tools = null, ToolRegistry? registry = null, Func<KitMapWindowState, bool>? showKitMap = null, Func<int?>? askBarCount = null, Func<Track, int?>? askSound = null, Func<EndingWindowState, int?>? askEnding = null)
{
    private const string NoNote = "Place the cursor on a note first.";

    /// <summary>The most bars the Insert bar after box takes at once.</summary>
    public const int MostBarsToInsert = 999;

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
            // The strip has a row for a hidden track too.
            screen.ShowCursorTrack();
            return MenuTarget.Track;
        }

        Cursor.MoveToHit(hit);

        if (IsInSelection(hit))
        {
            return MenuTarget.Note;
        }

        if (hit.Note is not null)
        {
            screen.Selection.SelectNote(hit.Note);
        }
        else if (hit.Beat.Notes.Count == 0)
        {
            screen.Selection.SelectBeat(hit.Beat);
        }
        else
        {
            screen.Selection.Clear();
        }

        return MenuTarget.Note;
    }

    /// <summary>Whether the clicked note (or, off a note head, the clicked beat) is part of the selection.</summary>
    private bool IsInSelection(Hit hit) =>
        screen.Selection.Items.Any(item => item.Position == BeatPosition.Of(hit.Beat) && (item.NoteKey is null || hit.Note is null || item.NoteKey == Selection.NoteKey(hit.Note)));

    /// <summary>The menu key or Shift+F10: the same menu as a right-click on the item under the cursor (a note, a rest or an empty spot of a beat); the track menu at the end of the song.</summary>
    public MenuTarget TargetAtCursor() => screen.Selection.IsEmpty && Cursor.CurrentBeat is null ? MenuTarget.Track : MenuTarget.Note;

    public IReadOnlyList<MenuEntry> Items(MenuTarget target) => target switch
    {
        MenuTarget.Note => NoteItems(),
        MenuTarget.Bar => BarItems(),
        _ => TrackItems(),
    };

    /// <summary>The one menu of a note, a rest or a beat: its edits, then the Bar and Track submenus (the lines of the menu bar's Bar and Track menus).</summary>
    private List<MenuEntry> NoteItems() =>
    [
        Key(EditorAction.Cut),
        Key(EditorAction.Copy),
        Key(EditorAction.Paste),
        Key(EditorAction.Delete),
        .. MoveToTrackItem(),
        Key(EditorAction.SelectAll),
        Key(EditorAction.ShorterNote),
        Key(EditorAction.LongerNote),
        Key(EditorAction.Rest, toolbar.Rest),
        Key(EditorAction.Tie, toolbar.Tie, toolbar.IsTied ? "Untie" : null),
        Key(EditorAction.Dot, toolbar.ToggleDot, toolbar.HasDot ? "Remove dot" : null),
        Key(EditorAction.Triplet, toolbar.Triplet, toolbar.IsTupletOf(3) ? "Remove triplet" : null),
        new("Lengths", Children:
        [
            Key(EditorAction.SplitNote),
            Key(EditorAction.JoinNotes),
            Key(EditorAction.HalveLengths),
            Key(EditorAction.DoubleLengths),
            Key(EditorAction.DoubleDot, label: toolbar.HasDoubleDot ? "Remove double dot" : null),
            Key(EditorAction.Quintuplet, label: toolbar.IsTupletOf(5) ? "Remove quintuplet" : null),
            Key(EditorAction.Sextuplet, label: toolbar.IsTupletOf(6) ? "Remove sextuplet" : null),
            Key(EditorAction.Septuplet, label: toolbar.IsTupletOf(7) ? "Remove septuplet" : null),
        ]),
        Key(EditorAction.InsertMode),
        new("Accidental", Children:
        [
            Key(EditorAction.SpellSharp, () => Spell(NoteAccidentalMode.ForceSharp)),
            Key(EditorAction.SpellFlat, () => Spell(NoteAccidentalMode.ForceFlat)),
            Key(EditorAction.SpellNatural, () => Spell(NoteAccidentalMode.ForceNatural)),
            Key(EditorAction.SpellAutomatic, () => Spell(NoteAccidentalMode.Default)),
        ]),
        .. ChordNameItem(),
        .. TechniqueItems(),
        .. ToolItems(),
        Key(EditorAction.LoopBars, screen.LoopTheseBars),
        Key(EditorAction.ClearBarLoop, screen.ClearTheLoop),
        new("Bar", Children: BarItems()),
        new("Track", Children: TrackItems()),
    ];

    /// <summary>The Text, Chord name, Chord box and Lyrics lines of the Note menu, in the right-click menu too; nothing when no tool is registered.</summary>
    private IEnumerable<MenuEntry> ChordNameItem() =>
        tools is null ? [] : new[] { EditorAction.BeatText, EditorAction.ChordName, EditorAction.ChordBox, EditorAction.Lyrics }.Select(action => (registry ?? EditorTools.Registry).ForAction(action)).OfType<EditorTool>().Select(ToolEntry);

    /// <summary>The Move to track… line of the Edit menu, in the right-click menu too (it opens the tool's window, where Copy instead of move is a tick); nothing when no tool is registered.</summary>
    private IEnumerable<MenuEntry> MoveToTrackItem() =>
        tools is null || (registry ?? EditorTools.Registry).ForAction(EditorAction.MoveToTrack) is not { } tool ? [] : [ToolEntry(tool)];

    /// <summary>The Tools submenu: one submenu per tool group (as in the menu bar), a line per tool with its key. Nothing when no tool is registered.</summary>
    private IEnumerable<MenuEntry> ToolItems()
    {
        var known = registry ?? EditorTools.Registry;
        if (tools is null || known.All.Count == 0)
        {
            return [];
        }

        var groups = known.ScoreMenuGroups().Select(GroupEntry).ToList();
        var rollGroups = known.RollMenuGroups().Select(GroupEntry).ToList();
        if (rollGroups.Count > 0)
        {
            groups.Add(new MenuEntry(ToolRegistry.PianoRollMenuTitle, Children: rollGroups));
        }

        return [new MenuEntry(EditorMenuBar.ToolsMenuTitle, Children: groups)];
    }

    /// <summary>The Technique submenu (the same groups as the Note menu of the bar): a line is off when it does not suit the cursor's track (a drum track keeps only the drum lines). Nothing when no tool is registered.</summary>
    private IEnumerable<MenuEntry> TechniqueItems()
    {
        var known = registry ?? EditorTools.Registry;
        if (tools is null)
        {
            return [];
        }

        bool isDrumTrack = screen.Score.Tracks[Cursor.Track].Staves[0].IsPercussion;
        var groups = TechniqueMenu.GroupsIn(known).Select(found =>
        {
            var lines = found.Tools.Select(tool => ToolEntry(tool) with { IsEnabled = TechniqueMenu.IsOnForTrack(tool, isDrumTrack) }).ToList();
            return new MenuEntry(found.Group.Title, Children: lines, IsEnabled: lines.Any(line => line.IsEnabled));
        }).ToList();
        return groups.Count == 0 ? [] : [new MenuEntry(TechniqueMenu.Title, Children: groups, IsEnabled: groups.Any(group => group.IsEnabled))];
    }

    private MenuEntry GroupEntry(IGrouping<string, EditorTool> group) => new(group.Key, Children: group.Select(ToolEntry).ToList());

    private MenuEntry ToolEntry(EditorTool tool) =>
        new(tool.MenuLabelFor(screen), EditorKeys.ShortcutOf(EditorKeys.Live(tool.Key)), () => tools!.Run(tool, screen), Action: tool.Action, IsEnabled: tool.Id != RollLaneTools.PasteId || screen.LaneClipboard.Count > 0);

    /// <summary>The line of the menu that does this action (a key that has a line in a menu), or null. Bar and note actions work on the cursor's bar and note, so the window runs the line whatever menu is open.</summary>
    public MenuEntry? EntryFor(EditorAction action) => Flatten(BarItems().Concat(NoteItems())).FirstOrDefault(entry => entry.Action == action);

    /// <summary>
    /// The piano roll's own lines for the Quantize, Chord to strum and Chord to arpeggio tools (FR-H06, H07, H09, H10, J01), or null for any other action. A line named
    /// "... selected notes" or "Strum a chord" runs the tool at once with its last saved settings; a "settings" line opens the tool's dialog, as does the arpeggio line.
    /// </summary>
    public MenuEntry? RollEntryFor(EditorAction action) => action switch
    {
        EditorAction.RollQuantize => RollToolEntry(EditorAction.Quantize, "Quantize selected notes", EditorKeys.ShortcutOf(EditorAction.RollQuantize), action, runsAtOnce: true),
        EditorAction.RollQuantizeSettings => RollToolEntry(EditorAction.Quantize, "Quantize settings…", EditorKeys.ShortcutOf(EditorAction.RollQuantizeSettings), action, runsAtOnce: false),
        EditorAction.RollStrum => RollToolEntry(EditorAction.Strum, "Strum a chord", EditorKeys.ShortcutOf(EditorAction.RollStrum), action, runsAtOnce: true),
        EditorAction.RollStrumSettings => RollToolEntry(EditorAction.Strum, "Strum settings…", EditorKeys.ShortcutOf(EditorAction.RollStrumSettings), action, runsAtOnce: false),
        EditorAction.Arpeggio => RollToolEntry(EditorAction.Arpeggio, "Arpeggio settings…", EditorKeys.ShortcutOf(EditorAction.Arpeggio), action, runsAtOnce: false),
        _ => null,
    };

    private MenuEntry? RollToolEntry(EditorAction toolAction, string label, string shortcut, EditorAction lineAction, bool runsAtOnce)
    {
        if (tools is null || (registry ?? EditorTools.Registry).ForAction(toolAction) is not { } tool)
        {
            return null;
        }

        return new MenuEntry(label, shortcut, () => runsAtOnce ? tools.RunSaved(tool, screen) : tools.Run(tool, screen), Action: lineAction);
    }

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
            Key(EditorAction.SelectBar, () => SelectBar(track, bar)),
            Key(EditorAction.InsertBar, () => screen.Apply(new InsertBarsCommand(bar, 1, cutsHeldNotes: true, isChosenByUser: true))),
            Key(EditorAction.InsertBarAfter, () => InsertBarsAfter(bar)),
            Key(EditorAction.DeleteBar, () => DeleteBars(bar)),
            Key(EditorAction.ClearBar),
            Key(EditorAction.Ending, () => ChangeEnding(bar)),
            Key(EditorAction.TimeSignature, opens: PanelField.TimeSignature),
            Key(EditorAction.KeySignature, opens: PanelField.Key),
            TempoItem(),
            Key(EditorAction.Repeat, opens: PanelField.Repeat),
        ];
    }

    /// <summary>"Tempo…" opens the Tempo window, the tool of the Tools menu; a menu without a tool runner (no windows) opens the side panel's tempo box instead.</summary>
    private MenuEntry TempoItem() =>
        tools is not null && (registry ?? EditorTools.Registry).ForAction(EditorAction.Tempo) is { } tool ? ToolEntry(tool) : Key(EditorAction.Tempo, opens: PanelField.Tempo);

    /// <summary>The Ending window for the selected bars, or the cursor's bar: OK is one undo step; Esc or Cancel changes nothing.</summary>
    private EditResult ChangeEnding(int bar)
    {
        if (askEnding is null)
        {
            return EditResult.Refused("This window cannot ask for an ending.");
        }

        // The ending goes on every bar in between, so a selection with a gap is refused.
        string problem = BarChoice.GapProblem(screen.Selection.Items);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var (first, last) = ChosenBars(bar);
        var state = new EndingWindowState(screen, first, last);
        return askEnding(state) is { } ticks ? state.Apply(ticks) : EditResult.Done([]);
    }

    /// <summary>The first and the last bar of the selection; the cursor's bar twice when nothing is selected.</summary>
    private (int First, int Last) ChosenBars(int bar)
    {
        var selectedBars = screen.Selection.Items.Select(item => item.Position.Bar).ToList();
        return selectedBars.Count > 0 ? (selectedBars.Min(), selectedBars.Max()) : (bar, bar);
    }

    private List<MenuEntry> TrackItems()
    {
        int track = Cursor.Track;
        bool isStringed = screen.Score.Tracks[track].Staves[0].IsStringed;
        var items = new List<MenuEntry> { new(EditorMenuBar.RenameTrackLine, Opens: PanelField.TrackName) };
        if (!screen.Score.Tracks[track].IsPercussion)
        {
            items.Add(new(EditorMenuBar.SoundLine, Run: () => ChangeSound(track)));
        }

        if (isStringed)
        {
            items.Add(new(EditorMenuBar.TuningLine, Opens: PanelField.Tuning));
            items.Add(new("Capo", Opens: PanelField.Capo));
        }

        if (screen.Score.Tracks[track].Staves[0].IsPercussion)
        {
            items.Add(new(EditorMenuBar.KitMapLine, Run: () => ChangeKitMap(track)));
        }

        var views = new List<MenuEntry> { new("Staff only", Run: () => SetView(track, true, false)) };
        if (isStringed)
        {
            views.Add(new("Tab only", Run: () => SetView(track, false, true)));
            views.Add(new("Staff and tab", Run: () => SetView(track, true, true)));
        }

        items.Add(new("Show", Children: views));
        items.Add(new(EditorMenuBar.ColourLine, Children: ColourItems(track)));
        items.Add(Key(EditorAction.PreviousTrack));
        items.Add(Key(EditorAction.NextTrack));
        items.Add(new("Move up", Run: () => screen.Apply(new MoveTrackCommand(track, -1))));
        items.Add(new("Move down", Run: () => screen.Apply(new MoveTrackCommand(track, 1))));
        items.Add(new(EditorMenuBar.DeleteTrackLine, Run: () => DeleteTrack(track)));
        items.Add(new(EditorMenuBar.DuplicateTrackLine, Run: () => screen.Apply(new DuplicateTrackCommand(track))));
        items.Add(new(EditorMenuBar.ResetMixLine, Run: () => screen.Apply(new ResetTrackMixCommand(screen.Mixer, track))));
        bool isMuted = screen.Mixer.IsMuted(track);
        bool isSoloed = screen.Mixer.IsSoloed(track);
        items.Add(new(isMuted ? "Unmute track" : "Mute track", Run: () => SwitchMixer(() => screen.Mixer.SetMuted(track, !isMuted))));
        items.Add(new(isSoloed ? "Unsolo track" : "Solo track", Run: () => SwitchMixer(() => screen.Mixer.SetSoloed(track, !isSoloed))));
        return items;
    }

    /// <summary>The eight colours of the roll, then "No colour": the choice for the track's strip name, overview row and roll notes (not an undo step, see <see cref="EditorScreen.SetTrackColour"/>).</summary>
    private List<MenuEntry> ColourItems(int track) =>
    [
        .. TrackColours.Names.Select((name, number) => new MenuEntry(name, Run: () => screen.SetTrackColour(track, number))),
        new(EditorMenuBar.NoColourLine, Run: () => screen.SetTrackColour(track, null)),
    ];

    /// <summary>The Sound list of one pitched track: the chosen sound is one undo step; Esc or Cancel changes nothing.</summary>
    private EditResult ChangeSound(int track)
    {
        if (askSound is null)
        {
            return EditResult.Refused("This window cannot ask for a sound.");
        }

        return askSound(screen.Score.Tracks[track]) is { } program ? screen.Apply(new ChangeSoundCommand(track, program)) : EditResult.Done([]);
    }

    /// <summary>The Kit map window of a drum track: OK keeps the kit as one undo step; Cancel leaves the song as it was.</summary>
    private EditResult ChangeKitMap(int track)
    {
        if (showKitMap is null || !screen.Score.Tracks[track].Staves[0].IsPercussion)
        {
            return EditResult.Refused("The kit map belongs to a drum track.");
        }

        // The window shows its change too, and counts the hits of the song when it opens.
        tools?.BeforeTrial?.Invoke();
        var state = new KitMapWindowState(screen, track);
        if (showKitMap(state))
        {
            return state.Commit();
        }

        state.Cancel();
        return EditResult.Done([]);
    }

    /// <summary>Mute and Solo change no music, so they make no undo step.</summary>
    private static EditResult SwitchMixer(Action change)
    {
        change();
        return EditResult.Done([]);
    }

    /// <summary>The question Delete track asks once, by the track's name.</summary>
    public static string DeleteTrackQuestion(string trackName) => $"Delete the track {trackName}? Undo also brings it back.";

    private EditResult DeleteTrack(int track)
    {
        string problem = DeleteTrackCommand.Problem(screen.Score, track);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        string question = DeleteTrackQuestion(screen.Score.Tracks[track].Name);
        return confirm is null || confirm(question) ? screen.Apply(new DeleteTrackCommand(track)) : EditResult.Done([]);
    }

    /// <summary>
    /// A line with its key shown at the right. Its words come from the menu bar (<see cref="EditorMenuBar.LabelOf"/>), unless <paramref name="label"/>
    /// names the other state of a toggle ("Untie"). It runs <paramref name="run"/>, or opens a side-panel field, or (neither given) does what the key does.
    /// </summary>
    private MenuEntry Key(EditorAction action, Func<EditResult>? run = null, string? label = null, PanelField? opens = null) =>
        new(label ?? EditorMenuBar.LabelOf(action), EditorKeys.ShortcutOf(action), opens is null ? run ?? (() => keys.Do(action)) : null, opens, Action: action);

    /// <summary>"" when the text of the Insert bar after box is a whole number of bars from 1 to <see cref="MostBarsToInsert"/>, else the sentence that says what to type.</summary>
    public static string CheckBarCount(string text) =>
        int.TryParse(text.Trim(), out int count) && count >= 1 && count <= MostBarsToInsert ? "" : $"Type a number from 1 to {MostBarsToInsert}.";

    /// <summary>Asks how many bars, then puts them after the bar (every track, the bar's time signature and key) as one undo step; Esc or Cancel in the box changes nothing.</summary>
    private EditResult InsertBarsAfter(int bar)
    {
        int? count = askBarCount is null ? 1 : askBarCount();
        return count is { } howMany ? screen.Apply(new InsertBarsCommand(bar + 1, howMany, cutsHeldNotes: true, isChosenByUser: true)) : EditResult.Done([]);
    }

    /// <summary>With a selection, the bars from its first to its last bar go in one step; with none, the bar the menu was opened for.</summary>
    private EditResult DeleteBars(int bar)
    {
        // The bars go out of every track, so every bar in between counts.
        string problem = BarChoice.GapProblem(screen.Selection.Items);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var (first, last) = ChosenBars(bar);
        return screen.Apply(new DeleteBarsCommand(first, last));
    }

    private EditResult SelectBar(int track, int bar)
    {
        screen.Selection.SelectBarsByMode(screen.Score, track, track, bar, bar);
        return EditResult.Done([]);
    }

    /// <summary>Shows the track as the standard staff, the tab or both; typing moves to a staff that is still shown.</summary>
    private EditResult SetView(int track, bool showStandard, bool showTab)
    {
        bool isShownSo = screen.Score.Tracks[track].Staves.All(staff => staff.ShowStandardNotation == showStandard && staff.ShowTablature == showTab);
        if (isShownSo)
        {
            return EditResult.Refused("The track is shown like that already.");
        }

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
        // A bar, range or song selection holds whole beats: they count by their notes.
        var targets = Selection.Atoms(screen.Score, screen.Selection.Items).Where(item => item.NoteKey is not null).Select(item => (item.Position, Key: item.NoteKey!.Value)).ToList();
        var note = Cursor.MatchingNote;
        if (targets.Count == 0 && note is not null)
        {
            targets.Add((BeatPosition.Of(note.Beat), Selection.NoteKey(note)));
        }

        if (targets.Count == 0)
        {
            return EditResult.Refused(NoNote);
        }

        bool isSign = mode is NoteAccidentalMode.ForceSharp or NoteAccidentalMode.ForceFlat;
        if (isSign && targets.Count == 1 && NoteAt(targets[0].Position, targets[0].Key) is { } single && !AccidentalNames.HasName(single, mode))
        {
            return EditResult.Refused($"This note has no name with a {(mode == NoteAccidentalMode.ForceSharp ? "sharp" : "flat")}.");
        }

        var steps = new List<IEditCommand>();
        bool hasNaturalLeft = false;
        foreach (var (position, key) in targets)
        {
            // A drum hit keeps its step: the command refuses it with its own sentence.
            var target = NoteAt(position, key);
            var wanted = mode;
            if (isSign && targets.Count > 1 && target is { IsPercussion: false } && !AccidentalNames.IsBlackKey(target))
            {
                // In a selection a natural note keeps its name; only a sign of the other kind comes off it.
                var otherSign = mode == NoteAccidentalMode.ForceSharp ? NoteAccidentalMode.ForceFlat : NoteAccidentalMode.ForceSharp;
                wanted = target.AccidentalMode == otherSign ? NoteAccidentalMode.Default : target.AccidentalMode;
                hasNaturalLeft |= wanted == target.AccidentalMode;
            }

            bool isSpelledSo = target is { IsPercussion: false } && target.AccidentalMode == wanted;
            if (!isSpelledSo)
            {
                steps.Add(new SpellingCommand(position, key, wanted));
            }
        }

        if (steps.Count == 0)
        {
            return EditResult.Refused(hasNaturalLeft ? NaturalNotesStay(mode) : "The selected notes are written so already.");
        }

        return screen.Apply(new EntryCommand(steps));
    }

    private Note? NoteAt(BeatPosition position, int key) =>
        Selection.Find(screen.Score, position) is { } beat ? Selection.NoteByKey(beat, key) : null;

    private static string NaturalNotesStay(NoteAccidentalMode mode)
    {
        string names = mode == NoteAccidentalMode.ForceSharp ? "E sharp or B sharp" : "F flat or C flat";
        return $"The selected notes are natural notes and stay as they are. To write {names}, choose one single note.";
    }
}
