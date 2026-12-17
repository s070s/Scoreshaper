using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// One change of the song made in the editor. Apply keeps what Undo needs (a BeatSnapshot), so a command is undone
/// and applied again as often as needed. Every command ends Apply with BarRules.FinishAndCheck.
/// </summary>
public interface IEditCommand
{
    /// <summary>What the command does in plain words, for the undo list ("Set fret 5 on string 3").</summary>
    string Description { get; }

    /// <summary>Makes the change; a refused change leaves the song exactly as it was.</summary>
    EditResult Apply(Score score);

    /// <summary>Puts the song back as it was before Apply.</summary>
    void Undo(Score score);
}

/// <summary>
/// A command that changes only how the song sounds (a track's volume or pan), which playing follows at once: the sound goes on
/// when it is done, undone or redone, instead of stopping as it does for a change of the music.
/// </summary>
public interface IKeepsPlaying
{
}
