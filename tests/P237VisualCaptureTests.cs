using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2 { public float x, y; }
    public struct Vector3
    {
        public float x, y, z;
        public static Vector3 operator -(Vector3 left, Vector3 right)
        { return new Vector3 { x = left.x - right.x, y = left.y - right.y, z = left.z - right.z }; }
    }
    public struct Color32 { public byte r, g, b, a; }
    public static class Color { public static Color32 white = new Color32 { r = 255, g = 255, b = 255, a = 255 }; }
    public static class Mathf { public static float Abs(float value) { return Math.Abs(value); } }
    public class GameObject { public bool activeInHierarchy = true; public int layer; }
    public class Transform
    {
        public Vector3 position;
        public Vector3 TransformPoint(Vector3 value)
        { return new Vector3 { x = value.x + position.x, y = value.y + position.y, z = value.z + position.z }; }
    }
    public class Shader { public string name = "tk2d/CutoutVertexColorTintableTilted"; }
    public class Material
    {
        public Shader shader = new Shader();
        public bool HasProperty(string name) { return false; }
        public float GetFloat(string name) { return 0f; }
        public Color32 GetColor(string name) { return Color.white; }
    }
    public class MeshRenderer
    {
        public bool enabled = true;
        public string sortingLayerName = "Player";
        public int sortingOrder;
        public Material sharedMaterial = new Material();
    }
    public class Mesh
    {
        public Vector3[] vertices;
        public Vector2[] uv;
        public Color32[] colors32;
        public int[] triangles;
        public int subMeshCount = 1;
        public int vertexCount { get { return vertices.Length; } }
        public void GetTriangles(List<int> values, int submesh) { values.Clear(); values.AddRange(triangles); }
        public void GetVertices(List<Vector3> values) { values.Clear(); values.AddRange(vertices); }
        public void GetUVs(int channel, List<Vector2> values) { values.Clear(); values.AddRange(uv); }
        public void GetColors(List<Color32> values) { values.Clear(); values.AddRange(colors32); }
    }
    public class MeshFilter
    {
        public Mesh sharedMesh;
        public GameObject gameObject = new GameObject();
        public Transform transform = new Transform();
    }
}
public class tk2dBaseSprite
{
    public MeshRenderer renderer = new MeshRenderer();
    public GameObject gameObject = new GameObject();
    public Color32 color = Color.white;
    public int spriteId;
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NetworkProjectile { public Vector3 position; public ushort spriteId; }
        private sealed class LocalPlayerMesh { public tk2dBaseSprite sprite = new tk2dBaseSprite(); public PlayerMeshFrame frame = new PlayerMeshFrame(); }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static void Check(bool condition, string label)
        {
            if (!condition) throw new Exception(label);
            Console.WriteLine("PASS " + label);
        }
        private static Mesh Geometry(int quads)
        {
            Mesh mesh = new Mesh { vertices = new Vector3[quads * 4], uv = new Vector2[quads * 4],
                colors32 = new Color32[quads * 4], triangles = new int[quads * 6] };
            int[] pattern = { 0, 1, 2, 0, 2, 3 };
            for (int index = 0; index < mesh.triangles.Length; index++) mesh.triangles[index] = index / 6 * 4 + pattern[index % 6];
            return mesh;
        }
        public static void RunP237Capture()
        {
            MeshFilter filter = new MeshFilter { sharedMesh = Geometry(2) };
            filter.transform.position = new Vector3 { x = 20f, y = 30f };
            LocalPlayerMesh first = new LocalPlayerMesh();
            Check(ReadLocalPlayerMesh(filter, first), "initial mesh capture");
            Vector3[] originalVertices = first.frame.vertices;
            Vector2[] originalUv = first.frame.uv;
            Color32[] originalColors = first.frame.colors;
            filter.sharedMesh.vertices[0].x = 7f;
            filter.sharedMesh.uv[0].x = .5f;
            filter.sharedMesh.colors32[0].r = 80;
            Check(ReadLocalPlayerMesh(filter, first) && first.frame.vertices[0].x == 7f
                && first.frame.uv[0].x == .5f && first.frame.colors[0].r == 80 && first.frame.shot.position.x == 20f,
                "native changes copied without accumulating transforms");
            Check(ReferenceEquals(originalVertices, first.frame.vertices) && ReferenceEquals(originalUv, first.frame.uv)
                && ReferenceEquals(originalColors, first.frame.colors), "stable topology reuses all frame arrays");
            for (int index = 0; index < 256; index++) ReadLocalPlayerMesh(filter, first);
            long before = GC.GetAllocatedBytesForCurrentThread();
            bool valid = true;
            for (int index = 0; index < 4096; index++) valid &= ReadLocalPlayerMesh(filter, first);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Check(valid && allocated == 0, "4096 steady geometry reads allocate zero bytes");
            LocalPlayerMesh second = new LocalPlayerMesh();
            filter.sharedMesh.vertices[0].x = 9f;
            Check(ReadLocalPlayerMesh(filter, second) && first.frame.vertices[0].x == 7f && second.frame.vertices[0].x == 9f,
                "shared scratch never aliases another frame");
            filter.sharedMesh = Geometry(1);
            Check(ReadLocalPlayerMesh(filter, first) && first.frame.vertices.Length == 4
                && !ReferenceEquals(originalVertices, first.frame.vertices), "topology shrink resizes frame once");
            filter.sharedMesh = Geometry(3);
            Check(ReadLocalPlayerMesh(filter, first) && first.frame.vertices.Length == 12, "topology growth refreshes all channels");
            filter.sharedMesh.colors32 = new Color32[0];
            first.sprite.color = new Color32 { r = 123, a = 255 };
            Check(ReadLocalPlayerMesh(filter, first) && first.frame.colors[11].r == 123, "missing colors use sprite fallback");
            filter.sharedMesh.uv = new Vector2[1];
            Check(!ReadLocalPlayerMesh(filter, first), "short UV rejects frame");
            filter.sharedMesh = Geometry(2);
            Array.Clear(filter.sharedMesh.triangles, 6, 6);
            Check(ReadLocalPlayerMesh(filter, first) && first.frame.vertices.Length == 4, "unused index suffix preserves active prefix");
            filter.sharedMesh.triangles[1] = 9;
            Check(!ReadLocalPlayerMesh(filter, first), "invalid quad indices rejected");
            Console.WriteLine("P237_CAPTURE PASS allocated=" + allocated + " nativeUnity=false");
        }
    }
}
