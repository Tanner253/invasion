using UnityEngine;
using UnityEngine.UIElements;

namespace Horde
{
    // Feedback on what just happened: kill streaks, a step up of the multiplier and a lost building called out under the
    // top bar, and what the supply counter gained or spent. Only drawn: it reads the game and never writes it.
    public partial class Hud
    {
        VisualElement postWarning, hqTrail;
        float lastHp = 1f, damageHold;

        // The solid bar is exact. Leave a pale trace of a recent hit, then let it catch up.
        void UpdatePost(float hp, float dt)
        {
            if (hp < lastHp && shownHq <= lastHp) damageHold = 0.32f;
            if (hp > lastHp || Ui.Calm) { shownHq = hp; damageHold = 0f; }
            else if (damageHold > 0f) damageHold -= dt;
            else shownHq = Mathf.MoveTowards(shownHq, hp, dt * 0.55f);
            lastHp = hp;
            hqTrail.style.width = Length.Percent(100f * shownHq);
            hqFill.style.width = Length.Percent(100f * hp);
            hqFill.style.backgroundColor = hp <= 0.25f ? Red : hp <= 0.55f ? Amber : Green;
            bool alarm = game.PostHit && hp < 1f;
            hqText.EnableInClassList("hit", alarm);
            Ui.Show(postWarning, alarm && !game.Held);
            if (alarm)
                postWarning.style.opacity = Ui.Calm ? 0.65f : 0.72f + 0.22f * Mathf.Cos(Time.unscaledTime * 4f);
        }

        // ---- the callout -----------------------------------------------------------------------

        VisualElement callout;
        Label calloutTitle, calloutSub;
        float calloutLife, calloutAge;
        int calloutRank;
        const float CalloutHold = 1.5f, CalloutFade = 0.35f;

        void BuildJuice()
        {
            callout = Ui.Box(play, "callout");
            calloutTitle = Ui.Text(callout, "", "callout-title display sh");
            calloutSub = Ui.Text(callout, "", "callout-sub name sh");
            Ui.Show(callout, false);
            for (int i = 0; i < supplyPops.Length; i++)
            {
                supplyPops[i] = Ui.Text(play, "", "supply-pop num sh");
                Ui.Show(supplyPops[i], false);
            }
        }

        // Big words under the top bar for a moment. A callout of a lower rank does not cut off a higher one still fresh.
        // kick: a camera shake, 0 for none.
        public void Callout(string title, string sub, Color c, int rank, float kick = 0f)
        {
            if (Bench.Blind || root == null || callout == null || game.state != GameState.Playing) return;
            if (calloutLife > CalloutFade && rank < calloutRank) return;
            calloutRank = rank;
            calloutLife = CalloutHold;
            calloutAge = 0f;
            calloutTitle.text = title;
            calloutTitle.style.color = c;
            calloutSub.text = sub ?? "";
            Ui.Show(calloutSub, !string.IsNullOrEmpty(sub));
            Ui.Show(callout, true);
            if (kick > 0f) game.rig.Shake(kick, game.rig.transform.position);
        }

        void UpdateCallout(float dt)
        {
            if (calloutLife <= 0f) return;
            calloutLife -= dt;
            calloutAge += dt;
            // Hidden under a draft or the tech screen, and gone with the HUD.
            if (calloutLife <= 0f || game.Held) { calloutLife = 0f; Ui.Show(callout, false); return; }
            // Punches in large and settles, then fades; with Reduce motion and flashing it only fades.
            float k = Mathf.Clamp01(calloutAge / 0.22f);
            callout.style.scale = new Scale(Vector2.one * Mathf.LerpUnclamped(Ui.Calm ? 1f : 1.6f, 1f, Ease.OutBack(k)));
            callout.style.opacity = Mathf.Min(Mathf.Clamp01(calloutAge / 0.06f), Mathf.Clamp01(calloutLife / CalloutFade));
        }

        // ---- kill streaks ----------------------------------------------------------------------

