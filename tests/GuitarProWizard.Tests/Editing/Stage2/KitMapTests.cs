using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The kit map data (E2-0187..E2-0199): pieces with name, number, staff line and head; a clash is refused naming both; a saved .gp keeps them; a MIDI save uses the numbers.</summary>
[Collection(AlphaTabCollection.Name)]
public class KitMapTests
{
    private const string Song = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 42 38 42 | 46 56 r r |";
    private const int Kick = 36;
    private const int Snare = 38;
    private const int ClosedHiHat = 42;
    private const int OpenHiHat = 46;
    private const int Cowbell = 56;
    private const int SpareSound = 80;

    private static Score Open() => TestSongs.FromAlphaTex(Song);

    private static Track DrumsOf(Score score) => score.Tracks[0];

    private static void Applied(Score score, IReadOnlyList<KitPiece> pieces)
    {
        var result = new SetKitMapCommand(0, pieces).Apply(score);
        Assert.True(result.Success, result.Message);
    }

    private static KitPiece Piece(Score score, int sound) => KitMap.Read(DrumsOf(score)).Single(piece => piece.Sound == sound);

    private static IReadOnlyList<KitPiece> Replace(Score score, int sound, Func<KitPiece, KitPiece> change) =>
        [.. KitMap.Read(DrumsOf(score)).Select(piece => piece.Sound == sound ? change(piece) : piece)];

    [Fact]
    public void ThePieces_AreTheDrumListWithWordsNumberLineAndHead()
    {
        var score = Open();

        var hat = Piece(score, ClosedHiHat);

        Assert.Equal("Closed hi-hat", hat.Name);
        Assert.Equal(KitHead.X, hat.Head);
        Assert.InRange(hat.StaffLine, 0, KitMap.HighestStaffLine);
        Assert.Equal(KitHead.Normal, Piece(score, Snare).Head);
    }

    [Fact]
    public void TheGeneralMidiMap_IsNotes35To81()
    {
        Assert.Equal(47, KitMap.GeneralMidi.Count);
        Assert.Equal(new DrumPiece("Acoustic bass drum", 35), KitMap.GeneralMidi[0]);
        Assert.Equal(81, KitMap.GeneralMidi[^1].Sound);
    }

    [Fact]
    public void TheStandardKit_HasThe18Pieces_AndKeepsTheHitsOfTheSong()
    {
        var score = Open();

        var standard = KitMap.Standard(DrumsOf(score));

        Assert.Equal(18, standard.Count);
        Assert.Equal(EuclidTool.DrumSounds.Select(entry => entry.Sound), standard.Select(piece => piece.Sound));
        Applied(score, standard);
        Assert.Equal(18, DrumsOf(score).PercussionArticulations.Count);
        Assert.Equal([Kick, ClosedHiHat, Snare, ClosedHiHat], ScoreHits(score));
    }

    private static List<int> ScoreHits(Score score) =>
        [.. DrumsOf(score).Staves[0].Bars[0].Voices[0].Beats.Select(beat => MusicReader.SoundingPitch(beat.Notes[0]))];

    [Fact]
    public void TwoPiecesOnOneNumber_AreRefused_NamingBoth()
    {
        var score = Open();
        var pieces = Replace(score, OpenHiHat, piece => piece with { Sound = Snare });

        var result = new SetKitMapCommand(0, pieces).Apply(score);

        Assert.False(result.Success);
        Assert.Contains("Open hi-hat", result.Message);
        Assert.Contains("Snare", result.Message);
        Assert.Contains($"{Snare}", result.Message);
    }

    [Fact]
    public void ALineOutsideTheStaff_IsRefused()
    {
        var score = Open();

        Assert.False(new SetKitMapCommand(0, Replace(score, Snare, piece => piece with { StaffLine = KitMap.HighestStaffLine + 1 })).Apply(score).Success);
    }

    [Fact]
    public void ADrumWithHits_CannotBeLeftOut_AndTheRefusalNamesTheCount()
    {
        var score = Open();
        var withoutHat = KitMap.Read(DrumsOf(score)).Where(piece => piece.Sound != ClosedHiHat).ToList();

        var result = new SetKitMapCommand(0, withoutHat).Apply(score);

        Assert.False(result.Success);
        Assert.Contains("2 hits", result.Message);
        Assert.Contains("Closed hi-hat", result.Message);
    }

