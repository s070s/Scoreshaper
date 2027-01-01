using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Settings;

/// <summary>
/// The "Result:" sentence at the top of each settings page: what the settings of that page will do to a song, in plain
/// words and from the saved values only, so it follows every change at once. The window writes "Result:" in bold before it.
/// </summary>
public static class ResultSentences
{
    /// <summary>"Every N bars" asks for parts shorter than "Shortest part". The verb belongs to "Parts", also for 1 bar.</summary>
    public static string PartsShorterThanShortest(int barsPerPart, int shortestPart) =>
        $"Parts of {barsPerPart} {(barsPerPart == 1 ? "bar" : "bars")} are shorter than the shortest part ({shortestPart} bars).";

    public static string Songs(InputSettings input, LibrarySettings library)
    {
        string kinds = NoSongsNotice.KindsText(input);
        if (kinds.Length == 0)
        {
            return "no file type is ticked, so no song is read.";
        }

        string where = input.IncludeSubfolders ? "in the songs folder and the folders inside it" : "in the songs folder only";
        string sentence = $"{kinds} songs {where} are read. A run only reads them.";
        return library.ExactCopies == CopyMode.RecycleBin ? $"{sentence} Exact copies go to the Recycle Bin after asking." : sentence;
    }

    /// <summary>What the backup interval does; the Demo Editor never saves, so it keeps no copies.</summary>
    public static string Backups(OutputSettings output, bool isDemo)
    {
        if (isDemo)
        {
            return "The Demo Editor does not save, so it keeps no backup copies.";
        }

        return $"A song you changed in the Editor and have not saved is copied every {Count(output.BackupMinutes, "minute")}; the last {EditorBackups.KeepPerSong} copies are kept until you save or close it.";
    }

    /// <summary>The Result line of the pages about the song files while none are written.</summary>
    public const string NoSongFiles = "not used while Save as is Catalogue only (Output page); no song files are written.";

    /// <summary>The sentence of a page about the song files, or that there are none.</summary>
    public static string ForSongFiles(OutputFormat format, string sentence) => SettingRules.WritesSongFiles(format) ? sentence : NoSongFiles;

    public static string Split(SplitSettings split)
    {
        string cut = split.Method switch
        {
            SplitMethod.WholeSong => "every song stays in one part.",
            SplitMethod.EveryNBars => $"every song is cut into parts of {Count(split.BarsPerPart, "bar")}.",
            SplitMethod.EveryNBeats => $"bars are cut into pieces of {Count(split.BeatsPerPart, "beat")}; beats left over stay with the piece before them.",
            SplitMethod.BySections => "every song is cut where a section starts (verse, chorus ...).",
            SplitMethod.ByRepeats => "every stretch between repeat signs becomes a part.",
            SplitMethod.EqualParts => $"every song is cut into {Count(split.NumberOfParts, "part")} of about the same length.",
            SplitMethod.ByEmptyBars when split.EmptyBarsInRow == 1 => "every song is cut at every empty bar; the empty bars are left out.",
            SplitMethod.ByEmptyBars => $"every song is cut where {Count(split.EmptyBarsInRow, "empty bar")} come in a row; the empty bars are left out.",
            _ => "",
        };

        bool shortPartsJoin = split.Method is not (SplitMethod.WholeSong or SplitMethod.EveryNBeats)
            && split.MinimumBarsPerPart > 1
            && !(split.Method == SplitMethod.EveryNBars && split.BarsPerPart <= split.MinimumBarsPerPart);
        var sentences = new List<string> { cut };
        string exception = split.AllowShorterLastPart ? ", except the last part" : "";
        AddIf(sentences, shortPartsJoin, $"A part shorter than {Count(split.MinimumBarsPerPart, "bar")} joins the part before it{exception}.");
        AddSplitChanges(sentences, split);
        return string.Join(" ", sentences);
    }

    /// <summary>One clause for each further rule that is changed from its usual value and used by the chosen method.</summary>
    private static void AddSplitChanges(List<string> sentences, SplitSettings split)
    {
        bool usesSections = SectionRules.MethodUsesSections(split.Method);
        AddIf(sentences, usesSections && !split.UseSectionMarkers, "Section markers are not used.");
        AddIf(sentences, usesSections && !split.FindSectionsFromMusic, "Sections are not looked for in the music.");
        AddIf(sentences, !split.LeaveOutEmptyBars, "Empty bars at the start and end are kept.");
        AddIf(sentences, split.LeaveOutSilentParts, "Parts in which nothing plays are left out.");
        AddIf(sentences, split.WriteOutRepeats, "Repeats are written out.");
        bool hasOwnLongest = split.MaximumBarsPerPart != new SplitSettings().MaximumBarsPerPart;
        AddIf(sentences, SettingRules.UsesLongestPart(split.Method) && hasOwnLongest, $"No part is longer than {Count(split.MaximumBarsPerPart, "bar")}.");
        AddIf(sentences, SettingRules.UsesPartRules(split.Method) && !split.WriteOutRepeats && !split.KeepRepeatBlocksWhole, "Cuts may fall between repeat signs.");
    }

