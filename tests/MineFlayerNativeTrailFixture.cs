using System;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;

namespace UnityEngine
{
    public static class Mathf
    {
        public static float Clamp01(float value) { return Math.Max(0, Math.Min(1, value)); }
        public static int Min(int a, int b) { return Math.Min(a, b); }
        public static float Floor(float value) { return (float)Math.Floor(value); }
        public static float InverseLerp(float a, float b, float v) { return a == b ? 0 : Clamp01((v-a)/(b-a)); }
        public static float Lerp(float a, float b, float t) { return a+(b-a)*Clamp01(t); }
    }
    public struct Quaternion
    {
        public Vector3 eulerAngles;
        public static Quaternion identity { get { return new Quaternion(); } }
        public static Quaternion Euler(float x, float y, float z)
        { return new Quaternion { eulerAngles = new Vector3(x, y, z) }; }
        public static float Angle(Quaternion a, Quaternion b)
        { return Math.Abs(a.eulerAngles.z - b.eulerAngles.z); }
    }
    public static class Debug { public static void LogFormat(string text, params object[] args) { } }
}
public class BraveBehaviour : MonoBehaviour
{
    public Renderer renderer;
    public SpeculativeRigidbody specRigidbody;
}
public static class BraveTime { public static float ScaledTimeSinceStartup; }
public sealed class PhysicsEngine
{
    public static bool HasInstance;
    public static readonly PhysicsEngine Instance = new PhysicsEngine();
    public event Action OnPostRigidbodyMovement;
}
public static class NativeTrailVectorExtensions
{
    public static Vector3 RotateBy(this Vector3 v, Quaternion q)
    {
        double angle = q.eulerAngles.z * Math.PI / 180.0;
        return new Vector3((float)(v.x * Math.Cos(angle) - v.y * Math.Sin(angle)),
            (float)(v.x * Math.Sin(angle) + v.y * Math.Cos(angle)), v.z);
    }
}
public static partial class MineFlayerTrailTests
{
    private static void MoveNativeTrail(CustomTrailRenderer trail, float time, float x)
    {
        BraveTime.ScaledTimeSinceStartup = time;
        trail.transform.position = new Vector3(x, 4, -.1f);
        typeof(CustomTrailRenderer).GetMethod("OnPostRigidbodyMovement",
            BindingFlags.Instance | BindingFlags.NonPublic).Invoke(trail, null);
    }

    private static void CollapsedMesh(Mesh mesh, int count)
    {
        Fill(mesh, count);
        for (int i = 0; i < count; i++)
        {
            mesh.vertices[i] = new Vector3(2, 3, 4);
            mesh.uv[i] = new Vector2(float.NaN, i % 2);
        }
    }

