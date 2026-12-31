// Checks SCRIPT.md: scene times, caption length and reading time, banned words, song files, feature coverage.
// Run: node media-pipeline/check-script.mjs
import { existsSync, readFileSync } from 'node:fs';
import { homedir } from 'node:os';
import { join } from 'node:path';

const MAX_CAPTION_LENGTH = 60;
const MIN_CAPTION_SECONDS = 2.5;
const MAX_CHARACTERS_PER_SECOND = 15;
const FEATURE_COUNT = 40;
const BANNED = /\b(every|effortless(ly)?|powerful|seamless(ly)?|simply|easily|new)\b|[?!:–—→]|not just/i;
const SONG_FOLDER = join(homedir(), 'Desktop', 'Metal');

// Limits per kind of video; the letter is the one used in the headings and in the feature table.
const KINDS = {
  P: { name: 'presentation', count: 1, minSeconds: 240, maxSeconds: 300, minSilentSeconds: 60, maxCaptions: Infinity },
  H: { name: 'how-to', count: 12, minSeconds: 30, maxSeconds: 48, minSilentSeconds: 6, maxCaptions: Infinity },
  S: { name: 'short', count: 20, minSeconds: 12, maxSeconds: 16, minSilentSeconds: 0, maxCaptions: 2 },
};

const script = readFileSync(new URL('./SCRIPT.md', import.meta.url), 'utf8');
const problems = [];

const toSeconds = (time) => {
  const [minutes, seconds] = time.split(':').map(Number);
  return minutes * 60 + seconds;
};

const readVideos = () => {
  const videos = [];
  let current = null;
  for (const line of script.split(/\r?\n/)) {
    const heading = line.match(/^### ([HS]) (\d+)\. /);
    if (line.startsWith('## The presentation')) current = { id: 'P', kind: 'P', scenes: [] };
    else if (heading) current = { id: `${heading[1]} ${heading[2]}`, kind: heading[1], scenes: [] };
    else if (line.startsWith('## ')) current = null;
    if (current && !videos.includes(current)) videos.push(current);

    const scene = line.match(/^\| (\d+:\d\d) \| (\d+:\d\d) \| (.+?) \| (.+?) \| (.+?) \|$/);
    if (!scene) continue;
    if (!current) {
      problems.push(`scene at ${scene[1]} belongs to no video`);
      continue;
    }
    const caption = scene[4] === '-' ? null : scene[4];
    current.scenes.push({ from: toSeconds(scene[1]), to: toSeconds(scene[2]), caption, sound: scene[5] });
  }
  return videos;
};

const checkCaption = (label, caption, duration) => {
  if (caption.length > MAX_CAPTION_LENGTH) problems.push(`${label}: caption has ${caption.length} characters`);
  if (duration < MIN_CAPTION_SECONDS) problems.push(`${label}: caption shows for only ${duration} s`);
  if (caption.length / duration > MAX_CHARACTERS_PER_SECOND) problems.push(`${label}: too much to read in ${duration} s`);
  if (BANNED.test(caption)) problems.push(`${label}: banned word or sign in "${caption}"`);
};

const sumSeconds = (scenes) => scenes.reduce((total, scene) => total + scene.to - scene.from, 0);

const checkVideo = ({ id, kind, scenes }) => {
  const limits = KINDS[kind];
  let previousEnd = 0;
  for (const { from, to, caption } of scenes) {
    const label = `${id} at ${from} s`;
    if (from !== previousEnd) problems.push(`${label}: the scene before ends at ${previousEnd} s`);
    if (to <= from) problems.push(`${label}: no length`);
    if (caption !== null) checkCaption(label, caption, to - from);
    previousEnd = to;
  }
  const captionCount = scenes.filter((scene) => scene.caption !== null).length;
  const silentSeconds = sumSeconds(scenes.filter((scene) => scene.caption === null));
  if (previousEnd < limits.minSeconds || previousEnd > limits.maxSeconds) problems.push(`${id}: length is ${previousEnd} s`);
  if (silentSeconds < limits.minSilentSeconds) problems.push(`${id}: only ${silentSeconds} s without a caption`);
  if (captionCount > limits.maxCaptions) problems.push(`${id}: ${captionCount} captions`);
  return { seconds: previousEnd, captionCount, silentSeconds };
};

const checkRepeatedCaptions = (videos) => {
  const seenIn = new Map();
  for (const { id, scenes } of videos) {
    const isEndCard = (index) => id.startsWith('H') && index === scenes.length - 1;
    scenes.forEach(({ caption }, index) => {
      if (caption === null || isEndCard(index)) return;
      if (seenIn.has(caption)) problems.push(`"${caption}" is in ${seenIn.get(caption)} and ${id}`);
      seenIn.set(caption, id);
    });
  }
};

const checkSongFiles = () => {
  const files = new Set([...script.matchAll(/`([^`]+\.gp[x345]?)`/g)].map((match) => match[1]));
  if (!existsSync(SONG_FOLDER)) return `${files.size} song files not checked, no ${SONG_FOLDER}`;
  for (const file of files) {
    if (!existsSync(join(SONG_FOLDER, file))) problems.push(`no such song: ${file}`);
  }
  return `${files.size} song files looked up`;
};

const checkFeatures = (videos) => {
  const ids = new Set(videos.map((video) => video.id));
  const rows = new Map([...script.matchAll(/^\| (\d+) \| [^|]+ \| ([^|]*\b[PHS] \d[^|]*) \|$/gm)].map((match) => [Number(match[1]), match[2]]));
  for (let feature = 1; feature <= FEATURE_COUNT; feature++) {
    if (!rows.has(feature)) problems.push(`feature ${feature} is shown nowhere`);
  }
  for (const [feature, places] of rows) {
    for (const [place] of places.matchAll(/\b[HS] \d+/g)) {
      if (!ids.has(place)) problems.push(`feature ${feature} names ${place}, which does not exist`);
    }
  }
};

const videos = readVideos();
for (const [kind, limits] of Object.entries(KINDS)) {
  const results = videos.filter((video) => video.kind === kind).map(checkVideo);
  if (results.length !== limits.count) problems.push(`${results.length} videos of the kind ${limits.name}, not ${limits.count}`);
  const total = (key) => results.reduce((sum, result) => sum + result[key], 0);
  console.log(`${limits.name}: ${results.length}, ${total('seconds')} s, ${total('captionCount')} captions, ${total('silentSeconds')} s without a caption`);
}
checkRepeatedCaptions(videos);
checkFeatures(videos);
console.log(checkSongFiles());
problems.forEach((problem) => console.log(problem));
console.log(problems.length === 0 ? 'OK' : `${problems.length} problems`);
process.exitCode = problems.length === 0 ? 0 : 1;
