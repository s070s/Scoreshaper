using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>
/// Asks what a new song starts with: title, the Start from template (its tracks with their sounds and tunings), key, time, pickup and tempo. The list starts on the template used last;
/// a template the person saved can be renamed or deleted from its right-click menu.
/// </summary>
public partial class NewSongWindow : Window
{
    private readonly string defaultTitle;
    private readonly string transcriber;
    private readonly string copyright;
    private readonly TemplateStore templates;

    /// <param name="transcriber">The Transcriber of the New song settings, written into the new song.</param>
    /// <param name="copyright">The Copyright of the New song settings, written into the new song.</param>
    /// <param name="templates">The ready templates and the ones the person saved.</param>
    /// <param name="lastTemplate">The name of the template used last; the list starts on it.</param>
    public NewSongWindow(string defaultTitle, string transcriber, string copyright, TemplateStore templates, string lastTemplate)
    {
        this.defaultTitle = defaultTitle;
        this.transcriber = transcriber;
        this.copyright = copyright;
        this.templates = templates;
        LastTemplate = lastTemplate;
        InitializeComponent();
        TitleBox.Text = defaultTitle;
        ShowTemplates(lastTemplate);
        TimeBox.ItemsSource = NewSongChoices.TimeSignatures.Select(NewSongChoices.TimeSignatureText).ToList();
        TimeBox.SelectedIndex = 0;
        TempoBox.Text = EditorSongs.DefaultTempo.ToString(CultureInfo.InvariantCulture);
        Loaded += (sender, eventArgs) => TitleBox.SelectAll();
        Loaded += (sender, eventArgs) => TitleBox.Focus();
    }

    /// <summary>The new song once the musician pressed Create; null after Cancel.</summary>
    public EditorSongResult? Result { get; private set; }

    /// <summary>The name of the template that was chosen.</summary>
    public string TemplateName => (TemplateBox.SelectedItem as SongTemplate)?.Name ?? "";

    /// <summary>The name of the template used last, under its new name when it was renamed here; it is kept also after Cancel.</summary>
    public string LastTemplate { get; private set; }

    private void ShowTemplates(string select)
    {
        var all = templates.All();
        TemplateBox.ItemsSource = all;
        TemplateBox.SelectedItem = SongTemplates.Choose(all, select);
    }

    private void OnTemplateChanged(object sender, SelectionChangedEventArgs eventArgs) =>
        TemplateText.Text = (TemplateBox.SelectedItem as SongTemplate)?.Description ?? "";

    /// <summary>Gives each line of the list its Rename and Delete menu once. It is made here, not in the XAML style: a Click handler inside a style's
    /// Setter.Value is wired to the wrong element, and the window failed to open.</summary>
    private void OnTemplateLineLoaded(object sender, RoutedEventArgs eventArgs)
    {
        if (sender is not ComboBoxItem { ContextMenu: null } line)
        {
            return;
        }

        var rename = new MenuItem { Header = "Rename" };
        rename.Click += OnRenameTemplateClick;
        var delete = new MenuItem { Header = "Delete" };
        delete.Click += OnDeleteTemplateClick;
        line.ContextMenu = new ContextMenu { Items = { rename, delete } };
    }

    /// <summary>Right-click on a line of the list: only a template the person saved has the menu.</summary>
    private void OnTemplateMenuOpening(object sender, ContextMenuEventArgs eventArgs)
    {
        if (sender is not FrameworkElement { DataContext: SongTemplate { IsOwn: true } })
        {
            eventArgs.Handled = true;
        }
    }

    private void OnRenameTemplateClick(object sender, RoutedEventArgs eventArgs)
    {
        if (TemplateOf(sender) is not { } template)
        {
            return;
        }

        string? newName = Dialogs.AskName($"Rename the template {template.Name}?\n\nType the new name.", template.Name, typed => templates.RenameProblem(template, typed));
        if (newName is null || newName == template.Name)
        {
            return;
        }

        string chosen = TemplateName;
        string problem = templates.Rename(template, newName);
        ProblemText.Text = problem;
        string plainName = TemplateStore.PlainName(newName);
        if (problem.Length == 0)
        {
            LastTemplate = SongTemplates.RememberedName(LastTemplate, template.Name, plainName);
        }

        ShowTemplates(SongTemplates.ChosenAfter(chosen, template.Name, plainName, problem.Length == 0));
    }

    private void OnDeleteTemplateClick(object sender, RoutedEventArgs eventArgs)
    {
        if (TemplateOf(sender) is not { } template
            || !Dialogs.Ask($"Move the template {template.Name} to the Recycle Bin?\n\nYou can get it back from there.", "Move to Recycle Bin", removesFiles: true))
        {
            return;
        }

        string chosen = TemplateName;
        string problem = templates.Delete(template);
        ProblemText.Text = problem;
        ShowTemplates(SongTemplates.ChosenAfter(chosen, template.Name, null, problem.Length == 0));
    }

    private static SongTemplate? TemplateOf(object sender) =>
        ((sender as MenuItem)?.Parent as ContextMenu)?.PlacementTarget is FrameworkElement { DataContext: SongTemplate template } ? template : null;

    private void OnTempoChanged(object sender, TextChangedEventArgs eventArgs) => ProblemText.Text = "";

    private void OnCreateClick(object sender, RoutedEventArgs eventArgs)
    {
        if (!EditorSidePanel.TryReadTempo(TempoBox.Text, out double tempo))
        {
            ProblemText.Text = "Type the tempo as a number, for example 120.";
            return;
        }

        var template = (SongTemplate)TemplateBox.SelectedItem;
        var (beats, unit) = NewSongChoices.TimeSignatures[TimeBox.SelectedIndex];
        string title = string.IsNullOrWhiteSpace(TitleBox.Text) ? defaultTitle : TitleBox.Text.Trim();
        var result = EditorSongs.CreateEmpty(title, key: KeyBox.Pick.Key, isMinor: KeyBox.Pick.IsMinor, beats: beats, unit: unit, tempo: tempo, transcriber: transcriber, copyright: copyright, template: template);
        ProblemText.Text = result.Message;
        if (result.Song is not null)
        {
            Result = result;
            DialogResult = true;
        }
    }
}
