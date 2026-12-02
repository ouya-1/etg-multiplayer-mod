using System;
using System.Collections;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : MonoBehaviour
    {
        private const float ProjectileSnapshotInterval = 0.05f;
        public bool IsClient, hosting = true, sessionStarted = true, ready = true;
        public int hostFloorCounter = 7, logged;
        private sealed class EnemyState { public AIActor actor; public int floor; }
        private sealed class NetworkProjectile
        {
            public uint id;
            public int owner;
            public byte kind, module, variant;
            public ushort template;
            public Projectile projectile;
        }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private bool HasLiveBosses { get { return enemyStates.Count != 0; } }
        private readonly Dictionary<uint, NetworkProjectile> hostProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<Projectile, uint> hostProjectileIds = new Dictionary<Projectile, uint>();
        public readonly HashSet<int> tombstones = new HashSet<int>();
        private bool CanCreateEnemyDummies() { return ready; }
        private bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }
        private void LogBoth(string message) { logged++; }
        public void Enroll(int owner, AIActor actor)
        { enemyStates[owner] = new EnemyState { actor = actor, floor = hostFloorCounter }; }
        public void Add(uint id, int owner, Projectile projectile)
        {
            hostProjectiles[id] = new NetworkProjectile { id = id, owner = owner, projectile = projectile, template = 1 };
            hostProjectileIds[projectile] = id;
        }
        public void Remove(uint id, bool notify)
        {
            if (notify) RemoveMineFlayerTrailCapture(id);
            NetworkProjectile state;
            if (hostProjectiles.TryGetValue(id, out state) && state != null && state.projectile != null)
                hostProjectileIds.Remove(state.projectile);
            hostProjectiles.Remove(id);
        }
        public void LoseOwner(int id) { enemyStates.Remove(id); }
        public void ReplaceProjectile(uint id, Projectile projectile)
        {
            hostProjectileIds.Remove(hostProjectiles[id].projectile);
            hostProjectiles[id].projectile = projectile;
            hostProjectileIds[projectile] = id;
        }
        public void Queue() { TickMineFlayerTrailCaptures(); }
        public void Clear() { ClearMineFlayerTrailCaptures(); }
        public Coroutine Routine { get { return mineFlayerTrailRoutine; } }
        public int Captures { get { return mineFlayerTrailCaptures.Count; } }
        public int Owners { get { return mineFlayerTrailOwners.Count; } }
        public int Errors { get { return mineFlayerTrailErrors; } }
        public object Handle(uint id)
        {
            MineFlayerTrailCapture capture;
            return mineFlayerTrailCaptures.TryGetValue(id, out capture) ? capture : null;
        }
        public static uint Sequence(object handle)
        { var c = handle as MineFlayerTrailCapture; return c == null ? 0 : c.sequence; }
        public static bool Released(object handle)
        {
            var c = handle as MineFlayerTrailCapture;
            return c != null && c.ended && c.frame == null && c.sampler == null && c.state == null
                && ReferenceEquals(c.projectile, null) && ReferenceEquals(c.actor, null);
        }
        public MineFlayerTrailSampler.Snapshot Latest(uint id)
        { var c = Handle(id) as MineFlayerTrailCapture; return c == null ? null : c.frame; }
        public void Sequence(uint id, uint value)
        { var c = Handle(id) as MineFlayerTrailCapture; if (c != null) c.sequence = value; }
        public IEnumerator OldContinuation() { return ObserveMineFlayerTrails(mineFlayerTrailGeneration); }
        public void Alter(uint id, int condition)
        {
            NetworkProjectile s = hostProjectiles[id];
            switch (condition)
            {
                case 0: hostProjectiles[id] = null; break;
                case 1: s.id++; break;
                case 2: s.kind = 1; break;
                case 3: s.module = 1; break;
                case 4: s.variant = 1; break;
                case 5: hostProjectileIds.Remove(s.projectile); break;
                case 6: hostProjectileIds[s.projectile] = id + 1; break;
                case 7: s.projectile.gameObject.active = false; break;
                case 8: s.projectile.specRigidbody.enabled = false; break;
                case 9: s.projectile.specRigidbody = null; break;
                case 10: s.template = 0; break;
                case 11: s.owner = -1; break;
                case 12: s.owner = 65536; break;
                case 13: enemyStates[s.owner] = null; break;
                case 14: enemyStates[s.owner].floor++; break;
                case 15: s.projectile = null; break;
                case 16: s.template = 99; break;
            }
        }
    }
}

