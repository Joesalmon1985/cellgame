using System.Collections.Generic;
using Cell.Sim;
using Cell.Sim.Game;
using UnityEngine;

namespace CellView
{
    /// <summary>U1 (GAMEPLAY.md 3-F, 3-G, 3-H, O1, O2, O4, O8): the campaign screen. Exactly seven buttons: Change View (top left),
    /// Slower and Faster (top right), Miracle 1-3 and Do Nothing (bottom, the miracle meter just above them). Everything else is
    /// plain text or the organs' own faces. A pending decision (GameSession.PendingDecision) holds the kernel clock; the four
    /// bottom buttons then carry its options (name, one-line effect, cost; nothing about odds), the organ speaks next to its
    /// face and a glow draws the eye to it without moving the camera. Esc opens the only other buttons (the pause menu).
    /// Sandbox and Observer keep the old HUD (ViewerBehaviour.Game.cs).</summary>
    public sealed partial class ViewerBehaviour
    {
        /// <summary>True when the hosted game is a checkpoint campaign (GameConfig.Campaign): the seven-button screen applies.</summary>
        public bool IsCampaign => App != null && App.Host.IsGame && App.Host.Game.Cfg.DecisionsOn;

        // ---- view stack (hook for the first-person view) ----
        /// <summary>The current view and the views it was entered from. A first-person view (later agent) is entered with
        /// <see cref="EnterView"/>; Change View and <see cref="ReturnToPreviousView"/> leave it.</summary>
        public readonly ViewStack Views = new ViewStack();
        public ViewEntry CurrentView => Views.Current;
        /// <summary>A second click on the already selected creature (slot, observer uid): reserved for the first-person view.
        /// Nothing else happens on it for now.</summary>
        public event System.Action<int, long> CreatureClickedAgain;
        public int SecondClicks { get; private set; }

        readonly List<int> developed = new List<int>();
        public IReadOnlyList<int> DevelopedRegions { get { CampaignViews.Developed(App, developed); return developed; } }

        // camera glide (Change View): eased from the state at the press to the target; any user move ends it
        bool gliding; float glideT;
        Vector3 gF0, gF1; float gD0, gD1, gY0, gY1, gP0, gP1;
        Vector3 gSetF; float gSetD, gSetY, gSetP;
        public bool Gliding => gliding;
        const float GlideSeconds = 1.4f;

        // decisions
        int seenDecision = -1, speedBeforeDecision = CampaignSpeed.Start, lastRunning = CampaignSpeed.Start;
        float decisionAge;
        public int SpeedBeforeDecision => speedBeforeDecision;

        // selected creature text
        string selName, selFacts; float selRefresh; long selUid = -1;
        public string SelectedName => selName;

        public const int CampaignWindow = 900;

        // ------------------------------------------------------------------ flow

        /// <summary>A new campaign (GameConfig.Campaign): the Guardian entry of the main menu.</summary>
        public void NewCampaign(ulong seed)
        {
            var g = GameSession.New(GameConfig.Campaign(seed));
            StartGame(g, GuardianSpeed, "A new life, seed " + seed + ": one founding cell in the womb");
        }

        /// <summary>Called by StartGame for a campaign: only decisions stop the clock (alerts go to the log), the speed ladder's
        /// start step, the overview.</summary>
        void CampaignStart(GameSession g)
        {
            var h = App.Host;
            h.OnAlert = SimHost.AlertPolicy.Off;
            CampaignSpeed.Apply(h, CampaignSpeed.Start);
            Views.Reset(); gliding = false;
            seenDecision = -1; speedBeforeDecision = CampaignSpeed.Start; lastRunning = CampaignSpeed.Start;
            selName = null; selUid = -1;
        }

        /// <summary>O8: a new session at the last decision, pending again; the end screen's retry.</summary>
        public bool ReturnToLastDecision()
        {
            var g = App.Host.Game;
            var back = g != null ? g.ReturnToLastDecision() : null;
            if (back == null) return false;
            StartGame(back, GuardianSpeed, null);
            // a retry is not a new stage: no title card (StartGame forgot the stage, and a card from the life that just ended may
            // still be fading: both are cleared)
            lastStage = back.Stage; stageCard = 99f;
            return true;
        }

        public int CampaignStep => CampaignSpeed.StepOf(App.Host);

        public void SetCampaignSpeed(int step)
        {
            int now = CampaignSpeed.StepOf(App.Host);
            if (now > 0) lastRunning = now;
            CampaignSpeed.Apply(App.Host, step);
            if (step > 0) lastRunning = Mathf.Clamp(step, 1, CampaignSpeed.Max);
        }

