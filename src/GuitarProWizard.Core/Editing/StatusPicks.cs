namespace GuitarProWizard.Core.Editing;

/// <summary>The status line items that open a short list to pick from (Bar opens the Go to box instead, so it has no list).</summary>
public enum StatusPickKind
{
    Bar,
    Typing,
    Mode,
    Voice,
    Track,
}

/// <summary>One line of a status line list: its words, and whether it is the value now.</summary>
public sealed record StatusPickChoice(string Label, bool IsCurrent);

/// <summary>
/// The lists behind the clickable status line items (Typing, Mode, Voice, Track): the lines to show, and what choosing one does. Choosing runs the
/// same switch as the key (Tab, Insert, Ctrl+Alt+1 to 4) or the track list, so a click and a key cannot differ.
/// </summary>
public static class StatusPicks
{
    private const int StaffIndex = 1;
    private const int InsertIndex = 1;
    private const string NotInTheList = "Choose a line of the list.";

    /// <summary>The lines of the item's list, in order; none for Bar (its click opens the Go to box).</summary>
    public static IReadOnlyList<StatusPickChoice> Choices(EditorScreen screen, StatusPickKind kind)
    {
        var cursor = screen.Cursor;
        return kind switch
        {
            StatusPickKind.Typing =>
            [
                new("Typing goes to the tab", cursor.Kind == StaffKind.Tab),
                new("Typing goes to the staff", cursor.Kind == StaffKind.Standard),
            ],
            StatusPickKind.Mode =>
            [
                new("Overwrite mode", !screen.Entry.IsInsertMode),
                new("Insert mode", screen.Entry.IsInsertMode),
            ],
            StatusPickKind.Voice => Enumerable.Range(0, AddVoiceCommand.MostVoices).Select(voice => new StatusPickChoice($"Voice {voice + 1}", voice == cursor.ActiveVoice)).ToList(),
            StatusPickKind.Track => screen.Score.Tracks.Select((track, index) => new StatusPickChoice(track.Name, index == cursor.Track)).ToList(),
            _ => [],
        };
    }

    /// <summary>Makes the line at <paramref name="index"/> of the item's list the value. Choosing the value that is on changes nothing; a line outside the list is refused.</summary>
    public static EditResult Pick(EditorScreen screen, StatusPickKind kind, int index)
    {
        if (index < 0 || index >= Choices(screen, kind).Count)
        {
            return EditResult.Refused(NotInTheList);
        }

        switch (kind)
        {
            case StatusPickKind.Typing:
                bool isOnStaff = screen.Cursor.Kind == StaffKind.Standard;
                if (isOnStaff != (index == StaffIndex))
                {
                    screen.Cursor.SwitchStaff();
                }

                return EditResult.Done([]);
            case StatusPickKind.Mode:
                screen.Entry.IsInsertMode = index == InsertIndex;
                return EditResult.Done([]);
            case StatusPickKind.Voice:
                return screen.Cursor.SetVoice(index + 1);
            default:
                screen.ActiveTrack = index;
                return EditResult.Done([]);
        }
    }
}
