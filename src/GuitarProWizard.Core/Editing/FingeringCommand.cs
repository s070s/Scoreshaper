using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// One finger mark of a note: which hand it is for and which finger. The characters of the Fingering dialog stand for them: 1 to 4 (on a piano or organ sound 1 to 5) and
/// T for the left hand, p i m a c for the right hand, and a minus sign for none.
/// </summary>
public readonly record struct FingerMark(bool IsLeftHand, Fingers Finger);

/// <summary>What the characters of the Fingering dialog mean (the same for the dialog's check and for <see cref="FingeringCommand"/>).</summary>
public static class FingerMarks
{
    public const char NoFinger = '-';

    /// <summary>
    /// The mark of a character, or null when the character is none of them. A piano or organ sound counts its fingers 1 (thumb) to 5 (little),
    /// every other sound 1 (index) to 4 (little): the numbers typed are the numbers drawn.
    /// </summary>
    public static FingerMark? Read(char letter, bool countsThumbAsOne) => char.ToLowerInvariant(letter) switch
    {
        '1' => new FingerMark(true, countsThumbAsOne ? Fingers.Thumb : Fingers.IndexFinger),
        '2' => new FingerMark(true, countsThumbAsOne ? Fingers.IndexFinger : Fingers.MiddleFinger),
        '3' => new FingerMark(true, countsThumbAsOne ? Fingers.MiddleFinger : Fingers.AnnularFinger),
        '4' => new FingerMark(true, countsThumbAsOne ? Fingers.AnnularFinger : Fingers.LittleFinger),
        '5' when countsThumbAsOne => new FingerMark(true, Fingers.LittleFinger),
        't' => new FingerMark(true, Fingers.Thumb),
        'p' => new FingerMark(false, Fingers.Thumb),
        'i' => new FingerMark(false, Fingers.IndexFinger),
        'm' => new FingerMark(false, Fingers.MiddleFinger),
        'a' => new FingerMark(false, Fingers.AnnularFinger),
        'c' => new FingerMark(false, Fingers.LittleFinger),
        _ => null,
    };

    /// <summary>The typed characters without the spaces and commas between them.</summary>
    public static string Letters(string text) => new([.. text.Where(letter => letter != ' ' && letter != ',')]);

    /// <summary>The hands a minus sign takes off: the one the other characters are for; both when there is none, or they are for both.</summary>
    public static (bool Left, bool Right) HandsOfMinus(string letters)
    {
        var isLeft = letters.Select(letter => Read(letter, countsThumbAsOne: true)).OfType<FingerMark>().Select(mark => mark.IsLeftHand).Distinct().ToList();
        return isLeft.Count == 1 ? (isLeft[0], !isLeft[0]) : (true, true);
    }

    /// <summary>"" when every typed character is a finger mark (or the minus sign), else one plain sentence.</summary>
    public static string Check(string text)
    {
        string letters = Letters(text);
        if (letters.Length == 0)
        {
            return "Type one character for each selected note, for example 1 2 3.";
        }

        bool isEveryLetterGood = letters.All(letter => letter == NoFinger || Read(letter, countsThumbAsOne: true) is not null);
        return isEveryLetterGood ? "" : "Use 1 to 4 (5 on a piano or organ sound) and T for the left hand, p i m a c for the right hand, and - for none.";
    }
}

/// <summary>
/// Fingering (TXT-026, TXT-027): the selected notes, in time order (a chord low to high), get one typed character each as their left-hand or right-hand
/// finger, kept in the song as Guitar Pro's fingering and drawn by alphaTab. A minus sign takes off the finger of the hand the other characters are for
/// (both when the line has no other character, or characters for both hands); a character for one hand leaves the other hand of the note as it is. A drum track has no fingering. The characters must be as many as the selected notes. One undo step.
/// </summary>
public sealed class FingeringCommand(IReadOnlyList<SelectedItem> items, string typed) : IEditCommand
{
    private readonly List<(Note Note, Fingers Left, Fingers Right)> before = [];

    public string Description => "Set fingering";

