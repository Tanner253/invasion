using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.InputSystem;

namespace Horde
{
    // RTS camera: this transform is the point on the ground being looked at. A Cinemachine camera
    // follows it from a fixed angle; zoom changes the follow distance, shake goes through Impulse.
    public class CameraRig : MonoBehaviour
    {
        public float yaw = 8f, pitch = 56f;
        public bool street;
        float pitchTarget = 56f, savedDistance = 80f, fov = 30f;
        Transform vcamT;
        public float distance = 75f, minDistance = 24f, maxDistance = 240f;
        public bool inputEnabled;
        // The title screen's slow shot over the city (TitleShot). Turned off when a run starts: the view is put back
        // to the run's own angle at once, a cut rather than a swing.
        public bool drift
        {
            get { return drifting; }
            set
            {
                if (drifting && !value) EndTitleShot();
                drifting = value;
            }
        }
        bool drifting;

        Game game;
        CinemachineCamera vcam;
        CinemachineFollow follow;
        CinemachineImpulseSource impulse;
        float targetDistance;
        Vector3 savedCentre, wheelOffset;
        float savedYaw;
        float CloseUp => street ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(13f, 3f, distance)) : 0f;
        bool dragging;
        Vector3 dragAnchor;

        public float Zoom01 { get { return Mathf.InverseLerp(minDistance, maxDistance, distance); } }
        // The way the view faces at the start of a run, which the compass calls north.
        public const float NorthYaw = 8f;
        float yawTo = float.NaN;
        Vector3 glideFrom, glideTo;
        float glide = 1f, glideTime = 0.2f;

        // Turns the view back to how it faced at the start.
        public void North() { yawTo = NorthYaw; }

        // Slides the view by this much over a moment, so a card does not cover what it is about.
        public void GlideBy(Vector3 d, float time)
        {
            wheelOffset = Vector3.zero;
            glideFrom = transform.position;
            glideTo = transform.position + new Vector3(d.x, 0, d.z);
            // Held to the map like every other move: the glide runs after the clamp and would carry the view past it.
            float lim = MapGrid.Half - 6f;
            glideTo.x = Mathf.Clamp(glideTo.x, -lim, lim);
            glideTo.z = Mathf.Clamp(glideTo.z, -lim, lim);
            glide = 0;
            glideTime = Mathf.Max(0.01f, time);
        }

        // A finger held near the edge of the screen while it draws pushes the view that way.
        public void Push(Vector2 dir, float dt)
        {
            if (!inputEnabled) return;
            Vector3 d = Quaternion.Euler(0, yaw, 0) * new Vector3(dir.x, 0, dir.y);
            transform.position += d * (distance * 0.9f + 14f) * dt;
        }

        public void Init(Game g, Camera cam)
        {
            game = g;
            targetDistance = distance;
            if (cam.GetComponent<CinemachineBrain>() == null) cam.gameObject.AddComponent<CinemachineBrain>();
            cam.nearClipPlane = 2f;
            cam.farClipPlane = 1400f;

            var go = new GameObject("RTS Camera");
            go.transform.rotation = Quaternion.Euler(pitch, yaw, 0);
            vcamT = go.transform;
            vcam = go.AddComponent<CinemachineCamera>();
            vcam.Follow = transform;
            var lens = vcam.Lens;
            lens.FieldOfView = 30f;
            lens.NearClipPlane = 2f;
            lens.FarClipPlane = 1400f;
            vcam.Lens = lens;
            follow = go.AddComponent<CinemachineFollow>();
            follow.TrackerSettings.BindingMode = Unity.Cinemachine.TargetTracking.BindingMode.WorldSpace;
            follow.TrackerSettings.PositionDamping = new Vector3(0.12f, 0.12f, 0.12f);
            follow.FollowOffset = Offset();
            go.AddComponent<CinemachineImpulseListener>();

            impulse = gameObject.AddComponent<CinemachineImpulseSource>();
            impulse.ImpulseDefinition.ImpulseType = CinemachineImpulseDefinition.ImpulseTypes.Uniform;
            impulse.ImpulseDefinition.ImpulseShape = CinemachineImpulseDefinition.ImpulseShapes.Explosion;
            impulse.ImpulseDefinition.ImpulseDuration = 0.4f;
        }