        void TogglePause()
        {
            int now = CampaignSpeed.StepOf(App.Host);
            if (now == 0) SetCampaignSpeed(lastRunning); else SetCampaignSpeed(0);
        }

        /// <summary>Answers the pending decision with a bottom button (0-2 miracles, 3 Do Nothing). An unaffordable or blank
        /// button does nothing and costs nothing. A miracle plays the cast effect on its target; the clock resumes at the
        /// speed in force before the decision. Returns true when the decision was answered.</summary>
        public bool ChooseButton(int button)
        {
            var h = App.Host; var g = h.Game;
            var d = g != null ? g.PendingDecision : null;
            NoticeDecision(d);
            if (!CampaignControl.Answer(h, button, speedBeforeDecision, out var o)) return false;
            if (!o.DoNothing)
            {
                // the existing cast effect: a pulsing ring on the target until the tick applies it, then the burst
                int local = h.W.LocalOfCompSafe(o.Comp >= 0 ? o.Comp : d.Comp);
                Feed.Bursts.Add(new GameFeed.Burst { Slot = -1, Pos = TargetPos(MiracleTarget.OfRegion(h.W, local)), Waiting = g.LastDecisionCommand != null, Cmd = g.LastDecisionCommand, Color = new Color(1f, 0.92f, 0.7f) });
            }
            lastRunning = speedBeforeDecision;
            return true;
        }

        /// <summary>A newly pending decision: remember the speed in force (resumed after the answer) and restart its pulse.</summary>
        void NoticeDecision(Decision d)
        {
            if (d == null || d.Number == seenDecision) return;
            seenDecision = d.Number; decisionAge = 0f;
            int s = CampaignSpeed.StepOf(App.Host);
            speedBeforeDecision = s > 0 ? s : lastRunning > 0 ? lastRunning : CampaignSpeed.Start;
        }

        // ------------------------------------------------------------------ views

        /// <summary>Change View: leaves a first-person view for the view below it; otherwise overview, then each developed region
        /// in turn (regions not yet formed are skipped and join as they form), with a smooth camera move.</summary>
        public void ChangeView()
        {
            if (Views.Current.Kind == ViewKind.FirstPerson || App.FirstPerson.Active) { ReturnToPreviousView(); return; }
            CampaignViews.Developed(App, developed);
            var next = CampaignViews.Next(Views.Current, developed);
            Views.Replace(next);
            GlideTo(next);
        }

        /// <summary>Hook: enters a view on top of the current one (the first-person agent pushes ViewKind.FirstPerson and drives
        /// the camera itself while it is current).</summary>
        public void EnterView(ViewEntry v)
        {
            if (v.Kind == ViewKind.FirstPerson) { gliding = false; FirstPersonFlow.Enter(App, Views, v.Slot, v.Uid, cam); return; }
            Views.Push(v); GlideTo(v);
        }

        /// <summary>Enters the first-person view of a shown creature (U3). Returns false when it is not shown.</summary>
        public bool EnterFirstPerson(int slot, long uid) { gliding = false; return FirstPersonFlow.Enter(App, Views, slot, uid, cam); }

        /// <summary>Hook: "return to the previous view" (Change View from first person, or the followed creature's death). From
        /// first person the observer camera is exactly as it was left; the camera blends back to it.</summary>
        public void ReturnToPreviousView()
        {
            if (Views.Current.Kind == ViewKind.FirstPerson || App.FirstPerson.Active) { FirstPersonFlow.Leave(App, Views); return; }
            GlideTo(Views.Back());
        }

        void GlideTo(ViewEntry v)
        {
            var c = App.View;
            if (v.Kind == ViewKind.FirstPerson) return;
            App.Selection.Follow = false;
            gF0 = c.Focus; gD0 = c.Distance; gY0 = c.Yaw; gP0 = c.Pitch;
            if (v.Kind == ViewKind.Region && v.Region >= 0)
            {
                App.LookAtRegion(v.Region);
            }
            else c.Overview();
            glideFrames = v.Kind != ViewKind.Region;
            gF1 = c.Focus; gD1 = c.Distance; gY1 = c.Yaw; gP1 = c.Pitch;
            c.Focus = gF0; c.Distance = gD0; c.Yaw = gY0; c.Pitch = gP0;
            gF1.y = gF0.y;
            glideT = 0f; gliding = true;
            gSetF = c.Focus; gSetD = c.Distance; gSetY = c.Yaw; gSetP = c.Pitch;
        }

