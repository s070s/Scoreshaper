# ScoreShaper: TikTok and Instagram Reels kit (SS-SALE-10)

Written 2026-11-20; the 10 videos were rendered again on 2026-11-23 from the released 1.2.4 program and sit in `release/video` (tiktok-01.mp4 … tiktok-10.mp4, 17.5 s each, 1080x1920, -14 LUFS; scripts in `.claude/project/ScoreShaper/media-pipeline`). Preset names and counts in section 3 were checked against the 1.2.4 window (12 demo songs → 28 parts for video 07).
The owner posts; nothing here is published by an agent.

## 0. Honest view (read first)

These apps are watched on phones, and ScoreShaper is a Windows program. Expect awareness and a few demo downloads
from this run, not direct sales: nobody buys a USD 17 Windows tool on a phone while scrolling. The run is worth the
owner's time only because the videos are reused afterwards (YouTube Shorts, the store pages, the itch.io devlogs,
forum posts), and because it costs about 15 minutes a day for 10 days. If the numbers in section 6 stay low, stop
after day 10; nothing else depends on it.

## 1. Profile (same texts on TikTok and Instagram; the owner creates the accounts)

- **Name:** ScoreShaper – Guitar Pro tools (TikTok shows it as the name; Instagram "Name" field)
- **Handle:** `scoreshaper` if free, else `scoreshaper.app` (check when creating; one handle on both apps is easier)
- **Bio, TikTok (80 characters):** Retune, transpose, slow down and print Guitar Pro tabs. Free demo below.
- **Bio, Instagram (150 characters):** Windows app for guitarists: retune, transpose, slow down, split and print your Guitar Pro tabs in one click. Free demo below.
- **The one link** (links in captions are not clickable on either app, so every video says "link in profile"):
  `https://s070s.itch.io/scoreshaper` (the page with the free demo).
  TikTok: a business account is the usual way to get a bio link early; check in the app whether a personal account
  may add one (not verified, the support pages do not load without a browser session). Instagram: every account can.
- **Profile picture:** the app icon (`src/GuitarProWizard.App/app.ico` converted to a square picture), no photo needed.
- **Pinned post:** video 01 (retune to Drop D), the most searched problem.

## 2. Rules checked on 2026-11-20 (cited; re-check when posting)

- **TikTok, promoting your own product:** allowed. TikTok says you "can post content that promotes a brand, product, or
  service", including "promoting yourself or your own business", and you must turn on the content disclosure setting;
  the post then shows "Promotional content" and "won't affect the distribution of your post in feeds".
  Setting: Post screen → Content disclosure and ads → Disclose commercial content → Your brand.
  https://support.tiktok.com/en/business-and-creator/creator-and-business-accounts/promoting-a-brand-product-or-service
- **TikTok, music in promoting posts:** TikTok recommends only its Commercial Music Library; outside it you must agree
  to the Music Usage Confirmation (no copyright-protected music in the post). Our videos carry only the owner's own loops
  (written for this purpose) played with a free sound bank, so the confirmation is true; do not add a trending sound.
  https://support.tiktok.com/en/business-and-creator/creator-and-business-accounts/commercial-use-of-music-on-tiktok
- **TikTok, AI-generated content:** creators must label AI-generated or significantly edited content "that shows
  realistic-looking scenes or people"; "misleadingly labeling unaltered content with this label" is itself a violation.
  The videos are screen pictures of a program with computer-played music: no realistic people or scenes, so the
  "AI-generated content" switch stays off. If the owner ever adds an AI voice, AI pictures or a synthetic person,
  switch it on.
  https://support.tiktok.com/en/using-tiktok/creating-videos/ai-generated-content and the Community Guidelines
  (Integrity and Authenticity, "Edited Media and AI-Generated Content"):
  https://www.tiktok.com/community-guidelines/en/integrity-authenticity
- **Instagram, recommendations:** Reels are less likely to be recommended when the content is "largely repurposed from
  another source with only minor, immaterial edits". Upload the original MP4 files from `release/video`, never a
  download from TikTok (it carries the TikTok watermark and counts as repurposed).
  https://help.instagram.com/313829416281232
- **Instagram, AI labels:** Meta adds an "AI info" label when it detects industry-standard AI signals or when people
  say the content is AI-generated; it is about photorealistic or AI-made content. Our files carry no such signal and
  show no AI-made pictures; the music is rendered from MIDI by a synthesizer, not by an AI music model.
  https://about.fb.com/news/2024/04/metas-approach-to-labeling-ai-generated-content-and-manipulated-media/
- **Not verified:** Instagram's own wording on promoting your own product. The Help Center pages that carry it did
  not load in this session. Instagram's "Paid partnership" label is meant for third-party branded content; for your own
  product the usual practice is simply to say it is yours. The captions below do: "my app", "I made".
- **The honest-marketing rule of the project holds:** say it is a Windows program, say the demo is free and limited
  (10 songs per run), no fake reviews, no real artists' songs.

