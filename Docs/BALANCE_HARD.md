# SWARMED - Making it hard

Status: findings and a plan, no balance change yet. The owner plays the live build (base building B1-B5, the old wave curve) and says "the game seems too easy...". This file is the brief for the designer who makes it hard. Section 1 says why it is easy, with the numbers; section 2 is the plan to make it hard; a later section will hold the bench checks.

## 1. Why it is easy

### 1.1 How this was found

- Tree: commit `4da5d66` (bench autopilot under the building rules, every balance value the live one: 500 starting supply, the wave table 400 / 750 / 1,250 / 2,000 / 2,900 / 4,000 / 5,300 / 6,800 then +900, plain health 30 + 5w + 0.4w^2, 45 s to the first wave, 30 s breaks, Command Post trains at the Barracks' pace).
- Play: the Editor, seed 1, with the browser's limits switched on by hand (`Game.web`, at most 2,600 infected alive at once, 260 sleepers), no meta perks (all ranks 0), no opening film. Every order went through the calls a player's clicks make (`TrainAt`, `PlaceSite`, `TryPlace`, `BuildAddon`, `StartResearch`, `MoveTo`, `OrderGarrison`, `CallAirstrike`, `CallGunship`, `TakeOffer`), issued between short slices of play, with the game paused while deciding at the start of a break. A temporary recorder logged each wave: men lost, damage to buildings, how near the horde came, supply at each end of the wave, and seconds with nothing in reach of any man ("dead time").
- Fidelity: runs A and B were played at 3x on a busy machine, where the Editor's frames were uneven (sim steps of 0.05 to 0.8 s). A gun fires at most once a frame, so long steps cost riflemen (0.13 s between shots) and MG nests (0.1 s) a quarter to half of their fire. Those runs understate the defence: the real game at 60 fps is easier than they show. Run C used fixed steps (0.05 to 0.1 s).
- Bot: the bench player built from the same tree, `-policy build` and `-policy post`, seeds 1-4, web limits (`b6/out/R0.sum`). Unit trials: `-bench` (equal supply of each kind against the same rising horde, `b6/out/trials2/bench.csv`).

Three approaches, all on seed 1 (wave 1 north; wave 2 east; wave 3 east then north; wave 4 fog, east then north; wave 5 bloaters; wave 6 east, west, north; wave 7 the dead rise; wave 8 the tide, 10,200 bodies):

- A, "wall and riflemen": riflemen from the post and one Barracks, then Machine Gunners; a straight sandbag line 18 m north of the post, later short side walls; 2 MG nests, 2 more on the flanks at wave 5; depots as the force filled; one Weapons level; airstrikes and a gunship from wave 5. Played sloppily: it opened by putting all 8 starting riflemen on a roof (lost, see 1.4), and banked 1,000 to 2,600 for most of the run because depots came late.
- B, "the NEXT line, mixed army, no walls": the NEXT order (Barracks, Assault, Depot, Annex, Armory, Weapons, Comms, second Barracks with a Double Bay, Motor Pool), a mixed army (riflemen, assault, gunners, grenadiers, medics), the whole army moved as an arc in front of the post facing wherever the awake horde was thickest, truck on every crate, airstrikes.
- C, "the NEXT line and walls": B's build order, with A's sandbag walls (north from the start, east after wave 1, west after wave 2, south after wave 4; 56 bags in all) and the army in a block inside them. It meant to add an MG nest a wave but never had 240 spare, so it built none.

### 1.2 What happened, wave by wave

Run A (wall and riflemen):

| Wave | Bodies | Men lost | Your buildings bitten | Nearest the horde came to the post | Supply at start -> end of wave | Earned in the wave | Notes |
|---|---|---|---|---|---|---|---|
| 1 | 400 | 8 | 0 | 27 m | 175 -> 1,048 | 1,373 (500 of it the start) | all 8 lost on a roof (1.4); a crate +250 and the roof's search +130 |
| 2 | 750 | 0 | 1,251 hp, Depot lost | 4 m | 1,018 -> 1,076 | 911 | came from the east, round the end of the wall |
| 3 | 1,250 | 0 | 0 | 9 m | 1,372 -> 2,143 | 1,067 | 18 riflemen and a truck, force full at 20, nothing to spend on |
| 4 | 2,000 | 1 | 3,281 hp, Armory and a Depot lost | 3 m | 1,087 -> 1,671 | 1,288 | buildings outside the wall bitten from the flanks |
| 5 | 2,900 | 0 | 1,691 hp | 5 m | 1,983 -> 831 | 1,661 | first airstrike and gunship |
| 6 | 4,000 | 1 | 6,392 hp, a Depot lost | 9 m | 747 -> 1,431 | 2,300 | 2,600 alive at once (the cap) |
| 7 | 5,300 | 0 | 0 | 16 m | 1,190 -> 1,120 | 1,889 | |
| 8 | 10,200 (tide) | 8 | 0 | 20 m | 787 -> 2,771 | 4,468 | 279 s long, the cap held all of it to 2,600 alive |
| 9 | | | | | 2,357 at the horn, 2,854 mid-wave | | 86 men (53 riflemen, 33 gunners), stopped here |

18 men lost in eight waves, 8 of them to the opening roof and 8 at the tail of the tide; from wave 2 to wave 7 the line lost 2 men, and the supply at the end of every break was 750 to 2,350 (average banked through the breaks: 900 to 2,600). Totals at wave 9: in 15,708 (kills 10,934, strays 1,164, wave bonus 1,020, crates 1,750, loot 130, start 500, refunds 210); out 12,854 (troops 6,505, buildings 2,300, air support 2,250, fortifications 1,324, research 475). Eight draft cards; Weapons I only.

Run B (the NEXT line, no walls):

| Wave | Men lost | Buildings bitten | Nearest to the post | Supply start -> end | Earned | Notes |
|---|---|---|---|---|---|---|
| 1 | 0 | 0 | 27 m | 40 -> 131 | 1,226 | |
| 2 | 9 | 113 hp | 11 m | 96 -> 204 | 943 | the arc was turning to face the east push when it arrived |
| 3 | 1 | 2,120 hp | 12 m | 97 -> 124 | 1,160 | |
| 4 | 6 | 5,135 hp, a Barracks and two Depots lost | 3 m | 59 -> 189 | 1,095 | |
| 5 | 4 | 489 hp | 18 m | 13 -> 199 | 1,305 | |
| 6 | 64 | everything | 3 m | 98 -> fell | | 48 men at the horn, 6 alive 90 s later; three pushes (east, west, north) came at an army standing in the open |

Supply never rested above 200 in B: every building is a tax on the army. B had 48 men at wave 6 against A's 44, but no walls; it was eaten in under two minutes.

Run C (the NEXT line and walls): 1.7.

### 1.3 The gap between the bot and a human

| Seed 1 | Wave reached | |
|---|---|---|
| Bench bot, `-policy build` | dies in wave 4 (468 s) | seeds 1-4: 4, 4, 4, 8 |
| Bench bot, `-policy post` | dies in wave 4 (455 s) | seeds 1-4: 4, 4, 4, 6 |
| Human, NEXT order, no walls (B) | dies in wave 6 | |
| Human, walls and riflemen (A), sloppy | comfortable at wave 9: 2 men lost in waves 2 to 7, 86 men and 2,357 banked at the wave 9 horn | |
| Human, NEXT order and walls (C) | comfortable at wave 9: 10 men lost in waves 1 to 8 (5 in wave 1), 139 men | |

The bot is not a model of a human, and it fails for reasons a human never has:
- It never fetches a crate (the truck stands by the post) and never searches a building: 250 every 60 to 90 s left on the street, 11% of A's income.
- It lays sandbags and nests only once "manned" (force at least the smaller of limit - 4 and 14 + 7 x wave), which under the force limit it rarely is: in seed 1 it had no wall at all.
- It spreads its men in a ring round the whole base in eight sectors, so each push meets an eighth of the army in the open.
- It spends first on buildings in the NEXT order (2,325 by wave 6 in B's version of the same order), so its army is 18 to 28 men when a human's is 30 to 45.
- It takes draft cards at random.
So the bot's wave is a floor, not a forecast. Balancing until the bot reaches wave 20 would hand a human a walk to wave 30; tuning must be measured against a human-like policy (1.6 lists what that policy does).

### 1.4 What does threaten

- A held roof draws the whole push to its door. Infected route to the nearest target; a held building's door costs 20 in their route map against 0 for a man in the open and 30 for one of your buildings, so a roof next to the approach is where the push goes. The door has 1,400 hp and mends at 18 a second; everyone standing on the door cell beats it (9 a blow, about 10 a second each), and a crowd packs several there at once. Run A put the 8 starting riflemen on the 16 m building beside the north road for wave 1: the door went and all 8 died in the street. Roofs are a trap with a small garrison, not the dominant strategy; only spitters (2% of a wave from wave 3, 6.4 a stone) touch men on a roof while the door holds.
- An army in the open is eaten. Once a crowd reaches men, each infected does 12 x (1 + 0.04 x wave) a blow (about 16 a second at wave 6) and a rifleman has 100 hp; there is no wall to stop them reaching the second rank. Run B lost 9 men in wave 2 turning to face a push and 64 in wave 6 in under two minutes.
- Buildings outside the wall. They are route targets (cost 30) and the horde comes round the end of a wall to them: A lost a Depot in wave 2, an Armory and a Depot in wave 4, a Depot in wave 6; B lost a Barracks and two Depots in wave 4. A lost Depot drops the force limit at once.
- New sides opening: east at wave 2, west at wave 3, south at wave 6. Every loss in A and B came from a side the defence was not facing.
- Spending on the tree early. Every 150 on a building is four riflemen not in the line; C lost 5 men in wave 1 and B was always broke.

Nothing else did: brutes (2.6% to 3.5%), bloaters, screamers, armoured, runners (11% to 20%), fog, night and the tide were all absorbed by a wall and a block of riflemen. No twist on seed 1 changed what A did.

### 1.5 Dominant strategies and slack

Each with the evidence. The first five carry most of it.

1. **Riflemen behind sandbags is the whole game to wave 9 and past.** A rifleman costs 35, takes 9 s and one place in the force, and does about 54 damage a second near the base (17 a hit, 88% hits, 0.13 s between shots with a short pause every fourth, 24 rounds, a 1.8 s reload cut to 1.2 within 18 m of the post). An ordinary infected has 35 hp at wave 1, 74 at wave 6, 120 at wave 10: 3, 5 and 8 hits. A walker (2.0 to 2.5 m/s) crosses a rifle's 25 m in about 11 s, so each rifleman stops about 7 walkers per lane at wave 6 before they arrive. In A, 18 riflemen and a 19-bag line held wave 3 (1,250 bodies) with no losses and nothing but sandbags damaged, and wave 7 (5,300) ended with nobody lost and nothing bitten. The unit trials agree: riflemen 133 to 138 kills per 100 supply, as good as anything on foot except the flamer (182 to 206); gunners 126 to 151, assault 116 to 118, snipers 62 to 97, grenadiers 68 to 71.

2. **Sandbags are almost free hit points.** 12 supply for 340 hp (and 12 more for 2.4 times that), placed anywhere from the first second, no prerequisite. A bite does 9; a 340 hp bag takes 38 bites, and it is being chewed inside the riflemen's 25 m while they fire. The crowd climbs only where four or more are packed in a cell, with a chance of 0.7 a second each. A 38 m line is 228 supply, the price of six riflemen. Fortifications in A cost 1,324 over eight waves (8% of what came in), and lost between 0 and 3,917 hp a wave, mended for nothing by putting the bags back.

3. **The MG nest outguns everything for its price.** 30 damage every 0.1 s that never misses and never reloads: 300 a second, for 190 supply, no place in the force, no training time, no prerequisite, 700 hp. Twin guns (150) doubles it; the Heavy Barrels card (common, taken twice in A) multiplies it by 1.5 each time: 1,350 a second for 340 supply and two cards, which is 25 riflemen. The trials: 4 nests 152 kills per 100 supply, 289 per nest. The infected route to men (cost 0) before your works (30), so a nest behind sandbags with men beside it is rarely bitten.

4. **Income grows with the horde; nothing that defends gets dearer.** Kill pay is one supply a kill at wave 1, thinning to one in 3.5 by wave 8, so a wave pays 400 at wave 1, 1,436 at wave 6, 2,457 at wave 10 in kills alone, plus a bonus of 60 + 15 x wave. A rifleman stays 35 and a sandbag 12. Men behind a wall do not die, so every wave's pay is added to an army that keeps everything it had: A's force at the ends of waves 2 to 8 was 20, 20, 28, 32, 46, 66 and 80 (the limit, not the money, held it back) while it lost 10 men. On top of that a supply drop lands every 60 to 90 s from wave 1 (+250 each), and the starting truck fetches it with no risk: 1,750 by wave 8 in A, 11% of all income, more than the wave bonuses (1,020).

5. **The live cap flattens the curve from wave 6.** On the web, no more than 2,600 infected are alive at once. Wave 6 (4,000) already fills it, and every wave after only runs longer: A's wave 8 (10,200 with the tide) took 279 s and never came nearer than 20 m to the post, against 9 m in wave 6. The damage a second the defence needs stops rising with the wave size; only health (+12% to +13% a wave around wave 8 to 10) keeps growing, slower than the army does. GAME_DESIGN's "past the cap a wave gets meaner, not longer" is not built.

6. **Everything is announced and far away.** The red gate marks show where the next wave comes from for the whole break; a toast and a voice give 10 s warning of each push; pushes start 125 to 165 m out and walk 40 to 60 s to the line; a wave pours in over 6 to 26 s per push, 14 to 22 s apart. A static block facing the right side with a wall in front is never surprised. In waves 1 and 2, 17 to 19 s of each wave passed with nothing in reach of any man.

7. **Money piles up.** The run starts with 500 and wave 1 pays 1,226 to 1,373 more. In A the supply at each horn was 1,018, 1,372, 1,087, 1,983, 747, 1,190, 787 and 2,357: a turtle is never short, it is capped by the force limit (8 more a Depot, 100 each) and by training (one man at a time per building, 9 s each at the post). The owner's own words fit: "the player is starting with too much money".

8. **The draft adds power every wave for free.** Eight cards by wave 9 in A; damage cards multiply (Match Ammunition x1.4 twice, Glass Cannons x1.6, Heavy Barrels x1.5 twice for nests and the post's gun), and Overwatch (+50% roof damage), Penetrators and High Explosive stack with research. Nothing in the horde's curve answers them.

9. **Air support pays for itself.** An airstrike is 150 and rearms in 40 s: 8 bombs of 420 damage in 9.5 m spread along about 45 m, which kills every ordinary infected up to wave 25 and leaves fire behind. At wave 5, where 2.4 kills pay 1 supply, 360 kills pay the strike back. A called 2,250 of support by wave 9 and still banked 2,354. The gunship (350, 75 s) and the AC-130 (500, 150 s) were not tested in play.

10. **Air units cannot be touched.** The light helicopter is attacked only by spitters' stones (24 if a stone finds it, and it usually moves away): in the trials it made 284 to 311 kills per 100 supply, twice anything on foot, and lost nothing. Not reached in play (it needs Motor Pool, Helipad, 340 and 35 s each), but it is the late-game version of the nest.

11. **Meta perks can be worth a whole wave.** Between runs, commendations buy +100 supply at the start (4 ranks: 900 instead of 500), +5% damage (4: +20%), +8% health (3: +24%), +4 force (4: +16), -4% recruit cost (3: -12%) and free rerolls. A run to wave 8 earns about 65 (2 a wave, 1 for every 500 killed: A had killed about 26,000), and every rank of every perk costs 507 in all, so eight good runs buy the lot. The Editor here had none; the owner's browser may have all of them. Ranked play needs them off (GAME_DESIGN 3.1, 3.17).

12. **Most of the tree is optional.** A won with the post, one Barracks with a Tech Annex, depots, sandbags and nests, and one Weapons level; B, which built what the NEXT line asks without walls, died at wave 6, and C, which built it with walls, was no safer than A, only poorer early. The buildings cost (2,325 by wave 6 in B), they stand outside the wall and get bitten, and the troops they unlock are not better per supply than riflemen (gunner about 1x, flamer 1.4x, assault 0.85x, sniper and grenadier 0.5 to 0.7x in the trials). For a player who has found the wall, the base-building half of the game is not needed.

What was looked for and is not a source of ease: roof garrisons (1.4: the door falls); doors that never break (they do, and a held building's door is where the horde goes); the horde ignoring targets (it routes to men first, then held doors, then your works, all within 6 m of each other in route cost, and it does go round a wall's end); pathing into a single kill zone (pushes come from up to four sides from wave 6 and pick a new road each wave, but a sandbag box covers all four).

### 1.6 What a human-like bench policy needs

For the next tuning pass the bench must play like A, or every number will be soft:
- fetch every crate with the truck, search the nearest buildings with a man or two (not a full garrison);
- sandbags from the first second across the gate side, then the sides as they open, put back every break; one or two MG nests by wave 2, then more with the money left;
- the army in one block inside the wall, facing the side the gates show, moved only between pushes;
- depots before the force fills; the post and one Barracks training all the time; buildings inside the wall or behind the post;
- airstrike on the thickest crowd whenever it is ready and the money is there;
- draft cards by a fixed order of value (damage, Heavy Barrels, reload, pierce, force).
Success check for that policy: it should match A on seed 1 (no losses waves 3 to 7, reaches wave 9 with 80+ men).

### 1.7 Run C: the NEXT line and walls

| Wave | Men lost | Buildings bitten | Nearest to the post | Supply start -> end | Earned | Force at the end |
|---|---|---|---|---|---|---|
| 1 | 5 | 0 | 12 m | 500 -> 101 | 1,224 | 14 / 28 |
| 2 | 1 | 3,132 hp, Comms Tower lost (outside the east wall, not yet built) | 5 m | 261 -> 404 | 1,348 | 22 / 28 |
| 3 | 1 | 1,012 hp | 21 m | 28 -> 144 | 1,120 | 30 / 36 |
| 4 | 0 | 563 hp | 13 m | 74 -> 247 | 1,053 | 34 / 44 |
| 5 | 1 | 855 hp | 21 m | 12 -> 186 | 1,332 | 52 / 60 |
| 6 | 0 | 2,104 hp | 22 m | 77 -> 186 | 1,588 | 73 / 76 |
| 7 | 0 | 3,626 hp | 25 m | 25 -> 301 | 1,891 | 96 / 96 |
| 8 (tide, 10,200) | 2 | 5,957 hp | 29 m | 102 -> 344 | 4,345 | 140 / 140 |

The same build that killed B at wave 6, with a wall round it, lost 10 men in eight waves, 5 of them in wave 1 while the wall was nine bags long. It had no MG nest and spent everything as it came (4,250 on buildings, 1,300 on research, 7,045 on troops, 672 on sandbags, 750 on air support) and reached the force limit's ceiling (120 from depots, +20 from a card) during the tide, with 105 riflemen, 13 gunners, 11 medics, 7 grenadiers and 3 snipers. The horde never came nearer than 21 m to the post after wave 2, and lost buildings were the only damage. Weapons III, Armour II. Waves 6 to 8 were the easiest of the run.

So walls are the switch between "dies at wave 6" (B) and "never in danger" (A, C), whatever is built behind them. Following the NEXT line is not a mistake once the wall is up; it only slows the force down early.

### 1.8 In short

- The defence's power grows with what it has already earned, and nothing it buys gets dearer or dies behind a wall; the horde's per-second pressure stops growing at the 2,600 cap (wave 6) and its health grows about 12% a wave.
- Twelve supply of sandbag does what a rifleman does for a second's worth of the crowd, and an MG nest does the work of 6 to 25 riflemen; neither needs a building, a place in the force or a minute of training.
- Every threat in the game is a positional one (a door, a flank, a building outside the wall, men caught in the open), and a block of men in a sandbag box facing the gate marks answers all of them by wave 3.
- The bench bot is far below a human: it dies at wave 4 on seed 1, where a careful human is in no danger at wave 9 with 86 to 140 men. Any balance target must be set by a human-like policy (1.6), not by this bot.

## 2. The plan

Status: built, except P7 (the Alpha), ranked mode and A2; section 3 has the shipped values and what the bench says. Every number below is the starting value; 2.7 says how they are calibrated and 2.8 the order to build in. "Now" is the live value at commit `0563d39`.

### 2.1 Targets

Measured with the browser's limits (2,600 alive, 260 sleepers), no meta perks, seeded twists, seeds 1-8.

| Who | What must happen |
|---|---|
| Newcomer, wave 1 | Wins wave 1 with the 8 starting riflemen and no orders at all: at most 2 men lost, nothing within 10 m of the post. |
| Builds nothing beyond the post (`-policy post`) | Dies in wave 3 or 4. |
| The NEXT order, no micro, few walls (`-policy build`) | Dies in wave 6 to 8. |
| Skilled human, the owner (`-policy skilled`, 2.7) | First man lost by wave 2-3 on at least 6 seeds of 8. In wave 4 or 5: at least 15% of the force lost, or a wall line broken, or a building lost, on at least 6 of 8. Median death in wave 12, every seed between 10 and 15, none before wave 8. |
| The best players | Past 15, but each wave from 9 on is at least 15% harder than the last in what it takes to kill it (health x specials), for ever. No policy reaches wave 25. |
| Leaderboard | On one seed the skilled policy's score spread over 5 repeats is at most 12% (GAME_DESIGN test 15), and skilled scores at least 2x build. |

Today: skilled play is in no danger at wave 9 (1.3), so every target from row 4 down fails; rows 1 to 3 roughly hold already (post dies in wave 4, build in wave 4 to 8).

### 2.2 The four ideas

Section 1 comes down to four faults; each group of changes answers one.

1. **The wall is a switch.** Behind sandbags nobody dies, so nothing is ever replaced (1.5 items 1-3, 1.7). Answer: three things that get past a wall and each has its own answer in the tree: spitters that throw over it (answer: snipers, a sortie, a roof), a brute pack that leads the push and breaks it (answer: grenadiers, snipers, a second line, an airstrike), and bites that grow with the wave (answer: barriers, repair, depth). Walls stay good; they stop being enough.
2. **Pressure stops at wave 6.** The live cap turns bigger waves into longer ones (1.5 item 5). Answer: a wave is never more than 3,600 bodies; what the table asks for beyond that is paid in health and specials, and from wave 9 a compounding step on top. This is GAME_DESIGN's "past the cap a wave gets meaner, not longer", in its simplest form.
3. **Income compounds.** Pay follows the body count and nothing gets dearer (1.5 items 4, 7, 9). Answer: each wave carries a fixed purse that grows in a straight line; smaller start; smaller, rarer crates; the free power (nests, cards, perks) priced or trimmed.
4. **One block facing the gate mark answers everything.** (1.5 item 6.) Answer: two sides at once from wave 4, sides opening earlier. The marks and the 10 s warning stay: the player always knows where and when, and has to split the force anyway.

Fairness rule for everything below: it has a name, a look of its own, a line in the break's forecast the wave before it first appears, a pin on the map while it matters, and a one-time tip (the tip line in `Hud.Next.cs`) that names the answer. No colour codes; a locked thing says what it needs. Nothing in this plan hides information the player has today.

### 2.3 What stays easy on purpose

- Wave 1 is unchanged: 400 bodies, north only, 45 s after the start, plain infected only, a card afterwards. The 8 riflemen and the post's gun win it untouched (target row 1).
- Wave 2 teaches the flank and nothing else: the same plain infected, a second, smaller push from the east 18 s after the first, both marked for the whole break.
- Nothing new before wave 3: spitters first appear in wave 3 (a handful), the brute pack in wave 4, two sides at once in wave 4, the first Alpha in wave 5. One new thing a wave, each forecast the wave before.
- Sandbags stay available from the first second with no prerequisite. The NEXT line, the tips, the gate marks, the 10 s warning and the 30 s break all stay. Breaks are not shortened (see 2.5).
- A card after every wave stays; the cards get smaller (2.4 D1), not rarer.
- Supply is tighter but a first Barracks (150) and four riflemen still fit in the opening 300 plus wave 1's purse.

### 2.4 The changes

Each: what it counters, now -> start value, where, why it is fair.

**Pressure**

P1. **Body cap: a wave gets meaner, not longer.** Counters 1.5 item 5.
- Bodies in a wave = min(table, 3,600). W = table / bodies (1 up to wave 5; 1.11 at wave 6, 1.47 at 7, 1.89 at 8, 2.39 at 10, 3.64 at 15, 4.89 at 20). The surplus is split evenly: ordinary health x sqrt(W), and the share of brutes, armoured and spitters x sqrt(W) (caps: brutes 12%, armoured 35%, spitters 5%). Same rule on desktop, so both play the same game.
- Table for waves 2 to 5 rises a little to keep the opening honest with less money about: 400 / 900 / 1,500 / 2,300 / 3,200, then as now (4,000, 5,300, 6,800, +900).
- Where: `Game.Director.cs` `WaveSizeAt` (return bodies; add `WaveWeight(w)`), `PlainHealth` callers in `SpawnZombie`, `RunnerShare`/`BruteShare` and the armoured and spitter rolls in `SpawnZombie`. `Bench.cs` tune names: `Game.bodyCap`.
- Fair: the wave banner already gives the count; add the health of an ordinary infected next to it ("3,600 hostiles, 131 health each"), so the player reads the escalation as a number.

P2. **Endless step.** Counters the flattening after the force limit is reached.
- From wave 9, health, bite and stone damage x 1.07 per wave, compounding: E(w) = 1.07^(w-8). With P1 an ordinary infected has 78 hp at wave 6, 103 at 7, 131 at 8, 168 at 9, 212 at 10, 329 at 12, 597 at 15, 1,443 at 20 (now: 74, 85, 96, 107, 120, 148, 195, 290).
- Where: `Game.Director.cs` next to `PlainHealth` (`Game.endless = 1.07f`, `Game.endlessFrom = 8`); bite in `ZombieHorde.cs:795`.
- Fair: it is the leaderboard's clock. Exponential growth beats any army that is capped at 120 to 140 places, so every run ends and the wave reached separates players. It is the first knob for "the best climb too far" (1.05 to 1.10).

P3. **Two sides at once, and sides open earlier.** Counters 1.5 item 6 and the single block.
- Pushes: wave 1: 1; waves 2-3: 2; waves 4-5: 3; wave 6 on: 4 (now `1 + w/3`, +1 from 7: 1, 1, 2, 2, 2, 3, 4). South opens at wave 5 (now 6).
- From wave 4 pushes leave in pairs: the second of a pair 0 to 4 s after the first, pairs 20 to 28 s apart (now every push 14 to 22 s after the last, so a block can turn to face each in order).
- Walkers of one push share a pace: one base of 2.1 to 2.4 m/s per push, each body +-0.12 (now each 2.0 to 2.5), so a push lands as a block instead of a 14 s stream.
- Where: `Game.Director.cs` `PlanWave` (the `open` test, `n`, the `t +=` line), `SpawnZombie` (speed; add `Push.pace`).
- Fair: both gates of a pair are marked for the whole break and warned 10 s ahead, as now. The answer is to split the force or wall one side heavily: a decision, not a reflex.

P4. **The brute pack leads and breaks walls.** Counters 1.5 items 1-2. Today 60 brutes at wave 4 are a third of the wave's health and never matter: at 1.7 m/s they arrive last and alone.
- Brutes of a push spawn in the first 20% of its pour and walk at the push's pace (2.1 to 2.4, now 1.7). Blow against sandbags, barriers, wire and nests 60 -> 90 (a 300 hp bag in 4 blows). Health, share (from wave 4) and damage to men unchanged.
- Where: `Game.Director.cs` `SpawnZombie` (take brutes from a per-push count while `p.left > 0.8 * p.count`), `ZombieHorde.cs:843` (structure blow), `:317` pace.
- Fair: huge body, already has its own model and walk; add a "BREAKERS" pin on the pack and "Brutes lead the push: grenades, snipers, or a second wall" as the wave 4 forecast and tip. They can be shot the whole way in: 53 rifle hits each at wave 4.

P5. **Spitters throw over walls.** Counters 1.5 item 1 (nobody dies behind a wall) and gives the first losses at wave 3.
- A spitter with no roof or helicopter target stops 22 m from the nearest man or nest in the open and throws at him: 16 a stone (the existing open-ground value), roofs stay at 0.4x = 6.4 (owner decision), nests take 40. One stone per 4 to 6.5 s after the 0.9 s wind-up, as now. 22 m is inside a rifle's 25 m, so they can always be answered.
- Share: 0.5% + 0.2% x wave from wave 3, cap 5% after P1 (now about 2% + 0.1% x wave): 17 in wave 3, about 65 in wave 6, about 140 in wave 10. Worst case in wave 3, nobody shooting at them: 8 per push x about 4 stones x 16 = 500 damage, five riflemen; expected with ordinary fire 1 to 3. This share is the knob for "first losses by wave 3".
- Men pick them out by role: snipers (48 m) take the nearest brute, spitter or screamer in reach before anything else; machine gunners prefer spitters within 29 m. Riflemen stay on the nearest body. This is the job the trials say the sniper lacks (62 to 97 kills per 100 supply, the worst on foot).
- Where: `ZombieHorde.cs:720-745` (thrower), `Game.cs:641` `HighTarget` (add a ground pass using the unit cells the bite code already uses, not a loop over all units per spitter), `Game.cs:686` (damage), `Unit.cs:404, 660-701` (`FindNearest` -> a `FindSpecial` walk over the same grid buckets, checked every 0.5 s, not every frame), `Game.Director.cs:267` (share).
- Fair: taller worker body, the stone's arc is visible for 0.7 s and more, the hit is on where the man stood (moving dodges it). Forecast in wave 2's break: "Spitters next wave: they throw over walls. Snipers pick them off."

P6. **Bites on works grow with the wave.** Counters 1.5 item 2 (a bag is 38 bites at every wave).
- Blow against any structure 9 -> 9 x (1 + 0.08 x wave), then x E(w): 11.2 at wave 3, 13.3 at 6, 18.5 at 10, 32 at 15. Doors stay at 9 flat: roofs are already a trap (1.4) and need no nerf.
- Where: `ZombieHorde.cs:843`.
- Fair: wall health bars already show; it only asks for Stack higher, barriers and repairs as the run goes on.

P7. **The Alpha, every fifth wave.** The danger spike at wave 5 and a set piece for the leaderboard. (In GAME_DESIGN; not built.)
- Waves 5, 10, 15...: one Alpha with the last push of the wave (two from wave 15). Health 60 x an ordinary of that wave x (wave / 5): about 3,900 at wave 5, 25,000 at wave 10. Pace 1.9. Blow 60 to men, 220 to works. Every 8 s it roars: everything within 13 m comes on faster for 6 s (the screamer's effect). Small arms do half damage to it; sniper rounds, grenades, shells and bombs do full. Pays 150 when it dies.
- Where: a new class in `ZombieHorde.cs` (constants at line 162, `Damage` at 437), spawned from `Game.Director.cs` `TickWaves`; pin in `Hud.Marks.cs`.
- Fair: forecast a full wave ahead ("NEXT: ALPHA"), its own pin and health bar on the map from the moment it spawns, slow enough to hit with an airstrike. Build it last (2.8): it is new content, the rest are numbers.

**Fortifications**

F1. **Sandbags.** 12 -> 16 supply; 340 -> 300 hp; Stack higher 12 -> 20 for x2.4 -> x2.0. Still from the first second. Where: `Game.cs:45` `CostSandbag`, `Game.Build.cs:17`. A 38 m line goes from 228 to 304.

F2. **Barrier needs an Armory.** 32 -> 45 supply, 1,100 hp unchanged (today it is cheaper per hit point than a sandbag and needs nothing). It becomes the answer to P4 and P6 that the tree sells. Where: `Game.Build.cs:18`, `Game.Base.cs:725` `SiteNeeds` (says "Needs an Armory" like the mortar).

F3. **The MG nest is crewed.** Counters 1.5 item 3.
- Takes 2 places in the force; needs a finished Barracks; 190 -> 220 supply; damage 30 -> 22 a round (300 -> 220 a second); Twin guns 150 -> 180. A nest is then about four riflemen's fire for 220 supply and 2 places (four riflemen: 140 and 4 places): the choice when the force is full, not always.
- Where: `Game.cs:33, 35`, `Game.Build.cs:21`, `SiteNeeds`, `Population` in `Game.Base.cs` (count 2 per standing nest; a nest cannot be laid with the force full, and says "Force full: build a Depot"), the bot's nest line `Game.cs:1126`.
- Fair: the card and the button say "2 force"; same rule as every man.

F4. Repair price, salvage and Undo stay. Wire, barrels and the mortar stay.

**Economy**

E1. **Starting supply 500 -> 300.** The owner's words. Where: `Game.cs:45` `StartSupply`.

E2. **A purse per wave.** Counters 1.5 items 4, 7 and 9.
- A wave pays Purse(w) = 300 + 110 x w in kills, shared evenly over its bodies (410 at wave 1, 630 at 3, 960 at 6, 1,400 at 10, 1,950 at 15; now 400, 730, 1,436, 2,457 and rising with the body count). Tide and Encircled pay x1.25. Strays and sleepers pay 1 per 5 kills (now the wave's rate: 1,164 in run A). The wave bonus (60 + 15 x wave) and the early call stay.
- Run A's income to wave 9 falls from 15,708 to about 9,300 (start 300, purses 6,360, strays about 500, bonus 1,020, crates about 900, refunds). It spent 12,854 and banked 2,354, so the cut removes the bank and about a third of the army. It also ends the airstrike paying for itself: at wave 6 a kill is worth 0.27, so 360 kills return 96 of the 150.
- Where: `Game.cs:1010` `OnZombieKilled` (per = waveTotal / Purse), `Game.Director.cs:75` `KillsPerSupply`; `Bench.cs` tune names `Game.purseBase`, `Game.purseStep`. The Bounty and Blood Money cards multiply the purse.
- Fair: the break shows "Wave 6 bounty: 960" beside the count; income is now a number the player can plan on.

E3. **Crates.** 250 -> 150, every 60-90 s -> 80-120 s. Where: `Game.cs:1681, 1720` and the three texts that say +250 (`Game.cs:1705, 1722`, `Hud.Marks.cs:128`).

E4. **No cap or decay on banked supply.** Considered and rejected: it punishes saving for a Helipad, it is one more rule to explain, and E1-E3 remove the bank at its source. If the skilled policy still ends breaks with more than 600 unspent after wave 6, lower `purseStep`, not the bank.

**Draft and perks**

D1. **Smaller cards.** Counters 1.5 item 8. One card a wave stays. Where: `Upgrades.cs:39-83`, texts on the same lines.

| Card | Now | Start |
|---|---|---|
| Match Ammunition (x2) | +40% | +25% |
| Belt Feed, Submachine Drills (x2) | +35% | +25% |
| Heavy Barrels (x2) | +50% | +25% |
| Extended Magazines (x2) | reload -33% | -20% |
| Elite Training (x2) | +25% | +15% |
| Glass Cannons | +60% damage, -40% health | +40%, -40% |
| Overwatch | roof damage +50% | +30% |
| Reinforced Sandbags (x2) | damage taken -50% | -30% |
| Conscription (x4) / Deep Reserves (x2) | +10 / +20 force | +6 / +12 |
| Salvage Crews (x3) | +1 supply a second | +0.5 |
| Bounty (x2) / Blood Money | kills +50% / x2 | +25% / x1.5 |
| Supply Line (x2) / Skeleton Crew | cost -20% / -50% | -10% / -30% |
| Forward Air Controller / Air War | cooldown -40% / -50% | -25% / -35% |

D2. **Perks.** Counters 1.5 item 11. Ranked runs ignore every perk (GAME_DESIGN 3.17; where: `Meta.Apply`, `Meta.FreeRerolls`). Unranked: Stockpile +100 -> +50 a rank, Veterans 5% -> 3%, Better Plates 8% -> 5%, Barracks +4 -> +2 (`Meta.cs:20-25`). The title screen says which mode the run is.

**Air**

A1. **Airstrike.** Cooldown 40 -> 60 s, price stays 150 (`Game.cs:53`). E2 has already ended the payback and P1-P2 end "kills every ordinary to wave 25": 8 bombs of 420 stop one-shotting at wave 13 (329 hp at 12, about 400 at 13).

A2. **Gunship, AC-130, helicopter: measure first.** Not played in section 1. Once the skilled policy uses them (2.6), if any makes more than 1.5x the kills per supply of riflemen: the helicopter takes 4 places in the force and a stone that finds it does 24 -> 40; the gunship and AC-130 get +25% cooldown. Do not change them blind.

### 2.5 Left alone, and why

- **Break length (30 s) and the first wave (45 s).** Shorter breaks hit phone players and newcomers hardest and a skilled player least (he pauses to think). The wave itself is the clock.
- **Gate marks and the 10 s warning.** They are what makes P3 fair.
- **Doors and roofs.** A small garrison already loses its door (1.4); spitters stay at 0.4x on roofs. Roofs become one of the answers to P5, which is the role they should have. Watch Overwatch plus Barred Doors in the bench; if a full roof becomes the new wall, the door's blow takes P6's scaling too.
- **Riflemen.** 35 supply, 17 a hit: unchanged. They stay the backbone; P4, P5 and P7 are what they cannot answer alone, which is what makes the Annex and the Armory worth their price (1.5 item 12).
- **Twists.** Unchanged; with the base pressure up they will start to matter. From wave 10, if needed, a wave draws two.
- **Force limit** (20 + 8 a Depot, 120 at most). It is the fixed ceiling P2 climbs past.

### 2.6 The skilled bench policy

`-policy skilled` (`BotPlan.Skilled` in `Game.Bot.cs`), through the same calls a player's clicks make. It is the stand-in for the owner; without it no number in 2.4 can be checked. Everything in 1.6, plus the answers to the new threats:

1. Crates: the truck fetches every crate whose route is clear of awake infected within 25 m; a pair of men searches the nearest unsearched building in each break.
2. Walls: sandbags across the marked gate side from the first second, 16 to 20 m out; a side wall for every gate marked this break before the horn; lost pieces put back each break (`lostWorks`); Stack higher once the force is at the limit; barriers in place of bags on the brute side once the Armory stands. From wave 4 a second line 6 m behind the first on any side that had a breach.
3. Buildings go inside the wall or behind the post. Depots before the force is within 4 of the limit. The post and every Barracks train all the time.
4. The army stands in blocks 3 to 5 m behind the wall, split across the marked sides in proportion to each push's count (the plan is known: `pushes`), and moves only between pushes.
5. Composition after the Annex: 1 sniper team per 12 men from wave 3 (spitters), 1 grenadier per 8 from wave 4 (brutes, the Alpha), 1 medic per 10, machine gunners on the widest side, riflemen for the rest. Nests when the force is within 6 of the limit.
6. Retreat: a block whose wall is open in front of it and that has lost a quarter of its men this push falls back to within 10 m of the post (the fast-reload ring) and returns in the break.
7. Calls on cooldown, when paid for: the airstrike along the densest 45 m of crowd outside 12 m of any man (`grid.crowd`), kept for the brute pack or the Alpha when one is forecast; gunship and AC-130 on the heaviest push once researched.
8. Cards by a fixed order: damage for the commonest troop, reload, pierce, force, Heavy Barrels if 2 or more nests, Reinforced Sandbags, then economy; never Blood Money after wave 6.
9. Research: Weapons first, then Armour, as the money allows after troops and depots.
10. Roofs: one roof beside the heaviest gate gets the snipers and 8 riflemen if its door is inside the wall; otherwise none.

Validation before any tuning: on the live values (commit `0563d39`), seed 1, it must do what run A did or better: no man lost in waves 3 to 7, wave 9 reached with 80 or more men and 1,000 or more banked. If it cannot, it is not skilled yet and nothing may be tuned against it.

### 2.7 The calibration rule

- Runs: seeds 1-8, `-policy post`, `build` and `skilled`, web limits, perks off, `-twists seeded`, to death or wave 25. Read: wave of death, men lost per wave, wall pieces lost per wave, supply at each horn, seconds per wave.
- Pass: every row of 2.1. In short: post 3-4, build 6-8, skilled median 12 inside 10-15, skilled's first loss by wave 3 and a real loss in wave 4-5 on 6 seeds of 8, wave 1 clean for all three.
- Never tune so that a weaker policy lives longer by softening the curve; if `build` dies before wave 6, teach the NEXT line to ask for a wall (it does not today) before touching a number.
- Which knob for which miss, one at a time, in this order:
  - skilled loses nobody by wave 3: spitter share (P5) up by 0.3%; then the wave 2-3 table.
  - no real loss in wave 4-5: brute pack pace and blow (P4); then the pair gap (P3).
  - skilled dies before 10: `purseStep` up 10 at a time; then the nest back toward 30 a round.
  - skilled passes 15: the endless step 1.07 -> 1.09 (P2); then the body cap's health share.
  - post survives wave 4: wave 3-4 table up; post dies before 3: spitter share down, never wave 1.
  - breaks end with more than 600 unspent after wave 6: `purseStep` down.
  - waves longer than 240 s: lower the body cap (more weight, fewer bodies).
- Then the owner plays it. The bench sets the first value; the owner's "first lost men at wave N, died at wave M" on two runs sets the last.

### 2.8 Build order

Smallest change with the most effect first. Each step: compile check, bench on seeds 1-4 with all three policies, a line in section 3 of this file (to be added) with the numbers. The forecast line, pin and tip of a mechanic ship in the same step as the mechanic.

0. **The skilled policy** (2.6) and its validation on live values. No game change. Everything after is measured with it.
1. **Economy numbers** (E1, E2, E3): start 300, the purse, crates. A dozen lines in `Game.cs` and `Game.Director.cs`, plus the bounty in the break's forecast.
2. **Body cap, weight and the endless step** (P1, P2), with the health figure on the wave banner. `Game.Director.cs` only, plus one line in the bite.
3. **Fortification numbers** (F1, F2, F3, P6): sandbag, barrier behind the Armory, the crewed nest, bites that grow.
4. **Cards and perks** (D1, D2): numbers and texts in `Upgrades.cs` and `Meta.cs`; perks off when ranked.
5. **Push plan** (P3): counts, south at wave 5, pairs, one pace per push.
6. **The brute pack** (P4): spawn order, pace, blow, pin, tip.
7. **Spitters over walls and the role targeting** (P5): the largest code change of the numbers work; watch for per-frame cost (no loop over all units per spitter, no allocation in the target search).
8. **Airstrike cooldown** (A1); then measure the gunship, AC-130 and helicopter with the skilled policy (A2).
9. **The Alpha** (P7).
10. **Calibrate** (2.7) over seeds 1-8, write the result here, update BASE_BUILDING section 8 and GAME_DESIGN where the numbers differ, and only then hand it to the owner.

Steps 1 to 4 are numbers and can land in one sitting; they should already bring the skilled policy's first losses forward and stop the bank. Steps 5 to 7 are what make it hard for a wall player; step 9 is what makes wave 5 and 10 feel like events.

### 2.9 Risks to watch

- **Bullet sponges.** At wave 15 an ordinary infected has about 600 hp, 35 unimproved rifle hits. That is the endless tail and is meant to end runs, but if waves 9 to 12 feel like shooting sandbags, move weight from health to specials (the split in P1: health x W^0.4, shares x W^0.6).
- **Spitters are the sharpest new knob.** Too many and the answer becomes "no infantry"; keep the cap at 5% and the range inside a rifle's.
- **The purse makes stalling pointless but also makes Tide waves poor**; the x1.25 is there for that.
- **Phone play.** Pairs of pushes ask for two looks at the map in one wave; the pins and the minimap must carry it. Check at 812x375 before shipping step 5.
- **Performance.** Nothing here adds bodies; P1 removes them (3,600 a wave against 8,600 at wave 10). P5 and the role targeting are the only new searches and must use the grid buckets.
- **The bench is still not a human.** A scripted policy does not panic, misclick or look away; expect the owner to land one or two waves under the skilled policy, and set the targets by his runs in the end.

## 3. What was built, and what the bench says

### 3.1 First, a bench fix

With nothing drawn (`-batchmode -nographics`) a soldier's muzzle stayed at the map's centre, so every piercing shot (machine gunners, snipers, rifles with Penetrators) was traced along the wrong line and mostly missed. Fixed in `SoldierActor.LateUpdate` (commit `868ea28`). The fix touches the bench only; the game was always right. Every headless number before it undercounts gunners, snipers and pierce cards, including the unit trials in 1.5 (the sniper's "62 to 97 kills per 100 supply" and the gunner's figures). Treat those as lower bounds. Every number in this section was taken after the fix.

### 3.2 The skilled policy on live values

`-policy skilled` (`Game.Skilled.cs`) does most of 2.6:
- crates by truck;
- walls on each marked side, built before the horn and put back each break;
- buildings behind the post;
- men before buildings, and Depots ahead of the limit;
- MG nests behind the wall;
- the army shared over the sides by what comes at each;
- cards taken by worth.

Not done from 2.6: barriers, the second line, the retreat, the roof garrison and air calls.

The flags that shipped as defaults are `skClose=1` (blocks stand close behind the wall), `skTrim=2` and `skFall=0`.

Live values (commit `0563d39` numbers, 2,600 alive, seeds 1-8, run to wave 12, M3 below):

| Seed | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 |
|---|---|---|---|---|---|---|---|---|
| Died in wave | alive 12 | 5 | alive 12 | 5 | 6 | alive 12 | 5 | alive 12 |
| First man lost | w4 | w3 | none | w4 | w4 | w7 | w4 | w4 |
| Banked after wave 11 | 8,057 | - | 14,144 | - | - | 2,360 | - | 2,494 |

Median 9.25. The first loss came by wave 3 on 1 seed of 8. On the four seeds that live, nothing threatens after wave 5 and the bank grows without limit. That is section 1's finding again, by a second route.

It fails 2.6's validation: no loss in waves 3-7 on only 2 of 8 seeds. On the other four seeds it dies in waves 5-6, and always the same way. It sets its Depots and Barracks in the open ground south of the post, outside the walled box. The wave-4 pushes eat them, and the force limit collapses (seed 4 fell from 54 places to 10, seed 7 from 54 to 2).

So the bot is still about four waves weaker than a careful human on the live game. Run A in section 1, a hand-steered run, lost 2 men in waves 2-7. Everything below is read with that gap in mind.

### 3.3 The plan's start values: too hard for every policy

With every value of 2.4 at its start (start 300, purse 300 + 110 a wave, crates 150 every 80-120 s, and the rest), all three policies died in wave 4 on every seed. Skilled H1 and H2 died in wave 4 on all 8 seeds; build was [3,3,3,3,4,4,5,6] and post [4 x7, 5].

To see which change does it, I put the changes back to live one group at a time (skilled, seeds 1-4, to wave 12):

| Run | Back at live | Skilled died in |
|---|---|---|
| A1-A6 | pairs, or brute blow, or start 500, or the old nest, one at a time | 4, 4, 4, 4 in every run |
| C1 / C3 | no spitters / no bite growth and 12-supply bags | 4, 4, 4, 4 |
| C4 | all of A and C together | 5, 5, 5, 6 |
| R1 | everything except the economy | 4, 4, 4, 4 |
| R0 | everything (body cap and smaller cards kept) | 4, 5, 5, alive |
| R2 / R3 / R4 / R5 | everything except fortifications / pushes / spitters / bites, brutes and endless | 4-7 / 5-9 / 4-alive / 4-alive |
| E1 / E2 / E3 | only the start (300) / only the purse / only the crates kept new | 4-alive / 4-6 / 4-6 |

What this shows:
- Wave 4 is a knife edge for the bot.
- The economy is the largest single lever. The new economy alone (R1) holds the bot to wave 4 on every seed. Every other group, alone, moves it by a wave at most.
- Each tightening of the economy costs it the run.

### 3.4 The calibration that shipped (K)

These are the values in the code now. Where a value differs from 2.4, the plan's start value is in brackets.

- **Economy:**
  - start 400 [300];
  - purse 450 + 130 a wave [300 + 110], so 580 at wave 1, 1,230 at wave 6 and 1,750 at wave 10, x1.25 on Tide and Encircle;
  - strays 1 per 5 kills;
  - crates 200 every 70-100 s [150, 80-120].
- **Pushes:**
  - 1 / 2 / 2 / 2 / 2 / 4 by wave [1/2/2/3/3/4];
  - pairs from wave 5 [4];
  - south opens at wave 6 [5];
  - one pace a push.
- **Brutes:** the pack leads; blow on works 75 [90].
- **As planned:**
  - body cap 3,600 (W starts at wave 6, since the table for waves 2-5 was not raised);
  - endless x1.07 from wave 9;
  - spitters 0.5% + 0.2% a wave from wave 3, 22 m, 16 a stone (40 to a nest, roofs 0.4x);
  - snipers and gunners pick out specials;
  - bites x(1 + 0.08 x wave);
  - sandbags 16 / 300 hp / Stack higher 20 for x2;
  - barrier 45, needs an Armory;
  - nest 220, 22 a round, 2 force, needs a Barracks;
  - the card table D1;
  - perks halved;
  - airstrike every 60 s.

The bench knobs are all static fields, so `-tune` lines (`Game.purseStep=`, `Game.pairFrom=`, `Works.Sandbag.hp=` and so on) reach every one.

Seeds 1-8, web limits, seeded twists, perks off:

| Policy | Live: died in | Live median | K: died in | K median | Target (2.1) |
|---|---|---|---|---|---|
| post | 4,4,4,4,5,5,5,9 | 4.5 | 4,4,4,4,4,4,4,5 | 4 | 3-4: met (one seed in 5) |
| build | 4,4,4,5,6,7,8,alive 12 | 5.5 | 3,4,4,5,5,5,7,7 | 5 | 6-8: **not met** |
| skilled | 5,5,5,6, alive 12 x4 | 9.25 | 4,4,4,4,4,5,5,5 | 4 | median 12 inside 10-15: **not met** |
| skilled: first man lost by wave 3 | 1 of 8 | | 6 of 8 | | 6 of 8: met |
| skilled: real loss in wave 4-5 | 7 of 8 | | 8 of 8 (5 died in wave 4) | | 6 of 8: met |
| wave 1 | no man lost for any policy | | no man lost for any policy | | met |

Why K and not something kinder to the bot:
- 2.7 says never to soften the curve to help a weaker policy.
- The owner, who plays far better than this bot, finds the live game easy. On live values the bot already dies in wave 5-6 on half the seeds.
- Applied to K, the gap of about four waves (3.2) puts a careful human around waves 8-10. That is an inference, not a measurement.
- The softer economies (G6: start 500, purse 500 + 150, live crates) only moved the bot to [4,4,4,5,5,6,6,15]. That is a wider spread with the same floor, and it gives back the bank.

What K does to a run: banked supply at the end of each break stays under 600 in waves 1-3 for every policy, and nobody lives long enough to bank (live: the same early, then 1,000 to 4,000 by wave 8 on the seeds that live). Spitters cost the skilled bot its first men in wave 3 on 6 seeds of 8.

### 3.5 In the Editor

The same skilled policy ran on seed 1 in Play mode (`Bench.Launch`, 4x speed) with the shipped values. I could not play by hand: the desktop-control request went unanswered.

| Wave | Men lost | Wall pieces lost | Buildings lost | Closest approach to the post | Banked at the break |
|---|---|---|---|---|---|
| 1 | 0 | 0 | 0 | 22 m | 294 |
| 2 | 0 | 0 | 0 | 21 m | 111 |
| 3 | 0 | 0 | 0 | 22 m | 150 |
| 4 | 19 | 37 | 6 (every Depot and Barracks) | 3 m | 1,094 (nothing left to spend it on: force 25 of 20) |
| 5 | 29, fell | 56 | 1 | 2 m | - |

Wave 4 is the cliff the bench shows: the brute-led pair of pushes breaks the north and east lines, and the buildings outside the wall go with them.

Telegraphs seen in screenshots, at 1920x1080 and at 812x375 with the phone settings (TestDpr 2, touch):
- the bounty on the break line ("Wave 1 in 40 s · bounty 580", and 970 before wave 4);
- the "Brutes next wave: they lead the pushes and break walls." toast at the end of wave 3;
- the BREAKERS pin on the brute pack in wave 4;
- the Barrier and MG Nest cards locked with "ARMORY" and "BARRACKS".

In code but not caught on a screenshot:
- the banner's health figure;
- the spitters and pairs forecasts and the three one-time tips;
- "brutes leading" on the 10 s toast;
- "FORCE FULL" on the nest.

The screenshots also caught a stray byte before the middle dot on the break line ("Â·"). My patch script had put it there while making these edits, and it was fixed before commit.

### 3.6 Not done

- **P7, the Alpha.** It is not built, so wave 5 has no set piece.
- **Ranked mode.** It does not exist yet, so perks are halved rather than off.
- **A2.** The gunship, AC-130 and helicopter were not measured; the skilled policy does not call them.
- **The skilled policy's gaps:**
  - it puts buildings outside the wall, the single biggest reason it dies in wave 4;
  - no barriers or second line;
  - no retreat;
  - no air calls.

  Until these are fixed the bench cannot tell whether K is right for a human. Fix the placement first, then re-run K before moving any number.
- **The 2.1 targets for build (6-8) and skilled (median 12) are not met** at K. The next knobs by 2.7 are `purseStep` (+10 at a time), then `pairFrom` 5 -> 6, then `StartSupply` 400 -> 450. The owner's own two runs should set the last value: wave of first loss and wave of death.

## 4. Hard review

The owner said the game seemed too easy, so this round played it as a top RTS player would: hunt the cheapest strategy that wins, then either prove it or concede it. Values are K (3.4) throughout. Bench runs are the skilled policy on seeds 1-8 unless marked. "Died in" lists the wave each seed fell in; 10.5 means alive at wave 10.

### 4.1 How it was tested

- **The bench policy can now play the strong lines.** New `-tune` knobs, all off by default:

  | Knob | What it does |
  |---|---|
  | `skHead=6`, `skHeadBudget=5700` | starts at wave 6 with what a good run banks by then, and takes the cards it skipped |
  | `skMortar=N` | rushes the Armory and builds N mortar pits round the post |
  | `skGren=N` | trains 1 grenadier in N |
  | `skBarrels=N` | places N barrels in the gate approaches |
  | `skHeli=N` | rushes the Helipad and hovers N helicopters over the thickest crowd |
  | `skRoof=1` | fills the nearest building with snipers |
  | `skSearch=N` | sends a squad of N to loot |

- **Wave lines now count shells by source**: `shells gX/Y lX/Y mX/Y rX/Y` is shells and kills for hand grenades, launchers, mortars and rockets.
- **Head start.** A normal start dies in wave 4-5 on every line, so it cannot show what is strong later. The head start puts every line into wave 6 with the same money, so the lines can be told apart.
- **In the Editor.** I ran the same lines in Play mode with `Bench.Launch` at 4x and took over by hand where noted.

### 4.2 Candidates, and what they did

From a normal start:

| Line | Died in | Median |
|---|---|---|
| skilled, as shipped | 4,4,4,4,5,5,5,5 | 4.5 |
| mortars (4) | 4,4,4,4,4,5,5,5 | 4 |
| barrels (6) | 4,4,4,4,4,5,5,5 | 4 |
| helicopters (4) | 4,4,4,4,5,5,5,5 | 4.5 |
| grenadiers (1 in 4) | 4,4,4,5,5,5,6,10.5 | 5 |
| loot squad of 6 | 4,4,4,4,5,5,5,6 | 4.5 |
| loot squad of 8 | 4,4,4,4,4,5,7,10.5 | 4 |
| fall back to the inner line | 4,4,4,4,4,4,4,5 | 4 |

From the head start (wave 6, 5,700, to wave 10):

| Line | Died in | Median |
|---|---|---|
| baseline (two runs) | 6,7,7,8,8,9,10.5,10.5 / 6,7,7,8,8,8,9,10.5 | 8 |
| **6 mortar pits, old values** | 8,10.5,10.5,10.5,10.5,10.5,10.5,10.5 (and 9,9,10.5 x6) | **10.5** |
| grenadiers, final build | 6,8,8,8,9,10,10.5,10.5 | 8.5 |
| barrels | 6,6,6,7,8,10,10.5,10.5 | 7.5 |
| helicopters | 6,6,6,7,8,8,8,9 | 7.5 |
| helicopters with the rush | 6,6,6,7,7,8,8,9 | 7 |
| sniper roof | 6,7,7,7,8,9,9,10.5 | 7.5 |

Only one line broke the game: **mortar pits.**
- Six pits turned a median of 8 into 7 of 8 seeds alive at wave 10. Most seeds lost 0-6 men a wave in waves 6-9.
- The pits landed about 7 kills a shell, which was 60-69% of all kills.
- In the Editor, seed 1 lost 1 man in waves 6-9, and the horde came no nearer than 20-30 m. The pits killed 10,392 of 14,976 with 1,450 shells.
- Why it worked:
  - a pit's shell was exact at any range;
  - its blast was 5.5 m;
  - it took no force.

  So a ring of pits behind the post emptied the street before anything reached the wall, and cost nothing out of the army.

### 4.3 The fix: a mortar is a crowd gun at the wall, not a street sweeper

Each change counters one of the three reasons. There is no blanket nerf to damage, cost or range.

| Change | Where | Why |
|---|---|---|
| A pit's crew takes 2 force (`MortarForce`), like an MG nest | `ForceUsed`, `SiteNeeds` ("FORCE FULL"), card text | six pits now cost twelve riflemen, so the ring competes with the army |
| Shells land up to 8% of the range off the aim (`mortarSpread`) | `TickWorks` | exact close in, about 5 m out at 60 m: good into the packed crowd at a wall, poor into a spread street |
| Blast 5.5 m -> 3.5 m (`mortarBlast`) | `TickWorks` | 5.5 m killed about 11 a shell in the crowd at a wall, so two pits did the army's work |

Calibration (head start, 6 pits wanted):

| Run | Values | Median | Kills a shell |
|---|---|---|---|
| F2 | crew only | 10.5 | |
| F3 | scatter only | 10.5 | |
| F1 | crew + scatter | 10.5 | about 11 (only 2-4 pits got built) |
| G2 | crew + scatter + blast 4.5 | 8 | 7-9 |
| **G1** | **crew + scatter + blast 3.5 (shipped)** | **8** (7,7,7,8,8,9,10.5,10.5) | **5-7**; mortars do 27-34% of kills |
| G3 | the same with 2 pits | 7.5 | |

Neither crew nor scatter alone moved it, because the wall crowd is dense enough that one pit still pays. Blast 4.5 matched the baseline on the bench, but in the Editor (seed 1, waves 6-9) the pits still killed about 10 a shell: 7,351 of 14,900. That run lost 26 men and 24 buildings, with the closest approach at 12-19 m. So 3.5 shipped.

Pits are still worth building:
- at 3.5 they do about a third of the kills;
- the line sits on the baseline, not below it.

UI check:
- At 1920x1080 the MORTAR PIT card shows locked with "FORCE FULL".
- At 812x375 with the phone settings, the "FORCE FULL: BUILD DEPOT" banner shows.

### 4.4 Conceded: tried, and not a dominant strategy

| Candidate | Result |
|---|---|
| **Roof stacking** | Snipers on the nearest roof: median 7.5 vs 8. Roof hits are weaker by design, and a full building is a magnet that gets eaten. |
| **Spamming one fortification** | A ring of 19 Depots as a wall, with a stacked-sandbag gap, 4 nests, about 55 riflemen and the head start: wiped by clock 88 in the Editor. Production buildings take half damage from bites, but brutes break them, and once the horde reached the post it fell in under 20 s. Stacked sandbags are climbed at 4+ to a cell. |
| **One unit kind** | Grenadiers are the best of the rest. From a normal start they move the median from 4.5 to 5. From the head start the final build gave 8.5 against 8. Launchers fire about 6 kills a shell and do about half the kills in that army, but they are men in the force, and they do not carry the line past the baseline. Watch it. |
| **A call that wipes waves** | The airstrike rearms in 60 s and needs a Comms Tower. Helicopters: median 7-7.5, below the baseline. Gunship and AC-130 were not benched (3.6 A2). |
| **Money banking** | The break bank stays under 600 in waves 1-3 on every policy (3.4). Waves pay a fixed purse, so a slow kill earns nothing extra. City loot is finite (about 27,500 over the map, 2,600-3,200 within 120 m) and infested past 60 m. Loot squads of 6 died with 100-150 loot. Squads of 8 gave a median of 4, with one seed alive at wave 10. |
| **Path exploits / building blocking** | The flow field costs every structure cell 30 and walks through it at that price, so a sealed base gets eaten, not bypassed. Production buildings cannot be climbed, but they are broken. No cell was found that the horde cannot path to. |
| **Stalling with stragglers** | A wave ends at awake <= max(10, total/14), or 120 s after the last spawn, whatever the player leaves alive. |
| **Kiting** | The post pulls the horde at cost 0. A truck driven through a wave-2 crowd died in about 8 s. Men who run leave the post to be eaten. |
| **Barrels** | 6 in the gate approaches: median 7.5 vs 8. |

### 4.5 Unfair moments: none found

- **A newcomer who idles, or follows the NEXT line, in wave 1** (seeds 1-3, Editor): 0 lost, closest approach 28-30 m. The build policy also loses 0 in wave 1, never nearer than 27 m.
- **Wave 4 is a cliff, but it is telegraphed.**
  - Brute-led pairs break the lines, and Depots outside the wall going down collapse the force cap.
  - Before it come the brute toast at the end of wave 3, the BREAKERS pin and the bounty line (3.5).
  - I took over a broken skilled run at wave 4 (seed 1, buildings outside the wall eaten, force 44/20) and lost 30 men. That is hard, not unseen.
- **No spawn was undefendable.** The south opens at wave 6 with its forecast. Pushes come in pairs from wave 5.
- **No instant loss without warning was seen.** The post takes about 20 s to fall once reached.
- **An early call pays only +30-45.**

### 4.6 Regression

Final build, normal start, seeds 1-8:

| Policy | Died in | Median | At K |
|---|---|---|---|
| post | 4,4,4,4,4,4,5,5 | 4 | 4 |
| build | 4,4,4,4,5,5,7,7 | 4.5 | 4.5 |
| skilled | 4,4,4,4,5,5,5,5 | 4.5 | 4-4.5 |

These are the same as K within noise. The mortar change touches nothing before the Armory.

### 4.7 Verdict, and what is left

- **Conceded, apart from the mortar pit.** At K a top player's cheap tricks do not trivialise SWARMED: every line but the pit died at or below the baseline. The pit is fixed above.
- **If anything K is too hard for the bench.** The 2.1 targets for build (6-8) and skilled (median 12) are still not met (3.6). A careful human is not measured. The owner's own runs (wave of first loss, wave of death) are the missing number.
- **Not checked:**
  - gunship and AC-130 calls;
  - the Alpha (not built);
  - a run played by hand through wave 8. Desktop control was not available, so the Editor runs were the autopilot plus short takeovers.
- **Bench noise** is about ±1 wave a seed. One H6c grenadier run read median 10, and the final build read 8.5. Read single runs with care.

### 4.8 After the gait merge

The infected run gaits (merge `209f190`) replaced the human run clips the hard round was tuned on. Their paces are all about 5.0 m/s, where the old run set averaged 5.14 and the wave sprinters 5.45. So by the numbers a wave runner is about 8% slower and the 7 m/s sprinters are gone. The fix commit `c6b7c10` took the per-body cadence back out of the speed cap. Re-measured with K values, web limits, seeded twists and perks off, to death or wave 25:

| Set | post | build | skilled | skilled: first loss by wave 3 | real loss in wave 4-5 | wave 1 clean |
|---|---|---|---|---|---|---|
| Before the merge (`1ecad35`), seeds 1-16 | 4 | 5 | 4 | 13 of 16 | 16 of 16 | all |
| Now (`c6b7c10`), seeds 1-16 | 4 | 5 | 4 | 10 of 16 | 16 of 16 | all |
| Now, runner pace put back (`Horde.sprintPace=1.09`, `Horde.runPace=1.03`), seeds 1-16 | 4 | 5.5 | 4 | 10 of 16 | 15 of 16 | all |
| Before the merge, skilled, seeds 1-32 | | | 4 (20 in wave 4, 11 in 5, 1 in 6) | 22 of 32 | 32 of 32 | all |
| Now, skilled, seeds 1-32 | | | 4 (20 in wave 4, 11 in 5, 1 in 6) | 23 of 32 | 32 of 32 | all |

Medians are the wave of death. Mean seconds per wave (1-4) are 2-5 s shorter now, not longer: the slower runners do not reach the wall later in any way the bench can see.

- **No balance change.** Over 32 seeds the skilled policy dies in exactly the same waves as before the merge, and its first loss falls by wave 3 as often. The dip on seeds 1-16 (10 of 16) was noise, and putting the old pace back did not move it.
- **Kept as bench knobs:** `ZombieHorde.runPace` and `sprintPace` (1 = the gait bake's pace) and the `Horde.` tune prefix. They are 1 in the game.

## 5. Every run ends: the proof (2026-12-09)

Ranked pays for a high score, so a run must not be able to go on for ever. `Docs/audits/RUNS_MUST_END.md` found two holes and proposed six guarantees. All six are built now, each behind a `-tune` name, and none of them moves waves 1-8 for the bench. Values are K, web limits, seeded twists, perks off.

### 5.1 What was built

| Guarantee | Tune name (default) | What it does |
|---|---|---|
| Sleepers stop eating the live cap (hole 1) | `Game.sleeperWaves` (8), `sleepFree` (1), `cullDozers` (1) | The sleeper goal stops rising at wave 8 (`cityGoal + min(wave, 8) x 25`). From wave 9, sleepers over that goal do not count against the live cap. From wave 9, with sleepers at the goal, a straggler that would doze off out of sight is taken off the map. |
| Wave clock (hole 2) | `waveClockMax` (360 s), `clockWarn` (60), `clockBreakMin` (10) | The next horn sounds at most 360 s after the last one. If the wave is not over, it pays none of its once-a-wave points and no card, and the bodies still to come join the next wave's pushes. A wave won late gets a shorter break (at least 10 s). The top bar counts down from 60 s left, with one toast. |
| Research top and price | `resTop` (10), `resGrow` (1.35) | Weapons and Armour stop at level X. From level V each level costs 1.35 times the last. Level V costs 475 (was 450), IX 1,575 (was 850) and X 2,125 (was 950). |
| Endless step accelerates | `endlessAccelFrom` (12), `endlessAccel` (0.01) | x1.07 a wave to wave 12, then x1.08 at 13, x1.09 at 14 and so on. Waves 1-12 are identical. |
| Bodies hurt per shell | `shellMost` (40), `shellCapFrom` (9) | From wave 9, a grenade, launcher round, mortar or rocket hurts at most the 40 nearest bodies in its circle. |
| Time income | `idlePay` (240 s) | After 240 s of a wave, holdings and cards pay nothing by the second and no new crate drops. |
| Bench stall rule | `-stall S` (2400, was 900) | A run whose wave has not changed for S s of game time ends as a stall. |

Side findings fixed, each with a tune name that restores the old rule:

- **Spitter share.** It is now capped at 5% after the wave's weight (`spitCap`). This changes nothing in waves 1-8.
- **Last Stand** counts force in the field: men by their force, plus crewed nests and pits (`lastStandForce` 1; 0 is the old head count).
- **The Command Post** can no longer be climbed (`postClimb` 0; 1 is the old rule). I confirmed by reading that it was excluded. `ZombieHorde.cs` treated every works cell as tall except the HQ. Bodies that climbed onto it stood still, because the flow field is 0 on the post's own cells, so they neither moved nor bit.

The rest of the side findings are left as listed: the flat brute blow, the dead `TotalWaves`, and the post repair label.

### 5.2 Waves 1-8 did not move

Wave of death, skilled and build, seeds 1-16, to wave 30 or 3000 s:

| Set | skilled | build |
|---|---|---|
| `base/` (before the order layer) | 4 4 6 4 4 5 4 5 4 4 4 4 4 4 4 4 | 5 3 8 6 5 8 5 6 5 8 4 5 5 4 4 5 |
| `now/` (just before this change; the reference) | 4 5 4 4 4 5 4 5 4 7 6 4 4 4 4 4 | 4 4 8 6 5 9 4 5 5 10 4 5 4 4 4 5 |
| This build, with `postClimb=1 lastStandForce=0` | 4 5 4 4 4 5 4 5 4 7 6 4 4 4 4 4 | 4 4 8 6 5 9 4 5 5 10 4 5 4 4 4 5 |
| This build, as shipped | 4 5 4 4 4 5 4 5 4 7 6 4 4 4 4 4 | 4 4 8 6 5 9 **3 4** 5 10 4 5 4 4 4 5 |

- **With the two side fixes set back,** all 30 runs that ended by wave 8 give exactly the same "wave W at T s" line as `now/`. The two that went further (build 6 and 10) have the same eight wave lines as `now/`, field for field. They part in wave 9, where the shell cap and the dozer cull start.
- **The predecessor's report after the dice change** (seeds 1-8: skilled 4,5,4,4,4,5,4,5; build 4,4,9,5,5,9,3,5) is the build of `now/`. It matches the table above on skilled. On build it differs only where `now/` already did.
- **The two side fixes move 2 of 32 runs, one wave each:**
  - build 7 falls in wave 3, not 4. The post is no longer climbed, so the crowd at the post bites it instead of standing on it.
  - build 8 falls in wave 4, not 5. The bot takes Last Stand, and with its nests counted it is no longer under ten.
  - Both are the bug fixes doing what they should. Set the tune names back to undo them.
- `sleepFree` first applied in every wave and moved skilled 6 by one second in wave 5: dozed stragglers can pass the goal early. It is now gated to wave 9 on.

Repeatability, from the shipped build:

- `determinism.sh` (seeds 1-2, skilled and build, six ways): PASS.
- `replay.sh` (record, replay, lockstep; seeds 1-2): PASS.
- The wave clock, forced on with `waveClockMax=70 idlePay=40` (build seed 3; five waves ran out of time): two runs and a replay of the recorded log gave identical hash files.

### 5.3 The god runs

Seeds 1-8, `-towave 60 -maxtime 40000`, with a million supply and the head starts of RUNS_MUST_END 6.2. Each cell is the wave of death and the game time it came at.

| Set | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | Max wave | Max time |
|---|---|---|---|---|---|---|---|---|---|---|
| skilled, `StartSupply=1000000`, normal start | 17 (2386) | 17 (2186) | 17 (2293) | 16 (2115) | 16 (1980) | 16 (2106) | 14 (1848) | 16 (2135) | 17 | 2386 s |
| build, `StartSupply=1000000` | 7 (834) | 11 (1345) | 13 (1643) | 6 (665) | 9 (1025) | 13 (1536) | 13 (1619) | 12 (1413) | 13 | 1643 s |
| skilled, god head start (`skHead=12 skHeadBudget=60000 skHeadBreak=1800`) | 15 (2334) | 14 (2175) | 15 (2247) | 17 (2661) | 15 (2298) | 14 (2171) | 14 (2219) | 17 (2692) | 17 | 2692 s |
| the same with `skGren=1` (all grenadiers) | 16 (2568) | 16 (2459) | 17 (2649) | 19 (2842) | 18 (2675) | 16 (2457) | 17 (2640) | 17 (2675) | **19** | **2842 s** |
| head start at 16 | 16 (1894) | 16 (1894) | 16 (1889) | 16 (1882) | 17 (1951) | 16 (1863) | 16 (1896) | 16 (1891) | 17 | 1951 s |
| head start at 20 | 20 (1847) | 20 (1851) | 20 (1858) | 20 (1849) | 20 (1839) | 20 (1845) | 20 (1865) | 20 (1870) | 20 | 1870 s |
| head start at 12, every guarantee off (before) | 16 (2543) | 15 (2345) | 15 (2372) | 16 (2496) | 14 (2205) | 14 (2195) | 14 (2219) | 18 (2854) | 18 | 2854 s |

- **Every god run ended by falling.** None reached the wave target, the time limit or the stall rule. The highest wave was 19 (grenadiers, seed 4) and the longest run 2,842 s of game time. No wave ran out of time: the clock never fired in a god run.
- **The dozer cull ran** in every head-start run, taking 400-1,600 stragglers off the map.
- **The guarantees were not what ended these runs.** With every one off, the same head start falls at 14-18. The bench policies die before the holes open: they do not hoard sleepers, stall waves or push research past III. What the god runs prove is that money is not the limit. A million supply, a 1,800 s build-up and a full grenadier army still fall by wave 20, and a head start at 16 or 20 falls in its first wave.
- **What bounds a run that does exploit the holes** is the guarantees, by construction rather than by bench:
  - The clock makes wave w sound by `45 + (w - 1) x 370` s at the latest, so time cannot be bought by stalling.
  - Spare sleepers stop taking wave slots, so no wave can be choked to a trickle.
  - Research stops at X, so the player's damage per second has a ceiling.
  - The endless step itself grows, so the horde's health outruns any fixed rate.
  - At wave 30 a brute has about 4.5 times its old health.

Not done: the fortress fixture and the sleeper-hoard test of RUNS_MUST_END 6.3. A hand-played run that stalls on purpose was not tried either.

### 5.4 The score

The score is now counted in the simulation (`Game.Score.cs`), as integers, in the state hash, and recounted exactly by a replay (5.2). Every number is at the top of that file and can be set with `-tune Game.sc...`.

**Points:**
- **Kill points** for the wave's own bodies: plain 1, runner 2, armoured 3, spitter 5, bloater 5, screamer 8, brute 25, all times the multiplier.
- **Wave cleared:** 300 x wave.
- **Clean wave** (no men lost): 150 x wave.
- **Sealed:** 150 x wave, when walls or guns were bitten but none was lost.
- **Post untouched:** 100 x wave.
- **Fast clear:** up to 200 x wave.
- **Arsenal:** 100 x wave for each weapon kind past the third with 25 or more kills in the wave, or 2% of the wave's bodies once that is more.
- **Multikill:** 5 a body for 10 or more of the wave's bodies killed by one shell, bomb run, AC-130 round, barrel or demolition.
- **Early call:** 10 a second of break skipped, times the wave called.
- **Field work:**
  - a crate that came down and was fetched in the same wave, 150, at most two a wave;
  - survivors brought in, 100 a man;
  - a building searched, 100;
  - a brute killed before it touched a wall, a door or a soldier, 75.

**Fast-clear par.**
- The floor is the moment the wave's last push has fully poured in (`start + count / rate`, from the wave plan), plus 40 s for walking to the wall, scaled by that push's pace.
- Par is the floor plus 30 s for every 1,000 bodies in the wave.
- Clearing at or before the floor pays the full 200 x wave, and clearing at par or later pays nothing, with a straight line between.
- A wave that ends on the 120 s straggler timeout pays nothing.
- Example: skilled seed 1, wave 3 has a floor of 73 s and a par of 111 s. It was cleared in 88 s and paid 374.

**Multiplier, x1 to x5.**
- A step is 6,000 of meter.
- **Fills:**
  - a wave kill, 2;
  - a multikill, 3,000;
  - a brute stopped, 100;
  - a second of break called early, 60;
  - each piece of field work done while a wave is on, 6,000 (in a break it scores its points and fills nothing);
  - a clean wave, 3,000;
  - a sealed wave, 6,000.
- **Drains:**
  - 1 a tick while a wave is on, which is a step every 200 s;
  - a man lost, 1,350;
  - a wall or gun lost, 900;
  - a building lost, 3,600;
  - the same for a wall, gun or building removed, sold or cancelled by the player while a wave has it hurt.
- A hit on the post drops a whole step, at most once every 10 s.
- Breaks freeze the meter. Points are never taken away.

**What cannot be farmed:**
- **Sleepers, strays, the infested, the risen and dozed stragglers** score nothing and fill nothing. The city refills sleepers every break.
- **Every bonus is once a wave or finite.** Crates are capped a wave, and buildings and survivors run out.
- **A wave the clock ends** pays none of its once-a-wave points.
- **Holding a wave open** drains the meter and stops time income (`idlePay`).
- **Barrels going up** are not losses and do not count as works bitten.
- **A helicopter crash** is not a multikill.
- **Pause, the draft and the tech tree** run no ticks.

Skilled against the passive policy (`post`: riflemen from the post only), the shipped numbers, seeds 1-16. The per-wave rows use the seeds where both policies won the wave. The multiplier is the one at the wave's end.

| Wave | post: points (mult) | skilled: points (mult) | skilled / post |
|---|---|---|---|
| 1 | 1,271 (x1.0) | 1,462 (x2.1) | 1.15 |
| 2 | 2,545 (x1.2) | 4,909 (x3.4) | 1.93 |
| 3 | 4,322 (x1.3) | 8,588 (x3.5) | 1.99 |
| 4 (3 seeds) | 10,066 (x1.0) | 21,792 (x3.3) | 2.16 |
| Run total, mean of 16 | 13,600 | 31,600 | 2.3 |

- **Wave 1 cannot reach 2x.** Every policy plays it at x1 and clears it clean and untouched. The gap opens from wave 2, at about 2x.
- **Where skilled falls a wave earlier it still outscores:** seed 3, skilled fell in wave 4 with 28,470, post in wave 5 with 26,860. Skilled wins or draws on every other seed. Seed 12 is the closest: 21,713 against 21,395.
- **Tuning:** six meter settings (A-F) were tried on these 32 runs. The table is F, now the default. The `.score` files of each try are in the scratchpad.

The bench writes the score:
- each "wave N cleared" line ends `| score=S xM`;
- the end line carries the total and each part, plus `clock` (waves the clock ended) and `culled`;
- one row per wave goes to `out.txt.score`, with header `seed,policy,wave,end,score,wave_score,mult,meter,seconds,par_floor,par,kills,waves,multi,brutes,clean,sealed,untouched,fast,arsenal,early,field,kinds_25,kills_by_kind`.

### 5.5 Commands

The scripts are in the session scratchpad `bench/` folder. Every run is

    HORDE.exe -batchmode -nographics -auto OUT.txt 1 -seed S -policy P -towave 30 -maxtime 3000 -twists seeded [-tune FILE]

- **Identity:** `OUT=id-old2 TUNE=tunes/old.txt sh batch.sh; sh ident.sh id-old2`, where `old.txt` is `Game.postClimb=1` and `Game.lastStandForce=0`.
- **Shipped:** `OUT=after2 POLICIES="skilled build post" sh batch.sh`.
- **Score table:** `python scsum.py after2 post,skilled`.
- **God:** `sh god.sh; sh god2.sh`. These are the same runs with `-towave 60 -maxtime 40000` and these tune files:
  - `god.txt`: `Game.StartSupply=1000000`;
  - `god-head12.txt`: adds `Game.skHead=12`, `Game.skHeadBudget=60000` and `Game.skHeadBreak=1800`;
  - `god-gren.txt`: adds `Game.skGren=1`;
  - `god-head16.txt` and `god-head20.txt`: `skHead` 16 and 20;
  - `god-head12-off.txt`: adds `Game.waveClockMax=0`, `resTop=0`, `resGrow=0`, `endlessAccel=0`, `shellMost=0`, `idlePay=0`, `sleepFree=0`, `cullDozers=0`, `sleeperWaves=1000`, `postClimb=1` and `lastStandForce=0`.
- **Repeatability:** `SEEDS="1 2" sh determinism.sh` and `SEEDS="1 2" sh replay.sh`.
- **Wave clock, forced on:** `-seed 3 -policy build -towave 12 -tune tunes/clk.txt` with `Game.waveClockMax=70` and `Game.idlePay=40`. Run it twice with `-hash`, once with `-record`, then `-replay` that log, and `cmp` the hash files.

## 6. Landscape play and opening pace, 15 December 2026

I compared the default 45 seconds to a 30-second first countdown. Each cell lists
the wave of defeat on seeds 1 through 4, in order. The Windows player was the
12 December `polish-ux/loc` build with the web limits, 2,600 live infected, no perks,
no film, seeded twists, one process per seed, `-towave 30 -maxtime 3000`. The
second set added `-tune pace.txt` containing only `Game.FirstWave=30`.

| Policy | 45 seconds | 30 seconds |
|---|---|---|
| Post | 4, 4, 5, 4 | 4, 4, 5, 4 |
| Skilled | 4, 5, 5, 4 | 4, 5, 5, 4 |
| Build | 5, 4, 8, 5 | 5, 5, 8, 4 |

All 24 runs fell with zero ledger mismatches. With the default countdown, all
12 cleared wave one without losing a unit. Two had lost troops by the end of
wave two and nine by the end of wave three. Six fell in wave four. Keep the
45 seconds for players learning placement on touch. CALL NOW already lets an
experienced player trade setup time for supply. The draft now shows incoming
pushes so the player can plan before spending the next break.

This is a small pacing comparison on an existing bench binary. A human touch
playtest is still needed to judge the difficulty jump from wave three to four.

## 7. Regroup draft comparison, 2026-12-15

A clear costing at least four troops offers Regroup in slot three on the
first draw. It trades another upgrade for 15% cheaper recruits and 10%
faster troop movement for the rest of the run. It cannot stack with itself.
A reroll gives up the offer. Casual losses during a cache draft do not
trigger it. The skilled policy prioritizes the card to exercise it.

Windows Mono bench with refreshed gameplay assemblies, web cap, seeded
twists, no perks or film. One fresh process per seed 1–4 per policy per
build. The baseline includes the presentation changes. Only the draft
and skilled bot preference changed between runs.

| Policy | Before, death wave | After, death wave | Seeds taking Regroup |
|---|---|---|---|
| Skilled | 4, 5, 5, 4 | 4, 5, 5, 4 | 2, 3 |
| Build | 4, 4, 8, 5 | 4, 4, 7, 5 | 1, 3 |

All 16 fell, zero ledger mismatches. Build seed 3 previously picked
Overwatch. With Regroup it cleared wave 4 with 29 troops versus 28,
then fell on wave 7. This small sample shows an early recovery tradeoff.
It does not establish a universal loss bound or a win rate for humans.
