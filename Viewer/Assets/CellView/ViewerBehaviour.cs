using System.Collections.Generic;
using Cell.Sim.Scenarios;
using UnityEngine;

namespace CellView
{
    /// <summary>Thin Play-mode shell over <see cref="ViewerApp"/>: legacy Input, camera, IMGUI (W9).
    /// Keys: Space pause, N or . single step (waits for the last step's transitions), 1-9 and 0 speed (x0.05, x0.1, x0.25,
    /// x0.5, x1, x4, x15, x60, x240 ticks/s, max; start x0.25), - and = one speed slower / faster, J run to the next day, K run to the
    /// next timeline event, WASD / arrows / left- or middle-drag pan, wheel or Z/X zoom, Q/E or right-drag rotate, R/F tilt,
    /// Home or O overview; left click (no drag) selects a creature, or the organ region under the cursor when no creature is
    /// there; C follows the selected creature, Escape clears the selection, L toggles biological / alien-world names,
    /// V / B next / previous overlay, H organ faces on/off, G organism panel and timeline on/off, M experiment menu.</summary>
    public sealed partial class ViewerBehaviour : MonoBehaviour
    {
        public string Preset = Experiments.DefaultPreset;
        public int Seed = Experiments.DefaultSeed;
        /// <summary>Show the experiment menu at start (the default run is already built behind it).</summary>
        public bool ShowMenuAtStart = true;

        public ViewerApp App { get; private set; }
        Camera cam;
        Vector3 lastMouse, pressMouse;
        bool pressed;
        float panelRefresh;
        Vector2 panelScroll, leftScroll, menuScroll, timeScroll;
        GUIStyle bar, label, button, panel, small, head, alarm, wrap, title;
        Texture2D barBack, barFill, barAlarm, barCrit, swatch;
        const float PanelW = 440f, LeftW = 390f;
        bool menuOpen, leftOpen = true;
        string menuPreset, seedText;
        readonly List<LegendEntry> legend = new List<LegendEntry>();
        readonly List<string> timelineCache = new List<string>();
        int timelineCount = -1; bool timelineAlien;
        OverlayMode legendMode = (OverlayMode)255; bool legendAlien;

        void Awake()
        {
            if (!PresetExists(Preset)) Preset = Experiments.DefaultPreset;
            App = ViewerApp.Create(Preset, (ulong)Mathf.Max(Seed, 0));
            App.Overlay.Mode = App.Host.W.EvoOn ? OverlayMode.Lineage : OverlayMode.Off;
            if (App.Host.W.EvoOn && App.Chron.TargetComp >= 0) App.LookAtRegion(App.Chron.TargetComp);
            // the game shell (GAME_UI.md) opens on the main menu; the experiment menu is one of its entries (Observer)
            menuOpen = false;
            screen = ShowMenuAtStart && !Application.isBatchMode ? GameScreen.MainMenu : GameScreen.None;
            menuPreset = Preset; seedText = Seed.ToString();
            App.Host.Paused = screen != GameScreen.None;
            cam = GetComponentInChildren<Camera>();
            if (cam == null)
            {
                var go = new GameObject("Observer camera");
                go.transform.SetParent(transform, false);
                cam = go.AddComponent<Camera>();
            }
            cam.allowMSAA = true;
            App.RefreshPanel();
            App.Render(cam);
        }

        static bool PresetExists(string name)
        {
            foreach (var p in SimHost.AllPresets) if (p.Name == name) return true;
            return false;
        }

        void OnDestroy() { App?.Dispose(); App = null; }

        // ---- player smoke test: -cellview-shot <png path> (with -batchmode): run 600 frames at maximum speed with the lineage
        // overlay, render one frame into the PNG, write figures next to it (.txt) and quit. Never needs a window.
        string shotPath; int shotFrame; System.Diagnostics.Stopwatch shotSw; long shotTicks0; double shotVisual;
        const int ShotFrames = 600;

        void Start()
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-cellview-shot") shotPath = args[i + 1];
            StartCaptureIfAsked();   // -cellgame-capture DIR (GameCapture.cs)
        }

