# SPEC.md template

For any kind of software: 116 sections in 14 parts. A game adds part 15 (`spec-template-game.md`).

## How to use it
1. **Size.** Each heading names the smallest size that needs the section: `prototype`, `mvp` or `full`. Fill every section of your size and of the sizes before it, and any other the request or the product calls for (an MVP that takes payments needs 4.7 and 11.1).
2. **Kind.** The table below says which parts change their meaning or usually fall away.
3. **Copy** the headings you fill, with their numbers and without the size, and replace each hint in angle brackets. A number never changes, so "see 7.7" stays true.
4. **Left out.** Every other section goes into the table "Left out" at the end with its reason, so nothing is missing without a word.
5. **One fact, one place.** Requirement texts and targets live in `REQUIREMENTS.md`: parts 4, 5 and 12.8 name their IDs and add only what a row cannot hold. How the system is built lives in `DESIGN.md` when there is one: parts 7 to 9 then hold one line and the link. Versions live in `STACK.md`.
6. **Concrete.** Numbers with units, named states, exact messages where they matter. Unknown → an open question in 14.8, never a guess.

| Kind | What changes |
|---|---|
| Web app | 6.8 covers phone to desktop, 5.8 names the browsers |
| Mobile app | 6.8 screen sizes and orientation, 10.5 permissions and sensors, 13.2 and 13.9 the stores, offline use in 7.7 |
| Desktop app | 13.2 installers and signing, 13.9 updates; 13.3 usually falls away |
| Command line tool | part 6 becomes commands, flags, output, exit codes and help texts; 4.2, 4.3, 4.6 and 4.7 usually fall away |
| Library or SDK | 10.1 is the public API with one example per call, 5.8 and 10.3 matter most; 4.2, 4.3, 4.5 to 4.11, part 6 and 13.3 usually fall away |
| Service or API | 5.1 to 5.3 and 10.1 to 10.4 matter most; part 6 falls away unless there is an admin screen |
| Data pipeline | 4.4 is each step from source to target, 7.5 schedules and reruns, 8.4 data quality; part 6 usually falls away |
| Embedded or firmware | 5.1 timing and memory limits, 5.11 safety, 10.5 devices and pins, 13.9 updates that cannot break the device; 4.2, 4.3 and 4.5 to 4.11 usually fall away |
| AI or machine learning | 7.7 what happens when the answer is wrong, 8.1 and 8.7 training data, 9.1 and 9.2 models and their quality target, 11.5 misuse, 12.7 the evaluation set |

---

# Specification: <product>

## 1. Introduction
### 1.1 Purpose (prototype)
<Two sentences: what this document describes and what will be built from it.>
### 1.2 Scope (prototype)
<In scope, out of scope by name, and what comes later.>
### 1.3 Readers (full)
<Who reads this and which parts each of them needs.>
### 1.4 Glossary (mvp)
<Each domain word or short form with one meaning; the code uses the same words.>
### 1.5 References (full)
<Documents, standards and examples this relies on, each with its version or date.>
### 1.6 Version history (full)
<Date, what changed, who decided it; only changes of meaning.>

## 2. Product overview
### 2.1 Vision (mvp)
<One sentence: what is different for the users once this exists.>
### 2.2 Problem solved (prototype)
<Who has the problem, how often, what they do today and what that costs them.>
### 2.3 Target users (mvp)
<The groups it is built for, most important first, and who it is not for.>
### 2.4 Competitors (full)
<Each alternative, also "a spreadsheet": what it does well and why someone would switch.>
### 2.5 Business model (full)
<Who pays for what, the prices or plans, or "free" with what pays for the running costs.>
### 2.6 Success measures (mvp)
<Each measure with its number, its date and where it is read.>
### 2.7 Limits (mvp)
<Fixed facts: budget, date, team, technology, allowed dependencies, rules that cannot be changed.>
### 2.8 Dependencies (mvp)
<What must exist or be delivered by others, and what happens when it is late or gone.>

## 3. Users
### 3.1 User types (mvp)
<Each role with its goal, its skill level and how often it uses the product.>
### 3.2 Permissions (mvp)
<Table of role and action: allowed, own items only, or refused; what a refused user sees.>
### 3.3 User stories (full)
<"As a <role> I want <action> so that <benefit>", each linked to its FR IDs.>
### 3.4 Use cases (full)
<For each larger goal: start condition, steps, other endings, result.>
### 3.5 User journeys (prototype)
<One numbered list per flow: trigger, steps, result, and each other or failing path ("if the file is locked: ...").>
### 3.6 Edge cases (mvp)
<First use, no data, very much data, interrupted, twice at once, offline, no permission; the EC IDs of each.>

