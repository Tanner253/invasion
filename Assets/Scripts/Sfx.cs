using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Horde
{
    // Every sound is synthesised at startup, so the game ships with no audio files.
    // Volumes run through the SETTINGS levels: Master over everything, and under it Effects (the world, the guns,
    // the interface), Music (Music.Volume) and Voice (the announcer and the opening film's briefing).
    public partial class Sfx : MonoBehaviour
    {
        const int Rate = 22050;
        // Each level runs OFF, then 20 to 100 in steps of 20 (Hud.Level), so every default is one of the steps.
        public static float Master = 0.8f, Effects = 1f, Voice = 1f;
        // What a sound in the world (or the interface) and a line of the announcer are played at.
        public static float World { get { return Master * Effects; } }
        public static float Speech { get { return Master * Voice * VoiceGain; } }
        // Sound off (N, the speaker on the HUD, or SETTINGS): the levels are kept, the game is just not heard (Game.Listen).
        public static bool Muted;
        // What the announcer says is also written in a notice.
        public static bool Captions;

        // The levels as saved, read once when the game starts (Ui.Boot): before anything plays, and before WebWarm
        // borrows Master to warm up in silence. Before these four there were two rows, Sound ("volume") and Music
        // ("music"), each in thirds; Sound was everything but the music, so it carries over as Effects and Voice
        // under a full Master, and both are put on the nearest step. Written back at once, so this runs only once.
        public static void LoadPrefs()
        {
            Muted = PlayerPrefs.GetInt("muted", 0) == 1;
            Captions = PlayerPrefs.GetInt("captions", 0) == 1;
            if (PlayerPrefs.HasKey("vol_master"))
            {
                Master = PlayerPrefs.GetFloat("vol_master", Master);
                Effects = PlayerPrefs.GetFloat("vol_fx", Effects);
                Voice = PlayerPrefs.GetFloat("vol_voice", Voice);
                Music.Volume = PlayerPrefs.GetFloat("vol_music", Music.Volume);
                return;
            }
            if (PlayerPrefs.HasKey("volume")) { Master = 1f; Effects = Voice = Step(PlayerPrefs.GetFloat("volume")); }
            if (PlayerPrefs.HasKey("music")) Music.Volume = Step(PlayerPrefs.GetFloat("music"));
            if (PlayerPrefs.HasKey("volume") || PlayerPrefs.HasKey("music")) { SavePrefs(); PlayerPrefs.Save(); }
        }

        // All four together, so a later start never mistakes a half-saved set for the old two rows.
        public static void SavePrefs()
        {
            PlayerPrefs.SetFloat("vol_master", Master);
            PlayerPrefs.SetFloat("vol_fx", Effects);
            PlayerPrefs.SetFloat("vol_voice", Voice);
            PlayerPrefs.SetFloat("vol_music", Music.Volume);
        }

        static float Step(float v) { return Mathf.Round(Mathf.Clamp01(v) * 5f) / 5f; }

        public void SetMuted(bool on)
        {
            Muted = on;
            PlayerPrefs.SetInt("muted", on ? 1 : 0);
            PlayerPrefs.Save();
            if (game == null) return;
            game.Listen();
            if (game.hud != null) game.hud.Toast(on ? L.T("Sound off") : L.T("Sound on"));
        }

        public AudioClip shot, mg, explosion, collapse, click, place, horn, win, lose, deny, jet, beep, death, buy, rotor, boom, drone, alert, squelch;
        AudioClip[] groans, dies, attacks, crackle;
        public AudioClip heavy, stone;
        // The weapon kit and the rest of what is recorded (see Route): the launcher, the shotgun, the assault rifle,
        // rounds landing, tin and glass in a blast, the siren and the infected's call.
        AudioClip m32, siren, dread;
        AudioClip[] shotguns, aks, cracks, crashes, alerts;
        AudioClip flameLoop, ambientLoop;
        public float flameHeat;

        Game game;
        // Two pools, so a stream of gunfire in one cannot cut off the booms in the other:
        // 8 for the interface and support guns, 20 for sounds out in the world.
        class Pool
        {
            public readonly List<AudioSource> src = new List<AudioSource>();
            public readonly List<float> ends = new List<float>();
            public readonly List<int> kin = new List<int>();
            public int head;
        }

        // Kinds of sound that may only have so many voices at once in the world pool, so a firing line cannot take
        // every voice: a new one takes back the oldest of its kind instead (KinCap). 0 has no cap.
        const int Guns = 1, Hits = 2, Throats = 3;
        static readonly int[] KinCap = { 99, 7, 2, 4 };
        readonly Dictionary<AudioClip, int> kinOf = new Dictionary<AudioClip, int>();
        readonly Pool uiPool = new Pool(), worldPool = new Pool();
        AudioSource ambient, flame;
        readonly Dictionary<AudioClip, float> lastPlayed = new Dictionary<AudioClip, float>();
        System.Random rnd = new System.Random(1234);

        float White() { return (float)(rnd.NextDouble() * 2.0 - 1.0); }

        AudioClip Bake(string name, float[] d, bool loop = false)
        {
            int fade = Rate / 200;
            if (!loop)
            {
                for (int i = 0; i < fade && i < d.Length; i++)
                {
                    float k = i / (float)fade;
                    d[i] *= k;
                    d[d.Length - 1 - i] *= k;
                }
            }
            else
            {
                // Crossfade the tail into the head so the loop has no seam.
                int x = Rate / 4;
                for (int i = 0; i < x; i++)
                {
                    float k = i / (float)x;
                    d[i] = d[i] * k + d[d.Length - x + i] * (1f - k);
                }
                System.Array.Resize(ref d, d.Length - x);
            }
            float peak = 0.001f;
            for (int i = 0; i < d.Length; i++) peak = Mathf.Max(peak, Mathf.Abs(d[i]));
            float g = 0.9f / peak;
            for (int i = 0; i < d.Length; i++) d[i] *= g;
            var c = AudioClip.Create(name, d.Length, 1, Rate, false);
            c.SetData(d, 0);
            return c;
        }

        float[] Gunshot(float dur, float crack, float thumpHz, float lowpass)
        {
            var d = new float[(int)(dur * Rate)];
            float lp = 0, ph = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                lp += (White() - lp) * lowpass;
                float f = Mathf.Lerp(thumpHz, thumpHz * 0.4f, t / dur);
                ph += f / Rate;
                d[i] = lp * Mathf.Exp(-t * crack) + Mathf.Sin(ph * 6.2832f) * Mathf.Exp(-t * 26f) * 0.7f;
            }
            return d;
        }

        float[] Rumble(float dur, float decay, float attack, float hz)
        {
            var d = new float[(int)(dur * Rate)];
            float brown = 0, lp = 0, ph = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                brown = Mathf.Clamp(brown + White() * 0.09f, -1f, 1f);
                lp += (White() - lp) * 0.25f;
                float env = Mathf.Clamp01(t / attack) * Mathf.Exp(-Mathf.Max(0, t - attack) * decay);
                ph += Mathf.Lerp(hz, hz * 0.5f, t / dur) / Rate;
                float crack = t < 0.06f ? lp * (1f - t / 0.06f) * 1.2f : 0f;
                float debris = Mathf.Abs(Mathf.Sin(t * 37f)) > 0.985f ? lp * 0.6f : 0f;
                d[i] = (brown * 1.1f + Mathf.Sin(ph * 6.2832f) * 0.7f + debris) * env + crack;
            }
            return d;
        }

        float[] Groan(float f0, float dur)
        {
            var d = new float[(int)(dur * Rate)];
            float ph = 0, lp = 0, lp2 = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / dur;
                float f = f0 * (1f + 0.12f * Mathf.Sin(t * 9f) - 0.25f * k);
                ph += f / Rate;
                float saw = (ph % 1f) * 2f - 1f;
                float src = saw * 0.8f + White() * 0.25f;
                float cutoff = 0.05f + 0.09f * Mathf.Sin(k * Mathf.PI);
                lp += (src - lp) * cutoff;
                lp2 += (lp - lp2) * 0.3f;
                d[i] = lp2 * Mathf.Sin(k * Mathf.PI) * (0.8f + 0.2f * Mathf.Sin(t * 23f));
            }
            return d;
        }

        float[] Tone(float dur, float[] notes, float noteLen, bool square, float decay)
        {
            var d = new float[(int)(dur * Rate)];
            for (int n = 0; n < notes.Length; n++)
            {
                int start = (int)(n * noteLen * 0.85f * Rate);
                float ph = 0, lp = 0;
                for (int i = start; i < d.Length; i++)
                {
                    float t = (i - start) / (float)Rate;
                    ph += notes[n] / Rate;
                    float w = square ? (ph % 1f < 0.5f ? 1f : -1f) : Mathf.Sin(ph * 6.2832f);
                    lp += (w - lp) * 0.25f;
                    d[i] += lp * Mathf.Exp(-t * decay) * Mathf.Clamp01(t * 80f) * 0.5f;
                }
            }
            return d;
        }

        float[] Jet(float dur)
        {
            var d = new float[(int)(dur * Rate)];
            float lp = 0, lp2 = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float k = i / (float)d.Length;
                float cut = 0.02f + 0.5f * Mathf.Pow(Mathf.Sin(k * Mathf.PI), 3f);
                lp += (White() - lp) * cut;
                lp2 += (lp - lp2) * 0.6f;
                d[i] = lp2 * Mathf.Pow(Mathf.Sin(k * Mathf.PI), 2f);
            }
            return d;
        }

        float[] Noise(float dur, float lowpass, float decay)
        {
            var d = new float[(int)(dur * Rate)];
            float lp = 0;
            for (int i = 0; i < d.Length; i++)
            {
                lp += (White() - lp) * lowpass;
                d[i] = lp * (decay > 0 ? Mathf.Exp(-i / (float)Rate * decay) : 1f);
            }
            return d;
        }

        float[] Ambient(float dur)
        {
            var d = new float[(int)(dur * Rate)];
            float brown = 0, lp = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                brown = Mathf.Clamp(brown + White() * 0.03f, -1f, 1f);
                lp += (brown - lp) * 0.05f;
                float swell = 0.6f + 0.4f * Mathf.Sin(t * 6.2832f / dur * 2f);
                d[i] = lp * swell * 1.4f + Mathf.Sin(t * 6.2832f * 55f) * 0.10f + Mathf.Sin(t * 6.2832f * 82.5f) * 0.05f * swell;
            }
            return d;
        }

        // Four turboprops, a little out of step with each other.
        float[] Props(float dur)
        {
            var d = new float[(int)(dur * Rate)];
            float lp = 0;
            float[] hz = { 67.4f, 68.1f, 68.9f, 69.4f };
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, v = 0;
                foreach (float f in hz)
                    v += Mathf.Sin(t * f * 6.2832f) * 0.5f + Mathf.Sin(t * f * 12.566f + f) * 0.3f + Mathf.Sin(t * f * 18.85f + f * 2f) * 0.13f;
                lp += (White() - lp) * 0.12f;
                d[i] = v * 0.4f + lp * 0.8f;
            }
            return d;
        }

        public void Init(Game g)
        {
            game = g;
            shot = Bake("shot", Gunshot(0.16f, 34f, 170f, 0.75f));
            mg = Bake("mg", Gunshot(0.14f, 28f, 115f, 0.5f));
            explosion = Bake("explosion", Rumble(1.7f, 3.2f, 0.01f, 58f));
            collapse = Bake("collapse", Rumble(3.6f, 1.3f, 0.7f, 40f));
            click = Bake("click", Tick(0.035f, 2900f, 160f));
            place = Bake("place", Gunshot(0.14f, 60f, 95f, 0.2f));
            buy = Bake("buy", Chime(new[] { 784f, 1175f }, 0.075f, 0.32f));
            deny = Bake("deny", Chime(new[] { 196f, 165f }, 0.07f, 0.2f, true));
            beep = Bake("beep", Tone(0.09f, new[] { 1040f }, 0.1f, false, 20f));
            horn = Bake("horn", Swell(2.4f, new[] { 55f, 55.4f, 82.4f, 110.3f }));
            alert = Bake("alert", Chime(new[] { 988f, 740f }, 0.11f, 0.45f));
            win = Bake("win", Chime(new[] { 523.3f, 659.3f, 784f, 1046.5f }, 0.16f, 1.4f));
            lose = Bake("lose", Swell(3.2f, new[] { 49f, 58.3f, 73.4f, 49.4f }));
            squelch = Bake("squelch", Radio(0.07f));
            jet = Bake("jet", Jet(2.6f));
            boom = Bake("boom", Rumble(2.4f, 1.9f, 0.004f, 46f));
            drone = Bake("drone", Props(6f), true);
            death = Bake("death", Groan(180f, 0.45f));
            groans = new[] { Bake("groan0", Groan(74f, 1.0f)), Bake("groan1", Groan(96f, 0.8f)), Bake("groan2", Groan(58f, 1.3f)), Bake("groan3", Groan(120f, 0.6f)) };
            flameLoop = Bake("flame", Noise(1.4f, 0.22f, 0), true);
            ambientLoop = Bake("ambient", Ambient(8f), true);

            // Recorded sounds replace the synthesised ones wherever a file exists.
            shot = Load("shot_ar", shot);
            mg = Load("shot_ak", mg);
            beep = alert;
            place = Load("thud", place);
            heavy = Load("shot_barrett", null);
            stone = Load("break_stone", null);
            groans = LoadSet(new[] { "z_groan", "z_groan_2", "z_groan_3", "z_groan_4", "z_growl", "z_growl_2", "z_growl_3", "z_growl_4" }, groans);
            dies = LoadSet(new[] { "z_die", "z_die_2", "z_die_3", "z_die_4" }, null);
            attacks = LoadSet(new[] { "z_attack", "z_attack_2", "z_attack_3", "z_attack_4" }, null);
            crackle = LoadSet(new[] { "fire_crack", "fire_crack_2", "fire_crack_3", "fire_crack_4" }, null);
            m32 = Load("shot_m32", null);
            shotguns = LoadSet(new[] { "shot_shotgun", "shot_shotgun_2" }, null);
            aks = LoadSet(new[] { "shot_aks", "shot_aks_2" }, null);
            cracks = LoadSet(new[] { "bullet_crack", "bullet_crack_2", "bullet_crack_3", "bullet_crack_4", "bullet_crack_5" }, null);
            crashes = LoadSet(new[] { "crash_tin", "crash_tin_2", "crash_tin_3" }, null);
            alerts = LoadSet(new[] { "z_alert", "z_alert_2", "z_alert_3", "z_alert_4" }, null);
            siren = Load("siren", null);
            dread = Bake("dread", Drone(4.8f));
            Kin(Guns, shot, mg, heavy, m32);
            Kin(Guns, shotguns); Kin(Guns, aks);
            Kin(Hits, cracks);
            Kin(Throats, groans); Kin(Throats, dies); Kin(Throats, attacks);
            // INVASION: machines, not throats (MachineSfx.cs).
            InitMachines();

            foreach (var v in Resources.LoadAll<AudioClip>("Audio/Voice"))
            {
                if (v.name.EndsWith("_yes") || v.name.EndsWith("_go") || v.name.EndsWith("_omw")) ackClips.Add(v);
                else if (v.name.EndsWith("_down") || v.name.EndsWith("_help")) lossClips.Add(v);
            }
            screams = Resources.LoadAll<AudioClip>("Audio/Scream");
            for (int i = 0; i < 8; i++) { uiPool.src.Add(NewSource("Ui" + i)); uiPool.ends.Add(0); uiPool.kin.Add(0); }
            for (int i = 0; i < 20; i++) { worldPool.src.Add(NewSource("World" + i)); worldPool.ends.Add(0); worldPool.kin.Add(0); }
            for (int i = 0; i < jets.Length; i++) jets[i] = NewSource("Jet" + i);
            rotor = Resources.Load<AudioClip>("Audio/rotor");
            foreach (var c in Resources.LoadAll<AudioClip>("Audio/Announcer")) lines[c.name] = c;
            voice = NewSource("Announcer");
            ambient = NewSource("Ambient");
            ambient.clip = ambientLoop;
            ambient.loop = true;
            ambient.volume = 0;
            ambient.Play();
            flame = NewSource("Flame");
            flame.clip = flameLoop;
            flame.loop = true;
            flame.volume = 0;
            flame.Play();
            // The score (Music.cs): its own object, kept across runs; it reads the game, never writes it.
            Music.Ensure(g);
        }

        static AudioClip Load(string name, AudioClip fallback)
        {
            var c = Resources.Load<AudioClip>("Audio/" + name);
            return c != null ? c : fallback;
        }

        static AudioClip[] LoadSet(string[] names, AudioClip[] fallback)
        {
            var list = new List<AudioClip>();
            foreach (string n in names)
            {
                var c = Resources.Load<AudioClip>("Audio/" + n);
                if (c != null) list.Add(c);
            }
            return list.Count > 0 ? list.ToArray() : fallback;
        }

        float lastDie, lastAttack, lastCrackle, lastAck, lastLoss;
        readonly List<AudioClip> ackClips = new List<AudioClip>(), lossClips = new List<AudioClip>();

        // Troops answer a move order, and call out when one of them goes down.
        // An order taken: a short, quiet click of the radio.
        public void Ack()
        {
            if (Time.unscaledTime - lastAck < 0.25f) return;
            lastAck = Time.unscaledTime;
            Ui(squelch, 0.22f, Random.Range(0.94f, 1.06f));
        }

        // A soldier going down: a short human scream, quiet (about a fifth of full volume) and never piled up.
        public static float ScreamGain = 0.22f;
        AudioClip[] screams;
        int lastScream = -1;
        float lastScreamAt;

        public void Loss() { }

        public void SoldierDown(Vector3 pos)
        {
            if (screams == null || screams.Length == 0 || Bench.Running) return;
            float now = Time.unscaledTime;
            if (now - lastScreamAt < 0.3f) return;
            float reach = 80f + game.rig.distance * 1.4f;
            float att = Mathf.Clamp01(1f - Vector3.Distance(pos, game.rig.transform.position) / reach);
            if (att < 0.05f) return;
            lastScreamAt = now;
            int k = Random.Range(0, screams.Length);
            if (k == lastScream) k = (k + 1) % screams.Length;
            lastScream = k;
            var s = Free(worldPool, screams[k], Random.Range(0.94f, 1.06f));
            s.volume = ScreamGain * Mathf.Lerp(0.45f, 1f, att) * World;
            s.panStereo = Pan(pos);
            s.Play();
        }

        // ---- the announcer -----------------------------------------------------------------------

        readonly Dictionary<string, AudioClip> lines = new Dictionary<string, AudioClip>();
        readonly Dictionary<string, float> saidAt = new Dictionary<string, float>();
        struct Line { public AudioClip clip; public int rank; public string key; }
        readonly List<Line> sayQueue = new List<Line>();
        AudioSource voice;
        public static float VoiceGain = 0.85f;
        // A line is being spoken (the music ducks under it).
        public bool Speaking { get { return voice != null && voice.isPlaying; } }
        // The last line anything asked for, recorded or not (for checks from the Editor).
        public string lastAsked;

        // What a line is about decides its place in the queue: danger before economy before info.
        const int Info = 0, Economy = 1, Danger = 2;
        static readonly HashSet<string> DangerLines = new HashSet<string>
        {
            "incoming", "north", "east", "south", "west", "inside", "post", "overrun", "brutes", "tide", "encircled", "runners",
            "bloaters", "screamers", "turned", "rising", "fallen", "dangerclose", "massing", "holdinglost", "reckoning", "alpha", "windowlost", "base"
        };
        static readonly HashSet<string> EconomyLines = new HashSet<string>
        {
            "supply", "cache", "searched", "survivors", "saved", "lost", "upgrade", "force", "reinforce", "crate", "outpost",
            "captured", "controlled", "suspended", "arsenal", "grade", "plated"
        };

        static int Rank(string key) { return DangerLines.Contains(key) ? Danger : EconomyLines.Contains(key) ? Economy : Info; }

        // Lines written but not recorded yet still reach the player, as a toast (a caller with its own words on screen passes toast false).
        static readonly Dictionary<string, string> Unrecorded = new Dictionary<string, string>
        {
            { "strike_ready", L.N("Airstrike ready") }, { "gunship_ready", L.N("Gunship ready") }, { "spectre_ready", L.N("AC-130 ready") },
            { "offstation", L.N("Gunship off station") }, { "trained", L.N("Training complete") }
        };

        // The recorded lines in words (ArtSource/voice/lines.txt), shown as the line starts when Captions is on.
        static readonly Dictionary<string, string> Spoken = new Dictionary<string, string>
        {
            { "start", L.N("Alright, listen up! Hold the cordon!") }, { "incoming", L.N("Contacts inbound! Weapons up!") },
            { "north", L.N("Horde coming in from the north!") }, { "east", L.N("Horde coming in from the east!") },
            { "south", L.N("Horde coming in from the south!") }, { "west", L.N("Horde coming in from the west!") },
            { "cleared", L.N("Wave repelled. Good work, soldiers.") }, { "upgrade", L.N("Upgrade ready. Make it count.") },
            { "survivors", L.N("Survivors spotted! Get a squad over there and bring them home!") },
            { "saved", L.N("Survivors are with us. Nice work.") }, { "lost", L.N("We lost the survivors.") },
            { "searched", L.N("Building's clear. Grab what you can.") }, { "cache", L.N("Weapons cache! Now we're talking.") },
            { "inside", L.N("Contact! They're inside the building!") }, { "post", L.N("Command post is under attack!") },
            { "overrun", L.N("We've been overrun! Fall back!") }, { "night", L.N("Night's coming. Stay sharp.") },
            { "fog", L.N("Fog's rolling in. Watch your sectors.") },
            { "tide", L.N("That's a big one. Here comes the tide!") },
            { "encircled", L.N("They're coming from every side!") }, { "runners", L.N("Runners! Fast movers inbound!") },
            { "strike", L.N("Airstrike inbound! Keep your heads down!") },
            { "gunship", L.N("Gunship on station.") }, { "spectre", L.N("Spectre's overhead. Light them up.") },
            { "supply", L.N("Not enough supply") }, { "force", L.N("We're at full strength. No more room.") },
            { "fallen", L.N("The cordon has fallen.") }, { "reinforce", L.N("Reinforcements are here.") }
        };

        // Says a line once, unless it was said in the last few seconds; lines wait their turn, the most urgent first.
        public void Say(string key, float again = 8f, bool toast = true)
        {
            lastAsked = key;
            if (Bench.Running || Intro.Talking) return;
            bool recorded = lines.TryGetValue(key, out var clip);
            if (!recorded && !(toast && Unrecorded.ContainsKey(key))) return;
            float now = Time.unscaledTime;
            if (saidAt.TryGetValue(key, out float t) && now - t < again) return;
            saidAt[key] = now;
            if (!recorded)
            {
                if (game != null && game.hud != null) game.hud.Toast(L.T(Unrecorded[key]));
                return;
            }
            foreach (var q in sayQueue) if (q.clip == clip) return;
            int rank = Rank(key);
            // Danger clears the chatter still waiting.
            if (rank == Danger) sayQueue.RemoveAll(q => q.rank == Info);
            if (sayQueue.Count >= 3)
            {
                // Full: the newest of the least urgent makes way, if it is less urgent than this one.
                int drop = -1;
                for (int i = 0; i < sayQueue.Count; i++) if (sayQueue[i].rank < rank && (drop < 0 || sayQueue[i].rank <= sayQueue[drop].rank)) drop = i;
                if (drop < 0) return;
                sayQueue.RemoveAt(drop);
            }
            sayQueue.Add(new Line { clip = clip, rank = rank, key = key });
        }

        void TickVoice()
        {
            if (voice == null) return;
            // A line already going follows the Voice and Master levels as they are moved.
            if (voice.isPlaying) { voice.volume = Speech; return; }
            if (sayQueue.Count == 0) return;
            int next = 0;
            for (int i = 1; i < sayQueue.Count; i++) if (sayQueue[i].rank > sayQueue[next].rank) next = i;
            voice.clip = sayQueue[next].clip;
            string key = sayQueue[next].key;
            sayQueue.RemoveAt(next);
            voice.volume = Speech;
            voice.Play();
            if (Captions && game != null && game.hud != null && Spoken.TryGetValue(key, out string words)) game.hud.Toast(L.T(words));
        }

        float[] Tick(float dur, float hz, float decay)
        {
            var d = new float[(int)(dur * Rate)];
            float lp = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                lp += (White() - lp) * 0.6f;
                d[i] = (Mathf.Sin(t * hz * 6.2832f) * 0.7f + lp * 0.3f) * Mathf.Exp(-t * decay);
            }
            return d;
        }

        // Soft sine notes with a gentle attack, each a little after the last.
        float[] Chime(float[] notes, float step, float dur, bool low = false)
        {
            var d = new float[(int)((step * notes.Length + dur) * Rate)];
            for (int n = 0; n < notes.Length; n++)
            {
                int start = (int)(n * step * Rate);
                for (int i = start; i < d.Length; i++)
                {
                    float t = (i - start) / (float)Rate;
                    float env = Mathf.Clamp01(t * 180f) * Mathf.Exp(-t * (low ? 26f : 9f));
                    d[i] += (Mathf.Sin(t * notes[n] * 6.2832f) + 0.18f * Mathf.Sin(t * notes[n] * 2f * 6.2832f)) * env * 0.5f;
                }
            }
            return d;
        }

        // A low pad that rises and falls away: a wave coming, without a klaxon.
        float[] Swell(float dur, float[] hz)
        {
            var d = new float[(int)(dur * Rate)];
            float lp = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / dur;
                float env = Mathf.Sin(Mathf.Clamp01(k * 1.6f) * Mathf.PI * 0.5f) * Mathf.Pow(1f - k, 1.4f);
                float v = 0;
                for (int j = 0; j < hz.Length; j++) v += Mathf.Sin(t * hz[j] * 6.2832f + j) * (j == 0 ? 0.6f : 0.35f);
                lp += (White() - lp) * 0.02f;
                d[i] = (v + lp * 0.6f) * env;
            }
            return d;
        }

        float[] Radio(float dur)
        {
            var d = new float[(int)(dur * Rate)];
            float lp = 0, hp = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float w = White();
                lp += (w - lp) * 0.5f;
                hp = lp - hp * 0.6f;
                d[i] = hp * Mathf.Exp(-t * 45f) * (t < 0.008f ? t / 0.008f : 1f);
            }
            return d;
        }

        public void ZombieDie(Vector3 pos)
        {
            if (dies == null || Time.unscaledTime - lastDie < 0.12f) return;
            lastDie = Time.unscaledTime;
            Play(dies[Random.Range(0, dies.Length)], pos, 0.45f, Random.Range(0.85f, 1.15f));
        }

        public void ZombieAttack(Vector3 pos)
        {
            if (attacks == null || Time.unscaledTime - lastAttack < 0.25f) return;
            lastAttack = Time.unscaledTime;
            Play(attacks[Random.Range(0, attacks.Length)], pos, 0.5f, Random.Range(0.85f, 1.15f));
        }

        public void Crackle(Vector3 pos)
        {
            if (crackle == null || Time.unscaledTime - lastCrackle < 0.2f) return;
            lastCrackle = Time.unscaledTime;
            Play(crackle[Random.Range(0, crackle.Length)], pos, 0.6f, Random.Range(0.8f, 1.2f));
        }

        AudioSource NewSource(string n)
        {
            var go = new GameObject(n);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0;
            return s;
        }

        // World sounds fade with distance from what the camera is looking at, and sit left or right as it sees them.
        public void Play(AudioClip clip, Vector3 pos, float vol, float pitch = 1f, float minGap = 0f)
        {
            if (clip == null) return;
            var key = clip;
            clip = Route(clip, ref pitch, ref vol, ref key);
            Out(clip, key, pos, vol, pitch, minGap);
        }

        bool Out(AudioClip clip, AudioClip key, Vector3 pos, float vol, float pitch, float minGap)
        {
            if (clip == null) return false;
            float now = Time.unscaledTime;
            if (minGap > 0 && lastPlayed.TryGetValue(key, out float last) && now - last < minGap) return false;
            float reach = 60f + game.rig.distance * 1.1f;
            float d = Vector3.Distance(pos, game.rig.transform.position);
            float att = Mathf.Clamp01(1f - d / reach);
            att *= att * Mathf.Lerp(1f, 0.6f, game.rig.Zoom01);
            if (att < 0.02f) return false;
            lastPlayed[key] = now;
            var s = Free(worldPool, clip, pitch, KinOf(clip));
            s.volume = vol * att * World;
            s.panStereo = Pan(pos);
            s.Play();
            return true;
        }

        // Left or right as the camera sees it, never fully to one side (-0.7 to 0.7).
        float Pan(Vector3 pos)
        {
            var cam = game != null ? game.cam : null;
            if (cam == null) return 0f;
            Vector3 v = cam.WorldToViewportPoint(pos);
            float x = v.x - 0.5f;
            if (v.z < 0) x = -x;
            return Mathf.Clamp(x * 1.6f, -0.7f, 0.7f);
        }

        // The weapon kit. The callers ask for three gun sounds (shot, mg, heavy) at pitches that already tell the
        // weapons apart (Unit.cs: grenadier heavy at 1.7, breacher heavy at 1.2 to 1.4, sniper heavy at 1.0 to 1.12,
        // assault shot at 1.15 to 1.3, rifleman shot at 0.92 to 1.1; Game.Build.cs: mortar heavy at 0.6 to 0.7). Each
        // is given its own recording here at its natural pitch, give or take a little, so no caller changes and the
        // fight is untouched. The Barrett is left to the sniper. key is what minGap is counted on.
        AudioClip Route(AudioClip clip, ref float pitch, ref float vol, ref AudioClip key)
        {
            if (clip == heavy)
            {
                if (pitch >= 1.6f && m32 != null) { key = m32; pitch = Random.Range(0.94f, 1.06f); vol *= 1.3f; return m32; }
                if (pitch >= 1.15f && shotguns != null) { key = shotguns[0]; pitch = Random.Range(0.93f, 1.05f); vol *= 1.1f; return shotguns[Random.Range(0, shotguns.Length)]; }
                if (pitch >= 0.58f && pitch < 0.8f && m32 != null) { pitch = Random.Range(0.5f, 0.58f); vol *= 1.4f; return m32; }
            }
            else if (clip == shot && pitch >= 1.14f && aks != null)
            {
                key = aks[0];
                pitch = Random.Range(0.95f, 1.06f);
                return aks[Random.Range(0, aks.Length)];
            }
            if (KinOf(clip) == Guns) pitch *= Random.Range(0.97f, 1.03f);
            return clip;
        }

        int lastCrack = -1;

        // Skip the last audible take without rerolling or counting throttled hits.
        public void Hit(Vector3 pos)
        {
            if (Ping(pos)) return;
            if (cracks == null) return;
            int take = Random.Range(0, cracks.Length);
            float pitch = Random.Range(0.85f, 1.15f);
            if (take == lastCrack) take = (take + 1) % cracks.Length;
            float volume = 0.12f + (1f - pitch) * 0.1f;
            if (Out(cracks[take], cracks[0], pos, volume, pitch, 0.07f)) lastCrack = take;
        }

        // A blast: the rumble, the low crack of the charge, stone and tin thrown about under it.
        public void Blast(Vector3 pos, float radius)
        {
            Out(explosion, explosion, pos, 1f, Random.Range(0.85f, 1.1f), 0.08f);
            Out(heavy, heavy, pos, 0.8f, Random.Range(0.45f, 0.6f), 0.08f);
            float big = Mathf.Clamp01(radius / 6f);
            if (stone != null) Out(stone, stone, pos, Mathf.Lerp(0.25f, 0.5f, big), Random.Range(0.9f, 1.25f), 0.12f);
            if (crashes != null && Random.value < 0.3f + 0.6f * big) Out(crashes[Random.Range(0, crashes.Length)], crashes[0], pos, Mathf.Lerp(0.2f, 0.38f, big), Random.Range(0.75f, 1.05f), 0.1f);
        }

        // ---- the jets of an airstrike, heard where they are ------------------------------------------------

        readonly AudioSource[] jets = new AudioSource[2];
        readonly bool[] jetHeld = new bool[2];
        int jetNext;

        public int JetStart()
        {
            if (jet == null || jets[0] == null || Bench.Running) return -1;
            int i = jetNext;
            jetNext = (jetNext + 1) % jets.Length;
            var s = jets[i];
            s.clip = jet;
            s.volume = 0;
            s.pitch = 1;
            s.Play();
            jetHeld[i] = false;
            return i;
        }

        // Each frame of a pass: louder the nearer to what the camera looks at, panned to where the lead jet is, a
        // little higher coming and lower going; held while the game is.
        public void JetMove(int i, Vector3 pos, Vector3 way, bool moving)
        {
            var s = jets[i];
            if (s == null) return;
            if (!moving) { if (!jetHeld[i] && s.isPlaying) { s.Pause(); jetHeld[i] = true; } return; }
            if (jetHeld[i]) { s.UnPause(); jetHeld[i] = false; }
            Vector3 to = game.rig.transform.position - pos;
            float d = to.magnitude, reach = 160f + game.rig.distance * 1.5f;
            s.volume = 0.5f * Mathf.Lerp(0.4f, 1f, Mathf.Clamp01(1f - d / reach)) * World;
            s.panStereo = Pan(pos);
            s.pitch = 1f + 0.12f * Vector3.Dot(way, to / Mathf.Max(d, 1f));
        }

        public void JetStop(int i)
        {
            if (i < 0 || i >= jets.Length || jets[i] == null) return;
            jets[i].Stop();
            jetHeld[i] = false;
        }

        // ---- a wave coming ----------------------------------------------------------------------------------

        // Under the horn: a low drone that swells and dies, and on a twist wave the siren, slowed to a wail.
        public void Dread(bool twist)
        {
            if (Bench.Running) return;
            Ui(dread, 0.9f);
            if (twist && siren != null) Ui(siren, 0.32f, 0.72f);
        }

        // A push setting off, from the side it comes from (pan -1 left to 1 right): a swell of far throats, and on
        // the first push of a wave one call from the gate.
        public void Throng(float pan, bool call)
        {
            if (Bench.Running || groans == null || !isActiveAndEnabled) return;
            StartCoroutine(ThrongFrom(Mathf.Clamp(pan, -0.85f, 0.85f), call));
        }

        System.Collections.IEnumerator ThrongFrom(float pan, bool call)
        {
            float[] at = { 0f, 0.3f, 0.75f, 1.25f, 1.8f };
            float was = 0;
            for (int i = 0; i < at.Length; i++)
            {
                yield return new WaitForSecondsRealtime(at[i] - was);
                was = at[i];
                Panned(groans[Random.Range(0, groans.Length)], 0.24f + 0.06f * Mathf.Sin(i * 1.3f), Random.Range(0.72f, 0.92f), pan + Random.Range(-0.12f, 0.12f));
                if (call && i == 2 && alerts != null) Panned(alerts[Random.Range(0, alerts.Length)], 0.4f, Random.Range(0.8f, 0.9f), pan);
            }
        }

        void Panned(AudioClip clip, float vol, float pitch, float pan)
        {
            if (clip == null) return;
            var s = Free(worldPool, clip, pitch, 0);
            s.volume = vol * World;
            s.panStereo = Mathf.Clamp(pan, -1f, 1f);
            s.Play();
        }

        // A deep pad under the horn: two low notes a little apart, beating, with a breath of brown noise.
        float[] Drone(float dur)
        {
            var d = new float[(int)(dur * Rate)];
            float brown = 0, lp = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / dur;
                float env = Mathf.Clamp01(k / 0.3f) * Mathf.Pow(1f - k, 1.2f);
                brown = Mathf.Clamp(brown + White() * 0.05f, -1f, 1f);
                lp += (brown - lp) * 0.04f;
                float v = Mathf.Sin(t * 41.2f * 6.2832f) * 0.6f + Mathf.Sin(t * 42.1f * 6.2832f) * 0.5f + Mathf.Sin(t * 61.8f * 6.2832f + 1f) * 0.18f * k;
                d[i] = (v + lp * 1.2f) * env;
            }
            return d;
        }

        public void Ui(AudioClip clip, float vol = 0.7f, float pitch = 1f)
        {
            if (clip == null) return;
            var s = Free(uiPool, clip, pitch, 0);
            s.volume = vol * World * UiGain;
            s.panStereo = 0;
            s.Play();
        }

        public static float UiGain = 0.5f;

        void Kin(int kin, params AudioClip[] clips)
        {
            if (clips == null) return;
            foreach (var c in clips) if (c != null) kinOf[c] = kin;
        }

        int KinOf(AudioClip c) { return c != null && kinOf.TryGetValue(c, out int k) ? k : 0; }

        // A source that has finished if there is one. Otherwise a stream of one sound (a burst of shots) takes back
        // its own oldest copy before anything else, so it cannot cut off a boom; failing that, whatever ends soonest.
        // A kind of sound already at its cap of voices takes back its own oldest first, even with sources free.
        // When each one ends is kept here rather than asked of the audio thread.
        static AudioSource Free(Pool pool, AudioClip clip, float pitch, int kin = 0)
        {
            float now = Time.unscaledTime, least = float.MaxValue, leastSame = float.MaxValue, leastKin = float.MaxValue;
            int n = pool.src.Count, pick = pool.head, same = -1, free = -1, mine = -1, kinPlaying = 0;
            for (int k = 0; k < n; k++)
            {
                int i = (pool.head + k) % n;
                if (pool.ends[i] <= now) { if (free < 0) free = i; continue; }
                if (pool.ends[i] < least) { least = pool.ends[i]; pick = i; }
                if (pool.src[i].clip == clip && pool.ends[i] < leastSame) { leastSame = pool.ends[i]; same = i; }
                if (kin > 0 && pool.kin[i] == kin) { kinPlaying++; if (pool.ends[i] < leastKin) { leastKin = pool.ends[i]; mine = i; } }
            }
            if (kin > 0 && kinPlaying >= KinCap[kin] && mine >= 0) pick = mine;
            else if (free >= 0) pick = free;
            else if (same >= 0) pick = same;
            pool.head = (pick + 1) % n;
            pool.ends[pick] = now + clip.length / Mathf.Max(0.05f, Mathf.Abs(pitch));
            pool.kin[pick] = kin;
            var s = pool.src[pick];
            s.Stop();
            s.clip = clip;
            s.pitch = pitch;
            return s;
        }

        public void Scream(Vector3 at)
        {
            Broadcast(at);
        }

        public void Groan(Vector3 pos)
        {
            Play(groans[Random.Range(0, groans.Length)], pos, 0.5f, Random.Range(0.8f, 1.2f));
        }

        void Update()
        {
            // N: sound off and on, on every screen (the title too, where RtsController.Keys does not run). Not with
            // Ctrl, which belongs to the browser, nor while the page's own screen has the keys.
            var k = Keyboard.current;
            if (k != null && k.nKey.wasPressedThisFrame && !k.ctrlKey.isPressed && !Game.Covered && !Bench.Running) SetMuted(!Muted);
            TickVoice();
            if (ambient == null) return;
            // The wind's drone sits lower under the music, whose own drone takes its place.
            ambient.volume = Mathf.MoveTowards(ambient.volume, 0.5f * World * (1f - 0.45f * Music.Volume), Time.unscaledDeltaTime * 0.3f);
            flameHeat = Mathf.MoveTowards(flameHeat, 0, Time.unscaledDeltaTime * 4f);
            flame.volume = flameHeat * 0.45f * World;
        }
    }
}