        // How many kills inside the window (game seconds) make each step of a streak.
        static readonly int[] StreakAt = { 25, 60, 120, 250 };
        static readonly string[] StreakName = { L.N("KILLING SPREE"), L.N("RAMPAGE"), L.N("MASSACRE"), L.N("SCRAPYARD") };
        const float StreakWindow = 4f, StreakEvery = 0.1f;
        readonly float[] streakT = new float[64];
        readonly int[] streakK = new int[64];
        readonly float[] streakSaid = { -99f, -99f, -99f, -99f };
        int streakHead, streakN, streakTier = -1;
        float streakNext;

        void UpdateStreak()
        {
            int kills = game.horde.kills;
            float now = Time.time;
            // A new run (the count went back), or nothing to count: start again.
            if (streakN > 0 && kills < streakK[(streakHead + 63) % 64]) { streakN = 0; streakTier = -1; }
            if (!game.waveActive || game.Held || Intro.Running) { streakN = 0; streakTier = -1; return; }
            if (now >= streakNext)
            {
                streakNext = now + StreakEvery;
                streakT[streakHead] = now;
                streakK[streakHead] = kills;
                streakHead = (streakHead + 1) % 64;
                if (streakN < 64) streakN++;
            }
            int from = kills;
            for (int j = 0; j < streakN; j++)
            {
                int at = (streakHead - streakN + j + 128) % 64;
                if (now - streakT[at] <= StreakWindow) { from = streakK[at]; break; }
            }
            int n = kills - from, tier = -1;
            for (int t = StreakAt.Length - 1; t >= 0; t--) if (n >= StreakAt[t]) { tier = t; break; }
            if (tier > streakTier)
            {
                streakTier = tier;
                // The same step again so soon is not news.
                if (now - streakSaid[tier] < 12f) return;
                streakSaid[tier] = now;
                Callout(L.T(StreakName[tier]), L.P(n, "{0} KILL", "{0} KILLS"), tier >= 2 ? Red : Amber, 10 + tier, tier >= 1 ? 0.2f + 0.15f * tier : 0f);
                game.sfx.Ui(game.sfx.beep, 0.45f + 0.1f * tier, 0.85f + 0.18f * tier);
            }
            else if (n < StreakAt[0] / 2) streakTier = -1;
        }

        // ---- the supply counter ----------------------------------------------------------------

        readonly Label[] supplyPops = new Label[3];
        readonly float[] supplyPopLife = new float[3];
        const float SupplyPopLife = 1.3f;
        int supplySeen, supplyGain;
        float supplyGainT, supplyPulse, supplySeenAt = -99f;
        bool supplyPulseUp;

        // Gains of 20 or more (a bounty, a crate, survivors) and spends rise out of the counter as +N or -N. Kill pay
        // comes in ones and twos and is summed over a short moment, so a fast fight shows now and then, not always.
        void UpdateSupplyPops(float dt)
        {
            int s = game.supply;
            // Not looked at for a while (the title, the pause menu, a new run): what it says now is where it starts.
            if (Time.unscaledTime - supplySeenAt > 0.5f) { supplySeen = s; supplyGain = 0; supplyGainT = 0f; }
            supplySeenAt = Time.unscaledTime;
            int d = s - supplySeen;
            supplySeen = s;
            if (d != 0)
            {
                if (supplyGain != 0 && (d > 0) != (supplyGain > 0)) FlushSupply();
                supplyGain += d;
                if (supplyGainT <= 0f) supplyGainT = 0.35f;
            }
            if (supplyGainT > 0f && (supplyGainT -= dt) <= 0f) FlushSupply();
            for (int i = 0; i < supplyPops.Length; i++)
            {
                if (supplyPopLife[i] <= 0f) continue;
                supplyPopLife[i] -= dt;
                var p = supplyPops[i];
                if (supplyPopLife[i] <= 0f || Intro.Running) { supplyPopLife[i] = 0f; Ui.Show(p, false); continue; }
                float k = 1f - supplyPopLife[i] / SupplyPopLife;
                Rect at = supplyText.worldBound, layer = play.worldBound;
                p.style.left = at.xMin - layer.xMin;
                p.style.top = at.yMax - layer.yMin + 4f + 26f * k;
                p.style.opacity = k < 0.65f ? 1f : (1f - k) / 0.35f;
            }
            if (supplyPulse > 0f)
            {
                supplyPulse = Mathf.Max(0f, supplyPulse - dt);
                float k = supplyPulse / 0.4f;
                supplyText.style.scale = new Scale(Vector2.one * (1f + 0.18f * k));
                if (supplyPulse > 0f) supplyText.style.color = Color.Lerp(Bone, supplyPulseUp ? Green : Red, k);
                else supplyText.style.color = StyleKeyword.Null;
            }
        }