## 4. Functional requirements
### 4.1 Feature priorities (prototype)
<Table of feature, priority (must, should, could), release (prototype, mvp, 1.0, later) and FR IDs. One row is one feature; the size of the task list is calculated from it.>
### 4.2 Login (full)
<Ways to sign up and in, forgotten password, sessions and their length, sign out, locked accounts.>
### 4.3 Profiles (full)
<What users can see and change about themselves, what others see, deleting the account.>
### 4.4 Core features (prototype)
<One subsection 4.4.1, 4.4.2, ... per feature of 4.1 that has no section of its own: trigger, behaviour, rules, result, errors, FR IDs.>
### 4.5 Search (full)
<What is searched, filters, order of results, typing errors, no result, limits.>
### 4.6 Notifications (full)
<Each message: event, receiver, channel, text, how to switch it off.>
### 4.7 Payments (full)
<What is paid, provider, currencies, taxes, failed payment, refund, receipt.>
### 4.8 Files (full)
<Allowed types and sizes, where they are kept, preview, virus check, deletion.>
### 4.9 Import and export (full)
<Formats, mapping of fields, bad rows, size limits, what an export leaves out.>
### 4.10 Admin tools (full)
<What an administrator sees and can change, and which of it is recorded.>
### 4.11 Reports (full)
<Each report: the question it answers, figures and their formula, period, filters, who sees it.>
### 4.12 Settings (full)
<Each setting: default, allowed values, for whom it counts, effect of a change.>
### 4.13 Business rules (mvp)
<The BR IDs by topic; here only what a row cannot hold, such as an example calculation.>
### 4.14 Input checks (mvp)
<For each input: required or not, type, length or range, format, message when it is wrong.>

## 5. Non-functional requirements
### 5.1 Speed (mvp)
<NFR IDs with their targets: answer times at a named load, start time, size of what is loaded.>
### 5.2 Capacity (full)
<Users, records, requests and files at the start and after a year; what happens above it.>
### 5.3 Reliability (full)
<Allowed downtime a month, data that may be lost at most, time until it runs again.>
### 5.4 Security (mvp)
<The standard and level it must reach, with its version, and the NFR IDs; the measures are in part 11.>
### 5.5 Privacy (mvp)
<Personal data that is kept, why, for how long, who sees it, how a user gets or deletes it.>
### 5.6 Ease of use (full)
<Measurable: a new user finishes <task> within <minutes> without help.>
### 5.7 Accessibility (full)
<The standard with version and level (for example WCAG 2.2 AA), keyboard, screen reader, contrast.>
### 5.8 Compatibility (mvp)
<Systems, browsers, devices and versions that must work, and which are refused.>
### 5.9 Maintenance (full)
<Checks that must pass, test coverage of critical parts, documents to keep current.>
### 5.10 Portability (full)
<Where else it must run or be moved to, and what may not be tied to one provider.>
### 5.11 Safety (full)
<Harm to people, property or data that a fault could cause, and what prevents it.>
### 5.12 Languages (full)
<Languages, translated texts, dates, numbers, units, currencies, time zones, right-to-left.>

## 6. Screens
### 6.1 Screen list (mvp)
<Each screen: purpose, who reaches it, the FR IDs it serves.>
### 6.2 Navigation (mvp)
<How the screens connect, the start screen, back, direct links, what a signed-out user gets.>
### 6.3 Wireframes (full)
<One sketch or link per important screen, with the order of its content.>
### 6.4 Visual style (full)
<Colours, type, spacing, icons and images, or the design system that sets them; light and dark.>
### 6.5 Components (full)
<Repeated parts (button, table, dialog): variants, states, behaviour.>
### 6.6 Screen states (mvp)
<For each screen: empty, loading, error, full, no permission, offline; the text and the way on.>
### 6.7 Text style (full)
<Form of address, tone, words to use and avoid, how an error is worded, one example each.>
### 6.8 Screen sizes (full)
<Widths or devices that are supported and what changes at each.>

## 7. System design
### 7.1 Overview (prototype)
<One diagram or five lines: the parts, the users and the outside services.>
### 7.2 Technology choices (prototype)
<Each choice with its reason in one line; versions are in STACK.md.>
### 7.3 Main parts (mvp)
<Each part: what it owns, what it needs, what it must not know.>
### 7.4 Communication (full)
<Who calls whom, direct or by message, time limits, repeats.>
### 7.5 Background jobs (full)
<Each job: trigger or time, duration, what happens when it runs twice or fails.>
### 7.6 Caching (full)
<What is kept, where, for how long, what makes it invalid; or "none" with the number that would change that.>
### 7.7 Error handling (mvp)
<Each failure a user or caller can meet: what they see, what is logged, what is repeated or rolled back.>
### 7.8 Logging (full)
<What is written at which level, for how long, and what must never be in it.>
### 7.9 Configuration (full)
<Each value: where it is set, default, needed or not, effect of a wrong one.>
### 7.10 Design decisions (full)
<Each decision with its reason and the option not taken, or the links to the decision records.>

## 8. Data
### 8.1 Data model (mvp)
<The things that are stored and how they relate, as a diagram or list.>
### 8.2 Database choice (mvp)
<Which store for which data and why; "files" is an answer too.>
### 8.3 Tables (full)
<Each table: fields with type, required or not, limits, defaults, keys.>
### 8.4 Data rules (mvp)
<What must always be true: unique, not empty, allowed values, sums that match.>
### 8.5 Indexes (full)
<The questions asked most often and the index each one needs.>
### 8.6 Migrations (full)
<Existing data to take over, how the structure changes without losing data, the way back.>
### 8.7 Retention (full)
<How long each kind of data stays, what deletes it, what has to be kept by law.>
### 8.8 Backups (full)
<What, how often, where, how long, and how often a restore is tried.>

