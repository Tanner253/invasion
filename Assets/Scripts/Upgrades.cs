using System;
using System.Collections.Generic;
using UnityEngine;

namespace Horde
{
    // The draft after every wave: three offers, take one. Everything they change is a number here.
    public class Upgrades
    {
        public class Offer
        {
            public string name, text;
            public int icon, max = 1, rare;   // 0 common, 1 rare, 2 elite, 3 a bargain: something given, something taken
            public Action<Upgrades> take;
            public Func<Upgrades, bool> when;
            // What the card needs the player to have before it does anything: a kind of man fielded or trainable, or
            // a call unlocked. Null: always of use. Cards that would do nothing yet are drawn only when too few others are left.
            public Func<Game, bool> need;
        }

        public float[] damage = new float[16], reach = new float[16];
        public float reload = 1f, health = 1f, speed = 1f, cost = 1f, killPay = 1f, bags = 1f, blast = 1f, strikeCd = 1f, door = 1f, regen, fire = 1f;
        // Air support never rearms faster than this share of its base time, whatever cards stack.
        public const float MinStrikeCd = 0.4f;
        public int pop, riflePierce, strikes = 8;
        public bool slugs, tracers, safe, chain, lastMan;
        // Set while the Armory's research is in the game: the cards it duplicates are not drawn.
        public bool research;
        public float station = 40f, slug25 = 1f, bofors = 1f, autoload = 1f, spectreCost = 1f, horde = 1f, income, roof = 1f, guns = 1f, strikeCost = 1f;
        readonly Dictionary<string, int> taken = new Dictionary<string, int>();
        public readonly List<string> list = new List<string>();

        // The cards' part of the state hash: every number they have changed.
        public void Hash(ref Fnv f)
        {
            for (int i = 0; i < damage.Length; i++) { f.Add(damage[i]); f.Add(reach[i]); }
            f.Add(reload); f.Add(health); f.Add(speed); f.Add(cost); f.Add(killPay); f.Add(bags); f.Add(blast); f.Add(strikeCd); f.Add(door); f.Add(regen); f.Add(fire);
            f.Add(pop); f.Add(riflePierce); f.Add(strikes);
            f.Add((slugs ? 1 : 0) | (tracers ? 2 : 0) | (safe ? 4 : 0) | (chain ? 8 : 0) | (lastMan ? 16 : 0) | (research ? 32 : 0));
            f.Add(station); f.Add(slug25); f.Add(bofors); f.Add(autoload); f.Add(spectreCost); f.Add(horde); f.Add(income); f.Add(roof); f.Add(guns); f.Add(strikeCost);
            f.Add(list.Count);
        }

        public Upgrades()
        {
            for (int i = 0; i < damage.Length; i++) damage[i] = reach[i] = 1f;
        }

        void Dmg(float k, params UnitType[] ts) { foreach (var t in ts) damage[(int)t] *= k; }

        void DmgAll(float k) { for (int i = 0; i < damage.Length; i++) damage[i] *= k; }

