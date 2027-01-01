using System.Collections.ObjectModel;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Editing;

/// <summary>One line of the Kit map window: a piece with the words, number, staff line and head being edited, and how many hits of the song play it.</summary>
public sealed class KitRow(KitPiece piece, int used)
{
    public string Name { get; set; } = piece.Name;

    public int Sound { get; set; } = piece.Sound;

    public int StaffLine { get; set; } = piece.StaffLine;

    public KitHead Head { get; set; } = piece.Head;

    /// <summary>The head in words, for the list's drop-down.</summary>
    public string HeadWords
    {
        get => KitMap.HeadWords[(int)Head];
        set => Head = KitMap.HeadFrom(value);
    }

    /// <summary>The place of the piece in the track's drum list before the window opened, or <see cref="KitMap.NewPiece"/>.</summary>
    public int Source { get; } = piece.Source;

    /// <summary>The drum's own id (see <see cref="KitPiece.Id"/>).</summary>
    public int? Id { get; } = piece.Id;

    public int DrumId => Id ?? Sound;

    /// <summary>The hits of the song that play this piece (0 for a piece that is new).</summary>
    public int Used { get; } = used;

    /// <summary>What a screen reader reads for the row.</summary>
    public override string ToString() => $"{Name}, {Sound}, used {Used} {(Used == 1 ? "time" : "times")}";

    public KitPiece ToPiece() => new(Name, Sound, StaffLine, Head, Source, Id);
}

/// <summary>
/// What the Kit map window holds for one drum track: the rows being edited (in the pane's order; the window's header click only sorts the view), the rules for adding
/// and deleting a piece, the "Standard kit" reset, and the change shown on the staff while the window is open (<see cref="Show"/>, as the tool dialogs show theirs).
/// OK is <see cref="Commit"/> (one undo step); Cancel is <see cref="Cancel"/> (the song and the redo list are as they were).
/// </summary>
public sealed class KitMapWindowState
{
    private const string StaffLineHeading = "Staff line";

    /// <summary>The General MIDI numbers of the cymbals outside the standard kit, for the example in the built-in name sentence.</summary>
    private static readonly int[] CymbalSounds = [52, 59];

    private readonly EditorScreen screen;
    private readonly int trackIndex;
    private readonly IReadOnlyList<KitPiece> openedWith;
    private readonly CursorPlace cursorPlace;
    private IReadOnlyList<IEditCommand>? heldRedo;
    private int shownSteps;
    private IEditCommand? lastBeforeShown;
    private IEditCommand? shownCommand;

    public KitMapWindowState(EditorScreen screen, int trackIndex)
    {
        this.screen = screen;
        this.trackIndex = trackIndex;
        cursorPlace = screen.Cursor.Place;
        openedWith = KitMap.Read(Track);
        Rows = [.. openedWith.Select(piece => new KitRow(piece, KitMap.UsedCount(Track, piece.Source)))];
    }

    public ObservableCollection<KitRow> Rows { get; }

    public string TrackName => Track.Name;

    private Track Track => screen.Score.Tracks[trackIndex];

    /// <summary>The pieces as the rows have them now.</summary>
    public IReadOnlyList<KitPiece> Pieces => [.. Rows.Select(row => row.ToPiece())];

    /// <summary>"" when the rows can be a kit, else the sentence that says why not (two pieces on one number name both).</summary>
    public string Problem => IsUnchanged ? "" : CheckRows();

    private string CheckRows()
    {
        string problem = KitMap.Check(Pieces, openedWith);
        return problem.Length > 0 ? problem : BuiltInNameProblem();
    }

    /// <summary>In the built-in drum list a typed word that alphaTab has for that number cannot be told from the list's own, so the drum would get no button.</summary>
    private string BuiltInNameProblem()
    {
        if (KitMap.IsShortList(Rows.Count))
        {
            return "";
        }

        var row = Rows.FirstOrDefault(candidate => IsTyped(candidate) && !KitMap.IsPanePiece(candidate.Sound) && DrumKitFixer.IsStandardName(candidate.Name, candidate.Sound));
        if (row is null)
        {
            return "";
        }

        string example = CymbalSounds.Contains(row.Sound) ? $"{row.Name} cymbal" : $"My {row.Name}";
        return $"{row.Name} is the built-in name of this drum, so it gets no button. Add a word, such as {example}.";
    }

