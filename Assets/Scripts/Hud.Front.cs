using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Horde
{
    // ---- the title's front: the street alive behind it, PLAY first, the daily prize on RANKED --------
    //
    // Behind the choices the city is not a still: a crowd stands in its streets and shambles in on the post, where the
    // men at the cordon keep firing into it (tracers, flashes and the odd blast, all pictures). PLAY is the big one,
    // with a glint running across it now and then. RANKED carries the day's prize and the time left to the reset at
    // 00:00 UTC, read from this machine's clock; held or pointed at, it shows how the prize is split. Drawn only: the
    // crowd is put down through the horde's own Spawn before any run and cleared by the run's start (Game.Canon), as
    // the browser's warm-up crowd is; nothing here is read by the fight.
    public partial class Hud
    {
        // Set by BuildTitle: which choices are RANKED and LEADERBOARD (-1 without the page's screens).
        int rankedItem = -1, boardItem = -1;
        Label playSub, prizeTime;
        // The TOP 10 badge beside RANKED: put away while a page is open, which would cover half of it.
        VisualElement prizeBadge;
        VisualElement prizeTable, glint;
        float glintT = 1.2f, frontFireT, frontBlastT = 6f, prizeTick;
        bool crowdDown, prizeHover, prizeHeld;
        readonly System.Random fDice = new System.Random(4407);

        // INVASION pays no prizes yet: RANKED shows the daily board and its reset only. True brings back SWARMED's split
        // (and the server needs HORDE_REWARDS to match).
        static readonly bool Prizes = false;

        // The day's split, first to tenth (SOL).
        static readonly string[] PrizeRows = { "0.8", "0.5", "0.35", "0.2", "0.15" };

        void BuildFront()
        {
            if (titleMenu == null || titleMenu.items.Count == 0) return;
            // PLAY: the big one, a line on what it is, and the glint.
            var play = titleMenu.items[0];
            play.AddToClassList("t-play");
            playSub = Ui.Text(play, "", "t-play-sub name");
            playSub.pickingMode = PickingMode.Ignore;
            glint = Ui.Box(play, "t-glint");
            glint.style.backgroundImage = Glint();
            glint.pickingMode = PickingMode.Ignore;

            // A hazard stripe under the name.
            if (tLogo != null)
            {
                var stripe = Ui.Box(null, "t-stripe");
                stripe.style.backgroundImage = Stripes();
                stripe.style.backgroundRepeat = new BackgroundRepeat(Repeat.Repeat, Repeat.NoRepeat);
                stripe.style.backgroundSize = new BackgroundSize(new Length(24), new Length(100, LengthUnit.Percent));
                stripe.pickingMode = PickingMode.Ignore;
                titleMenu.list.Insert(titleMenu.list.IndexOf(tLogo) + 1, stripe);
            }

            if (rankedItem >= 0 && rankedItem < titleMenu.items.Count)
            {
                var r = titleMenu.items[rankedItem];
                r.AddToClassList("t-ranked");
                var badge = prizeBadge = Ui.Box(r, "t-prize");
                badge.pickingMode = PickingMode.Ignore;
                var tagL = Ui.Text(badge, Prizes ? L.T("TOP 10 DAILY") + "  ·  2.5 SOL" : L.T("TOP 10 DAILY"), "t-prize-tag name");
                Ui.Fit(tagL, 9f);
                prizeTime = Ui.Text(badge, "", "t-prize-time num");
                // How it is split: shown while RANKED is pointed at or held.
                if (Prizes)
                {
                    prizeTable = Ui.Plate(badge, "t-prize-table");
                    prizeTable.pickingMode = PickingMode.Ignore;
                    Ui.Text(prizeTable, L.T("DAILY PRIZES"), "t-prize-head name amber");
                    for (int i = 0; i < PrizeRows.Length; i++) PrizeRow(prizeTable, "#" + (i + 1), PrizeRows[i] + " SOL");
                    PrizeRow(prizeTable, "#6–10", L.F("{0} SOL each", "0.1"));
                    Ui.Text(prizeTable, L.T("The board resets at 00:00 UTC."), "t-prize-foot dim");
                    Ui.Show(prizeTable, false);
                    var was = r.hover;
                    r.hover = on => { was?.Invoke(on); prizeHover = on && !Ui.Touch; };
                    // A finger held on RANKED shows the split instead of opening it.
                    r.hold = on => { prizeHeld = on; };
                }
            }
            if (boardItem >= 0 && boardItem < titleMenu.items.Count)
            {
                var b = titleMenu.items[boardItem];
                var t = Ui.Text(b, L.T("LIVE"), "t-board-tag name");
                t.pickingMode = PickingMode.Ignore;
                // A long name (LEADERBOARD in Russian on a phone) runs under the tag: then the tag steps aside.
                EventCallback<GeometryChangedEvent> fit = e =>
                {
                    if (b.label == null || b.label.parent != b) return;
                    var size = b.label.MeasureTextSize(b.label.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                    bool clear = b.label.layout.x + size.x + 6f < t.layout.x;
                    t.style.visibility = clear ? Visibility.Visible : Visibility.Hidden;
                };
                b.RegisterCallback(fit);
                t.RegisterCallback(fit);
            }
            UpdatePrize(true);
        }

        static void PrizeRow(VisualElement parent, string place, string amount)
        {
            var row = Ui.Box(parent, "t-prize-row");
            Ui.Text(row, place, "t-prize-place num");
            Ui.Text(row, amount, "t-prize-sol num");
        }

        // Every frame the title is up and the entry is over (Hud.Title).
        void UpdateFront(float dt)
        {
            UpdatePrize(false);
            if (playSub != null) Ui.Set(playSub, Meta.BestWave > 0 ? L.F("BEST: WAVE {0}", Meta.BestWave) : L.T("START HERE"));
            if (prizeTable != null) Ui.Show(prizeTable, (prizeHover || prizeHeld) && !entryOn);
            if (prizeBadge != null) prizeBadge.style.visibility = titleMenu.open >= 0 ? Visibility.Hidden : Visibility.Visible;
            // The glint: across PLAY every few seconds.
            if (glint != null && !entryOn)
            {
                glintT -= dt;
                if (glintT < -0.6f) glintT = 3.4f;
                float k = Mathf.Clamp01(-glintT / 0.6f);
                float w = titleMenu.items[0].layout.width;
                // Inside the plate's edges, fading in and out at its ends.
                if (!float.IsNaN(w)) glint.style.translate = new Translate(Mathf.Lerp(6f, w - 66f, Ease.OutCubic(k)), 0);
                glint.style.opacity = glintT <= 0f ? Mathf.Sin(k * Mathf.PI) : 0f;
            }
            FrontCrowd();
            FrontFire(dt);
        }

        // The time to the next 00:00 UTC, by the second.
        void UpdatePrize(bool now)
        {
            if (prizeTime == null) return;
            if (!now && (prizeTick -= Time.unscaledDeltaTime) > 0f) return;
            prizeTick = 0.25f;
            var utc = DateTime.UtcNow;
            var left = utc.Date.AddDays(1) - utc;
            string clock = ((int)left.TotalHours).ToString("00") + ":" + left.Minutes.ToString("00") + ":" + left.Seconds.ToString("00");
            Ui.Set(prizeTime, L.F("resets in {0}", clock));
        }

        // ---- the crowd ---------------------------------------------------------------------------

        // Put down once, after the browser's warm-up (which empties the horde) and only on a plain title.
        void FrontCrowd()
        {
            if (crowdDown || WebWarm.Busy || game.mode != Mode.Solo || Bench.On || game.state != GameState.Title || game.hq == null) return;
            crowdDown = true;
            if (game.horde.count > 0) return;
            var grid = game.grid;
            Vector3 post = game.hq.pos;
            int placed = 0;
            for (int tries = 0; tries < 2400 && placed < 300; tries++)
            {
                float ang = (float)fDice.NextDouble() * Mathf.PI * 2f, rr = 40f + (float)fDice.NextDouble() * 80f;
                float x = post.x + Mathf.Cos(ang) * rr, z = post.z + Mathf.Sin(ang) * rr;
                if (!grid.WalkableWorld(x, z) || !ClearLine(grid, x, z, post, 24f)) continue;
                // Mostly shamblers, a few that run.
                bool run = fDice.NextDouble() < 0.12;
                if (!game.horde.Spawn(x, z, 100f, run ? 2.6f : 1.1f)) break;
                placed++;
            }
            game.horde.parade = placed > 0;
        }

        // Nothing solid on the straight walk in from (x, z) to `stop` metres short of the post.
        static bool ClearLine(MapGrid g, float x, float z, Vector3 post, float stop)
        {
            float dx = post.x - x, dz = post.z - z, d = Mathf.Sqrt(dx * dx + dz * dz);
            if (d <= stop) return false;
            int n = Mathf.CeilToInt((d - stop) / 1.5f);
            for (int k = 1; k <= n; k++)
            {
                float t = k * 1.5f / d;
                if (!g.WalkableWorld(x + dx * t, z + dz * t)) return false;
            }
            return true;
        }

        // The men at the post fire into the crowd: a burst every moment, a blast now and then.
        void FrontFire(float dt)
        {
            if (!crowdDown || entryOn || game.fx == null || game.units.Count == 0 || game.horde.count == 0) return;
            if ((frontFireT -= dt) <= 0f)
            {
                frontFireT = 0.09f + (float)fDice.NextDouble() * 0.22f;
                var u = game.units[fDice.Next(0, game.units.Count)];
                if (u != null && !u.dead)
                {
                    // A body in sight, within a rifle's reach of the post.
                    for (int tries = 0; tries < 6; tries++)
                    {
                        if (!game.horde.ShownAt(fDice.Next(0, game.horde.count), out Vector3 at)) continue;
                        Vector3 from = u.transform.position + Vector3.up * 1.3f;
                        if ((at - from).sqrMagnitude > 85f * 85f) continue;
                        Vector3 to = at + new Vector3(0f, 1.1f + (float)fDice.NextDouble() * 0.5f, 0f);
                        game.fx.Muzzle(from, 0.6f, (to - from).normalized);
                        game.fx.Tracer(from, to);
                        if (fDice.NextDouble() < 0.35) game.fx.Blood(to);
                        break;
                    }
                }
            }
            if ((frontBlastT -= dt) <= 0f)
            {
                frontBlastT = 8f + (float)fDice.NextDouble() * 7f;
                if (game.horde.ShownAt(fDice.Next(0, game.horde.count), out Vector3 at))
                {
                    game.fx.Flame(at, 1.2f);
                    game.fx.Smoke(at + Vector3.up * 1.5f, 4f, 7f);
                    game.fx.Spark(at + Vector3.up);
                }
            }
        }

        // ---- textures ----------------------------------------------------------------------------

        static Texture2D glintTex, stripeTex;

        static Texture2D Glint()
        {
            if (glintTex != null) return glintTex;
            var t = new Texture2D(32, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int x = 0; x < 32; x++) t.SetPixel(x, 0, new Color(1f, 0.95f, 0.8f, Mathf.Sin(x / 31f * Mathf.PI) * 0.45f));
            t.Apply();
            return glintTex = t;
        }

        // Amber and black at forty-five degrees, one tile of 24 by 8.
        static Texture2D Stripes()
        {
            if (stripeTex != null) return stripeTex;
            const int w = 24, h = 8;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat };
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    t.SetPixel(x, y, ((x + y) / 6) % 2 == 0 ? new Color(0.9f, 0f, 0.086f, 0.95f) : new Color(0.03f, 0.01f, 0.01f, 0.9f));
            t.Apply();
            return stripeTex = t;
        }
    }
}
