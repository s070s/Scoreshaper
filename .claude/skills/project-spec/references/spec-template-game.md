# SPEC.md template, part 15: games

A game adds these 20 sections after part 14 of `spec-template.md`; the same rules for size, copying and "Left out" apply. In a game, 4.4 lists the features and points here for how they play. The rules of one system in depth (formulas, tuning, edge cases) belong in its own design document (skill game-dev); the section here then holds a summary and the link.

---

## 15. Game
### 15.1 Concept (prototype)
<Two sentences: what the player does and why it is fun; genre, platform, audience, length, two or three design pillars.>
### 15.2 Gameplay loop (prototype)
<What repeats each minute, each session and over the whole game, and what each round gives the player.>
### 15.3 Controls (prototype)
<Each action by input device, holding and pressing twice, changing the keys, what a touch screen does.>
### 15.4 Camera (mvp)
<View, distance, how it follows, limits, walls, shake and how to switch it off.>
### 15.5 Win and lose rules (prototype)
<Exactly when a round, level or game is won, lost or drawn, and what follows.>
### 15.6 Player character (mvp)
<Movement with its numbers, health, abilities, what it cannot do, being hit, dying, coming back.>
### 15.7 Enemies (full)
<Each kind: role, health, damage, speed, weakness, where and when it appears.>
### 15.8 Enemy AI (full)
<What it notices, its states and what changes them, how it finds its way, what makes it fair.>
### 15.9 Main mechanics (prototype)
<Each mechanic: rule, feedback to the player, how it works together with the others.>
### 15.10 Physics (full)
<Gravity, collision layers, what moves what, fixed step, what may not depend on the frame rate.>
### 15.11 Levels (mvp)
<The list with goal, length, new element and difficulty of each; or the rules that generate them.>
### 15.12 Progression (full)
<What the player unlocks, when, at what price, and how long each step takes.>
### 15.13 Items and economy (full)
<Each item and currency: effect, rarity, where it comes from and where it goes.>
### 15.14 Difficulty (full)
<The curve over the game, the levels to choose, what changes in numbers, help for stuck players.>
### 15.15 Story (full)
<Setting, characters, course of events, how it is told, what can be skipped.>
### 15.16 Art and animation (mvp)
<Style with examples, list of needed pictures, models and animations, sizes, memory limit.>
### 15.17 Sound (full)
<Music by situation, effects by event, voices, separate volumes, what replaces sound for deaf players.>
### 15.18 Save system (mvp)
<What is saved, when, how many saves, damaged or old files, saving in the cloud.>
### 15.19 Tutorial (full)
<What is taught, in which order, by doing it; skipping and seeing it again.>
### 15.20 Multiplayer (full)
<Players, who hosts, what the server decides, delay, leaving and coming back, cheating; or "single player".>
