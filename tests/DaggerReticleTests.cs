using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// Shared rendering stand-ins are extracted from EnemyLaserRuntimeTests.cs.
// This fixture compiles the complete production dagger module, not copies of it.
public static class ComponentExtensions
{
    public static T GetComponent<T>(this Component component) where T : class { return component.gameObject.GetComponent<T>(); }
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name) { return type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic); }
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic); }
    }
}
public class tk2dSlicedSprite : tk2dTiledSprite
{
    public int SpriteWrites;
    public new void SetSprite(tk2dSpriteCollectionData collection, int id) { SpriteWrites++; base.SetSprite(collection, id); }
    public Vector2 anchorOffset;
    public bool BorderOnly, TileStretchedSprites, ignoresTiltworldDepth;
    public float borderTop, borderBottom, borderLeft, borderRight, borderCornerBottom;
    public void UpdateZDepthAttached(float z, float y, bool perpendicular) { }
}
public class LineReticleController : Component { }
public class ResourcefulRatController : Component { public GameObject ReticleQuad; }
public class DraGunKnifeController : Component { public GameObject ReticleQuad; }
public class AIBulletBank { public AIActor aiActor; }
namespace Brave.BulletScript
{
    public class Script { public AIBulletBank BulletBank; }
}
public class ResourcefulRatDaggers1 : Brave.BulletScript.Script
{
    private List<GameObject> m_reticles = new List<GameObject>();
    public List<GameObject> Lines { get { return m_reticles; } }
    protected IEnumerator Top() { yield break; }
    public void OnForceEnded() { }
    private void CleanupReticles() { }
}
public class ResourcefulRatQuickDaggers1 : Brave.BulletScript.Script
{
    private List<GameObject> m_reticles = new List<GameObject>();
    public List<GameObject> Lines { get { return m_reticles; } }
    protected IEnumerator Top() { yield break; }
    public void OnForceEnded() { }
    private void CleanupReticles() { }
}
public class DraGunKnifeDaggers1 : Brave.BulletScript.Script
{
    private List<LineReticleController> m_reticles = new List<LineReticleController>();
    public List<LineReticleController> Lines { get { return m_reticles; } }
    protected IEnumerator Top() { yield break; }
    public void OnForceEnded() { }
    private void CleanupReticles() { }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public bool IsClient, hosting, sessionStarted = true, ready = true;
        public int hostFloorCounter = 7, myFloor = 7;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private sealed class EnemyState { public AIActor actor; public int floor = 7; public bool visible = true; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly HashSet<int> tombstones = new HashSet<int>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<string> logs = new List<string>();
        private bool CanCreateEnemyDummies() { return ready; }
        private bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }
        private void LogBoth(string message) { logs.Add(message); }
        private bool BroadcastWorldPacket(byte[] packet) { sent.Add(packet); return true; }
        private bool TryFindEnemyActor(AIActor actor, out int id)
        {
            foreach (var pair in enemyStates) if (pair.Value.actor == actor) { id = pair.Key; return true; }
            id = -1; return false;
        }
        private static int checks, failures;
        private static void Check(bool value, string name)
        {
            checks++; if (!value) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private static DaggerReticleWire.Line Line(uint id)
        {
            return new DaggerReticleWire.Line { Id = id, Kind = DaggerReticleWire.Rat,
                Collection = BossChildrenWire.Key("reticle"), Sprite = 1, Length = 1000f, Width = 5f,
                X = 10.5f, Y = -20.5f, Z = 19.5f, Angle = 123.5f, ScaleX = 2f, ScaleY = 0.5f,
                Height = 0.1f, Flags = 7, R = 12, G = 25, B = 35, A = 100 };
        }
        private static DaggerReticleWire.Frame Frame(uint sequence, int count)
        {
            var frame = new DaggerReticleWire.Frame { Enemy = 0, Sequence = sequence, Lines = new DaggerReticleWire.Line[count] };
            for (int i = 0; i < count; i++) frame.Lines[i] = Line((uint)i + 1);
            return frame;
        }
        private static byte[] Packet(uint sequence, int count) { return DaggerReticleWire.Encode(Frame(sequence, count), ProtocolRevision); }
        private static void WireCases()
        {
            DaggerReticleWire.Frame decoded;
            byte[] bytes = Packet(1, 17);
            Check(bytes.Length == 900, "seventeen native lines fit one datagram");
            Check(Packet(1, DaggerReticleWire.MaxLines).Length <= WireProtocol.MaxInnerPayload, "maximum set fits envelope budget");
            Check(DaggerReticleWire.TryRead(bytes, ProtocolRevision, out decoded) && decoded.Enemy == 0 && decoded.Lines.Length == 17, "zero owner and complete set roundtrip");
            var line = decoded.Lines[0];
            Check(line.Id == 1 && line.Collection == Line(1).Collection && line.Sprite == 1 && line.Kind == DaggerReticleWire.Rat, "line identity and resource roundtrip");
            Check(line.X == 10.5f && line.Y == -20.5f && line.Z == 19.5f && line.Angle == 123.5f
                && line.ScaleX == 2f && line.ScaleY == 0.5f && line.Height == 0.1f, "world pose roundtrip");
            Check(line.Length == 1000 && line.Width == 5 && line.Flags == 7 && line.R == 12 && line.G == 25 && line.B == 35 && line.A == 100, "geometry and tint roundtrip");
            for (int size = 0; size < bytes.Length; size++)
            {
                byte[] truncated = new byte[size]; Array.Copy(bytes, truncated, size);
                Check(!DaggerReticleWire.Valid(truncated, ProtocolRevision), "truncated set rejected " + size);
            }
            byte[] extra = new byte[bytes.Length + 1]; Array.Copy(bytes, extra, bytes.Length);
            Check(!DaggerReticleWire.Valid(extra, ProtocolRevision), "trailing bytes rejected");
            foreach (int offset in new[] { 0, 4, 5, 6, 7, 14, 15 })
            {
                byte[] bad = (byte[])bytes.Clone(); bad[offset] ^= 0x40;
                Check(!DaggerReticleWire.Valid(bad, ProtocolRevision), "header field rejected " + offset);
            }
            Check(DaggerReticleWire.Valid(Packet(2, 0), ProtocolRevision), "empty set is explicit end");
            Check(DaggerReticleWire.Encode(Frame(1, 21), ProtocolRevision) == null, "line count bounded");
            Check(DaggerReticleWire.Encode(Frame(0, 1), ProtocolRevision) == null, "zero sequence rejected");
            var duplicate = Frame(1, 2); duplicate.Lines[1].Id = 1;
            Check(!DaggerReticleWire.ValidFrame(duplicate), "duplicate line identity rejected");
            Action<DaggerReticleWire.Line>[] corrupt = {
                l => l.Id = 0, l => l.Collection = 0, l => l.Kind = 3, l => l.Flags = 8,
                l => l.X = float.NaN, l => l.Y = float.PositiveInfinity, l => l.Z = 10001,
                l => l.Angle = 361, l => l.ScaleX = 17, l => l.ScaleY = float.NegativeInfinity,
                l => l.Height = 129, l => l.Length = -1, l => l.Length = 2049,
                l => l.Width = 0, l => l.Width = 17
            };
            for (int i = 0; i < corrupt.Length; i++)
            {
                var bad = Frame(1, 1); corrupt[i](bad.Lines[0]);
                Check(!DaggerReticleWire.ValidFrame(bad), "invalid line value rejected " + i);
            }
            var replay = new DaggerReticleWire.Replay();
            Check(replay.Accept(Frame(uint.MaxValue, 1), 10, false), "first frame accepted");
            Check(!replay.Accept(Frame(uint.MaxValue, 1), 10.2f, false), "duplicate does not refresh lifetime");
            Check(replay.Accept(Frame(1, 0), 10.1f, false), "sequence wrap and end accepted");
            Check(!replay.Accept(Frame(uint.MaxValue, 1), 10.2f, false), "late visible frame cannot revive end");
            Check(!replay.Accept(Frame(2, 1), 11, true), "tombstone never stored");
            Check(!DaggerReticleWire.Fresh(10, 10.351f), "lost end expires");
            Check(!DaggerReticleWire.Fresh(11, 10) && !DaggerReticleWire.Fresh(float.NaN, 10), "bad time cannot draw");
            Check(DaggerReticleWire.Fresh(10, 10.34f), "fresh frame remains visible");
            Check(!replay.Accept(Frame(1, 1), 99, false), "expiry retains watermark");
            replay.Clear();
            for (int i = 0; i < DaggerReticleWire.MaxOwners; i++)
            {
                var owner = Frame(1, 1); owner.Enemy = (ushort)i;
                Check(replay.Accept(owner, 0, false), "bounded owner admitted " + i);
            }
            var overflow = Frame(1, 1); overflow.Enemy = (ushort)DaggerReticleWire.MaxOwners;
            Check(!replay.Accept(overflow, 0, false), "owner count bounded without watermark eviction");
            replay.Remove(0); Check(replay.Accept(overflow, 0, false), "terminal frees owner capacity");
            replay.Clear(); Check(replay.Accept(Frame(1, 1), 0, false), "floor reset clears watermark");
        }
        private AIActor AddEnemy(int id)
        {
            AIActor actor = new GameObject("actor").AddComponent<AIActor>();
            enemyStates[id] = new EnemyState { actor = actor };
            return actor;
        }
        private static tk2dSlicedSprite NativeLine(string name)
        {
            tk2dSlicedSprite sprite = new GameObject(name).AddComponent<tk2dSlicedSprite>();
            sprite.SetSprite(new tk2dSpriteCollectionData { name = "reticle",
                spriteDefinitions = new[] { new tk2dSpriteDefinition(), new tk2dSpriteDefinition(), null } }, 1);
            sprite.dimensions = new Vector2(1000, 5); sprite.anchor = 3;
            sprite.BorderOnly = true; sprite.TileStretchedSprites = true; sprite.borderTop = 0.2f;
            sprite.borderBottom = 0.3f; sprite.borderLeft = 0.4f; sprite.borderRight = 0.5f;
            sprite.borderCornerBottom = 0.1f; sprite.anchorOffset = new Vector2(0.25f, 0.5f);
            sprite.gameObject.layer = 9; sprite.usesOverrideMaterial = true; sprite.renderer.sharedMaterial = new UnityEngine.Object();
            return sprite;
        }
        private static DaggerReticleWire.Frame Last(EtgMultiplayerPlugin plugin)
        {
            DaggerReticleWire.Frame value;
            DaggerReticleWire.TryRead(plugin.sent[plugin.sent.Count - 1], ProtocolRevision, out value);
            return value;
        }
        private sealed class NativeRoutine : IEnumerator, IDisposable
        {
            public Action Step;
            public int Moves, Disposals;
            public bool Throws;
            public object Current { get { return Moves == 1 ? (object)37 : 5; } }
            public bool MoveNext() { Moves++; if (Throws) throw new InvalidOperationException("native failure"); if (Step != null) Step(); return Moves <= 2; }
            public void Reset() { throw new NotSupportedException(); }
            public void Dispose() { Disposals++; }
        }
        private static void CaptureCases()
        {
            var host = new EtgMultiplayerPlugin { hosting = true }; Instance = host;
            var harmony = new HarmonyLib.Harmony(); host.InstallDaggerReticleHooks(harmony);
            Check(harmony.Patched.Count == 6 && DaggerLists.Count == 3, "all three native scripts observed at start and force end");
            Check(harmony.Patched.FindAll(x => x == "CleanupReticles:postfix").Count == 3,
                "cleanup edge observed before native quick dagger fire");
            AIActor actor = host.AddEnemy(0);
            var script = new ResourcefulRatDaggers1 { BulletBank = new AIBulletBank { aiActor = actor } };
            for (int i = 0; i < 17; i++) script.Lines.Add(NativeLine("native-" + i).gameObject);
            tk2dSlicedSprite first = script.Lines[0].GetComponent<tk2dSlicedSprite>();
            first.transform.position = new Vector3(15, 25, 24); first.transform.eulerAngles = new Vector3(0, 0, 123);
            first.FlipX = true; first.color = new Color32(8, 9, 10, 11);
            Time.unscaledTime = 0;
            var native = new NativeRoutine { Step = delegate { first.dimensions = new Vector2(800, 5); } };
            IEnumerator wrapped = native; DaggerScriptPostfix(script, ref wrapped);
            Check(wrapped != native && wrapped.MoveNext() && (int)wrapped.Current == 37, "native first wait preserved");
            Check(native.Moves == 1 && Last(host).Lines.Length == 17 && Last(host).Lines[0].Length == 800, "capture occurs after native geometry configured");
            var sample = Last(host).Lines[0];
            Check(sample.X == 15 && sample.Y == 25 && sample.Z == 24 && sample.Angle == 123 && sample.Flags == 1 && sample.R == 8, "native world geometry and tint captured");
            Check(wrapped.MoveNext() && (int)wrapped.Current == 5 && !wrapped.MoveNext() && native.Disposals == 1, "native later yield completion and disposal preserved");
            native = new NativeRoutine { Throws = true }; wrapped = host.ObserveDaggerRoutine(script, native);
            bool propagated = false;
            try { wrapped.MoveNext(); } catch (InvalidOperationException e) { propagated = e.Message == "native failure"; }
            Check(propagated && native.Disposals == 1, "native exceptions not swallowed");
            int sentCount = host.sent.Count;
            host.IsClient = true; host.ObserveDaggerScript(script);
            host.SampleDaggerOwner(0, host.daggerOwners[0], true);
            Check(host.sent.Count == sentCount, "client cannot capture host reticles");
            host.IsClient = false; host.enemyStates[0].floor = 6; host.ObserveDaggerScript(script);
            host.SampleDaggerOwner(0, host.daggerOwners[0], true);
            Check(host.sent.Count == sentCount, "old floor cannot emit");
            host.enemyStates[0].floor = 7;
            first.renderer.enabled = false; Time.unscaledTime = 0.06f; host.TickDaggerReticles(0.06f);
            Check(Last(host).Lines.Length == 16, "hidden native line omitted");
            foreach (GameObject go in script.Lines) go.activeInHierarchy = false;
            DaggerEndedPostfix(script);
            Check(Last(host).Lines.Length == 0, "force ended native lines emit complete empty set");
            sentCount = host.sent.Count; Time.unscaledTime = 0.2f; host.TickDaggerReticles(0.06f);
            Check(host.sent.Count == sentCount + 1 && Last(host).Lines.Length == 0, "end replay repairs packet loss");
            sentCount = host.sent.Count; Time.unscaledTime = 1; host.TickDaggerReticles(0.06f);
            Check(host.sent.Count == sentCount, "end replay is bounded");
            var quick = new ResourcefulRatQuickDaggers1 { BulletBank = script.BulletBank };
            quick.Lines.Add(NativeLine("quick").gameObject); host.ObserveDaggerScript(quick);
            Check(Last(host).Lines.Length == 1 && Last(host).Lines[0].Id > 17, "quick dagger source and fresh identity");
            quick.Lines[0].activeInHierarchy = false;
            var knife = new DraGunKnifeDaggers1 { BulletBank = script.BulletBank };
            for (int i = 0; i < 7; i++) knife.Lines.Add(NativeLine("knife").gameObject.AddComponent<LineReticleController>());
            host.ObserveDaggerScript(knife);
            Check(Last(host).Lines.Length == 7 && Last(host).Lines[0].Kind == DaggerReticleWire.Knife, "native controller list yields seven knife lines");
            var shrinking = knife.Lines[0].gameObject.GetComponent<tk2dSlicedSprite>();
            knife.Lines.Clear(); shrinking.dimensions = new Vector2(250, 5); shrinking.transform.position = new Vector3(2, 3, 4);
            DaggerEndedPostfix(knife);
            Check(Last(host).Lines.Length == 7 && Last(host).Lines[0].Length == 250 && Last(host).Lines[0].X == 2, "cleanup retains actual shrinking knife sprites");
            actor.healthHaver.IsDead = true; Time.unscaledTime = 1.1f; host.TickDaggerReticles(0.06f);
            Check(Last(host).Lines.Length == 0, "dead owner cannot keep reticles");
            host.DropDaggerReticles(0); Check(host.daggerOwners.Count == 0, "owner terminal drops source references");
        }
        private static void RenderCases()
        {
            var client = new EtgMultiplayerPlugin { IsClient = true }; Instance = client;
            AIActor actor = client.AddEnemy(0);
            tk2dSlicedSprite template = NativeLine("template");
            template.gameObject.AddComponent<LineReticleController>();
            template.gameObject.AddComponent<Projectile>(); template.gameObject.AddComponent<SpeculativeRigidbody>();
            actor.gameObject.AddComponent<ResourcefulRatController>().ReticleQuad = template.gameObject;
            actor.gameObject.AddComponent<DraGunKnifeController>().ReticleQuad = template.gameObject;
            Time.unscaledTime = 10; client.HandleDaggerReticles(Packet(1, 17));
            bool geometryReady = true;
            try { client.TickDaggerReticles(0.01f); } catch (InvalidOperationException) { geometryReady = false; }
            Check(geometryReady, "collection initialized before anchor geometry");
            if (!geometryReady) return;
            DaggerView view = client.daggerViews[0];
            Check(view.sprites.Count == 17, "complete multi-line client view");
            tk2dSlicedSprite sprite = view.sprites[1];
            Check(sprite.transform.position.x == 10.5f && sprite.transform.position.y == -20.5f
                && sprite.transform.eulerAngles.z == 123.5f && sprite.transform.localScale.x == 2, "client world pose matches host");
            Check(sprite.dimensions.x == 1000 && sprite.color.a == 100 && sprite.FlipX && sprite.FlipY && sprite.IsPerpendicular, "client geometry tint and flags");
            Check(sprite.anchor == 3 && sprite.anchorOffset.x == 0.25f && sprite.BorderOnly && sprite.TileStretchedSprites
                && sprite.borderTop == 0.2f && sprite.borderBottom == 0.3f && sprite.borderLeft == 0.4f
                && sprite.borderRight == 0.5f && sprite.borderCornerBottom == 0.1f, "native sliced geometry template copied");
            Check(sprite.transform.parent == null, "reticle independent from frozen actor subtree");
            Check(sprite.gameObject.GetComponent<LineReticleController>() == null && sprite.gameObject.GetComponent<Projectile>() == null
                && sprite.gameObject.GetComponent<SpeculativeRigidbody>() == null && !sprite.CreateBoxCollider, "client view contains no native controller damage or collider");
            Check(sprite.gameObject.layer == 9 && sprite.renderer.sharedMaterial == template.renderer.sharedMaterial, "native layer and material preserved");
            int writes = sprite.SpriteWrites;
            client.TickDaggerReticles(0.01f);
            Check(sprite.SpriteWrites == writes, "unchanged frame avoids geometry writes");
            client.HandleDaggerReticles(Packet(2, 7)); client.TickDaggerReticles(0.01f);
            Check(view.sprites.Count == 7, "missing lines removed atomically");
            client.HandleDaggerReticles(Packet(3, 0)); client.TickDaggerReticles(0.01f);
            Check(view.sprites.Count == 0 && !sprite.renderer.enabled, "explicit end destroys all lines");
            client.HandleDaggerReticles(Packet(2, 17)); client.TickDaggerReticles(0.01f);
            Check(view.sprites.Count == 0, "late packet does not revive ended set");
            client.HandleDaggerReticles(Packet(4, 1)); client.TickDaggerReticles(0.01f);
            Time.unscaledTime = 10.36f; client.HandleDaggerReticles(Packet(4, 1)); client.TickDaggerReticles(0.01f);
            Check(!client.daggerViews.ContainsKey(0), "duplicate cannot prevent stale destruction");
            Time.unscaledTime = 11; client.HandleDaggerReticles(Packet(5, 1)); client.TickDaggerReticles(0.01f);
            client.enemyStates[0].visible = false; client.TickDaggerReticles(0.01f);
            Check(!client.daggerViews.ContainsKey(0), "invisible owner cannot draw");
            client.enemyStates[0].visible = true; client.enemyStates[0].floor = 6; client.TickDaggerReticles(0.01f);
            Check(!client.daggerViews.ContainsKey(0), "old floor cannot draw");
            client.enemyStates[0].floor = 7; client.TickDaggerReticles(0.01f);
            Check(client.daggerViews.ContainsKey(0), "fresh set can render after visibility returns");
            client.tombstones.Add(0); client.TickDaggerReticles(0.01f);
            Check(!client.daggerViews.ContainsKey(0), "tombstone suppresses already stored frame");
            client.tombstones.Clear(); client.ClearDaggerReticles();
            var bad = Frame(1, 2); bad.Lines[1].Collection++;
            client.HandleDaggerReticles(DaggerReticleWire.Encode(bad, ProtocolRevision)); client.TickDaggerReticles(0.01f);
            Check(client.daggerViews[0].sprites.Count == 0, "unknown asset rejects entire set before drawing");
            client.HandleDaggerReticles(Packet(2, 1)); client.TickDaggerReticles(0.01f);
            sprite = client.daggerViews[0].sprites[1]; client.ready = false; client.TickDaggerReticles(0.01f);
            Check(!sprite.renderer.enabled, "loading hides reticles");
            client.ready = true; client.TickDaggerReticles(0.01f);
            Check(sprite.renderer.enabled, "fresh reticle restores after loading");
            client.ClearDaggerReticles();
            Check(client.daggerViews.Count == 0 && client.daggerOwners.Count == 0 && !sprite.renderer.enabled, "floor session cleanup destroys views");
        }
        private static void MeshRebuildCases()
        {
            var client = new EtgMultiplayerPlugin { IsClient = true };
            AIActor actor = client.AddEnemy(0);
            actor.gameObject.AddComponent<ResourcefulRatController>().ReticleQuad = NativeLine("mesh-template").gameObject;
            Time.unscaledTime = 20f;
            DaggerReticleWire.Frame frame = Frame(1, 1);
            client.DrawDaggerFrame(0, actor, frame);
            DaggerView view = client.daggerViews[0];
            tk2dSlicedSprite sprite = view.sprites[1];
            int builds = sprite.builds;
            int writes = sprite.SpriteWrites;
            for (int index = 0; index < 300; index++) client.DrawDaggerFrame(0, actor, frame);
            Check(sprite.builds == builds && sprite.SpriteWrites == writes,
                "dagger same sequence 300 frames retain early return");
            for (int index = 0; index < 300; index++)
            {
                frame.Sequence++;
                client.DrawDaggerFrame(0, actor, frame);
            }
            Check(sprite.builds == builds, "dagger unchanged geometry across 300 snapshots does not rebuild");
            frame.Sequence++; frame.Lines[0].Angle += 15f;
            client.DrawDaggerFrame(0, actor, frame);
            Check(sprite.builds == builds + 1 && sprite.builtRotation.z == frame.Lines[0].Angle && sprite.rotationBuilds == 0,
                "dagger rotation rebuilds geometry once");
            builds = sprite.builds;
            frame.Sequence++; frame.Lines[0].ScaleX = 3f; frame.Lines[0].ScaleY = 4f;
            client.DrawDaggerFrame(0, actor, frame);
            Check(sprite.builds == builds + 1 && sprite.builtScale.x == 3f && sprite.builtScale.y == 4f,
                "dagger world scale rebuilds geometry");
            builds = sprite.builds;
            frame.Sequence++; frame.Lines[0].Flags ^= 4;
            client.DrawDaggerFrame(0, actor, frame);
            Check(sprite.builds == builds + 1 && !sprite.IsPerpendicular,
                "dagger orientation change rebuilds geometry");
            builds = sprite.builds;
            int orientationBuilds = sprite.orientationBuilds;
            frame.Sequence++; frame.Lines[0].Sprite = 0;
            client.DrawDaggerFrame(0, actor, frame);
            Check(sprite.builds == builds + 1 && sprite.orientationBuilds == orientationBuilds && sprite.spriteId == 0,
                "dagger SetSprite keeps native frame rebuild");
            builds = sprite.builds;
            frame.Sequence++; frame.Lines[0].Length += 16f;
            client.DrawDaggerFrame(0, actor, frame);
            Check(sprite.builds == builds + 1 && sprite.dimensions.x == frame.Lines[0].Length,
                "dagger dimensions keep native geometry update");
            frame.Sequence++; frame.Lines[0].Angle = 0f; frame.Lines[0].ScaleX = 1f; frame.Lines[0].ScaleY = 1f;
            client.DrawDaggerFrame(0, actor, frame);
            var replacement = new GameObject("replacement-dagger").AddComponent<tk2dSlicedSprite>();
            replacement.SetSprite(sprite.Collection, sprite.spriteId); replacement.dimensions = sprite.dimensions;
            view.sprites[1] = replacement;
            frame.Sequence++;
            client.DrawDaggerFrame(0, actor, frame);
            Check(replacement.orientationBuilds == 1, "dagger replacement sprite gets its own geometry");
            frame.Sequence++; frame.Lines = new DaggerReticleWire.Line[0];
            client.DrawDaggerFrame(0, actor, frame);
            Check(replacement.gameObject.destroyed && view.meshes.Count == 0 && view.sprites.Count == 0,
                "dagger removed line releases mesh cache");
            frame.Sequence++; frame.Lines = new[] { Line(1) };
            client.DrawDaggerFrame(0, actor, frame);
            tk2dSlicedSprite recreated = view.sprites[1];
            Check(recreated != replacement && recreated.orientationBuilds == 1,
                "dagger reused line identity gets fresh geometry");
            client.ClearDaggerReticles();
            Check(view.meshes.Count == 0 && recreated.gameObject.destroyed,
                "dagger view retirement releases mesh caches");
        }
        public static int Main()
        {
            WireCases(); CaptureCases(); RenderCases();
            if (failures == 0) MeshRebuildCases();
            Console.WriteLine("Dagger reticles: " + checks + " checks, " + failures + " failures.");
            return failures == 0 ? 0 : 1;
        }
    }
}
