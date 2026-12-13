namespace GuitarProWizard.Core.Editing;

/// <summary>What a tool needs before it can run.</summary>
public enum ToolNeeds
{
    /// <summary>Some notes, beats or bars selected (the usual case).</summary>
    Selection,

    /// <summary>Only an open song.</summary>
    Song,
}

/// <summary>
/// One score tool: its words, its key, what it needs, its settings (the tool dialog) and what it does. A tool is one entry here; it never
/// opens a window itself. <paramref name="Run"/> turns the selection and the settings into one command and applies it with
/// <see cref="EditorScreen.Apply"/>, so the whole tool is one undo step. <paramref name="Key"/> carries the tool's action (an
/// <see cref="EditorAction"/> value of its own), its key and its words for the Shortcuts window.
/// </summary>
public sealed record EditorTool(string Id, string Label, string Group, EditorKey Key, Func<EditorScreen, ToolValues, EditResult> Run)
{
    /// <summary>Selected music (the default) or only an open song.</summary>
    public ToolNeeds Needs { get; init; } = ToolNeeds.Selection;

    /// <summary>The settings of the dialog; none means the tool runs at once, with no dialog.</summary>
    public IReadOnlyList<ToolField> Fields { get; init; } = [];

    /// <summary>One plain sentence that tells what OK would do with these settings ("12 notes, 2 semitones up"); shown under the settings and updated as they change. Null shows none.</summary>
    public Func<EditorScreen, ToolValues, string>? Preview { get; init; }

    /// <summary>The tool's saved items, for the dialog's Load, Save, Rename and Delete buttons (null: none).</summary>
    public ISavedToolItems? SavedItems { get; init; }

    /// <summary>The pitches the dialog lists as rows of a pair list (the pitches of the selected notes); null: the pair list is typed.</summary>
    public Func<EditorScreen, IReadOnlyList<int>>? Found { get; init; }

    /// <summary>The drum sounds the dialog lists as rows of a pair list, by drum name (the drums of the selected notes).</summary>
    public Func<EditorScreen, IReadOnlyList<int>>? FoundDrums { get; init; }

    /// <summary>The id of another tool whose saved settings this tool runs with, at once and with no dialog (the roll's quick keys, such as the vibrato quick key); null: its own.</summary>
    public string? SettingsFromTool { get; init; }

    /// <summary>True for a tool whose run has an effect outside the undo history (a file dialog or file, playback, a view or setting): its dialog never shows the change before OK, because Cancel could not take it back.</summary>
    public bool NoTrial { get; init; }

    public EditorAction Action => Key.Action;

    /// <summary>The words of its menu lines: a tool with a dialog ends in "..." like the other lines that open a window.</summary>
    public string MenuLabel => Fields.Count > 0 ? Label + "..." : Label;
}