        Vector3 Offset()
        {
            // At eye level, keep the torso in frame rather than aiming down at the feet.
            return Quaternion.Euler(pitch, yaw, 0) * new Vector3(0, 0, -distance) + Vector3.up * (1.12f * CloseUp);
        }

        public void Focus(Vector3 p, float dist)
        {
            MoveTo(p);
            targetDistance = dist;
        }

        public void Home()
        {
            if (street) ToggleStreet();
            Focus(game.hq.pos + Vector3.forward*4f, Ui.Compact ? 72f : 118f);
        }

        // Keep the same point of interest when dropping to street level. Returning
        // restores the entire tactical view, including the angle and zoom.
        public void ToggleStreet()
        {
            street = !street;
            wheelOffset = Vector3.zero;
            glide = 1f;
            yawTo = float.NaN;
            if (street)
            {
                savedCentre = transform.position;
                savedYaw = yaw;
                savedDistance = targetDistance;
                pitchTarget = 17f;
                minDistance = 2.5f;
                targetDistance = 19f;
            }
            else
            {
                pitchTarget = 56f;
                minDistance = 24f;
                targetDistance = Mathf.Clamp(savedDistance, minDistance, maxDistance);
                yaw = savedYaw;
                MoveTo(savedCentre);
            }
        }

        // On the tactical plane the ray offset scales linearly with distance.
        // Keep the cursor or pinch centre on its original patch of ground.
        Vector3 AnchorOffset(Vector2 pixel)
        {
            if (street || !game.GroundPoint(pixel, out var ground) || !Game.OnMap(ground)) return Vector3.zero;
            Vector3 centre = game.cam.transform.position - Offset();
            Vector3 offset = ground-centre;
            offset.y = 0;
            return Vector3.ClampMagnitude(offset, distance);
        }

        public void ZoomBy(float k, Vector2 centre)
        {
            float next = Mathf.Clamp(distance * k, minDistance, street ? 80f : maxDistance);
            transform.position += AnchorOffset(centre) * (1f-next/distance);
            glide = 1f;
            wheelOffset = Vector3.zero;
            targetDistance = distance = next;
        }

        public void TurnBy(float degrees) { yaw -= degrees; yawTo = float.NaN; }
        public void PanBy(Vector2 from, Vector2 to)
        {
            if (!inputEnabled || !game.GroundPoint(from, out Vector3 a) || !game.GroundPoint(to, out Vector3 b) || !Near(a) || !Near(b)) return;
            Vector3 d = Vector3.ClampMagnitude(a - b, distance * PanStep);
            transform.position += new Vector3(d.x, 0, d.z);
        }

        // Near the horizon a few pixels are tens of metres of ground, so a drag there would fling the view across the
        // city: ground far out is not taken hold of, and a frame moves the view by at most a quarter of its distance.
        const float PanStep = 0.25f;
        bool Near(Vector3 p)
        {
            Vector3 d = p - transform.position;
            d.y = 0;
            return d.magnitude < distance * 8f;
        }

        public void MoveTo(Vector3 p)
        {
            glide = 1f;
            wheelOffset = Vector3.zero;
            transform.position = new Vector3(p.x, 0, p.z);
        }

        public void Shake(float force, Vector3 at)
        {
            // Reduce motion and flashing: a nudge where there was a jolt.
            if (Ui.Calm) force *= 0.2f;
            float d = Vector3.Distance(at, transform.position);
            float k = Mathf.Clamp01(1f - d / (90f + distance));
            if (k <= 0.01f) return;
            impulse.GenerateImpulse(Random.onUnitSphere * force * k * distance * 0.022f);
        }