    [Fact]
    public void NamesHeadsLinesAndNumbers_SurviveASaveAsGuitarProAndAReopen()
    {
        var score = Open();
        var pieces = Replace(score, Snare, piece => piece with { Name = "Rimmy", Head = KitHead.CircledX, StaffLine = 5 });
        pieces = [.. pieces.Select(piece => piece.Sound == Cowbell ? piece with { Sound = SpareSound, Head = KitHead.Triangle, Name = "Bell" } : piece)];
        Applied(score, pieces);

        var reopened = TestSongs.RoundTrip(score);

        var snare = Piece(reopened, Snare);
        Assert.Equal(("Rimmy", KitHead.CircledX, 5), (snare.Name, snare.Head, snare.StaffLine));
        var bell = Piece(reopened, SpareSound);
        Assert.Equal(("Bell", KitHead.Triangle), (bell.Name, bell.Head));
        Assert.Equal(ScoreHits(score), ScoreHits(reopened));
    }

    [Fact]
    public void AMidiSave_WritesTheKitNumbers_OnChannel10()
    {
        var score = Open();
        var pieces = Replace(score, Snare, piece => piece with { Sound = SpareSound });
        Applied(score, pieces);

        using var stream = new MemoryStream(MidiWriter.ToBytes(score, out _));
        var keys = MidiFile.Read(stream).GetTrackChunks().SelectMany(chunk => chunk.Events).OfType<NoteOnEvent>().Where(on => on.Channel == 9).Select(on => (int)on.NoteNumber).ToList();

        Assert.Contains(SpareSound, keys);
        Assert.DoesNotContain(Snare, keys);
    }

    [Fact]
    public void ASoundOutsideTheGeneralMidiMap_IsNamedDrumN()
    {
        var score = Open();
        var pieces = KitMap.Read(DrumsOf(score)).Append(new KitPiece("Drum 90", 90, 3, KitHead.Normal)).ToList();
        pieces[^1] = pieces[^1] with { Name = "Drum 90" };

        Applied(score, pieces);

        Assert.Equal("Drum 90", KitMap.NameOf(DrumsOf(score).PercussionArticulations[^1]));
    }


    [Fact]
    public void ASnareMovedTo40_KeepsItsNameAndButton_ThroughASave()
    {
        const int ElectricSnare = 40;
        var score = Open();
        Applied(score, Replace(score, Snare, piece => piece with { Sound = ElectricSnare }));
        using var folder = new TempFolder("snare40");
        string path = Path.Combine(folder.Path, "snare.gp");
        File.WriteAllBytes(path, GuitarProWizard.Core.Export.GuitarProWriter.ToBytes(score));
        var reopened = GuitarProWizard.Core.Loading.ScoreReader.LoadFile(path);

        foreach (var song in new[] { score, reopened })
        {
            Assert.Contains(new DrumPiece("Snare", ElectricSnare), DrumKit.PiecesOf(DrumsOf(song).Staves[0]));
        }

        var before = KitMap.Read(DrumsOf(score)).Single(piece => piece.Name == "Snare");
        Assert.Equal(ElectricSnare, before.Sound);
    }

    [Fact]
    public void TheDrumsOfThePane_FollowARenamedAndAnAddedDrum_AndGoBackOnUndo()
    {
        var score = Open();
        var drums = DrumsOf(score).Staves[0];
        var usual = DrumKit.PiecesOf(drums);
        IReadOnlyList<KitPiece>[] changes =
        [
            Replace(score, Cowbell, piece => piece with { Name = "Big bell" }),
            [.. KitMap.Read(DrumsOf(score)), new KitPiece("Gong", 90, 3, KitHead.Normal)],
        ];

        foreach (var pieces in changes)
        {
            var command = new SetKitMapCommand(0, pieces);
            var result = command.Apply(score);
            Assert.True(result.Success, result.Message);
            Assert.False(usual.SequenceEqual(DrumKit.PiecesOf(drums)));
            command.Undo(score);
            Assert.Equal(usual, DrumKit.PiecesOf(drums));
        }
    }

    [Fact]
    public void ADrumListWhoseNumbersAreTheIds_ShowsNoBuiltInDrumAsAnExtraPiece()
    {
        var screen = KitMapWindowTests.OpenNewDrums();
        var track = screen.Score.Tracks[1];
        int before = DrumKit.PiecesOf(track.Staves[0]).Count;
        foreach (var drum in track.PercussionArticulations.ToList())
        {
            int place = track.PercussionArticulations.ToList().IndexOf(drum);
            track.PercussionArticulations[place] = new InstrumentArticulation
            {
                Id = drum.Id,
                ElementType = drum.ElementType,
                OutputMidiNumber = drum.Id,
                StaffLine = drum.StaffLine,
            };
        }

        Assert.True(DrumKit.PiecesOf(track.Staves[0]).Count <= before);
        Assert.DoesNotContain(track.PercussionArticulations, KitMap.IsTypedName);
    }
}