    /// <summary>The one-line meaning of each Remove choice, shown under the choice.</summary>
    public static string RemoveMeaning(DuplicateRemovalMode mode, bool cutInBeats = false) => mode switch
    {
        DuplicateRemovalMode.Off => "Nothing is left out.",
        DuplicateRemovalMode.InWholeSong => $"{(cutInBeats ? "Pieces" : "Bars")} that repeat earlier music are left out before the song is cut.",
        DuplicateRemovalMode.RepeatedParts => "A part with the same music as another part is written only once; nothing is cut out of a part.",
        DuplicateRemovalMode.AfterSplitting => "Repeats are left out after the song is cut: inside each part, and a part with the same music as another part is written only once.",
        _ => $"Repeated {(cutInBeats ? "pieces" : "bars")} are left out before cutting, and a part with the same music as another part is written only once.",
    };

    private const string AcrossSongsSentence = "A part with the same music as a part of another song is not written.";

    public static string Duplicates(WizardSettings settings)
    {
        var sentences = new List<string> { RepeatsRule(settings) };
        AddMatchChanges(sentences, settings);
        return string.Join(" ", sentences);
    }

    /// <summary>One clause for each changed rule of what counts as the same, only while something is compared.</summary>
    private static void AddMatchChanges(List<string> sentences, WizardSettings settings)
    {
        var match = settings.Match;
        var usual = new MatchSettings();
        bool leavesOutRepeats = settings.Duplicates.Mode != DuplicateRemovalMode.Off;
        bool compares = leavesOutRepeats || settings.Duplicates.AcrossSongs;
        AddIf(sentences, compares && match.Compare == CompareMode.Exact, "Playing techniques and dynamics must match too.");
        AddIf(sentences, compares && match.TransposedCopiesMatch, "Music moved to another pitch counts as the same.");
        AddIf(sentences, compares && match.OctaveCopiesMatch && !match.TransposedCopiesMatch, "Music moved by whole octaves counts as the same.");
        AddIf(sentences, leavesOutRepeats && match.SimilarityPercent != usual.SimilarityPercent, $"{(CutsInBeats(settings) ? "Pieces" : "Bars")} that are {match.SimilarityPercent}% alike count as the same.");
        bool matchesBlocks = leavesOutRepeats && settings.Duplicates.Mode != DuplicateRemovalMode.RepeatedParts;
        AddIf(sentences, matchesBlocks && match.MaximumPatternBars != usual.MaximumPatternBars, $"A repeat is at most {Count(match.MaximumPatternBars, RepeatUnit(settings))} long.");
    }

    private static bool CutsInBeats(WizardSettings settings) => settings.Split.Method == SplitMethod.EveryNBeats;

    /// <summary>What a repeat is counted in: with Every N beats the song is compared piece by piece.</summary>
    private static string RepeatUnit(WizardSettings settings) => CutsInBeats(settings) ? "piece" : "bar";

    private static string RepeatsRule(WizardSettings settings)
    {
        var duplicates = settings.Duplicates;
        if (duplicates.Mode == DuplicateRemovalMode.Off)
        {
            // Also across songs runs whatever Remove says, so "nothing is left out" would not be true with it on.
            return duplicates.AcrossSongs
                ? $"repeated music inside a song stays in. {AcrossSongsSentence}"
                : "repeated music stays in; nothing is left out.";
        }

        string which = duplicates.Keep == KeepWhichCopies.First ? "first" : "last";
        string kept = duplicates.CopiesToKeep == 1 ? $"the {which} one" : $"the {which} {duplicates.CopiesToKeep}";
        string meaning = RemoveMeaning(duplicates.Mode, CutsInBeats(settings));
        // After "Result:" every page goes on in lower case.
        string sentence = $"{char.ToLowerInvariant(meaning[0])}{meaning[1..^1]}. Of each repeat, {kept} {(duplicates.CopiesToKeep == 1 ? "stays" : "stay")} in.";
        // Parts are compared as a whole by Repeated parts, so the length of a repeated block does not matter there.
        bool matchesBlocks = duplicates.Mode != DuplicateRemovalMode.RepeatedParts;
        sentence = matchesBlocks ? $"{sentence} Blocks of {Count(settings.Match.MinimumPatternBars, RepeatUnit(settings))} or more count as repeats." : sentence;
        return duplicates.AcrossSongs ? $"{sentence} {AcrossSongsSentence}" : sentence;
    }

