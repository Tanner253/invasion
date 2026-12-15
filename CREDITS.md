# Credits

Made for INVASION with Higgsfield's sound-effect generator (Mirelo text-to-audio) on 2026-12-15, then trimmed and levelled here: the machines' laser bolts (r_laser to r_laser_3), heavy beams (r_beam, r_beam_2), hydraulics and a servo under the crowd (r_hydraulic, r_hydraulic_2, r_servo), metal footsteps (r_step, r_step_2), a round ringing off armour (r_ping) and a machine breaking apart (r_wreck).

Recorded sounds were copied from the Zona project and keep its credits:

- Gunshots: Snake's Authentic Gun Sounds by Snake (free to use), https://f8studios.itch.io/snakes-authentic-gun-sounds, and The Free Firearm Sound Library by Ben Jaszczak, Brian Nelson, Kevin Heras and Matthew Nanney (CC0).
- Zombies: Zombies Sound Pack by artisticdude (CC0).
- Impacts, thuds, fire crackle and breaking stone: Impact Sounds by Kenney (CC0), 100 CC0 metal and wood SFX by rubberduck (CC0), and CC0 recordings from freesound.org as listed in Zona's CREDITS.md.
- C4 beep: Digital Audio by Kenney (CC0).
- Grenade launcher (shot_m32), shotgun (shot_shotgun, shot_shotgun_2), assault rifle (shot_aks, shot_aks_2) and rounds landing (bullet_crack to bullet_crack_5): the two gunshot libraries above.
- Tin and glass thrown by a blast (crash_tin to crash_tin_3): Impact Sounds by Kenney (CC0) and 100 CC0 metal and wood SFX by rubberduck (CC0).
- The infected's call at a wave's start (z_alert to z_alert_4): Zombies Sound Pack by artisticdude (CC0).
- Siren under the horn on twist waves: "Police Siren" by TitanKaempfer, https://freesound.org/s/746302/ (CC0).
- A door opening as a trained man steps out (door_open): Impact Sounds by Kenney (CC0) and 100 CC0 metal and wood SFX by rubberduck (CC0), cut in Zona.
- Building work, hits on buildings and things coming down (`Audio/Works`), all cut in Zona: nails driven (nail to nail_4) and wood struck (hit_wood to hit_wood_4) from 100 CC0 metal and wood SFX by rubberduck (CC0); spadework (dig to dig_5), heavy things set down (take_heavy to take_heavy_5) and steel struck (hit_metal to hit_metal_4) from Impact Sounds by Kenney (CC0); a hand saw, "Hand Saw Sawing Wood" by deleted_user_7146007, https://freesound.org/s/383725/ (CC0); a sledgehammer (sledge to sledge_4), "sledgehammer hitting drywall stonewall" by jerryberumen, https://freesound.org/s/827432/ (CC0); wood splintering (break_wood to break_wood_3), "R29-30-Breaking Wooden Poles" by craigsmith, https://freesound.org/s/481936/ (CC0); steel coming down (break_metal), "Big falling debris crash" by xkeril, https://freesound.org/s/703247/ (CC0); a mortar round dropped in its tube (shell_in), Snake's Authentic Gun Sounds by Snake (free to use).

Character, vehicle and prop models, their animations, and the building and ground textures were generated with Meshy.
All other sounds are synthesised by the game.

The music (menu theme, build-phase bed, wave-fight layers and stingers) is composed in code (Assets/Scripts/Music.cs) and synthesised by the game when it starts; no recorded music or samples are used.

## Fonts

All under the SIL Open Font License 1.1; the licence texts are beside the files in Assets/Fonts. The same files are served
with the web page (Tools/web/page).

- Anton (Vernon Adams) and Roboto Bold (Google): the headline and body faces, as shipped.
- Orbitron Black (The Orbitron Project Authors, 2018, Reserved Font Name 'Orbitron') and Share Tech Mono (Carrois
  Type Design, Ralph du Carrois, 2012, Reserved Font Name 'Share'), SIL Open Font License 1.1, from Google Fonts: INVASION's
  headline face and the page's text face, as shipped (Assets/Fonts, Tools/web/page).
- Oswald Bold (Vernon Adams, 2011-12, Reserved Font Name 'Oswald'): the condensed face. For the translations the
  Cyrillic, capital sharp s and numero sign of Oswald 4 (The Oswald Project Authors, 2016,
  github.com/google/fonts ofl/oswald, weight 700) were merged in; as a modified version the file is named
  Horde Cond (Assets/Fonts/Oswald-Bold.ttf).