## 9. Algorithms
### 9.1 Problems to solve (full)
<Each task that needs more than reading and writing data: input, output, size, example.>
### 9.2 Algorithm selection (full)
<The method for each, why it, and the simpler one that was not enough.>
### 9.3 Data structures (full)
<The structure for each method and the operation that decided it.>
### 9.4 Speed and memory cost (full)
<Growth with the input, and the measured or calculated cost at the largest expected size.>
### 9.5 Formulas (full)
<Each formula: names with unit and range, rounding, one example with its result.>
### 9.6 State changes (full)
<For each thing with states: the states, what moves it on, moves that are not allowed.>
### 9.7 Simultaneous actions (full)
<What can happen at the same time, in which order it counts, and what makes a repeated action harmless.>

## 10. Interfaces
### 10.1 API list (mvp)
<Each call, command or function: inputs with their checks, output, errors, who may use it.>
### 10.2 Data formats (full)
<Each format with a full example: fields, encoding, dates, numbers, empty values.>
### 10.3 API versions (full)
<How a version is named, what counts as breaking, how long an old one works.>
### 10.4 Outside services (mvp)
<Each service: purpose, limits, cost, what happens when it is slow, down or changed.>
### 10.5 Devices (full)
<Camera, printer, sensors, pins: models, permissions, behaviour without them.>
### 10.6 Events (full)
<Each event sent or received: trigger, content, order, doubles, who listens.>

## 11. Security details
### 11.1 Threats (full)
<What is worth attacking, by whom, how, and the answer to each.>
### 11.2 Access checks (mvp)
<Where each permission of 3.2 is checked; always on the side the user does not control.>
### 11.3 Encryption (full)
<What is encrypted on the way and at rest, with what, and who holds the keys.>
### 11.4 Secrets (full)
<Which keys and passwords exist, where they are kept, how they are changed; never their value.>
### 11.5 Abuse prevention (full)
<Limits per user, spam, automated use, content that is not allowed, how it is reported.>
### 11.6 Incident plan (full)
<Who notices, who decides, first steps, who must be told and by when.>

## 12. Testing
### 12.1 Test plan (mvp)
<What is tested on which level, by what command, when, and what is not tested and why.>
### 12.2 Unit tests (full)
<The rules and formulas that need them, with their border values.>
### 12.3 Integration tests (full)
<The joints between parts, database and services that are tested, real or replaced.>
### 12.4 End-to-end tests (full)
<The journeys of 3.5 that run through the whole product.>
### 12.5 Load tests (full)
<The load of 5.2, how long, and the limits that must hold.>
### 12.6 Security tests (full)
<Scans, a check of each refused action of 3.2, how often.>
### 12.7 Test data (full)
<Where it comes from, how it is reset; never real personal data.>
### 12.8 Acceptance criteria (prototype)
<For each journey the checks that prove it works, each with its requirement IDs and verification method.>

## 13. Release and operation
### 13.1 Environments (full)
<Each one (development, test, live): purpose, address, data, who has access.>
### 13.2 Build and deploy (mvp)
<From commit to user: commands, checks that must pass, who approves, how long it takes.>
### 13.3 Hosting (full)
<Where it runs, size, region, monthly cost, what grows with use.>
### 13.4 Monitoring (full)
<What is watched, the value that raises an alarm, who gets it.>
### 13.5 Usage tracking (full)
<The events behind the measures of 2.6, the consent they need, where they are read.>
### 13.6 Rollback (full)
<How the last version comes back, how long it takes, what happens to new data.>
### 13.7 Disaster recovery (full)
<Loss of the server, the data, the provider or the account: steps and time for each.>
### 13.8 Support (full)
<Where users ask, when an answer comes, what support may see and do.>
### 13.9 Updates (full)
<How users get a new version, old versions that still work, how changes are announced.>

## 14. Legal and planning
### 14.1 Laws (full)
<The laws and rules that apply by country and field, each with what it asks for; unclear ones go to a lawyer.>
### 14.2 Terms and privacy policy (full)
<Which texts are needed, who writes them, where they are shown and accepted.>
### 14.3 Licences (full)
<The licence of the product and of each part, font, picture and sound it uses.>
### 14.4 Roadmap (full)
<The releases in order, with the features of each (4.1) and its date or condition.>
### 14.5 Budget (full)
<Cost to build and per month to run, by item, and the limit at which the owner is asked.>
### 14.6 Risks (full)
<Each risk: how likely, what it would do, what lowers it, the sign that it is happening.>
### 14.7 Requirement-to-test map (full)
<Each requirement ID with its tests; made from the code and task files when they can show it, not by hand.>
### 14.8 Open questions (prototype)
<Each Q-### with why it matters, who answers, and what is assumed until then (A-###).>

## Left out

| Sections | Reason |
|---|---|
| <4.7> | <not needed: free product> |
| <13.4, 13.6> | <later release: 1.0> |
