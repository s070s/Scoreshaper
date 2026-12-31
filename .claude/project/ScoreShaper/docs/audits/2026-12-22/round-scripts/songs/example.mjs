// how to walk all songs from the cache: the five drum songs with the most notes, and the highest note of each format
import { readIndex, walkSongs, eachNote } from './song-reader.mjs';
const drumSongs = readIndex().songs.filter(entry => entry.drumTracks > 0).sort((a, b) => b.notes - a.notes); // the index alone, no song is opened
console.log(drumSongs.slice(0, 5).map(entry => `place ${entry.place} (${entry.format}): ${entry.notes} notes in ${entry.bars} bars`).join('\n'));
const highest = {};
for (const { entry, song } of walkSongs(entry => entry.bars > 0)) // opens one song after the other
  for (const { note, bar, track } of eachNote(song))
    if (!track.drums && note.pitch > (highest[entry.format]?.pitch ?? 0)) highest[entry.format] = { pitch: note.pitch, place: entry.place, bar: bar + 1 };
console.table(highest);
