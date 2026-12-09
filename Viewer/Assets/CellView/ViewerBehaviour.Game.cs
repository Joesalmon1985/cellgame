using System.Collections.Generic;
using Cell.Sim;
using Cell.Sim.Game;
using UnityEngine;

namespace CellView
{
    /// <summary>Full-screen game shell screens (GAME_UI.md). None = the world with the HUD (game) or the experiment UI (preset).</summary>
    public enum GameScreen { None = 0, MainMenu = 1, ObserverMenu = 2, Pause = 3, Load = 4, EndOfLife = 5, Generating = 6 }

    /// <summary>The game shell around the viewer (GAME_UI.md): main menu, HUD, miracle toolbar, possession panel, alerts, stage
    /// cards, end-of-life screen, save/load and help. IMGUI drawn at a 900-pixel-high virtual resolution (scaled to the window).
    /// Player intervention reaches the kernel only through SimHost.Submit -> GameSession.Submit (applied at the next tick).</summary>
    public sealed partial class ViewerBehaviour
    {
        GameScreen screen;
        bool menuFromMain, helpOpen, wasPaused;
        public GameScreen CurrentScreen => screen;
        public bool HelpOpen => helpOpen;
        public readonly GameFeed Feed = new GameFeed();

        /// <summary>True when the hosted run is a game session and the experiment menu is not open: the game HUD and keys apply.</summary>
        bool IsGameView => App != null && App.Host.IsGame && !menuOpen;

        // miracle toolbar
        int armed = -1;
        readonly int[] option = new int[16];
        int blessValue = 500;
        Preview preview; MiracleTarget aim = MiracleTarget.None; float previewAge;
        // stage card, end of life, notices
        Stage lastStage = (Stage)255; float stageCard = 99f;
        bool endShown; float endDelay; List<string> endLines; bool endNatural;
        string notice; float noticeAge = 99f;
        // possession
        readonly List<PossessAction> possActions = new List<PossessAction>();
        readonly List<PanelLine> possLines = new List<PanelLine>();
        int possSlot = -1; float possRefresh; string lastOrder; bool lastOrderOk;
        // menus
        string gameSeed = "1"; bool sandboxChallenges = true;
        GameScreen loadBack = GameScreen.MainMenu;
        List<GameSaves.Entry> saves;
        GameSaves.AdultJob adultJob;
        Vector2 loadScroll, endScroll, helpScroll, possScroll, selScroll;
        float frameDt = 1f / 60f;
        // UI hit rects (virtual coordinates) of the last repaint, for world input
        List<Rect> uiRects = new List<Rect>(), uiNext = new List<Rect>();
        float ui = 1f, VW = 1600f, VH = 900f;

        public const int GuardianSpeed = 5, AdultSpeed = 7, LoadSpeed = 6;   // x4, x60, x15

        // ------------------------------------------------------------------ flow

        /// <summary>Starts hosting a game session (new, loaded or the adult start) at a speed index.</summary>
        public void StartGame(GameSession g, int speedIndex, string message)
        {
            helpOpen = false; screen = GameScreen.None; menuOpen = false; menuFromMain = false; GUIUtility.keyboardControl = 0;
            if (App.SameLayout(g.W)) App.RestartGame(g);
            else { App.Dispose(); App = ViewerApp.CreateGame(g); App.RefreshPanel(); }   // other compartments: new layout and routes
            App.Overlay.Mode = OverlayMode.Off;
            // U3: the campaign keeps its text (top) and button row (bottom) clear of the overview; other modes use the whole screen
            App.View.ClearTop = g.Cfg.DecisionsOn ? 0.17f : 0f; App.View.ClearBottom = g.Cfg.DecisionsOn ? 0.12f : 0f;
            App.View.Overview();
            App.Host.SpeedIndex = Mathf.Clamp(speedIndex, 0, SimHost.Speeds.Length - 1);
            App.Host.Paused = false;
            Feed.Clear(); endShown = false; endDelay = 0f; endLines = null; armed = -1; lastStage = (Stage)255;
            possSlot = -1; possActions.Clear(); possLines.Clear(); lastOrder = null;
            if (!string.IsNullOrEmpty(message)) Feed.Add(message, AlertLevel.Info, g.W.Tick);
            timelineCount = -1;
            if (g.Cfg.DecisionsOn) CampaignStart(g);   // U1: the seven-button campaign (ViewerBehaviour.Campaign.cs)
        }

        public void NewGame(GameMode mode, ulong seed, bool challenges = true)
        {
            if (mode == GameMode.Guardian) { NewCampaign(seed); return; }   // U1: Guardian is the checkpoint campaign
            var g = GameSession.New(new GameConfig { Mode = mode, Seed = seed, Challenges = challenges });
            StartGame(g, GuardianSpeed, mode + " game, seed " + seed + ": one founding cell in the womb");
        }

        public void StartAdultCrisis()
        {
            var g = GameSaves.TryLoadAdult(out string why);
            if (g != null) { StartGame(g, AdultSpeed, "Adult crisis start: age 25, the trials of adulthood lie ahead"); return; }
            Debug.Log("CellView: no adult save (" + why + "), generating one");
            adultJob = new GameSaves.AdultJob();
            screen = GameScreen.Generating;
        }

        public void OpenMainMenu()
        {
            screen = GameScreen.MainMenu; menuOpen = false; helpOpen = false; armed = -1;
            if (App != null) App.Host.Paused = true;
        }

        void OpenPause() { wasPaused = App.Host.Paused; App.Host.Paused = true; screen = GameScreen.Pause; armed = -1; }
        void Resume() { screen = GameScreen.None; App.Host.Paused = wasPaused; }
        void OpenLoad(GameScreen back) { saves = GameSaves.List(); loadBack = back; screen = GameScreen.Load; }

        void LoadFrom(string path)
        {
            try { var g = GameSaves.Load(path); StartGame(g, LoadSpeed, "Loaded " + System.IO.Path.GetFileName(path)); App.Host.Paused = true; Notice("Loaded. Press Space to continue."); }
            catch (System.Exception e) { Notice("Could not load " + System.IO.Path.GetFileName(path) + ": " + e.Message); }
        }

        public string SaveGame()
        {
            if (!App.Host.IsGame) return null;
            try { string p = GameSaves.Save(App.Host.Game); Notice("Saved to " + p); return p; }
            catch (System.Exception e) { Notice("Save failed: " + e.Message); return null; }
        }

        void Notice(string text) { notice = text; noticeAge = 0f; }

        ulong SeedValue() { ulong.TryParse(gameSeed, out ulong s); return s; }

        // ------------------------------------------------------------------ input

