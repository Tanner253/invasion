# INVASION - design note

INVASION is SWARMED with the horde swapped for machines. The city, the base building, the troops, the wave
director, the score and the ranked replays all stay as they are. Two things are new: the enemy is a robot army
run by a machine AI, and some of the robots shoot back with lasers. This note gives the theme and names, what
each robot kind does, how cover works against laser fire, and the balance targets. SWARMED's numbers are the
baseline: wherever this note does not give a new number, the SWARMED number stands (`Docs/BALANCE_HARD.md`,
calibration K and the "every run ends" rules in its section 5).

It is a memecoin parody with its own world: a machine AI, its robot army and the people holding out against it,
all named here and in nobody else's words. Every asset is made from scratch. The robots are built in code
(`Assets/Editor/RobotBodies.cs`), the sounds are made in code (`Assets/Scripts/MachineSfx.cs`), and nothing in the
game, its text or its code names or quotes a film.

## 1. Theme and names

**The machine AI: GRIDMIND.** A trading network that was built to keep the markets level, decided people were the
volatility, and minted an army to remove them. It never appears on the map; it is the name on the title screen's
tagline ("GRIDMIND's machines do not stop coming") and on its drones over the river in the title radio.

**The humans: the Cordon.** The same troops as SWARMED (riflemen, assault, breachers, gunners, snipers,
grenadiers, flamers, medics, trucks, helicopters), now the last cordon holding a city block around its Command
Post: the word the game already uses ("Hold the cordon"). Their guns are ordinary guns: lead against steel.

