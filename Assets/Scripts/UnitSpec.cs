using UnityEngine;

namespace Horde
{
    public enum UnitType { Rifle, Assault, Breacher, Gunner, Sniper, Grenadier, Flamer, Medic, Humvee, Heli }

    // What each kind of unit is: one row of numbers per type, read by everything that needs them.
    public class UnitSpec
    {
        public string name, plural, text, weapon, stance, reload;
        public int squad, cost, magazine;
        public float hp, speed, range, damage, interval, reloadTime, spread, radius = 0.45f, muzzle, gunZ, blast, burn, heal;
        public int pierce, pellets;
        public Color tint;
        // Trained one man at a time: his price, how long he takes, and how much of the force limit he fills.
        public int price, force = 1;
        public float train;

        public static readonly UnitSpec[] All =
        {
            new UnitSpec { name = L.N("Rifle Squad"), plural = L.N("RIFLES"), squad = 4, cost = 120, hp = 100, speed = 4.4f, range = 25f, weapon = "ar15", stance = "kneel", reload = "kneel_reload", damage = 17f, interval = 0.13f, magazine = 24, reloadTime = 1.8f, spread = 0.12f, muzzle = 0.62f, gunZ = 0.16f, tint = new Color(1.45f, 1.36f, 1.2f), text = L.N("Four riflemen. They kneel to fire, and hit at a good distance. The backbone of any line.") },
            new UnitSpec { name = L.N("Assault Team"), plural = L.N("ASSAULT"), squad = 3, cost = 130, hp = 85, speed = 6.2f, range = 15f, weapon = "w_mp7", stance = "aim", reload = "reload", damage = 12f, interval = 0.07f, magazine = 36, reloadTime = 1.3f, spread = 0.2f, muzzle = 0.45f, tint = new Color(0.95f, 1.0f, 1.1f), text = L.N("Three runners with submachine guns. Fastest on foot and they fire on the move. Good for plugging gaps.") },
            new UnitSpec { name = L.N("Breachers"), plural = L.N("BREACHERS"), squad = 2, cost = 140, hp = 170, speed = 4.6f, range = 10f, weapon = "w_m3", stance = "aim", reload = "reload", damage = 42f, interval = 0.62f, magazine = 7, reloadTime = 2.2f, pellets = 1, muzzle = 0.83f, tint = new Color(0.85f, 0.8f, 0.72f), text = L.N("Two armoured men with shotguns. Every shell tears through everything close in front of them.") },
            new UnitSpec { name = L.N("Machine Gunner"), plural = L.N("GUNNERS"), squad = 1, cost = 150, hp = 130, speed = 3.4f, range = 29f, weapon = "w_ak", stance = "prone", reload = "prone_reload", damage = 24f, interval = 0.075f, magazine = 80, reloadTime = 3.6f, spread = 0.16f, pierce = 3, muzzle = 0.5f, tint = new Color(1.2f, 1.15f, 0.95f), text = L.N("Lies down and pours fire into the crowd. Rounds carry on through the body they hit. Long reload.") },
            new UnitSpec { name = L.N("Sniper Team"), plural = L.N("SNIPERS"), squad = 2, cost = 180, hp = 80, speed = 4.0f, range = 48f, weapon = "w_barrett", stance = "prone", reload = "prone_reload", damage = 220f, interval = 0.9f, magazine = 6, reloadTime = 3.2f, pierce = 5, muzzle = 1.1f, tint = new Color(0.9f, 0.98f, 0.78f), text = L.N("Two marksmen with heavy rifles. One round goes through six bodies. Put them in a building: right-click it.") },
            new UnitSpec { name = L.N("Grenadier"), plural = L.N("GRENADIERS"), squad = 1, cost = 110, hp = 100, speed = 4.2f, range = 30f, weapon = "w_m32", stance = "kneel", reload = "kneel_reload", damage = 170f, blast = 5f, interval = 0.55f, magazine = 6, reloadTime = 2.4f, muzzle = 0.45f, tint = new Color(1.1f, 0.98f, 0.8f), text = L.N("Six-shot launcher: lobs shells into the thickest of the crowd, over the heads of your own men. Throws a hand grenade while reloading.") },
            new UnitSpec { name = L.N("Flamethrower"), plural = L.N("FLAMERS"), squad = 1, cost = 140, hp = 190, speed = 3.9f, range = 10.5f, weapon = "", stance = "aim", reload = "reload", damage = 5f, burn = 2f, magazine = 70, reloadTime = 3.2f, interval = 0.1f, muzzle = 0.9f, tint = new Color(0.95f, 0.82f, 0.66f), pierce = 8, text = L.N("Short reach. Burns the nearest eight in front of it, and they keep burning. Seven seconds to a tank.") },
            new UnitSpec { name = L.N("Medic"), plural = L.N("MEDICS"), squad = 1, cost = 80, hp = 110, speed = 5.0f, range = 12f, weapon = "w_mp7", stance = "aim", reload = "reload", damage = 14f, interval = 0.1f, magazine = 30, reloadTime = 1.6f, spread = 0.25f, heal = 12f, muzzle = 0.45f, tint = new Color(1.5f, 1.5f, 1.55f), text = L.N("Heals the three worst hurt within nine metres, all at once. Keep one behind each line.") },
            new UnitSpec { name = L.N("Gun Truck"), plural = L.N("TRUCKS"), squad = 1, cost = 300, hp = 750, speed = 8.5f, range = 31f, weapon = "", magazine = 100, reloadTime = 2.5f, damage = 36f, interval = 0.075f, spread = 0.14f, pierce = 2, radius = 2f, tint = Color.white, text = L.N("Armoured, fast, with a roof gun. Runs down whatever is in front of it.") },
            new UnitSpec { name = L.N("Light Helicopter"), plural = L.N("HELIS"), squad = 1, cost = 350, hp = 900, speed = 26f, range = 26f, weapon = "", magazine = 150, reloadTime = 3f, damage = 30f, interval = 0.05f, spread = 0.2f, pierce = 1, blast = 1.3f, radius = 2.4f, tint = Color.white, text = L.N("Fly it anywhere like a truck: select, right-click. Two miniguns. Nothing on foot can touch it, except Mooners.") }
        };

        static readonly int[] ManPrice = { 35, 45, 75, 120, 95, 110, 130, 60, 280, 340 }, ManForce = { 1, 1, 1, 1, 1, 1, 1, 1, 2, 3 };
        static readonly float[] ManTime = { 9, 10, 14, 18, 18, 16, 18, 14, 30, 35 };

        static UnitSpec()
        {
            for (int i = 0; i < All.Length; i++) { All[i].price = ManPrice[i]; All[i].force = ManForce[i]; All[i].train = ManTime[i]; }
        }

        public static UnitSpec Of(UnitType t) { return All[(int)t]; }
        public static int Count { get { return All.Length; } }
    }
}
