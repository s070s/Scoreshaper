using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The Editor keys page of All settings: every score action with its key, a search box, Change (the next key pressed becomes the key),
/// Reset per row and Reset all. The rules are in <see cref="EditorKeyBindings"/>; this class only shows them. It is not part of SettingsViewModel,
/// so a changed key never marks the preset as changed; it saves the settings itself and makes the new keys live at once.
/// </summary>
public sealed partial class EditorKeysViewModel(Func<Dictionary<string, string>> overridesOf, Action saveSettings, Func<bool> confirmResetAll) : ObservableObject
{
    private EditorKeyBindings? bindings;
    private Dictionary<string, string>? bindingsOf;

    /// <summary>The rows the search lets through.</summary>
    public ObservableCollection<KeyListRow> Rows { get; } = [];

    [ObservableProperty]
    private string search = "";

    /// <summary>What happened last (the key taken, or why it was refused); read out by a screen reader.</summary>
    [ObservableProperty]
    private string message = "";

    /// <summary>True while a Change waits for the new key: the page then reads every key press.</summary>
    public bool IsChanging => Bindings.Changing is not null;

    /// <summary>The bindings of the settings now. The settings object is replaced when a preset is chosen, so the bindings follow its dictionary.</summary>
    private EditorKeyBindings Bindings
    {
        get
        {
            var overrides = overridesOf();
            if (bindings is null || !ReferenceEquals(bindingsOf, overrides))
            {
                bindingsOf = overrides;
                bindings = new EditorKeyBindings(overrides, OnKeysChanged);
            }

            return bindings;
        }
    }

    partial void OnSearchChanged(string value) => ShowRows();

    /// <summary>Lists the rows again (the page came on screen, or the search changed).</summary>
    public void ShowRows()
    {
        var rows = Bindings.Rows(Search);
        Rows.Clear();
        rows.ToList().ForEach(row => Rows.Add(new KeyListRow(row, row.Action == Bindings.Changing)));
        Message = Bindings.MessageFor(rows);
    }

    [RelayCommand]
    private void Change(KeyListRow? row)
    {
        if (row is null)
        {
            return;
        }

        Bindings.BeginChange(row.Action);
        Refresh();
    }

    [RelayCommand]
    private void Reset(KeyListRow? row)
    {
        if (row is null)
        {
            return;
        }

        Bindings.Reset(row.Action);
        Refresh();
    }

    [RelayCommand]
    private void ResetAll()
    {
        if (!confirmResetAll())
        {
            return;
        }

        Bindings.ResetAll();
        Refresh();
    }

    /// <summary>A key was pressed while changing (see <see cref="EditorKeyBindings.Press"/>).</summary>
    public void Press(string keyName, bool ctrl, bool shift, bool alt)
    {
        Bindings.Press(keyName, ctrl, shift, alt);
        Refresh();
    }

    /// <summary>The page lost the keyboard or was left while a Change waited: it stops waiting.</summary>
    public void CancelChange()
    {
        if (!IsChanging)
        {
            return;
        }

        Bindings.CancelChange();
        Refresh();
    }

    private void OnKeysChanged()
    {
        EditorKeys.UseOverrides(overridesOf());
        saveSettings();
    }

    /// <summary>Shows what changed without rebuilding the list (the page keeps its place); a search that now lets other rows through rebuilds it.</summary>
    private void Refresh()
    {
        var rows = Bindings.Rows(Search);
        bool isSameList = rows.Select(row => row.Action).SequenceEqual(Rows.Select(row => row.Action));
        if (!isSameList)
        {
            ShowRows();
            return;
        }

        for (int index = 0; index < rows.Count; index++)
        {
            Rows[index].Update(rows[index], rows[index].Action == Bindings.Changing);
        }

        Message = Bindings.Message;
        OnPropertyChanged(nameof(IsChanging));
    }
}

/// <summary>One line of the Editor keys page: the action, its words and its key now ("Press the new key..." while it is being changed).</summary>
public sealed class KeyListRow : ObservableObject
{
    private KeyBindingRow row;

    private bool isChanging;

    public KeyListRow(KeyBindingRow row, bool isChanging)
    {
        this.row = row;
        this.isChanging = isChanging;
    }

    public EditorAction Action => row.Action;

    public string Name => row.Name;

    /// <summary>The group and what the key does ("Notes: Rest").</summary>
    public string Description => $"{row.Group}: {row.Words}";

    public string KeyText => isChanging ? "Press the new key" : row.Key;

    /// <summary>The key was changed from the default, so Reset has something to do.</summary>
    public bool CanReset => row.IsChanged;

    /// <summary>A range of keys (the digits) cannot be changed.</summary>
    public bool CanChange => row.CanChange;

    /// <summary>What a screen reader says for the Change button: the action and the key it has now.</summary>
    public string ChangeName => row.ChangeName;

    /// <summary>A screen reader reads a list entry by this text, not by the class name.</summary>
    public override string ToString() => $"{Name}, {row.Key}";

    public void Update(KeyBindingRow newRow, bool newIsChanging)
    {
        row = newRow;
        isChanging = newIsChanging;
        OnPropertyChanged(string.Empty);
    }
}