    public static string Tracks(TrackSettings tracks)
    {
        string rule = tracks.KeepTracks.Trim();
        bool keepsAll = rule.Length == 0 || rule.Equals("All", StringComparison.OrdinalIgnoreCase);
        string files = tracks.OutputFiles switch
        {
            OutputFilesMode.OnePerTrack => ", one file per track",
            OutputFilesMode.OnePerFamily => ", one file per family",
            _ => "",
        };
        string kept = keepsAll ? $"every track goes into the new files{files}." : $"only {rule} go into the new files{files}.";
        int changes = tracks.Operations.Count;
        string follow = changes == 1 ? "1 track change follows" : $"{changes} track changes follow";
        var sentences = new List<string> { kept };
        AddIf(sentences, changes > 0, $"{follow} in the order shown.");
        AddIf(sentences, tracks.AnalysisMode == AnalysisTracksMode.AllTracks, "Repeats are looked for in all tracks.");
        string analysisRule = tracks.AnalysisRule.Trim();
        AddIf(sentences, tracks.AnalysisMode == AnalysisTracksMode.TrackRule && analysisRule.Length > 0, $"Repeats are looked for in {analysisRule} only.");
        return string.Join(" ", sentences);
    }

    public static string Pitch(PitchSettings pitch, PracticeSettings practice)
    {
        var parts = new List<string>();
        if (pitch.Mode == TransposeMode.BySemitones)
        {
            parts.Add($"every song moves {Math.Abs(pitch.Semitones)} {(Math.Abs(pitch.Semitones) == 1 ? "semitone" : "semitones")} {(pitch.Semitones < 0 ? "down" : "up")}");
        }
        else if (pitch.Mode == TransposeMode.ToKey)
        {
            parts.Add($"every song moves to {KeyPick.Parse(pitch.TargetKey)?.Text ?? pitch.TargetKey}");
        }

        string retune = RetuneText(pitch.Retune);
        if (pitch.Retune == RetuneTarget.SameFrets)
        {
            parts.Add("the strings move with the notes, so every fret stays");
        }
        else if (retune.Length > 0)
        {
            parts.Add(RetuneTracksText(pitch.RetuneTracks, retune));
        }

        string pitchSentence = parts.Count == 0 ? "the notes and the tuning stay as they are." : string.Join(" and ", parts) + ".";
        if (!PracticeSpeeds.TryParse(practice.Speeds, out List<int> speeds, out _) || speeds.All(speed => speed == PracticeSpeeds.FullSpeed))
        {
            return pitchSentence;
        }

        string files = $"Files are made at {string.Join(", ", speeds)}% of the tempo";
        files = speeds.Contains(PracticeSpeeds.FullSpeed) ? files : $"{files} (no normal-speed files)";
        files = practice.SpeedUpFile && speeds.Count > 1 ? $"{files} and one speed-up file per part" : files;
        return $"{pitchSentence} {files}.";
    }

    private static string RetuneTracksText(string rule, string target)
    {
        string trimmed = rule.Trim();
        bool allTracks = trimmed.Length == 0 || trimmed.Equals("All", StringComparison.OrdinalIgnoreCase);
        return allTracks ? $"every track is retuned to {target}" : $"the tracks {trimmed} are retuned to {target}";
    }

    public static string Notation(KeepSettings allSwitches, SheetSettings sheets, OutputFormat format)
    {
        KeepSettings keep = SettingRules.KeptIn(allSwitches, format, sheets.MakeSheets);
        var kept = new List<string>();
        AddIf(kept, keep.Lyrics, "lyrics");
        AddIf(kept, keep.ChordNames, "chords");
        AddIf(kept, keep.SectionMarkers, "section markers");
        AddIf(kept, keep.Texts, "texts");
        AddIf(kept, keep.Dynamics, "dynamics");
        AddIf(kept, keep.PlayingTechniques, "playing techniques");
        string keeps = kept.Count == 0
            ? "the new files keep the notes only."
            : $"the new files keep the notes and {Counts.Listed(kept)}.";
        string pdf = sheets.MakeSheets && SettingRules.WritesSongFiles(format) ? "PDF sheets are made." : "No PDF sheets are made.";
        return $"{keeps} {pdf}";
    }