        void Update()
        {
            if (game == null) return;
            float dt = Time.unscaledDeltaTime;
            if (drifting) TitleShot(dt);
            else if (inputEnabled && !Game.Covered)
            {
                var k = Keyboard.current;
                var m = Mouse.current;
                Vector2 move = Vector2.zero;
                if (k != null)
                {
                    if (k.wKey.isPressed || k.upArrowKey.isPressed) move.y += 1;
                    if (k.sKey.isPressed || k.downArrowKey.isPressed) move.y -= 1;
                    if (k.dKey.isPressed || k.rightArrowKey.isPressed) move.x += 1;
                    if (k.aKey.isPressed || k.leftArrowKey.isPressed) move.x -= 1;
                    if (k.qKey.isPressed || k.eKey.isPressed) yawTo = float.NaN;
                    if (k.qKey.isPressed) yaw -= 80f * dt;
                    if (k.eKey.isPressed) yaw += 80f * dt;
                }
                if (m != null && !Ui.Touch)
                {
                    Vector2 mp = m.position.ReadValue();
                    bool inside = mp.x >= 0 && mp.y >= 0 && mp.x <= Screen.width && mp.y <= Screen.height;
                    if (Screen.fullScreen && inside)
                    {
                        if (mp.x < 6) move.x -= 1;
                        if (mp.x > Screen.width - 6) move.x += 1;
                        if (mp.y < 6) move.y -= 1;
                        if (mp.y > Screen.height - 6) move.y += 1;
                    }
                    float scroll = m.scroll.ReadValue().y;
                    if (Mathf.Abs(scroll) > 0.01f && inside && !game.hud.PointerOverUi())
                    {
                        glide = 1f;
                        wheelOffset = AnchorOffset(mp) / distance;
                        targetDistance = Mathf.Clamp(targetDistance * (scroll > 0 ? 0.86f : 1.16f), minDistance, street ? 80f : maxDistance);
                    }

                    // Middle mouse: grab the ground and drag it.
                    if (m.middleButton.wasPressedThisFrame && game.GroundPoint(mp, out dragAnchor) && Near(dragAnchor)) dragging = true;
                    if (!m.middleButton.isPressed) dragging = false;
                    if (dragging && game.GroundPoint(mp, out Vector3 now) && Near(now))
                        transform.position += Vector3.ClampMagnitude(dragAnchor - now, distance * PanStep);
                }
                if (move != Vector2.zero)
                {
                    Quaternion q = Quaternion.Euler(0, yaw, 0);
                    Vector3 dir = q * new Vector3(move.x, 0, move.y).normalized;
                    transform.position += dir * (distance * 0.9f + 14f) * dt;
                }
                if (dragging || move != Vector2.zero)
                {
                    glide = 1f;
                    wheelOffset = Vector3.zero;
                }
                float next = Mathf.Lerp(distance, targetDistance, 1f - Mathf.Exp(-9f * dt));
                transform.position += wheelOffset * (distance - next);
                Vector3 p = transform.position;
                float lim = MapGrid.Half - 6f;
                transform.position = new Vector3(Mathf.Clamp(p.x, -lim, lim), 0, Mathf.Clamp(p.z, -lim, lim));
            }
            if (glide < 1f)
            {
                glide = Mathf.Min(1f, glide + dt / glideTime);
                float k = 1f - (1f - glide) * (1f - glide);
                transform.position = Vector3.Lerp(glideFrom, glideTo, k);
            }
            if (!float.IsNaN(yawTo))
            {
                yaw = Mathf.MoveTowardsAngle(yaw, yawTo, Mathf.Max(60f, Mathf.Abs(Mathf.DeltaAngle(yaw, yawTo)) * 6f) * dt);
                if (Mathf.Abs(Mathf.DeltaAngle(yaw, yawTo)) < 0.05f) { yaw = yawTo; yawTo = float.NaN; }
            }
            distance = Mathf.Lerp(distance, targetDistance, 1f - Mathf.Exp(-9f * dt));
            pitch = Mathf.Lerp(pitch, pitchTarget - CloseUp*12f, 1f - Mathf.Exp(-6f * dt));
            fov = Mathf.Lerp(fov, street ? 46f - CloseUp*11f : 30f, 1f - Mathf.Exp(-6f * dt));
            vcamT.rotation = Quaternion.Euler(pitch, yaw, 0);
            var lens = vcam.Lens;
            lens.FieldOfView = fov;
            lens.NearClipPlane = Mathf.Lerp(2f, .15f, CloseUp);
            vcam.Lens = lens;
            follow.FollowOffset = Offset();
            Clear(dt);
        }