    /// <summary>True when the name is not the one the row had when the window opened, or, for a new piece, not the offered one.</summary>
    private bool IsTyped(KitRow row) =>
        row.Name != (row.Source == KitMap.NewPiece ? RollDrumRows.NameOf(row.Sound) : openedWith[row.Source].Name);

    /// <summary>The sentence for a number cell that could not take the typed text; <paramref name="column"/> is its heading.</summary>
    public static string NumberNeeded(string column) => column == StaffLineHeading
        ? $"Type the staff line as a whole number from 0 to {KitMap.HighestStaffLine}."
        : $"Type the MIDI number as a whole number from 0 to {KitMap.HighestSound}.";

    /// <summary>Adds a piece for a General MIDI number (or any number 0 to 127) at the end; refused naming the piece that has the number.</summary>
    public EditResult Add(int sound)
    {
        if (Rows.FirstOrDefault(row => row.Sound == sound) is { } same)
        {
            return EditResult.Refused($"{same.Name} uses MIDI number {sound} already.");
        }

        var standard = DrumKitFixer.StandardDrumPlaying(sound);
        string name = RollDrumRows.NameOf(sound);
        Rows.Add(new KitRow(KitMap.NewPieceFor(name, sound, standard), 0));
        return EditResult.Done([]);
    }

    /// <summary>Takes a piece out; refused with the count when the song has hits of it.</summary>
    public EditResult Delete(KitRow row)
    {
        if (row.Used > 0)
        {
            return EditResult.Refused(KitMap.UsedSentence(row.Name, row.Used));
        }

        Rows.Remove(row);
        return EditResult.Done([]);
    }

    /// <summary>Puts the standard kit of 18 in the rows (a piece with hits that is not in it stays).</summary>
    public void UseStandardKit()
    {
        // The rows number the drums of the list from before the window opened, so the standard kit is worked out from that list, not from a shown change.
        TakeBack();
        Rows.Clear();
        foreach (var piece in KitMap.Standard(Track))
        {
            Rows.Add(new KitRow(piece, piece.Source == KitMap.NewPiece ? 0 : KitMap.UsedCount(Track, piece.Source)));
        }
    }

    /// <summary>The names of the saved kits, for the Load kit list.</summary>
    public static IReadOnlyList<string> SavedKits => KitStore.Default.Names;

    /// <summary>True when a saved kit has this name (saving then asks the Replace question first).</summary>
    public static bool IsSaved(string name) => KitStore.Default.Find(name) is not null;

    /// <summary>Why <see cref="SaveAs"/> would refuse the name or the rows, "" when it would not.</summary>
    public string ProblemOfSaveAs(string name) => KitStore.ProblemOfSave(name, Pieces, openedWith);

    /// <summary>Keeps the rows as they are under the name ("Save as my kit"); refused with a sentence when the name or the rows are not usable.</summary>
    public EditResult SaveAs(string name)
    {
        string problem = KitStore.Default.Save(name, Pieces, openedWith);
        return problem.Length > 0 ? EditResult.Refused(problem) : EditResult.Done([]);
    }

    /// <summary>Deletes a saved kit (the window asks first).</summary>
    public static EditResult DeleteSaved(string name)
    {
        string problem = KitStore.Default.Delete(name);
        return problem.Length > 0 ? EditResult.Refused(problem) : EditResult.Done([]);
    }