## 3. The 10 videos (9:16, 17.5 seconds, the problem and its result in the first 2.5 seconds, captions work without sound)

Files: `release/video/tiktok-01.mp4` … `tiktok-10.mp4`. Every video: a large caption on top, the real window zoomed to the
click and the click highlighted in yellow, one of the owner's five loops as music (owner, 2026-11-24; `Desktop\Loop1.mid`
… `Loop5.mid`, made by `media-pipeline/make-short-sound.ps1`; no click ticks) at the same loudness (-14 LUFS), an end card "Free demo, link in profile" for the last 2.5 seconds. Captions stay out of the bottom
fifth and the right edge, where the apps draw their buttons.

Posting caption pattern: line 1 = the problem, line 2 = "One click in my app ScoreShaper (Windows). Free demo: link in profile."
Hashtags: 3 to 5 that guitar learners follow (below). Turn the TikTok content disclosure setting on (Your brand).

| # | Guitarist's problem (first 2.5 seconds) | Preset shown | Music |
|---|---|---|---|
| 01 | Your tab is in E standard, you play in Drop D | Songs retuned to Drop D | Loop1 |
| 02 | Learn this solo 4 bars at a time | Practice parts of 4 bars | Loop2 |
| 03 | Print the riff you are stuck on | Printable practice sheets, one per instrument | Loop3 |
| 04 | The tab is too high for your voice | Songs moved to C/Am | Loop4 |
| 05 | You have a MIDI file, you want the guitar tab | Whole songs as Guitar Pro files | Loop5 |
| 06 | Too fast? Practice it at 70% first | Practice loops of 4 bars at 70, 85 and 100 percent speed | Loop1 |
| 07 | 12 songs, 12 folders of practice parts, one click | Practice parts of about 16 bars, repeats left out | Loop2 |
| 08 | Every riff of your library, each one only once | 1-bar riffs from all songs, repeats left out | Loop3 |
| 09 | Play along: the guitars taken out of the song | MIDI backing track without guitars | Loop4 |
| 10 | Give the bassist only the bass | Whole songs, bass only | Loop5 |

### 01 – Your tab is in E standard, you play in Drop D
- Captions: "Tab in E standard? You play Drop D" (2.5 s, the E standard sheet) · "1  Pick the folder" · "2  Pick Drop D" · "3  Press Process" · "Every note keeps its pitch" · end card.
- Post caption: Your tab is in E standard but you play Drop D? One click retunes the whole folder, every note keeps its pitch. My app ScoreShaper (Windows), free demo: link in profile.
- Hashtags: #dropd #guitarpro #guitartabs #guitartok #guitarpractice
- Optional phone clip (5 s): you play the first riff on the low string of your guitar tuned to Drop D; cut it in as the first 2 seconds.

### 02 – Learn this solo 4 bars at a time
- Captions: "Learn the solo 4 bars at a time" (2.5 s, the list of parts) · "1  Pick the folder" · "2  Pick 4-bar parts" · "3  Press Process" · "Every part is its own file" · end card.
- Post caption: A solo is easier in small pieces. One click cuts every song into 4-bar parts you can open and loop. My app ScoreShaper (Windows), free demo: link in profile.
- Hashtags: #learnguitar #guitarsolo #guitarpractice #guitarpro #guitartok
- Optional phone clip (5 s): you play a 4-bar part slowly, looking at the tab.

### 03 – Print the riff you are stuck on
- Captions: "Stuck on a riff? Print it" (2.5 s, the printed sheet) · "1  Pick the folder" · "2  Pick Printable sheets" · "3  Press Process" · "Notes and tab on one page" · end card.
- Post caption: Print the riff you are stuck on: notes and tab on one page, for every part of every song. My app ScoreShaper (Windows), free demo: link in profile.
- Hashtags: #guitartabs #guitarpractice #sheetmusic #learnguitar #guitarpro
- Optional phone clip (5 s): you hold the printed page next to the guitar and play the first bar.

### 04 – The tab is too high for your voice
- Captions: "Wrong key for the singer? Move the whole folder" (2.5 s, the results) · "1  Pick the folder" · "2  Pick: moved to C/Am" · "3  Press Process" · "Every note checked" · end card.
- Post caption: Wrong key for your singer? One click moves every song in the folder to C/Am (or by any number of semitones), and every note is checked. My app ScoreShaper (Windows), free demo: link in profile.
- Hashtags: #transpose #guitarpro #guitartabs #guitarlesson #guitartok
- Optional phone clip (5 s): you play the first chord in the old key, then in the new key.

### 05 – You have a MIDI file, you want the guitar tab
- Captions: "MIDI → guitar tab" (2.5 s, the results) · "1  Pick the folder of MIDI files" · "2  Pick Guitar Pro files" · "3  Press Process" · "A tab for every song" · end card.
- Post caption: A folder of MIDI files, and you want guitar tabs. One click makes a Guitar Pro file for every song. My app ScoreShaper (Windows), free demo: link in profile.
- Hashtags: #miditotab #guitarpro #guitartabs #guitartok #learnguitar
- Optional phone clip: none needed.