        // ---- the title screen's shot ------------------------------------------------------------------
        //
        // Behind the title the camera creeps over the city like a long take: a slow push in toward the post and back
        // out, the view turning a few degrees either way, a little lower than in play and drifting sideways. It starts
        // from wherever the camera already is (every term of the path is zero at the start) and every part of it is
        // eased in critically damped, so nothing jumps. Its clock takes at most a twentieth of a second from a frame:
        // a browser that stalls for half a second (a tab switch, a collection) leaves it where it was, not further on.
        const float TitlePitch = 44f, TitleCycle = 140f, TitleEase = 1.6f, EntryEase = 0.75f, EntryFor = 2.6f;
        // The first title of a visit opens with a crane shot: from high and wide, turned away, down onto the city
        // (Hud.Title's entry). Set before the title's first frame.
        public bool entry;
        bool titleOn;
        float titleT, titleYaw0, titleDist0, titleYawV, titleDistV, titlePitchV;
        Vector3 titleFrom, titleVel;

        void TitleShot(float rawDt)
        {
            float dt = Mathf.Min(rawDt, 0.05f);
            if (!titleOn)
            {
                titleOn = true;
                titleT = 0f;
                titleFrom = transform.position;
                titleYaw0 = yaw;
                titleDist0 = targetDistance;
                titleVel = Vector3.zero;
                titleYawV = titleDistV = titlePitchV = 0f;
                if (entry)
                {
                    distance = 235f;
                    pitch = 74f;
                    yaw = titleYaw0 - 38f;
                    transform.position = titleFrom - q0() * new Vector3(0, 0, 30f);
                }
            }
            // Held where it starts while the page's loading screen is still up.
            if (WebWarm.Busy) { targetDistance = distance; pitchTarget = pitch; return; }
            titleT += dt;
            float ease = entry && titleT < EntryFor ? EntryEase : TitleEase;
            float a = titleT * (Mathf.PI * 2f / TitleCycle);
            float push = (1f - Mathf.Cos(a)) * 0.5f;
            Quaternion q = Quaternion.Euler(0, titleYaw0, 0);
            // In along the street the view looks down, toward the post, with a slow sideways weave.
            Vector3 to = titleFrom + q * new Vector3(Mathf.Sin(a * 0.63f) * 9f, 0, push * 12f);
            float yawTo = titleYaw0 + Mathf.Sin(a * 0.5f) * 15f;
            float distTo = titleDist0 - push * 20f;
            float pitchTo = TitlePitch + Mathf.Sin(a * 0.71f) * 3f;
            transform.position = Vector3.SmoothDamp(transform.position, to, ref titleVel, ease, Mathf.Infinity, dt);
            yaw = Mathf.SmoothDampAngle(yaw, yawTo, ref titleYawV, ease, Mathf.Infinity, dt);
            distance = targetDistance = Mathf.SmoothDamp(distance, distTo, ref titleDistV, ease, Mathf.Infinity, dt);
            pitch = pitchTarget = Mathf.SmoothDamp(pitch, pitchTo, ref titlePitchV, ease, Mathf.Infinity, dt);
        }

        Quaternion q0() { return Quaternion.Euler(0, titleYaw0, 0); }

        // A run begins: back to the angle play is laid out for (north up), and the camera cuts there.
        void EndTitleShot()
        {
            if (!titleOn) return;
            titleOn = false;
            yaw = titleYaw0;
            pitch = pitchTarget = street ? 17f : 56f;
            if (vcam != null) vcam.PreviousStateIsValid = false;
        }

        // ---- street view: your own works between the camera and what it looks at are hidden ----------------
        //
        // Down at street level a tent, a wall or a gun pit just in front of the camera fills the picture. A few times a
        // second the line from the camera to the point it looks at is tested against your structures near the camera;
        // one it passes through has its renderers drawn as shadow only (gone from view, its shadow still on the
        // ground), and back as they were once it no longer stands in the way or street view is left. The men who crew
        // it stay drawn. Presentation only: nothing the game knows changes.
        readonly List<Structure> hidden = new List<Structure>();
        readonly List<Renderer> hiddenR = new List<Renderer>();
        readonly List<ShadowCastingMode> hiddenMode = new List<ShadowCastingMode>();
        readonly List<Renderer> scratchR = new List<Renderer>();
        readonly List<Structure> want = new List<Structure>();
        float clearT;
        const float ClearReach = 25f;

