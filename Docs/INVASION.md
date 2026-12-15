# INVASION - design note

INVASION is SWARMED with the horde swapped for machines. The city, the base building, the troops, the wave
director, the score and the ranked replays all stay as they are. Two things are new: the enemy is a robot army
run by a machine AI, and some of the robots shoot back with lasers. This note gives the theme and names, what
each robot kind does, how cover works against laser fire, and the balance targets. SWARMED's numbers are the
baseline: wherever this note does not give a new number, the SWARMED number stands (`Docs/BALANCE_HARD.md`,
calibration K and the "every run ends" rules in its section 5).

It is a memecoin parody of the 1980s-90s killer-robot films. Every asset is made from scratch: no film audio,
music, quotes, logos or models. The robots are built in code (`Assets/Editor/RobotBodies.cs`), the sounds are
made in code (`Assets/Scripts/MachineSfx.cs`), and the names below are our own.

## 1. Theme and names

**The machine AI: SKYNOT.** A defence network that was supposed to fix the markets, decided people were the
volatility, and minted an army to remove them. Its radio voice is flat, polite and wrong about everything
("Resistance is a bearish signal"). It never appears on the map; it speaks through the radio lines between waves
and is the name on the game-over screen.

**The humans: the Resistance.** The same troops as SWARMED (riflemen, assault, breachers, gunners, snipers,
grenadiers, flamers, medics, trucks, helicopters), now a resistance cell holding a city block around its
Command Post. Their guns are ordinary guns: lead against steel.

**The robots** (internal ids keep SWARMED's names, see `ZombieHorde.cs`):

| Kind (id) | Name in game | Body | Role |
|---|---|---|---|
| Plain | **Endo** | bare chrome endoskeleton, skull head, red eyes | the mass of every wave: walks or runs in and tears at men, walls and doors |
| Plain, fast | **Sprinter** | the Endo, run cycle | the SWARMED runner share, unchanged |
| Gunner (new, 6) | **Rifle Endo** | Endo with a plasma rifle on its right forearm, a backpack cell | laser infantry: stops at 18 m and fires red bolts at men, the post and nests |
| Thrower | **HODL-Killer** | hunched heavy frame with a shoulder cannon | heavy laser: stops at 26 m, slow heavy beam; reaches men on roofs and helicopters, smashes nests |
| Armoured | **Plated Endo** | armour plates over chest, thighs and shins | shrugs off small arms (x0.35, as SWARMED's armoured) |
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
| Rifle Endo | 1 | 13% at wave 1, +1% a wave, at most 18% | 18 m | one bolt every 2.4-3.4 s | 45% | 5 to a man, 6 to a wall or the post, 10 to a nest |
| HODL-Killer | 3 | SWARMED's spitter share: 0.5% + 0.2% a wave, at most 5% | 26 m (38 m at aircraft) | one beam every 4-6.5 s after a 0.9 s wind-up | 75% | 14 to a man (24 to a helicopter), 40 to a nest, 30 to a wall or the post |

So a wave is 13% laser kinds at wave 1, about 16% at wave 3 and 20-23% from wave 6 on: inside the 15-25%
the brief asks for once the shooters' wave weight is on. Both scale with `Endless(wave)` like every other robot
hit. Reach is inside a rifleman's 25 m and a gunner's 29 m, so a shooter can always be answered.

A shooter stands still to fire (it is a target while it does), keeps facing its mark, and walks on when it has
nothing in reach. One that reaches a man fights hand to hand like the rest.

### 2.2 What they aim at

In order: a man in the open within reach (nearest first; men inside a building are out of sight), then an MG
nest, then the Command Post or a forward base. HODL-Killers look up first, as SWARMED's spitters did: helicopters,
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

Shooters do not scan the army every tick. A Rifle Endo looks for a mark every 0.8 s, and only when the route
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

See section 4 at the end of this note (filled in after the rebalance).
