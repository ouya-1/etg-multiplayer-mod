using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public sealed class MineFlayerTrailVisual : IDisposable
    {
        private GameObject root;
        private Mesh mesh;
        private MeshRenderer renderer;
        private Material material;
        private readonly List<Vector3> positions = new List<Vector3>();
        private readonly List<Vector2> uv = new List<Vector2>();
        private readonly List<Color> colors = new List<Color>();
        private readonly List<int> indices = new List<int>();
        private bool disposed;

        public MineFlayerTrailVisual(MineFlayerTrailResources resources)
        {
            if (resources == null || resources.Material == null) throw new ArgumentNullException("resources");
            try
            {
                root = new GameObject("EtgmMineFlayerTrail");
                mesh = new Mesh();
                mesh.MarkDynamic();
                root.AddComponent<MeshFilter>().sharedMesh = mesh;
                renderer = root.AddComponent<MeshRenderer>();
                material = new Material(resources.Material);
                renderer.sharedMaterial = material;
                renderer.enabled = false;
            }
            catch { Dispose(); throw; }
        }

        public bool Apply(MineFlayerTrailSampler.Snapshot frame)
        {
            if (disposed || !MineFlayerTrailSampler.Valid(frame)) return false;
            try
            {
                positions.Clear();
                uv.Clear();
                colors.Clear();
                for (int i = 0; i < frame.Count; i++)
                {
                    positions.Add(frame.Positions[i]);
                    uv.Add(frame.UV[i]);
                    colors.Add(frame.Colors[i]);
                }
                int indexCount = MineFlayerTrailSampler.IndexCount(frame.Count);
                if (indices.Count != indexCount)
                {
                    indices.Clear();
                    for (int i = 0; i < indexCount; i++) indices.Add(MineFlayerTrailSampler.StripIndex(i));
                }
                mesh.Clear();
                mesh.SetVertices(positions);
                mesh.SetUVs(0, uv);
                mesh.SetColors(colors);
                mesh.SetTriangles(indices, 0, false);
                mesh.RecalculateBounds();
                root.layer = frame.Layer;
                renderer.sortingLayerID = frame.SortingLayer;
                renderer.sortingOrder = frame.SortingOrder;
                renderer.enabled = frame.Visible;
                return true;
            }
            catch { Dispose(); throw; }
        }

        public void Hide()
        {
            if (disposed) return;
            renderer.enabled = false;
            mesh.Clear();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (renderer != null) renderer.enabled = false;
            if (root != null) UnityEngine.Object.Destroy(root);
            if (mesh != null) UnityEngine.Object.Destroy(mesh);
            if (material != null) UnityEngine.Object.Destroy(material);
            root = null;
            mesh = null;
            renderer = null;
            material = null;
        }
    }
}