public static partial class MineFlayerTrailTests
{
    private static EtgMultiplayerPlugin Host(Fixture f, uint id, int owner)
    {
        Time.unscaledTime = 1;
        var host = new EtgMultiplayerPlugin();
        GameManager.Instance = new GameManager();
        host.HostPeer(1, 1, 0);
        host.HostFrame(1, false);
        host.Enroll(owner, f.actor); host.Add(id, owner, f.live);
        return host;
    }
    private static void EndFrame(EtgMultiplayerPlugin host, float time)
    { Time.unscaledTime = time; if (host.Routine != null) host.Routine.Advance(); }
    private static void Session(EtgMultiplayerPlugin host, int condition)
    {
        if (condition == 0) host.IsClient = true;
        if (condition == 1) host.hosting = false;
        if (condition == 2) host.sessionStarted = false;
        if (condition == 3) host.ready = false;
    }
    private static void CaptureTests()
    {
        var f = new Fixture(); Mesh mesh = f.Start(4);
        var host = Host(f, uint.MaxValue, 0); host.Queue(); Coroutine routine = host.Routine;
        Check(routine != null && routine.routine.Current is WaitForEndOfFrame && mesh.reads == 0
            && host.Captures == 0, "capture waits after native movement");
        host.Queue(); host.Queue();
        Check(host.starts == 1 && ReferenceEquals(routine, host.Routine), "capture single routine");
        Fill(mesh, 6); EndFrame(host, 1);
        var frame = host.Latest(uint.MaxValue); object handle = host.Handle(uint.MaxValue);
        Check(frame != null && frame.Count == 6 && frame.Positions[0].x == 1
            && EtgMultiplayerPlugin.Sequence(handle) == 1 && host.Captures == 1,
            "capture finalized mesh uint maximum owner zero");
        int reads = mesh.reads, templateReads = f.template.gameObject.hierarchyReads;
        EndFrame(host, 1.01f); EndFrame(host, float.NaN);
        EndFrame(host, float.PositiveInfinity); EndFrame(host, float.NegativeInfinity);
        Check(mesh.reads == reads && EtgMultiplayerPlugin.Sequence(handle) == 1, "capture cadence finite clock");
        EndFrame(host, 1.06f); EndFrame(host, 1.12f);
        Check(ReferenceEquals(frame, host.Latest(uint.MaxValue)) && EtgMultiplayerPlugin.Sequence(handle) == 3
            && f.template.gameObject.hierarchyReads == templateReads, "capture buffer and resource reuse");
        host.Sequence(uint.MaxValue, uint.MaxValue); EndFrame(host, 1.18f);
        Check(EtgMultiplayerPlugin.Sequence(handle) == 1, "capture nonzero sequence");
        f.live.CustomTrailRenderer.emit = false; EndFrame(host, 1.24f);
        Check(host.Latest(uint.MaxValue) != null && host.Latest(uint.MaxValue).Count == 6,
            "capture native stopped emission tail");
        f.live.CustomTrailRenderer.GetComponent<MeshRenderer>().enabled = false; EndFrame(host, 1.30f);
        Check(host.Latest(uint.MaxValue) != null && host.Latest(uint.MaxValue).Count == 0
            && !EtgMultiplayerPlugin.Released(handle), "capture hidden empty not terminal");
        f.live.CustomTrailRenderer.GetComponent<MeshRenderer>().enabled = true; EndFrame(host, 1.36f);
        Check(host.Latest(uint.MaxValue) != null && host.Latest(uint.MaxValue).Count == 6, "capture visibility resumes");
        f.actor.healthHaver.IsDead = true; host.tombstones.Add(0); EndFrame(host, 1.42f);
        Check(host.Latest(uint.MaxValue) != null, "capture live bullet survives owner death");
        host.LoseOwner(0); EndFrame(host, 1.48f);
        Check(host.Latest(uint.MaxValue) != null, "capture live bullet survives owner removal");
        host.Remove(uint.MaxValue, true);
        Check(EtgMultiplayerPlugin.Released(handle) && host.Captures == 0, "capture removal immediate release");
        uint ended = EtgMultiplayerPlugin.Sequence(handle); host.Remove(uint.MaxValue, true);
        Check(EtgMultiplayerPlugin.Sequence(handle) == ended, "capture removal end once");
        host.Clear();
        Check(host.Captures == 0 && host.Owners == 0 && host.Routine == null
            && routine != null && routine.stopped && host.stopCalls == 1, "capture clear stops coroutine and owners");

        for (int condition = 0; condition < 4; condition++)
        {
            f = new Fixture(); mesh = f.Start(4); host = Host(f, 1, 3);
            Session(host, condition); host.Queue();
            Check(host.Routine == null && host.starts == 0 && mesh.reads == 0, "capture session admission " + condition);
            host.IsClient = false; host.hosting = host.sessionStarted = host.ready = true;
            host.Queue(); EndFrame(host, 1); handle = host.Handle(1);
            Session(host, condition); EndFrame(host, 1.1f);
            Check(EtgMultiplayerPlugin.Released(handle) && host.Routine == null, "capture session ends " + condition);
            host.Clear();
        }
        for (int condition = 0; condition < 17; condition++)
        {
            f = new Fixture(); mesh = f.Start(4); host = Host(f, 2, 3); host.Alter(2, condition);
            host.Queue(); EndFrame(host, 1);
            Check(host.Captures == 0 && mesh.reads == 0, "capture projectile admission " + condition);
            host.Clear();
            f = new Fixture(); mesh = f.Start(4); host = Host(f, 2, 3);
            host.Queue(); EndFrame(host, 1); handle = host.Handle(2); host.Alter(2, condition);
            EndFrame(host, 1.1f);
            Check(EtgMultiplayerPlugin.Released(handle), "capture projectile invalidation " + condition);
            ended = EtgMultiplayerPlugin.Sequence(handle); EndFrame(host, 1.2f);
            Check(EtgMultiplayerPlugin.Sequence(handle) == ended && host.Errors == 0, "capture closed no resample " + condition);
            host.Clear();
        }
        for (int condition = 0; condition < 8; condition++)
        {
            f = new Fixture(); mesh = f.Start(4); host = Host(f, 3, 4);
            switch (condition)
            {
                case 0: host.tombstones.Add(4); break;
                case 1: f.actor.EnemyGuid = "other"; break;
                case 2: f.actor.CompanionOwner = new object(); break;
                case 3: f.actor.IsGone = true; break;
                case 4: f.actor.healthHaver.IsDead = true; break;
                case 5: host.LoseOwner(4); break;
                case 6: UnityEngine.Object.Destroy(f.actor); break;
                case 7: f.actor.bulletBank = null; break;
            }
            host.Queue(); EndFrame(host, 1);
            Check(host.Captures == 0 && mesh.reads == 0, "capture owner admission " + condition);
            host.Clear();
        }
        f = new Fixture(); host = Host(f, 0, 3); host.Queue(); EndFrame(host, 1);
        Check(host.Captures == 0, "capture zero projectile rejected"); host.Clear();
        f = new Fixture(); host = Host(f, 4, 65535); host.Queue(); EndFrame(host, 1);
        Check(host.Latest(4) != null && host.Latest(4).Count == 0, "capture prestart maximum owner");
        mesh = f.Start(4); EndFrame(host, 1.1f);
        Check(host.Latest(4) != null && host.Latest(4).Count == 4, "capture late native start"); host.Clear();

        f = new Fixture(); mesh = f.Start(4); host = Host(f, 5, 3);
        host.Queue(); EndFrame(host, 1); handle = host.Handle(5);
        host.Remove(5, false); EndFrame(host, 1.1f);
        Check(EtgMultiplayerPlugin.Released(handle) && host.Captures == 0, "capture missing registry fallback");
        host.Add(6, 3, f.live); EndFrame(host, 1.2f);
        Check(host.Latest(6) != null && EtgMultiplayerPlugin.Sequence(host.Handle(6)) == 1,
            "capture pool reuse new identity"); host.Clear();

        f = new Fixture(); mesh = f.Start(4); host = Host(f, 7, 3);
        host.Queue(); EndFrame(host, 1); handle = host.Handle(7);
        host.Add(7, 3, f.live); EndFrame(host, 1.1f);
        Check(EtgMultiplayerPlugin.Released(handle), "capture registry reference replacement"); host.Clear();
        f = new Fixture(); host = Host(f, 7, 3);
        host.Queue(); EndFrame(host, 1); handle = host.Handle(7);
        host.ReplaceProjectile(7, Bullet(f.material)); EndFrame(host, 1.1f);
        Check(EtgMultiplayerPlugin.Released(handle), "capture projectile reference replacement"); host.Clear();
        f = new Fixture(); mesh = f.Start(4); host = Host(f, 8, 3);
        host.Queue(); EndFrame(host, 1); handle = host.Handle(8);
        UnityEngine.Object.Destroy(f.actor); var replacement = new Fixture();
        host.Enroll(3, replacement.actor); EndFrame(host, 1.1f);
        Check(EtgMultiplayerPlugin.Released(handle), "capture destroyed owner replacement"); host.Clear();
        f = new Fixture(); host = Host(f, 9, 3); host.Queue(); EndFrame(host, 1); handle = host.Handle(9);
        host.hostFloorCounter++; host.LoseOwner(3); EndFrame(host, 1.1f);
        Check(EtgMultiplayerPlugin.Released(handle), "capture world invalidation");
        host.Clear(); host.Enroll(3, f.actor); host.Queue(); EndFrame(host, 2);
        Check(host.Latest(9) != null, "capture reset permits world identity"); host.Clear();

        f = new Fixture(); mesh = f.Start(4); host = Host(f, 10, 3);
        host.Queue(); EndFrame(host, 1); handle = host.Handle(10);
        mesh.vertices[0] = new Vector3(float.NaN, 0, 0); EndFrame(host, 1.1f);
        Check(EtgMultiplayerPlugin.Released(handle) && host.Errors == 1 && host.logged == 1,
            "capture failure releases invalid frame");
        Fill(mesh, 4); EndFrame(host, 1.2f);
        Check(EtgMultiplayerPlugin.Released(handle) && host.Errors == 1, "capture failure no resurrection"); host.Clear();
        f = new Fixture(); mesh = f.Start(4); host = Host(f, 10, 3);
        host.Queue(); EndFrame(host, 1); handle = host.Handle(10);
        UnityEngine.Object.Destroy(f.live.CustomTrailRenderer); EndFrame(host, 1.1f);
        Check(EtgMultiplayerPlugin.Released(handle) && host.Errors == 1 && mesh.writes == 0,
            "capture destroyed trail releases without native writes"); host.Clear();
        f = new Fixture(); host = Host(f, 10, 3);
        host.Queue(); EndFrame(host, 1); handle = host.Handle(10);
        UnityEngine.Object.Destroy(f.live); EndFrame(host, 1.1f);
        Check(EtgMultiplayerPlugin.Released(handle) && host.Errors == 0,
            "capture destroyed projectile closes without sampling"); host.Clear();

        f = new Fixture(); host = Host(f, 11, 3); IEnumerator old = host.OldContinuation(); old.MoveNext();
        host.Queue(); EndFrame(host, 1); handle = host.Handle(11);
        host.Clear(); host.Queue(); Coroutine current = host.Routine;
        Check(!old.MoveNext() && ReferenceEquals(current, host.Routine) && host.Captures == 0
            && EtgMultiplayerPlugin.Released(handle), "capture stale coroutine cannot sample or clear replacement");
        EndFrame(host, 2); Check(host.Latest(11) != null, "capture new coroutine remains live"); host.Clear();

        f = new Fixture(); host = Host(f, 12, 3);
        host.Add(13, 3, Bullet(f.material)); host.Queue(); EndFrame(host, 1);
        Check(host.Latest(12) != null && host.Latest(13) != null && host.Owners == 1
            && f.template.gameObject.hierarchyReads == 1, "capture shares exact owner resource"); host.Clear();
        f = new Fixture(); host = Host(f, 1, 3);
        for (uint id = 2; id <= 257; id++) host.Add(id, 3, Bullet(f.material));
        host.Queue(); EndFrame(host, 1);
        Check(host.Captures == 256 && host.Errors == 1, "capture bounded projectiles");
        object removed = host.Handle(1); host.Remove(1, true); EndFrame(host, 1.1f);
        Check(EtgMultiplayerPlugin.Released(removed) && host.Captures == 256 && host.Latest(257) != null,
            "capture capacity recovered on native removal");
        host.Clear();
        host = new EtgMultiplayerPlugin();
        for (int owner = 0; owner < 41; owner++)
        {
            f = new Fixture(); host.Enroll(owner, f.actor); host.Add((uint)owner + 1, owner, f.live);
        }
        host.Queue(); EndFrame(host, 1);
        Check(host.Owners == 32 && host.Errors == 9 && host.logged == 8, "capture owner bound and bounded error log");
        host.Clear();
        Check(host.Errors == 0 && host.Owners == 0 && host.Captures == 0, "capture clear resets error state");
    }
}
