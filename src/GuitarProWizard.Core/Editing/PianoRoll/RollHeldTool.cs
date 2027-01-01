namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>The roll tool that works while its key is down (FR-B14), and the name of that key: it ends when that key goes up, whatever Shift says then.</summary>
public sealed class RollHeldTool
{
    private string heldKey = "";

    /// <summary>The held tool; null when none is held.</summary>
    public RollTool? Tool { get; private set; }

    /// <summary>The key of the tool went down; false when the tool is held already.</summary>
    public bool Hold(RollTool tool, string keyName)
    {
        heldKey = keyName;
        if (Tool == tool)
        {
            return false;
        }

        Tool = tool;
        return true;
    }

    /// <summary>A key went up; true when it ended the held tool.</summary>
    public bool KeyUp(string keyName) => keyName == heldKey && Release();

    /// <summary>Ends the held tool; false when none was held.</summary>
    public bool Release()
    {
        if (Tool is null)
        {
            return false;
        }

        Tool = null;
        return true;
    }
}
