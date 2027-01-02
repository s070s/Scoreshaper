# ScoreShaper – owner checklists (click by click)

> 2026-11-22: the owner deleted both Gumroad pages; ScoreShaper is sold on itch.io only (never add Gumroad back). The texts for the current version, 2.2.0, are in `store-2.2.0/`; the store guides of past versions were removed on 2026-12-11 (Git history keeps them).

> Before you use a text from here: from 2.11.0 the Demo saves 5 songs in total, not 10 per run, and not every feature works in it. The current texts are in `release/STORE-LISTING.md` and `release/itch-description.html`.

Written 2026-11-20 from the audit `docs/audits/SS-SALE-01.md`. You do every store step yourself; nothing here is done for you.

**How to use this file**
- One action per step. After each step there is a line "You should see" – open the public page (not the edit page) in a
  private browser window and check it before the next step. If it does not match, stop and tell Claude what you see.
- Button and field names come from the stores' help pages and from the public pages, not from your logged-in dashboard.
  If a name differs a little, pick the closest one. If a screen looks very different, stop and send a screenshot.
- Text to paste is in grey boxes (quoted blocks) – copy exactly what is inside, without the `>` mark.
  Words in **double stars** mean bold: if the editor has a **B** button, select the words and click **B**, and do not type
  the stars; if the editor is a plain text box, leave the stars in.
- Files are in `C:\Users\GS\Desktop\Dev\ScoreShaper\ScoreShaper\release\`. The text source is `release\STORE-LISTING.md`
  (section numbers are given so you can compare).
- Public addresses: itch.io `https://s070s.itch.io/scoreshaper`, YouTube `https://www.youtube.com/watch?v=T64GUHOSEKM`.
- Price: USD 17 on itch.io. Never change it here.

**Order**
1. Now: SS-0-ITCH, then SS-SALE-02, then SS-1-VIDEO, then SS-0-VIDEO-LINKS.
2. After itch.io shows version 1.2.4: SS-1-CODES, then SS-1-LISTINGS. The itch.io sale must not exist before that.

Already done on the live pages, so left out: the new itch.io cover (630x500) and the YouTube video on the itch.io page.

---

## SS-0-ITCH – fix the itch.io page

Before you start (once):
1. Open `https://itch.io` and log in as s070s.
2. Click your picture or name at the top right, then **Dashboard**.
3. In the list of projects click **Edit** next to **ScoreShaper** (or the project title). You are now on the edit page with
   fields such as Title, Short description, Pricing, Uploads, Description, Screenshots.
You should see: the page title field shows "ScoreShaper – Batch Guitar Pro, MIDI & MusicXML Processor".

Rule for the whole checklist: click **Save** at the bottom of the edit page after every step and use **View page** to check.

**Step 1 – add the sheet screenshot**
1. Scroll to **Screenshots**, click **Add screenshots** (or the "+" box).
2. Choose the file `C:\Users\GS\Desktop\Dev\ScoreShaper\ScoreShaper\release\images\screenshot-7-sheet.png` and wait until its
   preview appears.
3. Click **Save**.
You should see: on the public page, a seventh small picture in the screenshot row (a printed sheet with notes and tab).

**Step 2 – move the sheet screenshot to first place**
1. In **Screenshots**, drag the sheet picture to the far left (first place), or use its arrows if shown.
2. Click **Save**.
You should see: the printed sheet is the first picture of the screenshot row on the public page.

**Step 3 – upload the free sample sheet (by hand, not with butler)** — DROPPED (owner 2026-11-20: no sample files on the store pages; skip this step)
1. Scroll to **Uploads**, click **Upload files**.
2. Choose `C:\Users\GS\Desktop\Dev\ScoreShaper\ScoreShaper\release\images\sample-sheet.pdf`.
3. When it has uploaded, in its row type the display name: `Sample practice sheet (free)`.
4. Tick **This file is a demo and can be downloaded for free**. Leave every platform box unticked.
5. Click **Save**. Do not touch the two zip rows (they are managed by butler).
You should see: under "Download demo" on the public page there are two rows: "ScoreShaper Demo – free, 10 songs per run" and
"Sample practice sheet (free)", both with a Download button.