    /// <summary>
    /// "Load kit": the rows become the saved kit, and the song's hits follow their pieces by name (a loaded piece takes the place of the row with the same
    /// name, letter case ignored, so the hits of that row play it). A piece with hits that the saved kit has no name for stays as it is and the message lists
    /// it with its hit count. Refused when there is no such saved kit.
    /// </summary>
    public EditResult Load(string name)
    {
        if (KitStore.Default.Find(name) is not { } saved)
        {
            return EditResult.Refused($"There is no saved kit called {name.Trim()}.");
        }

        var oldRows = Rows.ToList();
        var taken = new KitRow?[saved.Count];
        // The same drum (id and name) first: the open and the half-open hi-hat have one name.
        TakeRows(saved, oldRows, taken, (row, piece) => row.DrumId == piece.DrumId && HasName(row, piece));
        TakeRows(saved, oldRows, taken, HasName);
        var loaded = saved.Select((piece, index) =>
        {
            var same = taken[index];
            return new KitRow(piece with { Source = same?.Source ?? KitMap.NewPiece, Id = same?.Id ?? piece.Id }, same?.Used ?? 0);
        }).ToList();

        var kept = oldRows.Where(row => row.Used > 0).ToList();
        Rows.Clear();
        loaded.Concat(kept).ToList().ForEach(Rows.Add);
        return kept.Count == 0
            ? EditResult.Done([])
            : EditResult.Done([]) with { Message = $"Not in the saved kit, so they stay as they are: {string.Join(", ", kept.Select(row => $"{row.Name} ({row.Used} {(row.Used == 1 ? "hit" : "hits")})"))}." };
    }

    private static bool HasName(KitRow row, KitPiece piece) => string.Equals(row.Name, piece.Name, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gives every saved piece without a row a free row that fits it, and takes that row out of the free ones. Of several such rows: the plain drum of
    /// its number (the open hi-hat, not the half-open one), then the one with the most hits, then the first.
    /// </summary>
    private static void TakeRows(IReadOnlyList<KitPiece> saved, List<KitRow> free, KitRow?[] taken, Func<KitRow, KitPiece, bool> fits)
    {
        for (int index = 0; index < saved.Count; index++)
        {
            var best = free.Where(row => fits(row, saved[index])).OrderByDescending(row => row.DrumId == row.Sound).ThenByDescending(row => row.Used);
            if (taken[index] is null && best.FirstOrDefault() is { } row)
            {
                free.Remove(row);
                taken[index] = row;
            }
        }
    }

    /// <summary>Shows the rows on the staff instead of what was shown before (nothing is shown while they clash). The sentence to tell the person, or "".</summary>
    public string Show()
    {
        TakeBack();
        string problem = Problem;
        if (problem.Length > 0 || IsUnchanged)
        {
            return problem;
        }

        heldRedo ??= screen.History.HoldRedo();
        lastBeforeShown = screen.History.LastCommand;
        int stepsBefore = screen.History.UndoSteps;
        bool hadUnsavedChanges = screen.History.IsModified;
        var result = screen.Apply(new SetKitMapCommand(trackIndex, Pieces));
        shownSteps = screen.History.UndoSteps - stepsBefore;
        shownCommand = screen.History.LastCommand;
        screen.ShownChange = shownSteps > 0 ? new ShownChange(TakeBack, hadUnsavedChanges) : null;
        return result.Success ? "" : result.Message;
    }

    /// <summary>OK: the rows are the kit, as one undo step. Refused with the sentence (the song as it was) when they cannot be.</summary>
    public EditResult Commit()
    {
        TakeBack();
        if (IsUnchanged)
        {
            Restore();
            return EditResult.Done([]);
        }

        string problem = Problem;
        if (problem.Length > 0)
        {
            Restore();
            return EditResult.Refused(problem);
        }

        heldRedo = null;
        return screen.Apply(new SetKitMapCommand(trackIndex, Pieces));
    }

    /// <summary>Cancel: the song and the redo list are as they were before the window opened.</summary>
    public void Cancel()
    {
        TakeBack();
        Restore();
    }

    private bool IsUnchanged => Pieces.SequenceEqual(openedWith);

    private void TakeBack()
    {
        // Only while the shown kit is still the last step: a step made after it is never taken away.
        if (shownSteps > 0 && ReferenceEquals(screen.History.LastCommand, shownCommand))
        {
            screen.Withdraw(shownSteps);
            // Taking the change back counts as an undo, which would bring the cursor to a bar with drum hits.
            screen.Cursor.Restore(cursorPlace);
        }

        shownSteps = 0;
        screen.ShownChange = null;
    }

    private void Restore()
    {
        // After a step of somebody else the old redo list no longer fits the song.
        if (heldRedo is not null && ReferenceEquals(screen.History.LastCommand, lastBeforeShown))
        {
            screen.History.RestoreRedo(heldRedo);
        }

        heldRedo = null;
    }
}
