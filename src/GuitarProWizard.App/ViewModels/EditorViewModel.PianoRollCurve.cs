using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App.ViewModels;

/// <summary>The roll's Point tool edits the pitch curve of a note: the Editor applies each edit like any other (undo, redraw, saved mark, backups).</summary>
public sealed partial class EditorViewModel
{
    /// <summary>One edit of a pitch curve (a curve point, or a vibrato pulled up) runs like any other edit of the Editor; the selection is not changed, and a refusal is shown in the message line.</summary>
    public void ApplyRollCurve(IEditCommand command)
    {
        if (screen is null)
        {
            return;
        }

        bool wasPlaying = transport?.IsPlaying == true;
        var result = screen.Apply(command);
        Message = result.Success ? "" : result.Message;
        if (result.Success)
        {
            Finished(result);
            PlayAgainIfWasPlaying(wasPlaying);
        }
    }
}