    public EditResult Apply(Score score)
    {
        before.Clear();
        string problem = VelocityNotes.Collect(score, items, out var notes);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        if (notes.Any(note => note.IsPercussion))
        {
            return EditResult.Refused("Fingering does not apply to a drum track.");
        }

        string typedProblem = FingerMarks.Check(typed);
        if (typedProblem.Length > 0)
        {
            return EditResult.Refused(typedProblem);
        }

        string letters = FingerMarks.Letters(typed);
        if (letters.Length != notes.Count)
        {
            return EditResult.Refused($"Type {notes.Count} {(notes.Count == 1 ? "character" : "characters")}, one for each selected note; you typed {letters.Length}.");
        }

        var marks = new List<FingerMark?>();
        for (int index = 0; index < notes.Count; index++)
        {
            var track = notes[index].Beat.Voice.Bar.Staff.Track;
            bool countsThumbAsOne = InstrumentFamilies.CountsThumbAsOne((int)track.PlaybackInfo.Program);
            var mark = letters[index] == FingerMarks.NoFinger ? null : FingerMarks.Read(letters[index], countsThumbAsOne);
            if (letters[index] != FingerMarks.NoFinger && mark is null)
            {
                return EditResult.Refused($"The character {letters[index]} is not a finger mark here: use 1 to {(countsThumbAsOne ? 5 : 4)}, T, p, i, m, a, c or -.");
            }

            marks.Add(mark);
        }

        var minusHands = FingerMarks.HandsOfMinus(letters);
        var changed = new List<int>();
        for (int index = 0; index < notes.Count; index++)
        {
            if (Write(notes[index], marks[index], minusHands))
            {
                changed.Add((int)notes[index].Beat.Voice.Bar.Index);
            }
        }

        if (changed.Count == 0)
        {
            return EditResult.Refused("The selected notes have this fingering already.");
        }

        return EditResult.Done([.. changed.Distinct()]);
    }

    public void Undo(Score score)
    {
        foreach (var (note, left, right) in before)
        {
            note.LeftHandFinger = left;
            note.RightHandFinger = right;
        }
    }

    /// <summary>Sets the note's finger (or takes off the hands of a minus sign for none); true when the note changed, with its earlier fingers kept for undo.</summary>
    private bool Write(Note note, FingerMark? mark, (bool Left, bool Right) minusHands)
    {
        var left = note.LeftHandFinger;
        var right = note.RightHandFinger;
        if (mark is null)
        {
            left = minusHands.Left ? Fingers.Unknown : left;
            right = minusHands.Right ? Fingers.Unknown : right;
        }
        else if (mark.Value.IsLeftHand)
        {
            left = mark.Value.Finger;
        }
        else
        {
            right = mark.Value.Finger;
        }

        if (left == note.LeftHandFinger && right == note.RightHandFinger)
        {
            return false;
        }

        before.Add((note, note.LeftHandFinger, note.RightHandFinger));
        note.LeftHandFinger = left;
        note.RightHandFinger = right;
        return true;
    }
}

/// <summary>The settings and the run of the Fingering dialog: one character for each selected note, in order (<see cref="FingeringCommand"/>).</summary>
public static class FingeringTool
{
    private const string FingersKey = "fingers";

    /// <summary>The settings of the Fingering dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Text(FingersKey, "Fingers", "1", FingerMarks.Check)
            .Explained("One character for each selected note, in order (a chord low to high): 1 to 4 and T for the left hand (1 to 5 on a piano or organ sound), p i m a c for the right hand, - for none "
                + "(it takes off only the hand the other characters are for; alone or with both hands, both). "
                + "Finger numbers are drawn on the standard staff only: with Tab only they stay in the file but are not drawn."),
    ];

    /// <summary>Gives the selected notes their fingers with the dialog settings, as one undo step.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) => screen.Apply(new FingeringCommand(screen.Selection.Items, values.Text(FingersKey)));

    /// <summary>The sentence under the settings: how many notes are selected and how many characters are typed.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        string problem = FingerMarks.Check(values.Text(FingersKey));
        if (problem.Length > 0)
        {
            return problem;
        }

        string noteProblem = VelocityNotes.Collect(screen.Score, screen.Selection.Items, out var notes);
        if (noteProblem.Length > 0)
        {
            return noteProblem;
        }

        string letters = FingerMarks.Letters(values.Text(FingersKey));
        int typed = letters.Length;
        if (typed != notes.Count)
        {
            return $"{notes.Count} {(notes.Count == 1 ? "note is" : "notes are")} selected and {typed} {(typed == 1 ? "character is" : "characters are")} typed.";
        }

        return WhatChanges(notes, letters);
    }

    private static string WhatChanges(List<Note> notes, string letters)
    {
        if (!letters.Contains(FingerMarks.NoFinger))
        {
            return $"{notes.Count} {(notes.Count == 1 ? "note gets" : "notes get")} a finger each.";
        }

        var hands = FingerMarks.HandsOfMinus(letters);
        int getting = letters.Count(letter => letter != FingerMarks.NoFinger);
        int losing = notes.Where((note, index) => letters[index] == FingerMarks.NoFinger
            && ((hands.Left && HasAFinger(note.LeftHandFinger)) || (hands.Right && HasAFinger(note.RightHandFinger)))).Count();
        return $"{getting} {(getting == 1 ? "note gets" : "notes get")} a finger and {losing} {(losing == 1 ? "loses" : "lose")} one.";
    }

    private static bool HasAFinger(Fingers finger) => finger is not (Fingers.Unknown or Fingers.NoOrDead);
}
