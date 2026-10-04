namespace GuitarProWizard.Core.Settings;

public enum SplitMethod { WholeSong, EveryNBars, BySections, ByRepeats, EqualParts, ByEmptyBars, EveryNBeats }

public enum CompareMode { NotesAndRhythm, Exact }

/// <summary>RepeatedParts: only whole parts that sound like an earlier part are dropped; nothing is cut out of a part.</summary>
public enum DuplicateRemovalMode { Off, InWholeSong, AfterSplitting, Both, RepeatedParts }

public enum KeepWhichCopies { First, Last }

public enum AnalysisTracksMode { OutputTracks, AllTracks, TrackRule }

public enum OutputFilesMode { AllTogether, OnePerTrack, OnePerFamily }

public enum OutputFormat { GuitarProAndMidi, GuitarPro, Midi }

public enum ExistingFileMode { Skip, Overwrite, AddNumber }

public enum TrackOperationKind { Remove, KeepOnly, Duplicate, Rename, Reorder, Merge, SplitByPitch }

public enum OperationTiming { BeforeSplit, AfterSplit }
