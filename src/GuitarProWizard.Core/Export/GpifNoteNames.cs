using System.Globalization;
using System.Text.RegularExpressions;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// alphaTab's writer names the written note of a staff by the sounding key, which the app keeps in the bar, so a written F sharp could be saved as G flat.
/// The name of every pitched note is written into score.gpif again: the written one by the key the staff shows, the sounding one by the key of the bar.
/// Only the name changes, never the pitch. Only the file is changed: the song is read, never written.
/// </summary>
internal static partial class GpifNoteNames
{
    private const string ConcertPitch = "ConcertPitch";

    [GeneratedRegex("<Note id=\"(?<id>[0-9]+)\">.*?</Note>", RegexOptions.Singleline)]
    private static partial Regex NoteElement();

    [GeneratedRegex("<Property name=\"(?<property>ConcertPitch|TransposedPitch)\">\\s*<Pitch>\\s*<Step>[A-G]</Step>\\s*"
        + "<Accidental>[^<]*</Accidental>\\s*<Octave>-?[0-9]+</Octave>")]
    private static partial Regex PitchProperty();

    public static string Write(string xml, Score score)
    {
        var notes = new Dictionary<int, Note>();
        foreach (var note in ScoreFacts.AllNotes(score).Where(note => !note.IsPercussion))
        {
            notes.TryAdd((int)note.Id, note);
        }

        return NoteElement().Replace(xml, element =>
            notes.TryGetValue(int.Parse(element.Groups["id"].Value, CultureInfo.InvariantCulture), out var note)
                ? PitchProperty().Replace(element.Value, property => Renamed(property, note))
                : element.Value);
    }

    private static string Renamed(Match property, Note note)
    {
        var bar = note.Beat.Voice.Bar;
        bool isConcert = property.Groups["property"].Value == ConcertPitch;
        var key = isConcert ? bar.KeySignature : WrittenKeySignature.Shown(bar);
        // The pitches alphaTab's writer names; the step and octave it writes for them ignore the key.
        int pitch = (int)(isConcert ? note.RealValueWithoutHarmonic : note.DisplayValueWithoutBend);
        int pitchClass = ((pitch % MusicLimits.SemitonesPerOctave) + MusicLimits.SemitonesPerOctave) % MusicLimits.SemitonesPerOctave;

        var name = WrittenNoteNames.Spell(pitchClass, key, note.AccidentalMode);
        // Guitar Pro counts octaves from MIDI note 0. B sharp counts to the octave below its sound, C flat to the one above.
        int octave = (int)Math.Floor((pitch - name.Alter) / (double)MusicLimits.SemitonesPerOctave);
        return $"<Property name=\"{property.Groups["property"].Value}\"><Pitch><Step>{name.Letter}</Step><Accidental>{SignOf(name.Alter)}</Accidental>"
            + $"<Octave>{octave.ToString(CultureInfo.InvariantCulture)}</Octave>";
    }

    private static string SignOf(int alter) => alter switch
    {
        1 => "#",
        2 => "x",
        -1 => "b",
        -2 => "bb",
        _ => "",
    };
}
