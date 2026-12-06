using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Several commands that undo as one step: a note entry is the new bar (at the end of the song), the rest of the
/// beat's length and the note. A step that is refused takes back the steps before it and the song stays as it was.
/// </summary>
public sealed class EntryCommand(IReadOnlyList<IEditCommand> steps) : IEditCommand
{
    /// <summary>The last step names the entry ("Set fret 5 on string 6").</summary>
    public string Description => steps[^1].Description;

    public EditResult Apply(Score score)
    {
        var changedBars = new List<int>();
        for (int done = 0; done < steps.Count; done++)
        {
            var result = steps[done].Apply(score);
            if (!result.Success)
            {
                UndoSteps(score, done);
                return result;
            }

            changedBars.AddRange(result.ChangedBars);
        }

        return EditResult.Done(changedBars.Distinct().Order().ToList());
    }

    public void Undo(Score score) => UndoSteps(score, steps.Count);

    private void UndoSteps(Score score, int count)
    {
        for (int index = count - 1; index >= 0; index--)
        {
            steps[index].Undo(score);
        }
    }
}

/// <summary>
/// The typing side of the editor: turns a typed fret, a typed letter, a string number, a length or a rest into commands
/// at the cursor. Tab and staff are equals, so every action works wherever the cursor is. An entry replaces what the beat
/// held (overwrite), takes the current length (the rest of the beat's time becomes rests, so a length longer than the
/// beat needs room after it), and moves the cursor on; at the end of the song the next entry adds a bar in all tracks.
/// Every entry is one step of the history.
/// </summary>
public sealed class NoteEntry(Score score, EditHistory history, EditorCursor cursor, TimeProvider? clock = null)
{
    /// <summary>A second digit this soon after the first makes one two-digit fret.</summary>
    public static readonly TimeSpan TwoDigitWindow = TimeSpan.FromSeconds(1);

    private const int HighestDigit = 9;
    private const int DigitBase = 10;

    private readonly TimeProvider clock = clock ?? TimeProvider.System;
    private PendingFret? pending;
    private int typedString = StaffPitch.ChooseString;

    /// <summary>The length the next entered note gets (length first); starts as a quarter note.</summary>
    public Duration Length { get; private set; } = Duration.Quarter;

    /// <summary>What the last typed fret did, so a quick second digit can make it a two-digit fret.</summary>
    private sealed record PendingFret(int Fret, int StringNumber, int UndoSteps, bool AddedBar, int Bar, int Beat, bool AtEnd, DateTimeOffset At);

    /// <summary>A digit types the fret on the cursor's string; a second digit within the window makes a two-digit fret when the string has it.</summary>
    public EditResult TypeFret(int digit)
    {
        if (digit < 0 || digit > HighestDigit)
        {
            return EditResult.Refused("A fret is typed with the digits 0 to 9.");
        }

        int stringNumber = cursor.StringNumber;
        int fret = digit;
        var earlier = pending;
        bool isTwoDigit = earlier is not null && CanJoin(earlier, digit);
        if (isTwoDigit)
        {
            TakeBack(earlier!);
            fret = earlier!.Fret * DigitBase + digit;
        }

        bool addsBar = cursor.IsAtEnd;
        var result = Enter(position => new SetFretCommand(position, stringNumber, fret));
        pending = result.Success && !isTwoDigit
            ? new PendingFret(fret, stringNumber, history.UndoSteps, addsBar, cursor.Bar, cursor.Beat, cursor.IsAtEnd, clock.GetUtcNow())
            : null;
        return result;
    }

    /// <summary>A letter A-G enters that note nearest to the note before; a typed string chooses its string, otherwise ScoreShaper does.</summary>
    public EditResult TypeLetter(char letter)
    {
        pending = null;
        int? pitch = PitchInput.FromLetter(letter, PreviousPitch());
        if (pitch is null)
        {
            return EditResult.Refused("A note is typed with the letters A to G.");
        }

        int stringNumber = typedString;
        typedString = StaffPitch.ChooseString;
        return Enter(position => new SetPitchCommand(position, pitch.Value, stringNumber));
    }