        void UpdateGlide(float dt)
        {
            if (!gliding) return;
            var c = App.View;
            // the player took the camera (drag, wheel, keys): the glide gives way
            if (Mathf.Abs(c.Focus.x - gSetF.x) > 1e-3f || Mathf.Abs(c.Focus.z - gSetF.z) > 1e-3f || Mathf.Abs(c.Distance - gSetD) > 1e-3f
                || Mathf.Abs(c.Yaw - gSetY) > 1e-3f || Mathf.Abs(c.Pitch - gSetP) > 1e-3f) { gliding = false; return; }
            glideT = Mathf.Min(1f, glideT + dt / GlideSeconds);
            float k = Mathf.SmoothStep(0f, 1f, glideT);
            c.Focus = new Vector3(Mathf.Lerp(gF0.x, gF1.x, k), c.Focus.y, Mathf.Lerp(gF0.z, gF1.z, k));
            // distance eases in log space so a long zoom feels even
            c.Distance = Mathf.Exp(Mathf.Lerp(Mathf.Log(gD0), Mathf.Log(gD1), k));
            c.Yaw = Mathf.LerpAngle(gY0, gY1, k); c.Pitch = Mathf.Lerp(gP0, gP1, k);
            gSetF = c.Focus; gSetD = c.Distance; gSetY = c.Yaw; gSetP = c.Pitch;
            if (glideT >= 1f) { gliding = false; if (glideFrames) c.Overview(); }   // U2: an overview keeps framing the growing body
        }
        bool glideFrames;

        /// <summary>Finishes a running glide at once (captures and tests).</summary>
        public void FinishGlide() { if (!gliding) return; glideT = 1f - 1e-4f; gSetF = App.View.Focus; gSetD = App.View.Distance; gSetY = App.View.Yaw; gSetP = App.View.Pitch; UpdateGlide(1f); }

        // ------------------------------------------------------------------ input

