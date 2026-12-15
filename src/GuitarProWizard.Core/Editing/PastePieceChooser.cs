namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The small dialog "Piece" of a paste of melodic music into a drum track (E2-0204): the rhythm comes as hits of the piece chosen here. It is an ordinary tool
/// dialog (one drop-down of the kit's pieces), so it keeps the last choice in the tool settings like every dialog. A piece the track's kit lacks is not offered.
/// </summary>
public static class PastePieceChooser
{
    public const string ToolId = "paste-piece";
    public const string PieceKey = "piece";
    private const string FirstChoice = "Snare";

    /// <summary>Asks which piece the rhythm becomes hits of; null when the musician cancels or the kit has no piece.</summary>
    public static DrumPiece? Choose(IReadOnlyList<DrumPiece> pieces, ToolRunner runner, EditorScreen screen)
    {
        if (pieces.Count == 0)
        {
            return null;
        }

        DrumPiece? chosen = null;
        EditorTool? tool = null;
        tool = new EditorTool(ToolId, "Piece", EditorTools.KeyGroup,
            new EditorKey(EditorKeys.NoKey + ToolId, false, false, EditorAction.Paste, EditorTools.KeyGroup, "Choose the drum piece for a pasted rhythm"),
            (_, values) =>
            {
                chosen = pieces.FirstOrDefault(piece => piece.Name == values.Text(PieceKey));
                return chosen is null ? EditResult.Refused("Choose a piece first.") : EditResult.Done([]);
            })
        {
            Needs = ToolNeeds.Nothing,
            NoTrial = true,
            Fields = [ToolField.SongChoice(PieceKey, "Piece")],
            SongChoices = _ => new Dictionary<string, IReadOnlyList<string>> { [PieceKey] = [.. pieces.Select(piece => piece.Name)] },
            StartWith = _ => [(PieceKey, StartPiece(pieces, runner.SavedValues(tool!).Text(PieceKey)).Name)],
        };
        runner.Run(tool, screen);
        return chosen;
    }

    /// <summary>The piece the dialog opens on: the one chosen last time when the kit has it, else the snare, else the first piece.</summary>
    public static DrumPiece StartPiece(IReadOnlyList<DrumPiece> pieces, string lastName) =>
        pieces.FirstOrDefault(piece => piece.Name == lastName) ?? pieces.FirstOrDefault(piece => piece.Name == FirstChoice) ?? pieces[0];
}