**Step 4 – put the top section above the description**
1. Scroll to **Description**. Click into the text before the line "Process Your Entire Guitar & Music Library at Once".
2. Delete the one old line that begins "Try it free: download the demo."
3. Paste this at the very top (STORE-LISTING 9a):

> **Practise smarter with the Guitar Pro files you already have.**
>
> **1. Practice loops in one click** – every song cut into its sections or 4-bar loops, each riff once, at 70, 85
> and 100 % speed, with printable notes-and-tab sheets.
>
> **2. Your whole folder in your tuning** – retune or transpose hundreds of songs to Drop D, Eb standard or any key;
> every note is checked, so nothing comes out unplayable.
>
> **3. MIDI to tab and a clean library** – MIDI files become tablature, duplicates are found, and you get a
> sortable catalog by key, tuning, tempo and difficulty.
>
> **How it works:** 1. pick your songs folder · 2. pick what to do (40 ready-made presets) · 3. press Preview, then
> Process. Your original files are never changed.
>
> **Try it free:** the demo below has every feature and saves 10 songs per run. A sample practice sheet (PDF) is a
> free download too.

4. Select the words `the demo below` in the last paragraph, click the **link** button, type `#demo` and confirm. (This jumps
   to the "Download demo" part of the same page. This is also fix 1 of SS-SALE-02.)
5. Click **Save**.
You should see: the page opens with the bold headline and three numbered uses, then "How it works", then "Try it free".
Clicking "the demo below" scrolls down to "Download demo". The old heading "Process Your Entire Guitar & Music Library at Once" is
still there, below.

**Step 5 – add the GIF**
1. Put the cursor on an empty line right under the "Try it free" paragraph.
2. Click the **image** button in the description toolbar and choose
   `C:\Users\GS\Desktop\Dev\ScoreShaper\ScoreShaper\release\images\demo-loop.gif`.
3. Wait until the picture shows in the editor, then **Save**.
You should see: a moving 6 to 10 second picture (folder in, Preview, Process, sheet) under the top section.

**Step 6 – add the FAQ above "Technical information"**
1. In the description find the heading "Technical information". Click on an empty line just above it.
2. Type the heading `FAQ`, then paste the questions below (from STORE-LISTING section 3; the Windows question stays first):

> **Why does Windows warn when I start it?** Windows warns about every program that few people have downloaded yet. Click "More info", then "Run anyway"; the warning goes away as more people use it.
>
> **Does it change my files?** No, it only reads them. The one exception is optional: exact copies can be moved to the Windows Recycle Bin, from where they can be restored.
>
> **Do I need Guitar Pro?** Only to open the .gp results; the app itself does not need it. Any MIDI player opens the .mid results.
>
> **How sure is the key?** The key comes from the notes played. When several keys fit equally well (common in pentatonic riffs), the app lists them and lets you pick instead of guessing.
>
> **Some files failed – why?** A few damaged or unusual files cannot be read; the report gives the reason for each, and the rest of the run carries on.
>
> **Mac or Linux?** Windows only for now.
>
> **Does it work offline?** Yes, completely. It collects no data.

3. **Save**.
You should see: a "FAQ" heading with seven questions above "Technical information".

**Step 7 – the install text and the checksum**
1. On the edit page go to **Uploads** and look below the file rows for the field **Download & install instructions**
   (label may be slightly different; it is the text box that belongs to the downloads, not the description).
2. Paste this (STORE-LISTING 9a):

> 1. Right-click the zip → **Extract All**.
> 2. Double-click **ScoreShaper.exe** (no installation).
> 3. Windows may show "Windows protected your PC": this appears for every new program that few people have
>    downloaded yet. Click **More info**, then **Run anyway**.
> 4. QUICK-START.txt explains the three steps on the Start tab; F1 opens the full guide.
>
> Needs Windows 10 or 11 (64-bit). No account, no internet. SHA-256 of ScoreShaper-1.2.1-win-x64.zip:
> E84E0E5D2A2232F7BBA62D31DEB29DA38C6FDFA6000433CED52999ED5609E2E6

