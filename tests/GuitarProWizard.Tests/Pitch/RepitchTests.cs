using GuitarProWizard.Core.Editing;
using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Pitch;

[Collection(AlphaTabCollection.Name)]
public sealed class RepitchTests
{
    private static readonly int[] StandardSix = [40, 45, 50, 55, 59, 64];
    private static readonly int[] DropDSix = [38, 45, 50, 55, 59, 64];

    /// <summary>Changes the song, saves and re-opens it, and proves every note is exactly as planned.</summary>
    private static Score ChangeAndCheck(Score score, PitchPlan plan)
    {
        var verifier = PitchVerifier.Before(score, plan);
        Repitcher.Apply(score, plan);
        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal("", verifier.Check(reopened));
        return reopened;
    }

    private static PitchPlan Retune(int track, int[] lowToHigh, string name) =>
        new() { NewTunings = new Dictionary<(int, int), NewTuning> { [(track, 0)] = new NewTuning(lowToHigh, name) } };

    private static List<Note> Notes(Score score) => TrackSongs.Notes(score.Tracks[0]).ToList();

    /// <summary>Changes the song rightly, then spoils it by hand: the sentence of the check.</summary>
    private static string CheckSpoiled(Score score, PitchPlan plan, Action<Score> spoil)
    {
        var verifier = PitchVerifier.Before(score, plan);
        Repitcher.Apply(score, plan);
        Assert.Equal("", verifier.Check(score));
        spoil(score);
        return verifier.Check(score);
    }

    private static string CheckSpoiledSemitoneUp(string alphaTex, Action<Score> spoil) =>
        CheckSpoiled(TestSongs.FromAlphaTex("\\title \"T\" . " + alphaTex), new PitchPlan { Semitones = 1 }, spoil);

