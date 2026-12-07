using UnityEngine;

namespace CellView
{
    /// <summary>Thin Play-mode shell over <see cref="ViewerApp"/>: legacy Input, camera, IMGUI time bar (W9).
    /// Keys: Space pause, N or . single step, 1-6 speed (1, 4, 15, 60, 240 ticks/s, max), WASD / arrows / left- or middle-drag
    /// pan, wheel or Z/X zoom, Q/E or right-drag rotate, R/F tilt, Home or O overview; left click (no drag) selects a creature,
    /// C follows the selected creature, Escape clears the selection, L toggles biological / alien-world names.</summary>
    public sealed class ViewerBehaviour : MonoBehaviour
    {
        public string Preset = "M0-reference";
        public int Seed = 1;

        public ViewerApp App { get; private set; }
        Camera cam;
        Vector3 lastMouse, pressMouse;
        bool pressed;
        float panelRefresh;
        Vector2 panelScroll;
        GUIStyle bar, label, button, panel, small, head, alarm;
        Texture2D barBack, barFill, barAlarm, barCrit;
        const float PanelW = 440f;

        void Awake()
        {
            App = ViewerApp.Create(Preset, (ulong)Mathf.Max(Seed, 0));
            cam = GetComponentInChildren<Camera>();
            if (cam == null)
            {
                var go = new GameObject("Observer camera");
                go.transform.SetParent(transform, false);
                cam = go.AddComponent<Camera>();
            }
            cam.allowMSAA = true;
            App.Render(cam);
        }

        void OnDestroy() { App?.Dispose(); App = null; }

        void Update()
        {
            if (App == null) return;
            HandleInput();
            App.Frame(Time.deltaTime);
            App.Render(cam);
            panelRefresh -= Time.unscaledDeltaTime;
            if (panelRefresh <= 0f) { panelRefresh = 0.25f; App.RefreshPanel(); }
        }

        void HandleInput()
        {
            var h = App.Host; var v = App.View;
            if (Input.GetKeyDown(KeyCode.Space)) h.Paused = !h.Paused;
            if (Input.GetKeyDown(KeyCode.N) || Input.GetKeyDown(KeyCode.Period)) { h.Paused = true; h.StepSingle(); }
            for (int i = 0; i < SimHost.Speeds.Length; i++) if (Input.GetKeyDown(KeyCode.Alpha1 + i)) h.SpeedIndex = i;
            if (Input.GetKeyDown(KeyCode.Home) || Input.GetKeyDown(KeyCode.O)) v.Overview();
            if (Input.GetKeyDown(KeyCode.C) && App.Selection.Has) App.Selection.Follow = !App.Selection.Follow;
            if (Input.GetKeyDown(KeyCode.Escape)) App.Selection.Clear();
            if (Input.GetKeyDown(KeyCode.L)) { App.Terms.Alien = !App.Terms.Alien; App.RefreshPanel(); }

            float dt = Time.unscaledDeltaTime;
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
            float wheel = Input.mouseScrollDelta.y;
            if (wheel != 0f && !OverBar()) v.Zoom(Mathf.Pow(0.88f, wheel));

            var m = Input.mousePosition;
            var d = m - lastMouse;
            // left click without drag selects the creature nearest the cursor ray
            if (Input.GetMouseButtonDown(0) && !OverBar() && !OverPanel()) { pressed = true; pressMouse = m; }
            if (Input.GetMouseButtonUp(0) && pressed)
            {
                pressed = false;
                if ((m - pressMouse).magnitude < 5f) App.SelectAt(cam.ScreenPointToRay(m));
            }
            if (!OverBar() && !OverPanel())
            {
                if (Input.GetMouseButton(1)) v.Rotate(d.x * 0.25f, -d.y * 0.2f);
                else if (Input.GetMouseButton(0) || Input.GetMouseButton(2)) v.Pan(-d.x / Screen.height * 1.1f, -d.y / Screen.height * 1.1f);
            }
            lastMouse = m;
        }

        bool OverBar() => Input.mousePosition.y > Screen.height - 40f;
        bool OverPanel() => App != null && App.Selection.Has && Input.mousePosition.x > Screen.width - PanelW - 10f;

        static readonly string[] speedNames = { "1", "4", "15", "60", "240", "max" };

