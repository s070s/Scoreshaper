using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>The chord stamp (FR-B16, FR-B20, FR-B32) and Scale lock (FR-I03) parts of the mouse state machine.</summary>
public sealed partial class RollGestures
{
    private bool stampCancelled;

    /// <summary>The chord type the stamp places (FR-B16); the first type of the Chord builder's list, Major, at the start.</summary>
    public ChordQuality StampChord { get; set; } = RollChordStamp.DefaultType;

    /// <summary>Which tone is lowest in the stamped chord (FR-I15): 0 = the root.</summary>
    public int StampInversion { get; set; }

    /// <summary>The voicing of the stamped chord (FR-I16): the guitar shape by default, the nearest the strings can play.</summary>
    public ChordVoicing StampVoicing { get; set; } = ChordVoicing.GuitarShape;

    /// <summary>The staff the roll edits: a staff with strings gets playable chords with a string for each note; null or another staff gets plain pitches.</summary>
    public Staff? StampStaff { get; set; }

    /// <summary>What the stamp places of its chord (FR-B18): the whole chord, its bass note only, or the chord with a bass note below.</summary>
    public RollStampBass StampBass { get; set; } = RollStampBass.Chord;

    /// <summary>The chord preview (FR-B33): a placed chord is played once when this is on. The hear key (FR-B21) plays the chord whatever this says.</summary>
    public bool StampPreviews { get; set; } = true;

    /// <summary>The pitches of the chord the stamp would place where the pointer was last on the grid (FR-B21); empty off the grid, on a drum staff, or when the chord cannot be played there.</summary>
    public IReadOnlyList<int> StampPitchesAtPointer()
    {
        var hit = RollHitTest.At(Model, View, lastX, lastY);
        bool isInGrid = hit.Kind is RollHitKind.NoteBody or RollHitKind.NoteStartEdge or RollHitKind.NoteEndEdge or RollHitKind.Empty;
        if (!isInGrid || IsDrumStaff || hit.Pitch < 0)
        {
            return [];
        }

        return [.. StampNotesOn(hit.Pitch).Select(note => note.Pitch)];
    }

    /// <summary>The root of the chord Enter would place at the pointer; null off the grid and on a drum staff.</summary>
    public int? StampPitchAtPointer()
    {
        var hit = RollHitTest.At(Model, View, lastX, lastY);
        bool isInGrid = hit.Kind is RollHitKind.NoteBody or RollHitKind.NoteStartEdge or RollHitKind.NoteEndEdge or RollHitKind.Empty;
        return isInGrid && !IsDrumStaff && hit.Pitch >= 0 ? Locked(hit.Pitch) : null;
    }

    /// <summary>Esc while a chord is being placed (FR-B32): the chord preview goes away until the pointer moves again.</summary>
    public void CancelStamp()
    {
        stampCancelled = true;
        Finished = null;
        Feedback = RollFeedback.Idle(RollPointer.Arrow);
    }

    /// <summary>Enter while a chord is being placed (FR-B32): places the chord where the pointer is. Null when the pointer is outside the grid, on a drum staff or the chord cannot be played.</summary>
    public RollEdit? PlaceStampAtPointer()
    {
        var hit = RollHitTest.At(Model, View, lastX, lastY);
        bool isInGrid = hit.Kind is RollHitKind.NoteBody or RollHitKind.NoteStartEdge or RollHitKind.NoteEndEdge or RollHitKind.Empty;
        return isInGrid ? PlaceStamp(hit.Tick, hit.Pitch) : null;
    }

    /// <summary>Places the chord with its root on the pitch at the tick (snapped down to the grid): one undo step, also set as <see cref="Finished"/>.</summary>
    public RollEdit? PlaceStamp(long tick, int pitch)
    {
        Finished = null;
        if (IsDrumStaff || pitch < 0)
        {
            return null;
        }

        var edit = StampEditAt(SnapTick(tick, roundToNearest: false), pitch);
        Finished = edit;
        stampCancelled = false;
        return edit;
    }

