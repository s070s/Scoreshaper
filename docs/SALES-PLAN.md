# ScoreShaper – sales plan

Written 2026-10-28 from the live store dashboards. Remove this file when every step is done or dropped (the results
belong in release/STORE-LISTING.md; open work is in C:\Users\GS\Desktop\handoffs\ScoreShaper\TASKS.md).

## 0. Update 2026-11-06: strangers-only push

**Numbers (itch.io, 30 days):**
- 7 views and 2 collections, but 0 downloads (the demo included) and 0 sales.
- Every visit came from itch.io itself: the guitar tag list (2), "new and popular", "newest" and a search for
  "Scoreshaper".
- In the guitar tools list ScoreShaper is 51st of 53 (page 2), because itch.io sorts by popularity.

**What the owner decided:**
- Only strangers for now: no teacher mails, no personal contacts (task SS-1-TEACHERS waits).
- No Microsoft Store for now (SS-MSIX-* wait). For later: joining is free for individuals since September 2025, and
  the Store keeps 15 % of each paid sale.
- New videos: the demo for 1.2.0, 3 short videos titled by task and a looping GIF.
- The 25 % launch discount (WELCOME25) starts on the day of the first post.

**Targets after 4 weeks of posts** (taken from the 2026-11-06 research; there is no platform-wide number for
itch.io):

| Measure | Target | Benchmark |
|---|---|---|
| Visits from outside itch.io and Gumroad | 100 or more | 7 in the first 30 days, none from outside |
| Demo downloads per visit | 15 % or more | Under 10 % = the page does not convince (section 9) |
| Purchases per visit | 5 % or more | One itch.io seller about 2 %; Gumroad average about 3 %, best pages 8–12 % |

Visitors buying at 20 % was asked for, but no source shows strangers buying at that rate; such rates come only
from people who already know the seller. The page, the covers and the texts are built to reach the top of the
normal range instead.

**Done for this push:**
- Readable covers showing a printed sheet and "Free demo available" (`release/make-images.ps1`).
- Every paste-ready text in release/STORE-LISTING.md section 9: the itch.io top section and install text,
  2 devlogs, YouTube texts, posts per group, directory listings, the discount line and the demo email.
- The 1.2.0 demo video (60 s) and 3 short videos by task (33 s each), all in 16:9 and 9:16, in `release/video`
  (not in Git), plus a 9-second looping GIF `release/images/demo-loop.gif` (1.1 MB). Only demo songs are shown.

The owner's steps are tasks SS-0-ITCH to SS-9-DECISION in the handoffs TASKS.md, in that order.

## 1. Where things stand (2026-10-28, three weeks after launch)

| | Gumroad | itch.io |
|---|---|---|
| Page views (30 days) | 8 (4 from Greece = the owner) | 4 |
| Downloads / sales | 0 / 0 | 0 / 0 |
| Traffic sources | Only "direct" (the owner) | itch.io search for "Scoreshaper" and "new tools" lists, 1 visit each |
| Version buyers get | **1.1.0** (old zip, 59.5 MB; page says "Version 1.1.0", "60 MB") | 1.2.0 (65 MB) |
| Pictures | 1 cover, no screenshots, no video | 6 screenshots, no video |
| Discover / search | Category "Other", **no tags**; Discover needs a first real sale plus a risk review (about 3 weeks) | Tags set; not found in a search for "guitar pro" |
| Launch discount | LAUNCH (USD 5 off) expired 2026-10-21 without a single visitor | Launch sale ended 2026-10-21 |

A Google search for "ScoreShaper guitar pro" finds nothing about the product.

**Diagnosis:** the problem is traffic, not the product, the price or the page. Nearly nobody outside has seen
ScoreShaper yet, so there is no data on whether the page sells. Old task 1, promotion (video on YouTube, posts in guitar
communities) was never done. Everything below is ordered by how much it moves sales per hour of work.

**Why the product can sell:** Guitar Pro 8's only batch tool converts old Guitar Pro files to the new format; it cannot
split, transpose, retune, make practice speeds or catalog a folder. None of the first 30 music tools on itch.io does
this either. Guitar Pro itself costs about USD 70, so USD 19 (Gumroad: EUR 15) for an add-on is reasonable.

**What no plan can promise:** a number of sales. What this plan does guarantee is that every step is measured, so after
4 weeks you know whether the remaining problem is traffic, the page or the price, and what to change.

## 2. Step 1 – Fix the store pages (today, about 1 hour, owner)

Do these before sending anyone to the pages; the first visitors are the most valuable ones.

