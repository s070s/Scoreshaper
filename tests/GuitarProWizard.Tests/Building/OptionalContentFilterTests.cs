using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Building;

[Collection(AlphaTabCollection.Name)]
public class OptionalContentFilterTests
{
    [Fact]
    public void RemovingTechniques_FromATiedBend_LetsThePartFinish()
    {
        // Bar 1: a bent note tied to the next note, so alphaTab links the second note to the bend.
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 3.3{b (0 4)} -.3 r r |");
        var notes = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Take(2).Select(beat => beat.Notes[0]).ToList();
        Assert.NotNull(notes[1].BendOrigin);

        OptionalContentFilter.Apply(score, new KeepSettings { PlayingTechniques = false });
        score.Finish(ScoreReader.CreateAlphaTabSettings());

        Assert.Equal(BendType.None, notes[0].BendType);
        Assert.Null(notes[1].BendOrigin);
    }

    [Theory]
    [InlineData(true, "Play softly")]
    [InlineData(false, null)]
    public void Texts_AreTakenFromNotesAndRests_OnlyWhenSwitchedOff(bool keepsTexts, string? expected)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 3.3 5.3 r r |");
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        beats[0].Text = "Play softly";
        beats[2].Text = "Play softly";

        OptionalContentFilter.Apply(score, new KeepSettings { Texts = keepsTexts });

