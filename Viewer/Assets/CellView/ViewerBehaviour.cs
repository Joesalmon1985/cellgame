using UnityEngine;

namespace CellView
{
    /// <summary>Thin Play-mode shell over <see cref="ViewerApp"/>: legacy Input, camera, IMGUI time bar (W9).
    /// Keys: Space pause, N or . single step, 1-6 speed (1, 4, 15, 60, 240 ticks/s, max), WASD / arrows / left- or middle-drag
    /// pan, wheel or Z/X zoom, Q/E or right-drag rotate, R/F tilt, Home or O overview.</summary>
    public sealed class ViewerBehaviour : MonoBehaviour
    {
        public string Preset = "M0-reference";
        public int Seed = 1;

        public ViewerApp App { get; private set; }
        Camera cam;
        Vector3 lastMouse;
        GUIStyle bar, label, button;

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
        }

        void HandleInput()
        {
            var h = App.Host; var v = App.View;
            if (Input.GetKeyDown(KeyCode.Space)) h.Paused = !h.Paused;
            if (Input.GetKeyDown(KeyCode.N) || Input.GetKeyDown(KeyCode.Period)) { h.Paused = true; h.StepSingle(); }
            for (int i = 0; i < SimHost.Speeds.Length; i++) if (Input.GetKeyDown(KeyCode.Alpha1 + i)) h.SpeedIndex = i;
            if (Input.GetKeyDown(KeyCode.Home) || Input.GetKeyDown(KeyCode.O)) v.Overview();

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
            if (!OverBar())
            {
                if (Input.GetMouseButton(1)) v.Rotate(d.x * 0.25f, -d.y * 0.2f);
                else if (Input.GetMouseButton(0) || Input.GetMouseButton(2)) v.Pan(-d.x / Screen.height * 1.1f, -d.y / Screen.height * 1.1f);
            }
            lastMouse = m;
        }

        bool OverBar() => Input.mousePosition.y > Screen.height - 40f;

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
            GUILayout.Space(12);
            string status = h.Dead ? "ORGANISM DEAD (" + h.DeathCause + ")" : "alive";
            string rate = h.IsMaxSpeed ? (h.LastTps / 1000.0).ToString("0.0") + "k ticks/s" : h.SpeedTps + " ticks/s";
            GUILayout.Label("tick " + h.Tick + "   " + h.ClockText() + "   live " + h.W.Live + "   " + status + "   " + rate + "   " + h.Preset + " seed " + h.Seed, label, GUILayout.Height(28));
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }
    }
}