### 06 – Too fast? Practice it at 70% first
- Captions: "Too fast? Practice at 70%" (2.5 s, the file list with 70 / 85 / 100%) · "1  Pick the folder" · "2  Pick the 70, 85, 100 preset" · "3  Press Process" · "Slow to fast, one riff" · end card.
- Post caption: Too fast to play? Every riff comes at 70, 85 and 100 percent speed, plus one file that plays all three. My app ScoreShaper (Windows), free demo: link in profile.
- Hashtags: #guitarpractice #slowdown #learnguitar #guitarriffs #guitartok
- Optional phone clip (5 s): you play the riff at the slow speed along with the click.

### 07 – 12 songs, all of them in parts, one click
- Captions: "12 songs → 28 practice parts" (2.5 s, the results list) · "1  Pick the folder" · "2  Pick the practice parts preset" · "3  Press Process" · "Repeats left out" · end card.
- Post caption: Twelve songs cut into practice parts in one click, repeated bars left out. My app ScoreShaper (Windows), free demo: link in profile.
- Hashtags: #guitarpractice #guitarpro #learnguitar #guitartok #musicpractice
- Optional phone clip: none needed.

### 08 – Every riff of your library, each only once
- Captions: "Your riff library: each riff only once" (2.5 s, the riff list) · "1  Pick the folder" · "2  Pick 1-bar riffs" · "3  Press Process" · "No repeats" · end card.
- Post caption: Every one-bar riff of all your songs, each only once. A riff library in one click. My app ScoreShaper (Windows), free demo: link in profile.
- Hashtags: #guitarriffs #guitarpro #guitartabs #guitartok #guitarpractice
- Optional phone clip (5 s): you play three of the riffs one after the other.

### 09 – Play along: the guitars taken out of the song
- Captions: "Play along: guitars taken out" (2.5 s, the file) · "1  Pick the folder" · "2  Pick: backing track without guitars" · "3  Press Process" · "You are the guitarist" · end card.
- Post caption: The song without the guitars, so you play them. One click makes a MIDI backing track for every song. My app ScoreShaper (Windows), free demo: link in profile.
- Hashtags: #backingtrack #playalong #guitarpractice #guitartok #learnguitar
- Optional phone clip (5 s): you play along with the backing track.

### 10 – Give the bassist only the bass
- Captions: "Band practice? Bass part only" (2.5 s, the bass file) · "1  Pick the folder" · "2  Pick: bass only" · "3  Press Process" · "Send it to the bassist" · end card.
- Post caption: Give your bassist only the bass line of every song. One click, one file per song. My app ScoreShaper (Windows), free demo: link in profile.
- Hashtags: #bassist #bandpractice #guitarpro #guitartok #musicpractice
- Optional phone clip: none needed.

## 4. Reuse of existing material

The three old silent shorts of 1.2.1 were deleted on 2026-11-23; videos 01, 02 (or 06) and 03 replace them. The 5
how-to videos of SS-SALE-07 (`release/video/howto-*-9x16.mp4`, 1.2.4, with sound) are YouTube Shorts, not TikTok posts.

## 5. Posting plan (one video a day for 10 days)

- Day 1 to 10: video 01 … 10 in order; the strongest problems come first (01, 02, 03), so the first days measure the best.
- Time of day: no platform publishes one best time for guitar learners, so this is an assumption to test:
  weekdays 18:00 to 20:00 local time (after work and school, practice time) and weekends about 11:00. Post the
  same video on both apps within the same hour. After day 10 look at each app's own insights ("most active times",
  TikTok Analytics → Followers; Instagram Insights → Total followers) and move later posts to the busiest hour.
- Each post: the TikTok content disclosure setting on (Your brand), the caption from section 3, 3 to 5 hashtags, no
  trending sound, the original MP4 from `release/video`; on Instagram the same file as a Reel.
- Reply to every comment within a day; a question in a comment is the best idea for the next video.
- Do not buy followers, do not use fake accounts to comment (project rule).

## 6. What to measure after 10 days, and when to stop

Write these 5 numbers down on day 10 (a note is enough):

1. Views per video (average) and the best video's views. Source: TikTok Analytics, Instagram Insights.
2. Profile visits. Source: the same apps.
3. Link clicks (taps on the profile link). Source: TikTok business analytics, Instagram Insights → profile activity.
4. itch.io visits from tiktok.com or instagram.com. Source: itch.io dashboard → Analytics → Referrers.
5. Demo downloads and sales in the same 10 days (itch.io dashboard).

Rule:
- **Continue** (10 more videos, the best 3 themes) if all hold: average views ≥ 300, at least 10 link clicks, at least 3 demo downloads.
- **One more round** (5 videos in the best theme only) if exactly 1 or 2 of the 3 hold.
- **Stop** if none hold, or if the average views are below 100 and there is no link click. Keep the videos for other uses
  (section 0), and spend the time on the channels that show visits (YouTube search, forums).