    [Fact]
    public void Verifier_CatchesANoteTakenOut()
    {
        string problem = CheckSpoiledSemitoneUp(":4 (3.1 3.2) r r r |", score => Notes(score)[0].Beat.RemoveNote(Notes(score)[0]));

        Assert.Contains("the song had 2 notes before the change and 1 after", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void Verifier_CatchesAChangedTechnique()
    {
        string problem = CheckSpoiledSemitoneUp(":4 3.1 r r r |", score => Notes(score)[0].IsPalmMute = true);

        Assert.Contains("a playing technique changed", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void Verifier_CatchesATuningThatWasNotSet()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 3.1 r r r |");
        var old = score.Tracks[0].Staves[0].StringTuning;

        string problem = CheckSpoiled(score, Retune(0, DropDSix, "Drop D"), changed => changed.Tracks[0].Staves[0].StringTuning = old);

        Assert.Contains("did not get its new tuning", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void Verifier_CatchesAFretTheNeckDoesNotHave()
    {
        // The same pitch far up on the lowest string (alphaTab's string 1).
        string problem = CheckSpoiledSemitoneUp(":4 11.1 r r r |", score =>
        {
            var note = Notes(score)[0];
            int pitch = (int)note.RealValue;
            note.String = 1;
            note.Fret = pitch - StandardSix[0];
        });

        Assert.Contains("a note is on string", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void Verifier_CatchesTwoNotesOnOneString()
    {
        // The note on the G string is written at the same pitch on the D string (alphaTab's string 3), where the other note is.
        string problem = CheckSpoiledSemitoneUp(":4 (1.3 3.4) r r r |", score =>
        {
            var note = Notes(score).Single(candidate => candidate.String == 4);
            int pitch = (int)note.RealValue;
            note.String = 3;
            note.Fret = pitch - StandardSix[2];
        });

        Assert.Contains("two notes at the same time are on string", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void Transpose_MovesEveryNoteOnItsOwnString()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 3.6 5.5 (2.4 2.3) 0.1 |");
        var oldPitches = Notes(score).Select(note => (int)note.RealValue).ToList();
        var oldStrings = Notes(score).Select(note => (int)note.String).ToList();

        var changed = ChangeAndCheck(score, new PitchPlan { Semitones = 2 });

        Assert.Equal(oldPitches.Select(pitch => pitch + 2), Notes(changed).Select(note => (int)note.RealValue));
        Assert.Equal(oldStrings, Notes(changed).Select(note => (int)note.String));
    }

    [Fact]
    public void Transpose_MovesAnOpenStringNoteToAnotherString()
    {
        // Open B (B3) one semitone down is Bb3: fret 3 on the G string.
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.2 r r r |");

        var note = Notes(ChangeAndCheck(score, new PitchPlan { Semitones = -1 })).Single();

        Assert.Equal(58, (int)note.RealValue);
        Assert.Equal(4, (int)note.String); // alphaTab counts strings from the lowest: 4 = G string
        Assert.Equal(3, (int)note.Fret);
    }

    [Fact]
    public void Transpose_FailsWhenANoteFallsBelowTheLowestString()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 r r r |");

        var error = Assert.Throws<PitchException>(() => Repitcher.Apply(score, new PitchPlan { Semitones = -2 }));

        Assert.Contains("Bar 1", error.Message);
        Assert.Contains("D2", error.Message);
        Assert.Contains("lower than the lowest string", error.Message);
    }

    [Fact]
    public void Transpose_FailsWithAPlainSentenceWhenANoteIsTooHigh()
    {
        // Fret 24 on the high E string is E6; one semitone up is F6, above the last fret.
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 24.1 r r r |");

        var error = Assert.Throws<PitchException>(() => Repitcher.Apply(score, new PitchPlan { Semitones = 1 }));

        Assert.Contains("Bar 1", error.Message);
        Assert.Contains("F6", error.Message);
        Assert.Contains("would be higher than fret 24", error.Message);
        Assert.DoesNotContain("tied or slid", error.Message);
    }

    [Fact]
    public void Transpose_FailsWithAPlainSentenceWhenATrillIsTooHigh()
    {
        // The note itself still fits at fret 21, but its trill (fret 24 now) would need fret 25.
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 20.1{tr 24 16} r r r |");

        var error = Assert.Throws<PitchException>(() => Repitcher.Apply(score, new PitchPlan { Semitones = 1 }));

        Assert.Contains("its trill would go above fret 24", error.Message);
        Assert.DoesNotContain("tied or slid", error.Message);
    }

    [Fact]
    public void Retune_ToDropD_SaysAlreadyInInTheBuyersWordingOnASevenString()
    {
        // 7-string in Drop D (Drop A): NameOf calls it "Drop A", the buyer chose "Drop D".
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\tuning E4 B3 G3 D3 A2 E2 A1 :4 0.7 3.7 5.7 r |");
        var settings = new PitchSettings { Retune = RetuneTarget.DropD };

        var planned = PitchPlanner.Plan(score, KeyFinder.Find(score), settings, "");

        Assert.Contains(planned.Warnings, warning => warning.StartsWith("Already in Drop D (7-string: Drop A) tuning", StringComparison.Ordinal));
    }

    [Fact]
    public void Retune_ToStandard_SaysWhenATrackIsAlreadyInIt()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 3.6 5.6 r |");
        var settings = new PitchSettings { Retune = RetuneTarget.Standard };

        var planned = PitchPlanner.Plan(score, KeyFinder.Find(score), settings, "");

        Assert.Contains(planned.Warnings, warning => warning.StartsWith("Already in standard tuning", StringComparison.Ordinal));
    }

    [Fact]
    public void Retune_ToDropD_SaysInPlainWordsWhenAUkuleleHasNoFittingTuning()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Ukulele\" \\tuning A4 E4 C4 G4 :4 0.4 3.4 5.4 r |");
        var settings = new PitchSettings { Retune = RetuneTarget.DropD };

        var planned = PitchPlanner.Plan(score, KeyFinder.Find(score), settings, "");

        Assert.Empty(planned.Plan.NewTunings);
        Assert.Contains("Ukulele left as it is: Drop D is for 6-8-string guitars and 4-6-string basses.", planned.Warnings);
        Assert.All(planned.Warnings, warning => Assert.True(UnchangedNote.Is(warning), warning));
    }

    [Fact]
    public void FailedChange_LeavesTheSongExactlyAsItWas()
    {
        // The guitar track could move, but the bass's low E cannot go 3 semitones down: nothing may change.
        var score = TrackSongs.Build("\\track \"Guitar\" :4 5.3 r r r |", TrackSongs.BassTrack + " :4 0.4 r r r |");
        string before = Core.Library.SongFacts.FingerprintText(score);

        Assert.Throws<PitchException>(() => Repitcher.Apply(score, new PitchPlan { Semitones = -3 }));

        Assert.Equal(before, Core.Library.SongFacts.FingerprintText(score));
    }

    [Fact]
    public void Retune_ToDropD_KeepsEveryPitch()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 3.6 (0.6 2.5 2.4) 5.6 |");
        var oldPitches = Notes(score).Select(note => (int)note.RealValue).ToList();

        var changed = ChangeAndCheck(score, Retune(0, DropDSix, "Drop D"));

        Assert.Equal(oldPitches, Notes(changed).Select(note => (int)note.RealValue));
        Assert.Equal([2, 5, 2, 2, 2, 7], Notes(changed).Select(note => (int)note.Fret));
        Assert.Equal("Drop D", Tunings.NameOf(Tunings.LowToHigh(changed.Tracks[0].Staves[0]), false));
    }

    [Fact]
    public void Retune_FromDropD_FailsForTheLowD()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\tuning E4 B3 G3 D3 A2 D2 :4 0.6 r r r |");

        var error = Assert.Throws<PitchException>(() => Repitcher.Apply(score, Retune(0, StandardSix, "Standard")));

        Assert.Contains("lower than the lowest string", error.Message);
    }

    [Fact]
    public void Retune_FromEbStandard_MovesOpenStringsAndKeepsPitch()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\tuning D#4 A#3 F#3 C#3 G#2 D#2 :4 0.1 0.2 0.3 0.4 | 0.5 1.6 3.6 5.6 |");
        var oldPitches = Notes(score).Select(note => (int)note.RealValue).ToList();

        var changed = ChangeAndCheck(score, Retune(0, StandardSix, "Standard"));

        Assert.Equal(oldPitches, Notes(changed).Select(note => (int)note.RealValue));
    }

    [Fact]
    public void TiedNotes_StayTogetherOnOneString()
    {
        // The tied open B must move; both halves of the tie go to the same new string.
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :2 0.2 -.2 |");

        var notes = Notes(ChangeAndCheck(score, new PitchPlan { Semitones = -1 }));

        Assert.Equal(2, notes.Count);
        Assert.Equal(notes[0].String, notes[1].String);
        Assert.True(notes[1].IsTieDestination);
    }

    [Fact]
    public void TiedNoteHeldFromAHarmonic_FollowsTheHarmonicsFret()
    {
        // The tied note has no harmonic mark of its own; it holds the artificial harmonic before it.
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :2 5.3{ah} -.3 |");

        var notes = Notes(ChangeAndCheck(score, new PitchPlan { Semitones = -2 }));

        Assert.Equal(notes[0].String, notes[1].String);
        Assert.Equal(notes[0].Fret, notes[1].Fret);
    }

    [Fact]
    public void NaturalHarmonic_KeepsItsExactPitch()
    {
        // 12th-fret harmonic on the low E sounds E3; moved up 2 it must sound F#3.
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 12.6{nh} 7.5{nh} r r |");
        var oldPitches = Notes(score).Select(note => (int)note.RealValue).ToList();

        var changed = ChangeAndCheck(score, new PitchPlan { Semitones = 2 });

        Assert.Equal(oldPitches.Select(pitch => pitch + 2), Notes(changed).Select(note => (int)note.RealValue));
        Assert.All(Notes(changed), note => Assert.True(note.IsHarmonic));
    }

    [Fact]
    public void NaturalHarmonic_MovedAnOctave_StaysNatural()
    {
        // E3 (12th-fret harmonic on low E) up an octave is E4: the 5th-fret harmonic of the same string.
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 12.6{nh} r r r |");

        var note = Notes(ChangeAndCheck(score, new PitchPlan { Semitones = 12 })).Single();

        Assert.Equal(HarmonicType.Natural, note.HarmonicType);
        Assert.Equal(5, (int)note.Fret);
    }

    [Fact]
    public void PianoAndDrums_PianoMovesDrumsStay()
    {
        var score = TrackSongs.Build(
            "\\track \"Piano\" \\instrument piano :4 C4 E4 G4 r |",
            "\\track \"Drums\" \\instrument percussion :4 36 38 42 r |");
        var drums = TrackSongs.SortedPitches(score.Tracks[1]);

        var changed = ChangeAndCheck(score, new PitchPlan { Semitones = 3 });

        Assert.Equal([63, 67, 70], TrackSongs.SortedPitches(changed.Tracks[0]));
        Assert.Equal(drums, TrackSongs.SortedPitches(changed.Tracks[1]));
    }

    [Fact]
    public void KeySignatures_MoveWithTheSong()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\ks G :4 3.6 r r r |");

        var changed = ChangeAndCheck(score, new PitchPlan { Semitones = 2 });

        Assert.Equal(KeySignature.A, changed.Tracks[0].Staves[0].Bars[0].KeySignature);
    }

