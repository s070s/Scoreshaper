using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>Which tracks a line of the Technique list suits.</summary>
internal enum TechniqueTracks
{
    All,
    Pitched,
    Stringed,
}

/// <summary>
/// One line of the Technique list of the Details panel. A plain switch (no <paramref name="ToolId"/>) is turned on and off by
/// <paramref name="Command"/>; a mark with a choice is turned on by the Technique menu's tool <paramref name="ToolId"/> and off by
/// <paramref name="Command"/>. The mark is on the note when <see cref="NoteFilter.AllTechniquesOf"/> has <paramref name="Technique"/>.
/// </summary>
/// <param name="Command">Makes the command that sets (true) or takes off (false) the mark of the note.</param>
/// <param name="IsOnlyTakenOff">True for a mark the program cannot set: its line shows only on a note that has it.</param>
internal sealed record TechniqueLine(
    string Name, NoteTechnique Technique, TechniqueTracks Tracks, Func<Note, bool, IEditCommand> Command, string ToolId = "", bool IsOnlyTakenOff = false)
{
    public bool IsOn(Note? note) => note is not null && (NoteFilter.AllTechniquesOf(note) & Technique) != NoteTechnique.None;

    /// <summary>The line's words; a note with a harmonic says which kind.</summary>
    public string NameFor(Note? note)
    {
        bool isHarmonicOfTheNote = Technique == NoteTechnique.Harmonic && IsOn(note);
        return isHarmonicOfTheNote ? TechniqueList.HarmonicName(note!.HarmonicType) : Name;
    }

    public bool Suits(Staff staff, Note? note)
    {
        if (IsOn(note))
        {
            return true;
        }

        if (IsOnlyTakenOff)
        {
            return false;
        }

        if (staff.IsPercussion)
        {
            return Tracks == TechniqueTracks.All;
        }

        return staff.IsStringed || Tracks != TechniqueTracks.Stringed;
    }
}

/// <summary>Every mark the Technique list of the Details panel has; accents, staccato and the circled string number are in the Technique menu only.</summary>
internal static class TechniqueList
{
    public static readonly IReadOnlyList<TechniqueLine> Lines =
    [
        Switch(NoteFlag.PalmMute, NoteTechnique.PalmMute, TechniqueTracks.Pitched),
        Switch(NoteFlag.LetRing, NoteTechnique.LetRing, TechniqueTracks.Pitched),
        Switch(NoteFlag.DeadNote, NoteTechnique.Dead, TechniqueTracks.Pitched),
        Switch(NoteFlag.GhostNote, NoteTechnique.Ghost, TechniqueTracks.All),
        new("Hammer-on or pull-off", NoteTechnique.HammerOnOrPullOff, TechniqueTracks.Stringed,
            (note, isOn) => new RollTechniqueCommand(ItemsOf(note.HammerPullOrigin ?? note), RollTechnique.HammerOnPullOff, isOn), "hammer-pull-off"),
        new("Slide", NoteTechnique.Slide, TechniqueTracks.Stringed, (note, _) => new SlideCommand(ItemsOf(note), SlideKind.None), "roll-slide"),
        new("Bend", NoteTechnique.Bend, TechniqueTracks.Stringed, (note, _) => new NoBendCommand(ItemsOf(note)), "guitar-bend"),
        new("Vibrato", NoteTechnique.Vibrato, TechniqueTracks.Pitched, (note, _) => new VibratoMarkCommand(ItemsOf(note), VibratoType.None), "vibrato-mark"),
        new("Whammy bar", NoteTechnique.WhammyBar, TechniqueTracks.Stringed,
            (note, _) => new WhammyCommand(ItemsOf(note), new WhammySettings(null, 0)), "whammy-bar"),
        new("Harmonic", NoteTechnique.Harmonic, TechniqueTracks.Stringed, (note, _) => new HarmonicCommand(ItemsOf(note), HarmonicType.None), "harmonic"),
        new("Trill", NoteTechnique.Trill, TechniqueTracks.Stringed, (note, _) => new RollMarkCommand(ItemsOf(note), RollMark.Trill, false), "roll-trill"),
        new("Tremolo picking", NoteTechnique.TremoloPicking, TechniqueTracks.Pitched,
            (note, _) => new RollMarkCommand(ItemsOf(note), RollMark.Tremolo, false), "roll-tremolo-picking"),
        new("Tapping", NoteTechnique.Tapping, TechniqueTracks.Stringed, (note, isOn) => new RollMarkCommand(ItemsOf(note), RollMark.Tapping, isOn)),
        new("Slap", NoteTechnique.Slap, TechniqueTracks.Stringed, (note, isOn) => new RollMarkCommand(ItemsOf(note), RollMark.Slap, isOn)),
        new("Pop", NoteTechnique.Pop, TechniqueTracks.Stringed, (note, isOn) => new RollMarkCommand(ItemsOf(note), RollMark.Pop, isOn)),
        new("Pick stroke", NoteTechnique.PickStroke, TechniqueTracks.Stringed,
            (note, _) => new RollMarkCommand(ItemsOf(note), RollMark.AnyPickStroke, false), "pick-stroke"),
        new("Strum", NoteTechnique.Strum, TechniqueTracks.Stringed,
            (note, _) => new StrumCommand(ItemsOf(note), new StrumSettings(StrumDirection.None, 0, LetRingChoice.Leave)), "strum"),
        new("Fade", NoteTechnique.Fade, TechniqueTracks.Pitched, (note, _) => new FadeOffCommand(ItemsOf(note)), IsOnlyTakenOff: true),
        new("Wah-wah", NoteTechnique.WahPedal, TechniqueTracks.Stringed, (note, _) => new WahPedalCommand(ItemsOf(note), WahPedal.None), "wah-pedal"),
        new("Golpe", NoteTechnique.Golpe, TechniqueTracks.Stringed, (note, _) => new GolpeCommand(ItemsOf(note), GolpeType.None), "golpe"),
        new("Rasgueado", NoteTechnique.Rasgueado, TechniqueTracks.Stringed, (note, _) => new RasgueadoCommand(ItemsOf(note), Rasgueado.None), "rasgueado"),
    ];

    public static string HarmonicName(HarmonicType harmonic) => harmonic switch
    {
        HarmonicType.Natural => "Natural harmonic",
        HarmonicType.Artificial => "Artificial harmonic",
        HarmonicType.Pinch => "Pinch harmonic",
        HarmonicType.Tap => "Tapped harmonic",
        HarmonicType.Semi => "Semi harmonic",
        _ => "Feedback harmonic",
    };

    private static TechniqueLine Switch(NoteFlag mark, NoteTechnique technique, TechniqueTracks tracks) =>
        new(mark.Name, technique, tracks, (note, isOn) => NoteMarkCommands.For(mark, ItemsOf(note), isOn));

    private static List<SelectedItem> ItemsOf(Note note) => [new(BeatPosition.Of(note.Beat), Selection.NoteKey(note))];
}

/// <summary>Takes the fade in, fade out or volume swell off the beats of the selected notes (a file brings it in; no tool sets one). One undo step.</summary>
public sealed class FadeOffCommand(IReadOnlyList<SelectedItem> items) : NoteEffectCommand(items)
{
    public override string Description => "Remove fade";

    protected override string NothingChangesSentence => "The selected notes have no fade.";

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes) => beat.Fade == FadeType.None ? EffectPlan.Already : EffectPlan.Write;

    protected override void Write(Beat beat, IReadOnlyList<Note> notes) => beat.Fade = FadeType.None;
}
