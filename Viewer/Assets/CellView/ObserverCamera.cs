using UnityEngine;

namespace CellView
{
    /// <summary>Orbit-style observer camera state (plain class): a focus point on the landscape, distance, yaw and pitch.
    /// The MonoBehaviour feeds it input; editor code and tests set it directly.</summary>
    public sealed class ObserverCamera
    {
        public Vector3 Focus;
        public float Distance = 200f, Yaw = 0f, Pitch = 55f;
        public float MinDistance = 4f, MaxDistance = 600f;
        public float FieldOfView = 45f;
        Rect worldBounds;
        /// <summary>U2: while the body grows in the womb, the part of it that exists so far (Territory.ShownBounds with a margin);
        /// the overview frames it instead of the whole adult landscape. Null = the whole landscape.</summary>
        public Rect? Area;
        /// <summary>U2: true from an overview until the player moves the camera (pan, zoom, rotate, look-at): while true and an
        /// Area is set, ViewerApp keeps the overview framed on the growing body.</summary>
        public bool Framing;

        public ObserverCamera(Rect bounds) { worldBounds = bounds; Overview(); }

        /// <summary>Whole-world view (while the body grows: the part that exists): centred on it, far enough to see all of it,
        /// head towards the top of the screen.</summary>
        public void Overview()
        {
            OverviewOf(Area ?? worldBounds, out Focus, out Distance);
            Yaw = 0f; Pitch = 62f;
            Framing = true;
        }

        /// <summary>U3: fractions of the screen height kept clear by fixed UI at the top and bottom (the campaign's text and its
        /// button row); the overview frames the world in the band between them. 0 = the whole screen.</summary>
        public float ClearTop, ClearBottom;

        /// <summary>Focus and distance that frame a ground rectangle at the overview angle (in the band between ClearTop and
        /// ClearBottom).</summary>
        public void OverviewOf(Rect b, out Vector3 focus, out float distance)
        {
            float band = Mathf.Clamp(1f - ClearTop - ClearBottom, 0.4f, 1f);
            float half = Mathf.Max(b.height * 0.5f, b.width * 0.5f * band / 1.6f) * 0.9f / band;
            distance = Mathf.Clamp(half / Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad), MinDistance, MaxDistance);
            // the band's middle sits (ClearTop - ClearBottom) / 2 of the screen below its centre: aim that much further up the
            // ground (screen height covers about 2 x half / sin(pitch) of ground at the overview pitch)
            float shift = (ClearTop - ClearBottom) * 0.5f * 2f * half / Mathf.Sin(62f * Mathf.Deg2Rad);
            focus = new Vector3(b.center.x, 0f, b.center.y - b.height * 0.04f + shift);
        }

        public void LookAt(Vector3 focus, float distance, float yaw, float pitch)
        {
            Focus = focus; Distance = Mathf.Clamp(distance, MinDistance, MaxDistance); Yaw = yaw; Pitch = Mathf.Clamp(pitch, 10f, 89f);
            Framing = false;
        }

        /// <summary>Pan in screen-aligned ground directions; amounts are fractions of the current distance.</summary>
        public void Pan(float right, float forward)
        {
            Framing = false;
            var rot = Quaternion.Euler(0f, Yaw, 0f);
            Focus += rot * new Vector3(right, 0f, forward) * Distance;
            Focus.x = Mathf.Clamp(Focus.x, worldBounds.xMin, worldBounds.xMax);
            Focus.z = Mathf.Clamp(Focus.z, worldBounds.yMin, worldBounds.yMax);
        }

        public void Zoom(float factor) { Framing = false; Distance = Mathf.Clamp(Distance * factor, MinDistance, MaxDistance); }
        public void Rotate(float dyaw, float dpitch) { Framing = false; Yaw += dyaw; Pitch = Mathf.Clamp(Pitch + dpitch, 10f, 89f); }

        /// <summary>Camera position for the current state (as Apply places it, before the height follow).</summary>
        public Vector3 Eye => Focus - Quaternion.Euler(Pitch, Yaw, 0f) * Vector3.forward * Distance;
        /// <summary>Unit view direction for the current state.</summary>
        public Vector3 Forward => Quaternion.Euler(Pitch, Yaw, 0f) * Vector3.forward;

        public void Apply(Camera cam, WorldLayout layout)
        {
            if (layout != null) Focus.y = Mathf.Lerp(Focus.y, layout.HeightAt(Focus.x, Focus.z), 0.5f);
            var rot = Quaternion.Euler(Pitch, Yaw, 0f);
            cam.transform.SetPositionAndRotation(Focus - rot * Vector3.forward * Distance, rot);
            cam.fieldOfView = FieldOfView;
            cam.nearClipPlane = Mathf.Max(0.1f, Distance * 0.01f);
            cam.farClipPlane = Distance * 4f + 400f;
            Looks.SetGlobals(Distance * 0.9f, Distance * 3.2f + 150f);
        }
    }
}