    /// <summary>
    /// The pitch Scale lock gives a pitch: the nearest scale note; the pitch itself when the lock is off, the staff is a drum staff (GL39) or Ctrl is held
    /// now (the current keys, not the ones at the press: Ctrl at the press starts a box selection).
    /// </summary>
    private int Locked(int pitch)
    {
        bool onDrums = isPressed ? pressedOnDrums : IsDrumStaff;
        bool isFreed = modifiers.HasFlag(RollModifiers.Ctrl);
        return ScaleLock is { } scale && !onDrums && !isFreed ? scale.Nearest(pitch) : pitch;
    }

    /// <summary>The pitch of a moved note: a note that moves up or down goes to the nearest scale note when Scale lock is on; a move in time keeps the pitch.</summary>
    private int MovedPitch(RollNote note, int pitchMove)
    {
        if (pitchMove == 0 || note.IsMuted)
        {
            return note.Pitch;
        }

        // On a drum staff a move counts rows: the drum of the row the hit lands on.
        return pressedRows is { } rows ? rows.SoundAtSlot((rows.SlotOf(note.Pitch) ?? 0) + pitchMove) ?? note.Pitch : Locked(note.Pitch + pitchMove);
    }

    private RollAction? StampResult()
    {
        if (pressedOnDrums)
        {
            return null;
        }

        var edit = StampEditAt(SnapTick(anchorTick, roundToNearest: false), anchorPitch);
        if (edit is not null && StampPreviews)
        {
            pitchesToHear = [.. StampNotesOn(anchorPitch).Select(note => note.Pitch)];
        }

        bool isThere = edit is null && RollChordStamp.IsThere(Model, SnapTick(anchorTick, roundToNearest: false), StampNotesOn(anchorPitch));
        return isThere ? new RollMessage(RollChordStamp.AlreadyThere) : edit;
    }

    private RollEdit? StampEditAt(long start, int pitch) =>
        RollChordStamp.StampEdit(
            StampStaff, Model, start, NewNoteTicks, Locked(pitch), StampChord, StampInversion, StampVoicing, SnapsNow ? GridStepTicks : 0, TripletGrid, StampBass);

    private IReadOnlyList<RollStampNote> StampNotesOn(int pitch) =>
        RollChordStamp.Notes(StampStaff, Locked(pitch), StampChord, StampInversion, StampVoicing, StampBass) ?? [];

    /// <summary>Hovering with the stamp shows a faint outline of the chord a click would place, and its name (FR-B20, FR-B32).</summary>
    private RollFeedback StampHover(RollHit hit)
    {
        var idle = RollFeedback.Idle(HoverPointer(hit));
        bool isInGrid = hit.Kind is RollHitKind.NoteBody or RollHitKind.NoteStartEdge or RollHitKind.NoteEndEdge or RollHitKind.Empty;
        if (!isInGrid || stampCancelled || IsDrumStaff || hit.Pitch < 0 || modifiers.HasFlag(RollModifiers.Ctrl))
        {
            return idle;
        }

        var notes = StampNotesOn(hit.Pitch);
        if (notes.Count == 0)
        {
            return idle with { Status = "This chord cannot be played here" };
        }

        long start = SnapTick(hit.Tick, roundToNearest: false);
        int ticks = NewNoteTicks;
        var ghosts = notes.Select(note => new RollGhost(start, ticks, note.Pitch, false)).ToList();
        string name = RollChordNames.NameOf(notes.Select(note => note.Pitch), KeySignatureAt(start));
        return idle with { Ghosts = ghosts, Status = $"{name} {Model.Time.BarBeatText(start)}".Trim() };
    }

    /// <summary>The key signature of the bar at the tick, which spells the chord names with sharps or flats; none without the song of the stamp.</summary>
    private int KeySignatureAt(long tick)
    {
        var bars = StampStaff?.Track.Score.MasterBars;
        int bar = Model.Time.BarAt(tick);
        return bars is not null && bar >= 0 && bar < bars.Count ? (int)bars[bar].KeySignature : 0;
    }
}