        Assert.Equal((expected, expected), (beats[0].Text, beats[2].Text));
    }

    [Fact]
    public void ThePlainNotesPreset_LeavesTheTextsOut_AndSaysSo()
    {
        var settings = BuiltInPresets.Create("Whole songs, plain notes only");

        Assert.False(settings.Keep.Texts);
        Assert.Contains("markers, texts,", PresetGuide.Describe("Whole songs, plain notes only").Description, StringComparison.Ordinal);
        Assert.Contains("keep the notes only", ResultSentences.Notation(settings.Keep, settings.Sheets, settings.Output.Format), StringComparison.Ordinal);
        settings.Keep.Texts = true;
        Assert.Contains("the notes and texts.", ResultSentences.Notation(settings.Keep, settings.Sheets, settings.Output.Format), StringComparison.Ordinal);
    }

    [Fact]
    public void RemovingTechniques_KeepsAMutedNoteMuted()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 x.3 3.3 r r |");
        var mutedNote = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        Assert.True(mutedNote.IsDead);

        OptionalContentFilter.Apply(score, new KeepSettings { PlayingTechniques = false });

        Assert.True(mutedNote.IsDead);
    }
    [Fact]
    public void RemovingTechniques_LeavesNoneOfTheLaterMarks()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 3.3 5.3 r r |");
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        var (first, second) = (beats[0].Notes[0], beats[1].Notes[0]);
        beats[0].Fade = (FadeType)1;
        beats[0].WahPedal = (WahPedal)1;
        beats[0].Rasgueado = (Rasgueado)1;
        beats[0].Golpe = (GolpeType)1;
        beats[0].IsLegatoOrigin = true;
        first.IsLeftHandTapped = true;
        first.Ornament = (NoteOrnament)1;
        first.SlurDestination = second;
        second.SlurOrigin = first;
        second.IsSlurDestination = true;

        OptionalContentFilter.Apply(score, new KeepSettings { PlayingTechniques = false });

        Assert.Equal((FadeType.None, WahPedal.None, Rasgueado.None, GolpeType.None, false),
            (beats[0].Fade, beats[0].WahPedal, beats[0].Rasgueado, beats[0].Golpe, beats[0].IsLegatoOrigin));
        Assert.Equal((false, NoteOrnament.None, false, false), (first.IsLeftHandTapped, first.Ornament, first.IsSlurOrigin, second.IsSlurDestination));
        Assert.Null(second.SlurOrigin);
    }

    private static Score GuitarSong(string bar) => TestSongs.FromAlphaTex($"\\title \"T\" . {bar} |");

    private static List<Note> NotesOf(Score score) => score.Tracks
        .SelectMany(track => track.Staves)
        .SelectMany(staff => staff.Bars)
        .SelectMany(bar => bar.Voices)
        .SelectMany(voice => voice.Beats)
        .SelectMany(beat => beat.Notes)
        .ToList();

    private static (int Pitch, int String, int Fret, HarmonicType Harmonic) Place(Note note) =>
        ((int)note.RealValue, (int)note.String, (int)note.Fret, note.HarmonicType);

    private static bool TakeOut(Score score, List<string> warnings) => OptionalContentFilter.TakeOutHarmonicsAndTrills(score, warnings);

    // Strings are numbered from the lowest (1 = low E).
    [Theory]
    [InlineData(12, 0, 52, 1, 12)]
    [InlineData(7, 0, 59, 5, 0)]
    [InlineData(5, 0, 64, 6, 0)]
    [InlineData(4, 0, 68, 6, 4)]
    [InlineData(7, 2, 61, 5, 0)]
    [InlineData(5, 2, 66, 6, 0)]
    public void ANaturalHarmonic_BecomesThePlainNoteOfTheSamePitch(int fret, int capo, int pitch, int stringAfter, int fretAfter)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . \\capo {capo} :4 {fret}.6{{nh}} r r r |");
        Assert.Equal(pitch, (int)NotesOf(score).Single().RealValue);
        var warnings = new List<string>();

        Assert.True(TakeOut(score, warnings));

        var note = NotesOf(TestSongs.RoundTrip(score)).Single();
        Assert.Equal((pitch, stringAfter, fretAfter, HarmonicType.None), Place(note));
        Assert.Equal(0, note.HarmonicValue);
        Assert.Empty(warnings);
    }

    [Fact]
    public void TwoNaturalHarmonicsOfOneChord_TakeTwoStrings()
    {
        var score = GuitarSong(":4 (5.6{nh} 7.5{nh}) r r r");

        TakeOut(score, []);

        var notes = NotesOf(TestSongs.RoundTrip(score));
        Assert.Equal([64, 64], notes.Select(note => (int)note.RealValue));
        Assert.Equal(2, notes.Select(note => note.String).Distinct().Count());
        Assert.All(notes, note => Assert.False(note.IsHarmonic));
    }

    [Fact]
    public void HarmonicsWithoutAFreeString_AreKept_AndCountedOnceOverAllTracks()
    {
        // Fret 4 on the low string needs fret 28 there, and the other five strings are in use.
        const string chord = ":4 (0.1 0.2 0.3 0.4 0.5 4.6{nh}) 7.6{nh} r r |";
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"One\" {chord} \\track \"Two\" {chord}");
        var warnings = new List<string>();

        TakeOut(score, warnings);
        OptionalContentFilter.Apply(score, new KeepSettings { PlayingTechniques = false });

        Assert.Equal(["2 natural harmonics have no plain note with the same pitch and were kept."], warnings);
        Assert.Equal(2, NotesOf(score).Count(note => note.HarmonicType == HarmonicType.Natural));
        Assert.All(NotesOf(score).Where(note => note.IsHarmonic), note => Assert.Equal(68, (int)note.RealValue));
    }

    [Fact]
    public void AHeldHarmonic_MovesWithItsTiedNote()
    {
        var score = GuitarSong(":4 7.6{nh} -.6 r r");

        TakeOut(score, []);

        var notes = NotesOf(TestSongs.RoundTrip(score));
        Assert.All(notes, note => Assert.Equal((59, 5, 0, HarmonicType.None), Place(note)));
        Assert.True(notes[1].IsTieDestination);
    }

    [Fact]
    public void AHarmonicOnAGraceNote_BecomesThePlainNoteToo()
    {
        var score = GuitarSong("7.6{nh}.32{gr} 3.5.4 r r r");
        Assert.NotEqual(GraceType.None, NotesOf(score)[0].Beat.GraceType);

        TakeOut(score, []);

        Assert.Equal((59, 5, 0, HarmonicType.None), Place(NotesOf(TestSongs.RoundTrip(score))[0]));
    }

    [Fact]
    public void ASongWithoutHarmonicsOrTrills_IsNotChanged()
    {
        Assert.False(TakeOut(GuitarSong(":4 3.3 5.3 r r"), []));
    }

    [Fact]
    public void OtherHarmonicsKeepTheirFret_AndTrillsGo()
    {
        var score = GuitarSong(":4 2.3{ah 12} 3.3{tr 7 16} r r");

        Assert.True(TakeOut(score, []));

        var notes = NotesOf(score);
        Assert.Equal([2, 3], notes.Select(note => (int)note.Fret));
        Assert.All(notes, note => Assert.False(note.IsHarmonic || note.IsTrill));
    }

    [Fact]
    public void MutedNotesAndTracksWithoutStrings_AreNotTouched()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Guitar\" :4 7.6{nh} r r r | \\track \"Piano\" \\instrument piano :4 C4 r r r | \\track \"Drums\" \\instrument percussion :4 36 r r r |");
        var muted = NotesOf(score)[0];
        muted.IsDead = true;
        NotesOf(score)[1].HarmonicType = HarmonicType.Natural;
        NotesOf(score)[2].HarmonicType = HarmonicType.Natural;
        var warnings = new List<string>();

        Assert.False(TakeOut(score, warnings));

        Assert.All(NotesOf(score), note => Assert.Equal(HarmonicType.Natural, note.HarmonicType));
        Assert.Empty(warnings);
    }
}
