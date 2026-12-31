# ScoreShaper look research (SS-LOOK-RESEARCH)

Made 2026-12-06 for the overhaul proposal (SS-UX-PROPOSAL). No app change. Every site was read in the built-in browser at
human pace, without an account, a login, a trial or a payment; cookie banners were declined. Nothing was copied: each
finding is described in our own words with its link. "Already in ScoreShaper" notes come from the current guide
(`docs/manual/guide.md` in the app repo, 2026-12-06) so that no finding proposes what exists.

## 1. Coverage of the owner's ten sites

pageflows.com was listed twice by the owner and is counted once.

| Site | Reachable without an account | Not seen (login or payment) | Findings |
|---|---|---|---|
| [kombai.com/gallery/web](https://kombai.com/gallery/web/) | Whole gallery: categories (dashboard, stepper, forms …) and each design's page with its style and layout notes | Nothing for browsing ("Remix" needs an account; not used) | 5 |
| [pixlpin.com](https://pixlpin.com/) | Front page (first 40 designs) and single design pages with their related designs | Everything past the first 40 designs ("Join for free or login to continue") | 3 |
| [uidiscovery.com](https://uidiscovery.com/) | Collections, the dashboard collection with six annotated examples | Pro screens and build prompts ("Go Pro") | 3 |
| [pttrns.com](https://www.pttrns.com/) | Only the front page | All patterns: a (free) account is required, so not seen | 0 |
| [interface-index.com](https://interface-index.com/) | Everything: 345 examples by element (also desktop apps) | Nothing | 5 |
| [madegooddesigns.com](https://madegooddesigns.com/) | Everything: UI screens by state and style, typography articles, contrast checker | Nothing | 7 |
| [mobbin.com](https://mobbin.com/explore/web/ui-elements) | UI element category pages with preview pictures and app names | Single screens and flows (login; Pro for more) | 4 |
| [refero.design](https://refero.design/styles) | Styles page (style names, type and colour cards) and the topic lists | Screens, flows and research mode (login) | 1 |
| [pageflows.com](https://pageflows.com/web/) | Overview pages and each flow's chapter list | The recordings themselves ("Try 3 days" trial) | 1 |
| [component.gallery](https://component.gallery/) | Everything: 60 components with examples from 95 design systems | Nothing | 2 |

The sites show mostly web and phone apps, so the second source (section 2) carries the desktop and music side.

## 2. Windows music programs and Windows design guidance (second source)

| Source | What was read | Findings |
|---|---|---|
| [MuseScore Studio handbook: playback controls](https://handbook.musescore.org/sound-and-playback/playback-controls) | Play, loop, position counters, playback speed | 1 |
| [MuseScore Studio handbook: entering notes](https://handbook.musescore.org/basics/entering-notes-and-rests) | Note input mode and its keys, undo | 1 |
| [Guitar Pro 8: tab player page](https://www.guitar-pro.com/pages/p/53629-lp-guitar-tab-player) | Practice tools: slow down, loop, metronome and count-in, note highlight | 2 |
| [Melodyne: what is Melodyne](https://www.celemony.com/en/melodyne/what-is-melodyne) | Notes found in audio shown and edited as blobs, key/chord/tempo detection | 1 |
| [Audacity manual: Macros](https://manual.audacityteam.org/man/macros.html) | Batch processing with saved command lists, a stated file limit | 2 |
| [dBpoweramp Music Converter](https://www.dbpoweramp.com/dmc) | Batch converter: Explorer right-click "Convert To", folder filters | 1 |
| [Microsoft: WPF Fluent theme (.NET 9)](https://learn.microsoft.com/dotnet/desktop/wpf/whats-new/net90) | Built-in Windows 11 look, light/dark, system accent | 1 |
| [Microsoft: typography in Windows](https://learn.microsoft.com/windows/apps/design/signature-experiences/typography) | Type ramp, minimum sizes, sentence case | 1 |
| [Microsoft: geometry](https://learn.microsoft.com/windows/apps/design/signature-experiences/geometry) and [content spacing](https://learn.microsoft.com/windows/apps/design/basics/content-basics) | Corner radius 4/8 px, spacing 12/16/48 px | 1 |
| [Microsoft: motion](https://learn.microsoft.com/windows/apps/design/signature-experiences/motion) | Durations 83/167/250 ms and easing | 1 |
| [Microsoft: materials](https://learn.microsoft.com/windows/apps/design/signature-experiences/materials) | Mica for the window base, Smoke behind dialogs | 1 |

ScoreShaper already uses the WPF Fluent theme (App.xaml) and Segoe Fluent Icons, and its text sizes (12, 14, 18, 20,
24, 28) sit on the Windows type ramp, so those parts of the guidance are confirmations, not findings.

## 3. Findings

Columns: **Kind** V = visual, F = functional. **Place** = where in ScoreShaper. **Effort** S/M/L. **WPF** = fits WPF as
the app is built. **Owner rule** = touches a rule in HANDOFF.md / SPEC.md section 6 (then it needs the owner's yes).

### 3.1 First run and empty states

| # | Finding | Kind | Place | Effort | WPF | Owner rule | Link |
|---|---|---|---|---|---|---|---|
| F01 | A short "Get started" checklist on the first start (choose songs, Preview, Process, play a part, drag a part into your music program) that ticks itself as the user does each step and can be hidden. Better Stack and Front show this as a panel beside the work, not as extra steps. | F | Front page | M | Yes | Yes: must not add a step to the 3-step Start tab | [mobbin progress indicator](https://mobbin.com/explore/web/ui-elements/progress-indicator) |
| F02 | Dropbox's onboarding ends by doing one real task inside the tour (upload a photo, see it arrive). ScoreShaper could offer "Try it with 3 demo songs" on the first start: it runs Preview and Process on generated demo songs shipped in the zip, so a Demo user sees a result in seconds without choosing a folder. | F | Front page, first start | M | Yes | Owner decision: adds files to the zip (generated demo songs only) | [pageflows Dropbox onboarding](https://pageflows.com/post/android/onboarding/dropbox/) |
| F03 | The empty results area says what will appear there and offers one action. Examples: Mailchimp's empty pages with one button, Plausible's "waiting for the first visit" with a live dot, Onshape's welcome inside an empty table. For ScoreShaper: a faint sample row ("Song - 01 - Intro, 16 bars, Done") with "Choose a songs folder to start". | V+F | Results card before a run | S | Yes | No | [interface-index empty state](https://interface-index.com/element/empty-state/) |
| F04 | Design systems agree that an empty state always offers the way out. When a folder holds no readable songs, the card already names the file types read; it could add the two fixes as buttons right there ("Include subfolders", "Choose file types"). | F | Your songs card | S | Yes | No | [component.gallery empty state](https://component.gallery/components/empty-state/) |
| F05 | Upload boxes state the accepted types and limits under the drop area (Hubs). ScoreShaper does this for types; the Demo could add its limit in the same line ("Demo: 10 songs saved per run"), so the limit is known before the run instead of after it. | F | Your songs card (Demo) | S | Yes | No (Demo stays a separate build) | [interface-index dropzone](https://interface-index.com/element/dropzone/) |
| F37 | A calm success screen after the first real run (Made Good Designs "success" and "celebration" states): "Your first practice parts are ready" with the next two actions (open the folder, drag a part into your music program). Shown once. | V+F | Results card after the first Process | S | Yes | No | [MGD UI states](https://madegooddesigns.com/inspiration/ui/ui-states) |
| F40 | Coach marks: a one-time tip pointing at a new feature (Mobbin lists many apps that do this). Use it once for "drag parts into your music program" and later for the editor and audio import. | V+F | Results table, new features | S | Yes | No | [mobbin UI elements](https://mobbin.com/explore/web/ui-elements) |

### 3.2 Importing files and drag and drop

| # | Finding | Kind | Place | Effort | WPF | Owner rule | Link |
|---|---|---|---|---|---|---|---|
| F24 | dBpoweramp sits in Explorer's right-click menu ("Convert To"). ScoreShaper could offer "Open with ScoreShaper" on a folder. Needs a per-user registry entry, which is a small install step. | F | Explorer | M | Yes | Yes: "no installer" | [dBpoweramp](https://www.dbpoweramp.com/dmc) |
| F39 | Drop areas show their purpose inside a dashed box ("drag and drop or select"). For the new drag-out feature: a drag handle that shows on row hover and a one-line hint above the table ("Drag parts into your music program") until the user has dragged once. | V+F | Results table (drag) | S | Yes | No | [interface-index dropzone](https://interface-index.com/element/dropzone/) |
| F42 | A tree view shows nested folders with counts (component.gallery). The songs folder could show its subfolders with song counts and tick boxes to leave some out, instead of the single "Include subfolders" switch. | F | Your songs card | M | Yes | No | [component.gallery tree view](https://component.gallery/components/tree-view/) |

### 3.3 Progress of a long job

| # | Finding | Kind | Place | Effort | WPF | Owner rule | Link |
|---|---|---|---|---|---|---|---|
| F07 | Tremor's usage panel shows the amount used against the limit and names what it compares with. During a run: "song 15 of 40, about 3 minutes left"; in the Demo a bar "7 of 10 songs saved". ScoreShaper shows "song 15 of 40" and a bar today, without time left. | V+F | Results card during a run | S | Yes | No | [uidiscovery dashboards](https://uidiscovery.com/dashboards) |
| F23 | Audacity states a plain limit for batch runs (no more than 500 files at a time). ScoreShaper could say the expected time before a big run ("about 40 minutes for 1,162 songs"), from its own measured speed, next to Process. | F | Front page, Process | S | Yes | No | [Audacity macros](https://manual.audacityteam.org/man/macros.html) |
| F36 | Skeleton rows (grey placeholders) while something loads, instead of an empty area (Made Good Designs, Refero list it as a standard element). For the preview strip while a big part is read, and for the first rows of a run. | V | Preview strip, results table | S | Yes | No | [MGD UI states](https://madegooddesigns.com/inspiration/ui/ui-states) |
| F46 | Multi-stage jobs show their stages as a short numbered list with the current one marked (Databricks and Front in Mobbin's progress examples). Audio import has clear stages: split into instruments, find the notes, cross-check, your review. | V+F | Audio import | M | Yes | No | [mobbin progress indicator](https://mobbin.com/explore/web/ui-elements/progress-indicator) |

### 3.4 Large result tables

| # | Finding | Kind | Place | Effort | WPF | Owner rule | Link |
|---|---|---|---|---|---|---|---|
| F08 | Finished work is summed up in three or four large numbers above the table (Tidewell's balance cards; Shadcn Admin's metric cards over the list that explains them). ScoreShaper has one line and small chips; after a run the numbers (parts made, songs done, failed, time) could be the first thing seen. | V | Results card after a run | S | Yes | No | [kombai Tidewell](https://kombai.com/gallery/inspirations/dashboards-web-382/) |
| F09 | Status as a small pill with a coloured dot and a word (Tidewell's "Completed / Pending / Declined"). ScoreShaper shows an icon and a word; a pill reads faster in a long list and keeps working in dark mode. | V | Results table, status column | S | Yes | No | [kombai Tidewell](https://kombai.com/gallery/inspirations/dashboards-web-382/) |
| F10 | A search box and filter button sit directly above the table (Tidewell; the shadcn task table in uidiscovery's dashboard collection). ScoreShaper has "Hide skipped" and "Show only failed" but no search: with 1,000 songs a name search is the fastest way to a part. | F | Results table | M | Yes | No | [kombai Tidewell](https://kombai.com/gallery/inspirations/dashboards-web-382/) |
| F20 | Inline row editing (a related design on Pixlpin): change a value in the row itself. For ScoreShaper: rename a part or its section label in the table before Process. | F | Results table after Preview | M | Yes | No | [pixlpin row delete and undo (related designs)](https://pixlpin.com/d/file-list-row-delete-and-undo-interaction) |
| F41 | A context menu on each row (Mobbin's context menu examples). ScoreShaper has "Copy as MIDI"; add Play, Open file location and Open in the default program for the part. | F | Results table | S | Yes | No | [mobbin UI elements](https://mobbin.com/explore/web/ui-elements) |
| F11 | A deleted row turns into a "Deleted … Undo" row for a few seconds (Pixlpin), the same as Made Good Designs' "toast with undo". After "Delete results…" ScoreShaper could show "120 files moved to the Recycle Bin, Undo", which puts them back. Today the user must use the Recycle Bin's own Restore. | F | Delete results | M | Yes | No (Recycle Bin rule kept) | [pixlpin row delete and undo](https://pixlpin.com/d/file-list-row-delete-and-undo-interaction) |

### 3.5 Player, note editor and timelines

| # | Finding | Kind | Place | Effort | WPF | Owner rule | Link |
|---|---|---|---|---|---|---|---|
| F15 | MuseScore's player shows two position counters (time, and bar plus beat), and a click on a counter lets you type where to jump. It loops a selected range between two markers. ScoreShaper's strip shows time only; a "bar 12, beat 3" counter and a loop switch for the part fit a practice tool. | F | Now playing bar, preview strip | M | Yes | No | [MuseScore playback](https://handbook.musescore.org/sound-and-playback/playback-controls) |
| F16 | Guitar Pro sells its player on practice tools: slow down a hard passage, loop it, metronome and count-in. ScoreShaper writes practice-speed files; a live speed choice (70 / 85 / 100 %) and a one-bar count-in in the preview would let a buyer try a speed before writing files. | F | Now playing bar | M | Yes | No | [Guitar Pro tab player](https://www.guitar-pro.com/pages/p/53629-lp-guitar-tab-player) |
| F17 | Guitar Pro highlights each note as it sounds. The strip already has a moving line; the notes under the line could light up, so the eye follows the music. | V | Preview strip | S | Yes | No | [Guitar Pro tab player](https://www.guitar-pro.com/pages/p/53629-lp-guitar-tab-player) |
| F18 | MuseScore's fastest note entry is a mode switch (N), duration keys 1-9, the letters A-G for pitch, arrow keys for a semitone, and unlimited undo. Stage 1 of the coming editor can take the same idea for tab: a mode key, duration keys, fret numbers typed on the selected string. | F | Coming editor | L | Yes | Yes: only the idea; MuseScore's look and texts are never copied | [MuseScore note entry](https://handbook.musescore.org/basics/entering-notes-and-rests) |
| F19 | A visible history of changes that can be rewound (Pixlpin's "version history rewind" among the related designs). For the editor: an undo list the user can step back through. | F | Coming editor | M | Yes | No | [pixlpin row delete and undo (related designs)](https://pixlpin.com/d/file-list-row-delete-and-undo-interaction) |
| F21 | Melodyne shows notes found in a recording as blobs on a pitch grid, for several tracks at once, with key, chords and tempo it detected. ScoreShaper's audio import review can work the same way: found notes on a grid per instrument, unsure notes drawn differently, a click to fix one, the detected key and tempo shown on top. | V+F | Audio import review | L | Yes | No | [Melodyne](https://www.celemony.com/en/melodyne/what-is-melodyne) |

### 3.6 Settings

| # | Finding | Kind | Place | Effort | WPF | Owner rule | Link |
|---|---|---|---|---|---|---|---|
| F22 | Audacity keeps saved command lists in a palette for one-click use. ScoreShaper's presets work the same way; the three to five presets a user runs most could sit as buttons under the list in step 2. | F | Step 2, What to do | S | Yes | No (stays within step 2) | [Audacity macros](https://manual.audacityteam.org/man/macros.html) |
| F26 | Display settings live apart from the work settings (AdminKit's drawer for theme and layout). ScoreShaper follows the Windows light or dark setting when it starts; a small "Look" choice (System, Light, Dark), apart from All settings, would let a user pick and switch at once. | V+F | Gear menu | S | Yes | No | [uidiscovery dashboards](https://uidiscovery.com/dashboards) |
| F38 | Form errors appear under the field with the fix (Made Good Designs "form validation errors"). Check every typed setting (for example Speeds "70, 85, 100") shows its problem in place and never only in a dialog. | F | All settings | S | Yes | No | [MGD UI states](https://madegooddesigns.com/inspiration/ui/ui-states) |

### 3.7 Errors, warnings and confirmations

| # | Finding | Kind | Place | Effort | WPF | Owner rule | Link |
|---|---|---|---|---|---|---|---|
| F12 | A destructive confirm names exactly what happens in its button ("Move 120 files to the Recycle Bin"), not "OK" (Made Good Designs' destructive confirm and delete confirmation). Check "Delete results…" and the exact-copies question. | F | Dialogs | S | Yes | No | [MGD UI states](https://madegooddesigns.com/inspiration/ui/ui-states) |
| F43 | An overview leads straight to the next task (uidiscovery's note on the Refine CRM capture). ScoreShaper's notices already carry the fixing button; failed song rows could add a "What can I do?" link to the guide section for their reason. | F | Results table, failed rows | S | Yes | No | [uidiscovery dashboards](https://uidiscovery.com/dashboards) |

### 3.8 Keyboard use

| # | Finding | Kind | Place | Effort | WPF | Owner rule | Link |
|---|---|---|---|---|---|---|---|
| F13 | A command menu on Ctrl+K searches every action, preset and setting (Vercel in Interface Index; Refero and Made Good Designs list it as a common pattern). Useful once the editor and audio import add many more actions. | F | Whole app | M | Yes | No | [interface-index shortcuts](https://interface-index.com/element/shortcuts/) |
| F14 | Desktop apps print the shortcut next to the action (GitHub Desktop, Loom). ScoreShaper has F5, Ctrl+Enter, F1 and Space; showing them in tooltips and menus, plus a "Keyboard shortcuts" item under Help, makes them findable. | V+F | Buttons, menus, Help | S | Yes | No | [interface-index shortcuts](https://interface-index.com/element/shortcuts/) |

### 3.9 Type, colour, spacing, icons, motion

| # | Finding | Kind | Place | Effort | WPF | Owner rule | Link |
|---|---|---|---|---|---|---|---|
| F27 | Windows' type rules: one font (Segoe UI Variable), sentence case for all text, at least 12 px regular or 14 px semibold, lines of about 65 characters for longer text. ScoreShaper's sizes already follow the ramp; the long notice and setting texts could be held to about 65 characters a line. | V | Notices, All settings, dialogs | S | Yes | No | [Windows typography](https://learn.microsoft.com/windows/apps/design/signature-experiences/typography) |
| F28 | Windows rounds in-page elements by 4 px and dialogs and cards by 8 px, and spaces title, subtitle and body 12 px apart, controls 16 px from their label, nested controls indented 48 px. A spacing check of All settings cards and dialogs against these values. | V | All settings, dialogs | S | Yes | No | [Windows geometry](https://learn.microsoft.com/windows/apps/design/signature-experiences/geometry) |
| F29 | Windows motion is short: 83 ms fades, 167 to 250 ms for things that enter, fast start and slow stop. Rows that appear as songs finish and notices that come and go could use these, and none when Windows' "animation effects" are off. | V | Results table, notices | S | Yes | No | [Windows motion](https://learn.microsoft.com/windows/apps/design/signature-experiences/motion) |
| F30 | Mica (a faint tint of the desktop colour) is meant for the window's base layer, and Smoke (a dark veil) for what sits behind a dialog. The Fluent theme can give ScoreShaper both on Windows 11; check what WPF on .NET 10 offers before promising it. | V | Main window, dialogs | S | Check | No | [Windows materials](https://learn.microsoft.com/windows/apps/design/signature-experiences/materials) |
| F31 | Contrast targets: 4.5 to 1 for normal text and 3 to 1 for large text (Made Good Designs' checker, WCAG 2). Measure ScoreShaper's grey secondary text, chips and notice colours in light and dark against these. | V | All screens | S | Yes | No | [MGD contrast checker](https://madegooddesigns.com/tools/contrast-checker/) |
| F32 | WPF's Fluent theme can use the user's Windows accent colour. Decide whether the main button, progress bar and play line follow the user's accent or one fixed ScoreShaper colour. | V | Main button, progress, strip | S | Yes | Owner decision (the app's own colour) | [WPF Fluent theme](https://learn.microsoft.com/dotnet/desktop/wpf/whats-new/net90) |
| F06 | A step rail marks done steps with a check and the current step more strongly (Kombai's Aurholt booking stepper). ScoreShaper's numbers already turn into green checks; the step that comes next could stand out. | V | Front page, 3 steps | S | Yes | No (3 steps kept) | [kombai Aurholt stepper](https://kombai.com/gallery/inspirations/stepper-web-1/) |
| F47 | Tidewell keeps a left rail for the app's areas and the work beside it. When the editor and audio import arrive, a narrow left rail (Start, Results, Editor, Audio, Settings) holds them without crowding the Start page. | V+F | Main window layout | L | Yes | Yes: Start tab stays at 3 steps | [kombai Tidewell](https://kombai.com/gallery/inspirations/dashboards-web-382/) |

### 3.10 How to show the overhaul proposal to the owner

| # | Finding | Kind | Place | Effort | WPF | Owner rule | Link |
|---|---|---|---|---|---|---|---|
| F33 | Refero sums up each product's look as a card: a large "Aa" in the font and four colour dots, with plain style names ("white with one accent", "premium dark", "calm and soft"). The proposal can offer two or three look directions as such cards. | V | SS-UX-PROPOSAL | S | n/a | No | [refero styles](https://refero.design/styles) |
| F34 | Made Good Designs shows the same screen in eight styles and in light and dark. The proposal can show the same three ScoreShaper screens (Start, results, player) in each direction, light and dark. | V | SS-UX-PROPOSAL | S | n/a | No | [MGD UI states](https://madegooddesigns.com/inspiration/ui/ui-states) |
| F35 | Made Good Designs' list of screen states (empty, loading, success, celebration, toast with undo, destructive confirm, side panel, command menu, form errors) works as a checklist: the proposal shows each ScoreShaper screen in the states that apply. | F | SS-UX-PROPOSAL | S | n/a | No | [MGD UI states](https://madegooddesigns.com/inspiration/ui/ui-states) |

## 4. Ranking

Ranked by effect for a buyer first (a Demo user who decides in the first minutes), effort second (smaller first when the
effect is equal).

| Rank | # | Why it ranks here |
|---|---|---|
| 1 | F02 | A result in seconds on the first start, without choosing a folder |
| 2 | F03 | The first screen tells what will happen and what to press |
| 3 | F01 | Leads a new user to the features that sell (play, drag) |
| 4 | F16 | Practice speed and count-in are what guitarists compare with Guitar Pro |
| 5 | F07 | Time left and the Demo limit remove the two big unknowns of a run |
| 6 | F15 | Bar and beat counter and loop make the preview a practice tool |
| 7 | F10 | Finding one song in a big library |
| 8 | F11 | Undo makes "Delete results" safe to try |
| 9 | F39 | Makes the new drag feature visible |
| 10 | F21 | The audio import stands or falls with its review screen |
| 11 | F18 | The editor's speed decides whether people use it |
| 12 | F31 | Readable text in light and dark for everyone |
| 13 | F26 | Choosing light or dark is expected of a modern app |
| 14 | F14 | Shortcuts that can be found |
| 15 | F37 | A clear end to the first run, with the next action |
| 16 | F08 | The result is visible at a glance |
| 17 | F23 | Honest time before a long run |
| 18 | F04 | A way out of "no songs found" |
| 19 | F05 | The Demo limit known before the run |
| 20 | F17 | The eye follows the music |
| 21 | F12 | Clear buttons on risky questions |
| 22 | F09 | Faster reading of status |
| 23 | F41 | More actions where the user already is |
| 24 | F36 | Calmer loading |
| 25 | F06 | The next step stands out |
| 26 | F22 | Favourite presets one click away |
| 27 | F43 | Help for failed songs |
| 28 | F38 | Errors where they happen |
| 29 | F40 | New features are noticed |
| 30 | F46 | Audio import stages are clear |
| 31 | F27 | Easier long texts |
| 32 | F28 | Even spacing |
| 33 | F32 | The app's colour (owner decision) |
| 34 | F29 | Calm motion |
| 35 | F13 | Needed once the editor adds many actions |
| 36 | F19 | Editor safety |
| 37 | F20 | Small edits without a settings trip |
| 38 | F42 | Finer folder choice |
| 39 | F47 | Layout for the bigger app (owner rule) |
| 40 | F30 | Visual polish, Windows 11 only |
| 41 | F24 | Explorer menu (owner rule: no installer) |
| — | F33, F34, F35 | Not features: they shape how the proposal is shown, and all three are used |

## 5. Top 15: the starting point for SS-UX-PROPOSAL

F02 demo songs on the first start, F03 empty results area, F01 get-started checklist, F16 live practice speed and
count-in, F07 time left and Demo bar, F15 bar and beat counter and loop, F10 search in the results, F11 undo for Delete
results, F39 drag hint, F21 audio review on a note grid, F18 editor keys, F31 contrast check, F26 Look choice, F14
shortcut hints, F37 first-run success. The proposal is shown with F33-F35. F01 and F02 need the owner's yes on the rules
named in their rows.

## 6. Link check (AC-002)

Ten links opened again on 2026-12-06 after writing; each still shows what its finding says: see the list at the end of
this file.

| Link | Findings | Still shows |
|---|---|---|
| component.gallery tree view | F42 | the tree view page with its examples |
| kombai Tidewell dashboard | F08, F09, F47 | the Tidewell dashboard entry |
| pixlpin row delete and undo | F11, F19, F20 | the delete-and-undo design and its related designs |
| uidiscovery dashboards | F07, F10, F26, F43 | the dashboard list with the Tremor, AdminKit and Refine entries |
| interface-index shortcuts | F13, F14 | shortcut examples from GitHub Desktop, Loom and Vercel |
| madegooddesigns UI states | F12, F34-F38 | the states page: undo toast, confirm dialog, command palette, form errors, celebration, loading skeleton |
| MuseScore handbook, playback controls | F15 | position counters, loop playback, measures and beats |
| mobbin progress indicator | F01, F46 | progress examples from Better Stack, Databricks and Front, with a guided tour |
| refero styles | F33 | the style groups white with one accent, premium dark, calm and soft |
| pageflows Dropbox onboarding (Android) | F02 | the onboarding tasks flow with a photo upload |