        static readonly Offer[] All =
        {
            new Offer { name = L.N("Match Ammunition"), text = L.N("Rifle damage +25%."), icon = 0, max = 2, take = u => u.Dmg(1.25f, UnitType.Rifle) },
            new Offer { name = L.N("Penetrators"), text = L.N("Rifle rounds pass through 1 more body."), icon = 0, max = 2, take = u => u.riflePierce++ },
            new Offer { name = L.N("Extended Magazines"), text = L.N("Reload time -20% for everyone."), icon = 1, max = 2, take = u => u.reload *= 0.8f },
            new Offer { name = L.N("Adrenaline"), text = L.N("Troop move speed +25%."), icon = 1, take = u => u.speed *= 1.25f },
            new Offer { name = L.N("Dragon's Breath"), text = L.N("Shotgun hits set targets burning for 3 s."), icon = 2, take = u => u.slugs = true, need = g => g.Fields(UnitType.Breacher) },
            new Offer { name = L.N("Choke Tubes"), text = L.N("Breacher range +40%, damage +25%."), icon = 2, take = u => { u.reach[(int)UnitType.Breacher] *= 1.4f; u.Dmg(1.25f, UnitType.Breacher); }, need = g => g.Fields(UnitType.Breacher) },
            new Offer { name = L.N("Belt Feed"), text = L.N("Machine gunner and truck damage +25%."), icon = 3, max = 2, take = u => u.Dmg(1.25f, UnitType.Gunner, UnitType.Humvee), need = g => g.Fields(UnitType.Gunner) || g.Fields(UnitType.Humvee) },
            new Offer { name = L.N("Raufoss Rounds"), text = L.N("Sniper hits explode: 90 damage within 2.4 m."), icon = 4, take = u => u.tracers = true, need = g => g.Fields(UnitType.Sniper) },
            new Offer { name = L.N("Spotters"), text = L.N("Sniper range +30%."), icon = 4, take = u => u.reach[(int)UnitType.Sniper] *= 1.3f, need = g => g.Fields(UnitType.Sniper) },
            new Offer { name = L.N("High Explosive"), text = L.N("Grenade, shell and rocket blast radius +35%."), icon = 5, max = 2, take = u => u.blast *= 1.35f, need = g => g.Fields(UnitType.Grenadier) || g.Done(StructType.Armory) },
            new Offer { name = L.N("Thickened Fuel"), text = L.N("Flamethrower range +38%, burn damage +60%."), icon = 6, take = u => { u.reach[(int)UnitType.Flamer] *= 1.38f; u.fire *= 1.6f; }, need = g => g.Fields(UnitType.Flamer) },
            new Offer { name = L.N("Ceramic Plates"), text = L.N("Troop health +35%."), icon = 7, max = 2, take = u => u.health *= 1.35f, when = u => !u.research },
            new Offer { name = L.N("Field Dressings"), text = L.N("Troops out of combat heal 4 health a second."), icon = 7, take = u => u.regen += 4f },
            new Offer { name = L.N("Conscription"), text = L.N("Force limit +6."), icon = 16, max = 4, take = u => u.pop += 6 },
            new Offer { name = L.N("Supply Line"), text = L.N("Recruit cost -10%."), icon = 15, max = 2, take = u => u.cost *= 0.9f },
            new Offer { name = L.N("Bounty"), text = L.N("Supply from kills +25%."), icon = 15, max = 2, take = u => u.killPay *= 1.25f },
            new Offer { name = L.N("Reinforced Sandbags"), text = L.N("Damage taken by sandbags, wire and nests -30%."), icon = 9, max = 2, take = u => u.bags *= 0.7f },
            new Offer { name = L.N("Barred Doors"), text = L.N("Damage taken by doors of held buildings -50%."), icon = 14, take = u => u.door *= 0.5f },
            new Offer { name = L.N("Forward Air Controller"), text = L.N("Airstrike, gunship and AC-130 cooldowns -25%."), icon = 12, take = u => u.strikeCd = Mathf.Max(MinStrikeCd, u.strikeCd * 0.75f), need = g => g.CallNeeds(OrderMode.Airstrike, true) == null },
            new Offer { name = L.N("Carpet"), text = L.N("Airstrike bombs +5."), icon = 12, take = u => u.strikes += 5, need = g => g.CallNeeds(OrderMode.Airstrike, true) == null },
            new Offer { name = L.N("Salvage Crews"), text = L.N("Income +0.5 supply a second."), icon = 15, max = 3, take = u => u.income += 0.5f },
            new Offer { name = L.N("Heavy Barrels"), text = L.N("Nest and base gun damage +25%."), icon = 10, max = 2, take = u => u.guns *= 1.25f },
            new Offer { name = L.N("Door Gunner"), text = L.N("Helicopter damage +45%."), icon = 18, max = 2, take = u => u.Dmg(1.45f, UnitType.Heli), need = g => g.Fields(UnitType.Heli) },
            new Offer { name = L.N("Submachine Drills"), text = L.N("Assault team damage +25%."), icon = 1, max = 2, take = u => u.Dmg(1.25f, UnitType.Assault), need = g => g.Fields(UnitType.Assault) },
            // rare
            new Offer { name = L.N("Loiter Tanks"), text = L.N("AC-130 time on station +20 s."), icon = 20, rare = 1, max = 2, take = u => u.station += 20f, need = g => g.CallNeeds(OrderMode.Spectre, true) == null },
            new Offer { name = L.N("Autoloader"), text = L.N("AC-130 105 mm reload time -45%."), icon = 20, rare = 1, take = u => u.autoload *= 0.55f, need = g => g.CallNeeds(OrderMode.Spectre, true) == null },
            new Offer { name = L.N("Twin Bofors"), text = L.N("AC-130 40 mm shells x2, fire rate +41%."), icon = 20, rare = 1, take = u => u.bofors *= 2f, need = g => g.CallNeeds(OrderMode.Spectre, true) == null },
            new Offer { name = L.N("Depleted Uranium"), text = L.N("AC-130 25 mm damage +45%, blast radius +45%."), icon = 20, rare = 1, take = u => u.slug25 *= 1.45f, need = g => g.CallNeeds(OrderMode.Spectre, true) == null },
            new Offer { name = L.N("Overwatch"), text = L.N("Troops on roofs: damage +30%, range +25%."), icon = 13, rare = 1, take = u => u.roof *= 1.3f },
            new Offer { name = L.N("Deep Reserves"), text = L.N("Force limit +12."), icon = 16, rare = 1, max = 2, take = u => u.pop += 12 },
            new Offer { name = L.N("Fuel Contract"), text = L.N("AC-130 cost -50%."), icon = 20, rare = 1, take = u => u.spectreCost *= 0.5f, need = g => g.CallNeeds(OrderMode.Spectre, true) == null },
            // elite
            new Offer { name = L.N("Danger Close"), text = L.N("Your own blasts no longer hurt your troops."), icon = 12, rare = 2, take = u => u.safe = true, need = g => g.Fields(UnitType.Grenadier) || g.Done(StructType.Armory) || g.CallNeeds(OrderMode.Airstrike, true) == null },
            new Offer { name = L.N("Chain Reaction"), text = L.N("Each kill has a 3.3% chance to burst, hurting everything within 3.2 m."), icon = 6, rare = 2, take = u => u.chain = true },
            new Offer { name = L.N("Last Stand"), text = L.N("With 10 troops or fewer, damage x2."), icon = 0, rare = 2, take = u => u.lastMan = true },
            new Offer { name = L.N("Elite Training"), text = L.N("All damage +15%."), icon = 0, rare = 2, max = 2, take = u => u.DmgAll(1.15f), when = u => !u.research },
            // bargains
            new Offer { name = L.N("Glass Cannons"), text = L.N("All damage +40%. Troop health -40%."), icon = 3, rare = 3, take = u => { u.DmgAll(1.4f); u.health *= 0.6f; } },
            new Offer { name = L.N("Scrap Money"), text = L.N("Supply from kills x1.5. Waves +25% larger, for good."), icon = 15, rare = 3, take = u => { u.killPay *= 1.5f; u.horde *= 1.25f; } },
            new Offer { name = L.N("Air War"), text = L.N("Air support cooldowns -35%. Air support costs +40%."), icon = 19, rare = 3, take = u => { u.strikeCd = Mathf.Max(MinStrikeCd, u.strikeCd * 0.65f); u.strikeCost *= 1.4f; } },
            new Offer { name = L.N("Skeleton Crew"), text = L.N("Recruit cost -30%. Force limit -15."), icon = 16, rare = 3, take = u => { u.cost *= 0.7f; u.pop -= 15; } }
        };