    [Fact]
    public void MoveToKey_UsesTheChosenKeysSpelling()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\ks F :4 1.6 r r r |");
        Assert.True(KeyNames.TryParse("Gb/Ebm", out MusicalKey target));
        var plan = new PitchPlan { Semitones = 1, FromKey = new MusicalKey(5, -1), ToKey = target };

        var changed = ChangeAndCheck(score, plan);

        Assert.Equal(KeySignature.Gb, changed.Tracks[0].Staves[0].Bars[0].KeySignature);
    }

    [Theory]
    [InlineData("C6/9", "D6/9")]
    [InlineData("Am6/9", "Bm6/9")]
    [InlineData("E7/#9", "F#7/#9")]
    [InlineData("C6/9/G", "D6/9/A")]
    [InlineData("CMaj7", "DMaj7")]
    [InlineData("CMin7", "DMin7")]
    [InlineData("CSus4", "DSus4")]
    [InlineData("Bridge", "Bridge")]
    [InlineData("N.C.", "N.C.")]
    [InlineData("Dim lights", "Dim lights")]
    [InlineData("Add bass", "Add bass")]
    public void ChordNames_WithASlashNumberOrACapitalWordMove(string name, string expected)
    {
        Assert.Equal(expected, ChordNames.Transpose(name, 2, false));
    }

    [Fact]
    public void EveryChordKindOnEveryRootMoves()
    {
        foreach (var quality in ChordQualities.All)
        {
            for (int root = 0; root < 12; root++)
            {
                string name = KeyNames.PitchClassName(root, false) + quality.Suffix;
                Assert.Equal(KeyNames.PitchClassName(root + 2, false) + quality.Suffix, ChordNames.Transpose(name, 2, false));
            }
        }
    }

    // A song in D major whose file says C in every bar, as most MIDI files do.
    private const string UnsignedDSong = "\\title \"T\" . \\track \"Piano\" \\instrument piano :4 D4 F#4 A4 D4 | G3 B3 D4 G4 | A3 C#4 E4 A4 | D4 F#4 A4 D4 |";

    private static Score MoveToKey(Score score, string targetKey)
    {
        var settings = new PitchSettings { Mode = TransposeMode.ToKey, TargetKey = targetKey };
        var planned = PitchPlanner.Plan(score, KeyFinder.Find(score), settings, "");
        Assert.Equal("", planned.NeedsKeyChoice);
        return ChangeAndCheck(score, planned.Plan);
    }

    [Theory]
    [InlineData("C Major", KeySignature.C)]
    [InlineData("G Major", KeySignature.G)]
    public void MoveToKey_OfASongWithoutASignatureOfItsOwn_WritesTheChosenKeys(string targetKey, KeySignature expected)
    {
        var changed = MoveToKey(TestSongs.FromAlphaTex(UnsignedDSong), targetKey);

        Assert.All(changed.Tracks[0].Staves[0].Bars, bar => Assert.Equal(expected, bar.KeySignature));
    }

    [Fact]
    public void MoveToKey_OfASongWithAKeyChange_StillShiftsEachSignature()
    {
        var score = TestSongs.FromAlphaTex(UnsignedDSong);
        score.Tracks[0].Staves[0].Bars[2].KeySignature = KeySignature.G;

        var changed = MoveToKey(score, "C Major");

        // Two semitones down: C becomes B flat (two flats), G becomes F.
        Assert.Equal([KeySignature.Bb, KeySignature.Bb, KeySignature.F, KeySignature.Bb], changed.Tracks[0].Staves[0].Bars.Select(bar => bar.KeySignature));
    }

    private const string Title = "\\title \"T\" . ";
    private const string EbStandard = "\\tuning D#4 A#3 F#3 C#3 G#2 D#2 . ";
    private const string DStandard = "\\tuning D4 A3 F3 C3 G2 D2 . ";

    /// <summary>The frets between the lowest and the highest fretted note of each beat that has notes.</summary>
    private static IEnumerable<int> Stretches(Score score) =>
        TrackSongs.Notes(score.Tracks[0]).GroupBy(note => note.Beat).Select(beat =>
        {
            var frets = beat.Where(note => note.Fret > 0).Select(note => (int)note.Fret).DefaultIfEmpty(0).ToList();
            return frets.Max() - frets.Min();
        });

    private static void AssertInTheHand(string song, Action<Score> change, int semitones)
    {
        var score = TestSongs.FromAlphaTex(song);
        var expected = Notes(score).Select(note => (int)note.RealValue + semitones).Order().ToList();

        change(score);

        Assert.Equal(expected, Notes(score).Select(note => (int)note.RealValue).Order());
        Assert.All(Stretches(score), stretch => Assert.InRange(stretch, 0, 4));
        Assert.Equal(Notes(score).Count, Notes(score).Select(note => (int)note.String).Distinct().Count());
    }

    [Theory]
    [InlineData("(0.5 2.4 2.3 2.2 0.1)")]
    [InlineData("(0.5 2.4 2.3 1.2 0.1)")]
    [InlineData("(3.5 2.4 0.3 1.2 0.1)")]
    public void OpenChords_ThatHaveToMove_StayInTheHand(string chord)
    {
        foreach (string tuning in new[] { EbStandard, DStandard })
        {
            AssertInTheHand(Title + tuning + chord, score => Repitcher.Apply(score, Retune(0, StandardSix, "Standard")), 0);
        }

        foreach (int semitones in new[] { -1, -2 })
        {
            AssertInTheHand(Title + chord, score => Repitcher.Apply(score, new PitchPlan { Semitones = semitones }), semitones);
        }

        AssertInTheHand(Title + chord, score => Assert.True(new Core.Editing.SetCapoCommand(0, 2, Core.Editing.TuningKeep.Sound).Apply(score).Success), 0);
    }

    [Fact]
    public void AChordThatStretchesWiderOnItsOwnStrings_IsPlacedAgain()
    {
        // Every note fits on its own string in D standard, but the open E would stay at fret 2 next to fret 11.
        AssertInTheHand(Title + "(0.1 9.4 9.5)", score => Repitcher.Apply(score, Retune(0, [38, 43, 48, 53, 57, 62], "D standard")), 0);
    }

    [Fact]
    public void AChordThatNeedsTwoOtherNotesToMove_IsStillPlaced()
    {
        var score = TestSongs.FromAlphaTex(Title + "(0.3 12.5 18.4 7.6)");

        Repitcher.Apply(score, new PitchPlan { Semitones = -7 });

        Assert.Equal([40, 48, 50, 61], Notes(score).Select(note => (int)note.RealValue).Order());
        Assert.Equal(4, Notes(score).Select(note => (int)note.String).Distinct().Count());
    }

    private static readonly int[] EbSix = [39, 44, 49, 54, 58, 63];
    private static readonly int[] DSix = [38, 43, 48, 53, 57, 62];
    private static readonly int[] DropASix = [33, 40, 45, 50, 54, 59];

    [Fact]
    public void ARiffOverAnOpenLowString_StaysInTheHandInDropA()
    {
        // Drop D, frets 0, 5 and 7: every note fits its own string in Drop A, but then at frets 5, 10 and 12.
        const string riff = Title + "\\tuning E4 B3 G3 D3 A2 D2 . (0.6 5.5 7.3)";

        AssertInTheHand(riff, score => Repitcher.Apply(score, Retune(0, DropASix, "Drop A")), 0);
    }

    [Fact]
    public void AnOpenLowE_WithFretsAboveIt_StaysInTheHandWhenTunedDown()
    {
        foreach (int[] tuning in new[] { EbSix, DSix })
        {
            AssertInTheHand(Title + "(0.6 7.5 9.4)", score => Repitcher.Apply(score, Retune(0, tuning, "Tuned down")), 0);
        }
    }

    [Theory]
    [InlineData("(5.6 7.5 7.4)")]
    [InlineData("(3.6 2.5 0.4 0.3 0.2 3.1)")]
    public void AChordThatNeedsNoBetterPlace_KeepsItsStrings(string chord)
    {
        foreach (int[] tuning in new[] { EbSix, DSix })
        {
            var score = TestSongs.FromAlphaTex(Title + chord);
            var strings = Notes(score).Select(note => (int)note.String).ToList();

            Repitcher.Apply(score, Retune(0, tuning, "Tuned down"));

            Assert.Equal(strings, Notes(score).Select(note => (int)note.String));
        }
    }

    // One semitone down the open high E needs another string: B fret 4 is taken by the second voice's note.
    [Theory]
    [InlineData("\\voice :1 0.1 | \\voice :1 1.2 |")]
    [InlineData("\\voice :2 r 0.1 | \\voice :1 1.2 |")]
    public void TwoVoices_NeverGetTheSameStringAtTheSameTime(string voices)
    {
        var score = TestSongs.FromAlphaTex(Title + voices);

        var changed = ChangeAndCheck(score, new PitchPlan { Semitones = -1 });

        Assert.Equal([59, 63], Notes(changed).Select(note => (int)note.RealValue).Order());
        Assert.Equal(2, Notes(changed).Select(note => (int)note.String).Distinct().Count());
    }

    [Fact]
    public void TwoVoices_OneAfterTheOther_MayUseTheSameString()
    {
        var score = TestSongs.FromAlphaTex(Title + "\\voice :2 0.1 r | \\voice :2 r 1.2 |");

        var changed = ChangeAndCheck(score, new PitchPlan { Semitones = -1 });

        Assert.Equal([5, 5], Notes(changed).Select(note => (int)note.String));
    }

    [Fact]
    public void TwoVoices_WhenOnlyOneStringHoldsBothNotes_TheSongFailsWithBarAndNote()
    {
        // The open A string and fret 5 of the low E string: one semitone down both only fit on the low E string.
        var score = TestSongs.FromAlphaTex(Title + "\\voice :1 0.5 | \\voice :1 5.6 |");

        var error = Assert.Throws<PitchException>(() => Repitcher.Apply(score, new PitchPlan { Semitones = -1 }));

        Assert.StartsWith("Bar 1, track", error.Message);
        Assert.Contains("has no free string", error.Message);
    }

    [Fact]
    public void TwoVoices_AClashTheSongHadBefore_StillPasses()
    {
        var score = TestSongs.FromAlphaTex(Title + "\\voice :1 3.2 | \\voice :1 1.2 |");

        var changed = ChangeAndCheck(score, new PitchPlan { Semitones = 2 });

        Assert.Equal([5, 5], Notes(changed).Select(note => (int)note.String));
    }

    [Fact]
    public void Verifier_CatchesTwoVoicesOnOneStringAtTheSameTime()
    {
        var score = TestSongs.FromAlphaTex(Title + "\\voice :1 0.1 | \\voice :1 1.2 |");
        var verifier = PitchVerifier.Before(score, new PitchPlan { Semitones = -1 });
        var clashing = TestSongs.FromAlphaTex(Title + "\\voice :1 4.2 | \\voice :1 0.2 |");

        string problem = verifier.Check(clashing);

        Assert.Contains("two notes at the same time are on string 2", problem);
    }

    [Theory]
    [InlineData(":4 12.6{nh} r r r |", "cannot be played: this harmonic has no place on any string after the change.")]
    [InlineData(":4 1.6{tr 0 16} r r r |", "cannot be played after this change (its trill would go below the open string).")]
    public void Transpose_NamesTheRealReasonWhenANoteHasNoPlace(string bar, string reason)
    {
        var score = TestSongs.FromAlphaTex(Title + bar);

        var error = Assert.Throws<PitchException>(() => Repitcher.Apply(score, new PitchPlan { Semitones = -1 }));

        Assert.Contains("Bar 1", error.Message);
        Assert.EndsWith(reason, error.Message);
    }

    [Fact]
    public void Trill_MovesWithItsNote()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 5.3{tr 7 16} r r r |");
        int oldGap = (int)(Notes(score)[0].TrillValue - Notes(score)[0].RealValue);

        var note = Notes(ChangeAndCheck(score, new PitchPlan { Semitones = 2 })).Single();

        Assert.Equal(oldGap, (int)(note.TrillValue - note.RealValue));
    }

    [Fact]
    public void Verifier_CatchesAWrongNote()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 3.6 5.5 r r |");
        var verifier = PitchVerifier.Before(score, new PitchPlan { Semitones = 2 });

        string problem = verifier.Check(score);

        Assert.Contains("Pitch check failed in bar 1", problem);
    }

    [Theory]
    [InlineData("Am7", 2, null, "Bm7")]
    [InlineData("C/G", 1, true, "Db/Ab")]
    [InlineData("F#m7b5", -1, false, "Fm7b5")]
    [InlineData("Bb", 2, null, "C")]
    [InlineData("Bridge", 2, null, "Bridge")]
    [InlineData("N.C.", 2, null, "N.C.")]
    public void ChordNames_MoveRootAndBass(string name, int semitones, bool? flats, string expected) =>
        Assert.Equal(expected, ChordNames.Transpose(name, semitones, flats));

    [Fact]
    public void Tunings_HaveTheirUsualNames()
    {
        Assert.Equal("Standard", Tunings.NameOf(StandardSix, false));
        Assert.Equal("Drop D", Tunings.NameOf(DropDSix, false));
        Assert.Equal("Eb standard", Tunings.NameOf([39, 44, 49, 54, 58, 63], false));
        Assert.Equal("D standard", Tunings.NameOf([38, 43, 48, 53, 57, 62], false));
        Assert.Equal("Drop C#", Tunings.NameOf([37, 44, 49, 54, 58, 63], false));
        Assert.Equal("Drop A", Tunings.NameOf([33, 40, 45, 50, 55, 59, 64], false));
        Assert.Equal("Standard", Tunings.NameOf([28, 33, 38, 43], true));
        Assert.Equal("DADGAD", Tunings.NameOf([38, 45, 50, 55, 57, 62], false));
        Assert.Equal("E A D G C F", Tunings.NameOf([40, 45, 50, 55, 60, 65], false));
    }

    [Theory]
    [InlineData(RetuneTarget.DropD, 7, false, "Drop D (7-string: Drop A)")]
    [InlineData(RetuneTarget.DropC, 8, false, "Drop C (8-string: Drop D)")]
    [InlineData(RetuneTarget.DropCSharp, 8, false, "Drop C# (8-string: Drop D#)")]
    [InlineData(RetuneTarget.DropD, 5, true, "Drop D (5-string: Drop A)")]
    [InlineData(RetuneTarget.DropD, 6, false, "Drop D")]
    [InlineData(RetuneTarget.DropC, 4, true, "Drop C")]
    [InlineData(RetuneTarget.EbStandard, 7, false, "Eb standard")]
    public void RetuneName_KeepsTheBuyersWordingAndNamesTheLowString(RetuneTarget target, int strings, bool isBass, string expected)
    {
        var tuning = Tunings.TargetFor(target, strings, isBass, [])!;

        Assert.Equal(expected, Tunings.RetuneName(tuning, isBass));
    }

    [Fact]
    public void Tunings_TargetsFitTheStringCount()
    {
        Assert.Equal(DropDSix, Tunings.TargetFor(RetuneTarget.DropD, 6, false, [])!);
        Assert.Equal([26, 33, 38, 43], Tunings.TargetFor(RetuneTarget.DropD, 4, true, [])!);
        Assert.Null(Tunings.TargetFor(RetuneTarget.Standard, 4, false, []));
        Assert.True(Tunings.TryParseCustom("D2 A2 D3 G3 B3 E4", out int[] custom, out _));
        Assert.Equal(DropDSix, custom);
        Assert.False(Tunings.TryParseCustom("D A D G B E", out _, out _));
    }

    [Fact]
    public void ChordDiagram_KeepsItsShapeAfterRetune()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\chord \"G\" 3 0 0 0 2 3 :4 3.6{ch \"G\"} r r r |");
        var changed = ChangeAndCheck(score, Retune(0, DropDSix, "Drop D"));

        var chord = changed.Tracks[0].Staves[0].Chords!.Select(pair => pair.Value).Single();

        // Highest string first: only the low string's fret moves up by 2.
        Assert.Equal([3, 0, 0, 0, 2, 5], chord.Strings.Select(fret => (int)fret));
    }

    [Fact]
    public void Planner_WaitsForAKeyChoiceAndUsesIt()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 7.6 10.6 7.5 9.5 | 7.4 9.4 7.3 r |");
        var key = KeyFinder.Find(score);
        var settings = new PitchSettings { Mode = TransposeMode.ToKey, TargetKey = "C/Am" };

        var waiting = PitchPlanner.Plan(score, key, settings, "");
        var chosen = PitchPlanner.Plan(score, key, settings, "G/Em");
        var wrongChoice = PitchPlanner.Plan(score, key, settings, "C/Am");

        Assert.Contains("Key unclear", waiting.NeedsKeyChoice);
        Assert.Equal(5, chosen.Plan.Semitones);
        Assert.Contains("Key unclear", wrongChoice.NeedsKeyChoice);
        Assert.Contains(wrongChoice.Warnings, warning => warning.Contains("not one of this song's keys"));
    }

    [Fact]
    public void Planner_RetunesOnlyMatchingTracks()
    {
        var score = TrackSongs.GuitarBassDrums();
        var settings = new PitchSettings { Retune = RetuneTarget.DropD, RetuneTracks = "Guitars" };

        var planned = PitchPlanner.Plan(score, KeyFinder.Find(score), settings, "");

        Assert.Equal([(0, 0)], planned.Plan.NewTunings.Keys);
        Assert.Equal(DropDSix, planned.Plan.NewTunings[(0, 0)].LowToHigh);
    }

    [Fact]
    public void Scores_StayValidAfterManyChanges()
    {
        var score = TrackSongs.GuitarBassDrums();
        var plan = new PitchPlan
        {
            Semitones = 5,
            NewTunings = new Dictionary<(int, int), NewTuning> { [(1, 0)] = new([26, 33, 38, 43], "Drop D") },
        };

        var changed = ChangeAndCheck(score, plan);

        Assert.Equal(ScoreFacts.CountNotes(score), ScoreFacts.CountNotes(changed));
    }

    // ----- Parts that nobody plays on strings -----

    private const string KeysAndDrums = "\\track \"Guitar\" :4 3.6 r r r | \\track \"Keys\" \\instrument 0 \\staff{tabs} \\tuning E4 B3 G3 D3 A2 E2 :4 24.1 r r r |"
        + " \\staff{tabs} \\tuning G2 D2 A1 E1 :4 0.4 r r r | \\track \"Drums\" \\instrument percussion :4 38 r r r |";

    [Fact]
    public void Transpose_ThePianoStringsGoWithTheSong_EachStaffItsOwn()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . " + KeysAndDrums);
        var settings = new PitchSettings { Mode = TransposeMode.BySemitones, Semitones = 2 };

        var planned = PitchPlanner.Plan(score, KeyFinder.Find(score), settings, "");

        Assert.Equal([(1, 0), (1, 1)], planned.Plan.NewTunings.Keys);
        var changed = ChangeAndCheck(score, planned.Plan);
        var staves = changed.Tracks[1].Staves;
        Assert.Equal([24, 0], staves.Select(staff => (int)staff.Bars[0].Voices[0].Beats[0].Notes[0].Fret));
        Assert.Equal([90, 30], staves.Select(staff => (int)staff.Bars[0].Voices[0].Beats[0].Notes[0].RealValue));
        Assert.Equal([45], Notes(changed).Select(note => (int)note.RealValue));
        Assert.Equal(StandardSix, Tunings.LowToHigh(changed.Tracks[0].Staves[0]));
    }

    [Fact]
    public void Retune_ARuleThatNamesThePiano_IsFollowed()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Keys\" \\instrument 0 \\tuning E4 B3 G3 D3 A2 E2 :4 3.5 r r r |");
        var settings = new PitchSettings { Mode = TransposeMode.BySemitones, Semitones = 2, Retune = RetuneTarget.DropD, RetuneTracks = "Keys" };

        var planned = PitchPlanner.Plan(score, KeyFinder.Find(score), settings, "");

        Assert.Equal(DropDSix, planned.Plan.NewTunings[(0, 0)].LowToHigh);
    }

    // ----- Hidden chord diagrams -----

    private const string GChord = "\\title \"T\" . \\chord \"G\" 3 0 0 0 2 3 :4 3.6{ch \"G\"} r r r |";

    private static Chord OnlyChord(Score score) => score.Tracks[0].Staves[0].Chords!.Select(pair => pair.Value).Single();

    [Fact]
    public void ChordDiagram_HiddenAndItFits_MovesWithItsName()
    {
        var score = TestSongs.FromAlphaTex(GChord);
        OnlyChord(score).ShowDiagram = false;

        var chord = OnlyChord(ChangeAndCheck(score, new PitchPlan { Semitones = 2 }));

        Assert.Equal("A", chord.Name);
        Assert.False(chord.ShowDiagram);
        Assert.Equal([5, 2, 2, 2, 4, 5], chord.Strings.Select(fret => (int)fret));
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void ChordDiagram_ThatNoLongerFits_KeepsNoOldFrets_AndOnlyAShownOneIsSaid(bool isShown, int warningCount)
    {
        var score = TestSongs.FromAlphaTex(GChord);
        OnlyChord(score).ShowDiagram = isShown;

        // The open strings of the shape cannot go a semitone down.
        var warnings = Repitcher.Apply(score, new PitchPlan { Semitones = -1 });

        Assert.Equal(warningCount, warnings.Count);
        var chord = OnlyChord(TestSongs.RoundTrip(score));
        Assert.False(chord.ShowDiagram);
        Assert.DoesNotContain(chord.Strings, fret => fret >= 0);
    }

    // ----- A tuning for each staff -----

    private const string SixAndSeven = "\\title \"T\" . \\track \"Guitar\" \\staff{tabs} \\tuning E4 B3 G3 D3 A2 E2 :4 3.6 r r r |"
        + " \\staff{tabs} \\tuning E4 B3 G3 D3 A2 E2 B1 :4 3.7 r r r |";

    private static List<int[]> StaffTunings(Score score) => score.Tracks[0].Staves.Select(Tunings.LowToHigh).ToList();

    private static PlannedPitch PlanFor(Score score, PitchSettings settings) => PitchPlanner.Plan(score, KeyFinder.Find(score), settings, "");

    [Fact]
    public void Retune_SixAndSevenStrings_GivesEachStaffItsOwnDropD()
    {
        var score = TestSongs.FromAlphaTex(SixAndSeven);

        var planned = PlanFor(score, new PitchSettings { Retune = RetuneTarget.DropD });
        var changed = ChangeAndCheck(score, planned.Plan);

        Assert.Equal([DropDSix, Tunings.TargetFor(RetuneTarget.DropD, 7, false, [])!], StaffTunings(changed));
        Assert.Empty(planned.Warnings);
    }

    [Fact]
    public void Retune_AStaffWithNoMatchingTuning_StaysAsItIs_AndIsNamed()
    {
        var score = TestSongs.FromAlphaTex(SixAndSeven);
        var sevenStrings = StaffTunings(score)[1];

        var planned = PlanFor(score, new PitchSettings { Retune = RetuneTarget.Custom, CustomTuning = "D2 A2 D3 G3 B3 E4" });
        var changed = ChangeAndCheck(score, planned.Plan);

        Assert.Equal([DropDSix, sevenStrings], StaffTunings(changed));
        Assert.StartsWith("Guitar, staff 2 left as it is: your custom tuning has 6 strings", Assert.Single(planned.Warnings));
    }

    [Fact]
    public void Retune_SameFrets_TwoStavesWithDifferentTuningsKeepTheirFrets()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Guitar\" \\staff{tabs} \\tuning E4 B3 G3 D3 A2 E2 :4 3.6 r r r |"
            + " \\staff{tabs} \\tuning D4 A3 F3 C3 G2 D2 :4 5.6 r r r |");
        var before = StaffTunings(score);

        var planned = PlanFor(score, new PitchSettings { Mode = TransposeMode.BySemitones, Semitones = 2, Retune = RetuneTarget.SameFrets });
        var changed = ChangeAndCheck(score, planned.Plan);

        Assert.Equal(before.Select(tuning => tuning.Select(pitch => pitch + 2).ToArray()), StaffTunings(changed));
        Assert.Equal([3, 5], changed.Tracks[0].Staves.Select(staff => (int)staff.Bars[0].Voices[0].Beats[0].Notes[0].Fret));
    }

    // ----- A tuning an octave low (SS-QB6-C03-C01) -----

    // A guitar sound on strings that are an octave below a guitar in Drop D.
    private const string OctaveLow = "\\title \"T\" . \\instrument 30 \\tuning E3 B2 G2 D2 A1 D1 :4 0.6 3.5 5.4 r |";

    private static string Pitched(IEnumerable<int> lowToHigh) => string.Join(" ", lowToHigh);

    [Theory]
    [InlineData(RetuneTarget.DropD, "26 33 38 43 47 52")]
    [InlineData(RetuneTarget.DropC, "24 31 36 41 45 50")]
    [InlineData(RetuneTarget.EbStandard, "27 32 37 42 46 51")]
    public void Retune_ATrackAnOctaveLow_StaysInItsOctave(RetuneTarget target, string expected)
    {
        var planned = PlanFor(TestSongs.FromAlphaTex(OctaveLow), new PitchSettings { Retune = target });

        Assert.Equal(expected, Pitched(planned.Plan.NewTunings[(0, 0)].LowToHigh));
    }

    [Theory]
    [InlineData("\\tuning E4 B3 G3 D3 A2 E2", "40 45 50 55 59 64", "Standard")]
    [InlineData("\\tuning B3 F#3 D3 A2 E2 B1", "40 45 50 55 59 64", "B standard")]
    [InlineData("\\tuning E4 B3 G3 D3 A2 E2 B1", "35 40 45 50 55 59 64", "Standard")]
    [InlineData("\\instrument 33 \\tuning G2 D2 A1 E1", "28 33 38 43", "Standard")]
    public void Retune_ToStandard_KeepsTheOctaveAndTheNamesOfUsualTunings(string tuning, string expected, string oldName)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . {tuning} :4 0.1 r r r |");
        var track = score.Tracks[0];

        Assert.Equal(oldName, Tunings.NameOf(Tunings.LowToHigh(track.Staves[0]), Tunings.IsBass(track)));
        Assert.Equal(expected, Pitched(PlanFor(score, new PitchSettings { Retune = RetuneTarget.Standard }).Plan.NewTunings[(0, 0)].LowToHigh));
    }

    [Fact]
    public void TheTuningWindow_GivesANamedTuningInTheOctaveOfTheTrack()
    {
        var window = new TuningWindowState(TestSongs.FromAlphaTex(OctaveLow), 0);

        Assert.True(window.ChooseNamed("Standard"));
        Assert.Equal("28 33 38 43 47 52", Pitched(window.Pitches));
        Assert.True(window.ChooseNamed("Drop D"));
        Assert.Equal("26 33 38 43 47 52", Pitched(window.Pitches));
    }

    [Fact]
    public void Retune_FourLowStringsWithAGuitarSound_AreABass()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\instrument 25 \\tuning G2 D2 A1 E1 :4 0.4 r r r |");

        var planned = PlanFor(score, new PitchSettings { Retune = RetuneTarget.DropD });

        Assert.Equal("26 33 38 43", Pitched(planned.Plan.NewTunings[(0, 0)].LowToHigh));
    }
}
