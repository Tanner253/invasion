# SWARMED - Playtests

## 2026-12-08: "the game seems too easy..."

Tree: `ui-touch-rework` at `1ecad35` (the hard curve from BALANCE_HARD sections 2-4, mortar crews, halved cards). Two runs in the Editor, from the title screen, seed as dealt, no meta perks:

- Desktop: mouse and keys at 1920x1080. A sensible newcomer's run: riflemen first, a Barracks, sandbag lines across the north and east gates, an MG nest, depots as the force filled, airstrikes when they unlocked.
- Phone: touch only, 812x375 CSS (`Ui.TestDpr = 2`, `TestTouch = true`, insets 44 / 44 / 0 / 21). The same plan, driven only through what a finger can reach.

Every order went through the calls the HUD's buttons and the field's clicks make. A screenshot was taken at each new moment (title, How to Play, first break, first site, first wall, each wave's arrival, each draft, the defeat on desktop) and read.

### Is it too easy?

Not on this branch. The desktop run fell in wave 4 at 8:05. It spent 2,783 supply, 1,824 of that on walls and guns, and the walls were chewed through on two sides at once. The phone run was played through the opening waves; its findings are mostly about reach and placing (items 5, 10, 20), and every order simply takes longer by finger. The loss did not feel cheap: the pushes are marked, timed and sized before they arrive.

What still reads as easy is the opening:

- Waves 1 and 2 cost nothing. The starting riflemen hold both without an order, and about 1,005 supply sits in the bank by the second break. That is the owner's "starts with too much money". The live build has the old, softer curve after that point, so an owner who judges by the first few minutes will call it easy.
- Wave 3 is the real start, and it is a cliff: the east push lands, then a west push of 795 arrives 16 s later from the other side. It is fair (both are marked a full break ahead), but nothing before it taught the player to split a defence.

Balance was not changed in this pass; see "Not fixed" below.

### Ranked problems

Ranked by how much each one hurts a new player's first 15 minutes, then by the owner's goals: hard, meaningful, intuitive, SC2-grade UX, phones first-class.

#### Fixed

1. **Dead draft cards.** Between waves the draft offered cards for men or calls the player did not have: Dragon's Breath with no Breachers, Twin Bofors with no AC-130, Door Gunner with no helicopters. One dead card in three is a wasted choice, and a newcomer does not know it is dead. Now each card says what it needs (a kind of man fielded or trainable now, or a call unlocked). Cards that would do nothing are drawn only when too few others are left. Classic mode and the bench (no game passed) draw as before. (`Upgrades.cs` `Offer.need`, `Draw`; `Game.Fields`)
2. **Rebuild All spent the whole bank on part of the base.** After a wave, the restore button would spend all the supply it had on whichever pieces came first and leave the rest broken, with nothing left for troops. It is now all or nothing. With too little supply the button is greyed, and a press says what it costs and that pieces can be laid one by one meanwhile. (`Game.Build.cs` `Restore`, `Hud.cs`)
3. **Stats on a card ran off the card.** A card like Glass Cannons, which raises every kind's damage, listed eleven "X damage" lines, and the list overflowed the card. Now one "All damage" line comes first, and a kind is named only where it has more. A stat that starts from nothing now reads "+0% > +25%" instead of "off > +25%". (`Upgrades.cs` `Stats`, `Preview`)
4. **The NEXT line covered the fight.** From wave 2 the build hint sat across the top of the field, which is where pushes arrive, during the busiest seconds. A step now waits while the main body of a wave is coming in. Tips (placing help) still show. (`Hud.Next.cs`)
5. **Phone: a new building's ghost started in front of the post,** in the field of fire and often under the prompt strip, so the first tap moved it to the wrong place. It now starts 16 m behind the post, away from the marked pushes, and the view slides there only if it is out of sight. (`RtsController.Site.cs` `BehindPost`, `Hud.Phone.cs` `Frame`)
6. **Troops trained at a Barracks stood at its door,** often on the open side of the base and alone, until the player found them. With no rally point set, a new man from any building other than the post now joins the line 8 m from the post, on the side the pushes come from. (`Game.Base.cs` `RallyPoint`, `TowardPushes`)
7. **Map pins printed over each other** (a crate by the survivors' building, a gate behind a crate), and the words could not be read. A pin that would sit on an earlier one now steps down below it. (`Hud.Marks.cs` `PinAt`)
8. **A push's bare number.** A side and a count ("EAST" and a number) next to a red arrow read as a distance or a score. It now reads "EAST  N more". (`Hud.Marks.cs`)
9. **No price in the wall prompt.** Drawing a sandbag line spends per piece, but the prompt never said how much a piece costs, so a drag could empty the bank. The prompt now starts with the name and price: "Sandbags 16 a piece." (`RtsController.cs`)
10. **How to Play had no goal.** It listed keys but never said what ends the run or where the waves come from. A line at the top now says: keep the Command Post standing, waves come from the red marks, kills pay for everything. It scrolls with the page, so the phone layout keeps its title. (`Hud.Menus.cs` `HowTo`)
11. **Duplicate toasts.** The same warning, pressed twice, stacked two identical lines. The same line now moves to the top instead. (`Hud.cs` `Toast`)
12. **The first NEXT step pointed at the wrong place.** It said to select the Command Post and train, but the troops are on the RECRUIT tab. It now says: "Train 2 Riflemen: RIFLEMAN on the RECRUIT tab, or the 1 key" ("RECRUIT, then RIFLEMAN" on touch). (`Hud.Next.cs`)

#### Not fixed

13. **Waves 1-2 are free, and the bank is fat by wave 3** (about 1,005 supply with no input). This is the owner's "too much money". It wants a balance pass (a lower start, or a wave 1 that needs an order) checked on the bench, not a playtest edit.
14. **The wave 3 cliff.** Two pushes 16 s apart from opposite sides, the first time a split is needed. It is fair, but wave 2 could teach it with a small second push.
15. **The end screen gives no reason.** It shows the wave and the score, but not what broke (which side, what killed the post). A leaderboard game needs the player to know why they lost.
16. **Desktop building card: the train strip scrolls** with arrows and cuts the fifth card off at 1920x1080.
17. **The building card covers the building** that was clicked when that building is low on the screen.
18. **RECRUIT tab and the building card duplicate each other** (both train the same men). Two paths to one thing; the player does not know which to use.
19. **The survivors event is unclear.** The pin and the toast do not say what reaching them gives or how long it lasts.
20. **Phone: the view does not slide back after placing.** After a ghost far from the action is built, the player has to drag back to the fight.
21. **Note on the draft filter (fix 1).** It slightly changes which cards a live run is offered, so a draft is no longer the same as the bench's for the same seed and wave. Classic mode and the bench are unchanged. It removes dead picks only, so the player's power at a given wave rises a little, at most by the value of one live card in place of a dead one.

### Checked after the fixes

- Compiles with no errors or warnings from these files; the Editor recompiled clean.
- Desktop, 1920x1080, a fresh run: the first NEXT line, the sandbag prompt with its price ("Sandbags 16 a piece. Click, or drag to draw a line."), drafts with no cards for men or calls the run did not have, a card's stats with one All damage line, Rebuild All greyed when the bank is short and its toast, the pushes labelled "N more", stacked pins apart.
- Phone, 1624x750 (812x375 CSS): How to Play shows its title, the goal line and the three columns; a Barracks ghost starts behind the post on the side away from the north push, fully in view above the prompt strip.
- The Editor is left stopped, at 1920x1080, with `TestDpr 0` and `TestTouch false`.

## 2026-12-15 Landscape and upgrade choices

- Unity 6000.3.27f2 Play mode, 812 × 375 CSS at 2× with simulated 44/44/0/21 insets. The three draft cards occupied x=98–298, 306–506 and 514–714, y=84.5–280.5. All fit inside the safe area.
- Local WebGL, Chrome touch emulation, 844 × 390, 667 × 320, 812 × 300, 1024 × 768 and desktop 1440 × 900. Captured title, field and draft during rotation and resize. On the short 812 × 300 viewport the second wave preview read East 176 / North 574. All cards and both footer buttons were visible. A touch on the middle card closed the draft. The probe accelerated the wave and cleared the field for this UI test.
- Simulated a keyboard by shrinking the viewport to 844 × 170 with the address input focused. Tapping the check mark dismissed input and kept the screen open without starting a run.
- Two local WebGL verifier passes with seed 3, rules 1 and no orders both ended on wave 3, tick 9865, score 3509, hash 40b7c4a57013a801. Opening pace results are in BALANCE_HARD section 6.
- Run the page startup tests with `node --test Tools/web/launch.test.mjs`. Physical iPhone and iPad Safari performance, keyboard behaviour and background recovery remain unverified.

## 2026-12-15 First impressions and Command Post damage

- Local WebGL build passed. Chrome captured the loading screen, title, ranked screen and post alarm at 844 × 390 with touch emulation, plus the desktop title at 1440 × 900. Ranked buttons were 44–46 CSS pixels high. The post alarm was triggered using Probe.Lose after Probe.Begin had raised the maximum health for testing.
- Editor Play mode at 812 × 375 with simulated safe insets. At 46% health, the bar measured 30.5 of 66 units and the damage trail fell from 66 to 30.5. At 20.5% with reduced motion, both bars were 13.5 units. The warning remained visible.
- Two fresh WebGL replays of the previous seed 3 no-order check matched wave 3, tick 9865, score 3509 and hash 40b7c4a57013a801. All six page startup tests passed.

## 2026-12-15 Field feedback and performance

- Unity Play mode. A synthetic wave-three clear with four losses produced Regroup in slot three. Taking it multiplied price by 0.85 and movement speed by 1.10. The next draw excluded it. MoveTo cancelled a pending camera glide. The batch Editor check passed but did not write its requested screenshot. Captures are from WebGL.
- WebGL build succeeded with zero errors, 69 MB. Page startup tests passed 6/6. Two real seed 3 replays with no orders matched the prior wave 3, tick 9865, score 3509 and hash 40b7c4a57013a801. This checks one unchanged path. Runs taking the new card need the matching build.
- Chrome on a laptop RTX 3070 Ti, 844 × 390 touch emulation at 2× with 47 px side and 21 px bottom insets. The stress fixture used Probe.Begin, Spawn(1150), View(102), a warmup and nine seconds of sampling. At 1,443 / 1,451 infected, Unity reported 92.9 / 102.4 fps before / after. Browser p95 frame interval was 16.7 ms on both. Worst Unity frame was 22 / 23 ms in the sample.
- Adding 1,550 more bypassed the normal 2,600 cap. At 3,009 / 3,010 infected with no surviving troops, eight seconds averaged 107.4 / 114.9 fps with worst frames of 19 / 26 ms. This isolates crowd load after combat dies down. Different cities, unit counts and a single sample each preclude a speedup claim.
- Inspected attack alerts at 844 × 390 and 667 × 320. Warning text stays bright on its own dark backing while only the directional arrow pulses. Reduced motion holds the arrow steady. Still need physical Safari thermal, frame pacing and input tests.
- A separate Chrome autopilot run with the normal economy reached wave one at 844 × 390. Captured deployment and the incoming 400-hostile wave. This check stopped before the main engagement.