        /// <summary>Game shell keys. Returns true when a screen or overlay has the input (no world input this frame).</summary>
        bool GameKeys()
        {
            float dt = Time.unscaledDeltaTime;
            if (screen == GameScreen.MainMenu || screen == GameScreen.ObserverMenu || screen == GameScreen.Generating) App.View.Rotate(dt * 3f, 0f);   // slow orbit behind the menu
            bool typing = GUIUtility.keyboardControl != 0;
            if (!typing && (Input.GetKeyDown(KeyCode.F1) || (IsGameView && Input.GetKeyDown(KeyCode.H)))) helpOpen = !helpOpen;
            if (helpOpen) { if (Input.GetKeyDown(KeyCode.Escape)) helpOpen = false; return true; }
            if (screen != GameScreen.None)
            {
                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    if (screen == GameScreen.Pause) Resume();
                    else if (screen == GameScreen.Load) screen = loadBack;
                    else if (screen == GameScreen.ObserverMenu) { screen = observerFromPause ? GameScreen.Pause : GameScreen.MainMenu; observerFromPause = false; }
                    else if (screen == GameScreen.EndOfLife) screen = GameScreen.None;
                }
                return true;
            }
            if (!IsGameView) return false;
            if (IsCampaign) return CampaignKeys();   // U1: campaign keys (ViewerBehaviour.Campaign.cs)
            var h = App.Host;
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (armed >= 0) armed = -1;
                else if (App.Selection.Has || App.SelectedRegion >= 0) { App.Selection.Clear(); App.SelectedRegion = -1; }
                else OpenPause();
                return true;
            }
            if (Input.GetKeyDown(KeyCode.Space) && h.Paused) h.ClearAlertStop();
            if (Input.GetKeyDown(KeyCode.Y)) h.StartForward(SimHost.Forward.NextYear);
            if (Input.GetKeyDown(KeyCode.T)) h.OnAlert = (SimHost.AlertPolicy)(((int)h.OnAlert + 2) % 3);
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            if (ctrl && Input.GetKeyDown(KeyCode.S)) { SaveGame(); return true; }
            if (CanCast)
            {
                for (int i = 0; i < Miracles.Keys.Length; i++) if (Input.GetKeyDown(Miracles.Keys[i])) Arm(armed == i ? -1 : i);
                if (Input.GetKeyDown(KeyCode.P)) Arm(armed == 9 ? -1 : 9);
                if (armed >= 0 && Input.GetKeyDown(KeyCode.Tab)) { var p = Miracles.Toolbar[armed]; int n = Miracles.OptionCount(p); if (n > 0) option[(int)p] = (option[(int)p] + 1) % n; previewAge = 0f; }
                if (armed >= 0 && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))) Cast();
                if (Input.GetKeyDown(KeyCode.Backspace) && h.W.PossessedCell >= 0) SubmitTracked(Possession.Release(), -1);
            }
            return false;
        }

        bool CanCast => App.Host.IsGame && App.Host.Game.Cfg.Mode != GameMode.Observer && !App.Host.Game.Cfg.DecisionsOn && !App.Host.Game.Ended;   // O1: never in the campaign

        void Arm(int i) { armed = i; previewAge = 0f; }

        /// <summary>World click (after selection): Shift+click with an armed power casts at the new target.</summary>
        void OnWorldClick()
        {
            previewAge = 0f;
            if (IsGameView && armed >= 0 && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))) { UpdatePreview(); Cast(); }
        }

        bool OverGameUi()
        {
            if (screen != GameScreen.None || helpOpen) return true;
            var m = Input.mousePosition;
            var p = new Vector2(m.x / ui, (Screen.height - m.y) / ui);
            for (int i = 0; i < uiRects.Count; i++) if (uiRects[i].Contains(p)) return true;
            return false;
        }

        // ------------------------------------------------------------------ miracles

        public MiracleTarget CurrentTarget()
        {
            var w = App.Host.W; var sel = App.Selection;
            if (sel.Has && !sel.Dead && sel.Slot < w.HighWater && w.IsAlive(sel.Slot) && App.Host.Obs.Uid[sel.Slot] == sel.Uid) return MiracleTarget.OfCell(w, sel.Slot);
            if (App.SelectedRegion >= 0) return MiracleTarget.OfRegion(w, App.SelectedRegion);
            return MiracleTarget.None;
        }

        void UpdatePreview()
        {
            if (armed < 0 || !App.Host.IsGame) return;
            var p = Miracles.Toolbar[armed];
            aim = CurrentTarget();
            if (!aim.Any) { preview = new Preview { Valid = false, Reason = "click an organ or a creature to aim", Effect = "" }; return; }
            preview = App.Host.PreviewOf(Miracles.Build(p, aim, option[(int)p], blessValue));
        }

        /// <summary>Casts the armed power at the current target: validated by the preview, then submitted (applied at the start
        /// of the next tick); the outcome arrives through SimHost.Results.</summary>
        public void Cast()
        {
            if (armed < 0 || !CanCast) return;
            var p = Miracles.Toolbar[armed];
            UpdatePreview();
            if (!preview.Valid) { Feed.Add(Miracles.Name(p) + " cannot be cast: " + preview.Reason, AlertLevel.Warning, App.Host.Tick); return; }
            var c = Miracles.Build(p, aim, option[(int)p], blessValue);
            SubmitTracked(c, aim.IsCell ? aim.Cell : -1);
            if (p == Power.Possess) armed = -1;
        }

        void SubmitTracked(Command c, int slot)
        {
            var h = App.Host;
            h.Submit(c);
            var t = c.Cell >= 0 ? MiracleTarget.OfCell(h.W, c.Cell) : MiracleTarget.OfRegion(h.W, h.W.LocalOfCompSafe(c.Comp));
            if (c.Power != Power.Order && c.Power != Power.Release) Feed.Bursts.Add(new GameFeed.Burst { Slot = slot, Pos = TargetPos(t), Waiting = true, Cmd = c, Color = new Color(1f, 0.95f, 0.85f) });
            if (h.Paused) Feed.Add((c.Power == Power.Order ? "Order " + Miracles.RuleLabel(c.Param) : Miracles.Name(c.Power)) + " queued: it acts when the next tick runs (Space to resume, N to step)", AlertLevel.Info, h.Tick);
        }

        Vector3 TargetPos(MiracleTarget t)
        {
            if (t.IsCell && t.Cell < App.Pop.Cap && App.Pop.Active[t.Cell] != 0) return App.Pop.Pos[t.Cell];
            if (t.Local >= 0 && t.Local < App.Layout.Regions.Length)
            {
                var r = App.Layout.Regions[t.Local];
                var c = r.IsRim ? App.Layout.OutlinePoint(-Mathf.PI * 0.5f, 0.97f) : r.Center;
                return new Vector3(c.x, App.Layout.HeightAt(c.x, c.y) + 1f, c.y);
            }
            return Vector3.zero;
        }

        // ------------------------------------------------------------------ per frame

        void GameAfterFrame()
        {
            float dt = Time.unscaledDeltaTime;
            frameDt = Mathf.Lerp(frameDt, dt, 0.05f);
            Feed.Update(dt);
            noticeAge += dt;
            // U3: a death seen from inside is not covered by a stage title card; the card waits until the view has returned
            if (App.FirstPerson.State == FirstPersonView.Phase.Dying || (App.FirstPerson.State == FirstPersonView.Phase.Leaving && App.FirstPerson.Died)) stageCard = Mathf.Min(stageCard, 0f);
            else stageCard += dt;
            if (screen == GameScreen.Generating && adultJob != null && adultJob.Done)
            {
                string err = adultJob.Error; adultJob = null;
                var g = err == null ? GameSaves.TryLoadAdult(out err) : null;
                if (g != null) StartGame(g, AdultSpeed, "Adult crisis start: age 25, the trials of adulthood lie ahead");
                else { OpenMainMenu(); Notice("Could not prepare the adult start: " + err); }
            }
            var h = App.Host;
            if (!h.IsGame) return;
            var gs = h.Game;
            for (int i = 0; i < h.Alerts.Count; i++) { var a = h.Alerts[i]; Feed.Add(a.Text, a.Level, a.Tick, a.Pause); }
            h.Alerts.Clear();
            for (int i = 0; i < h.Results.Count; i++)
            {
                var c = h.Results[i];
                string text = Miracles.ResultText(c);
                Feed.Add(text, c.Status == CmdStatus.Done ? AlertLevel.Info : AlertLevel.Warning, c.Tick);
                if (c.Power == Power.Order) { lastOrder = text; lastOrderOk = c.Status == CmdStatus.Done; }
            }
            h.Results.Clear();
            if (gs.Stage != lastStage) { lastStage = gs.Stage; stageCard = 0f; }
            cam.backgroundColor = Stages.Background(gs.Stage);
            // possession: select and follow the possessed creature; its actions and inspector
            int ps = h.W.PossessedCell;
            if (ps != possSlot)
            {
                possSlot = ps; possRefresh = 0f; lastOrder = null;
                if (ps >= 0 && ps < App.Pop.Cap && App.Pop.Active[ps] != 0) { App.Selection.Select(ps, App.Pop.SlotUid[ps]); App.Selection.Follow = true; App.SelectedRegion = -1; App.RefreshPanel(); }
            }
            if (ps >= 0)
            {
                possRefresh -= dt;
                if (possRefresh <= 0f && h.W.IsAlive(ps)) { possRefresh = 0.25f; Possession.Actions(h.W, ps, possActions); CreatureInspector.Build(h.W, h.Obs, App.Terms, ps, possLines); }
            }
            previewAge -= dt;
            if (armed >= 0 && previewAge <= 0f) { previewAge = 0.2f; UpdatePreview(); }
            if (gs.Ended && !endShown)
            {
                endDelay += dt;
                if (endDelay > 1.5f || h.FastForward != SimHost.Forward.None)
                {
                    endShown = true; screen = GameScreen.EndOfLife; armed = -1; endLines = gs.Report(); endScroll = Vector2.zero;
                    endNatural = gs.DeathKind().StartsWith("natural");
                }
            }
            if (gs.Cfg.DecisionsOn) CampaignFrame(dt);
        }

        // ------------------------------------------------------------------ styles

        GUIStyle gSpeed, gSpeedOn, gSmallBright, gCard, gModal, gBtn, gBtnOn, gBtnBig, gText, gSmall, gTitle, gHuge, gBig, gGold, gWarn, gCrit, gGood, gField, gChip, gCenter;
        Texture2D tCard, tModal, tBtn, tBtnHover, tBtnOn, tBar, tGlow, tRing, tVignette, tWhite;
        static readonly Color Cream = new Color(1f, 0.93f, 0.87f), Gold = new Color(1f, 0.83f, 0.47f), Rose = new Color(1f, 0.55f, 0.55f),
            Crimson = new Color(1f, 0.38f, 0.36f), Leaf = new Color(0.6f, 0.92f, 0.62f), Muted = new Color(0.86f, 0.74f, 0.72f);

        static Texture2D Rounded(Color fill, Color edge, int radius)
        {
            int size = radius * 2 + 4;
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color[size * size];
            float half = size * 0.5f, inner = half - radius;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Abs(x + 0.5f - half) - inner), dy = Mathf.Max(0f, Mathf.Abs(y + 0.5f - half) - inner);
                    float d = Mathf.Sqrt(dx * dx + dy * dy);          // distance past the inner box
                    float a = Mathf.Clamp01(radius - d + 0.5f);          // anti-aliased outer edge
                    float e = Mathf.Clamp01(1.5f - Mathf.Abs(radius - 1.2f - d));   // soft rim
                    var c = Color.Lerp(fill, edge, e * edge.a); c.a = a * Mathf.Max(fill.a, e * edge.a);
                    px[y * size + x] = c;
                }
            t.SetPixels(px); t.Apply();
            return t;
        }

        static Texture2D Radial(int size, System.Func<float, float> alpha)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                    px[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha(Mathf.Sqrt(dx * dx + dy * dy))));
                }
            t.SetPixels(px); t.Apply();
            return t;
        }

        void GameStyles()
        {
            if (gCard != null) return;
            tCard = Rounded(new Color(0.11f, 0.04f, 0.07f, 0.86f), new Color(1f, 0.72f, 0.66f, 0.28f), 12);
            tModal = Rounded(new Color(0.13f, 0.05f, 0.08f, 0.96f), new Color(1f, 0.78f, 0.6f, 0.45f), 18);
            tBtn = Rounded(new Color(0.30f, 0.11f, 0.17f, 0.95f), new Color(1f, 0.7f, 0.65f, 0.25f), 9);
            tBtnHover = Rounded(new Color(0.42f, 0.16f, 0.23f, 0.97f), new Color(1f, 0.8f, 0.7f, 0.45f), 9);
            tBtnOn = Rounded(new Color(0.72f, 0.33f, 0.36f, 0.98f), new Color(1f, 0.9f, 0.75f, 0.7f), 9);
            tBar = Rounded(Color.white, new Color(1f, 1f, 1f, 0f), 4);
            tGlow = Radial(64, d => Mathf.Pow(Mathf.Clamp01(1f - d), 2f));
            tRing = Radial(64, d => Mathf.Exp(-Mathf.Pow((d - 0.78f) / 0.1f, 2f)));
            tVignette = Radial(64, d => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 1.42f, d)));
            tWhite = new Texture2D(1, 1) { hideFlags = HideFlags.DontSave }; tWhite.SetPixel(0, 0, Color.white); tWhite.Apply();
            gCard = new GUIStyle { normal = { background = tCard }, border = new RectOffset(14, 14, 14, 14), padding = new RectOffset(14, 14, 10, 10) };
            gModal = new GUIStyle(gCard) { normal = { background = tModal }, border = new RectOffset(20, 20, 20, 20), padding = new RectOffset(26, 26, 20, 20) };
            gBtn = new GUIStyle
            {
                normal = { background = tBtn, textColor = Cream }, hover = { background = tBtnHover, textColor = Color.white }, active = { background = tBtnOn, textColor = Color.white },
                border = new RectOffset(10, 10, 10, 10), padding = new RectOffset(8, 8, 4, 5), margin = new RectOffset(3, 3, 3, 3), alignment = TextAnchor.MiddleCenter, fontSize = 14, wordWrap = true, richText = true,
            };
            gBtnOn = new GUIStyle(gBtn) { normal = { background = tBtnOn, textColor = Color.white }, hover = { background = tBtnOn, textColor = Color.white } };
            gSpeed = new GUIStyle(gBtn) { wordWrap = false, fontSize = 13, padding = new RectOffset(2, 2, 4, 5) };
            gSpeedOn = new GUIStyle(gBtnOn) { wordWrap = false, fontSize = 13, padding = new RectOffset(2, 2, 4, 5) };
            gBtnBig = new GUIStyle(gBtn) { fontSize = 18, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(18, 12, 6, 7) };
            gText = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true, richText = true, normal = { textColor = Cream } };
            gSmall = new GUIStyle(gText) { fontSize = 13, normal = { textColor = Muted } };
            gSmallBright = new GUIStyle(gText) { fontSize = 14 };
            gCenter = new GUIStyle(gText) { alignment = TextAnchor.MiddleCenter };
            gTitle = new GUIStyle(gText) { fontSize = 21, fontStyle = FontStyle.Bold, normal = { textColor = Gold } };
            gBig = new GUIStyle(gText) { fontSize = 44, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Gold } };
            gHuge = new GUIStyle(gBig) { fontSize = 56 };
            gGold = new GUIStyle(gText) { normal = { textColor = Gold } };
            gWarn = new GUIStyle(gText) { normal = { textColor = new Color(1f, 0.78f, 0.45f) } };
            gCrit = new GUIStyle(gText) { fontStyle = FontStyle.Bold, normal = { textColor = Crimson } };
            gGood = new GUIStyle(gText) { normal = { textColor = Leaf } };
            gField = new GUIStyle(GUI.skin.textField) { fontSize = 17, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(8, 8, 4, 4) };
            gChip = new GUIStyle(gBtn) { fontSize = 13, padding = new RectOffset(10, 10, 2, 3), margin = new RectOffset(6, 0, 4, 0), wordWrap = false, stretchWidth = false };
        }

        // ------------------------------------------------------------------ drawing helpers

        void Reg(Rect r) { if (Event.current.type == EventType.Repaint) uiNext.Add(r); }
        void Card(Rect r, GUIStyle st = null) { GUI.Box(r, GUIContent.none, st ?? gCard); Reg(r); }
        static Rect Inset(Rect r, float x, float y) => new Rect(r.x + x, r.y + y, r.width - 2 * x, r.height - 2 * y);

        void Bar(float value, Color c, float height = 12f)
        {
            var r = GUILayoutUtility.GetRect(10f, height, GUILayout.ExpandWidth(true));
            var old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.12f); GUI.DrawTexture(r, tBar);
            GUI.color = c; if (value > 0.005f) GUI.DrawTexture(new Rect(r.x, r.y, Mathf.Max(8f, r.width * Mathf.Clamp01(value)), r.height), tBar);
            GUI.color = old;
        }

        static Color ConditionColor(int c) => c >= 60 ? Leaf : c >= 30 ? new Color(1f, 0.8f, 0.4f) : Crimson;

        GUIStyle LevelStyle(AlertLevel l) => l == AlertLevel.Critical ? gCrit : l == AlertLevel.Warning ? gWarn : gText;

        void Dim(float a = 0.55f) { var old = GUI.color; GUI.color = new Color(0.02f, 0f, 0.01f, a); GUI.DrawTexture(new Rect(0, 0, VW, VH), tWhite); GUI.color = old; }

        // ------------------------------------------------------------------ OnGUI

        /// <summary>Draws the game shell. Returns false when the experiment UI should draw instead (preset run, no screen open).</summary>
        bool GameOnGUI()
        {
            bool game = App.Host.IsGame;
            if (Event.current.type == EventType.Repaint) uiNext.Clear();
            if (screen == GameScreen.None && !helpOpen && (!game || menuOpen))
            {
                if (Event.current.type == EventType.Repaint) { uiRects.Clear(); }
                return false;
            }
            GameStyles();
            ui = Mathf.Clamp(Screen.height / 900f, 0.7f, 3f);
            VW = Screen.width / ui; VH = Screen.height / ui;
            var oldM = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(ui, ui, 1f));
            bool hud = game && screen != GameScreen.MainMenu && screen != GameScreen.ObserverMenu && screen != GameScreen.Generating && !(screen == GameScreen.Load && loadBack == GameScreen.MainMenu);
            if (hud)
            {
                bool modal = screen != GameScreen.None || helpOpen;
                DrawVignette();
                DrawBursts();
                GUI.enabled = !modal;
                if (IsCampaign) { DrawCampaign(); DrawStageCard(); }   // U1: seven buttons and plain text (ViewerBehaviour.Campaign.cs)
                else
                {
                    DrawHud();
                    DrawTrials();
                    DrawSidePanel();
                    DrawPlayback();
                    if (CanCast) { DrawToolbar(); if (armed >= 0) DrawPreview(); }
                    DrawStageCard();
                    DrawAlertBanner();
                }
                GUI.enabled = true;
            }
            switch (screen)
            {
                case GameScreen.MainMenu: DrawMainMenu(); break;
                case GameScreen.ObserverMenu: DrawObserverMenu(); break;
                case GameScreen.Pause: if (IsCampaign) DrawCampaignPause(); else DrawPauseMenu(); break;
                case GameScreen.Load: DrawLoad(); break;
                case GameScreen.EndOfLife: DrawEnd(); break;
                case GameScreen.Generating: DrawGenerating(); break;
            }
            if (helpOpen) DrawHelp();
            DrawNotice();
            GUI.matrix = oldM;
            if (Event.current.type == EventType.Repaint) { var t = uiRects; uiRects = uiNext; uiNext = t; }
            return true;
        }

        void DrawVignette()
        {
            if (Event.current.type != EventType.Repaint) return;
            var c = Stages.Tint(App.Host.Game.Stage); c.a = 0.22f;
            var old = GUI.color; GUI.color = c;
            GUI.DrawTexture(new Rect(-VW * 0.1f, -VH * 0.1f, VW * 1.2f, VH * 1.2f), tVignette, ScaleMode.StretchToFill);
            GUI.color = old;
        }

        void DrawBursts()
        {
            if (Event.current.type != EventType.Repaint || cam == null) return;
            var old = GUI.color;
            foreach (var b in Feed.Bursts)
            {
                var pos = b.Slot >= 0 && b.Slot < App.Pop.Cap && App.Pop.Active[b.Slot] != 0 ? App.Pop.Pos[b.Slot] : b.Pos;
                var sp = cam.WorldToScreenPoint(pos);
                if (sp.z <= 0f) continue;
                var p = new Vector2(sp.x / ui, (Screen.height - sp.y) / ui);
                if (b.Waiting)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(b.Age * 5f);
                    float s = 46f + 10f * pulse;
                    GUI.color = new Color(1f, 0.95f, 0.8f, 0.55f + 0.3f * pulse);
                    GUI.DrawTexture(new Rect(p.x - s * 0.5f, p.y - s * 0.5f, s, s), tRing);
                    continue;
                }
                float k = Mathf.Clamp01(b.Age / b.Life);
                float size = Mathf.Lerp(30f, 220f, Mathf.Sqrt(k));
                var c = b.Color;
                GUI.color = new Color(c.r, c.g, c.b, (1f - k) * 0.85f);
                GUI.DrawTexture(new Rect(p.x - size * 0.5f, p.y - size * 0.5f, size, size), tGlow);
                GUI.color = new Color(c.r, c.g, c.b, (1f - k));
                float rs = size * 0.8f;
                GUI.DrawTexture(new Rect(p.x - rs * 0.5f, p.y - rs * 0.5f, rs, rs), tRing);
            }
            GUI.color = old;
        }

        string RateText()
        {
            var h = App.Host;
            string ms = (frameDt * 1000f).ToString("0.0") + " ms/frame";
            if (h.Paused) return "paused · " + ms;
            if (h.FastForward != SimHost.Forward.None) return "fast-forward " + (h.LastTps / 1000.0).ToString("0.0") + "k ticks/s · " + ms;
            if (h.IsMaxSpeed) return "max " + (h.LastTps / 1000.0).ToString("0.0") + "k ticks/s · " + ms;
            return Playback.Label(h.SpeedIndex) + (h.SpeedTps < 1f ? " (1 tick / " + (1f / h.SpeedTps).ToString("0.#") + " s)" : " (" + h.SpeedTps.ToString("0") + " ticks/s)") + " · " + ms;
        }

        void DrawHud()
        {
            var h = App.Host; var g = h.Game; var w = h.W;
            var r = new Rect(14, 14, 400, 196);
            Card(r);
            GUILayout.BeginArea(Inset(r, 16, 10));
            GUILayout.BeginHorizontal();
            string age = w.Tick < GameTime.BirthTick ? "Gestation, day " + (w.Tick / Budget.TicksPerDay) + " of " + (GameTime.BirthTick / Budget.TicksPerDay) : "Age " + GameTime.AgeText(w);
            GUILayout.Label(age, gTitle);
            GUILayout.FlexibleSpace();
            var oc = GUI.backgroundColor; GUI.backgroundColor = Stages.Tint(g.Stage);
            string stageName = Stages.Name(g.Stage);
            GUILayout.Label(stageName, gChip, GUILayout.Width(gChip.CalcSize(new GUIContent(stageName)).x));   // never wraps, even in a narrow window
            GUI.backgroundColor = oc;
            GUILayout.EndHorizontal();
            int min = w.Tick % Budget.TicksPerDay;
            GUILayout.Label("day " + (w.Tick / Budget.TicksPerDay) + "  " + (min / 60).ToString("00") + ":" + (min % 60).ToString("00") + "   ·   " + w.Live.ToString("N0") + " creatures   ·   " + g.Cfg.Mode + ", seed " + g.Cfg.Seed, gSmall);
            var v = g.V;
            GUILayout.Label("Condition <b>" + v.Condition + "</b>" + (string.IsNullOrEmpty(v.Weakest) ? "" : "   weakest: " + v.Weakest), gText);
            Bar(v.Condition / 100f, ConditionColor(v.Condition));
            if (g.Cfg.Mode == GameMode.Guardian) { GUILayout.Label("Miracle power <b>" + (g.PowerMilli / 1000) + "</b> / " + (g.Cfg.MaxPowerMilli / 1000), gText); Bar(g.PowerMilli / (float)g.Cfg.MaxPowerMilli, Gold); }
            else GUILayout.Label(g.Cfg.Mode == GameMode.Sandbox ? "Sandbox: miracles cost nothing" : "Observer: no miracles, just watch", gText);
            GUILayout.Label(RateText(), gSmall);
            GUILayout.EndArea();
        }

        void DrawTrials()
        {
            var h = App.Host; var g = h.Game; var w = h.W;
            var r = new Rect(VW - 14 - 430, 14, 430, 250);
            Card(r);
            GUILayout.BeginArea(Inset(r, 16, 10));
            GUILayout.Label("Trials", gTitle);
            int n = 0;
            foreach (var c in g.Active())
            {
                n++;
                GUILayout.Label("<b>" + c.Name + "</b> now: " + c.Describe() + "  (ends in " + Span(c.End - w.Tick) + ")", gCrit);
            }
            var nx = g.Next();
            if (nx != null && w.Tick >= nx.Warn) GUILayout.Label("<b>Omen:</b> " + nx.Name + " in " + Span(nx.Start - w.Tick) + ". " + nx.Describe(), gWarn);
            else if (nx != null) GUILayout.Label((n == 0 ? "All is calm. " : "") + "Next omen in " + Span(nx.Warn - w.Tick) + ".", gSmall);
            else if (n == 0) GUILayout.Label(g.Plan.Count == 0 ? "No trials in this game." : "No more trials are planned.", gSmall);
            GUILayout.Space(4);
            GUILayout.Label("Messages", gTitle);
            for (int i = Feed.Toasts.Count - 1; i >= 0 && i >= Feed.Toasts.Count - 5; i--)
            {
                var t = Feed.Toasts[i];
                float a = Mathf.Clamp01((t.Life - t.Age) / 1.5f);
                var old = GUI.color; GUI.color = new Color(1f, 1f, 1f, 0.35f + 0.65f * a);
                GUILayout.Label((t.Level == AlertLevel.Critical ? "<b>! </b>" : "") + GameSession.TickText(t.AtTick) + "  " + t.Text + (t.Repeats > 0 ? "  <size=12>(x" + (t.Repeats + 1) + ")</size>" : ""), LevelStyle(t.Level));
                GUI.color = old;
            }
            if (Feed.Toasts.Count == 0) GUILayout.Label("No new messages.", gSmall);
            GUILayout.EndArea();
        }

        static string Span(int ticks)
        {
            if (ticks < 0) ticks = 0;
            if (ticks >= GameTime.TicksPerYear) return (ticks / (float)GameTime.TicksPerYear).ToString("0.0") + " years";
            if (ticks >= Budget.TicksPerDay) return (ticks / (float)Budget.TicksPerDay).ToString("0.0") + " days (" + (ticks * 365L / GameTime.TicksPerYear) + " life-days)";
            return (ticks / 60) + " h " + (ticks % 60) + " min";
        }

        Rect SideRect => new Rect(VW - 14 - 430, 14 + 250 + 8, 430, Mathf.Max(120f, VH - (14 + 250 + 8) - 134));

        void DrawSidePanel()
        {
            var h = App.Host; var w = h.W;
            if (w.PossessedCell >= 0) { DrawPossession(); return; }
            var sel = App.Selection;
            var r = SideRect;
            if (!sel.Has && App.SelectedRegion < 0)
            {
                var hint = new Rect(r.x, r.y, r.width, 64);
                Card(hint);
                GUILayout.BeginArea(Inset(hint, 16, 10));
                GUILayout.Label(CanCast ? "Click an organ or a creature to inspect it and aim a miracle (F2-F11)." : "Click an organ or a creature to inspect it.", gSmall);
                GUILayout.EndArea();
                return;
            }
            Card(r);
            GUILayout.BeginArea(Inset(r, 14, 10));
            GUILayout.BeginHorizontal();
            if (sel.Has) { if (GUILayout.Button(sel.Follow ? "Following (C)" : "Follow (C)", sel.Follow ? gBtnOn : gBtn, GUILayout.Height(28))) sel.Follow = !sel.Follow; }
            else if (GUILayout.Button("Look at it", gBtn, GUILayout.Height(28))) App.LookAtRegion(App.SelectedRegion);
            if (sel.Has && !sel.Dead && CanCast && GUILayout.Button("Possess (P)", gBtn, GUILayout.Height(28))) { Arm(9); UpdatePreview(); Cast(); }
            if (GUILayout.Button("Clear (Esc)", gBtn, GUILayout.Height(28))) { sel.Clear(); App.SelectedRegion = -1; }
            GUILayout.EndHorizontal();
            selScroll = GUILayout.BeginScrollView(selScroll);
            DrawLines(sel.Has ? sel.Lines : App.RegionLines, r.width - 36f);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void DrawPossession()
        {
            var h = App.Host; var w = h.W; int ps = w.PossessedCell;
            var r = SideRect;
            Card(r);
            GUILayout.BeginArea(Inset(r, 14, 10));
            var td = w.Reg.TypeById[w.TypeIdOf(ps)];
            GUILayout.Label("Possessed: " + App.Terms.Type(td != null ? td.Name : "creature"), gTitle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Release (Backspace)", gBtn, GUILayout.Height(30))) SubmitTracked(Possession.Release(), -1);
            var sel = App.Selection;
            bool following = sel.Has && sel.Slot == ps && sel.Follow;
            if (GUILayout.Button(following ? "Camera follows" : "Follow", following ? gBtnOn : gBtn, GUILayout.Height(30)))
            {
                if (!(sel.Has && sel.Slot == ps)) { sel.Select(ps, App.Pop.SlotUid[ps]); App.SelectedRegion = -1; }
                sel.Follow = !following;
            }
            GUILayout.EndHorizontal();
            GUILayout.Label("Order one action per tick (cost " + h.Game.Cfg.OrderCost + "). The creature still needs ATP, materials, space and a niche; a refused order costs nothing.", gSmall);
            if (lastOrder != null) GUILayout.Label(lastOrder, lastOrderOk ? gGood : gWarn);
            possScroll = GUILayout.BeginScrollView(possScroll);
            GUILayout.Label("Actions", gGold);
            for (int i = 0; i < possActions.Count; i += 2)
            {
                GUILayout.BeginHorizontal();
                for (int k = i; k < i + 2 && k < possActions.Count; k++)
                    if (GUILayout.Button(possActions[k].Label, gBtn, GUILayout.Height(30), GUILayout.Width((r.width - 50f) * 0.5f))) SubmitTracked(Possession.Order(possActions[k].RuleId), -1);
                GUILayout.EndHorizontal();
            }
            if (possActions.Count == 0) GUILayout.Label("This creature has no actions.", gSmall);
            GUILayout.Label("wear " + w.WearOf(ps) + " of " + Budget.DamageMax + " (permanent), damage " + w.DamageOf(ps), gSmall);
            DrawLines(possLines, r.width - 36f);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void DrawPlayback()
        {
            var h = App.Host;
            float wdt = Mathf.Min(VW - 28f, 1290f);
            var r = new Rect((VW - wdt) * 0.5f, VH - 58, wdt, 48);
            Card(r);
            GUILayout.BeginArea(Inset(r, 8, 5));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(h.Paused ? "Play" : "Pause", h.Paused ? gBtnOn : gBtn, GUILayout.Width(66), GUILayout.Height(32))) { if (h.Paused) h.ClearAlertStop(); h.Paused = !h.Paused; }
            if (GUILayout.Button("Step", gBtn, GUILayout.Width(52), GUILayout.Height(32))) h.RequestStep();
            if (speedNames == null || speedNames.Length != SimHost.Speeds.Length) { speedNames = new string[SimHost.Speeds.Length]; for (int i = 0; i < speedNames.Length; i++) speedNames[i] = Playback.Label(i); }
            for (int i = 0; i < speedNames.Length; i++)
                if (GUILayout.Button(speedNames[i], i == h.SpeedIndex ? gSpeedOn : gSpeed, GUILayout.Width(52), GUILayout.Height(32))) h.SpeedIndex = i;
            GUILayout.Space(6);
            if (GUILayout.Button("Next alert (K)", h.FastForward == SimHost.Forward.NextAlert ? gBtnOn : gBtn, GUILayout.Width(112), GUILayout.Height(32))) h.StartForward(SimHost.Forward.NextAlert);
            if (GUILayout.Button("Day (J)", h.FastForward == SimHost.Forward.NextDay ? gBtnOn : gBtn, GUILayout.Width(66), GUILayout.Height(32))) h.StartForward(SimHost.Forward.NextDay);
            if (GUILayout.Button("Year (Y)", h.FastForward == SimHost.Forward.NextYear ? gBtnOn : gBtn, GUILayout.Width(72), GUILayout.Height(32))) h.StartForward(SimHost.Forward.NextYear);
            string pol = h.OnAlert == SimHost.AlertPolicy.Pause ? "Alerts: pause" : h.OnAlert == SimHost.AlertPolicy.Slow ? "Alerts: slow" : "Alerts: ignore";
            if (GUILayout.Button(pol + " (T)", gBtn, GUILayout.Width(140), GUILayout.Height(32))) h.OnAlert = (SimHost.AlertPolicy)(((int)h.OnAlert + 2) % 3);
            if (GUILayout.Button("Help (H)", gBtn, GUILayout.Width(78), GUILayout.Height(32))) helpOpen = true;
            if (GUILayout.Button("Menu (Esc)", gBtn, GUILayout.Width(92), GUILayout.Height(32))) OpenPause();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        void DrawToolbar()
        {
            var g = App.Host.Game;
            float bw = 92f, wdt = bw * Miracles.Toolbar.Length + 16f;
            var r = new Rect((VW - wdt) * 0.5f, VH - 58 - 68, wdt, 62);
            Card(r);
            GUILayout.BeginArea(Inset(r, 8, 5));
            GUILayout.BeginHorizontal();
            for (int i = 0; i < Miracles.Toolbar.Length; i++)
            {
                var p = Miracles.Toolbar[i];
                string key = "F" + (i + 2);
                if (GUILayout.Button(Miracles.Name(p) + "\n<size=11>" + key + "</size>", armed == i ? gBtnOn : gBtn, GUILayout.Width(bw - 6f), GUILayout.Height(48)))
                    Arm(armed == i ? -1 : i);
            }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        void DrawPreview()
        {
            var h = App.Host; var w = h.W;
            var p = Miracles.Toolbar[armed];
            bool choice = Miracles.HasChoice(p);
            float hgt = choice ? (p == Power.Bless ? 236f : 196f) : 160f;
            var r = new Rect((VW - 640f) * 0.5f, VH - 58 - 68 - hgt - 8, 640f, hgt);
            Card(r, gModal);
            GUILayout.BeginArea(Inset(r, 18, 12));
            GUILayout.BeginHorizontal();
            GUILayout.Label(Miracles.Name(p) + (choice ? ": " + Miracles.OptionName(p, option[(int)p]) : ""), gTitle);
            GUILayout.FlexibleSpace();
            GUILayout.Label(TargetText(), gGold);
            GUILayout.EndHorizontal();
            GUILayout.Label(Miracles.Blurb(p), gSmall);
            if (choice)
            {
                GUILayout.BeginHorizontal();
                int n = Miracles.OptionCount(p);
                for (int i = 0; i < n; i++)
                    if (GUILayout.Button(Miracles.OptionName(p, i), option[(int)p] == i ? gBtnOn : gBtn, GUILayout.Height(28))) { option[(int)p] = i; previewAge = 0f; }
                GUILayout.EndHorizontal();
                if (p == Power.Bless)
                {
                    int gene = Mathf.Clamp(option[(int)p], 0, Gene.Count - 1);
                    GUILayout.BeginHorizontal();
                    string now = aim.IsCell && w.EvoOn ? " (now " + w.CGene[aim.Cell * Gene.Count + gene] + ")" : "";
                    GUILayout.Label("value " + blessValue + now, gText, GUILayout.Width(170));
                    int nv = Mathf.RoundToInt(GUILayout.HorizontalSlider(blessValue, Gene.Min[gene], Gene.Max[gene], GUILayout.Height(20)));
                    if (nv != blessValue) { blessValue = nv; previewAge = 0f; }
                    GUILayout.EndHorizontal();
                }
            }
            if (preview.Valid) GUILayout.Label("<b>Effect:</b> " + preview.Effect + "   <b>Cost:</b> " + preview.Cost, gGood);
            else GUILayout.Label("<b>Cannot cast:</b> " + preview.Reason + (string.IsNullOrEmpty(preview.Effect) ? "" : "  (" + preview.Effect + ", cost " + preview.Cost + ")"), gWarn);
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            GUI.enabled = preview.Valid && screen == GameScreen.None && !helpOpen;
            if (GUILayout.Button("Cast (Enter)", gBtnOn, GUILayout.Height(32), GUILayout.Width(170))) Cast();
            GUI.enabled = screen == GameScreen.None && !helpOpen;
            if (GUILayout.Button("Cancel (Esc)", gBtn, GUILayout.Height(32), GUILayout.Width(140))) armed = -1;
            GUILayout.Label(h.Paused ? "Paused: the miracle acts when the next tick runs." : "Shift+click in the world aims and casts at once.", gSmall);
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        string TargetText()
        {
            var w = App.Host.W;
            if (!aim.Any) return "no target";
            if (aim.IsCell) { var td = w.Reg.TypeById[w.TypeIdOf(aim.Cell)]; return "creature: " + App.Terms.Type(td != null ? td.Name : "?") + " #" + aim.Cell; }
            return "organ: " + App.Terms.Region(w.Comps[aim.Local].Name);
        }

        void DrawStageCard()
        {
            if (stageCard > 5f) return;
            float a = stageCard < 0.6f ? stageCard / 0.6f : stageCard > 4f ? 5f - stageCard : 1f;
            var old = GUI.color; GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
            var g = App.Host.Game;
            if (Event.current.type == EventType.Repaint)
            {
                // a soft dark glow behind the title keeps it readable over the busy world
                GUI.color = new Color(0.04f, 0f, 0.02f, 0.75f * Mathf.Clamp01(a));
                GUI.DrawTexture(new Rect(VW * 0.5f - 420, VH * 0.2f - 60, 840, 230), tGlow, ScaleMode.StretchToFill);
                GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
            }
            var st = new GUIStyle(gHuge) { normal = { textColor = Stages.Tint(g.Stage) } };
            GUI.Label(new Rect(0, VH * 0.2f, VW, 70), Stages.Name(g.Stage), st);
            GUI.Label(new Rect(0, VH * 0.2f + 70, VW, 34), Stages.Motto(g.Stage), gCenter);
            GUI.color = old;
        }

        void DrawAlertBanner()
        {
            var h = App.Host;
            if (!h.Paused || h.AlertStop == null || h.Over) return;
            var a = h.AlertStop;
            var r = new Rect(VW * 0.5f - 350, 14, 700, 66);
            Card(r, gModal);
            GUILayout.BeginArea(Inset(r, 16, 8));
            GUILayout.Label((a.Level == AlertLevel.Critical ? "<b>CRITICAL.</b> " : "") + a.Text, a.Level == AlertLevel.Critical ? gCrit : gWarn);
            GUILayout.Label("Paused so you can intervene. Space or Play to continue; T changes what alerts do.", gSmall);
            GUILayout.EndArea();
        }

        void DrawNotice()
        {
            if (notice == null || noticeAge > 5f) return;
            var old = GUI.color; GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(5f - noticeAge));
            var r = new Rect(VW * 0.5f - 380, VH * 0.36f, 760, 58);
            GUI.Box(r, GUIContent.none, gModal);
            GUI.Label(Inset(r, 16, 8), notice, gCenter);
            GUI.color = old;
        }

        // ------------------------------------------------------------------ screens

        Rect Centered(float w, float h) => new Rect((VW - w) * 0.5f, (VH - h) * 0.5f, w, h);

        void DrawMainMenu()
        {
            Dim(0.35f);
            var r = Centered(620, 660);
            Card(r, gModal);
            GUILayout.BeginArea(Inset(r, 30, 22));
            GUILayout.Label("Cellular Life", gHuge);
            GUILayout.Label("Guard one body, from a single cell to old age.", gCenter);
            GUILayout.Space(12);
            bool live = App.Host.IsGame && !App.Host.Game.Ended;
            if (live && GUILayout.Button("Continue  <size=13>(" + GameTime.AgeText(App.Host.W) + ")</size>", gBtnBig, GUILayout.Height(44))) screen = GameScreen.None;
            GUILayout.BeginHorizontal();
            GUILayout.Label("Seed", gText, GUILayout.Width(48), GUILayout.Height(32));
            gameSeed = GUILayout.TextField(gameSeed, 12, gField, GUILayout.Width(150), GUILayout.Height(32));
            if (GUILayout.Button("Random", gBtn, GUILayout.Width(90), GUILayout.Height(32))) gameSeed = UnityEngine.Random.Range(1, 999999).ToString();
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            if (GUILayout.Button("Guardian  <size=13>a new life from one cell; the body calls when it needs you</size>", gBtnBig, GUILayout.Height(52))) NewCampaign(SeedValue());
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Sandbox  <size=13>free miracles</size>", gBtnBig, GUILayout.Height(52))) NewGame(GameMode.Sandbox, SeedValue(), sandboxChallenges);
            if (GUILayout.Button(sandboxChallenges ? "trials on" : "trials off", sandboxChallenges ? gBtnOn : gBtn, GUILayout.Width(110), GUILayout.Height(52))) sandboxChallenges = !sandboxChallenges;
            GUILayout.EndHorizontal();
            // O1: the Classic adult start is a sandbox scenario; the only Guardian entry is the campaign
            if (GUILayout.Button("Sandbox scenario: adult crisis  <size=13>age 25, free miracles</size>", gBtnBig, GUILayout.Height(52))) StartAdultCrisis();
            if (GUILayout.Button("Observer  <size=13>watch a life, or the scientific experiments</size>", gBtnBig, GUILayout.Height(52))) screen = GameScreen.ObserverMenu;
            if (GUILayout.Button("Load game", gBtnBig, GUILayout.Height(46))) OpenLoad(GameScreen.MainMenu);
            if (GUILayout.Button("Controls and help", gBtnBig, GUILayout.Height(46))) helpOpen = true;
            if (GUILayout.Button("Quit", gBtnBig, GUILayout.Height(46))) Application.Quit();
            GUILayout.FlexibleSpace();
            GUILayout.Label("version " + GameSaves.Version + "   ·   Unity " + Application.unityVersion, gSmall);
            GUILayout.EndArea();
        }

        void DrawObserverMenu()
        {
            Dim(0.35f);
            var r = Centered(620, 400);
            Card(r, gModal);
            GUILayout.BeginArea(Inset(r, 30, 22));
            GUILayout.Label("Observer", gTitle);
            GUILayout.Label("Watch without intervening. A life runs the full game (stages, trials, alerts) with no miracles; the experiments are the scientific presets of the viewer.", gText);
            GUILayout.Space(10);
            if (GUILayout.Button("Watch a life  <size=13>seed " + gameSeed + ", from conception</size>", gBtnBig, GUILayout.Height(52))) NewGame(GameMode.Observer, SeedValue());
            if (GUILayout.Button("Scientific experiments  <size=13>the viewer's preset list</size>", gBtnBig, GUILayout.Height(52))) { screen = GameScreen.None; menuOpen = true; menuFromMain = true; }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Back (Esc)", gBtn, GUILayout.Height(36))) { screen = observerFromPause ? GameScreen.Pause : GameScreen.MainMenu; observerFromPause = false; }
            GUILayout.EndArea();
        }

        void DrawPauseMenu()
        {
            Dim();
            var r = Centered(440, 420);
            Card(r, gModal);
            GUILayout.BeginArea(Inset(r, 30, 22));
            GUILayout.Label("Paused", gBig);
            GUILayout.Space(8);
            if (GUILayout.Button("Resume", gBtnBig, GUILayout.Height(46))) Resume();
            if (GUILayout.Button("Save game  <size=13>(Ctrl+S)</size>", gBtnBig, GUILayout.Height(46))) SaveGame();
            if (GUILayout.Button("Load game", gBtnBig, GUILayout.Height(46))) OpenLoad(GameScreen.Pause);
            if (GUILayout.Button("Controls and help", gBtnBig, GUILayout.Height(46))) helpOpen = true;
            if (GUILayout.Button("Main menu", gBtnBig, GUILayout.Height(46))) OpenMainMenu();
            if (GUILayout.Button("Quit", gBtnBig, GUILayout.Height(46))) Application.Quit();
            GUILayout.EndArea();
        }

        void DrawLoad()
        {
            Dim();
            var r = Centered(720, 560);
            Card(r, gModal);
            GUILayout.BeginArea(Inset(r, 26, 20));
            GUILayout.Label("Load game", gTitle);
            GUILayout.Label("Saves in " + GameSaves.SaveDir, gSmall);
            loadScroll = GUILayout.BeginScrollView(loadScroll);
            if (saves == null || saves.Count == 0) GUILayout.Label("No saves yet. Save from the pause menu (Esc) or with Ctrl+S.", gText);
            else
                foreach (var s in saves)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(s.Name + "\n<size=12>" + s.When.ToString("yyyy-MM-dd HH:mm") + ", " + (s.Bytes / 1024) + " KB</size>", gText);
                    if (GUILayout.Button("Load", gBtn, GUILayout.Width(90), GUILayout.Height(36))) LoadFrom(s.Path);
                    GUILayout.EndHorizontal();
                }
            GUILayout.EndScrollView();
            if (GUILayout.Button("Back (Esc)", gBtn, GUILayout.Height(36))) screen = loadBack;
            GUILayout.EndArea();
        }

        void DrawGenerating()
        {
            Dim(0.4f);
            var r = Centered(620, 230);
            Card(r, gModal);
            GUILayout.BeginArea(Inset(r, 30, 22));
            GUILayout.Label("Growing an adult body", gTitle);
            var j = adultJob;
            float p = j != null ? j.Progress : 0f;
            GUILayout.Label("No bundled adult save was found, so this build grows one now: a whole life from one cell to age 25 (day " + GameSaves.AdultDay + "), without the viewer. This happens once; the result is kept.", gSmall);
            GUILayout.Label("day " + Mathf.FloorToInt(p * GameSaves.AdultDay) + " of " + GameSaves.AdultDay + "   ·   " + (j != null ? j.Clock.Elapsed.TotalSeconds.ToString("0") : "0") + " s", gText);
            Bar(p, Gold, 16f);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Cancel", gBtn, GUILayout.Height(34))) { if (j != null) j.Cancel = true; }
            GUILayout.EndArea();
        }

        void DrawEnd()
        {
            Dim(0.5f);
            var g = App.Host.Game;
            var r = Centered(820, Mathf.Min(700f, VH - 40f));
            Card(r, gModal);
            GUILayout.BeginArea(Inset(r, 30, 22));
            string head = endLines != null && endLines.Count > 0 ? endLines[0] : "THE LIFE HAS ENDED";
            var hs = new GUIStyle(gBig) { fontSize = 36, normal = { textColor = endNatural ? Gold : Crimson } };
            GUILayout.Label(head, hs);
            GUILayout.Label(endNatural
                ? "The organism lived out its span. Its creatures wore out together, as every body's must: a natural end."
                : "The body failed before its time (" + g.DeathKind() + "). Every trial can be survived; try again.", endNatural ? gGold : gWarn);
            GUILayout.Space(6);
            GUILayout.Label("Score <b>" + g.Score() + "</b>", new GUIStyle(gTitle) { fontSize = 28 });
            endScroll = GUILayout.BeginScrollView(endScroll);
            if (endLines != null) for (int i = 1; i < endLines.Count; i++) GUILayout.Label(endLines[i], endLines[i].StartsWith("SCORE") ? gSmall : gText);
            GUILayout.EndScrollView();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("New game", gBtnOn, GUILayout.Height(42))) { ulong s = g.Cfg.Seed + 1; gameSeed = s.ToString(); NewGame(g.Cfg.Mode == GameMode.Observer ? GameMode.Observer : g.Cfg.Mode, s, g.Cfg.Challenges); }
            if (GUILayout.Button("Main menu", gBtn, GUILayout.Height(42))) OpenMainMenu();
            if (GUILayout.Button("Keep looking", gBtn, GUILayout.Height(42))) screen = GameScreen.None;
            GUILayout.EndHorizontal();
            // O8: try another choice at the last decision (only when there was one)
            if (g.LastDecisionSave != null && GUILayout.Button("Return to the last decision", gBtnOn, GUILayout.Height(42))) ReturnToLastDecision();
            GUILayout.EndArea();
        }

        static readonly string[][] HelpRows =
        {
            new[] { "Time", "" },
            new[] { "Space", "pause / resume" },
            new[] { "N or .", "one tick (one simulated minute)" },
            new[] { "1 ... 9, 0", "speed x0.05, x0.1, x0.25, x0.5, x1, x4, x15, x60, x240, max" },
            new[] { "- / =", "slower / faster" },
            new[] { "K", "fast-forward to the next alert" },
            new[] { "J / Y", "fast-forward a day / a life-year (stops at alerts)" },
            new[] { "T", "what alerts do: pause, slow to x1, or nothing" },
            new[] { "Camera", "" },
            new[] { "WASD, arrows, drag", "pan (left or middle drag)" },
            new[] { "Q / E, right drag", "rotate" },
            new[] { "R / F", "tilt" },
            new[] { "wheel, Z / X", "zoom" },
            new[] { "O or Home", "overview" },
            new[] { "C", "camera follows the selected creature" },
            new[] { "Miracles", "" },
            new[] { "left click", "select (and aim at) a creature, or the organ under the cursor" },
            new[] { "F2 ... F11", "Nourish, Hydrate, Oxygenate, Heal, Cleanse, Energise, Inspire, Smite, Bless, Possess" },
            new[] { "Tab", "next choice (food, signal, gene)" },
            new[] { "Enter", "cast at the target" },
            new[] { "Shift + click", "aim and cast at once" },
            new[] { "Esc", "cancel the power, clear the selection, then the pause menu" },
            new[] { "Possession", "" },
            new[] { "P", "possess the selected creature" },
            new[] { "action buttons", "order one action (applied at the next tick)" },
            new[] { "Backspace", "release" },
            new[] { "Other", "" },
            new[] { "H or F1", "this help" },
            new[] { "Ctrl + S", "quick save (saves are in the pause menu too)" },
            new[] { "V / B", "creature colour overlay" },
            new[] { "U", "organ faces on / off" },
            new[] { "L", "biological / world names" },
        };

        void DrawHelp()
        {
            Dim(0.6f);
            var r = Centered(920, Mathf.Min(780f, VH - 30f));
            Card(r, gModal);
            GUILayout.BeginArea(Inset(r, 28, 18));
            GUILayout.Label("Controls", gTitle);
            GUILayout.Label("One tick is one simulated minute. One life-year is 10 simulated days; birth comes after 40 days in the womb. Keep the body alive through the trials; miracles recharge slowly with time.", gSmall);
            helpScroll = GUILayout.BeginScrollView(helpScroll);
            GUILayout.BeginHorizontal();
            var HelpRows = IsCampaign ? CampaignHelpRows : ViewerBehaviour.HelpRows;   // U1: the campaign's own controls
            int split = System.Array.FindIndex(HelpRows, row => row[0] == (IsCampaign ? "Keys (optional)" : "Miracles"));
            for (int col = 0; col < 2; col++)
            {
                GUILayout.BeginVertical(GUILayout.Width((r.width - 130f) * 0.5f));
                for (int k = col == 0 ? 0 : split; k < (col == 0 ? split : HelpRows.Length); k++)
                {
                    var row = HelpRows[k];
                    if (row[1].Length == 0) { GUILayout.Space(4); GUILayout.Label(row[0], gGold); continue; }
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("<b>" + row[0] + "</b>", gSmallBright, GUILayout.Width(150));
                    GUILayout.Label(row[1], gSmallBright);
                    GUILayout.EndHorizontal();
                }
                GUILayout.EndVertical();
                GUILayout.Space(20);
            }
            GUILayout.EndHorizontal();
            GUILayout.EndScrollView();
            if (GUILayout.Button("Close (Esc)", gBtn, GUILayout.Height(34))) helpOpen = false;
            GUILayout.EndArea();
        }
    }
}