        void FlushSupply()
        {
            int g = supplyGain;
            supplyGain = 0;
            supplyGainT = 0f;
            if (Mathf.Abs(g) < 20 || Bench.Blind) return;
            int slot = 0;
            for (int i = 1; i < supplyPops.Length; i++) if (supplyPopLife[i] < supplyPopLife[slot]) slot = i;
            var p = supplyPops[slot];
            supplyPopLife[slot] = SupplyPopLife;
            p.text = (g > 0 ? "+" : "") + g.ToString("N0", L.Fmt);
            p.style.color = g > 0 ? Green : Red;
            Ui.Show(p, true);
            supplyPulse = 0.4f;
            supplyPulseUp = g > 0;
        }

        // ---- a building lost -------------------------------------------------------------------

        public void SiteLost(string name)
        {
            Callout(L.F("{0} LOST", L.Up(name)), null, Red, 30, 0.45f);
            if (!Bench.Blind && flash != null) StartCoroutine(Pulse(flash, Red, 0.16f, 0.35f));
        }

        // ---- the last of a wave ----------------------------------------------------------------

        // Once a wave is all on the field and only its last few are left, red pins on up to three groups of them, so
        // the tail of a wave is hunted instead of waited out. Pressing one goes there.
        readonly Vector3[] lastAt = new Vector3[3];
        readonly int[] lastN = new int[3];
        int lastGroups;
        float lastLook;

        int StragglerPins(int k)
        {
            int left = game.horde.awake;
            if (!game.waveActive || game.toSpawn > 0 || left <= 0 || left > Mathf.Max(20, Mathf.RoundToInt(game.WaveTotal * 0.08f))) { lastGroups = 0; return k; }
            if (Time.unscaledTime >= lastLook)
            {
                lastLook = Time.unscaledTime + 0.3f;
                lastGroups = game.horde.Groups(lastAt, lastN, 24f);
            }
            for (int i = 0; i < lastGroups; i++) k = PinAt(k, lastAt[i], L.F("LAST {0}", lastN[i]), Red, 5, lastAt[i]);
            return k;
        }

        // Where an element of the HUD is, in the units the marks are placed in.
        Rect Covered(VisualElement e)
        {
            Rect r = e.worldBound, l = markLayer.worldBound;
            if (float.IsNaN(r.width) || float.IsNaN(l.x)) return Rect.zero;
            return new Rect(r.x - l.x, r.y - l.y, r.width, r.height);
        }

        // ---- the panel with nothing picked ----------------------------------------------------

        int taught = -1;

        // Until the player has been taught (wave 2 seen once), how picking works; after that, what can be done now.
        string IdleWords(int idleN)
        {
            if (taught < 0) taught = PlayerPrefs.GetInt("coached", 0);
            if (coached) taught = 1;
            if (Ui.Touch) return L.T("Tap a soldier to pick his squad, or a kind of troop below.\nTap a building, wall or gun to see what can be done with it.");
            if (taught == 0) return L.T("Click a soldier to pick his squad, or a kind of troop below.\nClick a building, wall or gun to see what can be done with it.");
            string a = idleN > 0 ? L.F("{0} idle: C picks them and takes you there. F picks everyone.", idleN) : L.T("Nobody idle. F picks everyone; Shift+1 to 9 keeps those picked as a group.");
            string b = !game.waveActive && game.waveTimer > 1.5f ? L.T("Space calls the next wave now: supply for every second skipped.") : L.T("Click a building, wall or gun to see what can be done with it.");
            return a + "\n" + b;
        }

        // ---- the multiplier --------------------------------------------------------------------

        void MultCallout(bool up)
        {
            if (!up || game.mult < 2) return;
            Callout(L.F("MULTIPLIER x{0}", game.mult), L.T("Every kill scores more"), Green, 5 + game.mult);
        }
    }
}
