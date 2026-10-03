using AlphaTab;
using AlphaTab.Importer;
using AlphaTab.Exporter;
using AlphaTab.Midi;
using AlphaTab.Model;

var settings = new Settings();
var files = Directory.GetFiles(args[0], "*.*", SearchOption.AllDirectories).Take(int.Parse(args[1])).ToArray();
int ok = 0, failed = 0;
var watch = System.Diagnostics.Stopwatch.StartNew();
Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = 6 }, file =>
{
    try
    {
        var score = ScoreLoader.LoadScoreFromBytes(File.ReadAllBytes(file), settings);
        Interlocked.Increment(ref ok);
    }
    catch (Exception ex)
    {
        Interlocked.Increment(ref failed);
        Console.WriteLine($"FAIL {Path.GetFileName(file)}: {ex.GetType().Name} {ex.Message}");
    }
});
Console.WriteLine($"ok={ok} failed={failed} ms={watch.ElapsedMilliseconds}");

var source = ScoreLoader.LoadScoreFromBytes(File.ReadAllBytes(files[0]), settings);
var part = new Score();
part.Title = source.Title;
part.Artist = source.Artist;
foreach (var track in source.Tracks)
{
    var newTrack = new Track();
    newTrack.Name = track.Name;
    newTrack.PlaybackInfo = track.PlaybackInfo;
    foreach (var staff in track.Staves)
    {
        var newStaff = new Staff();
        newStaff.StringTuning = staff.StringTuning; newStaff.Capo = staff.Capo; newStaff.ShowTablature = staff.ShowTablature; newStaff.ShowStandardNotation = staff.ShowStandardNotation;
        newStaff.IsPercussion = staff.IsPercussion;
        newTrack.AddStaff(newStaff);
    }
    part.AddTrack(newTrack);
}
for (int barIndex = 0; barIndex < 4; barIndex++)
{
    var masterBar = source.MasterBars[barIndex];
    masterBar.PreviousMasterBar = null;
    masterBar.NextMasterBar = null;
    part.AddMasterBar(masterBar);
    for (int t = 0; t < source.Tracks.Count; t++)
    {
        for (int s = 0; s < source.Tracks[t].Staves.Count; s++)
        {
            var bar = source.Tracks[t].Staves[s].Bars[barIndex];
            bar.PreviousBar = null;
            bar.NextBar = null;
            part.Tracks[t].Staves[s].AddBar(bar);
        }
    }
}
part.Finish(settings);
var gp = new Gp7Exporter().Export(part, settings);
var midiFile = new MidiFile(); midiFile.Format = MidiFileFormat.MultiTrack;
var handler = new AlphaSynthMidiFileHandler(midiFile, true);
var generator = new MidiFileGenerator(part, settings, handler);
generator.Generate();
var midi = midiFile.ToBinary();
Console.WriteLine($"gp type={gp.GetType().FullName} midi type={midi.GetType().FullName}");
static byte[] ToBytes(AlphaTab.Core.EcmaScript.Uint8Array array)
{
    var bytes = new byte[(int)array.Length];
    Array.Copy(array.Buffer.Raw, (int)array.ByteOffset, bytes, 0, bytes.Length);
    return bytes;
}
var gpBytes = ToBytes(gp); var midiBytes = ToBytes(midi);
File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "spike.gp"), gpBytes);
var reopened = ScoreLoader.LoadScoreFromBytes(gpBytes, settings);
Console.WriteLine($"reopened bars={reopened.MasterBars.Count} tracks={reopened.Tracks.Count} midiHeader={System.Text.Encoding.ASCII.GetString(midiBytes,0,4)} midiLen={midiBytes.Length} srcBars={source.MasterBars.Count}");
var tex = new AlphaTexImporter(); tex.InitFromString("\\title \"T\" . :4 0.6 2.6 3.6 0.6 | 0.6.2 0.6.2 |", settings); var texScore = tex.ReadScore();
Console.WriteLine($"tex bars={texScore.MasterBars.Count} beats={texScore.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Count} realValue={texScore.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].RealValue}");
