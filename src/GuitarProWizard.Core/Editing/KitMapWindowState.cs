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

    /// <summary>The hits of the song that play this piece (0 for a piece that is new).</summary>
    public int Used { get; } = used;

    public KitPiece ToPiece() => new(Name, Sound, StaffLine, Head, Source);
}

/// <summary>
/// What the Kit map window holds for one drum track: the rows being edited (in the pane's order; the window's header click only sorts the view), the rules for adding
/// and deleting a piece, the "Standard kit" reset, and the change shown on the staff while the window is open (<see cref="Show"/>, as the tool dialogs show theirs).
/// OK is <see cref="Commit"/> (one undo step); Cancel is <see cref="Cancel"/> (the song and the redo list are as they were).
/// </summary>
public sealed class KitMapWindowState
{
    private readonly EditorScreen screen;
    private readonly int trackIndex;
    private IReadOnlyList<IEditCommand>? heldRedo;
    private int shownSteps;

    public KitMapWindowState(EditorScreen screen, int trackIndex)
    {
        this.screen = screen;
        this.trackIndex = trackIndex;
        Rows = [.. KitMap.Read(Track).Select(piece => new KitRow(piece, KitMap.UsedCount(Track, piece.Source)))];
    }

    public ObservableCollection<KitRow> Rows { get; }

    public string TrackName => Track.Name;

    private Track Track => screen.Score.Tracks[trackIndex];

    /// <summary>The pieces as the rows have them now.</summary>
    public IReadOnlyList<KitPiece> Pieces => [.. Rows.Select(row => row.ToPiece())];

    /// <summary>"" when the rows can be a kit, else the sentence that says why not (two pieces on one number name both).</summary>
    public string Problem => KitMap.Check(Pieces);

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

    /// <summary>Keeps the rows as they are under the name ("Save as my kit"); refused with a sentence when the name or the rows are not usable.</summary>
    public EditResult SaveAs(string name)
    {
        string problem = KitStore.Default.Save(name, Pieces);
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
        var loaded = new List<KitRow>();
        foreach (var piece in saved)
        {
            var same = oldRows.Find(row => string.Equals(row.Name, piece.Name, StringComparison.OrdinalIgnoreCase));
            if (same is not null)
            {
                oldRows.Remove(same);
            }

            loaded.Add(new KitRow(piece with { Source = same?.Source ?? KitMap.NewPiece }, same?.Used ?? 0));
        }

        var kept = oldRows.Where(row => row.Used > 0).ToList();
        Rows.Clear();
        loaded.Concat(kept).ToList().ForEach(Rows.Add);
        return kept.Count == 0
            ? EditResult.Done([])
            : EditResult.Done([]) with { Message = $"Not in the saved kit, so they stay as they are: {string.Join(", ", kept.Select(row => $"{row.Name} ({row.Used} {(row.Used == 1 ? "hit" : "hits")})"))}." };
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
        int stepsBefore = screen.History.UndoSteps;
        var result = screen.Apply(new SetKitMapCommand(trackIndex, Pieces));
        shownSteps = screen.History.UndoSteps - stepsBefore;
        return result.Success ? "" : result.Message;
    }

    /// <summary>OK: the rows are the kit, as one undo step. Refused with the sentence (the song as it was) when they cannot be.</summary>
    public EditResult Commit()
    {
        TakeBack();
        string problem = Problem;
        if (problem.Length > 0)
        {
            Restore();
            return EditResult.Refused(problem);
        }

        if (IsUnchanged)
        {
            Restore();
            return EditResult.Done([]);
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

    private bool IsUnchanged => Pieces.SequenceEqual(KitMap.Read(Track));

    private void TakeBack()
    {
        if (shownSteps > 0)
        {
            screen.Withdraw(shownSteps);
            shownSteps = 0;
        }
    }

    private void Restore()
    {
        if (heldRedo is not null)
        {
            screen.History.RestoreRedo(heldRedo);
            heldRedo = null;
        }
    }
}