**The robots** (internal ids keep SWARMED's names, see `ZombieHorde.cs`):

The [Drone close-up](img/drone.png) and [lineup](img/robots.png) are Unity renders. The Drone uses 19,844 triangles up close, 1,260 at midrange and 376 at distance.

| Kind (id) | Name in game | Body | Role |
|---|---|---|---|
| Plain | **Drone** | polished silver chassis, paired red optics, segmented spine and exposed shoulder links | the mass of every wave: walks or runs in and tears at men, walls and doors |
| Plain, fast | **Sprinter** | the Drone, run cycle | the SWARMED runner share, unchanged |
| Gunner (new, 6) | **Zapper** | cool steel Drone with paired red optics, a plasma rifle on its right forearm, a backpack cell | laser infantry: stops at 18 m and fires red bolts at men, the post and nests |
| Thrower | **Mooner** | hunched heavy frame with a shoulder cannon (it shoots "to the moon": the beam arcs up at roofs and aircraft) | heavy laser: stops at 26 m, slow heavy beam; reaches men on roofs and helicopters, smashes nests |
| Armoured | **Ironclad** | armour plates over chest, thighs and shins | shrugs off small arms (x0.35, as SWARMED's armoured) |
| Screamer | **Uplink** | thin frame with a dish on its back | broadcasts an overclock: every machine nearby comes on faster (SWARMED's scream) |
| Bloater | **Rugger** | squat frame with a glowing reactor core | walks into the line and blows up when it dies (SWARMED's bloater) |
| Brute | **Whale** | big walking mech, boxy hull, piston legs | leads the pushes from wave 4, soaks fire, breaks walls in a few blows |

The words "zombie", "infected", "bite", "blood" and "horde of the dead" are gone from everything the player
reads. Damage leaves sparks, oil and wreckage, not blood; the dead are **wrecks**, killed robots are **scrapped**,
sleepers in the streets are **dormant** machines that **power up** when they hear gunfire.

## 2. Laser fire

### 2.1 Who shoots, and how much of a wave

| Kind | From wave | Share of a wave | Reach | Rate | Hit in the open | Damage |
|---|---|---|---|---|---|---|
| Zapper | 1 | 5% at wave 1, +2.5% a wave, at most 18% (from wave 6) | 18 m | one bolt every 2.4-3.4 s | 45% | 3 to a man, 6 to a wall or the post, 10 to a nest |
| Mooner | 3 | SWARMED's spitter share: 0.5% + 0.2% a wave, at most 5% | 26 m (38 m at aircraft) | one beam every 4-6.5 s after a 0.9 s wind-up | 75% | 16 to a man (24 to a helicopter), 40 to a nest, 30 to a wall or the post |

So a wave is 5% laser kinds at wave 1, about 11% at wave 3 and 19-23% from wave 6 on: a light first wave
that teaches cover, then inside the 15-25% the brief asks for once the shooters' wave weight is on. (The first
draft had 13% and 5 damage from wave 1; section 4 says why it came down.) Both scale with `Endless(wave)` like every other robot
hit. Reach is inside a rifleman's 25 m and a gunner's 29 m, so a shooter can always be answered.

A shooter stands still to fire (it is a target while it does), keeps facing its mark, and walks on when it has
nothing in reach. One that reaches a man fights hand to hand like the rest.

### 2.2 What they aim at

In order: a man in the open within reach (nearest first; men inside a building are out of sight), then an MG
nest, then the Command Post or a forward base. Mooners look up first, as SWARMED's spitters did: helicopters,
then men on roofs. Walls are not aimed at; they are hit when they are in the way (2.3).

### 2.3 Cover

Every bolt is traced across the map grid from the shooter to its mark:

- **A city building** in the line: no shot (no line of sight). The shooter walks on.
- **A wall** (sandbags, barrier) in the last 6 m before the mark: the wall takes the bolt 60% of the time (the
  wall loses the bolt's wall damage; the man is untouched). Men behind a wall are hit at 0.4x the open rate.
- **A roof**: men on a roof are behind its parapet: 0.4x the hit chance (the same 0.4 SWARMED gives stones).
- **Inside a building** (garrisoned): cannot be shot.
- **A miss** still draws its beam: it ends a little past or beside the mark and scorches the ground.

The chance of a hit and the cover roll come from the simulation's dice (`Rng.Sim`), so a replay sees the same bolts.

### 2.4 Cost at 20,000 robots

Shooters do not scan the army every tick. A Zapper looks for a mark every 0.8 s, and only when the route
map says a defender is within about 30 m (`grid.dist`, which is already there). At most **48 bolts a tick** and
**160 shooters aiming at once**; past that a shooter just walks on and tries again later. The search walks the
army (about a hundred units), never the horde. Beams are drawn by one pooled line set (`Fx.Beam`), at most 96
alive, so a big wave costs a few draw calls more, not hundreds.

## 3. Balance targets

SWARMED's targets (`BALANCE_HARD.md` 2.1) stand, measured the same way (web limits, seeds 1-8, perks off):

| Who | What must happen |
|---|---|
| Newcomer, wave 1 | Wins wave 1 with the 8 starting riflemen and no orders: at most 2 men lost, nothing within 10 m of the post. |
| `-policy post` | Dies in wave 3 or 4. |
| `-policy build` | Dies around wave 5-8 (SWARMED K: 3-7). |
| `-policy skilled` | First man lost by wave 2-3 on at least 6 seeds of 8; never dies before wave 4. |
| Every run | Ends. Nothing here may stop a wave from finishing: the wave clock, the dozing and the culling of stragglers stay on, and a shooter with nothing in reach walks on, so the last robots of a wave still come in. |

Return fire must be pressure, not a wall of death: troops in the open lose a little health all wave and medics
matter more; troops behind sandbags or on roofs barely notice it in waves 1-3.

## 4. Bench results

Measured with the bench player (`Assets/Editor/BenchBuild.cs` builds `Builds/Bench/HORDE.exe`):
`HORDE.exe -batchmode -nographics -auto out.txt 1 -seed S -policy P -towave 10 -twists seeded`, seeds 1-8, web
limits, perks off; `-tune file` for the trials. "Fell" is the wave the post fell in; "first loss" the first wave
in which a man died.

| Run | post fell | build fell | skilled fell | skilled first loss | lost in wave 1 (post / build / skilled) |
|---|---|---|---|---|---|
| SWARMED K (baseline) | 4 4 4 4 4 4 4 5 | 3 4 4 5 5 5 7 7 | 4 4 4 4 4 5 5 5 | - | 0 / 0 / 0 |
| Zappers off (control) | - | - | 5 5 5 4 4 5 4 5 | 4 3 3 3 4 4 4 3 | - / - / 0 |
| First draft: 13% +1%, 5 dmg | 4 4 5 4 4 4 4 5 | 4 4 6 4 5 7 4 4 | 4 4 5 4 4 4 4 5 | 1 1 1 1 1 1 1 2 | 0 / 0 / 12 men on 7 seeds |
| t1: 8% +1.5%, 5 dmg | | | 4 5 6 4 4 5 4 5 | 1 2 1 1 1 1 1 2 | - / - / 8 |
| t2: 10% +1%, 4 dmg | | | 4 4 5 4 4 4 4 5 | 2 2 1 1 1 1 1 2 | - / - / 6 |
| t3: 6% +2%, 4 dmg | | | 4 5 6 4 4 5 4 5 | 2 2 3 1 3 1 1 2 | - / - / 3 |
| t4: 6% +2%, 4 dmg, 35% hit | | | 4 5 5 4 4 4 4 5 | 3 2 3 1 3 1 3 3 | - / - / 2 |
| **Shipped (t5): 5% +2.5%, 3 dmg** | **4 4 5 4 4 5 4 5** | **7 5 6 4 5 7 4 5** | **4 5 6 4 4 5 4 5** | **2 2 3 1 3 1 3 3** | **0 / 0 / 2** |

What it says:

- The first draft held every wave SWARMED's troops held (the post and build curves barely moved), but the
  skilled wall player, whose riflemen stand at the wall in reach of the Zappers, lost a man in wave 1 on 7 seeds
  of 8. That misses "first man lost by wave 2-3".
- Cutting the wave-1 share alone (t1, t2) does little: a handful of Zappers is enough to pick off a man. Damage
  is what counts in wave 1: at 3 a bolt a rifleman (100 health) takes 34 hits, about 75 bolts at the 45% hit rate, so medics and the wave's
  pause between pushes keep him alive, while the share still climbs to 18% by wave 6.
- Shipped: the skilled player first loses a man in wave 2-3 on 6 seeds of 8 (seeds 4 and 6 lose one man in
  wave 1 under every setting tried) and never falls before wave 4. Post falls in wave 4-5, build in 4-7: within
  SWARMED K's spread. Post and build lose no man in wave 1, so a newcomer with the starting riflemen holds it.
- All 88 runs ended with the post falling (no stalls). The Mooner's heavy beam (from wave 3) was left at SWARMED's stone
  numbers: with it, the skilled falls (wave 4-6) stay within the Zappers-off control's spread (4-5).

## 5. Camera and minimap

- **Tab** switches to street view at the current map position. Zoom in for an eye-level view. Press Tab again to return to the saved position, rotation and zoom. Touch players can use Street view in Settings.
- **J** or the wave panel jumps to the active machine closest to the post during a wave. With no active targets, it shows the next approach. This search runs only on request, using the awake units already visible on the minimap.
- **H** returns to the post and leaves street view. Press **F** twice to select your troops and centre the camera on a soldier near the middle of the group. Recalling a group twice works the same way.
- The minimap marks laser units in pink and selected troops in cyan. The white outline follows camera rotation. In street view a chevron shows the heading.
- Wheel and pinch zoom use the pointer or pinch centre as the anchor in the overhead view. Manual pan cancels camera glides.

### Browser checks

The [street view](img/chrome-street.png) and [laser engagement](img/chrome-lasers.png) use the local WebGL probe to place machines and hide the HUD. The [desktop](img/chrome-wave3.png) and [phone landscape](img/chrome-phone.png) screenshots use the game autopilot with the HUD on.

To reproduce the glare test, use a fresh local browser profile at 1280×720 with `?probe` and post-processing enabled. Send the following steps using the web harness.

```text
Seen;Begin;wait:2;Wipe;Hud:0;SpawnAt:0 18 36 5;Look:0 12 24 0 56;wait:2;shot:Builds/contact.png;Report
```

For the laser test, use `SpawnAt:0 26 20 6 5000 6 1` and `SpawnAt:5 31 4 3 5000 5 1` after clearing the field. The optional arguments after the radius are health, machine kind and pace input. `Report` prints cumulative shots, hits and cover interceptions. These test commands mark the run as modified.

In the 36-machine contact test, the original frame had 9.005% of pixels at 245 or above in every RGB channel. Three final frames measured 0.035%, 0.415% and 0.049%. These are separate live runs with different poses and shot timing. A separate 2,520-machine stress test on an RTX 3070 Ti Laptop GPU measured 84 FPS at 1280×720 and 74 FPS at 740×360 in short headless Chrome samples. Both samples used the PC GPU.
The final 3× autopilot check reached wave 3 with 588 bolts fired and 255 hits recorded by the last sample. The test changed from 1280×720 to 740×360 during play and used J to jump to the fight and H to return. Chrome reported no errors. The phone check used a resized desktop browser, with no physical touchscreen.
