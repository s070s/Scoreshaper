using System.Collections.Concurrent;
using System.ComponentModel;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A tooltip or menu text that ends with the key of an action, and follows the person's own keys: a page binds to <see cref="Value"/>.
/// One object per text and action, kept for as long as the app runs, so the pages made again and again add nothing.
/// </summary>
public sealed class LiveKeyText : INotifyPropertyChanged
{
    private static readonly ConcurrentDictionary<(string Words, EditorAction Action), LiveKeyText> Made = new();

    private readonly string words;
    private readonly EditorAction action;

    private LiveKeyText(string words, EditorAction action)
    {
        this.words = words;
        this.action = action;
        EditorKeys.KeysChanged += (_, _) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The words with the key in brackets; with no words, the key alone.</summary>
    public string Value => words.Length == 0 ? EditorKeys.ShortcutOf(action) : EditorKeys.WithKey(words, action);

    public static LiveKeyText For(string words, EditorAction action) => Made.GetOrAdd((words, action), key => new LiveKeyText(key.Words, key.Action));
}
