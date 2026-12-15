using UnityEngine;

namespace Horde
{
    // INVASION: the machines' voices, made here or cut from Zona's metal recordings (CREDITS.md). They take the
    // places SWARMED's throats had: groans (servos and stepping metal under the crowd), attacks (steel striking),
    // deaths (a power-down and a crash of parts), alerts (a scanner chirp), the Uplink's broadcast (a data screech)
    // and the lasers. Everything synthesised is baked once at start from fixed seeds.
    public partial class Sfx
    {
        AudioClip laser, laserHeavy, uplink;
        AudioClip[] clanks, lasers, beams, pings;
        float lastPing;
        float lastLaser;

        void InitMachines()
        {
            laser = Bake("laser", Zap(0.22f, 2400f, 380f, 0.35f));
            laserHeavy = Bake("laser_heavy", Zap(0.5f, 1300f, 110f, 0.8f));
            uplink = Bake("uplink", Screech(1.1f));
            var servos = new[] { Bake("servo0", Servo(0.7f, 310f, 620f)), Bake("servo1", Servo(0.9f, 220f, 480f)), Bake("servo2", Servo(0.55f, 420f, 760f)), Bake("servo3", Servo(1.2f, 140f, 300f)) };
            var downs = new[] { Bake("down0", PowerDown(0.8f, 520f)), Bake("down1", PowerDown(1.0f, 380f)), Bake("down2", PowerDown(0.6f, 700f)) };
            var chirps = new[] { Bake("scan0", Scan(0.45f, 1600f)), Bake("scan1", Scan(0.6f, 1150f)) };
            var steps = LoadSet(new[] { "m_step", "m_step_2", "m_step_3", "m_step_4", "m_step_5", "m_creak", "r_step", "r_step_2" }, null);
            // Recorded for INVASION (CREDITS.md): bolts, beams, hydraulics, a servo, armour taking a round, a wreck.
            lasers = LoadSet(new[] { "r_laser", "r_laser_2", "r_laser_3" }, null);
            beams = LoadSet(new[] { "r_beam", "r_beam_2" }, null);
            pings = LoadSet(new[] { "r_ping" }, null);
            var joints = LoadSet(new[] { "r_hydraulic", "r_hydraulic_2", "r_servo" }, null);
            var wreck = Load("r_wreck", null);
            clanks = LoadSet(new[] { "m_hit", "m_hit_2", "m_hit_3", "m_hit_4", "m_hit_5", "m_hit_6" }, null);
            var crash = Load("m_break", null);
            // Under the crowd: servos and metal feet, never a throat.
            groans = Join(Join(servos, steps), joints);
            attacks = clanks ?? servos;
            dies = crash != null ? Join(downs, new[] { crash }) : downs;
            if (wreck != null) dies = Join(dies, new[] { wreck, wreck });
            alerts = chirps;
            death = downs[0];
            Kin(Throats, groans); Kin(Throats, dies); Kin(Throats, attacks);
            Kin(Guns, laser, laserHeavy);
            Kin(Guns, lasers); Kin(Guns, beams);
            Kin(Hits, pings);
        }

        static AudioClip[] Join(AudioClip[] a, AudioClip[] b)
        {
            if (b == null || b.Length == 0) return a;
            var r = new AudioClip[a.Length + b.Length];
            a.CopyTo(r, 0);
            b.CopyTo(r, a.Length);
            return r;
        }

        // A laser bolt where it is fired: a falling chirp with a buzz in it. A burst of them is thinned out.
        public void Laser(Vector3 pos, bool heavy)
        {
            if (Bench.Running) return;
            float now = Time.unscaledTime;
            if (!heavy && now - lastLaser < 0.05f) return;
            if (!heavy) lastLaser = now;
            AudioClip c = heavy ? (beams != null ? beams[Random.Range(0, beams.Length)] : laserHeavy)
                                : (lasers != null ? lasers[Random.Range(0, lasers.Length)] : laser);
            Play(c, pos, heavy ? 0.55f : 0.3f, Random.Range(0.9f, 1.12f));
        }

        // A round striking a machine: now and then a ring of steel over the tick.
        bool Ping(Vector3 pos)
        {
            if (pings == null || Time.unscaledTime - lastPing < 0.18f) return false;
            lastPing = Time.unscaledTime;
            Play(pings[Random.Range(0, pings.Length)], pos, 0.16f, Random.Range(0.8f, 1.25f));
            return true;
        }

        // The Uplink's overclock broadcast (was the screamer's scream).
        void Broadcast(Vector3 at)
        {
            Play(uplink, at, 0.55f, Random.Range(0.92f, 1.08f));
        }