        void ShotStep()
        {
            shotFrame++;
            if (shotFrame == 1)
            {
                menuOpen = false; App.Host.Paused = false; App.Host.SpeedIndex = SimHost.Speeds.Length - 1;
                App.Overlay.Mode = OverlayMode.Lineage;
                shotSw = System.Diagnostics.Stopwatch.StartNew(); shotTicks0 = App.Host.TotalTicksStepped;
                return;
            }
            shotVisual += App.LastVisualMs;
            if (shotFrame < ShotFrames) return;
            shotSw.Stop();
            double secs = shotSw.Elapsed.TotalSeconds; long ticks = App.Host.TotalTicksStepped - shotTicks0;
            if (App.Chron.TargetComp >= 0) App.LookAtRegion(App.Chron.TargetComp);
            var rt = new RenderTexture(1600, 1000, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var tex = new Texture2D(1600, 1000, TextureFormat.RGB24, false);
            App.UpdateVisuals(1e-4f, 0f);
            App.Render(cam);
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            var prev = RenderTexture.active; RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0); tex.Apply(); RenderTexture.active = prev;
            System.IO.File.WriteAllBytes(shotPath, tex.EncodeToPNG());
            // creatures only, on black: proves the instanced creature shader survived the build (variant stripping)
            App.DetachCamera();
            var only = new UnityEngine.Rendering.CommandBuffer { name = "CellView creatures only" };
            App.Renderer.Draw(only);
            cam.clearFlags = CameraClearFlags.SolidColor; var bg = cam.backgroundColor; cam.backgroundColor = Color.black;
            cam.AddCommandBuffer(UnityEngine.Rendering.CameraEvent.AfterForwardOpaque, only);
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            cam.RemoveCommandBuffer(UnityEngine.Rendering.CameraEvent.AfterForwardOpaque, only); only.Release(); cam.backgroundColor = bg;
            RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0); tex.Apply(); RenderTexture.active = prev;
            var px = tex.GetPixels32(); int lit = 0, n = 0;
            for (int i = 0; i < px.Length; i += 7) { n++; if (px[i].r + px[i].g + px[i].b > 40) lit++; }
            float creatureShare = lit / (float)n;
            bool creaturesOk = creatureShare > 0.002f;
            string info = "player " + Application.platform + ", graphics " + SystemInfo.graphicsDeviceType + ", batchmode " + Application.isBatchMode
                + "\npreset " + App.Host.Preset + " seed " + App.Host.Seed + ", tick " + App.Host.Tick + " (" + App.Host.ClockText() + "), live " + App.Host.W.Live + ", instances " + App.Renderer.InstancesDrawn
                + "\n" + (ShotFrames - 1) + " frames at max speed in " + secs.ToString("0.00") + " s: " + (ticks / secs).ToString("0") + " ticks/s, " + ((ShotFrames - 1) / secs).ToString("0.0") + " frames/s, visual update mean " + (shotVisual / (ShotFrames - 1)).ToString("0.00") + " ms"
                + "\ncreatures-only render: " + (creatureShare * 100f).ToString("0.00") + "% of pixels lit"
                + (creaturesOk ? "\nPLAYER SHOT PASS\n" : "\nPLAYER SHOT FAIL (no creatures drawn)\n");
            System.IO.File.WriteAllText(shotPath + ".txt", info);
            Debug.Log("CellView " + info);
            Application.Quit(creaturesOk ? 0 : 1);
        }

        void Update()
        {
            if (App == null) return;
            if (shotPath != null) ShotStep();
            HandleInput();
            App.Frame(Time.deltaTime);
            App.Render(cam);
            GameAfterFrame();
            panelRefresh -= Time.unscaledDeltaTime;
            if (panelRefresh <= 0f) { panelRefresh = 0.25f; App.RefreshPanel(); }
        }

        public void StartRun(string preset, int seed)
        {
            Preset = preset; Seed = seed;
            var probe = SimHost.PresetOf(preset);
            if (App.Host.IsGame || probe.Fixture != SimHost.PresetOf(App.Host.Preset).Fixture)
            {
                // a game (Life world) or another fixture: different compartments, so a new viewer (layout, routes, landscape)
                App.Dispose(); App = ViewerApp.Create(preset, (ulong)Mathf.Max(seed, 0)); App.RefreshPanel();
            }
            else App.Restart(preset, (ulong)Mathf.Max(seed, 0));
            App.Overlay.Mode = App.Host.W.EvoOn ? OverlayMode.Lineage : OverlayMode.Off;
            if (App.Host.W.EvoOn && App.Chron.TargetComp >= 0) App.LookAtRegion(App.Chron.TargetComp); else App.View.Overview();
            App.Host.Paused = false;
            timelineCount = -1;
            screen = GameScreen.None; menuFromMain = false;
        }

        void CycleOverlay(int d)
        {
            int n = System.Enum.GetValues(typeof(OverlayMode)).Length;
            App.Overlay.Mode = (OverlayMode)(((int)App.Overlay.Mode + d + n) % n);
        }

        void HandleInput()
        {
            var h = App.Host; var v = App.View;
            if (GameKeys()) { lastMouse = Input.mousePosition; pressed = false; return; }   // game shell screens and keys (ViewerBehaviour.Game.cs)
            if (!IsGameView && Input.GetKeyDown(KeyCode.M)) menuOpen = !menuOpen;
            if (menuOpen && GUIUtility.keyboardControl != 0) return;   // typing a seed
            bool campaign = IsCampaign;   // U1: the campaign's time and view keys are its own (ViewerBehaviour.Campaign.cs)
            if (!campaign)
            {
                if (Input.GetKeyDown(KeyCode.Space)) h.Paused = !h.Paused;
                if (Input.GetKeyDown(KeyCode.N) || Input.GetKeyDown(KeyCode.Period)) h.RequestStep();   // waits for the last step's transitions
                // speeds: 1..9 and 0 pick from the table (1 = slowest, 0 = max); - and = step slower / faster
                for (int i = 0; i < SimHost.Speeds.Length && i < 10; i++) if (Input.GetKeyDown(i == 9 ? KeyCode.Alpha0 : KeyCode.Alpha1 + i)) { h.SpeedIndex = i; h.TpsOverride = 0f; }
                if (Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus)) { h.SpeedIndex = Mathf.Max(0, h.SpeedIndex - 1); h.TpsOverride = 0f; }
                if (Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus)) { h.SpeedIndex = Mathf.Min(SimHost.Speeds.Length - 1, h.SpeedIndex + 1); h.TpsOverride = 0f; }
                if (Input.GetKeyDown(KeyCode.J)) h.StartForward(SimHost.Forward.NextDay);
                if (Input.GetKeyDown(KeyCode.K)) h.StartForward(IsGameView ? SimHost.Forward.NextAlert : SimHost.Forward.NextEvent);
                if (Input.GetKeyDown(KeyCode.Home) || Input.GetKeyDown(KeyCode.O)) v.Overview();
            }
            if (Input.GetKeyDown(KeyCode.C) && App.Selection.Has) App.Selection.Follow = !App.Selection.Follow;
            if (!IsGameView && Input.GetKeyDown(KeyCode.Escape)) { App.Selection.Clear(); App.SelectedRegion = -1; menuOpen = false; }
            if (Input.GetKeyDown(KeyCode.L)) { App.Terms.Alien = !App.Terms.Alien; App.RefreshPanel(); }
            if (Input.GetKeyDown(KeyCode.V)) CycleOverlay(1);
            if (Input.GetKeyDown(KeyCode.B)) CycleOverlay(-1);
            if (Input.GetKeyDown(IsGameView ? KeyCode.U : KeyCode.H)) App.Living.ShowFaces = !App.Living.ShowFaces;
            if (!IsGameView && Input.GetKeyDown(KeyCode.G)) leftOpen = !leftOpen;

            float dt = Time.unscaledDeltaTime;
            if (App.FirstPerson.DrivesCamera) { FirstPersonInput(); return; }   // U3: the observer camera stays as it was left
            float px = 0f, pz = 0f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) px -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) px += 1f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) pz += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) pz -= 1f;
            if (px != 0f || pz != 0f) v.Pan(px * dt * 0.8f, pz * dt * 0.8f);
            if (Input.GetKey(KeyCode.Q)) v.Rotate(-70f * dt, 0f);
            if (Input.GetKey(KeyCode.E)) v.Rotate(70f * dt, 0f);
            if (Input.GetKey(KeyCode.R)) v.Rotate(0f, 40f * dt);
            if (Input.GetKey(KeyCode.F)) v.Rotate(0f, -40f * dt);
            if (Input.GetKey(KeyCode.Z)) v.Zoom(1f - dt);
            if (Input.GetKey(KeyCode.X)) v.Zoom(1f + dt);
            bool overUi = IsGameView ? OverGameUi() : (OverBar() || OverPanel() || OverLeft() || menuOpen);
            float wheel = Input.mouseScrollDelta.y;
            if (wheel != 0f && !overUi) v.Zoom(Mathf.Pow(0.88f, wheel));

            var m = Input.mousePosition;
            var d = m - lastMouse;
            // left click without drag selects the creature nearest the cursor, or else the organ region under it
            if (Input.GetMouseButtonDown(0) && !overUi) { pressed = true; pressMouse = m; }
            if (Input.GetMouseButtonUp(0) && pressed)
            {
                pressed = false;
                if ((m - pressMouse).magnitude < 5f)
                {
                    long before = App.Selection.Has ? App.Selection.Uid : -1;
                    App.SelectAt(cam.ScreenPointToRay(m)); OnWorldClick();
                    if (IsCampaign) CampaignClick(before);   // U1: name and facts; a second click is the first-person hook
                }
            }
            if (!overUi)
            {
                if (Input.GetMouseButton(1)) v.Rotate(d.x * 0.25f, -d.y * 0.2f);
                else if (Input.GetMouseButton(0) || Input.GetMouseButton(2)) v.Pan(-d.x / Screen.height * 1.1f, -d.y / Screen.height * 1.1f);
            }
            lastMouse = m;
        }

        /// <summary>U3 first person: a drag looks round a little (it springs back when let go); a click without a drag still
        /// selects (a second click on another creature moves into its eyes). No pan, zoom or rotate of the hidden observer camera.</summary>
        void FirstPersonInput()
        {
            var fp = App.FirstPerson;
            bool overUi = IsGameView ? OverGameUi() : false;
            var m = Input.mousePosition; var d = m - lastMouse;
            if (Input.GetMouseButtonDown(0) && !overUi) { pressed = true; pressMouse = m; }
            bool drag = (Input.GetMouseButton(0) && pressed) || (Input.GetMouseButton(1) && !overUi);
            fp.Dragging = drag;
            if (drag && fp.Active) fp.Look(d.x * 0.15f, -d.y * 0.12f);
            if (Input.GetMouseButtonUp(0) && pressed)
            {
                pressed = false;
                if ((m - pressMouse).magnitude < 5f && fp.Active)
                {
                    long before = App.Selection.Has ? App.Selection.Uid : -1;
                    App.SelectAt(cam.ScreenPointToRay(m)); OnWorldClick();
                    if (IsCampaign) CampaignClick(before);
                }
            }
            lastMouse = m;
        }

        bool OverBar() => Input.mousePosition.y > Screen.height - 76f;
        bool OverPanel() => App != null && (App.Selection.Has || App.SelectedRegion >= 0) && Input.mousePosition.x > Screen.width - PanelW - 10f;
        bool OverLeft() => leftOpen && Input.mousePosition.x < LeftW + 10f;

        static string[] speedNames;

        static Texture2D Tex(Color c) { var t = new Texture2D(1, 1) { hideFlags = HideFlags.DontSave }; t.SetPixel(0, 0, c); t.Apply(); return t; }

        void Styles()
        {
            if (bar != null) return;
            bar = new GUIStyle { normal = { background = Tex(new Color(0.12f, 0.03f, 0.07f, 0.88f)) } };
            label = new GUIStyle(GUI.skin.label) { fontSize = 14, normal = { textColor = new Color(1f, 0.85f, 0.85f) }, alignment = TextAnchor.MiddleLeft };
            button = new GUIStyle(GUI.skin.button) { fontSize = 13 };
            panel = new GUIStyle { normal = { background = Tex(new Color(0.10f, 0.03f, 0.06f, 0.9f)) }, padding = new RectOffset(10, 10, 8, 8) };
            small = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true, normal = { textColor = new Color(1f, 0.9f, 0.88f) } };
            wrap = new GUIStyle(small) { fontSize = 13 };
            head = new GUIStyle(small) { fontSize = 14, fontStyle = FontStyle.Bold, normal = { textColor = new Color(1f, 0.75f, 0.6f) } };
            title = new GUIStyle(head) { fontSize = 18 };
            alarm = new GUIStyle(small) { normal = { textColor = new Color(1f, 0.45f, 0.4f) } };
            barBack = Tex(new Color(0.25f, 0.1f, 0.15f)); barFill = Tex(new Color(0.5f, 0.85f, 0.55f)); barAlarm = Tex(new Color(0.95f, 0.35f, 0.3f)); barCrit = Tex(new Color(1f, 1f, 1f, 0.8f));
            swatch = Tex(Color.white);
        }

        void OnGUI()
        {
            if (App == null) return;
            Styles();
            if (GameOnGUI()) return;   // game HUD, menus and overlays (ViewerBehaviour.Game.cs)
            var h = App.Host; bool alien = App.Terms.Alien;
            GUILayout.BeginArea(new Rect(0, 0, Screen.width, 72), bar);
            GUILayout.BeginHorizontal();
            GUILayout.Space(8);
            if (GUILayout.Button(h.Paused ? "Play" : "Pause", button, GUILayout.Width(64), GUILayout.Height(28))) h.Paused = !h.Paused;
            if (GUILayout.Button(h.StepPending ? "Step..." : "Step", button, GUILayout.Width(56), GUILayout.Height(28))) h.RequestStep();
            if (speedNames == null || speedNames.Length != SimHost.Speeds.Length)
            {
                speedNames = new string[SimHost.Speeds.Length];
                for (int i = 0; i < speedNames.Length; i++) speedNames[i] = Playback.Label(i);
            }
            for (int i = 0; i < speedNames.Length; i++)
            {
                var old = GUI.color; if (i == h.SpeedIndex) GUI.color = new Color(1f, 0.5f, 0.55f);
                if (GUILayout.Button(speedNames[i], button, GUILayout.Width(46), GUILayout.Height(28))) h.SpeedIndex = i;
                GUI.color = old;
            }
            if (GUILayout.Button("Next day (J)", button, GUILayout.Width(100), GUILayout.Height(28))) h.StartForward(SimHost.Forward.NextDay);
            if (GUILayout.Button("Next event (K)", button, GUILayout.Width(112), GUILayout.Height(28))) h.StartForward(SimHost.Forward.NextEvent);
            if (GUILayout.Button("Overview", button, GUILayout.Width(80), GUILayout.Height(28))) App.View.Overview();
            if (GUILayout.Button(alien ? "Names: world" : "Names: biology", button, GUILayout.Width(118), GUILayout.Height(28))) { App.Terms.Alien = !alien; App.RefreshPanel(); }
            if (GUILayout.Button("Overlay: " + (alien ? CreatureOverlay.ModeNamesAlien : CreatureOverlay.ModeNames)[(int)App.Overlay.Mode] + " (V)", button, GUILayout.Width(210), GUILayout.Height(28))) CycleOverlay(1);
            if (GUILayout.Button(App.Living.ShowFaces ? "Faces on (H)" : "Faces off (H)", button, GUILayout.Width(100), GUILayout.Height(28))) App.Living.ShowFaces = !App.Living.ShowFaces;
            if (GUILayout.Button("Experiments (M)", button, GUILayout.Width(124), GUILayout.Height(28))) menuOpen = !menuOpen;
            if (GUILayout.Button("Main menu", button, GUILayout.Width(90), GUILayout.Height(28))) OpenMainMenu();
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Space(10);
            string status = h.Dead ? "ORGANISM DEAD (" + h.DeathCause + ")" : "alive";
            string rate = h.FastForward != SimHost.Forward.None ? "fast-forward " + (h.LastTps / 1000.0).ToString("0.0") + "k ticks/s"
                : h.IsMaxSpeed ? (h.LastTps / 1000.0).ToString("0.0") + "k ticks/s"
                : h.SpeedTps < 1f ? Playback.Label(h.SpeedIndex) + " (1 tick per " + (1f / h.SpeedTps).ToString("0.#") + " s)" : Playback.Label(h.SpeedIndex) + " (" + h.SpeedTps.ToString("0") + " ticks/s)";
            GUILayout.Label(h.ClockText() + "   tick " + h.Tick + "   live " + h.W.Live + "   " + status + "   " + rate + "   " + Experiments.Title(h.Preset, alien) + " [" + h.Preset + ", seed " + h.Seed + "]", label, GUILayout.Height(28));
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
            if (leftOpen) DrawLeft();
            DrawPanel();
            if (menuOpen) DrawMenu();
        }

        void DrawMenu()
        {
            bool alien = App.Terms.Alien;
            float w = Mathf.Min(820f, Screen.width - 80f), hgt = Mathf.Min(620f, Screen.height - 120f);
            var area = new Rect((Screen.width - w) * 0.5f, 90f, w, hgt);
            GUILayout.BeginArea(area, panel);
            GUILayout.Label(alien ? "Choose a trial for the world-body" : "Choose an experiment", title);
            GUILayout.Label(alien ? "Each trial starts a fresh world-body from the same seed-stone. Purple marks the odd kin-line, green the old one."
                : "Each run builds the real simulated body from the preset and seed. In lineage view the variant lineage is purple and striped, the reference lineage green, other cells grey.", wrap);
            GUILayout.BeginHorizontal();
            menuScroll = GUILayout.BeginScrollView(menuScroll, GUILayout.Width(w * 0.42f));
            foreach (var p in SimHost.AllPresets)
            {
                var old = GUI.color; if (p.Name == menuPreset) GUI.color = new Color(1f, 0.55f, 0.6f);
                if (GUILayout.Button(Experiments.Title(p.Name, alien) + "\n" + p.Name + "  (" + p.Days + " days)", button, GUILayout.Height(40))) menuPreset = p.Name;
                GUI.color = old;
            }
            GUILayout.EndScrollView();
            GUILayout.BeginVertical();
            GUILayout.Label(Experiments.Title(menuPreset, alien), head);
            GUILayout.Label(Experiments.Describe(menuPreset, alien), wrap);
            GUILayout.Space(6);
            GUILayout.Label((alien ? "Kernel note: " : "Kernel preset: ") + SimHost.PresetOf(menuPreset).Description, small);
            GUILayout.Space(10);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Seed", label, GUILayout.Width(40));
            seedText = GUILayout.TextField(seedText, 9, GUILayout.Width(90));
            if (GUILayout.Button("Default", button, GUILayout.Width(70))) { menuPreset = Experiments.DefaultPreset; seedText = Experiments.DefaultSeed.ToString(); }
            GUILayout.EndHorizontal();
            GUILayout.Space(10);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(alien ? "Begin" : "Start / restart", button, GUILayout.Height(34)))
            {
                int.TryParse(seedText, out int sd);
                StartRun(menuPreset, Mathf.Max(0, sd)); menuOpen = false; GUIUtility.keyboardControl = 0;
            }
            if (GUILayout.Button(alien ? "Back to the world" : "Close (M)", button, GUILayout.Height(34))) { menuOpen = false; GUIUtility.keyboardControl = 0; if (menuFromMain) OpenMainMenu(); }
            if (GUILayout.Button("Main menu", button, GUILayout.Height(34))) { menuOpen = false; GUIUtility.keyboardControl = 0; OpenMainMenu(); }
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        void DrawLines(List<PanelLine> lines, float width)
        {
            for (int i = 0; i < lines.Count; i++)
            {
                var l = lines[i];
                if (l.Header) { GUILayout.Label(l.Label, l.Alarm ? alarm : head); continue; }
                GUILayout.BeginHorizontal();
                GUILayout.Label(l.Label, l.Alarm ? alarm : small, GUILayout.Width(width * 0.36f));
                GUILayout.Label(l.Value, l.Alarm ? alarm : small);
                GUILayout.EndHorizontal();
                if (l.Bar >= 0f)
                {
                    var r = GUILayoutUtility.GetRect(width - 40f, 8f);
                    GUI.DrawTexture(r, barBack);
                    GUI.DrawTexture(new Rect(r.x, r.y, r.width * l.Bar, r.height), l.Alarm ? barAlarm : barFill);
                    if (l.Crit >= 0f) GUI.DrawTexture(new Rect(r.x + r.width * l.Crit - 1f, r.y - 2f, 2f, r.height + 4f), barCrit);
                }
            }
        }

        void Chart(Texture2D tex, string caption)
        {
            GUILayout.Label(caption, small);
            var r = GUILayoutUtility.GetRect(LeftW - 40f, Charts.H, GUILayout.Width(LeftW - 40f));
            GUI.DrawTexture(r, tex, ScaleMode.StretchToFill);
        }

        void DrawLeft()
        {
            bool alien = App.Terms.Alien;
            var area = new Rect(6f, 78f, LeftW, Screen.height - 84f);
            GUILayout.BeginArea(area, panel);
            leftScroll = GUILayout.BeginScrollView(leftScroll);
            DrawLines(App.OrganismLines, LeftW);
            var ch = App.Chron;
            if (ch.Evo && ch.TargetType >= 0)
                Chart(App.Charts.Lineage, alien ? "Fringefeeder kin over time: purple odd, green old" : "Target tissue lineage shares over the run (purple variant, green reference)");
            Chart(App.Charts.Populations, alien ? "Creatures by kind, against the start (middle line)" : "Populations / start (middle line = start): gut lining amber, heart red, neurons blue, red cells crimson, fat pale, liver brown");
            Chart(App.Charts.Blood, alien ? "What the Bright River carries, against the start" : "Arterial O2 blue, glucose yellow, amino green, fatty orange, stored fat white (middle line = start)");
            // legend of the current overlay
            if (legendMode != App.Overlay.Mode || legendAlien != alien) { CreatureOverlay.Legend(App.Overlay.Mode, legend); legendMode = App.Overlay.Mode; legendAlien = alien; }
            GUILayout.Label((alien ? "Colours: " : "Overlay: ") + (alien ? CreatureOverlay.ModeNamesAlien : CreatureOverlay.ModeNames)[(int)App.Overlay.Mode] + " (V / B)", head);
            for (int i = 0; i < legend.Count; i++)
            {
                GUILayout.BeginHorizontal();
                var r = GUILayoutUtility.GetRect(16f, 14f, GUILayout.Width(16f));
                var old = GUI.color; GUI.color = legend[i].Color; GUI.DrawTexture(r, swatch); GUI.color = old;
                GUILayout.Label(alien ? legend[i].Alien : legend[i].Bio, small);
                GUILayout.EndHorizontal();
            }
            // timeline
            GUILayout.Label(alien ? "Chronicle (click to look)" : "Timeline (click to look there)", head);
            if (timelineCount != ch.Events.Count || timelineAlien != alien)
            {
                timelineCache.Clear();
                for (int i = 0; i < ch.Events.Count; i++) timelineCache.Add(CreatureInspector.Clock(ch.Events[i].AtTick) + "  " + ch.Events[i].Text(alien));
                timelineCount = ch.Events.Count; timelineAlien = alien;
            }
            for (int i = timelineCache.Count - 1; i >= 0; i--)
            {
                var e = ch.Events[i];
                var st = e.Kind == TimelineKind.OrganismDeath || e.Kind == TimelineKind.PopulationLow || e.Kind == TimelineKind.DeathWave ? alarm : small;
                if (GUILayout.Button(timelineCache[i], st)) { if (e.Region >= 0) App.SelectRegion(e.Region); App.LookAtRegion(e.Region); }
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void DrawPanel()
        {
            var sel = App.Selection;
            if (!sel.Has && App.SelectedRegion < 0) return;
            var area = new Rect(Screen.width - PanelW - 6f, 78f, PanelW, Screen.height - 84f);
            GUILayout.BeginArea(area, panel);
            GUILayout.BeginHorizontal();
            if (sel.Has && GUILayout.Button(sel.Follow ? "Following (C)" : "Follow (C)", button, GUILayout.Height(24))) sel.Follow = !sel.Follow;
            if (!sel.Has && GUILayout.Button("Look at it", button, GUILayout.Height(24))) App.LookAtRegion(App.SelectedRegion);
            if (GUILayout.Button("Clear (Esc)", button, GUILayout.Height(24))) { sel.Clear(); App.SelectedRegion = -1; GUILayout.EndHorizontal(); GUILayout.EndArea(); return; }
            GUILayout.EndHorizontal();
            panelScroll = GUILayout.BeginScrollView(panelScroll);
            if (sel.Has) DrawLines(sel.Lines, PanelW);
            else
            {
                // lineage and clone composition bar of the target tissue
                var f = App.RegionFacts;
                if (App.Host.W.EvoOn && App.SelectedRegion == App.Chron.TargetComp)
                {
                    int tot = f.Lineage[0] + f.Lineage[1] + f.Lineage[2] + f.Lineage[3];
                    var r = GUILayoutUtility.GetRect(PanelW - 40f, 16f);
                    if (tot > 0)
                    {
                        float x = r.x;
                        var old = GUI.color;
                        foreach (var cs in App.Chron.TargetClones)
                        {
                            float wpx = r.width * cs.Count / tot;
                            GUI.color = CreatureOverlay.LineageColor(cs.Lineage, cs.Clone, cs.Clone < App.Host.W.Clones.Count && App.Host.W.Clones[cs.Clone].Parent < 0);
                            GUI.DrawTexture(new Rect(x, r.y, Mathf.Max(1f, wpx - 1f), r.height), swatch);
                            x += wpx;
                        }
                        GUI.color = old;
                    }
                    GUILayout.Label("clone composition at the last hourly sample (one block per clone)", small);
                }
                DrawLines(App.RegionLines, PanelW);
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }
}
