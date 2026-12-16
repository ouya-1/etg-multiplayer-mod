using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // Capture the native strip after its mesh update, not a locally simulated trail.
    public sealed class MineFlayerTrailSampler
    {
        public const int MaxVertices = 2048;
        public sealed class Snapshot
        {
            public bool Visible;
            public int Count, Layer, SortingLayer, SortingOrder;
            public Vector3[] Positions = new Vector3[0];
            public Vector2[] UV = new Vector2[0];
            public Color[] Colors = new Color[0];

            internal void Reserve(int count)
            {
                if (Positions.Length >= count) return;
                int capacity = Math.Min(MaxVertices, Math.Max(count, Math.Max(16, Positions.Length * 2)));
                Positions = new Vector3[capacity];
                UV = new Vector2[capacity];
                Colors = new Color[capacity];
            }
        }

        private readonly CustomTrailRenderer source;
        private readonly List<Vector3> positions = new List<Vector3>();
        private readonly List<Vector2> uv = new List<Vector2>();
        private readonly List<Color> colors = new List<Color>();
        private readonly List<int> indices = new List<int>();
        private Snapshot current = new Snapshot(), pending = new Snapshot();

        public MineFlayerTrailSampler(MineFlayerTrailResources resources, Projectile projectile)
        {
            if (resources == null) throw new ArgumentNullException("resources");
            source = resources.Bind(projectile);
        }

        // Borrowed until the next successful sample. Failures never publish partial geometry.
        public Snapshot Current { get { return current; } }

        public void Sample()
        {
            if (source == null) throw new InvalidOperationException("Mine Flayer trail source gone");
            MeshFilter filter = source.GetComponent<MeshFilter>();
            MeshRenderer renderer = source.GetComponent<MeshRenderer>();
            if ((filter == null) != (renderer == null))
                throw new InvalidOperationException("Mine Flayer trail renderer incomplete");
            pending.Count = 0;
            pending.Visible = false;
            pending.Layer = source.gameObject.layer;
            pending.SortingLayer = renderer == null ? 0 : renderer.sortingLayerID;
            pending.SortingOrder = renderer == null ? 0 : renderer.sortingOrder;
            if (renderer != null && renderer.enabled && source.gameObject.activeInHierarchy)
            {
                Mesh mesh = filter.sharedMesh;
                if (mesh == null) throw new InvalidOperationException("Mine Flayer trail mesh missing");
                int count = mesh.vertexCount;
                if (count < 0 || count > MaxVertices || (count != 0 && (count < 4 || count % 2 != 0))
                    || mesh.subMeshCount < 0 || mesh.subMeshCount > 1
                    || (count != 0 && mesh.subMeshCount != 1)
                    || (mesh.subMeshCount != 0 && (mesh.GetTopology(0) != MeshTopology.Triangles
                        || mesh.GetIndexCount(0) != (uint)IndexCount(count))))
                    throw new InvalidOperationException("Mine Flayer trail mesh domain changed");
                mesh.GetVertices(positions);
                mesh.GetUVs(0, uv);
                mesh.GetColors(colors);
                indices.Clear();
                if (mesh.subMeshCount != 0) mesh.GetTriangles(indices, 0);
                if (positions.Count != count || uv.Count != count || colors.Count != count
                    || indices.Count != IndexCount(count))
                    throw new InvalidOperationException("Mine Flayer trail mesh capture truncated");
                for (int i = 0; i < indices.Count; i++)
                    if (indices[i] != StripIndex(i))
                        throw new InvalidOperationException("Mine Flayer trail topology changed");
                bool collapsed = NativeCollapsedStrip(count);
                pending.Reserve(count);
                for (int i = 0; i < count; i++)
                {
                    Vector3 position = source.transform.TransformPoint(positions[i]);
                    if (!Finite(position) || (!collapsed && !Finite(uv[i])) || !Finite(colors[i]))
                        throw new InvalidOperationException(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                            "Mine Flayer trail vertex invalid index={0}/{1} worldFinite={2} uv=({3:R},{4:R}) colorFinite={5}",
                            i, count, Finite(position), uv[i].x, uv[i].y, Finite(colors[i])));
                    pending.Positions[i] = position;
                    pending.UV[i] = uv[i];
                    pending.Colors[i] = colors[i];
                }
                pending.Count = collapsed ? 0 : count;
                pending.Visible = pending.Count != 0;
            }
            if (!Valid(pending)) throw new InvalidOperationException("Mine Flayer trail frame invalid");
            Snapshot old = current;
            current = pending;
            pending = old;
        }

        private bool NativeCollapsedStrip(int count)
        {
            // Native creation/reuse starts with two coincident points of equal age.
            // Its UV division is 0/0, but both triangles have exactly zero area.
            if (count != 4 || !Finite(positions[0])) return false;
            Vector3 first = positions[0];
            for (int i = 0; i < count; i++)
                if (positions[i].x != first.x || positions[i].y != first.y || positions[i].z != first.z
                    || !float.IsNaN(uv[i].x) || uv[i].y != i % 2) return false;
            return true;
        }

        public static int IndexCount(int count) { return count == 0 ? 0 : (count / 2 - 1) * 6; }

        public static int StripIndex(int index)
        {
            int first = index / 6 * 2;
            switch (index % 6)
            {
                case 0: return first;
                case 1: return first + 1;
                case 2: return first + 2;
                case 3: return first + 3;
                case 4: return first + 2;
                default: return first + 1;
            }
        }

        internal static bool Valid(Snapshot frame)
        {
            if (frame == null || frame.Count < 0 || frame.Count > MaxVertices
                || (frame.Count != 0 && (frame.Count < 4 || frame.Count % 2 != 0))
                || frame.Visible != (frame.Count != 0) || frame.Layer < 0 || frame.Layer > 31
                || frame.SortingOrder < short.MinValue || frame.SortingOrder > short.MaxValue
                || frame.Positions == null || frame.Positions.Length < frame.Count
                || frame.UV == null || frame.UV.Length < frame.Count
                || frame.Colors == null || frame.Colors.Length < frame.Count) return false;
            for (int i = 0; i < frame.Count; i++)
                if (!Finite(frame.Positions[i]) || !Finite(frame.UV[i]) || !Finite(frame.Colors[i])) return false;
            return true;
        }

        private static bool Finite(float v) { return !float.IsNaN(v) && !float.IsInfinity(v); }
        private static bool Finite(Vector3 v) { return Finite(v.x) && Finite(v.y) && Finite(v.z); }
        private static bool Finite(Vector2 v) { return Finite(v.x) && Finite(v.y); }
        private static bool Finite(Color v) { return Finite(v.r) && Finite(v.g) && Finite(v.b) && Finite(v.a); }
    }
}
