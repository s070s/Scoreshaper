using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// What decides the colour of the notes (FR-K24, FR-Q02), what the lane panel shows (FR-K06) and the faint notes of before a tool's change (FR-L07): view
/// settings kept with the other roll settings, never a song change. The rules are in <see cref="RollNoteColours"/>, <see cref="RollDynamicsLane"/> and
/// <see cref="RollOriginalPainter"/>; this part only connects them to the Editor and the roll's menu.
/// </summary>
public sealed partial class PianoRollViewModel
{
    private const string ColourMenuTitle = "Colour notes by";
    private const string LaneMenuTitle = "Lane shows";
    private const string DynamicsLaneHint = "The written dynamics of every beat (ppp to fff). Change them in the score.";

    private IReadOnlyList<RollDynamicsBeat> dynamicsBeats = [];
    private RollModel? paintedOriginal;

    private RollNoteColourMode NoteColourMode => editorSettings().RollNoteColourMode;

    private RollLaneKind LaneKind => editorSettings().RollLaneKind;

    string IRollViewHost.NoteColourName => RollNoteColours.NameOf(NoteColourMode);

    string IRollViewHost.LaneKindName => RollDynamicsLane.NameOf(LaneKind);

    /// <summary>The written dynamics of every beat when the lane shows them, else none (they are read only then, with the notes).</summary>
    private void ReadDynamicsBeats() =>
        dynamicsBeats = LaneKind == RollLaneKind.Dynamics && Model is not null && screen is not null ? RollDynamicsLane.Beats(screen.Score, Model) : [];

    /// <summary>The View menu's Colour voices changed: the notes are painted again in the new colours.</summary>
    public void ShowColourChange()
    {
        needsPaint = true;
        Update();
    }

    EditResult IRollViewHost.SetNoteColourMode(string name)
    {
        var mode = RollNoteColours.Named(name);
        editorSettings().RollNoteColourMode = mode;
        saveSettings();
        string sentence = $"The notes are coloured by {RollNoteColours.NameOf(mode).ToLowerInvariant()}.";
        if (Model is null || !isShown || screen is null)
        {
            // A saved view setting: it is kept for the roll, not refused.
            return EditResult.Done([]) with { Message = sentence + KeySentences.AppliesInRoll };
        }

        needsPaint = true;
        Update();
        return EditResult.Done([]) with { Message = sentence };
    }

    EditResult IRollViewHost.SetLaneKind(string name)
    {
        var kind = RollDynamicsLane.Named(name);
        editorSettings().RollLaneKind = kind;
        if (!IsLaneShown)
        {
            // Choosing what the lane shows brings the lane back, which saves the settings.
            IsLaneShown = true;
        }

        saveSettings();
        string sentence = $"The lane shows {RollDynamicsLane.NameOf(kind).ToLowerInvariant()}.";
        if (Model is null || !isShown || screen is null)
        {
            // A saved view setting: it is kept for the roll, not refused.
            return EditResult.Done([]) with { Message = sentence + KeySentences.AppliesInRoll };
        }

        ReadDynamicsBeats();
        needsPaint = true;
        Update();
        return EditResult.Done([]) with { Message = sentence };
    }

    /// <summary>The roll's own menu lines for the note colouring and the lane's kind, each a list of choices with a check mark on the one in force.</summary>
    private void AddColourAndLaneLines(List<RollMenuLine> lines)
    {
        var colourChoices = RollNoteColours.Choices
            .Select(choice => new RollMenuLine(choice.Name, IsChecked: choice.Mode == NoteColourMode, Run: () => RunKeyTool(() => ((IRollViewHost)this).SetNoteColourMode(choice.Name))))
            .ToList();
        lines.Add(new RollMenuLine(ColourMenuTitle, Children: colourChoices));
        var laneChoices = RollDynamicsLane.Choices
            .Select(choice => new RollMenuLine(choice.Name, IsChecked: choice.Kind == LaneKind, Run: () => RunKeyTool(() => ((IRollViewHost)this).SetLaneKind(choice.Name))))
            .ToList();
        lines.Add(new RollMenuLine(LaneMenuTitle, Children: laneChoices));
    }

    /// <summary>The faint notes of before a tool's change are part of the picture only while that tool's dialog shows its change.</summary>
    private RollModel? OriginalToShow()
    {
        paintedOriginal = screen?.TrialOriginal;
        return paintedOriginal;
    }

    /// <summary>True when the faint notes of before a change appeared, went or are another set since the last paint.</summary>
    private bool HasOriginalChanged() => !ReferenceEquals(screen?.TrialOriginal, paintedOriginal);

    /// <summary>A press or move in the dynamics lane only tells where the dynamics are written; they are changed in the score.</summary>
    private bool IsDynamicsLaneHover(RollHit hit)
    {
        if (LaneKind != RollLaneKind.Dynamics || hit.Kind != RollHitKind.Lane)
        {
            return false;
        }

        StatusText = DynamicsLaneHint;
        return true;
    }
}