        /// <summary>Campaign keys (none required: the seven buttons do it all). Esc menu, 1-4 answer, Space pause, - / = speed,
        /// Tab or O Change View / overview, Ctrl+S save. Returns true when the key consumed the frame's input.</summary>
        bool CampaignKeys()
        {
            if (Input.GetKeyDown(KeyCode.Escape)) { OpenPause(); return true; }
            var g = App.Host.Game;
            if (g.PendingDecision != null)
                for (int i = 0; i < DecisionButtons.Count; i++)
                    if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i)) ChooseButton(i);
            if (Input.GetKeyDown(KeyCode.Space)) TogglePause();
            if (Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus)) SetCampaignSpeed(CampaignStep - 1);
            if (Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus)) SetCampaignSpeed(CampaignStep + 1);
            if (Input.GetKeyDown(KeyCode.Tab)) ChangeView();
            if (Input.GetKeyDown(KeyCode.O) || Input.GetKeyDown(KeyCode.Home)) { if (Views.Current.Kind == ViewKind.FirstPerson) FirstPersonFlow.Leave(App, Views); Views.Replace(ViewEntry.Overview); GlideTo(ViewEntry.Overview); }
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            if (ctrl && Input.GetKeyDown(KeyCode.S)) { SaveGame(); return true; }
            return false;
        }

        /// <summary>After a world click in the campaign: a second click on the selected creature is the first-person hook.</summary>
        void CampaignClick(long previousUid)
        {
            var sel = App.Selection;
            App.SelectedRegion = -1;   // the campaign shows no organ panel
            if (sel.Has && !sel.Dead && previousUid >= 0 && sel.Uid == previousUid)
            {
                SecondClicks++;
                CreatureClickedAgain?.Invoke(sel.Slot, sel.Uid);
                if (FirstPersonFlow.Click(App, Views, previousUid, cam)) gliding = false;   // U3: into its eyes
            }
            selRefresh = 0f;
        }

        // ------------------------------------------------------------------ per frame

        void CampaignFrame(float dt)
        {
            var h = App.Host; var g = h.Game;
            NoticeDecision(g.PendingDecision);
            decisionAge += dt;
            int step = CampaignSpeed.StepOf(h);
            if (step > 0) lastRunning = step;
            UpdateGlide(dt);
            // U3: the followed creature's death, once shown, returns to the previous view; its caption
            FirstPersonFlow.Frame(App, Views, dt);
            var fpv = App.FirstPerson;
            fpRefresh -= dt;
            if (fpv.State == FirstPersonView.Phase.Off) fpName = null;
            else if (fpv.Active && (fpRefresh <= 0f || fpName == null))
            {
                fpRefresh = 0.25f;
                fpName = CreatureNames.Of(g.Cfg.Seed, fpv.Uid);
                fpDoing = fpv.Died ? "has died" : FirstPersonView.DoingLine(App, fpv.Slot);
            }
            selRefresh -= dt;
            var sel = App.Selection;
            if (!sel.Has) { selName = null; selUid = -1; }
            else if (selRefresh <= 0f || sel.Uid != selUid)
            {
                selRefresh = 0.3f; selUid = sel.Uid;
                var w = h.W;
                bool alive = !sel.Dead && sel.Slot < w.HighWater && w.IsAlive(sel.Slot) && h.Obs.Uid[sel.Slot] == sel.Uid;
                selName = alive ? CreatureFacts.Name(g.Cfg.Seed, h.Obs, sel.Slot) : CreatureNames.Of(g.Cfg.Seed, sel.Uid);
                selFacts = alive ? CreatureFacts.Line(w, h.Obs, App.Terms, sel.Slot) : "has died";
            }
        }

        // ------------------------------------------------------------------ drawing

        GUIStyle cFacts;
        GUIStyle cShadow, cName, cOptName, cOptText, cOptCost, cOptPoor, cKey, cBtnBig, cBtnDim, cStatus, cSpeed, cMsg, cBubble, cMeter;

        void CampaignStyles()
        {
            if (cShadow != null) return;
            cStatus = new GUIStyle(gText) { fontSize = 16, wordWrap = false };
            cSpeed = new GUIStyle(gText) { fontSize = 15, alignment = TextAnchor.UpperRight, wordWrap = false };
            cName = new GUIStyle(gText) { fontSize = 20, fontStyle = FontStyle.Bold, wordWrap = false, normal = { textColor = Gold } };
            cOptName = new GUIStyle(gText) { fontSize = 19, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter, normal = { textColor = Color.white } };
            cOptText = new GUIStyle(gText) { fontSize = 14, alignment = TextAnchor.UpperCenter, normal = { textColor = Cream } };
            cOptCost = new GUIStyle(gText) { fontSize = 15, alignment = TextAnchor.LowerCenter, normal = { textColor = Gold } };
            cOptPoor = new GUIStyle(cOptCost) { normal = { textColor = Rose } };
            cKey = new GUIStyle(gSmall) { fontSize = 12, alignment = TextAnchor.UpperRight };
            cMsg = new GUIStyle(gText) { fontSize = 19, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = true, normal = { textColor = new Color(1f, 0.86f, 0.62f) } };
            cBubble = new GUIStyle(gText) { fontSize = 16, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            cMeter = new GUIStyle(gText) { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false };
            cBtnBig = new GUIStyle(gBtn) { fontSize = 16, border = new RectOffset(10, 10, 10, 10) };
            cBtnDim = new GUIStyle(gBtn) { fontSize = 14, normal = { background = tBtn, textColor = Muted } };
            cShadow = new GUIStyle(gText);
        }

        /// <summary>Plain text with a soft dark shadow, readable over the world.</summary>
        void ShadowText(Rect r, string text, GUIStyle st)
        {
            var col = st.normal.textColor;
            st.normal.textColor = new Color(0.03f, 0f, 0.02f, 0.85f * col.a);
            GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), text, st);
            st.normal.textColor = col;
            GUI.Label(r, text, st);
        }

        /// <summary>A soft dark cloud behind text over the busy world (no box, no edge).</summary>
        void Backing(Rect r, float a = 0.6f)
        {
            if (Event.current.type != EventType.Repaint) return;
            var old = GUI.color; GUI.color = new Color(0.04f, 0f, 0.02f, a);
            GUI.DrawTexture(new Rect(r.x - r.width * 0.18f - 30f, r.y - r.height * 0.5f - 18f, r.width * 1.36f + 60f, r.height * 2f + 36f), tGlow, ScaleMode.StretchToFill);
            GUI.color = old;
        }

        static string Cap(string t) => string.IsNullOrEmpty(t) ? t : char.ToUpperInvariant(t[0]) + t.Substring(1);

        /// <summary>The bottom row: four button rects (left to right) and the meter rect just above them.</summary>
        public void CampaignBottom(bool pending, Rect[] buttons, out Rect meter)
        {
            float gap = 12f;
            float bw = pending ? Mathf.Min(300f, (VW - 32f - 3 * gap) / 4f) : Mathf.Min(170f, (VW - 32f - 3 * gap) / 4f);
            float bh = pending ? 132f : 46f;
            float row = 4 * bw + 3 * gap, x0 = (VW - row) * 0.5f, y = VH - 16f - bh;
            for (int i = 0; i < 4; i++) buttons[i] = new Rect(x0 + i * (bw + gap), y, bw, bh);
            meter = new Rect(x0, y - 8f - 24f, row, 24f);
        }

        /// <summary>Top-left Change View and top-right Slower / Faster rects.</summary>
        public void CampaignTop(out Rect change, out Rect slower, out Rect faster)
        {
            change = new Rect(16f, 16f, 170f, 46f);
            faster = new Rect(VW - 16f - 130f, 16f, 130f, 46f);
            slower = new Rect(faster.x - 10f - 130f, 16f, 130f, 46f);
        }

        readonly Rect[] cButtons = new Rect[4];

        void DrawCampaign()
        {
            CampaignStyles();
            var h = App.Host; var g = h.Game; var w = h.W;
            var d = g.PendingDecision;
            bool pending = d != null && !g.Ended;
            bool open = GUI.enabled;

            DrawFirstPersonFade();
            DrawAttention(d);
            if (!App.FirstPerson.Active) DrawSelectedCreature();   // in first person the caption names who is seen through
            DrawFirstPersonCaption();

            // ---- top left: Change View, then the life in plain text ----
            CampaignTop(out var rChange, out var rSlower, out var rFaster);
            Reg(rChange); Reg(rSlower); Reg(rFaster);
            if (GUI.Button(rChange, "Change View", cBtnBig)) ChangeView();
            float ty = rChange.yMax + 8f;
            Backing(new Rect(18f, ty, 300f, 78f), 0.55f);
            string age = w.Tick < GameTime.BirthTick ? "Gestation, day " + (w.Tick / Budget.TicksPerDay) + " of " + (GameTime.BirthTick / Budget.TicksPerDay) : "Age " + GameTime.AgeText(w);
            ShadowText(new Rect(18f, ty, 520f, 28f), age, gTitle);
            var stSt = new GUIStyle(cStatus) { normal = { textColor = Color.Lerp(Stages.Tint(g.Stage), Color.white, 0.35f) } };
            ShadowText(new Rect(18f, ty + 30f, 520f, 24f), Stages.Name(g.Stage), stSt);
            var v = g.V;
            var cond = new GUIStyle(cStatus) { normal = { textColor = ConditionColor(v.Condition) } };
            ShadowText(new Rect(18f, ty + 54f, 520f, 24f), "Condition " + v.Condition + " of 100" + (string.IsNullOrEmpty(v.Weakest) ? "" : ", weakest: " + v.Weakest), cond);

            // ---- top right: Slower, Faster and the speed as text ----
            int step = CampaignSpeed.StepOf(h);
            GUI.enabled = open && step > 0;
            if (GUI.Button(rSlower, "Slower", cBtnBig)) SetCampaignSpeed(step - 1);
            GUI.enabled = open && step < CampaignSpeed.Max;
            if (GUI.Button(rFaster, "Faster", cBtnBig)) SetCampaignSpeed(step + 1);
            GUI.enabled = open;
            Backing(new Rect(VW - 16f - 260f, rFaster.yMax + 8f, 260f, pending ? 48f : 24f), 0.5f);
            string speed = "Speed: " + CampaignSpeed.Label(step);
            if (h.IsMaxSpeed && h.LastTps > 0) speed += " (" + (h.LastTps / 1000.0).ToString("0.0") + "k moments/s)";
            ShadowText(new Rect(VW - 16f - 520f, rFaster.yMax + 8f, 520f, 24f), speed, cSpeed);
            if (pending) ShadowText(new Rect(VW - 16f - 520f, rFaster.yMax + 32f, 520f, 24f), "Time waits for your choice", new GUIStyle(cSpeed) { normal = { textColor = Gold } });

            // ---- bottom: the message, the meter, the four buttons ----
            CampaignBottom(pending, cButtons, out var rMeter);
            if (pending)
            {
                string msg = Cap(d.Place) + ":  “" + d.Message + "”";
                float mw = Mathf.Min(rMeter.width + 80f, cMsg.CalcSize(new GUIContent(msg)).x + 20f);
                Backing(new Rect((VW - mw) * 0.5f, rMeter.y - 42f, mw, 32f), 0.7f);
                ShadowText(new Rect(rMeter.x - 40f, rMeter.y - 46f, rMeter.width + 80f, 40f), msg, cMsg);
            }
            DrawMeter(rMeter, g);
            for (int b = 0; b < DecisionButtons.Count; b++) DrawDecisionButton(b, cButtons[b], d, pending, open);
            GUI.enabled = open;
        }

        void DrawMeter(Rect r, GameSession g)
        {
            Reg(r);
            float f = Mathf.Clamp01(g.PowerMilli / (float)g.Cfg.MaxPowerMilli);
            var old = GUI.color;
            if (Event.current.type == EventType.Repaint)
            {
                GUI.color = new Color(0.1f, 0.03f, 0.06f, 0.85f); GUI.DrawTexture(r, tBar);
                GUI.color = new Color(0.78f, 0.52f, 0.22f, 0.85f);
                if (f > 0.005f) GUI.DrawTexture(new Rect(r.x + 2f, r.y + 2f, Mathf.Max(10f, (r.width - 4f) * f), r.height - 4f), tBar);
            }
            GUI.color = old;
            var st = new GUIStyle(cMeter);
            ShadowText(r, "Miracle power " + (g.PowerMilli / 1000) + " / " + (g.Cfg.MaxPowerMilli / 1000), st);
        }

        void DrawDecisionButton(int b, Rect r, Decision d, bool pending, bool open)
        {
            var g = App.Host.Game;
            var old = GUI.color;
            if (pending && DecisionButtons.OptionOf(d, b) < 0)
            {
                // fewer than three miracles offered: no button at all in this place, only a faint note (Do Nothing stays fourth)
                ShadowText(new Rect(r.x, r.y + r.height * 0.5f - 12f, r.width, 24f), "no other miracle offered", new GUIStyle(gSmall) { alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(Muted.r, Muted.g, Muted.b, 0.5f) } });
                return;
            }
            Reg(r);
            if (!pending)
            {
                // nothing pending: dim and unobtrusive
                GUI.enabled = false;
                GUI.color = new Color(1f, 1f, 1f, 0.62f);
                GUI.Button(r, b < 3 ? "Miracle " + (b + 1) : "Do Nothing", cBtnDim);
                GUI.color = old; GUI.enabled = open;
                return;
            }
            int opt = DecisionButtons.OptionOf(d, b);
            var o = d.Options[opt];
            bool can = g.CanAfford(opt);
            if (Event.current.type == EventType.Repaint && can)
            {
                // a soft breathing glow around the live choices
                float pulse = 0.5f + 0.5f * Mathf.Sin(decisionAge * 3f + b * 0.7f);
                GUI.color = new Color(1f, 0.78f, 0.5f, 0.18f + 0.14f * pulse);
                GUI.DrawTexture(new Rect(r.x - 26f, r.y - 26f, r.width + 52f, r.height + 52f), tGlow, ScaleMode.StretchToFill);
                GUI.color = old;
            }
            GUI.enabled = open && can;
            if (!can) GUI.color = new Color(1f, 1f, 1f, 0.55f);
            if (GUI.Button(r, GUIContent.none, o.DoNothing ? gBtn : gBtnOn)) ChooseButton(b);
            var inner = Inset(r, 12f, 10f);
            float nh = Mathf.Min(48f, cOptName.CalcHeight(new GUIContent(o.Name), inner.width));
            GUI.Label(new Rect(inner.x, inner.y, inner.width, nh), o.Name, cOptName);
            GUI.Label(new Rect(inner.x, inner.y + nh + 2f, inner.width, inner.height - nh - 26f), o.Effect, cOptText);
            string cost = o.DoNothing ? "Free" : can ? "Costs " + o.Cost : "Costs " + o.Cost + ": not enough power";
            GUI.Label(new Rect(inner.x, inner.yMax - 22f, inner.width, 22f), cost, can ? cOptCost : cOptPoor);
            GUI.Label(new Rect(r.xMax - 30f, r.y + 6f, 22f, 18f), (b + 1).ToString(), cKey);
            GUI.color = old; GUI.enabled = open;
        }

        /// <summary>Where the speaking organ is in the world (its face, else its region centre), unscaled world coordinates.</summary>
        Vector3 SpeakerPos(int local)
        {
            for (int f = 0; f < App.Living.FaceCount; f++) if (App.Living.FaceRegion[f] == local) return App.Living.FacePosition(local, out _);
            return TargetPos(MiracleTarget.OfRegion(App.Host.W, local));
        }

        /// <summary>Attention without moving the camera: a breathing glow on the affected organ with its words beside it, or a
        /// trail of glowing beads at the screen edge pointing to it when it is off screen.</summary>
        void DrawAttention(Decision d)
        {
            if (d == null || cam == null || Event.current.type != EventType.Repaint && Event.current.type != EventType.Layout) return;
            int local = App.Host.W.LocalOfCompSafe(d.Comp);
            if (local < 0) return;
            var sp = cam.WorldToScreenPoint(SpeakerPos(local));
            var p = new Vector2(sp.x / ui, (Screen.height - sp.y) / ui);
            float pulse = 0.5f + 0.5f * Mathf.Sin(decisionAge * 3.2f);
            var old = GUI.color;
            float top = 150f, bottom = VH - 16f - 132f - 100f;
            bool on = sp.z > 0f && p.x > 40f && p.x < VW - 40f && p.y > 40f && p.y < VH - 40f;
            if (on)
            {
                if (Event.current.type == EventType.Repaint)
                {
                    float s = 170f + 50f * pulse;
                    GUI.color = new Color(1f, 0.7f, 0.42f, 0.32f + 0.22f * pulse);
                    GUI.DrawTexture(new Rect(p.x - s * 0.5f, p.y - s * 0.5f, s, s), tGlow);
                    float rs = 90f + 24f * pulse;
                    GUI.color = new Color(1f, 0.9f, 0.7f, 0.45f + 0.35f * pulse);
                    GUI.DrawTexture(new Rect(p.x - rs * 0.5f, p.y - rs * 0.5f, rs, rs), tRing);
                    GUI.color = old;
                }
                // the organ's words next to its face
                string said = "“" + d.Message + "”";
                float bw = Mathf.Min(440f, cBubble.CalcSize(new GUIContent(said)).x + 34f);
                float bh = cBubble.CalcHeight(new GUIContent(said), bw - 24f) + 16f;
                var br = new Rect(p.x + 70f, Mathf.Clamp(p.y - bh * 0.5f, top, Mathf.Max(top, bottom - bh)), bw, bh);
                if (br.xMax > VW - 16f) br.x = p.x - 70f - bw;
                br.x = Mathf.Clamp(br.x, 16f, VW - 16f - bw);
                GUI.Box(br, GUIContent.none, gCard);
                GUI.Label(Inset(br, 12f, 8f), said, cBubble);
                return;
            }
            if (Event.current.type != EventType.Repaint) return;
            // off screen (or behind the camera): beads at the edge in its direction
            var c = new Vector2(VW * 0.5f, VH * 0.5f);
            var dir = p - c; if (sp.z <= 0f) dir = -dir;
            if (dir.sqrMagnitude < 1e-4f) dir = Vector2.up;
            dir.Normalize();
            float mx = VW * 0.5f - 70f, my = VH * 0.5f - 90f;
            float t = Mathf.Min(Mathf.Abs(dir.x) > 1e-4f ? mx / Mathf.Abs(dir.x) : float.MaxValue, Mathf.Abs(dir.y) > 1e-4f ? my / Mathf.Abs(dir.y) : float.MaxValue);
            var edge = c + dir * t;
            for (int k = 0; k < 3; k++)
            {
                var q = edge - dir * (k * 30f + 6f * pulse);
                float s = (64f - k * 16f) * (0.9f + 0.2f * pulse);
                GUI.color = new Color(1f, 0.72f, 0.45f, (0.75f - k * 0.2f) * (0.6f + 0.4f * pulse));
                GUI.DrawTexture(new Rect(q.x - s * 0.5f, q.y - s * 0.5f, s, s), tGlow);
            }
            GUI.color = old;
            var lr = new Rect(Mathf.Clamp(edge.x - 140f, 16f, VW - 296f), Mathf.Clamp(edge.y + (dir.y > 0 ? -58f : 30f), top - 40f, VH - 60f), 280f, 26f);
            ShadowText(lr, d.Place, new GUIStyle(cStatus) { alignment = TextAnchor.MiddleCenter, normal = { textColor = Gold } });
        }

        // ------------------------------------------------------------------ first person (U3)

        string fpName, fpDoing; float fpRefresh;
        /// <summary>The first-person caption: the creature's name and one line of what it is doing (captures, tests).</summary>
        public string FirstPersonCaption => fpName == null ? null : fpName + ": " + fpDoing;

        /// <summary>The death fade (darkness over the world, under the buttons) and a soft dark rim while seeing through eyes.</summary>
        void DrawFirstPersonFade()
        {
            var fp = App.FirstPerson;
            if (fp.State == FirstPersonView.Phase.Off || Event.current.type != EventType.Repaint) return;
            var old = GUI.color;
            if (fp.Active)
            {
                // a soft round eye-rim: the world seen from inside a body
                GUI.color = new Color(0.02f, 0f, 0.01f, 0.55f);
                GUI.DrawTexture(new Rect(-VW * 0.08f, -VH * 0.12f, VW * 1.16f, VH * 1.24f), tVignette, ScaleMode.StretchToFill);
            }
            if (fp.Fade > 0.001f) { GUI.color = new Color(0.02f, 0f, 0.01f, fp.Fade); GUI.DrawTexture(new Rect(0, 0, VW, VH), tWhite); }
            GUI.color = old;
        }

        void DrawFirstPersonCaption()
        {
            var fp = App.FirstPerson;
            if (!fp.Active || fpName == null) return;
            float w = 640f, x = (VW - w) * 0.5f, y = 18f;
            Backing(new Rect(x + 80f, y, w - 160f, 50f), 0.55f);
            var nameSt = new GUIStyle(cName) { alignment = TextAnchor.UpperCenter, fontSize = 22 };
            ShadowText(new Rect(x, y, w, 28f), fp.Died ? fpName + " has died" : "Through the eyes of " + fpName, nameSt);
            var doSt = new GUIStyle(cStatus) { alignment = TextAnchor.UpperCenter, wordWrap = false, normal = { textColor = Cream } };
            if (!fp.Died) ShadowText(new Rect(x, y + 30f, w, 24f), Cap(fpDoing), doSt);
            ShadowText(new Rect(x, y + 54f, w, 20f), "Change View to step back  ·  drag to look round", new GUIStyle(gSmall) { alignment = TextAnchor.UpperCenter });
        }

        /// <summary>The selected creature's name and facts as plain text beside it (or under the life text when off screen).</summary>
        void DrawSelectedCreature()
        {
            if (selName == null || cam == null) return;
            var sel = App.Selection;
            Vector2 at = new Vector2(18f, 16f + 46f + 8f + 86f);
            bool beside = false;
            if (sel.Has && !sel.Dead && sel.Slot < App.Pop.Cap && App.Pop.Active[sel.Slot] != 0)
            {
                var sp = cam.WorldToScreenPoint(App.Pop.Pos[sel.Slot]);
                var p = new Vector2(sp.x / ui, (Screen.height - sp.y) / ui);
                if (sp.z > 0f && p.x > 0f && p.x < VW && p.y > 0f && p.y < VH) { at = new Vector2(p.x + 26f, p.y - 40f); beside = true; }
            }
            float wdt = 380f;
            var fs = cFacts ?? (cFacts = new GUIStyle(gText) { fontSize = 15, wordWrap = true, normal = { textColor = Cream } });
            string facts = (selFacts ?? "").Replace("  ·  ", "\n");
            float fh = fs.CalcHeight(new GUIContent(facts), wdt);
            if (beside) { at.x = Mathf.Clamp(at.x, 16f, VW - 16f - wdt); at.y = Mathf.Clamp(at.y, 150f, VH - 16f - 132f - 60f - fh); }
            Backing(new Rect(at.x, at.y, wdt * 0.8f, 28f + fh), 0.6f);
            ShadowText(new Rect(at.x, at.y, wdt, 26f), selName, cName);
            ShadowText(new Rect(at.x, at.y + 28f, wdt, fh), facts, fs);
        }

        // ------------------------------------------------------------------ Esc menu (O2)

        bool observerFromPause;

        void DrawCampaignPause()
        {
            Dim();
            var r = Centered(440, 470);
            Card(r, gModal);
            GUILayout.BeginArea(Inset(r, 30, 20));
            GUILayout.Label("Paused", gBig);
            GUILayout.Space(6);
            if (GUILayout.Button("Resume", gBtnBig, GUILayout.Height(44))) Resume();
            if (GUILayout.Button("Save", gBtnBig, GUILayout.Height(44))) SaveGame();
            if (GUILayout.Button("Load", gBtnBig, GUILayout.Height(44))) OpenLoad(GameScreen.Pause);
            if (GUILayout.Button("New life", gBtnBig, GUILayout.Height(44))) { ulong s = App.Host.Game.Cfg.Seed + 1; gameSeed = s.ToString(); NewCampaign(s); }
            if (GUILayout.Button("Observer mode", gBtnBig, GUILayout.Height(44))) { observerFromPause = true; screen = GameScreen.ObserverMenu; }
            if (GUILayout.Button("Controls", gBtnBig, GUILayout.Height(44))) helpOpen = true;
            if (GUILayout.Button("Quit to menu", gBtnBig, GUILayout.Height(44))) OpenMainMenu();
            GUILayout.EndArea();
        }

        static readonly string[][] CampaignHelpRows =
        {
            new[] { "Buttons", "" },
            new[] { "Change View", "whole world, then each organ that has formed (top left)" },
            new[] { "Slower / Faster", "from paused, through one moment every 20, 10 and 5 s, up to the fastest (top right)" },
            new[] { "Miracle 1-3", "when an organ calls for help: each shows what it does and its cost" },
            new[] { "Do Nothing", "let the creatures manage on their own; costs nothing" },
            new[] { "Mouse", "" },
            new[] { "left click", "a creature: its name and how it fares" },
            new[] { "drag", "pan (left or middle), rotate (right)" },
            new[] { "wheel", "zoom" },
            new[] { "Keys (optional)", "" },
            new[] { "1 ... 4", "answer a decision" },
            new[] { "Space", "pause / resume" },
            new[] { "- / =", "slower / faster" },
            new[] { "Tab, O", "change view, overview" },
            new[] { "WASD, Q/E, R/F, Z/X", "pan, rotate, tilt, zoom" },
            new[] { "Ctrl + S", "save" },
            new[] { "Esc", "this game's menu: save, load, new life, observer, controls, quit" },
            new[] { "U / L", "organ faces, biological or world names" },
        };
    }
}