        void OnGUI()
        {
            if (App == null) return;
            if (bar == null)
            {
                var tex = new Texture2D(1, 1); tex.SetPixel(0, 0, new Color(0.12f, 0.03f, 0.07f, 0.88f)); tex.Apply();
                bar = new GUIStyle { normal = { background = tex } };
                label = new GUIStyle(GUI.skin.label) { fontSize = 14, normal = { textColor = new Color(1f, 0.85f, 0.85f) }, alignment = TextAnchor.MiddleLeft };
                button = new GUIStyle(GUI.skin.button) { fontSize = 13 };
            }
            var h = App.Host;
            GUILayout.BeginArea(new Rect(0, 0, Screen.width, 36), bar);
            GUILayout.BeginHorizontal();
            GUILayout.Space(8);
            if (GUILayout.Button(h.Paused ? "Play" : "Pause", button, GUILayout.Width(64), GUILayout.Height(28))) h.Paused = !h.Paused;
            if (GUILayout.Button("Step", button, GUILayout.Width(52), GUILayout.Height(28))) { h.Paused = true; h.StepSingle(); }
            for (int i = 0; i < speedNames.Length; i++)
            {
                var old = GUI.color; if (i == h.SpeedIndex) GUI.color = new Color(1f, 0.5f, 0.55f);
                if (GUILayout.Button(speedNames[i], button, GUILayout.Width(44), GUILayout.Height(28))) h.SpeedIndex = i;
                GUI.color = old;
            }
            if (GUILayout.Button("Overview", button, GUILayout.Width(80), GUILayout.Height(28))) App.View.Overview();
            if (GUILayout.Button(App.Terms.Alien ? "Names: world" : "Names: biology", button, GUILayout.Width(118), GUILayout.Height(28))) { App.Terms.Alien = !App.Terms.Alien; App.RefreshPanel(); }
            GUILayout.Space(12);
            string status = h.Dead ? "ORGANISM DEAD (" + h.DeathCause + ")" : "alive";
            string rate = h.IsMaxSpeed ? (h.LastTps / 1000.0).ToString("0.0") + "k ticks/s" : h.SpeedTps + " ticks/s";
            GUILayout.Label("tick " + h.Tick + "   " + h.ClockText() + "   live " + h.W.Live + "   " + status + "   " + rate + "   " + h.Preset + " seed " + h.Seed, label, GUILayout.Height(28));
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
            DrawPanel();
        }

        static Texture2D Tex(Color c) { var t = new Texture2D(1, 1) { hideFlags = HideFlags.DontSave }; t.SetPixel(0, 0, c); t.Apply(); return t; }

        void DrawPanel()
        {
            var sel = App.Selection;
            if (!sel.Has) return;
            if (panel == null)
            {
                panel = new GUIStyle { normal = { background = Tex(new Color(0.10f, 0.03f, 0.06f, 0.9f)) }, padding = new RectOffset(10, 10, 8, 8) };
                small = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true, normal = { textColor = new Color(1f, 0.9f, 0.88f) } };
                head = new GUIStyle(small) { fontSize = 14, fontStyle = FontStyle.Bold, normal = { textColor = new Color(1f, 0.75f, 0.6f) } };
                alarm = new GUIStyle(small) { normal = { textColor = new Color(1f, 0.45f, 0.4f) } };
                barBack = Tex(new Color(0.25f, 0.1f, 0.15f)); barFill = Tex(new Color(0.5f, 0.85f, 0.55f)); barAlarm = Tex(new Color(0.95f, 0.35f, 0.3f)); barCrit = Tex(new Color(1f, 1f, 1f, 0.8f));
            }
            var area = new Rect(Screen.width - PanelW - 6f, 42f, PanelW, Screen.height - 50f);
            GUILayout.BeginArea(area, panel);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(sel.Follow ? "Following (C)" : "Follow (C)", button, GUILayout.Height(24))) sel.Follow = !sel.Follow;
            if (GUILayout.Button("Clear (Esc)", button, GUILayout.Height(24))) { sel.Clear(); GUILayout.EndHorizontal(); GUILayout.EndArea(); return; }
            GUILayout.EndHorizontal();
            panelScroll = GUILayout.BeginScrollView(panelScroll);
            foreach (var l in sel.Lines)
            {
                if (l.Header) { GUILayout.Label(l.Label, l.Alarm ? alarm : head); continue; }
                GUILayout.BeginHorizontal();
                GUILayout.Label(l.Label, l.Alarm ? alarm : small, GUILayout.Width(130));
                GUILayout.Label(l.Value, l.Alarm ? alarm : small);
                GUILayout.EndHorizontal();
                if (l.Bar >= 0f)
                {
                    var r = GUILayoutUtility.GetRect(PanelW - 40f, 8f);
                    GUI.DrawTexture(r, barBack);
                    GUI.DrawTexture(new Rect(r.x, r.y, r.width * l.Bar, r.height), l.Alarm ? barAlarm : barFill);
                    if (l.Crit >= 0f) GUI.DrawTexture(new Rect(r.x + r.width * l.Crit - 1f, r.y - 2f, 2f, r.height + 4f), barCrit);
                }
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }
}
