using Cell.Sim.Game;
using UnityEngine;

namespace CellView
{
    /// <summary>U3 (GAMEPLAY.md 3-H): a creature's first-person view. Observation only: it reads the shown population (position,
    /// heading, travel, swimming) and the kernel's observer uid, and never submits anything. The camera sits at the creature's
    /// eye and follows its position and heading with smoothing (no gait bob: the bob is in the shader, and the eye height is
    /// eased); the horizon stays level; the creature's own body is not drawn (CreatureRenderer.HiddenSlot); the eye never goes
    /// below the ground. The ObserverCamera is not touched while it is on, so leaving restores the previous view exactly.
    /// Phases: Entering (a short blend from the observer camera), Following, Dying (the view sinks, tilts and fades with the
    /// collapse), Leaving (a blend back to the observer camera). Identity is the uid: a slot reused by another creature is
    /// not followed.</summary>
    public sealed class FirstPersonView
    {
        public enum Phase : byte { Off = 0, Entering = 1, Following = 2, Dying = 3, Leaving = 4 }

        public Phase State { get; private set; }
        public int Slot { get; private set; } = -1;
        public long Uid { get; private set; } = -1;
        /// <summary>True while the view is the creature's (entering, following, dying). Leaving is the blend back.</summary>
        public bool Active => State == Phase.Entering || State == Phase.Following || State == Phase.Dying;
        /// <summary>True while the camera is driven from here (any phase but Off).</summary>
        public bool DrivesCamera => State != Phase.Off;
        /// <summary>Set when the followed creature has died and its death has been shown: the caller returns to the previous view.</summary>
        public bool DeathShown { get; private set; }
        public bool Died { get; private set; }
        /// <summary>0..1 darkness laid over the screen (the death fade).</summary>
        public float Fade { get; private set; }

        public const float EnterSeconds = 0.9f, DeathSeconds = 2.6f, LeaveSeconds = 1.2f;
        public float FieldOfView = 64f;
        /// <summary>Mouse look offset (degrees), springing back to straight ahead when not dragged.</summary>
        public float LookYaw, LookPitch;
        public const float MaxLookYaw = 55f, MaxLookPitch = 28f;
        public bool Dragging;

        // smoothed eye
        Vector3 eye; float yaw, eyeH, bodyH;
        bool init;
        float phaseT;
        // the death pose
        Vector3 deathPos; float deathYaw, deathH;
        // blends
        Vector3 blendPos; Quaternion blendRot; float blendFov;

        public Vector3 EyePosition => eye;
        public float Heading => yaw;
        /// <summary>Creatures whose feet are this close to the eye are not drawn at all; farther ones near the eye are shrunk by
        /// the shaders (cv_near) so that none covers more than a small part of the screen.</summary>
        public float ClearRadius => Mathf.Max(0.2f, (bodyH > 0f ? bodyH : eyeH) * 0.5f);

        /// <summary>Starts following a creature (shown, alive). Returns false for an empty slot or a uid mismatch.</summary>
        public bool Enter(ViewerApp app, int slot, long uid, Camera fromCam = null)
        {
            var p = app.Pop;
            if (slot < 0 || slot >= p.Cap || p.Active[slot] == 0 || p.SlotUid[slot] != uid) return false;
            Slot = slot; Uid = uid; State = Phase.Entering; phaseT = 0f; Died = false; DeathShown = false; Fade = 0f;
            LookYaw = 0f; LookPitch = 0f; init = false;
            if (fromCam != null) { blendPos = fromCam.transform.position; blendRot = fromCam.transform.rotation; blendFov = fromCam.fieldOfView; }
            else { blendPos = app.View.Eye; blendRot = Quaternion.Euler(app.View.Pitch, app.View.Yaw, 0f); blendFov = app.View.FieldOfView; }
            Track(app, 0f);
            app.Renderer.HiddenSlot = slot;
            return true;
        }

        /// <summary>Starts the blend back to the observer camera (Change View, or after the death).</summary>
        public void Leave(ViewerApp app)
        {
            if (State == Phase.Off || State == Phase.Leaving) return;
            Pose(out blendPos, out blendRot); blendFov = FieldOfView;
            State = Phase.Leaving; phaseT = 0f;
            app.Renderer.HiddenSlot = -1; app.Renderer.HiddenUid = -1;
        }