3. **Save**. (When 1.2.2 is uploaded, change `1.2.1` and the hash to the ones in the `.sha256.txt` file next to the new zip in
   `release\out\`.)
You should see: the instructions on the public page next to or under the download rows. If you cannot find the field,
stop and tell Claude; do not put this text into the description instead.

**Step 8 – final check**
1. Open `https://s070s.itch.io/scoreshaper` in a private window.
You should see: the sheet screenshot first, top section, GIF, FAQ, install text, two demo rows, the YouTube video, price
"$17.00 USD or more". Tell Claude "SS-0-ITCH done" so an agent can read the page again.

---

## SS-SALE-02 – page fixes the audit found (everything not already covered)

Do SS-0-ITCH first. These steps come from `docs/audits/SS-SALE-01.md`.

**Step 1 – the "demo below" link on itch.io** – done inside SS-0-ITCH step 4; nothing more to do. (Audit H2.)

**Step 2 – new banner on itch.io (audit M2)**
1. itch.io Dashboard → **Edit** ScoreShaper → at the top of the edit page click **Edit theme** (the page appearance screen).
2. Find **Banner** (header image). Click it and choose
   `C:\Users\GS\Desktop\Dev\ScoreShaper\ScoreShaper\release\images\banner-1920x1080.png`.
3. Click **Save**.
You should see: behind the page title the new banner: blue, "ScoreShaper", the text "Free demo available" and a printed sheet.
No window title "1.1.0" any more.

**Step 3 – one honest line: who made it (audit L2, L5)**
1. itch.io: in **Description**, at the end of the "Try it free" paragraph of the top section add a new line:

> I made ScoreShaper myself (one developer) and answer every comment here.

   **Save**.
You should see: the line on the public page.

**Not now (needs version 1.2.2 first):** screenshots with the new window title (audit M3, L4). Claude re-makes them after SS-AUD-REL;
you replace them in item 9 of "Store page changes for 1.2.2" below.

---

## SS-1-VIDEO – upload the demo videos

Files in `C:\Users\GS\Desktop\Dev\ScoreShaper\ScoreShaper\release\video\`: `ScoreShaper-demo-16x9.mp4` (YouTube) and
`ScoreShaper-demo-9x16.mp4` (Shorts, TikTok, Reels). Both were made 2026-11-06.

**Step 1 – find out which video is live**
1. Open `https://www.youtube.com/watch?v=T64GUHOSEKM` (it was published 2026-10-07). Play it and compare with the file
   `ScoreShaper-demo-16x9.mp4` (open the file in Windows). Look at the window title in the video: "1.1.0" means the old video.
2. If the live video is the new one: skip to step 3 and edit its title and description there. If it is the old one: continue
   with step 2 (a YouTube video file cannot be replaced; a new upload gets a new address).

**Step 2 – upload the new 16:9 video**
1. Open `https://studio.youtube.com`, log in, click **Create** (top right) → **Upload videos** → **Select files** and choose
   `release\video\ScoreShaper-demo-16x9.mp4`.
2. Continue with step 3 in the upload window.

**Step 3 – title, description, tags**
1. **Title** (STORE-LISTING 9c): `Turn a folder of Guitar Pro songs into practice loops, retuned files and printable tab sheets`
2. **Description**: paste the three lines, an empty line, then the footer:

> Pick a folder of Guitar Pro, MIDI or MusicXML songs and one of 40 presets. ScoreShaper cuts every song into practice loops, retunes or transposes it, and prints notes-and-tab sheets. Your original files are never changed; every result is checked note by note.
>
> Free demo (10 songs per run) and full version on itch.io: https://s070s.itch.io/scoreshaper
> Made by one developer (me). Demo songs are original, written for this video.
> Guitar Pro is a trademark of Arobas Music. ScoreShaper is an independent product and is not made, endorsed or supported by Arobas Music.

3. **Thumbnail**: click **Upload file** and choose `release\images\cover-1280x720.png` (a clear picture instead of the automatic frame).
4. **Audience**: choose **No, it's not made for kids**.
5. Click **Show more** → **Tags** and paste: `guitar pro, guitar practice, tablature, practice loops, retune, drop d, midi to tab, guitar tabs, batch`
6. Click **Next** through the checks, **Visibility** = **Public**, **Save/Publish**.
You should see: the new video page with the title, the link, the sheet-picture thumbnail and "Public". Copy its address.
If this is a new upload, tell Claude the new address (SS-0-VIDEO-LINKS and the itch.io page use it). Do not delete the old video.

**Step 4 – the vertical video on YouTube Shorts**
1. Studio → **Create** → **Upload videos** → `release\video\ScoreShaper-demo-9x16.mp4`.
2. Title: the same as step 3. Description: the same text as step 3. Visibility **Public**.
You should see: the video marked as a Short (it has a Shorts address `youtube.com/shorts/…`).

**Step 5 – TikTok and Instagram Reels**
1. TikTok: `https://www.tiktok.com/upload`, choose `ScoreShaper-demo-9x16.mp4`, add a track from TikTok's own music list (the file is silent),
   caption: `Turn a folder of Guitar Pro songs into practice loops, retuned files and printable tab sheets. Free demo in my profile link. Made by me.`
   Post.
2. Instagram: **Create** → **Reel** → the same file, add music from Instagram's list, the same caption, Share.
3. In both profiles, put `https://s070s.itch.io/scoreshaper` as the link in the profile (captions on these apps are not clickable).
You should see: the video on your profile page with music and the caption.

Optional later: the five how-to videos `release\video\howto-*-16x9.mp4` for YouTube and `howto-*-9x16.mp4` for Shorts
(texts in STORE-LISTING 9c), and `tiktok-01.mp4` to `tiktok-10.mp4` for TikTok and Reels (texts in `docs/SHORT-VIDEO.md`).
The three `short-*` videos were removed on 2026-11-23.

---

## SS-0-VIDEO-LINKS – the video on the itch.io page

Use the address from SS-1-VIDEO step 3 (if the old video stays live: `https://www.youtube.com/watch?v=T64GUHOSEKM`, which the page already shows).

**Step 1 – itch.io video field**
1. itch.io Dashboard → **Edit** ScoreShaper → field **Gameplay video or trailer**.
2. Paste the YouTube address (replace the old one only if SS-1-VIDEO made a new upload). **Save**.
You should see: `https://s070s.itch.io/scoreshaper` shows the video once, with a play button.

---

## SS-1-CODES – the 14-day launch discount (only after SS-AUD-UPLOAD)

Start only when itch.io shows version 1.2.4 and Claude has re-read the page. The first post day is day 1. The end date is
day 1 plus 14 days. Write that date here: `<END DATE> = ____________`.
Result: USD 17 becomes USD 12.75 (25 % off). The free demo stays free. Never use the code on your own purchase.

**Step 1 – itch.io sale**
1. itch.io → Dashboard → **Sales** (top menu or the link at the project's pricing; from the sales help page
   `https://itch.io/docs/creators/sales`) → **Create new sale**.
2. Name: `Launch offer`. Discount: `25`%. Start: first post day. End: `<END DATE>`.
3. Projects: choose **ScoreShaper** only. Save / **Create sale**.
You should see: `https://s070s.itch.io/scoreshaper` shows "$12.75 USD" with the 25 % sale label until `<END DATE>`.

**Step 2 – announce it honestly**
1. Use this sentence at the end of each post (STORE-LISTING 9d), with the real date:

> Launch offer until `<END DATE>`: 25 % off on itch.io (USD 12.75). The free demo stays free.

2. On `<END DATE>` plus 1 day: itch.io → Sales → end the sale if it is still on.
You should see: after the end date the price on the page is USD 17 again.

---

## SS-1-LISTINGS – directory listings and devlogs (only after SS-AUD-UPLOAD)

Texts: STORE-LISTING section 9e (listings) and 9b (devlogs). Always give the free demo zip where a site wants a download, and say
openly that you made it. Honest answers only: ScoreShaper was written with AI help (the itch.io page says so), say so where asked.

**Step 1 – itch.io devlog 1 (an Update)**
1. Dashboard → **Edit** ScoreShaper → tab or button **Devlog** → **Create new post**.
2. Title: `ScoreShaper 1.2.2: <the one most important change>` (copy the changes from `release\CHANGELOG.txt`, section 1.2.2, not from the
   old 1.2.0 text).
3. Body: the 9b devlog 1 text with "1.2.0" replaced by "1.2.2" and the list replaced by the CHANGELOG lines. Keep the last two sentences:
   "Buyers get it free (every 1.x update is free). Not sure yet? The free demo has every feature and saves 10 songs per run. I made ScoreShaper myself and answer every comment here."
4. Post type **Update**, **Publish**.
You should see: the post on `https://s070s.itch.io/scoreshaper/devlog`.

**Step 2 – itch.io devlog 2 (type Release)**
1. Create new post. Title: `Free demo: try ScoreShaper on your own songs`.
2. Body (9b devlog 2):

> There is now a free demo. Every preset and setting works, Preview is unlimited, and Process saves 10 songs per run, enough to see your own songs come out as practice loops, retuned files or printed sheets. No time limit, no account, no nag screens. Download it from the ScoreShaper page with the "Download demo" button. If something does not come out right, tell me in the comments: I fix reported problems first.

3. Post type **Release**, **Publish**.
You should see: both posts in the devlog list.

**Step 3 – AlternativeTo**
1. Open `https://alternativeto.net`, create a free account and confirm the email.
2. Click your user icon (top right) → **Suggest new application** (source: AlternativeTo FAQ).
3. Name `ScoreShaper`, platform Windows, license Commercial, website `https://s070s.itch.io/scoreshaper`. Alternative to: Guitar Pro, TuxGuitar, MuseScore.
   Tags: guitar, midi, tablature, batch-processing, music-practice, transpose. Description:

> ScoreShaper batch-processes folders of Guitar Pro, MIDI and MusicXML songs: splits them into practice loops, transposes or retunes them with exact pitches, makes practice-speed copies, converts MIDI to tab, finds duplicates, writes a song catalog and prints notes-and-tab PDF sheets. Originals are never changed. Free demo (10 songs per run); full version USD 17 one-time. I am the developer.

4. Submit. Their queue can take months. You should see: the suggestion in your account's pending list.

**Step 4 – KVR Audio**
1. KVR is for audio software. Open `https://www.kvraudio.com/developer_application.php` and read what it asks. If it only takes audio plug-ins
   and hosts, stop: do not apply (ScoreShaper is not a plug-in). If it accepts a standalone music utility, apply as developer "s070s"
   and use the AlternativeTo text plus "Not a plug-in; runs as a standalone Windows program." Category Utility / Music software, format Standalone, Windows.
You should see: either a sent application, or you stopped and told Claude "KVR no".

**Step 5 – MajorGeeks (by email)**
1. MajorGeeks' contact page says content and file submissions go to `mgnews@majorgeeks.com` (written there as "mgnews AT majorgeeks.com").
2. Send from your own mail:

> Subject: Software submission: ScoreShaper (Windows, free demo)
>
> Hello, I am the developer of ScoreShaper, a Windows program that batch-splits, transposes, retunes and prints Guitar Pro, MIDI and MusicXML songs. There is a free demo (every feature; Process saves 10 songs per run); the full version is USD 17 one-time. Page and demo download: https://s070s.itch.io/scoreshaper. It is not code-signed, so Windows shows "Windows protected your PC" (More info, Run anyway). Disclosure: the code was written with AI assistance. Happy to answer any question.
> George (s070s)

You should see: the mail in your Sent folder. MajorGeeks tests the software and writes its own description; no reply for weeks is normal.

**Step 6 – Softpedia: ask yourself before you start**
1. A summary of their form (LaunchList, checked 2026-11-07; Softpedia itself blocked Claude's request) says Softpedia does not accept
   applications where any of the code was written by an AI. ScoreShaper was written with AI help and you must not say otherwise.
2. Open `https://www.softpedia.com/user/submit.shtml` and read the question about AI-written code. If it excludes ScoreShaper, stop
   and tell Claude "Softpedia no". Do not tick a box that is not true.
You should see: either a truthful submission, or a stop. Both are fine; the task counts as done with the stop written down.

---

Tell Claude after each block ("SS-0-ITCH done", "SS-SALE-02 done", …). An agent then reads the public pages again and checks each
"You should see" line.

---

## Store page changes for 1.2.2

From the audits (SUMMARY.md section 9). Do this after version 1.2.2 is built (task SS-AUD-REL), because the new texts and screenshots come from it.
Item 1 can be done now. Every text to paste is in the app folder `C:\Users\GS\Desktop\Dev\ScoreShaper\ScoreShaper\release\` once the fix batches are done.
If you already pasted the Windows-warning texts of SS-0-ITCH step 6 or 7, replace them with items 3 and 4: the old text promises the warning goes away, which is not true.

**Item 1 – Finish the open store blocks** (findings SALE-H2; SALE-M1; SALE-M10; SALE-M2; SALE-M4; SALE-M5; SALE-M8; SALE-M9; SALE-L1; SALE-L2, SALE-L5; SALE-L8)
1. Do the blocks above that are not done yet: SS-0-ITCH steps 1-5, SS-SALE-02 steps 2 and 3, SS-1-VIDEO steps 1 and 3, SS-0-VIDEO-LINKS step 1.
   Skip SS-0-ITCH steps 6 and 7 for now: their Windows-warning text is replaced by items 2 to 4 below.
You should see: every "You should see" line of those steps.

**Item 2 – The short warning box above the download button** (findings AUD-14-02, SALE-H1, SALE-M6)
1. Open `release\STORE-LISTING.md` in the app folder and copy the box "Before you download" (it is there once SS-FIX-AUD-04 is done).
   Paste it right above the download or buy button: on itch.io at the end of the top section. Under it, add the picture
   `.claude\project\ScoreShaper\docs\audits\SS-AUD-14\proposed-two-clicks.png` (the two clicks "More info" and "Run anyway").
You should see: on the page, the box and the picture are visible without scrolling below the price or the download button.

**Item 3 – The FAQ answers about Windows and Smart App Control** (findings AUD-14-01)
1. Replace the first FAQ question ("Why does Windows warn ...") on itch.io with the two questions from
   STORE-LISTING.md section 3: "Why does Windows warn when I start it?" and "What if Windows says Smart App Control blocked it?".
You should see: no page says "the warning goes away as more people use it"; the Smart App Control answer names the 14-day refund.

**Item 4 – The new install text with the browser step and the checksum** (findings AUD-14-04; AUD-14-08; SALE-L3)
1. Paste the install text of STORE-LISTING.md 9a into the itch.io field "Download & install instructions" (this replaces SS-0-ITCH step 7).
   It names the browser's own warning, the Windows warning and how to compare the checksum. Use the 1.2.2 zip name and the hash from the
   `.sha256.txt` file next to the new zip in `release\out\`.
You should see: the itch.io download area shows the four install lines and the 1.2.2 SHA-256 as plain text.

**Item 5 – The refund line on itch.io** (findings AUD-16-03)
1. First read the refund rules on itch.io (Help, "Refunds") to see that a seller may promise 14 days. If yes, paste the refund line of
   STORE-LISTING.md 9a under the price on itch.io.
You should see: itch.io promises 14 days.

**Item 6 – Measured sentences and the one-line promise** (findings AUD-16-02, AUD-16-06; AUD-16-04)
1. On itch.io replace the speed claims with the three measured sentences, and put the one-line promise (one-time price, free 1.x updates,
   offline, no account) right under the title. Both texts are in STORE-LISTING.md section 3.
You should see: no "0.8 seconds" or "saves hours" line without its conditions; the promise line sits under the title.

**Item 7 – The Demo-or-Full table (you chose option A on 2026-11-20)** (findings AUD-15-07)
1. Paste the table "Demo or Full" from STORE-LISTING.md on itch.io, under the FAQ.
You should see: the table shows 10 songs per run for the Demo and no limit for the Full version.

**Item 8 – Dropped: the Gumroad demo page** (findings AUD-15-05, SALE-L7, SALE-L9)
1. Nothing to do. The Gumroad pages were deleted on 2026-11-22.
You should see: nothing to check.

**Item 9 – The 1.2.2 screenshots** (findings SALE-M3, SALE-L4)
1. Replace every screenshot on itch.io with the 1.2.2 screenshots from `release\images\` (SS-AUD-REL makes them).
You should see: no window title on any page says 1.1.0 or 1.2.0.

**Item 10 – Checksums as plain text** (findings SALE-M7)
1. Check that the checksum line on itch.io is plain text; if the zip name shows as a link, remove the link.
You should see: the zip name is not blue and clicking it does nothing.

**Item 11 – Dropped: no sample pack** (findings AUD-16-08, AUD-16-09)
1. Nothing to do. You answered Q18 "no" on 2026-11-20: no sample pack on the store pages and no sample songs in the zip.
You should see: no page offers a sample pack.

**Item 12 – Test the itch.io app once** (findings AUD-14-12)
1. On a PC with the itch.io app, install the Demo through the app and start it. Note whether Windows shows its warning. If it does not, tell Claude:
   one sentence for the itch.io page is ready ("Using the itch.io app? It installs and starts ScoreShaper without the Windows box.").
You should see: you know whether the itch.io app avoids the warning (10 minutes).

**Item 13 – Quotes, only real ones** (findings AUD-16-01)
1. When a creator or buyer has allowed a quote (Q19), paste it with their name under the GIF on itch.io.
   Until then, leave the quote place out.
You should see: every quote on a page has a person who agreed to it.

**Item 14 – Dropped: the Gumroad search snippet** (findings SALE-L6)
1. Nothing to do. The Gumroad pages were deleted on 2026-11-22.
You should see: nothing to check.

**Item 15 – YouTube: demo link and tags** (findings SALE-L10; SALE-L11)
1. In the YouTube description add the line "Free demo: https://s070s.itch.io/scoreshaper" and the tags of SS-1-VIDEO step 3.5.
   Chapters and captions are optional.
You should see: the description shows the demo link above "Show more".

Items 16 to 20 come from your answers of 2026-11-20 (SUMMARY.md section 7a).

**Item 16 – A public virus scan of the Demo zip only** (Q23)
1. Open virustotal.com, click "Choose file" and pick `ScoreShaper-Demo-1.2.4-win-x64.zip` from `release\out\` in the app folder. Wait until the
   result page shows the scan, then copy the page address from the browser.
2. Paste the line "Virus scan of the free Demo: <the address>" on itch.io, under the install text.
3. Never upload the Full zip (`ScoreShaper-1.2.4-win-x64.zip`): VirusTotal shares uploaded files with its paying subscribers, so the paid version
   would be given away.
You should see: the link opens the scan of the Demo zip, and the SHA-256 on the scan page matches the Demo's `.sha256.txt` file.

**Item 17 – The support reply time** (Q20)
1. Replace the support text on itch.io with the "Support text" of STORE-LISTING.md section 3 (SS-FIX-AUD-22 adds the
   reply time to it). It says you reply within 1 week through the store page. Do not add an e-mail address.
You should see: the page promises a reply within 1 week through the page and shows no e-mail address.

**Item 18 – Time one manual split in Guitar Pro 8** (Q21)
1. Ask Claude for one generated demo song of 40 bars (made with `docs\audits\SS-AUD-15-16-measurements\gen.mjs` in this folder, the same
   songs the speed sentences were measured with; never a song from `input\`) and open it in Guitar Pro 8.
2. Start a timer. Cut the song by hand into practice parts of about 16 bars, each part saved as its own file (AUD-16 section 3.2).
3. Stop the timer when the last part is saved, and send Claude the minutes.
You should see: Claude has the number of minutes; an agent then writes the measured time-saving sentence for the store texts.

**Item 19 – Ask for quotes in your messages** (Q19)
1. Add this line to the free-copy messages to creators and teachers (SS-SALE-05, SS-1-TEACHERS) and to your replies to demo users and first
   buyers: "If ScoreShaper helped you, may I show one sentence from you, with your name, on the store page?"
2. Show a quote only after the person said yes in writing (item 13).
You should see: every message you send from now on carries the line; no page shows a quote nobody agreed to.

**Item 20 – The Microsoft Store stays on hold** (Q22)
1. Nothing to do for 1.2.2: do not open a Microsoft Store account. Look at it again when the first refund because of Smart App Control comes in.
You should see: the zip stays on itch.io only.

Tell Claude "Store 1.2.2 done" when all items are done. An agent then reads the public pages again and checks each "You should see" line.


---

## SS-SALE-09-PUBLISH – put the small website online (free, Cloudflare Pages)

Only after the site files hold the real pictures and videos (the coordinator copies them into the site folder after the 1.2.2 release; the list is `release/SITE-MEDIA.md` in the app folder). Takes about 20 minutes. Nothing here costs money.

**Why this host.** Cloudflare Pages (free plan) gives a free address ending in `.pages.dev`, needs no bought domain, and its terms do not forbid a business site. GitHub Pages is not allowed for this: its terms exclude sites "primarily directed at either facilitating commercial transactions or providing commercial software as a service (SaaS)", and this site's purpose is selling ScoreShaper. Netlify's free plan counts "credits" (300 per month, about 15 GB of traffic) and its pricing page did not state the commercial-use rule, so it is the second choice.
- Cloudflare Pages limits (read 2026-11-20): https://developers.cloudflare.com/pages/platform/limits/ - up to 20,000 files per site on the free plan, each file up to 25 MiB, 500 builds per month; no traffic cap is listed. Direct upload (drag and drop, no Git) takes up to 1,000 files: https://developers.cloudflare.com/pages/get-started/direct-upload/ (read 2026-11-20).
- Cloudflare terms (read 2026-11-20): https://www.cloudflare.com/terms/ - nothing in the Self-Serve Subscription Agreement forbids commercial use of free-plan sites; it only forbids collecting card details on a free-plan site (the site has no forms or payment, it only links to itch.io).
- GitHub Pages limits (read 2026-11-20): https://docs.github.com/en/pages/getting-started-with-github-pages/github-pages-limits
- Not verified from the pages: that signing up for a Cloudflare account asks for no payment card. Cloudflare's sign-up asks only for an email and a password as far as is known; if any step asks for a card, stop and tell Claude.

**The address.** `https://<project name>.pages.dev`, for example `https://scoreshaper.pages.dev`. If the name is taken, Cloudflare adds a few random characters. The address you get is the one to put in posts, videos and mails.

**Steps** (the site stays public; the app repository stays private, because you upload only the site folder):
1. Open https://dash.cloudflare.com/sign-up in your browser. Sign up with your email and a password. Confirm the email Cloudflare sends. Skip any offer of a paid plan or a domain.
   You should see: the Cloudflare dashboard.
2. In the left menu click **Workers & Pages**, then **Create application**, then **Get started** under "Drag and drop your files" (the wording may differ slightly; look for "Pages" and "Direct upload").
   You should see: a box asking for a project name.
3. Type the project name `scoreshaper` and click **Create project**.
4. Open the folder `C:\Users\GS\Desktop\Dev\ScoreShaper\ScoreShaper\site` in File Explorer (after the coordinator has merged the site and copied the media). Check that the `media` folder holds `demo.gif`, five `screenshot-*.png` files and six `.mp4` files. Upload only this `site` folder (nothing from the folders above it): drag the **site folder itself** (or a zip of its contents) into the upload box.
   You should see: the file list with `index.html`, six more `.html` files, `style.css` and the `media` folder, and nothing else.
5. Click **Deploy site**, wait until it says the site is deployed, then click the address shown (`...pages.dev`).
   You should see: the ScoreShaper home page with the picture, buttons for the free demo and for buying on itch.io, and six topic links.
6. Check on your phone: open the address, tap two topic pages, tap "Download the free demo" (it opens the itch.io page) and the buy button.
   You should see: each page readable without side-scrolling; the buttons open the real store pages.
7. Send Claude the final address. Claude writes it into the store pages' text, the YouTube descriptions and the post texts.

**To change the site later:** Workers & Pages > scoreshaper > Create deployment > drag the folder > Save and deploy. The address stays the same.