        // ---- what the run has done to the numbers --------------------------------------------------

        public Upgrades Copy()
        {
            var c = (Upgrades)MemberwiseClone();
            c.damage = (float[])damage.Clone();
            c.reach = (float[])reach.Clone();
            return c;
        }

        public struct Stat { public string name, value; public bool changed, good; }

        static readonly string[] TypeName = { L.N("Rifle"), L.N("Assault"), L.N("Breacher"), L.N("Machine gunner"), L.N("Sniper"), L.N("Grenadier"), L.N("Flamethrower"), L.N("Medic"), L.N("Gun truck"), L.N("Helicopter") };

        // Each stat as a player reads it. up: higher is better.
        static string Pct(float v, bool up) { float d = (v - 1f) * 100f; return (d >= 0 ? "+" : "") + Mathf.RoundToInt(d) + "%"; }

        public List<Stat> Stats()
        {
            var r = new List<Stat>();
            void Add(string name, string value, bool changed, bool good) => r.Add(new Stat { name = name, value = value, changed = changed, good = good });
            void P(string name, float v, bool upGood) => Add(name, Pct(v, upGood), Mathf.Abs(v - 1f) > 0.001f, upGood ? v >= 1f : v <= 1f);
            // What every kind gets is one line, All damage; a kind is named only where it has more than that.
            float all = 1e9f;
            for (int t = 0; t < TypeName.Length; t++) all = Mathf.Min(all, damage[t]);
            if (Mathf.Abs(all - 1f) > 0.001f) P(L.T("All damage"), all, true);
            for (int t = 0; t < TypeName.Length; t++) if (Mathf.Abs(damage[t] - all) > 0.001f) P(L.F("{0} damage", L.T(TypeName[t])), damage[t], true);
            for (int t = 0; t < TypeName.Length; t++) P(L.F("{0} range", L.T(TypeName[t])), reach[t], true);
            P(L.T("Troop health"), health, true);
            P(L.T("Reload time"), reload, false);
            P(L.T("Move speed"), speed, true);
            P(L.T("Recruit cost"), cost, false);
            P(L.T("Supply from kills"), killPay, true);
            Add(L.T("Income"), L.F("+{0} /s", income.ToString("0.#")), income > 0, true);
            Add(L.T("Force limit"), (pop >= 0 ? "+" : "") + pop, pop != 0, pop >= 0);
            P(L.T("Damage to fortifications"), bags, false);
            P(L.T("Damage to doors"), door, false);
            P(L.T("Blast radius"), blast, true);
            P(L.T("Burn damage"), fire, true);
            Add(L.T("Healing out of combat"), L.F("{0} /s", regen.ToString("0")), regen > 0, true);
            Add(L.T("Rifle pierce"), "+" + riflePierce, riflePierce > 0, true);
            P(L.T("Nest and base guns"), guns, true);
            P(L.T("Roof troops damage"), roof, true);
            P(L.T("Air support cooldown"), strikeCd, false);
            P(L.T("Air support cost"), strikeCost, false);
            Add(L.T("Airstrike bombs"), strikes.ToString(), strikes != 8, strikes >= 8);
            Add(L.T("AC-130 on station"), L.F("{0} s", station.ToString("0")), Mathf.Abs(station - 40f) > 0.1f, station >= 40f);
            P(L.T("AC-130 cost"), spectreCost, false);
            P(L.T("AC-130 105 mm reload"), autoload, false);
            P(L.T("AC-130 40 mm shells"), bofors, true);
            P(L.T("AC-130 25 mm"), slug25, true);
            P(L.T("Wave size"), horde, false);
            if (slugs) Add(L.T("Dragon's Breath"), L.T("on"), true, true);
            if (tracers) Add(L.T("Raufoss Rounds"), L.T("on"), true, true);
            if (safe) Add(L.T("Danger Close"), L.T("on"), true, true);
            if (chain) Add(L.T("Chain Reaction"), L.T("on"), true, true);
            if (lastMan) Add(L.T("Last Stand"), L.T("on"), true, true);
            return r;
        }

