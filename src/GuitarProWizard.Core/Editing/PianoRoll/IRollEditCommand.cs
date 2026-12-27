namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>An edit the piano roll hands to the Editor: it says which notes it placed and what it has to tell about them.</summary>
public interface IRollEditCommand : IEditCommand
{
    /// <summary>Valid after Apply: the selection items of the notes the command made or moved.</summary>
    IReadOnlyList<SelectedItem> Placed { get; }

    /// <summary>Valid after Apply: "" or a one-line note about what the edit dropped.</summary>
    string Notice { get; }
}