    /// <summary>The string for the next typed letter, as Guitar Pro numbers it (1 = highest); 0 lets ScoreShaper choose.</summary>
    public EditResult TypeString(int stringLabel)
    {
        int stringCount = score.Tracks[cursor.Track].Staves[0].Tuning.Count;
        if (stringLabel < 0 || stringLabel > stringCount)
        {
            return EditResult.Refused("This track has no such string.");
        }

        typedString = stringLabel == 0 ? StaffPitch.ChooseString : stringCount - stringLabel + 1;
        return EditResult.Done([]);
    }

    /// <summary>Sets the length of the next entry; a note under the cursor gets it too (pitch first).</summary>
    public EditResult SetLength(Duration length)
    {
        pending = null;
        Length = length;
        bool hasNote = cursor.CurrentBeat?.Notes.Count > 0;
        return hasNote ? history.Do(new SetLengthCommand([cursor.Position!], length)) : EditResult.Done([]);
    }

    /// <summary>Enters a rest of the current length at the cursor.</summary>
    public EditResult EnterRest()
    {
        pending = null;
        return Enter(null);
    }

    private bool CanJoin(PendingFret earlier, int digit)
    {
        bool isSameSpot = earlier.UndoSteps == history.UndoSteps && earlier.Bar == cursor.Bar && earlier.Beat == cursor.Beat
            && earlier.AtEnd == cursor.IsAtEnd && earlier.StringNumber == cursor.StringNumber;
        bool isQuick = clock.GetUtcNow() - earlier.At <= TwoDigitWindow;
        int highestFret = BarRules.HighestFret(score.Tracks[cursor.Track].Staves[0]);
        return isSameSpot && isQuick && earlier.Fret > 0 && earlier.Fret * DigitBase + digit <= highestFret;
    }

    /// <summary>Undoes the entry of the first digit and puts the cursor back on its beat.</summary>
    private void TakeBack(PendingFret earlier)
    {
        if (!earlier.AddedBar)
        {
            cursor.PreviousBeat();
        }

        history.Undo();
        cursor.Refresh();
        if (earlier.AddedBar)
        {
            cursor.LastItem();
            cursor.NextBeat();
        }
    }

    /// <summary>One history step: a bar at the end of the song, the rest of the current length (it clears the beat), then the note unless it is a rest.</summary>
    private EditResult Enter(Func<BeatPosition, IEditCommand>? makeNote)
    {
        bool addsBar = cursor.IsAtEnd;
        int bar = addsBar ? score.Tracks[cursor.Track].Staves[0].Bars.Count : cursor.Bar;
        var position = new BeatPosition(cursor.Track, 0, bar, 0, cursor.Beat);
        var steps = new List<IEditCommand>();
        if (addsBar)
        {
            steps.Add(new InsertBarsCommand(bar, 1));
        }

        steps.Add(RestCommand.ToRest([position], Length));
        if (makeNote is not null)
        {
            steps.Add(makeNote(position));
        }

        var result = history.Do(new EntryCommand(steps));
        if (result.Success)
        {
            MoveOn(addsBar);
        }

        return result;
    }

    private void MoveOn(bool addedBar)
    {
        cursor.Refresh();
        if (addedBar)
        {
            cursor.PreviousBar();
        }

        cursor.NextBeat();
    }

    /// <summary>The last note before the cursor (its sounding pitch), or the cursor's own pitch when the track has none yet.</summary>
    private int PreviousPitch()
    {
        var beats = score.Tracks[cursor.Track].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats);
        var current = cursor.CurrentBeat;
        var before = current is null ? beats : beats.TakeWhile(beat => beat != current);
        var previous = before.LastOrDefault(beat => beat.Notes.Count > 0);
        return previous is null ? cursor.Pitch : (int)previous.Notes[^1].RealValue;
    }
}
