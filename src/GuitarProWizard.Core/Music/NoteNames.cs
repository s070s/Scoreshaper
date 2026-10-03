namespace GuitarProWizard.Core.Music;

/// <summary>Note names: C4 = middle C = MIDI 60; sharps and flats allowed (C#4, Db4). OWNER: module C.</summary>
public static class NoteNames
{
    public static bool TryParse(string? text, out int midiPitch)
    {
        throw new NotImplementedException();
    }

    /// <summary>MIDI pitch → name with sharps, e.g. 61 → "C#4".</summary>
    public static string ToName(int midiPitch)
    {
        throw new NotImplementedException();
    }
}