        /// <summary>Ends at once (new game, tests).</summary>
        public void Stop(ViewerApp app)
        {
            State = Phase.Off; Slot = -1; Uid = -1; Fade = 0f;
            if (app != null) { app.Renderer.HiddenSlot = -1; app.Renderer.HiddenUid = -1; }
        }

        /// <summary>The slot showing this uid: the remembered slot when it still holds it, else a search (-1: not shown, dead).</summary>
        public static int Resolve(CreaturePopulation p, int slot, long uid)
        {
            if (uid < 0) return -1;
            if (slot >= 0 && slot < p.Cap && p.Active[slot] != 0 && p.SlotUid[slot] == uid) return slot;
            for (int s = 0; s < p.Cap; s++) if (p.Active[s] != 0 && p.SlotUid[s] == uid) return s;
            return -1;
        }

        /// <summary>Per frame, after the population has animated: follows the creature, plays the death, and the blends.</summary>
        public void Update(ViewerApp app, float dt)
        {
            if (State == Phase.Off) return;
            phaseT += dt;
            if (State == Phase.Leaving)
            {
                Fade = Mathf.Max(0f, Fade - dt / 0.5f);
                if (phaseT >= LeaveSeconds) { State = Phase.Off; Slot = -1; Uid = -1; Fade = 0f; }
                return;
            }
            if (State == Phase.Dying)
            {
                float u = Mathf.Clamp01(phaseT / DeathSeconds);
                Fade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1f, u));
                if (u >= 1f) DeathShown = true;
                return;
            }
            if (State == Phase.Entering && phaseT >= EnterSeconds) { State = Phase.Following; phaseT = 0f; }
            int s = Resolve(app.Pop, Slot, Uid);
            if (s < 0) { BeginDeath(app); return; }
            if (s != Slot) { Slot = s; app.Renderer.HiddenSlot = s; }
            Track(app, dt);
            // the mouse look springs back when let go
            if (!Dragging)
            {
                float k = 1f - Mathf.Exp(-dt * 3f);
                LookYaw = Mathf.Lerp(LookYaw, 0f, k); LookPitch = Mathf.Lerp(LookPitch, 0f, k);
            }
        }

        /// <summary>Mouse drag look (degrees), clamped to a small cone round straight ahead.</summary>
        public void Look(float dyaw, float dpitch)
        {
            LookYaw = Mathf.Clamp(LookYaw + dyaw, -MaxLookYaw, MaxLookYaw);
            LookPitch = Mathf.Clamp(LookPitch + dpitch, -MaxLookPitch, MaxLookPitch);
        }

        void BeginDeath(ViewerApp app)
        {
            State = Phase.Dying; phaseT = 0f; Died = true;
            deathPos = eye; deathYaw = yaw; deathH = eyeH;
            // the remains, when shown, lie where the creature fell: hide them too (we are inside them)
            app.Renderer.HiddenSlot = -1; app.Renderer.HiddenUid = Uid;
            var p = app.Pop;
            for (int i = 0; i < p.Corpses.Length; i++)
                if (p.Corpses[i].Used && p.Corpses[i].Uid == Uid) { var c = p.Corpses[i].Pos; deathPos = new Vector3(c.x, eye.y, c.z); break; }
        }

        /// <summary>Eye height above the feet for a shown creature (world units): just above where its head was.</summary>
        public static float EyeHeightOf(ViewerApp app, int s)
        {
            var p = app.Pop;
            float h = app.Renderer.HeightOf(p.SlotType[s]) * Mathf.Max(0.3f, p.BodyScale[s] * Mathf.Max(0.2f, p.Grow[s]));
            return Mathf.Max(0.35f, h * 1.05f);
        }

        /// <summary>True while the followed creature rides a fluid (blood, lymph): the "on its shoulders" view.</summary>
        public bool Riding { get; private set; }
        static readonly int NearId = Shader.PropertyToID("_CV_Near");
        Vector3 lastFeet; float travelYaw; bool travelKnown; float pitchBase = 6f; float channelYaw; bool channelKnown;

        /// <summary>Lowest eye height (above the fluid) from which a rider sees over the banks of its channel: the highest
        /// ground a little to each side and ahead, plus a margin.</summary>
        static float BankClear(WorldLayout L, Vector3 at, float yawDeg, float h)
        {
            var f = Quaternion.Euler(0f, yawDeg, 0f) * Vector3.forward; var r = new Vector3(f.z, 0f, -f.x);
            float top = float.MinValue;
            for (int i = 1; i <= 3; i++)
            {
                float d = h * 1.5f * i;
                var a = at + f * d; top = Mathf.Max(top, L.HeightAt(a.x, a.z));
                var b = at + f * (d * 0.5f) + r * d; top = Mathf.Max(top, L.HeightAt(b.x, b.z));
                var c = at + f * (d * 0.5f) - r * d; top = Mathf.Max(top, L.HeightAt(c.x, c.z));
            }
            return top;
        }

        void Track(ViewerApp app, float dt)
        {
            var p = app.Pop; int s = Slot;
            float h = EyeHeightOf(app, s);
            var feet = p.Pos[s];
            float ground = app.Layout.HeightAt(feet.x, feet.z);
            // blood cells always ride (between pulses they rest in the channel, Swimming 0); others while they swim
            var w = app.Host.W;
            bool riding = p.Swimming[s] != 0 || (s < w.High && w.Reg.TypeById[w.TypeIdOf(s)].Light);
            // heading: walkers look where they face; riders look along their travel (the smoothed path, not the body's spin)
            float facing = p.Yaw[s];
            if (!init || dt <= 0f) { lastFeet = feet; travelKnown = false; channelKnown = false; }
            // the travel direction from the way covered (half a body at a time, so sway and slow ticks do not turn it)
            var step = new Vector2(feet.x - lastFeet.x, feet.z - lastFeet.z);
            if (!riding) lastFeet = feet;
            else if (step.sqrMagnitude > h * h * 0.25f)
            {
                float ty = Mathf.Atan2(step.x, step.y) * Mathf.Rad2Deg;
                travelYaw = travelKnown ? Mathf.LerpAngle(travelYaw, ty, 0.5f) : ty;
                travelKnown = true; lastFeet = feet;
            }
            if (riding)
            {
                // look along the channel: of the directions within 100 degrees of the travel (or the body's facing), the one
                // where the ground stays lowest a few bodies ahead (the fluid), nearest straight ahead on ties
                float baseYaw = travelKnown ? travelYaw : channelKnown ? channelYaw : facing, best = baseYaw, bestCost = float.MaxValue;
                // on a route: look at the route a few bodies ahead (the channel it will follow); else search the low ground
                bool onRoute = p.AheadOnRoute(s, Mathf.Max(3f, h * 6f), out var ahead) && (ahead - new Vector2(feet.x, feet.z)).sqrMagnitude > h * h;
                if (onRoute) { var dv = ahead - new Vector2(feet.x, feet.z); best = Mathf.Atan2(dv.x, dv.y) * Mathf.Rad2Deg; }
                for (int i = -5; i <= 5 && !onRoute; i++)
                {
                    float a = baseYaw + i * 10f;
                    var d = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                    float cost = 0f;
                    for (int k = 1; k <= 3; k++) { var q = feet + d * (h * 1.5f * k); cost += app.Layout.HeightAt(q.x, q.z); }
                    cost += Mathf.Abs(i) * (travelKnown ? 0.15f : 0.05f) * h;
                    if (cost < bestCost) { bestCost = cost; best = a; }
                }
                channelYaw = channelKnown ? Mathf.LerpAngle(channelYaw, best, 1f - Mathf.Exp(-Mathf.Max(dt, 1e-3f) * 1.5f)) : best;
                channelKnown = true;
                facing = channelYaw;
            }
            else channelKnown = false;
            var fwd = Quaternion.Euler(0f, facing, 0f) * Vector3.forward;
            float targetH; Vector3 target; float pitch;
            if (riding)
            {
                // "riding the current": just above the fluid, behind the head, high enough to see over the channel's banks
                float fluid = Mathf.Max(feet.y, ground);
                float bank = BankClear(app.Layout, feet, facing, h);
                targetH = Mathf.Max(h * 1.8f, Mathf.Min(bank - fluid + h * 0.6f, h * 4f));
                target = new Vector3(feet.x, fluid, feet.z) - fwd * (h * 1.2f);
                pitch = 10f + Mathf.Clamp((targetH / h - 1.8f) * 3f, 0f, 8f);   // the higher, the more it looks down at the channel
            }
            else
            {
                targetH = h;
                target = new Vector3(feet.x, feet.y, feet.z) + fwd * (h * 0.25f);
                pitch = 6f;
            }
            if (!init || dt <= 0f)
            {
                eye = target; yaw = facing; eyeH = targetH; bodyH = h; pitchBase = pitch; Riding = riding; init = true;
            }
            else
            {
                // position: quick but smooth; height: slower (no bob from steps or uneven ground); heading: gentle, slower for
                // riders so bends in the channel do not whip the view
                float kp = 1f - Mathf.Exp(-dt * (riding ? 10f : 9f)), ky = 1f - Mathf.Exp(-dt * (riding ? 1.6f : 3.5f)), kh = 1f - Mathf.Exp(-dt * 2.5f);
                eye.x = Mathf.Lerp(eye.x, target.x, kp); eye.z = Mathf.Lerp(eye.z, target.z, kp);
                // riders climb and dive fast along their channel: their eye level follows quickly (no gait to smooth away)
                eye.y = Mathf.Lerp(eye.y, target.y, riding ? 1f - Mathf.Exp(-dt * 10f) : kh);
                eyeH = Mathf.Lerp(eyeH, targetH, kh); bodyH = h;
                yaw = Mathf.LerpAngle(yaw, facing, ky);
                pitchBase = Mathf.Lerp(pitchBase, pitch, kh);
                Riding = riding;
            }
        }

        /// <summary>The first-person camera pose (position, rotation) for the current phase, before blending.</summary>
        void Pose(out Vector3 pos, out Quaternion rot)
        {
            if (State == Phase.Dying || (State == Phase.Leaving && Died))
            {
                // the collapse: the view sinks towards the ground, tips forward and rolls as the body falls
                float u = State == Phase.Dying ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(phaseT / (DeathSeconds * 0.7f))) : 1f;
                pos = deathPos + Vector3.up * (deathH * Mathf.Lerp(1f, 0.25f, u));
                rot = Quaternion.Euler(Mathf.Lerp(6f, 38f, u), deathYaw, Mathf.Lerp(0f, 24f, u));
                return;
            }
            pos = eye + Vector3.up * eyeH;
            rot = Quaternion.Euler(pitchBase + LookPitch, yaw + LookYaw, 0f);   // a level horizon, a little down to see the ground ahead
        }

        /// <summary>Places the camera. The observer camera has already been applied (ObserverCamera.Apply) so its pose is the
        /// far end of the entering and leaving blends.</summary>
        public void Apply(Camera cam, WorldLayout layout)
        {
            // shaders shrink anything near the first-person eye (CellViewCommon.cginc cv_near): at most about 6 degrees in radius
            Shader.SetGlobalVector(NearId, State == Phase.Off || (State == Phase.Leaving && phaseT > LeaveSeconds * 0.5f) ? Vector4.zero : new Vector4(1f, 0.1f, 0f, 0f));
            if (State == Phase.Off) return;
            Vector3 obsPos = cam.transform.position; Quaternion obsRot = cam.transform.rotation; float obsFov = cam.fieldOfView;
            Vector3 pos; Quaternion rot; float fov = FieldOfView;
            if (State == Phase.Leaving)
            {
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(phaseT / LeaveSeconds));
                pos = Vector3.Lerp(blendPos, obsPos, k); rot = Quaternion.Slerp(blendRot, obsRot, k); fov = Mathf.Lerp(blendFov, obsFov, k);
                if (k >= 0.999f) return;   // the observer camera as applied
            }
            else
            {
                Pose(out pos, out rot);
                // never below the ground (or through a fold of it just ahead)
                float clear = Mathf.Max(0.12f, eyeH * 0.3f);
                float g0 = layout.HeightAt(pos.x, pos.z);
                var ahead = pos + rot * Vector3.forward * Mathf.Max(0.3f, eyeH);
                float g1 = layout.HeightAt(ahead.x, ahead.z);
                pos.y = Mathf.Max(pos.y, Mathf.Max(g0, g1 - eyeH * 0.4f) + clear * (State == Phase.Dying ? 0.5f : 1f));
                if (State == Phase.Entering)
                {
                    float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(phaseT / EnterSeconds));
                    pos = Vector3.Lerp(blendPos, pos, k); rot = Quaternion.Slerp(blendRot, rot, k); fov = Mathf.Lerp(blendFov, fov, k);
                }
            }
            cam.transform.SetPositionAndRotation(pos, rot);
            cam.fieldOfView = fov;
            float h = Mathf.Max(0.35f, eyeH);
            if (State != Phase.Leaving)
            {
                cam.nearClipPlane = Mathf.Clamp(h * 0.08f, 0.02f, 0.3f);
                cam.farClipPlane = 600f;
                Looks.SetGlobals(h * 30f, h * 30f + 220f);   // the world fades into the dark well beyond the creature
            }
        }

        /// <summary>The camera's look direction (for culling and detail) while the view is the creature's.</summary>
        public Vector3 Forward { get { Pose(out _, out var r); return r * Vector3.forward; } }
        public Vector3 CameraPos { get { Pose(out var p, out _); return p; } }

        /// <summary>One line of what the creature is doing, from what is shown (travel, riding the blood, a division) or else
        /// its last kernel action (CreatureFacts.Doing).</summary>
        public static string DoingLine(ViewerApp app, int s)
        {
            var p = app.Pop; var w = app.Host.W;
            if (s < 0 || s >= p.Cap || p.Active[s] == 0) return "";
            if (p.BudStart[s] >= 0f) return "being born";
            if (p.EmergeStart[s] >= 0f) return "rising out of the ground, newly born";
            if (p.Act[s] == ActKind.Divide && p.ActProgress(s) >= 0f) return "dividing in two";
            if (p.Act[s] == ActKind.Differentiate && p.ActProgress(s) >= 0f) return "changing into a new kind";
            if (p.LegCount[s] > 0 || p.DisStart[s] >= 0f)
            {
                string where = PlaceName(app, p.SlotPool[s] / 3);
                return (p.Swimming[s] != 0 ? "riding the blood to " : "on the way to ") + where;
            }
            if (p.LabourUntil[s] > p.Time && p.ActProgress(s) >= 0f) return "building " + PlaceName(app, p.DispPool[s] / 3);
            if (p.Swimming[s] != 0) return "riding the blood through " + PlaceName(app, p.DispPool[s] / 3);
            return CreatureFacts.Doing(w, app.Host.Obs, s) + " in " + PlaceName(app, p.DispPool[s] / 3);
        }

        public static string PlaceName(ViewerApp app, int local)
        {
            var L = app.Layout;
            if (local < 0 || local >= L.Regions.Length) return "the body";
            string place = Decision.PlaceOf(L.Regions[local].CompId);
            return place != "the body" ? place : "the " + app.Terms.Region(L.Regions[local].Name).ToLowerInvariant();
        }
    }

    /// <summary>U3: the first-person flow against the view stack (plain code, so tests drive exactly what the screen does).
    /// A second click on the selected creature pushes ViewKind.FirstPerson; Change View or the creature's shown death pops it.</summary>
    public static class FirstPersonFlow
    {
        /// <summary>A world click in the campaign: the same living creature clicked again enters its first-person view.
        /// Returns true when it entered.</summary>
        public static bool Click(ViewerApp app, ViewStack views, long previousUid, Camera cam = null)
        {
            var sel = app.Selection;
            if (!sel.Has || sel.Dead || previousUid < 0 || sel.Uid != previousUid) return false;
            if (views.Current.Kind == ViewKind.FirstPerson && views.Current.Uid == sel.Uid) return false;
            return Enter(app, views, sel.Slot, sel.Uid, cam);
        }

        public static bool Enter(ViewerApp app, ViewStack views, int slot, long uid, Camera cam = null)
        {
            if (views.Current.Kind == ViewKind.FirstPerson) views.Back();   // from one creature straight to another
            if (!app.FirstPerson.Enter(app, slot, uid, cam)) return false;
            views.Push(ViewEntry.OfCreature(slot, uid));
            app.Selection.Follow = false;
            return true;
        }

        /// <summary>Leaves first person for the view below it (the ObserverCamera was left untouched). Returns that view.</summary>
        public static ViewEntry Leave(ViewerApp app, ViewStack views)
        {
            app.FirstPerson.Leave(app);
            return views.Current.Kind == ViewKind.FirstPerson ? views.Back() : views.Current;
        }

        /// <summary>Per frame: the followed creature's death, once shown, returns to the previous view. Keeps the stack's uid and
        /// slot current. Returns true on the frame it returned.</summary>
        public static bool Frame(ViewerApp app, ViewStack views, float dt)
        {
            var fp = app.FirstPerson;
            if (views.Current.Kind == ViewKind.FirstPerson && !fp.Active && fp.State != FirstPersonView.Phase.Leaving) { views.Back(); return true; }
            if (!fp.Active) return false;
            if (fp.DeathShown) { Leave(app, views); return true; }
            if (views.Current.Kind == ViewKind.FirstPerson && views.Current.Slot != fp.Slot) views.Replace(ViewEntry.OfCreature(fp.Slot, fp.Uid));
            return false;
        }
    }
}
