using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 operator *(Vector2 v, float n) { return new Vector2(v.x * n, v.y * n); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static explicit operator Vector3(Vector2 v) { return new Vector3(v.x, v.y, 0); }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x+b.x, a.y+b.y, a.z+b.z); }
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t)
        { t = Math.Max(0, Math.Min(1, t)); return new Vector3(a.x+(b.x-a.x)*t, a.y+(b.y-a.y)*t, a.z+(b.z-a.z)*t); }
    }
    public struct Quaternion
    {
        public float x, y, z, w;
        public float angle { get { return z; } }
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion { x = x, y = y, z = z, w = 1f }; }
    }
    public struct Color32 { public byte r, g, b, a; }
    public class Transform
    {
        public Vector3 position;
        public Quaternion rotation;
        public Vector3 lossyScale = new Vector3(1f, 1f, 1f);
    }
    public class GameObject { public bool destroyed; }
    public static class Object { public static void Destroy(GameObject o) { o.destroyed = true; } }
    public class Collider
    {
        private bool value = true;
        public Action onDisabled;
        public bool enabled
        {
            get { return value; }
            set { this.value = value; if (!value && onDisabled != null) onDisabled(); }
        }
    }
    public class Renderer { public bool enabled; }
    public class Collection { public int[] spriteDefinitions = new int[4]; }
    public class tk2dBaseSprite
    {
        public Transform transform = new Transform();
        private bool perpendicular;
        public int builds, orientationBuilds;
        public Quaternion builtRotation;
        public Vector3 builtScale;
        public bool IsPerpendicular
        {
            get { return perpendicular; }
            set { perpendicular = value; orientationBuilds++; Build(); }
        }
        public void Build()
        {
            builds++;
            builtRotation = transform.rotation;
            builtScale = transform.lossyScale;
        }
    }
    public class tk2dSprite : tk2dBaseSprite
    {
        public GameObject gameObject = new GameObject();
        public Collection Collection = new Collection();
        public Renderer renderer = new Renderer();
        private Vector3 spriteScale;
        public Vector3 scale
        {
            get { return spriteScale; }
            set
            {
                if (spriteScale.x == value.x && spriteScale.y == value.y && spriteScale.z == value.z) return;
                spriteScale = value;
                Build();
            }
        }
        public bool FlipX, FlipY;
        public float HeightOffGround;
        public Color32 color;
        public int spriteId, updates, gets, sets;
        public Action onSet;
        public readonly List<Collider> components = new List<Collider>();
        public void SetSprite(int id) { spriteId = id; sets++; Build(); if (onSet != null) onSet(); }
        public void UpdateZDepth() { updates++; }
        public void GetComponents<T>(List<T> output) where T : class
        {
            gets++;
            // Match Unity's list overload: replace previous contents.
            output.Clear();
            foreach (Collider c in components) output.Add(c as T);
        }
    }
    public static class Time { public static float unscaledTime; }
    // #246: teammate render clock advances on BraveTime.DeltaTime (local hit-stop stops the clock).
    public static class BraveTime { public static float DeltaTime; }
    public static class Mathf
    {
        public static float Min(float a, float b) { return Math.Min(a, b); }
        public static float Exp(float x) { return (float)Math.Exp(x); }
    }
}
public class Projectile { public tk2dBaseSprite sprite; }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NetworkProjectile
        {
            public uint id;
            public int owner;
            public ushort spriteId;
            public byte flags;
            public Vector3 position;
            public Vector2 velocity, scale;
            public float lastPacket, angle;
            // #246：TickTeammateShot 读源采样时刻（0x77 记录 [20..23]）。
            public uint sourceMillis;
        }
        private sealed class PlayerShot
        {
            public NetworkProjectile frame;
            public PlayerShotOwnerLease ownerLease;
            public tk2dSprite visual;
            public ReplaySpriteMesh mesh;
            public PlayerShotAfterImage afterImage;
            public float height;
            public Color32 color;
            public bool countedMissing;
            public ProjectileMotionHistory motion;
            public SourceSampleClock clock;   // #246: per-shot source display clock
            // #247：模型弹渲染分支读取的字段（类型在 PlayerShots.cs 末段，本抽取集不含）。
            public bool modelEligible, modelLinear;
            public int modelSamples;
            public LinearShotModel model;
        }
        private readonly Dictionary<ulong, PlayerShot> teammateShots = new Dictionary<ulong, PlayerShot>();
        private readonly HashSet<ulong> endedTeammateShots = new HashSet<ulong>();
        private long teammateShotsCreated;
        private int missing;
        // #246：Lease.cs 全文参与编译所需的边界声明（产品定义在 PlayerShots/Projectiles/Mod.cs）。
        private readonly SourceOffsetEstimator[] playerShotSourceOffset = new SourceOffsetEstimator[MaxPeers + 1];
        private long projectileSnapshotShapeRejected;
        internal static readonly bool replicaJumpCap = true;
        private void LogBoth(string message) { }
        private Projectile prefab = new Projectile { sprite = new tk2dBaseSprite() };
        private Action onResolve;
        private Projectile ResolvePlayerShotPrefab(NetworkProjectile frame)
        { if (onResolve != null) onResolve(); return prefab; }
        private static tk2dBaseSprite PlayerShotSprite(Projectile p) { return p.sprite; }
        private static Func<tk2dSprite> createOverride;
        private static tk2dSprite CreateRocketSprite(tk2dBaseSprite s, string name)
        { return createOverride == null ? new tk2dSprite() : createOverride(); }
        private void NotePlayerShotVisualMissing(NetworkProjectile frame, string reason) { missing++; }
        private void TickTeammateTrailZone(PlayerShot shot, Vector3 displayed) { }
        private void ChallengeFriendlyFireVisualEnded(ulong key) { }
        // #247 边界：被抽取的 TickTeammateShot 渲染分支引用模型弹类型/常量/计数；本抽取编译集不含
        // PlayerShots.cs 末段声明，这里给最小等价声明（Legacy=false 保留真实分支结构）。
        private static class PlayerShotModel
        {
            internal static readonly bool Legacy = false;
            internal static readonly bool Diag = false;
        }
        private struct LinearShotModel
        {
            internal float time, x, y, z, vx, vy;
            internal void EvalForward(float forward, out float px, out float py, out float pz)
            { px = x + vx * forward; py = y + vy * forward; pz = z; }
        }
        private const float PlayerShotModelExtrapolationLimit = 0.35f;
        private long playerShotModelExtrapFrames, playerShotModelHoldFrames;
        private static int checks, failures;
        private static void Check(bool result, string name)
        { checks++; if (!result) failures++; Console.WriteLine((result ? "PASS " : "FAIL ") + name); }
        private PlayerShot Add(ulong key, bool visual)
        {
            PlayerShot shot = new PlayerShot
            {
                frame = new NetworkProjectile
                {
                    id=(uint)key, owner=1, lastPacket=10, position=new Vector3(2,3,4),
                    velocity=new Vector2(5,6), scale=new Vector2(2,-3), angle=72, spriteId=2, flags=15
                },
                ownerLease=FixtureLease(), height=1.5f, color=new Color32 { r=12, g=34, b=56, a=78 },
                visual=visual ? new tk2dSprite() : null
            };
            if (visual) shot.visual.components.Add(new Collider());
            teammateShots.Add(key, shot);
            return shot;
        }
        private bool ScratchReleased()
        { return !teammateShotScratchInUse && scratchTeammateShotSnapshot.Count == 0 && scratchTeammateShotColliders.Count == 0; }
        private static void RenderChecks()
        {
            Time.unscaledTime=10.25f;
            EtgMultiplayerPlugin p=new EtgMultiplayerPlugin();
            PlayerShot shot=p.Add(1,true);
            p.TickTeammateShots(.025f);
            Check(shot.visual.transform.position.x==2 && shot.visual.transform.position.y==3,
                "missing history holds authority instead of extrapolating velocity");
            Check(shot.visual.transform.rotation.angle==72 && shot.visual.spriteId==2
                && shot.visual.scale.x==2 && shot.visual.scale.y==-3 && shot.visual.FlipX && shot.visual.FlipY
                && shot.visual.IsPerpendicular && shot.visual.HeightOffGround==1.5f
                && shot.visual.color.a==78 && shot.visual.renderer.enabled && shot.visual.updates==1,
                "all visual fields retained");
            Check(!shot.visual.components[0].enabled && p.ScratchReleased(), "colliders disabled and scratch released");
            Collider added=new Collider();
            shot.visual.onSet=delegate { if (shot.visual.components.Count==1) shot.visual.components.Add(added); };
            shot.frame.spriteId=1;
            p.TickTeammateShots(0);
            Check(!added.enabled && shot.visual.gets==2, "new SetSprite collider disabled in same pass");
            p.TickTeammateShots(0);
            Check(shot.visual.sets==2 && shot.visual.gets==2,
                "stable sprite skips SetSprite and collider scans");
            shot.motion.Add(1,2,3,10,1);
            shot.motion.Add(3,4,5,10.2f,2);
            Time.unscaledTime=10.175f;
            p.TickTeammateShots(0);
            Check(Math.Abs(shot.visual.transform.position.x-2)<.0001f
                && Math.Abs(shot.visual.transform.position.y-3)<.0001f,
                "render uses delayed authoritative position history");
            // #246 产品用 BraveTime.DeltaTime 推进表现钟（本地 hit-stop 停钟）；显式给 0.1s，语义可复算。
            BraveTime.DeltaTime=.1f;
            Time.unscaledTime=10.6f;
            p.TickTeammateShots(.1f);
            // #246 新语义（plan C.1 #9）：停包不立即 HOLD，先做 ≤120ms 有界外推。
            // goal=Time−Delay=10.525；displayTime 10.1 + step0.1*rate2 = 10.3；
            // 越过最新样本 10.2 的 0.1s → (3,4)+(10,10)*0.1=(4,5)，且严格 ≤120ms 上界 (4.2,5.2)。
            Check(shot.visual.transform.position.x>=3.2f && shot.visual.transform.position.x<=4.2f+1e-3f
                && shot.visual.transform.position.y>=4.2f && shot.visual.transform.position.y<=5.2f+1e-3f,
                "missing packets extrapolate within 120ms bound");
            // 继续推进到 goal 10.525；前向差 0.325s 超限 → 夹在 newest+0.12s=(4.2,5.2) 恒定（HOLD）。
            for (int i=0;i<8;i++) p.TickTeammateShots(.1f);
            Check(shot.visual.transform.position.x>=4.0f && shot.visual.transform.position.x<=4.2f+1e-3f
                && shot.visual.transform.position.y>=5.0f && shot.visual.transform.position.y<=5.2f+1e-3f,
                "extrapolation capped at 120ms then holds");
            shot.frame.spriteId=9; shot.frame.flags=0;
            p.TickTeammateShots(0);
            Check(shot.visual.spriteId==1 && !shot.visual.FlipX && !shot.visual.FlipY
                && !shot.visual.IsPerpendicular && !shot.visual.renderer.enabled, "out of range sprite and cleared flags retained");
            GameObject expiredVisual=shot.visual.gameObject;
            Time.unscaledTime=10.75f;
            p.TickTeammateShots(0);
            Check(p.teammateShots.Count==1, "ttl boundary remains inclusive");
            Time.unscaledTime=10.7501f;
            p.TickTeammateShots(0);
            Check(p.teammateShots.Count==0 && shot.visual==null && expiredVisual.destroyed && p.teammateShotsEnded==1
                && p.ScratchReleased(), "expired shot destroyed once");
            Time.unscaledTime=10;
            p=new EtgMultiplayerPlugin();
            shot=p.Add(1,false); p.prefab=null;
            p.TickTeammateShots(0); p.TickTeammateShots(0);
            Check(p.missing==1 && shot.visual==null && p.ScratchReleased(), "missing prefab logged once without retained references");
            p.prefab=new Projectile();
            shot.countedMissing=false;
            p.TickTeammateShots(0); p.TickTeammateShots(0);
            Check(p.missing==2 && shot.visual==null, "missing sprite logged once");
            p.prefab.sprite=new tk2dBaseSprite();
            p.TickTeammateShots(0); p.TickTeammateShots(0);
            Check(p.teammateShotsCreated==1 && shot.visual!=null && shot.visual.updates==2
                && shot.visual.transform.position.x==2, "late resource creates and initializes only once");
            p=new EtgMultiplayerPlugin(); shot=p.Add(1,false); shot.frame.spriteId=0;
            tk2dSprite created=new tk2dSprite();
            created.components.Add(new Collider());
            createOverride=delegate { return created; };
            p.TickTeammateShots(0); p.TickTeammateShots(0);
            Check(!created.components[0].enabled && created.sets==0 && created.gets==1
                && p.teammateShotsCreated==1 && p.ScratchReleased(),
                "creation without sprite change disables colliders once");
            createOverride=delegate { return null; };
            p=new EtgMultiplayerPlugin(); shot=p.Add(1,false);
            p.TickTeammateShots(0);
            Check(shot.visual==null && p.teammateShotsCreated==0 && p.ScratchReleased(),
                "missing creation is retryable without counting a visual");
            createOverride=null;
        }
        private static void ReentryChecks()
        {
            Time.unscaledTime=10;
            EtgMultiplayerPlugin p=new EtgMultiplayerPlugin();
            PlayerShot first=p.Add(1,true), second=p.Add(2,true);
            first.visual.onSet=delegate { first.visual.onSet=null; p.TickTeammateShots(0); };
            bool completed=true;
            try { p.TickTeammateShots(0); } catch (InvalidOperationException) { completed=false; }
            Check(completed && first.visual.updates==2 && second.visual.updates==2 && p.ScratchReleased(),
                "nested render retains outer snapshot");
            p=new EtgMultiplayerPlugin(); first=p.Add(1,true); second=p.Add(2,true);
            EtgMultiplayerPlugin current=p;
            Collider collider=first.visual.components[0];
            collider.onDisabled=delegate { collider.onDisabled=null; current.TickTeammateShots(0); };
            completed=true;
            try { p.TickTeammateShots(0); } catch (InvalidOperationException) { completed=false; }
            Check(completed && first.visual.updates==2 && second.visual.updates==2 && p.ScratchReleased(),
                "nested collider callback retains outer enumeration");
            p=new EtgMultiplayerPlugin(); first=p.Add(1,true); second=p.Add(2,true);
            current=p;
            first.visual.onSet=delegate { first.visual.onSet=null; current.teammateShots.Clear(); current.Add(3,true); };
            p.TickTeammateShots(0);
            Check(first.visual.updates==0 && second.visual.updates==0 && p.teammateShots[3].visual.updates==0
                && p.ScratchReleased(), "dictionary replacement prevents detached snapshot updates");
            p=new EtgMultiplayerPlugin(); first=p.Add(1,true);
            Exception original=new InvalidOperationException("sprite failure");
            first.visual.onSet=delegate { throw original; };
            Exception observed=null;
            try { p.TickTeammateShots(0); } catch(Exception ex) { observed=ex; }
            Check(System.Object.ReferenceEquals(original,observed) && p.ScratchReleased(),
                "render exception preserved and scratch released");
            first.visual.onSet=null;
            p.TickTeammateShots(0);
            Check(first.visual.updates==1 && p.ScratchReleased(), "next pass recovers without duplicate stale entries");
            p=new EtgMultiplayerPlugin(); first=p.Add(1,false);
            p.onResolve=delegate { throw original; };
            observed=null;
            try { p.TickTeammateShots(0); } catch(Exception ex) { observed=ex; }
            Check(System.Object.ReferenceEquals(original,observed) && p.ScratchReleased(),
                "resource exception preserved and scratch released");
            p=new EtgMultiplayerPlugin(); first=p.Add(1,true);
            Collider createdCollider=new Collider();
            tk2dSprite failedSprite=first.visual;
            first.visual.onSet=delegate { failedSprite.components.Add(createdCollider); throw original; };
            observed=null;
            try { p.TickTeammateShots(0); } catch(Exception ex) { observed=ex; }
            Check(System.Object.ReferenceEquals(original,observed) && !createdCollider.enabled
                && failedSprite.updates==0 && p.ScratchReleased(),
                "throwing SetSprite still disables its new collider");
            p=new EtgMultiplayerPlugin(); first=p.Add(1,true);
            current=p;
            tk2dSprite detached=first.visual;
            detached.components[0].onDisabled=delegate { current.teammateShots.Clear(); };
            p.TickTeammateShots(0);
            Check(detached.updates==0 && p.teammateShots.Count==0 && p.ScratchReleased(),
                "collider callback cannot update a detached visual");
            p=new EtgMultiplayerPlugin(); first=p.Add(1,true); second=p.Add(2,true);
            current=p;
            bool nestedFailed=false, outerLeaseRetained=false;
            first.visual.onSet=delegate
            {
                first.visual.onSet=null;
                second.visual.onSet=delegate { throw original; };
                try { current.TickTeammateShots(0); } catch(Exception ex)
                { nestedFailed=System.Object.ReferenceEquals(ex,original); }
                second.visual.onSet=null;
                outerLeaseRetained=current.teammateShotScratchInUse;
            };
            completed=true;
            try { p.TickTeammateShots(0); } catch (InvalidOperationException) { completed=false; }
            Check(completed && nestedFailed && outerLeaseRetained && first.visual.updates==2
                && second.visual.updates==1 && p.ScratchReleased(),
                "nested exception cannot release outer scratch lease");
        }
        private static void AllocationChecks()
        {
            Time.unscaledTime=10;
            EtgMultiplayerPlugin p=new EtgMultiplayerPlugin();
            for(ulong i=1;i<=20;i++) p.Add(i,true);
            for(int i=0;i<50;i++) p.TickTeammateShots(.016f);
            var method=typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes);
            if(method==null) throw new InvalidOperationException("allocation counter unavailable");
            Func<long> allocated=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),method);
            allocated();
            long before=allocated();
            for(int i=0;i<2000;i++) p.TickTeammateShots(.016f);
            long bytes=allocated()-before;
            Console.WriteLine("ALLOCATION warmedFrames=2000 renderedShots=40000 bytes="+bytes);
            Check(bytes==0 && p.ScratchReleased(), "warmed rendering has no managed container allocations");
        }
        private static void MeshRebuildChecks()
        {
            Time.unscaledTime = 10f;
            BraveTime.DeltaTime = 0f;
            var plugin = new EtgMultiplayerPlugin();
            PlayerShot shot = plugin.Add(1, true);
            plugin.TickTeammateShots(0f);
            tk2dSprite sprite = shot.visual;
            int builds = sprite.builds;
            for (int frame = 0; frame < 300; frame++) plugin.TickTeammateShots(0f);
            Check(sprite.builds == builds, "player stable 300 frames do not rebuild geometry");
            shot.frame.angle += 15f;
            plugin.TickTeammateShots(0f);
            Check(sprite.builds == builds + 1 && sprite.builtRotation.z == shot.frame.angle,
                "player rotation rebuilds geometry");
            builds = sprite.builds;
            sprite.transform.lossyScale = new Vector3(2f, 3f, 1f);
            plugin.TickTeammateShots(0f);
            Check(sprite.builds == builds + 1 && sprite.builtScale.x == 2f && sprite.builtScale.y == 3f,
                "player world scale rebuilds geometry");
            builds = sprite.builds;
            shot.frame.scale = new Vector2(4f, -5f);
            plugin.TickTeammateShots(0f);
            Check(sprite.builds == builds + 1 && sprite.scale.x == 4f && sprite.scale.y == -5f,
                "player sprite scale keeps native geometry update");
            builds = sprite.builds;
            shot.frame.flags ^= 8;
            plugin.TickTeammateShots(0f);
            Check(sprite.builds == builds + 1 && !sprite.IsPerpendicular,
                "player orientation change rebuilds geometry");
            builds = sprite.builds;
            int orientationBuilds = sprite.orientationBuilds;
            shot.frame.spriteId = 1;
            plugin.TickTeammateShots(0f);
            Check(sprite.builds == builds + 1 && sprite.orientationBuilds == orientationBuilds && sprite.spriteId == 1,
                "player SetSprite keeps native frame rebuild");
            shot.frame.angle = 0f;
            sprite.transform.lossyScale = new Vector3(1f, 1f, 1f);
            plugin.TickTeammateShots(0f);
            var replacement = new tk2dSprite { spriteId = 1, scale = sprite.scale };
            builds = replacement.builds;
            shot.visual = replacement;
            plugin.TickTeammateShots(0f);
            Check(replacement.orientationBuilds == 1 && replacement.builds == builds + 1,
                "player replacement sprite gets its own geometry");
            Time.unscaledTime = 11f;
            plugin.TickTeammateShots(0f);
            Check(replacement.gameObject.destroyed && shot.visual == null && shot.mesh == null,
                "player retirement releases mesh owner");
        }
        public static int Main()
        {
            RenderChecks(); ReentryChecks(); AllocationChecks(); MeshRebuildChecks();
            Console.WriteLine("PLAYER-SHOT-RENDER checks="+checks+" failures="+failures);
            return failures==0 ? 0 : 1;
        }
    }
}