        void Clear(float dt)
        {
            if (!street || game.structures == null)
            {
                if (hidden.Count > 0) Unhide();
                if (leafR.Count > 0) ShowLeaves();
                return;
            }
            clearT -= dt;
            if (clearT > 0f) return;
            clearT = 0.12f;
            Vector3 look = transform.position + Vector3.up * 1.5f, cam = transform.position + Offset();
            Leaves(cam);
            Vector3 d = look - cam;
            float len = d.magnitude;
            if (len < 0.5f) return;
            var ray = new Ray(cam, d / len);
            float reach = Mathf.Min(len, ClearReach);
            want.Clear();
            var list = game.structures;
            for (int i = 0; i < list.Count; i++)
            {
                var s = list[i];
                if (s.dead || s.go == null) continue;
                // Near the line at all? (Within its own size plus the reach of the camera.)
                Vector3 to = s.pos - cam;
                if (to.sqrMagnitude > (ClearReach + 16f) * (ClearReach + 16f)) continue;
                s.go.GetComponentsInChildren(false, scratchR);
                for (int r = 0; r < scratchR.Count; r++)
                {
                    var rr = scratchR[r];
                    if (!(rr is MeshRenderer) || rr.GetComponentInParent<SoldierActor>() != null) continue;
                    if (rr.bounds.IntersectRay(ray, out float hit) && hit <= reach) { want.Add(s); break; }
                }
            }
            // Bring back what no longer stands in the way, hide what newly does.
            bool same = want.Count == hidden.Count;
            for (int i = 0; same && i < want.Count; i++) if (!hidden.Contains(want[i])) same = false;
            if (same) return;
            Unhide();
            for (int i = 0; i < want.Count; i++)
            {
                hidden.Add(want[i]);
                want[i].go.GetComponentsInChildren(false, scratchR);
                for (int r = 0; r < scratchR.Count; r++)
                {
                    var rr = scratchR[r];
                    if (!(rr is MeshRenderer) || rr.GetComponentInParent<SoldierActor>() != null) continue;
                    hiddenR.Add(rr);
                    hiddenMode.Add(rr.shadowCastingMode);
                    // One that casts a shadow keeps it; one that casts none is simply not drawn.
                    if (rr.shadowCastingMode == ShadowCastingMode.Off) rr.forceRenderingOff = true;
                    else rr.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                }
            }
        }

        // Trees and bushes within a few metres of the camera are not drawn (a trunk or a canopy filling the frame),
        // and are back once it has moved off. The trees are the city's loose models by name, found once.
        readonly List<Renderer> leafR = new List<Renderer>();
        List<Transform> trees;
        const float LeafReach = 6f;

        void Leaves(Vector3 cam)
        {
            if (trees == null)
            {
                trees = new List<Transform>();
                if (game.city != null)
                    foreach (var go in game.city.loose)
                    {
                        if (go == null) continue;
                        string n = go.name;
                        if (n.StartsWith("ash") || n.StartsWith("birch") || n.StartsWith("oak") || n.StartsWith("bush")) trees.Add(go.transform);
                    }
            }
            ShowLeaves();
            for (int i = 0; i < trees.Count; i++)
            {
                var t = trees[i];
                if (t == null) continue;
                Vector3 d = t.position - cam;
                if (d.x * d.x + d.z * d.z > LeafReach * LeafReach) continue;
                t.GetComponentsInChildren(false, scratchR);
                for (int r = 0; r < scratchR.Count; r++)
                {
                    leafR.Add(scratchR[r]);
                    scratchR[r].forceRenderingOff = true;
                }
            }
        }

        void ShowLeaves()
        {
            for (int i = 0; i < leafR.Count; i++) if (leafR[i] != null) leafR[i].forceRenderingOff = false;
            leafR.Clear();
        }

        void Unhide()
        {
            for (int i = 0; i < hiddenR.Count; i++)
                if (hiddenR[i] != null) { hiddenR[i].shadowCastingMode = hiddenMode[i]; hiddenR[i].forceRenderingOff = false; }
            hiddenR.Clear();
            hiddenMode.Clear();
            hidden.Clear();
        }
    }
}