    private static void NativeTrailTests()
    {
        var f = new Fixture();
        CustomTrailRenderer trail = f.live.CustomTrailRenderer;
        trail.colors = new[] { Color.white, new Color(1,0,0,0) };
        trail.widths = new[] { .6f, .1f };
        trail.lifeTime = .3f;
        trail.Awake(); trail.Start();
        MoveNativeTrail(trail, 10, 2);
        Mesh mesh = trail.GetComponent<MeshFilter>().sharedMesh;
        bool nativeCollapsed = mesh.vertexCount == 4 && mesh.triangles.Count == 6;
        for (int i = 0; i < mesh.vertexCount; i++)
            nativeCollapsed &= float.IsNaN(mesh.uv[i].x) && mesh.uv[i].y == i % 2
                && mesh.vertices[i].sqrMagnitude == 0;
        Check(nativeCollapsed, "native equal-age bootstrap is collapsed NaN UV");
        var resources = f.Resources();
        var sampler = new MineFlayerTrailSampler(resources, f.live);
        bool accepted = !Throws(() => sampler.Sample());
        Check(accepted && sampler.Current.Count == 0 && !sampler.Current.Visible,
            "native collapsed bootstrap publishes empty");
        Check(float.IsNaN(mesh.uv[0].x) && mesh.vertexCount == 4 && mesh.writes == 0,
            "native collapsed source remains untouched");
        MoveNativeTrail(trail, 10.1f, 2.25f);
        accepted = !Throws(() => sampler.Sample());
        Check(accepted && sampler.Current.Visible && sampler.Current.Count == mesh.vertexCount
            && sampler.Current.UV[0].x == mesh.uv[0].x && sampler.Current.UV[3].x == mesh.uv[3].x,
            "native bootstrap recovers full strip");
        var view = new MineFlayerTrailVisual(resources);
        Check(view.Apply(sampler.Current) && Field<MeshRenderer>(view, "renderer").enabled,
            "native recovered strip reaches pure view");

        var host = Host(f, 700, 3); host.Queue(); EndFrame(host, 1);
        object handle = host.Handle(700);
        trail.Clear(); trail.Reenable();
        MoveNativeTrail(trail, 10.2f, 3);
        EndFrame(host, 1.1f);
        Check(host.Latest(700) != null && host.Latest(700).Count == 0 && host.Errors == 0
            && !EtgMultiplayerPlugin.Released(handle),
            "native reuse collapsed frame keeps capture alive");
        if (!Throws(() => sampler.Sample())) view.Apply(sampler.Current);
        Check(!Field<MeshRenderer>(view, "renderer").enabled,
            "native reuse collapsed frame clears old visual");
        MoveNativeTrail(trail, 10.3f, 3.25f);
        EndFrame(host, 1.2f);
        Check(host.Latest(700) != null && host.Latest(700).Visible && host.Errors == 0
            && EtgMultiplayerPlugin.Sequence(handle) == 3,
            "native reuse recovers same capture identity");
        host.Clear(); view.Dispose();

        trail.Clear(); trail.Reenable();
        MoveNativeTrail(trail, 11, 5);
        host = Host(f, 701, 0); host.Queue(); EndFrame(host, 2);
        host.HostFrame(2.01f, false);
        var client = Client(f, 701);
        foreach (byte[] packet in host.Sent) client.ClientReceive(packet, 2.02f);
        client.ClientTick(2.03f);
        MineFlayerTrailWire.Frame delivered;
        float received;
        Check(host.Errors == 0 && client.Replay.TryGet(701, out delivered, out received)
            && !delivered.Ended && delivered.Mesh.Count == 0,
            "native first empty frame crosses actual sender and replay");
        MoveNativeTrail(trail, 11.1f, 5.25f);
        int sent = host.Sent.Count;
        EndFrame(host, 2.1f); host.HostFrame(2.11f, false);
        for (int i = sent; i < host.Sent.Count; i++) client.ClientReceive(host.Sent[i], 2.12f);
        client.ClientTick(2.13f);
        Check(host.Errors == 0 && client.Replay.TryGet(701, out delivered, out received)
            && !delivered.Ended && delivered.Sequence == 2 && delivered.Mesh.Count == 4,
            "native first empty frame recovers across actual transport");
        Check(client.ClientView(701) != null
            && Field<MeshRenderer>(client.ClientView(701), "renderer").enabled,
            "native recovered network frame is displayed");
        client.ClientClear(); host.HostClear();

        Action<Mesh>[] bad = {
            m => m.vertices[3] = new Vector3(2.00001f, 3, 4),
            m => m.vertices[3] = new Vector3(2, 3.00001f, 4),
            m => m.vertices[3] = new Vector3(2, 3, 4.00001f),
            m => m.uv[3] = new Vector2(float.PositiveInfinity, 1),
            m => m.uv[3] = new Vector2(0, 1),
            m => m.uv[3] = new Vector2(float.NaN, 0),
            m => m.colors[3] = new Color(float.NaN, 0, 0, 0),
            m => m.triangles[5] = 0,
            m => CollapsedMesh(m, 6),
            m => m.vertices[0] = new Vector3(float.NaN, 3, 4),
            m => { for (int i=0; i<4; i++) m.vertices[i] = new Vector3(float.PositiveInfinity,3,4); }
        };
        for (int i = 0; i < bad.Length; i++)
        {
            Fill(mesh, 4); sampler.Sample(); var old = sampler.Current;
            CollapsedMesh(mesh, 4); bad[i](mesh);
            Check(Throws(() => sampler.Sample()) && ReferenceEquals(old, sampler.Current)
                && old.Visible && old.Count == 4, "collapsed near miss rejects atomically " + i);
        }
        CollapsedMesh(mesh, 4);
        trail.transform.position = new Vector3(float.NaN, 0, 0);
        Check(Throws(() => sampler.Sample()), "collapsed invalid world transform rejected");
        trail.transform.position = new Vector3();
        CollapsedMesh(mesh, 4);
        for (int i = 0; i < 4; i++) mesh.uv[i] = new Vector2(0, i % 2);
        sampler.Sample();
        Check(sampler.Current.Count == 4 && sampler.Current.Visible,
            "finite collapsed mesh is not reclassified");
        Fill(mesh, 4); mesh.uv[2] = new Vector2(float.PositiveInfinity, 1);
        string message = "";
        try { sampler.Sample(); } catch (InvalidOperationException e) { message = e.Message; }
        Check(message.Contains("index=2/4") && message.Contains("worldFinite=True")
            && message.Contains("uv=(Infinity,1)") && message.Contains("colorFinite=True"),
            "invalid trail diagnostics retain field identity");
    }
}