- Fira Sans Extra Condensed Black (Mozilla Foundation and Telefonica S.A., github.com/google/fonts
  ofl/firasansextracondensed), cut to Cyrillic: HordeHeadCyr.ttf, the headline face's Cyrillic where Anton has none.
- Noto Sans SC, JP and KR (Adobe, Reserved Font Name 'Source'; github.com/google/fonts ofl/notosanssc, notosansjp,
  notosanskr), weight 700, cut to the characters the Chinese, Japanese and Korean tables use: HordeCJK-SC/JP/KR.ttf.
  Remade by Tools/lang/subset.py when the strings change.

## Environment models, textures and sky

Copied from the Zona project. All were unpacked, re-encoded and given lower-detail versions for this game.

Attribution required or owner-made:

- This work is based on "AR-15" (https://sketchfab.com/3d-models/ar-15-33e225811b404192b89dcd4096603fbe) by wafla (https://sketchfab.com/wafla) licensed under CC-BY-4.0 (http://creativecommons.org/licenses/by/4.0/) (here: ar15)
- This work is based on "Crashed helicopter" (https://sketchfab.com/3d-models/crashed-helicopter-1ad46b04f23d43dbb2730c9435c1a7cc) by J1G4R (https://sketchfab.com/jigar6102021) licensed under CC-BY-4.0 (http://creativecommons.org/licenses/by/4.0/) (here: heli_wreck)
- This work is based on "Tent_Military" (https://sketchfab.com/3d-models/tent-military-e06d68ead08a4c44bfd5f826ecca4987) by Mehdi Shahsavan (https://sketchfab.com/ahmagh2e) licensed under CC-BY-4.0 (http://creativecommons.org/licenses/by/4.0/) (here: tent_military)
- This work is based on "Low Poly Apache Gunship" (https://sketchfab.com/3d-models/low-poly-apache-gunship-035ed0b967f848cfa9e0ff0ade53c3dd) by Duane's Mind (https://sketchfab.com/duanesmind) licensed under CC-BY-4.0 (http://creativecommons.org/licenses/by/4.0/) (here: apache; its rotor and tail cut out as heli_rotor and heli_tail)
- This work is based on "MD-500 Defender Helicopter" (https://sketchfab.com/3d-models/md-500-defender-helicopter-da5daae0fe354269895b58c2ed72e2b8) by Duane's Mind (https://sketchfab.com/duanesmind) licensed under CC-BY-4.0 (http://creativecommons.org/licenses/by/4.0/) (here: md500)
- This work is based on "Fence pack - (low poly, game ready)" (https://sketchfab.com/3d-models/fence-pack-low-poly-game-ready-f2ed9f555ff64eae95b408409cbff602) by TampaJoey (https://sketchfab.com/TampaJoey) licensed under CC-BY-4.0 (http://creativecommons.org/licenses/by/4.0/) (here: fence_grey)
- This work is based on "Military Weapons Container" (https://sketchfab.com/3d-models/military-weapons-container-8a1c32f395f549b8b22265b8a459fa8e) by MeshSlinger (https://sketchfab.com/thelastphysician) licensed under CC-BY-4.0 (http://creativecommons.org/licenses/by/4.0/) (here: weapons_case)
- "Uaz-469" (https://skfb.ly/6x8RE) by Yo.Ri is licensed under Creative Commons Attribution (http://creativecommons.org/licenses/by/4.0/). (here: uaz_469)
- This work is based on "Police car" (https://sketchfab.com/3d-models/police-car-9166b13b6ae341f4bfc093edb71d74f4) by Mateusz Woliński (https://sketchfab.com/jeandiz) licensed under CC-BY-4.0 (http://creativecommons.org/licenses/by/4.0/) (here: police_car)
- This work is based on "Army Parachute" (https://sketchfab.com/3d-models/army-parachute-af52e08feebc4d94a244692212ac25bb) by amaraklov (https://sketchfab.com/amaraklov) licensed under CC-BY-4.0 (http://creativecommons.org/licenses/by/4.0/) (here: parachute)
- "ZIL truck wreck" made for ZONA with Higgsfield (Tripo text-to-3D), 2026-10-25, on the owner’s account: commercial use under Higgsfield’s terms (here: zil_wreck)
- "Junk heap" made for ZONA with Higgsfield (Tripo text-to-3D), 2026-10-25, on the owner’s account: commercial use under Higgsfield’s terms (here: junk_heap)
- "Breaker cabinet" made for ZONA with Higgsfield (Tripo text-to-3D), 2026-10-31, for the game. (here: breaker_box)
- "Valve stand" made for ZONA with Higgsfield (Tripo text-to-3D), 2026-10-31, for the game. (here: valve_stand)

CC0, from Poly Haven (https://polyhaven.com): the sky "Kloofendal 48d Partly Cloudy (Pure Sky)" by Greg Zaal and Jarod Guest; every ground, wall and roof texture in `Assets/Env/Tex`; and the models street_lamp_01, metal_trash_can, trashbag, utility_box_01, cardboard_box_01, concrete_road_barrier, Barrel_01, barrel_03, old_tyre, wooden_military_crate, old_military_crate, portable_generator, propane_tank, covered_car, dry_branches_medium_01, boulder_01. Authors are listed in Zona's CREDITS.md.

Trees and bushes were generated with EZ-Tree (MIT, Daniel Greenheck).

## Effects

Copied from the Zona project, whose blast and flame shaders these effects are ported from.

- This work is based on "Campfire" (https://sketchfab.com/3d-models/campfire-fcb278e6a64c4a34ba84b2b1fce8c3c0) by Zelad (https://sketchfab.com/zelad3d) licensed under CC-BY-4.0 (http://creativecommons.org/licenses/by/4.0/) (here: the photographs of fire)
- This work is based on "Bomb Crack_Ground_00 (Free)" (https://sketchfab.com/3d-models/bomb-crack-ground-00-free-c5cb1a953d1747b0af697c004d74735d) by paulyang (https://sketchfab.com/PaulYang) licensed under CC-BY-4.0 (http://creativecommons.org/licenses/by/4.0/) (here: the ground a blast throws up)
- Smoke, dust, clods, sparks, rings and the muzzle flames are from the Particle Pack by Kenney (CC0), https://kenney.nl

## Weapons

Copied from the Zona project (the AR-15 is credited above).

- This work is based on "MP7A1 Animations" (https://sketchfab.com/3d-models/mp7a1-animations-0a55689855594f2496c2debdb7e6f5bc) by TheParaziT (https://sketchfab.com/TheParaziT) licensed under CC-BY-4.0 (http://creativecommons.org/licenses/by/4.0/) (here: MP7)
- This work is based on "Barrett-M82 (Optimized)" (https://sketchfab.com/3d-models/barrett-m82-optimized-af16e974a47e463989311bcda6f51f87) by Gintoki1234 (https://sketchfab.com/Gintoki1234) licensed under CC-BY-4.0 (http://creativecommons.org/licenses/by/4.0/) (here: Barrett)
- This work is based on "FPS AK-74m animations" (https://sketchfab.com/3d-models/fps-ak-74m-animations-94be8385c402474cacd39bc096c6ca14) by Cransh (https://sketchfab.com/ccransh) licensed under CC-BY-4.0 (http://creativecommons.org/licenses/by/4.0/) (here: AK)
- This work is based on "Benelli M3 Tactical" (https://sketchfab.com/3d-models/benelli-m3-tactical-1eaea0239fdf43ad92eb276fbf9c60dd) by Amapsis (https://sketchfab.com/Amapsis) licensed under CC-BY-4.0 (http://creativecommons.org/licenses/by/4.0/) (here: shotgun)
- M32 MGL (old version) by ardickasaretas (https://sketchfab.com/ardickasaretas), Sketchfab Standard licence (here: launcher; its files are kept out of this repository)
- Helicopter rotor: "UH-60 Black Hawk helicopter hover loop 1" by qubodup, https://freesound.org/s/854493/ (CC0 on its page, read 2026-11-28)

INVASION machine sounds: steel struck (m_hit to m_hit_6), metal footsteps (m_step to m_step_5), a creak (m_creak) and steel coming down (m_break) were copied from Zona's `public/assets/sounds` and keep the credits above (Impact Sounds by Kenney, CC0; 100 CC0 metal and wood SFX by rubberduck, CC0; "Big falling debris crash" by xkeril, https://freesound.org/s/703247/, CC0). Lasers, servos, power-downs, scanner chirps and the Uplink's broadcast are synthesised in `Assets/Scripts/MachineSfx.cs`.
