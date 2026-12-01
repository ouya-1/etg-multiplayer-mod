using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // Render-only visual smoothing: authoritative transform positions stay exact for hitboxes
    // and gameplay logic; only the camera render pass slides out small network jumps over ~45ms.
    internal static class DrawSmoothing
    {
        private sealed class Entry
        {
            public Transform T;
            public Vector3 Off;
            public Vector3 Applied;
            public bool On;
        }

        private const float MaxHop = 1.5f;
        internal const float ProjectileMaxHop = 0.125f;
        private const float HalfLife = 0.045f;
        private static readonly Dictionary<int, Entry> entries = new Dictionary<int, Entry>();
        private static readonly List<int> gone = new List<int>();
        private static bool hooked;

        public static void Corrected(Component c, Vector2 drawnAt, Vector2 exact)
        {
            if (c == null) return;
            Vector2 delta = drawnAt - exact;
            if (delta.sqrMagnitude < 0.000001f) return;
            EnsureHooked();
            Transform t = c.transform;
            int id = t.GetInstanceID();
            Entry e;
            if (!entries.TryGetValue(id, out e))
            {
                e = new Entry();
                e.T = t;
                entries[id] = e;
            }
            Vector3 nextOff = e.Off + new Vector3(delta.x, delta.y, 0f);
            if (c is Projectile)
            {
                e.Off = delta.magnitude < ProjectileMaxHop
                    ? Vector3.ClampMagnitude(nextOff, ProjectileMaxHop) : Vector3.zero;
            }
            else if (delta.magnitude < MaxHop && nextOff.magnitude < MaxHop) e.Off = nextOff;
            else e.Off = Vector3.zero;
        }

        public static void Clear(Component c)
        {
            if (c == null) return;
            int id = c.transform.GetInstanceID();
            Entry e;
            if (!entries.TryGetValue(id, out e)) return;
            if (e.On)
            {
                if (e.T != null) e.T.position -= e.Applied;
                e.On = false;
            }
            e.Off = Vector3.zero;
            entries.Remove(id);
        }

        public static void ClearAll()
        {
            TakeOff();
            entries.Clear();
        }

        public static void Tick()
        {
            if (entries.Count == 0) return;
            TakeOff();
            float k = Mathf.Pow(0.5f, Time.unscaledDeltaTime / HalfLife);
            gone.Clear();
            foreach (KeyValuePair<int, Entry> kv in entries)
            {
                Entry e = kv.Value;
                if (e.T == null)
                {
                    gone.Add(kv.Key);
                    continue;
                }
                e.Off *= k;
                if (e.Off.sqrMagnitude < 0.0004f)
                {
                    e.Off = Vector3.zero;
                    gone.Add(kv.Key);
                }
            }
            for (int i = 0; i < gone.Count; i++) entries.Remove(gone[i]);
        }

        private static void EnsureHooked()
        {
            if (hooked) return;
            hooked = true;
            Camera.onPreCull += OnPreCullCamera;
            Camera.onPostRender += OnPostRenderCamera;
        }

        private static void OnPreCullCamera(Camera cam)
        {
            if (cam == Camera.main) PutOn();
        }

        private static void OnPostRenderCamera(Camera cam)
        {
            if (cam == Camera.main) TakeOff();
        }

        private static void PutOn()
        {
            foreach (Entry e in entries.Values)
            {
                if (e.T != null && !e.On && e.Off != Vector3.zero)
                {
                    e.T.position += e.Off;
                    e.Applied = e.Off;
                    e.On = true;
                }
            }
        }

        private static void TakeOff()
        {
            foreach (Entry e in entries.Values)
            {
                if (e.On)
                {
                    if (e.T != null) e.T.position -= e.Applied;
                    e.On = false;
                }
            }
        }
    }
}