        // What taking this card would change, as "name: now -> then".
        public List<string> Preview(Offer o)
        {
            var before = Stats();
            var c = Copy();
            o.take(c);
            var after = c.Stats();
            var lines = new List<string>();
            var was = new Dictionary<string, string>();
            foreach (var s in before) was[s.name] = s.value;
            foreach (var s in after)
            {
                was.TryGetValue(s.name, out string w);
                if (w != s.value) lines.Add(s.name + "   " + (w ?? (s.value.EndsWith("%") ? "+0%" : L.T("off"))) + "  >  " + s.value);
            }
            return lines;
        }

        public int Count(string name) { taken.TryGetValue(name, out int k); return k; }

        public List<Offer> Draw(int n, System.Random r, Game g = null)
        {
            var pool = new List<Offer>();
            var spare = new List<Offer>();
            foreach (var o in All)
                if ((!taken.TryGetValue(o.name, out int k) || k < o.max) && (o.when == null || o.when(this)))
                    (g == null || o.need == null || o.need(g) ? pool : spare).Add(o);
            // A card for men or a call the player has not got yet comes up only when too few others are left.
            while (pool.Count < n && spare.Count > 0)
            {
                int i = r.Range(0, spare.Count);
                pool.Add(spare[i]);
                spare.RemoveAt(i);
            }
            var pick = new List<Offer>();
            while (pick.Count < n && pool.Count > 0)
            {
                // Six in ten common, a quarter rare, the rest elites and bargains.
                float roll = r.Value();
                int rare = roll < 0.58f ? 0 : roll < 0.83f ? 1 : roll < 0.91f ? 2 : 3;
                var of = pool.FindAll(o => o.rare == rare);
                if (of.Count == 0) of = pool;
                int i = pool.IndexOf(of[r.Range(0, of.Count)]);
                pick.Add(pool[i]);
                pool.RemoveAt(i);
            }
            return pick;
        }

        public void Take(Offer o)
        {
            taken.TryGetValue(o.name, out int k);
            taken[o.name] = k + 1;
            list.Add(o.name);
            o.take(this);
        }
    }
}