**Gumroad (gumroad.com/products → ScoreShaper → Edit):** done 2026-10-28 (1.2.0 zip, version and summary, new top
section, FAQ, checksum, category Guitar, 10 tags, cover gallery with the demo video and screenshots 1–6). Left over: the
page shows "Video link provided after purchase" although Content holds only the zip; if it is still there on
2026-10-30, re-save the Content tab or ask Gumroad support. Open questions (2026-10-29): did the owner remove the
license key from the paid product's Content tab (then update STORE-LISTING.md section 5)? Should itch.io drop from
USD 19 to about USD 17 to match the Gumroad EUR 15?
1. **Content** tab: replace `ScoreShaper-1.1.0-win-x64.zip` with `release/out/ScoreShaper-1.2.0-win-x64.zip`.
2. **Product** tab:
   - Additional details: Version **1.2.0**; Summary "A Windows program (zip, 65 MB) with a quick start guide.
     One-time purchase, free 1.x updates."
   - Cover: add the 7 screenshots from `release/images` (results, split, tracks, duplicates, pitch, library, sheet)
     after the cover, and the YouTube video link once Step 3 is done (Gumroad covers take several images and a
     YouTube link).
   - Description: put the 3-step "how it works" and the 3 headline uses (Step 5) above the long feature list, and add
     the FAQ from STORE-LISTING.md section 3 (the Windows warning answer matters most).
   - Description: add the SHA-256 line from `release/out/ScoreShaper-1.2.0-win-x64.zip.sha256.txt`.
3. **Share** tab: Category **Music & Sound Design** (not "Other"); the 10 tags: guitar pro, midi, tablature, guitar,
   practice, transpose, retune, midi to tab, musicxml, batch. Ratings display stays on (Discover needs it).
4. **Checkout → Discounts:** done 2026-10-28: the price is now EUR 15 and every old code was removed (the USD code
   LAUNCH5 no longer matched); a new code comes with the promotion push (Step 4).

**itch.io (Edit tool):**
1. "Gameplay video or trailer": the YouTube link from Step 3.
2. Screenshots: add `screenshot-7-sheet.png` (printed sheets are the most visual feature).
3. Uploads: add `release/images/sample-sheet.pdf` and tick **"This file is a demo and can be downloaded for free"**,
   named "Sample practice sheet (free)". Later the free demo program from Step 2 goes here too.
4. Description: the same top section as Gumroad (Step 5) and the download/install text from STORE-LISTING.md section 5.

## 3. Step 2 – Free demo version (this week, Claude builds it, owner uploads)

Built 2026-10-28: `pwsh release/make-release.ps1 -Edition Demo` makes `release/out/ScoreShaper-Demo-1.2.0-win-x64.zip`
(how it works: README, "Make a release"). Uploaded the same day: itch.io demo file and the free Gumroad product
s070s.gumroad.com/l/xtgmtj (see STORE-LISTING.md section 5).

An unknown, unsigned program for USD 19 / EUR 15 with zero reviews, which Windows warns about, is a hard first purchase. A free
demo lets people see their own songs come out right, which is the strongest argument this product has.

