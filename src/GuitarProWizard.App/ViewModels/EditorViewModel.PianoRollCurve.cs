using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.App.ViewModels;

/// <summary>The roll's Point tool edits the pitch curve of a note: the Editor applies each edit like any other (undo, redraw, saved mark, backups).</summary>
public sealed partial class EditorViewModel
{
    /// <summary>The vibrato settings the quick key uses: those the Vibrato settings tool last kept.</summary>
    public RollVibratoSettings VibratoSettings =>
        RollCurveTools.VibratoOf(toolRunner.SavedValues(EditorTools.Registry.ForId(RollCurveTools.VibratoSettingsId)!));

    /// <summary>The loudness of the computer keyboard's notes: the one the Computer keyboard velocity tool last kept.</summary>
    public int KeyboardVelocity =>
        toolRunner.SavedValues(EditorTools.Registry.ForId(RollViewTools.KeyboardVelocityToolId)!).Int(RollViewTools.KeyboardVelocityKey);

    /// <summary>One edit of a pitch curve (a curve point, or a vibrato pulled up) runs like any other edit of the Editor; the selection is not changed, and a refusal is shown in the message line.</summary>
    public void ApplyRollCurve(IEditCommand command)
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
            if (command is RollCurvePointCommand pointEdit)
            {
                HearBend(pointEdit.Item.Position);
            }
        }
    }
}