    public static string Output(OutputSettings output, SheetSettings sheets, TrackSettings tracks)
    {
        if (output.Format == OutputFormat.CatalogOnly)
        {
            return "no song files are written; only the catalogue is made.";
        }

        string files = output.Format switch
        {
            OutputFormat.GuitarProAndMidi => "Guitar Pro and MIDI files",
            OutputFormat.GuitarPro => "Guitar Pro files",
            OutputFormat.MusicXml => "MusicXML files",
            OutputFormat.TextTab => "text tab files (.txt)",
            _ => "MIDI files",
        };
        string pdfs = !sheets.MakeSheets ? ""
            : sheets.OnePdfPerSong ? ", each part with a PDF sheet and one PDF per song" : ", each part with a PDF sheet";
        return $"the new files are {files}{pdfs}, {FoldersText(output, tracks)}. If a file is already there: {IfExists(output.IfFileExists)}.";
    }

    /// <summary>The folders a new file goes in, from the same switches as the batch's output folder (instrument, the input's subfolders, song, track).</summary>
    private static string FoldersText(OutputSettings output, TrackSettings tracks)
    {
        var levels = new List<string>();
        AddIf(levels, output.FolderPerInstrument, "per family");
        AddIf(levels, output.FolderPerSong, "per song");
        AddIf(levels, output.FolderPerTrack && tracks.OutputFiles != OutputFilesMode.AllTogether, "per track");
        return levels.Count == 0
            ? "all in the save folder, in the same subfolders as in the songs folder"
            : $"in a folder {string.Join(", then ", levels)}";
    }

    public static string Library(LibrarySettings library, OutputFormat format = OutputFormat.GuitarProAndMidi)
    {
        var filters = new SongFilter(library);
        var copies = library.ExactCopies switch
        {
            CopyMode.Skip => "Exact copies are processed once.",
            CopyMode.RecycleBin => "Exact copies are moved to the Recycle Bin after asking.",
            _ => "",
        };
        string songs = filters.IsActive ? "only songs that match the filters are processed." : "every song is processed.";
        string sameMusic = library.SkipSameMusic ? "A song with the same music as an earlier one is skipped." : "";
        string catalog = SettingRules.WantsCatalog(library.WriteCatalog, format) ? "A catalogue of all songs is written to _reports." : "";
        return string.Join(" ", new[] { songs, copies, sameMusic, catalog }.Where(sentence => sentence.Length > 0));
    }

    /// <summary>What the Look page does now; Windows' own dark or light setting and animation setting are given, so the sentence can say what "follows Windows" means today.</summary>
    public static string Look(LookSettings look, bool windowsIsDark, bool windowsAnimates, bool highContrast = false)
    {
        string theme = look.Theme switch
        {
            LookTheme.Light => "the window is always light.",
            LookTheme.Dark => "the window is always dark.",
            _ => $"the window follows Windows: {(windowsIsDark ? "dark" : "light")} now, {(windowsIsDark ? "light" : "dark")} when Windows switches.",
        };
        string colour = look.MainColour == LookColour.Windows || highContrast
            ? "Buttons, the play line and selected notes use your Windows colour."
            : "Buttons, the play line and selected notes are ScoreShaper blue.";
        string motion = LookChoices.AnimationsAreOn(look.Motion, windowsAnimates)
            ? "Notices fade in."
            : look.Motion == LookMotion.Off ? "Nothing moves." : "Nothing moves, because Windows has animations off.";
        if (highContrast)
        {
            theme = "High contrast is on, so Windows' colours are used.";
            colour = "";
        }

        return $"{theme} {colour} {motion} Changes show at once.".Replace("  ", " ", StringComparison.Ordinal);
    }

    private static string IfExists(ExistingFileMode mode) => mode switch
    {
        ExistingFileMode.Overwrite => "it is replaced",
        ExistingFileMode.AddNumber => "a number is added to the new name",
        _ => "it is skipped",
    };

    private static string RetuneText(RetuneTarget target) => target switch
    {
        RetuneTarget.Standard => "Standard",
        RetuneTarget.EbStandard => "Eb standard",
        RetuneTarget.DStandard => "D standard",
        RetuneTarget.DropD => "Drop D",
        RetuneTarget.DropCSharp => "Drop C#",
        RetuneTarget.DropC => "Drop C",
        RetuneTarget.Custom => "your own tuning",
        RetuneTarget.SameFrets => "the same frets",
        _ => "",
    };

    private static void AddIf(List<string> list, bool condition, string text)
    {
        if (condition)
        {
            list.Add(text);
        }
    }

    private static string Count(int number, string unit) => Counts.Of(number, unit);
}
