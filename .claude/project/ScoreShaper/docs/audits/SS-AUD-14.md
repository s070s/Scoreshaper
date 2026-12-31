# SS-AUD-14: The Windows warning and every free way to remove or soften it

Date of this audit: 2026-11-20. Product version looked at: ScoreShaper Demo 1.2.1 (zip from `release/out`). Nothing in the product repo was changed (`git status -sb` there prints only `## main...origin/main`). No Windows security, SmartScreen, Defender or ESET setting was changed. No file was downloaded from any store and nothing was uploaded to any service.

## 0. The short version (for the owner)

- **What the buyer sees today:** after unzipping and double-clicking `ScoreShaper.exe`, Windows shows a blue box "Windows protected your PC" with the words "Microsoft Defender SmartScreen prevented an unrecognized app from starting. Running this app might put your PC at risk." The buyer must click **More info**, then **Run anyway** (2 extra clicks). The second start shows nothing (measured). Before that, the browser may show its own warning on the zip (from Microsoft's and Mozilla's help pages, not measured).
- **No free route removes this warning for the zip on itch.io and Gumroad.** The only free fix is a signature, and every signature costs money or is for open-source projects only. The "reputation" Windows builds up on its own needs "several weeks and hundreds of clean installs" and starts again from zero with every new version of an unsigned file.
- **One free route removes it completely: the Microsoft Store.** Microsoft signs the package itself, for free. Registration is free for individuals (since September 2025, ID and selfie check). The Store keeps 15 % of each sale made through its payment system (USD 2.55 of USD 17). Your belief that it costs money is out of date.
- **One real danger the texts do not mention:** on Windows 11 PCs with "Smart App Control" switched on, an unsigned program is blocked with no "Run anyway" button at all (Microsoft's own FAQ: "no way to bypass ... for individual apps"). Those buyers cannot start the app. I could not test this (Smart App Control is off on this PC).
- **What to do now, at zero cost:** put a short, honest explanation with a picture of the two clicks before the download button on itch.io and Gumroad, fix three wrong promises in today's texts, and decide whether to reopen the Microsoft Store (recommendation in section 8).

## 1. What was measured and what comes from documents

| Part | Source | Date |
|---|---|---|
| Mark of the Web on the zip and on extracted files (Expand-Archive vs the Explorer zip folder copy) | Measured on this PC | 2026-11-20 |
| "Windows protected your PC" box, its texts, "More info" view, click count, second start | Measured: started the exe through `explorer.exe` (same code path as a double-click), read texts with UI Automation, screenshots | 2026-11-20 |
| Old-style "Open File - Security Warning" box | Measured: started the exe with PowerShell `Start-Process` | 2026-11-20 |
| Antivirus reaction | Measured, limited (see 2.5) | 2026-11-20 |
| Browser download warnings (Edge, Chrome, Firefox) | Documents only: Microsoft Learn Edge page, Google Chrome help, Firefox help (web archive copy of the Mozilla page, the live page blocks automatic reading) | 2026-11-20 |
| Store download steps (itch.io, Gumroad) | The live Gumroad demo and full pages were read (public pages, GET only). The itch.io page and itch.io docs answered "429 Too Many Requests" and were not read; itch.io text comes from `release/STORE-LISTING.md`. Gumroad's help centre needs JavaScript and was not readable. | 2026-11-20 |
| All route verdicts, prices, shares | Official pages, URL and date given per row in section 4 | 2026-11-20 |

Limits of the measurement: one PC (Windows 11 build 26300, version 26H2, Home), one account, Windows Defender service running, ESET installed per machine notes (its service was not visible to my query), Smart App Control **off** (registry value `VerifiedAndReputablePolicyState` = 0, read only), SmartScreen at its default. The Mark of the Web was written by me with `ZoneId=3` and `HostUrl=https://s070s.itch.io/scoreshaper/file/demo`; a real browser writes the real download address (I did not download, so the real hosts of the two stores were not observed; the Gumroad page itself serves pictures from `public-files.gumroad.com`). SmartScreen decided on the file itself, so the host name should not change the dialog, but this is predicted, not measured.

## 2. The buyer's path today

### 2.1 Step list with click counts

| # | Step | Clicks | Source |
|---|---|---|---|
| 1 | Open the store page, find the download. itch.io: "Download demo". Gumroad: the free product asks for the "pay what you want from 0" step first. | not measured | store pages |
| 2 | Browser asks about the zip (see 2.2). | Edge up to 4, Firefox 2, Chrome about 2 | documents |
| 3 | Unzip: right-click the zip, Extract All, Extract. | 3 | guide wording; the copy through the Explorer zip folder was measured |
| 4 | Double-click `ScoreShaper.exe`. | 1 | measured |
| 5 | "Windows protected your PC": **More info**, then **Run anyway**. | 2 | measured |
| 6 | The program opens as "ScoreShaper Demo 1.2.1" within a few seconds of "Run anyway" (window present at the first check). | 0 | measured |
| 7 | Second start: no box, program opens. | 0 | measured |

Windows' part alone: 1 double-click plus 2 extra clicks = 3. With browser and unzip steps, a buyer needs about 9 to 11 clicks before the first screen of ScoreShaper, 4 to 6 of them only because of warnings (step 2 plus step 5).

### 2.2 Browser warnings on the zip (documents only)

| Browser | What the document says | Way through | Source (read 2026-11-20) |
|---|---|---|---|
| Edge | Files with an unknown reputation "show a warning to let the user know that the download doesn't have a known footprint and advise caution". | "... | Keep | Show More | Keep anyway" (4 clicks) | https://learn.microsoft.com/en-us/deployedge/microsoft-edge-security-smartscreen |
| Chrome | A download can be stopped as "Suspicious: An uncommon or unfamiliar file" (also a zip). The file is removed from the list after one hour if the buyer does nothing. | Choose to download anyway (exact menu not in the document); Chrome says "take download warnings seriously" | https://support.google.com/chrome/answer/6261569 |
| Firefox | On Windows the online check "will only be performed ... for those downloaded files that don't have a known good publisher". An uncommon file stays under a temporary name until the buyer chooses "Allow download". | Click the item in the Downloads panel, then "Allow download" (2 clicks) | https://support.mozilla.org/en-US/kb/how-does-phishing-and-malware-protection-work (web archive copy) |

The exact wording the three browsers show on screen was not captured (no download was made). The wording of Edge, Chrome and Firefox warnings is generated by the browser and changes between versions.

### 2.3 The first start (measured)

Screenshot: `SS-AUD-14/explorer-1-dialog.png`

*(picture removed 2026-12-06: First view)*

Texts read from the window (UI Automation): title "Windows protected your PC"; "Microsoft Defender SmartScreen prevented an unrecognized app from starting. Running this app might put your PC at risk."; link "More info"; button "Don't run". Only **Don't run** is a button here; **Run anyway** is hidden behind the link, which is the reason for the two clicks.

Screenshot: `SS-AUD-14/explorer-2-more-info.png`

*(picture removed 2026-12-06: More info view)*

After "More info": "App: ScoreShaper.exe", "Publisher: Unknown publisher", buttons **Run anyway** and **Don't run**.

**Most frightening wording:** "prevented an unrecognized app from starting. Running this app might put your PC at risk" together with "Publisher: Unknown publisher" and the fact that the only visible button says "Don't run". The browsers' "dangerous" and "may be dangerous" wording (Chrome help, Edge "Keep anyway") is as frightening and comes first.

### 2.4 Mark of the Web: which unzip method keeps it (measured)

| Method | Mark on `ScoreShaper.exe` | Warning on start |
|---|---|---|
| Explorer's zip folder (I used its shell copy, which Extract All is built on; I did not click through the Extract All wizard) | kept (`ZoneId=3`, 125 bytes) | yes, the blue box |
| PowerShell `Expand-Archive` | dropped | no box, program opened |
| "Run anyway" clicked | the mark was **removed from that one exe** (the stream was gone afterwards); the other files kept theirs | none on the second start |

Meaning: the box really is shown once per downloaded copy, as the texts say. It comes back with every new version, because a new download carries a new mark and a new hash.
Do not tell buyers to unzip with tools that drop the mark: it would be advice to get around a Windows protection (business rule BR-004). It is recorded here only as a finding.

### 2.5 Old-style box when another program starts the exe (measured)

Starting the same exe with PowerShell `Start-Process` showed a different, older box and no SmartScreen box: "Open File - Security Warning", "The publisher could not be verified. Are you sure you want to run this software?", Publisher "Unknown Publisher", buttons **Run** and **Cancel** (screenshot `SS-AUD-14/ps-shellexecute-security-warning.png`). A buyer meets it when a file manager or a script starts the exe instead of Explorer. One click ("Run"), no "More info". Useful for support answers.

*(picture removed 2026-12-06: Old style box)*

### 2.6 Antivirus (measured, limited)

No antivirus window, notice or quarantine appeared during the copy, the extraction or any of the four starts. Windows Defender's service was running; ESET is installed per machine notes, but its service was not visible to my query, so I cannot say it was active. One PC with one product proves little: other buyers use other antivirus programs, and unsigned self-contained .NET programs are a known source of false alarms. Nothing here was uploaded to a scanning service.

### 2.7 First screen of the app

The window title is "ScoreShaper Demo 1.2.1", buttons "Help ?" and "Buy the full version". It does not mention the warning (it is not needed after the start). Screenshot: `SS-AUD-14/first-screen.png`.

## 3. Findings

| ID | Severity | Finding | Evidence |
|---|---|---|---|
| SS-AUD-14-01 | Critical (for the affected buyers) | On Windows 11 PCs with Smart App Control on, the unsigned exe is blocked and there is no "Run anyway". No text anywhere says so, and the refund text does not mention it. Share of buyers affected unknown. Not tested here (Smart App Control off on this PC). | https://support.microsoft.com/en-us/windows/smart-app-control-frequently-asked-questions-285ea03d-fa88-4d56-882e-6698afdb7003 (read 2026-11-20): unsigned and not known to the cloud service = blocked; "There is currently no way to bypass Smart App Control protection for individual apps." |
| SS-AUD-14-02 | High | The explanation is far from the download button. On the Gumroad pages it is the first line of the FAQ at the very bottom, after about 70 lines of feature text; there is no picture. A buyer meets the warning before reading it. | Gumroad demo and full pages, read 2026-11-20; `release/STORE-LISTING.md` section 9a for itch.io |
| SS-AUD-14-03 | High | Wrong promise in 5 places: "the warning goes away as more people use it" / "appears only once". For an unsigned file Microsoft says reputation starts again with each new version, there is no way to ask for a review, and the build-up needs "several weeks and hundreds of clean installs". With almost no downloads it will not go away. The measured fact is smaller: the box shows once per downloaded copy. | https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation (read 2026-11-20); texts: Gumroad FAQ, `release/STORE-LISTING.md` lines 18-20, 150, 208, 298-299, `docs/manual/guide.md` lines 13-14 and 214-215, `release/QUICK-START.txt` lines 16-17 |
| SS-AUD-14-04 | Medium | The browser warning on the zip (2 to 4 clicks, before Windows) is mentioned nowhere. A buyer who gives up there never reaches the Windows box. | section 2.2 |
| SS-AUD-14-05 | Medium | The explanation says "because few people have downloaded the program" but never says the plain fact that decides trust: the program is not signed, so Windows shows "Unknown publisher". The honest short reason is also the more convincing one. | section 2.3 |
| SS-AUD-14-06 | Medium | Four different wordings of the same explanation (store FAQ, guide, QUICK-START, itch.io install field) with different reasons ("new file", "few people", "not signed yet"). | files above |
| SS-AUD-14-07 | Medium | `release/STORE-LISTING.md` section 7 says the Microsoft Store needs "a developer account (one-time fee)". Out of date: registration is free for individuals since September 2025. | https://learn.microsoft.com/en-us/windows/apps/publish/whats-new-individual-developer (read 2026-11-20) |
| SS-AUD-14-08 | Medium | No file-scan result a buyer can check; only the SHA-256 is given, with no sentence on how to compare it. The checksum itself is correct: it matches `release/out/*.zip.sha256.txt` for both 1.2.1 zips (and the Gumroad pages show the same two values). | `sha256sum` of both zips, Gumroad pages |
| SS-AUD-14-09 | Medium | Every new exe build restarts the build-up (and any Microsoft Store route needs its own submission). Releases that only change text should not rebuild the exe. The zip's text files (`QUICK-START.txt`, the guide) are separate from the exe, so this is possible. | smartscreen-reputation page; `release/make-release.ps1` lines 31-44 |
| SS-AUD-14-10 | Low | The old-style "Open File - Security Warning" (Run / Cancel) is unknown to support texts. | section 2.5 |
| SS-AUD-14-11 | Info | Trust signs already present and correct: "No installation required", "No internet connection required", "No account required", "Works offline", "It collects no data", the SHA-256 and the trademark note. Missing from the pages: "no administrator rights" and the unsigned reason. | Gumroad pages |
| SS-AUD-14-12 | Info | itch.io's own desktop app installs the zip itself and the zip already contains `.itch.toml`. It may start the exe without the Mark of the Web (so without the box). Not measured: needs a download through the app and a mark check. | `release/make-release.ps1` line 38; section 4 row 8 |

## 4. Routes judged

Cost rule: only zero-cost routes can be recommended. "Share" = share of each sale a store keeps (not a payment). All pages read on 2026-11-20.

| # | Route | Verdict | Cost | Share of sale | Effect on the warning, work, timing | Source |
|---|---|---|---|---|---|---|
| 1 | **Microsoft Store, MSIX package** | **Works. Only free route that removes the warning completely**, also on PCs with Smart App Control. Zip stays on both stores; the warning stays there. On hold by owner. | zero (registration free for individuals since Sept 2025; Microsoft signs the package) | 15 % with Microsoft's payment system (USD 2.55 of 17); 100 % kept if the app uses its own payment and is not a game (policy wording, unclear for a key bought outside) | Store installs never show SmartScreen. Agent: package script (task SS-MSIX-SCRIPT), privacy page. Owner: account, identity check, listing, submit. Certification up to 3 business days each time; listing appears about 15 minutes later; every update is a new submission. | https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options ; .../smartscreen-reputation ; .../publish/get-started ; .../publish/publish-your-app/msix/app-certification-process |
| 1a | Store account type | Open question. The **individual** account is described for distribution "not in relation to their business, trade, or profession". The **company** account is for freelancers selling "in relation to their business" and needs business verification (D-U-N-S number or an official business paper, 2 to 5 business days) and an email on the business's own domain. An individual account cannot be changed to company later. Microsoft's pages do not say outright whether an individual account may sell a paid app; only Microsoft support can say. A free "ScoreShaper Demo" listing is the lowest-risk start. | both accounts free; company route needs a registered Greek business (SS-1D) and a domain (a domain costs money, so the company route is probably **excluded** unless a free work email on an existing domain exists) | n/a | Owner decision after asking Microsoft support (free, no sign-up by me). | https://learn.microsoft.com/en-us/windows/apps/publish/partner-center/open-a-developer-account |
| 1b | Store: Demo as separate free listing or trial | A free "ScoreShaper Demo" listing needs no code. A Store trial is either time-limited (1, 7, 15 or 30 days, full app, no code) or unlimited and then needs code that reads the Store licence to hold back features (not the "10 songs per run" limit as is). | zero | none on a free app | Choose the separate Demo listing. | https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/price-and-availability |
| 1c | Store policy items to plan for | Privacy policy URL is required if the product accesses or collects personal information or "if otherwise required by law" (policy 10.5.1); ScoreShaper collects nothing, so a short public page is enough and safest. Policy 10.8.1: non-game PC products may use a "secure third-party purchase API"; whether a key bought on Gumroad or itch.io qualifies is decided at certification (so the safe Store plan is the free Demo listing, with the paid app sold on the two stores or by Microsoft's payment at 15 %). Settings stay in the real AppData folder on Windows 10 1903+, so a Store install can read the zip version's settings (task brief; not re-read). | zero | see 1 | Test Settings, Watch folder, Recycle Bin option and logs in a package before any submission. | https://learn.microsoft.com/en-us/windows/apps/publish/store-policies |
| 2 | **winget** (Windows Package Manager community repository) | **Partly useful, low reach.** For the repository's own source, winget changes the mark after the hash matches, so `winget install` of a verified package should show no box (stated by Microsoft staff in an issue, 2024; not tested here). But: it needs a **stable public HTTPS download link** (the stores' links are not stable; a public GitHub release of the demo would be needed), only free-to-download packages fit (the Demo), every package is scanned and "a package flagged by any scan cannot be accepted" (the risk of false alarms for an unsigned single-file .NET exe), zip with a nested exe is allowed. Audience: people who use a command line, few guitarists. Does not help Smart App Control. | zero | none | Agent: manifest. Owner: a GitHub account and a public place for the zip (the product repo is private). Validation takes days; each version = new pull request. | https://learn.microsoft.com/en-us/windows/package-manager/package/windows-package-manager-policies ; https://raw.githubusercontent.com/microsoft/winget-pkgs/master/doc/Policies.md and doc/Validation.md ; https://github.com/microsoft/winget-cli/issues/4176 |
| 3 | **itch.io desktop app** | **Possibly removes the box for buyers who install through the app.** The itch app downloads and starts files itself, not through a browser, so no Mark of the Web is expected; the zip already has `.itch.toml`. **Not verified** (itch.io pages blocked me with 429; no download allowed). Buyers who download the zip in a browser still get the box. Needs a one-time test by the owner: install the demo with the itch app, then check the mark. | zero | none beyond itch.io's own | Owner test, 10 minutes. If it works: one sentence on the itch page ("easiest: install with the itch app"). | https://itch.io/docs/itch/ (not readable on 2026-11-20) |
| 4 | **SmartScreen reputation build-up** | **Free but not controllable.** It builds from download volume and clean results; no fixed number; "several weeks and hundreds of clean installs from a wide audience"; unsigned files start from zero with **every** new version; "There is no need (or mechanism) to manually submit a file for SmartScreen reputation review for consumer endpoints." With a handful of downloads a month it will not happen. Rule: change the exe as seldom as possible. | zero | none | Nothing to build; release discipline only. | https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation |
| 5 | **Submit the file to Microsoft for analysis** | **Does not remove the box.** The portal is for suspected malware and wrongly flagged files (false positives); it needs a sign-in; email submissions are not accepted. Microsoft says for SmartScreen on consumer PCs there is no review mechanism. It uploads the product to a third party: needs the owner's yes first. Use only if a real detection appears. | zero | none | Owner only (sign-in). | https://learn.microsoft.com/en-us/microsoft-365/security/intelligence/submission-guide ; smartscreen-reputation page |
| 6 | **Defender false-positive submission** | **Only for a real false alarm**, same portal as row 5. Winget uses the same portal for flagged packages. Nothing to do today (no detection seen). | zero | none | Owner only, if needed. | https://learn.microsoft.com/en-us/defender-endpoint/defender-endpoint-false-positives-negatives |
| 7 | **Installer instead of zip** | **Worse.** An unsigned installer gets the same SmartScreen box and, when it asks for administrator rights, an extra Windows prompt with "Unknown publisher". An MSI/EXE sent to the Store is not re-signed by Microsoft and needs a bought certificate; only MSIX is free. The unzip-and-run design is itself a trust sign ("no installer, no administrator rights"). Keep the zip. | zero | none | none | .../code-signing-options (the Store MSI/EXE row) |
| 8 | **Self-contained or framework-dependent** | **No gain.** The box depends on the exe file hash and the missing signature, not on its size. A framework-dependent exe would add a ".NET 10 Desktop Runtime must be installed" step for buyers (a second download from Microsoft) and does not avoid the box. The current single self-contained exe (about 157 MB, zip about 68 MB) is simplest. Single-file self-extracting programs can raise antivirus false alarms; none seen on this PC. | zero | none | none | .../smartscreen-reputation ; measured exe size and zip contents |
| 9 | **Explaining text and picture on the pages and in the guide** | **Works to soften, zero cost, can be done today.** Does not remove the box; reduces fear and abandonment. Proposed texts in section 6. | zero | none | Agent: texts and picture. Owner: paste on the two stores. | this report |
| 10 | **Hash and scan results as trust signs** | Already: SHA-256 on both Gumroad pages. Add: how to compare it (one line). A scan result a buyer can check needs a file upload by the owner to a service such as VirusTotal; that is the owner's yes (the product leaves the PC). A hash lookup by me would only say "unknown" for a new file. | zero | none | Owner decision. | n/a |
| 11 | **Unzip with another tool or "Unblock" the zip** | **Not allowed as advice.** A tool that drops the mark (measured: `Expand-Archive`) or the file Properties "Unblock" box hands the trust decision to the buyer without the box; this weakens a Windows protection (BR-004). Listed so nobody suggests it later. | zero | none | none | section 2.4 |
| 12 | Chocolatey, Scoop | **Not pursued.** Developer-oriented, tiny reach among guitarists; conditions (moderation, free to redistribute, open-source bucket for Scoop's main list) not studied in depth. | zero | none | none | https://docs.chocolatey.org/en-us/community-repository/moderation/package-validator/ ; https://github.com/ScoopInstaller/Scoop (page headline only) |
| 13 | **SignPath Foundation** (free signing for open source) | **Not eligible.** Conditions: OSI-approved open-source licence "without commercial dual-licensing for all components", "no proprietary code". ScoreShaper is a private repo under a commercial licence. | free only for open source | none | none | https://signpath.org/terms (read 2026-11-20) |
| 14 | **Self-signed certificate** | **Useless for buyers.** Behaves like no signature ("Same behavior as no signature") or worse. | zero | none | none | .../smartscreen-reputation ; .../code-signing-options |

### Routes that cost money (FR-004): excluded: the owner pays nothing (2026-11-16)

| Route | Current price | Source (read 2026-11-20) |
|---|---|---|
| Azure Artifact Signing (formerly Trusted Signing), Basic | about USD 9.99 a month; individuals only in the USA and Canada, organizations in the USA, Canada, EU, UK and a few more countries; needs an Azure subscription; reputation still builds slowly | https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options ; https://learn.microsoft.com/en-us/azure/artifact-signing/quickstart |
| OV certificate (DigiCert, Sectigo, GlobalSign) | USD 150 to 300 a year, hardware key or cloud HSM; SmartScreen still shows prompts until reputation builds | code-signing-options page |
| EV certificate | USD 400 and more a year; since 2024 no longer bypasses SmartScreen | code-signing-options page; https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/distribution-feature-status |
| Certum open-source / commercial code signing | open-source set EUR 69, cloud EUR 49; commercial sets EUR 209 and EUR 379 (shop listing); the open-source one is for free or open-source software | https://shop.certum.eu/open-source-code-signing.html |

None of these is recommended.

## 5. Where today's explanation stands (audit of every place)

| Place | Text today | Problem |
|---|---|---|
| itch.io "Download & install instructions" (STORE-LISTING 9a) | "3. Windows may show 'Windows protected your PC': this appears for every new program that few people have downloaded yet. Click More info, then Run anyway." | no picture; no unsigned reason; no browser step; no Smart App Control case; hash line is there |
| itch.io page FAQ (section 3 of STORE-LISTING) | "Windows warns about every program that few people have downloaded yet ... the warning goes away as more people use it." | false promise (finding 03); only read after scrolling |
| Gumroad demo and full pages | same FAQ line, first of seven questions, at the bottom | far from the button (finding 02); false promise |
| Gumroad receipt/download page, Gumroad email | not checked (not readable) | unknown |
| `release/QUICK-START.txt` lines 16-17 | "because the file is new: click More info, then Run anyway." | different reason; no "once", no picture possible in a text file |
| `docs/manual/guide.md` lines 13-14, 214-215 | "because few people have downloaded the program yet ... This appears only once." / "The program is not signed yet; the warning disappears as more people use it." | false promise; no picture; Smart App Control case missing |
| First screen of the app | nothing | fine |
| `release/STORE-LISTING.md` section 1 point 4 and section 7 | "Signing (decided: none)", Store "one-time fee" | Store row out of date |
| `docs/SALES-PLAN.md` section 7 | "Check the current Store fee" | answered by this report |

## 6. Proposed explanation texts and picture (plain English, ready to paste)

**Picture** (made in this audit from the real screenshots): `SS-AUD-14/proposed-two-clicks.png`. Two Windows boxes side by side, yellow numbers 1 (More info) and 2 (Run anyway). Headline in the picture: "Windows shows this box once. Two clicks, then ScoreShaper opens." Use as the **first gallery image** on itch.io, **second image** in the Gumroad cover gallery, and inside the description right above the download steps, and in the guide. Alt text: "Windows protected your PC: click More info, then Run anyway."

*(picture removed 2026-12-06: Proposed picture)*

### 6.1 Short box for the top of the itch.io and Gumroad description (right above the download button)

> **Before you download: Windows will ask you once.**
> ScoreShaper is made by one person and is not signed with a paid publisher certificate. So Windows shows "Windows protected your PC" and "Unknown publisher" the first time you open it. That is Windows being careful about a new program, not a virus report.
> **Two clicks:** click **More info**, then **Run anyway** (see the picture). Your browser may also say the zip "isn't commonly downloaded": choose Keep / Keep anyway (Edge) or Allow download (Firefox). Only do this for the file from this page; check the SHA-256 below if you like.
> **What you get:** no installer, no administrator rights, works offline, collects nothing, never changes your song files.

### 6.2 itch.io "Download & install instructions" field (replaces the 4 lines)

> 1. Download the zip. If your browser says it is not commonly downloaded, choose **Keep** (Edge: "..." > Keep > Show more > Keep anyway; Firefox: Allow download).
> 2. Right-click the zip, **Extract All**.
> 3. Double-click **ScoreShaper.exe**. No installation, no administrator rights.
> 4. Windows shows "Windows protected your PC" the first time: click **More info**, then **Run anyway**. This is because the program is not signed with a paid certificate, so Windows shows "Unknown publisher". It does not appear again for this copy.
> 5. If Windows blocks it and shows **no** "Run anyway" button, your PC uses Smart App Control, which blocks every unsigned program. ScoreShaper cannot run there; write to me within 14 days for a full refund. Please do not turn Windows security off for it.
> Check the file (optional): in PowerShell run `Get-FileHash <zip file> -Algorithm SHA256` and compare with: `<SHA-256 of the zip>`.
> Needs Windows 10 or 11 (64-bit). No account, no internet.

(Replace the hash with the current release; the update rule in STORE-LISTING section 6 already requires this.)

### 6.3 FAQ entry, itch.io and Gumroad (replaces the first FAQ line, move it to the top of the FAQ)

> **Why does Windows warn me when I start it?**
> The program is not signed with a paid publisher certificate (they cost money every year), so Windows cannot tell who made it and shows "Windows protected your PC" with "Unknown publisher". Click **More info**, then **Run anyway**. Windows asks once per downloaded copy; a new version asks again. The file does not need an installer or administrator rights, works offline and collects nothing. The SHA-256 below lets you check that your file is the one I published.
> **Windows gives me no "Run anyway" button.** Your PC has Smart App Control switched on; it blocks all unsigned programs and Windows offers no way around it for one program. Write to me within 14 days for a full refund.

### 6.4 Guide (`docs/manual/guide.md`, "First start" and "Questions and problems")

First start, step 3 (insert the picture below it):

> 3. The first time, Windows may show **"Windows protected your PC"**. ScoreShaper is not signed with a paid publisher certificate, so Windows shows "Unknown publisher". Click **More info**, then **Run anyway**. Windows asks once for this copy of the program; a new version asks again.

Questions and problems:

> **Windows says "Windows protected your PC".** Click **More info**, then **Run anyway**. The program is not signed with a paid certificate; it needs no installer and no administrator rights, and works offline.
> **Windows shows an older box "Open File - Security Warning" with Run and Cancel.** Click **Run**. It means another program, not Explorer, started the file.
> **Windows blocks it and offers no "Run anyway".** Your PC uses Smart App Control, which blocks all unsigned programs. Contact support for a refund.

### 6.5 `release/QUICK-START.txt` lines 16-17

> Windows may show "Windows protected your PC" the first time. The program is not signed with a paid certificate, so Windows says "Unknown publisher". Click "More info", then "Run anyway". If there is no "Run anyway" button, your PC uses Smart App Control: contact support.

### 6.6 Free trust signs to add

SHA-256 (exists; add the one-line way to compare it, text 6.2); "no installer, no administrator rights, works offline" (6.1; "no administrator rights" is new); a **scan result** a buyer can open: only after the owner agrees to upload the zip to a public scanner (the product leaves the PC), then link the result page on both stores and refresh it for every release; a short privacy sentence ("collects nothing") already exists.

## 7. What did not work or could not be done

- The itch.io page and docs: HTTP 429 (not retried to avoid hammering). Everything about the itch.io app route is unverified.
- Firefox's live help page needs JavaScript; the web archive copy was used.
- Gumroad's help centre needs JavaScript; its download steps (free product checkout) were not read.
- Browser warnings were not seen on screen.
- Smart App Control, Windows 10, ESET and a PC with a different antivirus were not tested.

## 8. Recommendation

**One recommendation: keep the zip on both stores with the new explanation and picture now (zero cost, no wait), and ask the owner to reopen the Microsoft Store because it is free and the only route that removes the warning completely, including on Smart App Control PCs; start with a free "ScoreShaper Demo" listing so no paid-account question arises.** No free route removes the warning from the zip itself, and waiting for Windows' reputation will not work with so few downloads.

| Step | What | Who | Task |
|---|---|---|---|
| 1 | Write the new texts and the picture into `QUICK-START.txt`, `docs/manual/guide.md`, `release/STORE-LISTING.md` (sections 1, 3, 7, 9a, 5), and `release/images/`; rebuild the zip **without rebuilding the exe** if the exe did not change | Agent | **new: SS-WARN-TEXTS** (ship with 1.2.2) |
| 2 | Paste 6.1 to 6.3 and the picture on itch.io and Gumroad (demo and full) and update the checksum line | Owner (store logins) | **new: SS-WARN-PAGES** (owner), after SS-WARN-TEXTS |
| 3 | Release rule: change the exe only when needed; bundle fixes; note it in the release checklist | Agent | **new: SS-WARN-RELEASE-RULE** (part of SS-WARN-TEXTS) |
| 4 | Ten-minute test: install the demo with the itch.io desktop app, read the Mark of the Web of the exe; if no mark, add one sentence to the itch page | Owner | **new: SS-WARN-ITCHAPP** (owner) |
| 5 | Decide: reopen the Store? Ask Microsoft support (free) whether an individual account may sell a paid app and whether a free Demo listing is fine; answer for the Greek side with the accountant | Owner | existing **SS-1D** (accountant), **new: SS-STORE-DECIDE** (owner) |
| 6 | If yes: write `release/make-msix.ps1`, test Settings, Watch folder, Recycle Bin option and logs in a package, add a privacy page | Agent | existing **SS-MSIX-SCRIPT** (reopen) |
| 7 | If yes: free individual account at storedeveloper.microsoft.com, ID and selfie, listing "ScoreShaper Demo", submit | Owner | existing **SS-MSIX-SUBMIT** (after SS-MSIX-SCRIPT and SS-1-POSTS) |
| 8 | Optional, the owner's decision: upload the zip to a public scanner and link the result on both stores | Owner | **new: SS-WARN-SCAN** (needs the owner's yes: the file leaves the PC) |
| 9 | Optional later: winget manifest for the Demo (needs a public download link) | Agent + owner | **new: SS-WARN-WINGET** (low priority) |

Costs: steps 1 to 4 and 8 cost nothing. The Store route costs no fee; the 15 % share applies only to sales made through Microsoft's payment; the cost of a company account (business registration, own domain) is the open question for step 5.

## 9. Evidence map

| Requirement | Evidence |
|---|---|
| FR-001 buyer's path, texts, clicks, worst wording | sections 2.1 to 2.7, screenshots in `SS-AUD-14/` (browser part from documents, flagged) |
| FR-002, FR-003 routes judged with source and date | section 4 rows 1 to 14 |
| FR-004 paid routes, excluded line | section 4 table after the routes |
| FR-005 audit of every place, texts, picture, trust signs | sections 5 and 6 |
| FR-006 recommendation, steps, owners, tasks, finding IDs and severities | sections 3 and 8 |
| AC-004 no repo change, no security setting changed | `git status -sb` in the product repo: `## main...origin/main`; only registry reads and file stream reads/writes inside my temp folder |

Screenshots in `docs/audits/SS-AUD-14/`: `explorer-1-dialog.png`, `explorer-2-more-info.png`, `ps-shellexecute-security-warning.png`, `first-screen.png`, `proposed-two-clicks.png`.