- **Suggested limit:** every preset and setting works, Preview is unlimited, Process saves at most **10 songs per run**
  (the report says "Demo version: 10 of 120 songs were processed … the full version processes every song at once" with
  the store link). Changed from 3 to 10 on 2026-10-28 (owner's choice): enough to judge the results on real songs, still
  far from a whole library.
  No time limit, no nag screens.
- Built from the same code with a build switch (`ScoreShaper-Demo-1.2.0-win-x64.zip`), so there is one code base;
  the full version is unchanged. The app does not check license keys (decided earlier), so the demo must be a separate
  build, not an unlock.
- Upload: itch.io as a demo file (free download), Gumroad as a separate free product ("ScoreShaper Demo", price 0+)
  that links to the paid one. A free Gumroad product also collects emails of interested people (Step 7).

## 4. Step 3 – Video (this week, about 1 hour, owner)

The 59-second demo videos already exist in `release/video` and were never published.

1. YouTube: upload `ScoreShaper-demo-16x9.mp4`. Title like "Split Guitar Pro songs into practice loops
   automatically (batch, free demo)"; description: what it does in 3 lines, both store links, the trademark note.
   Search titles beat brand names: people search for the task, not for "ScoreShaper".
2. YouTube Shorts, TikTok and Instagram Reels: `ScoreShaper-demo-9x16.mp4` with music added in the app.
3. Put the YouTube link on both stores (Step 1).
4. Later, one short video per headline use (Step 5), 30–60 s each, screen recording with a real (own or public
   domain) song: "Retune 300 songs to Drop D in one click", "MIDI file to guitar tab", "Printable practice sheets for
   every riff". Each is its own search hit.

## 5. Step 4 – Promotion push (weeks 1–4, owner, about 30 minutes a day)

Start this only after Steps 1–3, so visitors land on a complete page with a free demo.

**New launch discount:** Gumroad code **WELCOME25** (25 % off, EUR 11.25) and an itch.io sale of 25 %, both for
14 days from the first post. A deadline gives people a reason to buy now.

**Where the buyers are** (read every group's rules first; say openly that you made the tool; answer every comment):

| Where | What to post |
|---|---|
| Reddit r/GuitarPro | "I made a tool that batch-splits Guitar Pro files into practice loops – free demo, feedback welcome" plus a short GIF or the video |
| Reddit r/guitarlessons, r/LearnGuitar | Practice angle: "How I practise riffs: every song cut into 4-bar loops at 70/85/100 % speed" (text about the method, tool mentioned at the end) |
| Reddit r/metalguitar, r/Bass, r/drums | Retune angle: "Whole tab folder to Drop D / Eb standard while every note keeps its pitch" |
| Reddit r/WeAreTheMusicMakers, r/midi | MIDI to tab, MIDI splitting by section |
| Guitar Pro / Songsterr / Ultimate Guitar forums, MuseScore forum (MusicXML) | Tools or software boards only |
| Facebook groups for Guitar Pro users and for guitar teachers | Teacher angle: printable sheets and practice loops for students |

Reddit expects about 9 helpful comments for every post about your own product; a new account that only posts its own
link gets removed. Spend the first days answering questions in these groups.

**Guitar teachers (direct, highest value per contact; on hold since 2026-11-06, strangers only):** write to 20 guitar teachers who sell lessons online or run
YouTube channels with Guitar Pro tabs. Offer a free full copy (Gumroad 100 % code, 1 use each) in exchange for honest
feedback. One teacher who shows it to students is worth more than many posts. Offer the USD 49 teacher license
(STORE-LISTING.md section 2) as a Gumroad version once a teacher asks for it.

**Free listings that keep bringing visitors (one hour, once):** AlternativeTo (as an alternative to Guitar Pro,
TuxGuitar and MuseScore, with the "batch" and "MIDI to tab" tags), the KVR Audio product database, and download sites
for Windows tools (Softpedia, MajorGeeks) with the free demo.

**itch.io:** post a devlog for 1.2.0 and one for the demo; each devlog appears in itch.io feeds and brings visitors.

## 6. Step 5 – Page text: lead with three uses, not 40 features

The current description lists every feature with equal weight. Visitors decide in seconds, so the top of both pages
should be (the full feature list stays below):

> **Practise smarter with the Guitar Pro files you already have.**
> 1. **Practice loops in one click** – every song cut into its sections or 4-bar loops, each riff once, at 70, 85
>    and 100 % speed, with printable notes-and-tab sheets.
> 2. **Your whole folder in your tuning** – retune or transpose hundreds of songs to Drop D, Eb standard or any key;
>    every note is checked so nothing comes out unplayable.
> 3. **MIDI to tab and a clean library** – MIDI files become tablature; duplicates found; a sortable catalog by key,
>    tuning, tempo and difficulty.
>
> How it works: 1. pick your songs folder · 2. pick what to do (42 ready-made presets) · 3. press Preview, then
> Process. Your original files are never changed.
>
> **Try it free:** the demo processes 10 songs per run with every feature.

## 7. Step 6 – Microsoft Store (on hold since 2026-11-06, owner's choice; Claude builds the package, owner submits)

The "Windows protected your PC" warning scares buyers away. Code signing for individuals through Microsoft's own
service is only offered in the USA and Canada, and a paid certificate costs about USD 150–300 a year. The Microsoft
Store solves it for free:

- Individual developer accounts are free since 2025 in nearly 200 markets (ID and selfie check).
- Store apps are signed by Microsoft, so no warning; the Store has a built-in free trial and its own search, where
  people type "guitar pro" or "guitar tab".
- Needs an MSIX package of the app (Claude can add this to `release/` as a script) and a Store listing with the same
  texts and screenshots. Check the current Store fee for paid apps when submitting.

## 8. Step 7 – Keep the people who come

- Gumroad: the free demo product collects emails; send one email when 1.3 comes out and one at the next sale.
- Ask the first buyers personally for a rating (never buy your own product or write fake reviews; both stores treat it
  as fraud). Publish the "Review request after 3 days" workflow when Gumroad allows it (task SS-1B).
- Put every question a buyer asks into the FAQ on both pages.

## 9. Measure and decide (every Monday, 10 minutes)

Write down for each store: page views, demo downloads, sales, and the top 3 traffic sources (Gumroad Analytics;
itch.io Dashboard → Analytics). Then:

| After 4 weeks of promotion | Meaning | Next step |
|---|---|---|
| Fewer than 300 page views | Still a traffic problem | More videos per use and more communities; consider a small paid test only after the first sales |
| 300+ views, few demo downloads (under 10 %) | The page does not convince | Rewrite the top of the page, better first image or GIF |
| Many demo downloads, under 3 % of them buy | The demo or the price is the issue | Ask demo users what stopped them; try a lower limit (5 songs) or the price at EUR 12 / USD 14 |
| 1–3 % of page views buy | Normal for paid tools | Scale up what brought the buyers |

## 10. What not to do now

- **No new features** until visitors exist; ScoreShaper already does more than buyers can see.
- **No translations yet** (task SS-2): first prove that English pages sell.
- **No paid ads yet:** without a single sale there is no conversion rate to judge an ad by.
- **No price cut below EUR 12 / USD 14:** cheap tools look less trustworthy, and the demo removes the risk instead.
- **No Mac version** until Windows sales show demand.