        // A frequency sweep from hi down to lo, ring-modulated and with a little noise, fast attack, quick tail.
        float[] Zap(float dur, float hi, float lo, float grit)
        {
            var d = new float[(int)(dur * Rate)];
            float ph = 0, ph2 = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / dur;
                float f = Mathf.Lerp(hi, lo, Mathf.Pow(k, 0.45f));
                ph += f / Rate;
                ph2 += f * 0.503f / Rate;
                float env = Mathf.Clamp01(t / 0.004f) * Mathf.Pow(1f - k, 2.2f);
                float sq = Mathf.Sign(Mathf.Sin(ph * 6.2832f)) * 0.45f + Mathf.Sin(ph * 6.2832f) * 0.55f;
                float ring = Mathf.Sin(ph2 * 6.2832f);
                d[i] = (sq * (0.7f + 0.3f * ring) + White() * grit * (1f - k)) * env;
            }
            return d;
        }

        // A servo: a whine that rises and settles, with a gear buzz under it and a click at each end.
        float[] Servo(float dur, float f0, float f1)
        {
            var d = new float[(int)(dur * Rate)];
            float ph = 0, lp = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / dur;
                float f = Mathf.Lerp(f0, f1, Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, k * 1.6f))) * (1f + 0.02f * Mathf.Sin(t * 37f));
                ph += f / Rate;
                float env = Mathf.Clamp01(k / 0.08f) * Mathf.Clamp01((1f - k) / 0.25f);
                float tone = Mathf.Sin(ph * 6.2832f) * 0.5f + Mathf.Sin(ph * 2f * 6.2832f) * 0.25f + Mathf.Sin(ph * 3f * 6.2832f) * 0.12f;
                float gear = Mathf.Sign(Mathf.Sin(ph * 0.25f * 6.2832f)) * 0.12f;
                lp += (White() - lp) * 0.2f;
                float click = (t < 0.012f ? 1f - t / 0.012f : 0f) + (k > 0.97f ? (k - 0.97f) / 0.03f : 0f);
                d[i] = (tone + gear + lp * 0.15f) * env * 0.8f + White() * click * 0.6f;
            }
            return d;
        }

        // Powering down: a tone that falls away and stutters out, over a burst of crackle.
        float[] PowerDown(float dur, float f0)
        {
            var d = new float[(int)(dur * Rate)];
            float ph = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / dur;
                float f = f0 * Mathf.Pow(0.12f, k);
                ph += f / Rate;
                float stutter = Mathf.Sin(t * Mathf.Lerp(18f, 60f, k) * 6.2832f) > -0.3f ? 1f : 0.2f;
                float env = Mathf.Clamp01(t / 0.01f) * (1f - k);
                float crackle = Random01() < 0.02f * (1f - k) ? White() : 0f;
                d[i] = (Mathf.Sin(ph * 6.2832f) * 0.6f + Mathf.Sign(Mathf.Sin(ph * 6.2832f)) * 0.2f) * env * stutter + crackle * 0.8f;
            }
            return d;
        }

        // A scanner chirp: three quick rising blips.
        float[] Scan(float dur, float f0)
        {
            var d = new float[(int)(dur * Rate)];
            float ph = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / dur;
                float blip = (k * 3f) % 1f;
                float f = f0 * (1f + blip * 0.6f) * (1f + Mathf.Floor(k * 3f) * 0.12f);
                ph += f / Rate;
                float env = Mathf.Clamp01(blip / 0.05f) * Mathf.Clamp01((0.7f - blip) / 0.2f);
                d[i] = Mathf.Sin(ph * 6.2832f) * env * 0.8f;
            }
            return d;
        }

        // Data screaming down a line: stepped random tones over a sweeping buzz.
        float[] Screech(float dur)
        {
            var d = new float[(int)(dur * Rate)];
            float ph = 0, ph2 = 0, f = 900f, hold = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / dur;
                hold -= 1f / Rate;
                if (hold <= 0) { hold = 0.025f + Random01() * 0.03f; f = 500f + Random01() * 2600f; }
                ph += f / Rate;
                ph2 += Mathf.Lerp(80f, 260f, k) / Rate;
                float env = Mathf.Clamp01(t / 0.03f) * Mathf.Clamp01((1f - k) / 0.3f);
                d[i] = (Mathf.Sign(Mathf.Sin(ph * 6.2832f)) * 0.35f + Mathf.Sin(ph2 * 6.2832f) * 0.4f + White() * 0.1f) * env;
            }
            return d;
        }

        float Random01() { return (float)rnd.NextDouble(); }
    }
}
