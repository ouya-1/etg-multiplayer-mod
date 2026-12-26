using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // R87: the BossDoorMimic "shelleton" beam is a native authored prefab
    // (BossDoorMimic_Beam) whose BasicBeamController rebuilds a *custom* tiled mesh
    // every frame: the first tile is swapped to `shelleton_beam_flare`, the UV
    // windows are nonuniform and the whole strip is rotated by Direction.ToAngle().
    // Re-running tk2dTiledSprite with default dimensions does NOT reproduce that
    // geometry, so this lane captures the ACTUAL final MeshFilter mesh (vertices,
    // UVs, colours and the exact index buffer) on the host and replays it on the
    // client as a pure MeshFilter + MeshRenderer, exactly like the player-mesh lane.
    //
    // The client never loads or instantiates the authored beam prefab, never creates
    // a Projectile / BasicBeamController / AIBeamShooter / tk2dTiledSprite /
    // GoopModifier, and never runs beam collision, damage, raycast or goop logic.
    // It only uploads the captured mesh, the captured world pose and the authored
    // renderer identity (layer / sortingLayerName / sortingOrder / shader family).
    public partial class EtgMultiplayerPlugin
    {
        // These native owners expose an authored beam captured via AIBeamShooter/BeholsterController.
        public const string MimicBeamGuid = "9189f46c47564ed588b9108965f975c9";
        public const string BeholsterBeamGuid = "4b992de5b4274168a8878ef9bf7ea36b";
        public const string MetalGearRatBeamGuid = "4d164ba3f62648809a4a82c90fc22cae";

        private static bool HasCapturedEnemyBeam(AIActor actor)
        {
            return actor != null && (actor.EnemyGuid == MimicBeamGuid || actor.EnemyGuid == BeholsterBeamGuid
                || actor.EnemyGuid == MetalGearRatBeamGuid
                || actor.GetComponent<BossFinalRobotDeathController>() != null
                || actor.GetComponent<AIBeamShooter>() != null);
        }

        private void RegisterMimicBeamOwner(int id, EnemyState state)
        {
            state.hasCapturedBeam = HasCapturedEnemyBeam(state.actor);
            if (state.hasCapturedBeam) hostMimicBeamCandidates.Add(id);
            else hostMimicBeamCandidates.Remove(id);
        }

        // The mimic's beam uses VFX_Enemy_Collection. We resolve it client-side through
        // the reachable `Global VFX/VFX_LaserSight_Enemy` resource (whose own tiled
        // sprite shares that collection) purely to obtain the AUTHORED sprite
        // definitions; the template's renderer/material is never applied to the view.
        private const string MimicBeamTemplatePath = "Global VFX/VFX_LaserSight_Enemy";

        private sealed class HostMimicBeam
        {
            public AIActor actor;
            public AIBeamShooter shooter;
            public int floor;
            public bool visible;
            public uint sequence;
            public float lastSampleAt;
            public float lastSentAt;
            public float ceasedAt;
            // A cheap change signature so an unchanged visible beam is only re-sent on
            // the bounded sample interval (edge changes are always sent immediately).
            public bool hasSignature;
            public int sigVertexCount;
            public float sigX, sigY, sigZ;
            public int sigLayer;
            public bool sigDamaging;
            public string captureStatus;
            public int observedVertices;
        }

        private sealed class MimicBeamPending
        {
            public MimicBeamWire.Frame frame;
            public uint received; // At most 24 chunks (1024/44 or 1536/66, rounded up).
            public float startedAt;
            public int bytes;
        }

        private sealed class MimicBeamSource
        {
            public tk2dSpriteCollectionData collection;
        }

        private sealed class MimicBeamView
        {
            public ushort enemyId;
            public GameObject gameObject;
            public MeshFilter filter;
            public MeshRenderer renderer;
            public Mesh mesh;
            public Material material;
            public Material authoredMaterial;
            public uint sequence;
            public int lastVertexCount;
            public float usedAt;
            public bool damaging;
            public readonly MimicBeamWire.ExactBuffers<Vector3> vertices = new MimicBeamWire.ExactBuffers<Vector3>(2);
            public readonly MimicBeamWire.ExactBuffers<Vector3> normals = new MimicBeamWire.ExactBuffers<Vector3>(2);
            public readonly MimicBeamWire.ExactBuffers<Vector2> uv = new MimicBeamWire.ExactBuffers<Vector2>(2);
            public readonly MimicBeamWire.ExactBuffers<Color32> colors = new MimicBeamWire.ExactBuffers<Color32>(2);
            public readonly MimicBeamWire.ExactBuffers<int> triangles = new MimicBeamWire.ExactBuffers<int>(2);
            public Transform transform { get { return gameObject.transform; } }
        }

        private sealed class MimicBeamTemplate
        {
            public bool valid;
            public bool resolved;
            public int layer;
            public string sortingLayerName;
            public int sortingOrder;
            // Collection name -> the single authored collection instance resolved from
            // the reachable resource. Same-name but distinct collection instances are
            // REJECTED (mimicAmbiguousCollections) so a cloned collection cannot hijack
            // the material lookup.
            public readonly Dictionary<string, MimicBeamSource> collections =
                new Dictionary<string, MimicBeamSource>();
            public readonly Dictionary<string, tk2dSpriteCollectionData> ambiguous =
                new Dictionary<string, tk2dSpriteCollectionData>();
            public readonly Dictionary<uint, string> collectionNames = new Dictionary<uint, string>();
        }

        private readonly HashSet<int> hostMimicBeamCandidates = new HashSet<int>();
        private readonly Dictionary<int, HostMimicBeam> hostMimicBeams = new Dictionary<int, HostMimicBeam>();
        private readonly Dictionary<AIBeamShooter, int> hostMimicBeamShooters = new Dictionary<AIBeamShooter, int>();
        private readonly Dictionary<ulong, MimicBeamPending> mimicBeamPending = new Dictionary<ulong, MimicBeamPending>();
        private readonly List<MimicBeamPending> mimicBeamIdle = new List<MimicBeamPending>();
        private sealed class MimicBeamState
        {
            public readonly List<ulong> mimicBeamPendingExpired = new List<ulong>();
            public readonly List<ulong> mimicBeamPendingRemoved = new List<ulong>();
            public readonly List<int> mimicBeamExpired = new List<int>();
            public readonly List<int> mimicBeamOwnerRemoved = new List<int>();
            public MimicBeamTemplate mimicBeamTemplate;
            public MimicBeamTemplate beholsterBeamTemplate;
            public MimicBeamTemplate metalGearRatBeamTemplate;
            public readonly Dictionary<string, MimicBeamTemplate> genericBeamTemplates =
                new Dictionary<string, MimicBeamTemplate>();
            public float mimicBeamSampleTimer;
            public int mimicBeamCreated, mimicBeamResourceMisses, mimicBeamAmbiguous;
            public int mimicBeamRejVertexCount;
            public int mimicBeamRejTriangleCount;
            public int mimicBeamRejCollection;
            public int mimicBeamRejIndexRange;
            public int mimicBeamRejHeader;
            public int mimicBeamRejPos;
            public int mimicBeamRejNormal;
            public int mimicBeamRejUv;
            public int mimicBeamRejOther;
            public int mimicBeamRejDamaging;
            public bool mimicBeamRejHasUvExtrema;
            public float mimicBeamRejMinU;
            public float mimicBeamRejMaxU;
            public float mimicBeamRejMinV;
            public float mimicBeamRejMaxV;
            public bool mimicBeamRejHasNormalExtrema;
            public float mimicBeamRejMaxNormalAbs;
            public bool mimicBeamRejHasPosExtrema;
            public float mimicBeamRejMaxPosAbs;
            public StatusLogSample mimicBeamStatusLog;
            public int loggedSent, loggedReceived, loggedCreated;
            public uint mimicBeamScratchEpoch;
            public int mimicBeamIdleBytes, mimicBeamDrawDepth;
            public uint mimicBeamSequence;
            public int mimicBeamSent, mimicBeamReceived, mimicBeamRejected, mimicBeamDropped;
            public int mimicBeamBegins, mimicBeamCeases, mimicBeamPendingBytes;
            public int mimicBeamTxVisible, mimicBeamTxCease, mimicBeamRxVisible, mimicBeamRxCease;
            public int mimicBeamGeometryRejected;
            public float mimicBeamDiagAt;
        }

        private readonly MimicBeamState mimicBeamState = new MimicBeamState();
        private readonly Dictionary<int, MimicBeamView> mimicBeamViews = new Dictionary<int, MimicBeamView>();
        private MimicBeamWire.Replay mimicBeamReplay = new MimicBeamWire.Replay();

        private void InstallMimicBeamHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(AIBeamShooter), "LateUpdate", Type.EmptyTypes),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MimicBeamShooterPostfix"));
            harmony.Patch(AccessTools.Method(typeof(AIBeamShooter), "StartFiringLaser", new[] { typeof(float) }),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MimicBeamShooterPostfix"));
            harmony.Patch(AccessTools.Method(typeof(AIBeamShooter), "StopFiringLaser", Type.EmptyTypes),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MimicBeamShooterPostfix"));
            harmony.Patch(AccessTools.Method(typeof(BeholsterController), "LateUpdate", Type.EmptyTypes),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BeholsterBeamPostfix"));
        }

        // Harmony postfix on AIBeamShooter.LateUpdate / StartFiringLaser /
        // StopFiringLaser. The mimic's beam is rebuilt by BasicBeamController before
        // these run, so the mesh we capture is the exact one the host is drawing.
        public static void MimicBeamShooterPostfix(AIBeamShooter __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            plugin.ObserveMimicBeam(__instance);
        }

        public static void BeholsterBeamPostfix(BeholsterController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || plugin.IsClient || !plugin.hosting
                || !plugin.sessionStarted || !plugin.CanCreateEnemyDummies()) return;
            AIActor actor = __instance.aiActor;
            if (actor == null || actor.EnemyGuid != BeholsterBeamGuid) return;
            int id;
            if (plugin.TryFindEnemyActor(actor, out id))
                plugin.CaptureMimicBeam(id, actor, null, __instance.LaserBeam);
        }

        private void ObserveMimicBeam(AIBeamShooter shooter)
        {
            if (shooter == null || !sessionStarted || IsClient || !hosting) return;
            AIActor actor = shooter.aiActor;
            if (actor == null) return;
            // MetalGearRat shooters [1..4] belong to EtgMultiplayerEnemyBeamHold; capture only [0] (FastBeam).
            if (actor.EnemyGuid == MetalGearRatBeamGuid && !ReferenceEquals(actor.GetComponent<AIBeamShooter>(), shooter))
                return;
            int id;
            if (!TryFindEnemyActor(actor, out id)) return;
            // The alive/guid/floor/visibility decision lives in CaptureMimicBeam so a
            // beam that *stops* being drawable can still emit a cease for its id.
            Component beam = MimicBeamBeam(shooter);
            CaptureMimicBeam(id, actor, shooter, beam);
        }

        private static Component MimicBeamBeam(AIBeamShooter shooter)
        {
            BeamController controller = shooter.LaserBeam;
            if (controller == null || controller.gameObject == null) return null;
            return controller;
        }

        // Capture the exact native mesh and world pose for one mimic beam id. The
        // actor may already be dead/gone: in that case a tracked beam ceases rather
        // than lingering, so a stopped/ dead shooter never leaves a ghost beam.
        public void CaptureMimicBeam(int id, AIActor actor, AIBeamShooter shooter, Component beam)
        {
            if (!sessionStarted || IsClient || !hosting) return;
            if (actor == null || id < 0 || id > ushort.MaxValue) return;
            int floor = myFloor;
            EnemyState state;
            if (enemyStates.TryGetValue(id, out state)) floor = state.floor;
            if (floor != hostFloorCounter) return;

            bool capturedOwner = HasCapturedEnemyBeam(actor);
            if (capturedOwner && state != null && state.actor == actor && !state.hasCapturedBeam)
            {
                state.hasCapturedBeam = true;
                hostMimicBeamCandidates.Add(id);
            }
            if (!CanCreateEnemyDummies()) return;

            int beamId = id;
            if (shooter != null && !hostMimicBeamShooters.TryGetValue(shooter, out beamId))
            {
                int slot = Array.IndexOf(actor.GetComponents<AIBeamShooter>(), shooter);
                if (slot < 0 || slot > byte.MaxValue) return;
                beamId = id | (slot << 16);
            }
            HostMimicBeam host;
            bool tracked = hostMimicBeams.TryGetValue(beamId, out host);
            bool alive = capturedOwner && actor.CompanionOwner == null
                && !actor.IsGone && (actor.healthHaver == null || !actor.healthHaver.IsDead)
                && actor.gameObject != null && actor.gameObject.activeInHierarchy;

            MeshFilter filter = beam != null ? beam.GetComponent<MeshFilter>() : null;
            MeshRenderer renderer = beam != null ? beam.GetComponent<MeshRenderer>() : null;
            Mesh mesh = filter != null ? filter.sharedMesh : null;
            bool visible = alive && renderer != null && renderer.enabled && mesh != null
                && mesh.vertexCount >= 4 && mesh.vertexCount % 4 == 0
                && mesh.vertexCount <= MimicBeamWire.MaxVertices;
            if (tracked)
            {
                host.observedVertices = mesh != null ? mesh.vertexCount : 0;
                host.captureStatus = !alive ? "owner-unavailable" : beam == null ? "no-beam"
                    : renderer == null ? "no-renderer" : !renderer.enabled ? "renderer-disabled"
                    : mesh == null ? "no-mesh" : !visible ? "vertex-count" : "sampling";
            }

            if (!visible)
            {
                // Only a tracked beam can cease; an unrelated/non-mimic shooter does
                // not admit a host entry at all.
                if (!tracked) return;
                // Repair a lost edge for one fixed interval, never extended by retries.
                float now = Time.unscaledTime;
                if (host.visible) host.ceasedAt = now;
                else if (host.sequence == 0 || now - host.ceasedAt >= MimicBeamWire.EndReplayFor
                    || now - host.lastSentAt < MimicBeamWire.SampleInterval) return;
                host.actor = actor; host.shooter = shooter; host.floor = floor;
                host.lastSampleAt = now;
                host.visible = false;
                host.hasSignature = false;
                host.lastSentAt = now;
                EmitCease(beamId, host);
                return;
            }

            if (!tracked)
            {
                if (hostMimicBeams.Count >= MimicBeamWire.MaxTracked) return;
                host = new HostMimicBeam { actor = actor, shooter = shooter, floor = floor };
                hostMimicBeams[beamId] = host;
                if (shooter != null) hostMimicBeamShooters[shooter] = beamId;
            }
            host.actor = actor; host.shooter = shooter; host.floor = floor;
            host.lastSampleAt = Time.unscaledTime;

            // Preserve the existing sampling decision before Unity's allocating mesh getters.
            BasicBeamController basic = beam as BasicBeamController;
            bool beamDamaging = basic != null && basic.State == BasicBeamController.BeamState.Firing && basic.HitsPlayers;
            Vector3 origin = filter.transform.position;
            if (host.visible && host.hasSignature && host.sigVertexCount == mesh.vertexCount
                && host.sigLayer == renderer.gameObject.layer && host.sigDamaging == beamDamaging
                && host.sigX == origin.x && host.sigY == origin.y
                && host.sigZ == origin.z && Time.unscaledTime - host.lastSentAt < MimicBeamWire.SampleInterval)
                return;
            MimicBeamSendScratch scratch = RentMimicBeamScratch();
            try
            {
                MimicBeamWire.Frame frame = BuildFrame(beamId, beam, filter, renderer, mesh, scratch);
                if (scratch.epoch != mimicBeamState.mimicBeamScratchEpoch) return;
                host.observedVertices = mesh.vertexCount;
                if (frame == null)
                {
                    host.captureStatus = "geometry-rejected";
                    mimicBeamState.mimicBeamGeometryRejected++;
                    return;
                }
                host.captureStatus = "visible";
                frame.Sequence = NextMimicBeamSequence();
                host.sequence = frame.Sequence;
                host.hasSignature = true;
                host.sigVertexCount = frame.Vertices.Length; host.sigLayer = frame.Layer;
                host.sigDamaging = beamDamaging;
                host.sigX = frame.X; host.sigY = frame.Y; host.sigZ = frame.Z;
                host.lastSentAt = Time.unscaledTime;
                bool wasVisible = host.visible;
                host.visible = true;
                host.ceasedAt = 0f;
                if (!wasVisible) mimicBeamState.mimicBeamBegins++;
                SendMimicBeamFrame(frame, scratch);
            }
            finally { scratch.Release(); }
        }

        // Unity callbacks can nest while capturing or broadcasting. Lease the whole
        // sample, not just the current packet. Keep two leases; deeper calls get a
        // private, non-retained fallback rather than aliasing an in-flight sample.
        private readonly MimicBeamSendScratch[] mimicBeamSendSlots = new MimicBeamSendScratch[2];

        private sealed class MimicBeamSendScratch
        {
            public bool busy;
            public uint epoch;
            public readonly MimicBeamWire.Frame visible = new MimicBeamWire.Frame();
            // Keep cease defaults isolated from visible renderer/geometry state.
            public readonly MimicBeamWire.Frame cease = new MimicBeamWire.Frame();
            public readonly List<Vector3> vertices = new List<Vector3>(64);
            public readonly List<Vector3> normals = new List<Vector3>(64);
            public readonly List<Vector2> uv = new List<Vector2>(64);
            public readonly List<Color32> colors = new List<Color32>(64);
            public readonly List<int> triangles = new List<int>(96);
            public readonly MimicBeamWire.ExactBuffers<MimicBeamVertex> outVertices =
                new MimicBeamWire.ExactBuffers<MimicBeamVertex>(4);
            public readonly MimicBeamWire.ExactBuffers<ushort> outIndices =
                new MimicBeamWire.ExactBuffers<ushort>(4);
            public readonly MimicBeamWire.ExactBuffers<byte> packets =
                new MimicBeamWire.ExactBuffers<byte>(8);

            private static void ResetList<T>(List<T> list, int limit)
            {
                list.Clear();
                // Do not retain an oversized mesh if Unity returned invalid data.
                if (list.Capacity > 2 * limit) list.Capacity = 0;
            }

            public void Release()
            {
                visible.SortingLayerName = null;
                ResetList(vertices, MimicBeamWire.MaxVertices);
                ResetList(normals, MimicBeamWire.MaxVertices);
                ResetList(uv, MimicBeamWire.MaxVertices);
                ResetList(colors, MimicBeamWire.MaxVertices);
                ResetList(triangles, MimicBeamWire.MaxIndices);
                busy = false;
            }
        }

        private MimicBeamSendScratch RentMimicBeamScratch()
        {
            for (int i = 0; i < mimicBeamSendSlots.Length; i++)
            {
                MimicBeamSendScratch scratch = mimicBeamSendSlots[i];
                if (scratch == null) mimicBeamSendSlots[i] = scratch = new MimicBeamSendScratch();
                if (scratch.busy) continue;
                scratch.busy = true;
                scratch.epoch = mimicBeamState.mimicBeamScratchEpoch;
                return scratch;
            }
            return new MimicBeamSendScratch { busy = true, epoch = mimicBeamState.mimicBeamScratchEpoch };
        }

        private void ClearMimicBeamScratch()
        {
            // Active leases finish privately. Stop their old fragments crossing the reset.
            mimicBeamState.mimicBeamScratchEpoch++;
            Array.Clear(mimicBeamSendSlots, 0, mimicBeamSendSlots.Length);
        }

        internal const byte MimicBeamRejReasonNone = 0;
        internal const byte MimicBeamRejReasonVertexCount = 1;
        internal const byte MimicBeamRejReasonTriangleCount = 2;
        internal const byte MimicBeamRejReasonCollection = 3;
        internal const byte MimicBeamRejReasonIndexRange = 4;
        internal const byte MimicBeamRejReasonHeader = 5;
        internal const byte MimicBeamRejReasonPos = 6;
        internal const byte MimicBeamRejReasonNormal = 7;
        internal const byte MimicBeamRejReasonUv = 8;
        internal const byte MimicBeamRejReasonOther = 9;

        private static bool IsValidBeamVertexPosition(float value)
        {
            return MimicBeamWire.Finite(value, 512f) && value <= 32767f / 64f;
        }

        internal static byte ClassifyMimicBeamGeometryRejection(MimicBeamWire.Frame frame,
            out bool hasUv, out float minU, out float maxU, out float minV, out float maxV,
            out bool hasNormal, out float maxNormalAbs,
            out bool hasPos, out float maxPosAbs)
        {
            if (frame != null && MimicBeamWire.ValidGeometry(frame))
            {
                hasUv = false; minU = 0f; maxU = 0f; minV = 0f; maxV = 0f;
                hasNormal = false; maxNormalAbs = 0f;
                hasPos = false; maxPosAbs = 0f;
                return MimicBeamRejReasonNone;
            }
            return ClassifyMimicBeamGeometryRejectionCore(frame,
                out hasUv, out minU, out maxU, out minV, out maxV,
                out hasNormal, out maxNormalAbs, out hasPos, out maxPosAbs);
        }

        private static byte ClassifyMimicBeamGeometryRejectionCore(MimicBeamWire.Frame frame,
            out bool hasUv, out float minU, out float maxU, out float minV, out float maxV,
            out bool hasNormal, out float maxNormalAbs,
            out bool hasPos, out float maxPosAbs)
        {
            hasUv = false; minU = 0f; maxU = 0f; minV = 0f; maxV = 0f;
            hasNormal = false; maxNormalAbs = 0f;
            hasPos = false; maxPosAbs = 0f;
            if (frame == null) return MimicBeamRejReasonHeader;
            if (frame.Collection == 0 && (frame.Flags & MimicBeamWire.Visible) != 0)
                return MimicBeamRejReasonCollection;
            if (!MimicBeamWire.ValidHeader(frame))
                return MimicBeamRejReasonHeader;
            if (frame.Vertices == null) return MimicBeamRejReasonVertexCount;
            int count = frame.Vertices.Length;
            if (count < 4 || count > MimicBeamWire.MaxVertices || count % 4 != 0)
                return MimicBeamRejReasonVertexCount;
            if (frame.Indices == null) return MimicBeamRejReasonTriangleCount;
            int triangleCount = frame.Indices.Length;
            if (triangleCount < 6 || triangleCount > MimicBeamWire.MaxIndices || triangleCount % 3 != 0)
                return MimicBeamRejReasonTriangleCount;
            for (int i = 0; i < triangleCount; i++)
                if (frame.Indices[i] >= count) return MimicBeamRejReasonIndexRange;
            byte reason = MimicBeamRejReasonNone;
            for (int i = 0; i < count; i++)
            {
                MimicBeamVertex v = frame.Vertices[i];
                if (!IsValidBeamVertexPosition(v.X) || !IsValidBeamVertexPosition(v.Y)
                    || !IsValidBeamVertexPosition(v.Z))
                {
                    if (reason == MimicBeamRejReasonNone) reason = MimicBeamRejReasonPos;
                    UpdateAbsExtrema(v.X, ref hasPos, ref maxPosAbs);
                    UpdateAbsExtrema(v.Y, ref hasPos, ref maxPosAbs);
                    UpdateAbsExtrema(v.Z, ref hasPos, ref maxPosAbs);
                }
                if (!MimicBeamWire.Finite(v.NX, 1f) || !MimicBeamWire.Finite(v.NY, 1f)
                    || !MimicBeamWire.Finite(v.NZ, 1f))
                {
                    if (reason == MimicBeamRejReasonNone) reason = MimicBeamRejReasonNormal;
                    UpdateAbsExtrema(v.NX, ref hasNormal, ref maxNormalAbs);
                    UpdateAbsExtrema(v.NY, ref hasNormal, ref maxNormalAbs);
                    UpdateAbsExtrema(v.NZ, ref hasNormal, ref maxNormalAbs);
                }
                if (!MimicBeamWire.Finite(v.U, 1f) || !MimicBeamWire.Finite(v.V, 1f)
                    || v.U < 0f || v.V < 0f)
                {
                    if (reason == MimicBeamRejReasonNone) reason = MimicBeamRejReasonUv;
                    UpdateRangeExtrema(v.U, v.V, ref hasUv, ref minU, ref maxU, ref minV, ref maxV);
                }
            }
            if (reason != MimicBeamRejReasonNone) return reason;
            // All mesh arrays and vertices passed, so the header/presentation check failed.
            return MimicBeamRejReasonHeader;
        }

        private static void UpdateAbsExtrema(float value, ref bool hasValue, ref float maxAbs)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return;
            float a = Math.Abs(value);
            if (!hasValue || a > maxAbs) { maxAbs = a; hasValue = true; }
        }

        private static void UpdateRangeExtrema(float u, float v, ref bool hasValue,
            ref float minU, ref float maxU, ref float minV, ref float maxV)
        {
            if (float.IsNaN(u) || float.IsInfinity(u) || float.IsNaN(v) || float.IsInfinity(v)) return;
            if (!hasValue)
            {
                minU = maxU = u;
                minV = maxV = v;
                hasValue = true;
                return;
            }
            if (u < minU) minU = u;
            if (u > maxU) maxU = u;
            if (v < minV) minV = v;
            if (v > maxV) maxV = v;
        }

        private void RecordMimicBeamBuildRejection(byte reason, bool damaging)
        {
            if (damaging) mimicBeamState.mimicBeamRejDamaging++;
            if (reason == MimicBeamRejReasonVertexCount) mimicBeamState.mimicBeamRejVertexCount++;
            else if (reason == MimicBeamRejReasonTriangleCount) mimicBeamState.mimicBeamRejTriangleCount++;
            else if (reason == MimicBeamRejReasonCollection) mimicBeamState.mimicBeamRejCollection++;
            else if (reason == MimicBeamRejReasonIndexRange) mimicBeamState.mimicBeamRejIndexRange++;
            else if (reason == MimicBeamRejReasonHeader) mimicBeamState.mimicBeamRejHeader++;
            else if (reason == MimicBeamRejReasonPos) mimicBeamState.mimicBeamRejPos++;
            else if (reason == MimicBeamRejReasonNormal) mimicBeamState.mimicBeamRejNormal++;
            else if (reason == MimicBeamRejReasonUv) mimicBeamState.mimicBeamRejUv++;
            else mimicBeamState.mimicBeamRejOther++;
        }

        private MimicBeamWire.Frame BuildFrame(int id, Component beam, MeshFilter filter,
            MeshRenderer renderer, Mesh mesh, MimicBeamSendScratch scratch)
        {
            Transform pivot = filter != null ? filter.transform : beam.transform;
            Vector3 origin = pivot.position;
            BasicBeamController basic = beam as BasicBeamController;
            bool isDamaging = basic != null && basic.State == BasicBeamController.BeamState.Firing && basic.HitsPlayers;
            mesh.GetVertices(scratch.vertices);
            mesh.GetUVs(0, scratch.uv);
            mesh.GetColors(scratch.colors);
            mesh.GetTriangles(scratch.triangles, 0);
            int count = scratch.vertices.Count;
            int triangleCount = scratch.triangles.Count;
            if (count < 4 || count > MimicBeamWire.MaxVertices || count % 4 != 0)
            {
                RecordMimicBeamBuildRejection(MimicBeamRejReasonVertexCount, isDamaging);
                return null;
            }
            if (triangleCount < 6 || triangleCount > MimicBeamWire.MaxIndices
                || triangleCount % 3 != 0)
            {
                RecordMimicBeamBuildRejection(MimicBeamRejReasonTriangleCount, isDamaging);
                return null;
            }

            MimicBeamWire.Frame frame = scratch.visible;
            frame.Sequence = 0;
            frame.EnemyId = (ushort)id;
            frame.EmitterSlot = (byte)(id >> 16);
            frame.Flags = MimicBeamWire.Visible;
            if (isDamaging) frame.Flags |= MimicBeamWire.Damaging;
            frame.Collection = MimicBeamCollectionId(beam);
            if (frame.Collection == 0)
            {
                RecordMimicBeamBuildRejection(MimicBeamRejReasonCollection, isDamaging);
                return null;
            }
            // The mesh pivot in world axes; the view is not re-derived from actor aim.
            frame.X = origin.x; frame.Y = origin.y; frame.Z = origin.z;
            frame.ScaleX = frame.ScaleY = frame.ScaleZ = 1f;
            frame.Layer = renderer != null ? (byte)renderer.gameObject.layer : (byte)0;
            frame.SortingLayerName = renderer != null ? renderer.sortingLayerName : null;
            frame.SortingOrder = renderer != null ? renderer.sortingOrder : 0;
            tk2dBaseSprite sprite = beam.GetComponent<tk2dBaseSprite>();
            frame.SpriteId = sprite != null ? (ushort)sprite.spriteId : (ushort)0;
            frame.ColorR = 255; frame.ColorG = 255; frame.ColorB = 255; frame.ColorA = 255;

            float radius = 0f;
            mesh.GetNormals(scratch.normals);
            Matrix4x4 normalMatrix = pivot.localToWorldMatrix.inverse.transpose;
            MimicBeamVertex[] outVertices = scratch.outVertices.Get(count);
            bool hasNormals = scratch.normals.Count == count;
            bool hasUv = scratch.uv.Count == count;
            bool hasColors = scratch.colors.Count == count;
            for (int i = 0; i < count; i++)
            {
                Vector3 p = pivot.TransformPoint(scratch.vertices[i]) - origin;
                MimicBeamVertex v = new MimicBeamVertex();
                v.X = p.x; v.Y = p.y; v.Z = p.z;
                if (hasNormals)
                {
                    Vector3 normal = normalMatrix.MultiplyVector(scratch.normals[i]).normalized;
                    v.NX = normal.x; v.NY = normal.y; v.NZ = normal.z;
                }
                if (hasUv)
                {
                    float u = scratch.uv[i].x;
                    float vv = scratch.uv[i].y;
                    // Clamp tiny floating-point epsilon overshoot (e.g. -1e-6 or 1.00001 from tk2d/beam UVs)
                    // while preserving strict rejection for NaN/Infinity or corrupted/tiled UVs.
                    if (u >= -0.001f && u <= 1.001f) u = Mathf.Clamp01(u);
                    if (vv >= -0.001f && vv <= 1.001f) vv = Mathf.Clamp01(vv);
                    v.U = u;
                    v.V = vv;
                }
                if (hasColors)
                {
                    Color32 c = scratch.colors[i];
                    v.R = c.r; v.G = c.g; v.B = c.b; v.A = c.a;
                }
                else { v.R = 255; v.G = 255; v.B = 255; v.A = 255; }
                float ax = Math.Abs(v.X), ay = Math.Abs(v.Y), az = Math.Abs(v.Z);
                if (ax > radius) radius = ax;
                if (ay > radius) radius = ay;
                if (az > radius) radius = az;
                outVertices[i] = v;
            }
            frame.Radius = radius;
            ushort[] outIndices = scratch.outIndices.Get(triangleCount);
            for (int i = 0; i < triangleCount; i++)
            {
                int index = scratch.triangles[i];
                if (index < 0 || index >= count)
                {
                    RecordMimicBeamBuildRejection(MimicBeamRejReasonIndexRange, isDamaging);
                    return null;
                }
                outIndices[i] = (ushort)index;
            }
            frame.Vertices = outVertices;
            frame.Indices = outIndices;
            // The monotonic sequence is stamped by the caller after this returns, so
            // validate the geometry/pose identity here (not the full frame).
            if (!MimicBeamWire.ValidGeometry(frame))
            {
                bool fHasUv, fHasNormal, fHasPos;
                float fMinU, fMaxU, fMinV, fMaxV, fMaxNormal, fMaxPos;
                byte reason = ClassifyMimicBeamGeometryRejectionCore(frame,
                    out fHasUv, out fMinU, out fMaxU, out fMinV, out fMaxV,
                    out fHasNormal, out fMaxNormal, out fHasPos, out fMaxPos);
                RecordMimicBeamBuildRejection(reason, isDamaging);
                if (fHasUv)
                {
                    UpdateRangeExtrema(fMinU, fMinV, ref mimicBeamState.mimicBeamRejHasUvExtrema,
                        ref mimicBeamState.mimicBeamRejMinU, ref mimicBeamState.mimicBeamRejMaxU, ref mimicBeamState.mimicBeamRejMinV, ref mimicBeamState.mimicBeamRejMaxV);
                    UpdateRangeExtrema(fMaxU, fMaxV, ref mimicBeamState.mimicBeamRejHasUvExtrema,
                        ref mimicBeamState.mimicBeamRejMinU, ref mimicBeamState.mimicBeamRejMaxU, ref mimicBeamState.mimicBeamRejMinV, ref mimicBeamState.mimicBeamRejMaxV);
                }
                if (fHasNormal) UpdateAbsExtrema(fMaxNormal, ref mimicBeamState.mimicBeamRejHasNormalExtrema, ref mimicBeamState.mimicBeamRejMaxNormalAbs);
                if (fHasPos) UpdateAbsExtrema(fMaxPos, ref mimicBeamState.mimicBeamRejHasPosExtrema, ref mimicBeamState.mimicBeamRejMaxPosAbs);
                return null;
            }
            return frame;
        }

        private uint MimicBeamCollectionId(Component beam)
        {
            tk2dBaseSprite sprite = beam.GetComponent<tk2dBaseSprite>();
            if (sprite == null || sprite.Collection == null) return 0;
            string name = sprite.Collection.name;
            if (string.IsNullOrEmpty(name)) return 0;
            return BossChildrenWire.Key(name);
        }

        private void EmitCease(int id, HostMimicBeam host)
        {
            MimicBeamSendScratch scratch = RentMimicBeamScratch();
            try
            {
                MimicBeamWire.Frame frame = scratch.cease;
                frame.EnemyId = (ushort)id;
                frame.EmitterSlot = (byte)(id >> 16);
                frame.Flags = 0;
                frame.Sequence = NextMimicBeamSequence();
                host.sequence = frame.Sequence;
                SendMimicBeamFrame(frame, scratch);
                if (scratch.epoch == mimicBeamState.mimicBeamScratchEpoch) mimicBeamState.mimicBeamCeases++;
            }
            finally { scratch.Release(); }
        }

        private uint NextMimicBeamSequence()
        {
            mimicBeamState.mimicBeamSequence++;
            if (mimicBeamState.mimicBeamSequence == 0) mimicBeamState.mimicBeamSequence = 1;
            return mimicBeamState.mimicBeamSequence;
        }

        private void SendMimicBeamFrame(MimicBeamWire.Frame frame, MimicBeamSendScratch scratch)
        {
            // BuildFrame already checked the visible geometry before stamping sequence.
            int chunks = frame.IsVisible ? MimicBeamWire.FragmentCountValidated(frame)
                : MimicBeamWire.FragmentCount(frame);
            if (chunks < 1) { mimicBeamState.mimicBeamRejected++; return; }
            int sent = 0;
            for (int chunk = 0; chunk < chunks; chunk++)
            {
                byte[] packet = MimicBeamWire.EncodeInto(frame, ProtocolRevision, chunk, chunks, scratch.packets);
                if (packet == null || packet.Length > WireProtocol.MaxInnerPayload) continue;
                // Broadcast clones reset packets, copies into the coalescer, or copies
                // into a separate envelope. Reuse only after every peer has returned.
                bool accepted = SendMimicBeamPacket(packet);
                if (scratch.epoch != mimicBeamState.mimicBeamScratchEpoch) return;
                if (accepted) sent++;
            }
            if (sent == chunks)
            {
                mimicBeamState.mimicBeamSent++;
                if ((frame.Flags & MimicBeamWire.Visible) != 0) mimicBeamState.mimicBeamTxVisible++;
                else mimicBeamState.mimicBeamTxCease++;
            }
            else mimicBeamState.mimicBeamRejected++;
        }

        private bool SendMimicBeamPacket(byte[] packet)
        {
            return BroadcastWorldPacket(packet);
        }

        // ---- client ---------------------------------------------------------

        public void HandleMimicBeam(byte[] data)
        {
            if (!sessionStarted || !IsClient) return;
            MimicBeamWire.FragmentLayout layout;
            if (!MimicBeamWire.TryValidateFragment(data, 0, data == null ? 0 : data.Length, ProtocolRevision, out layout))
            { mimicBeamState.mimicBeamRejected++; return; }
            ushort enemyId = layout.EnemyId;
            uint sequence = layout.Sequence;
            int chunks = layout.Chunks, totalVertices = layout.TotalVertices, totalIndices = layout.TotalIndices;
            if (IsEnemyTombstoned(enemyId)) { mimicBeamState.mimicBeamRejected++; return; }
            int beamId = enemyId | (data[81] << 16);
            float now = Time.unscaledTime;
            if (float.IsNaN(now) || float.IsInfinity(now) || now < 0f)
            { mimicBeamState.mimicBeamRejected++; return; }
            mimicBeamState.mimicBeamPendingExpired.Clear();
            foreach (MimicBeamPending expired in mimicBeamPending.Values)
            {
                if (expired.frame.BeamId != beamId) continue;
                if (now < expired.startedAt) { mimicBeamState.mimicBeamRejected++; return; }
                if (unchecked((int)(sequence - expired.frame.Sequence)) == int.MinValue)
                { mimicBeamState.mimicBeamRejected++; return; }
                if (now - expired.startedAt > MimicBeamWire.PendingReassemblySeconds)
                    mimicBeamState.mimicBeamPendingExpired.Add(MimicBeamPendingKey(beamId, expired.frame.Sequence));
            }
            foreach (ulong expiredKey in mimicBeamState.mimicBeamPendingExpired) ExpireMimicBeamPending(expiredKey);
            if (!mimicBeamReplay.CanAcceptSequence(beamId, sequence))
            { mimicBeamState.mimicBeamRejected++; return; }

            ulong key = MimicBeamPendingKey(beamId, sequence);
            if (chunks == 1)
            {
                if (mimicBeamPending.ContainsKey(key))
                {
                    mimicBeamReplay.RejectThrough(beamId, sequence);
                    PruneMimicBeamPending(beamId);
                    mimicBeamState.mimicBeamRejected++;
                    return;
                }
                MimicBeamPending complete = RentMimicBeamFrame(data, totalVertices, totalIndices);
                if (!MimicBeamWire.ReadValidatedSlice(data, complete.frame, ref layout, false))
                {
                    RecycleMimicBeamFrame(complete);
                    mimicBeamState.mimicBeamRejected++;
                    return;
                }
                AcceptMimicBeamFrame(complete, now);
                return;
            }
            MimicBeamPending pending;
            if (!mimicBeamPending.TryGetValue(key, out pending))
            {
                // Overlapping generations must finish independently of newer heads.
                int ownerFrames = 0;
                foreach (MimicBeamPending other in mimicBeamPending.Values)
                {
                    if (other.frame.BeamId != beamId) continue;
                    ownerFrames++;
                }
                if (ownerFrames >= MimicBeamWire.MaxPendingFramesPerEmitter
                    || mimicBeamPending.Count >= MimicBeamWire.MaxPendingFrames)
                { mimicBeamState.mimicBeamRejected++; return; }
                // Account for retained decoded arrays, not the first small wire fragment.
                int bytes = totalVertices * 36 + totalIndices * 2 + chunks + 128;
                int retained = mimicBeamState.mimicBeamPendingBytes;
                if (bytes > MimicBeamWire.MaxPendingBytes - retained)
                { mimicBeamState.mimicBeamRejected++; return; }
                pending = RentMimicBeamFrame(data, totalVertices, totalIndices);
                pending.startedAt = now;
                pending.bytes = bytes;
                pending.received = 0;
                mimicBeamPending[key] = pending;
                mimicBeamState.mimicBeamPendingBytes = retained + bytes;
                TrimMimicBeamIdle();
            }

            // ValidFragment fixes the chunk count for the two totals. The slice
            // comparison checks both exact array lengths before any writes.
            uint bit = 1u << layout.Chunk;
            bool duplicate = (pending.received & bit) != 0;
            if (!MimicBeamWire.ReadValidatedSlice(data, pending.frame, ref layout, duplicate))
            {
                mimicBeamReplay.RejectThrough(beamId, sequence);
                PruneMimicBeamPending(beamId); mimicBeamState.mimicBeamRejected++; return;
            }
            if (duplicate) { mimicBeamState.mimicBeamRejected++; return; }
            pending.received |= bit;
            if (pending.received != (1u << chunks) - 1u) return;
            AcceptMimicBeamFrame(DetachMimicBeamFragment(key), now);
        }

        // A free frame has no pending or replay owner. Only reuse exact shapes;
        // every slice will be overwritten before the frame can be published.
        private MimicBeamPending RentMimicBeamFrame(byte[] data, int vertices, int indices)
        {
            for (int i = mimicBeamIdle.Count - 1; i >= 0; i--)
            {
                MimicBeamPending item = mimicBeamIdle[i];
                MimicBeamWire.Frame frame = item.frame;
                if ((frame.Vertices == null ? 0 : frame.Vertices.Length) != vertices
                    || (frame.Indices == null ? 0 : frame.Indices.Length) != indices
                    || !MimicBeamWire.SameLayerName(data, frame.SortingLayerName)) continue;
                mimicBeamIdle.RemoveAt(i);
                mimicBeamState.mimicBeamIdleBytes -= item.bytes;
                MimicBeamWire.ReadHeaderFields(data, frame);
                return item;
            }
            MimicBeamWire.Frame leader = MimicBeamWire.HeaderOnly(data);
            if (vertices != 0)
            {
                leader.Vertices = new MimicBeamVertex[vertices];
                leader.Indices = new ushort[indices];
            }
            return new MimicBeamPending { frame = leader };
        }

        private void RecycleMimicBeamFrame(MimicBeamPending item)
        {
            MimicBeamWire.Frame frame = item.frame;
            item.bytes = frame.IsVisible ? frame.Vertices.Length * 36 + frame.Indices.Length * 2
                + MimicBeamWire.FragmentCountValidated(frame) + 128 : 128;
            mimicBeamIdle.Add(item);
            mimicBeamState.mimicBeamIdleBytes += item.bytes;
            TrimMimicBeamIdle();
        }

        // Inactive buffers share the original reassembly limits, but never
        // consume admission capacity. Evict oldest free shapes before live ones.
        private void TrimMimicBeamIdle()
        {
            while (mimicBeamState.mimicBeamIdleBytes + mimicBeamState.mimicBeamPendingBytes > MimicBeamWire.MaxPendingBytes
                || mimicBeamIdle.Count + mimicBeamPending.Count > MimicBeamWire.MaxPendingFrames)
            {
                mimicBeamState.mimicBeamIdleBytes -= mimicBeamIdle[0].bytes;
                mimicBeamIdle.RemoveAt(0);
            }
        }

        private void AcceptMimicBeamFrame(MimicBeamPending item, float now)
        {
            MimicBeamWire.Frame complete = item.frame, previous;
            if (!mimicBeamReplay.Accept(complete, now, false, out previous))
            { RecycleMimicBeamFrame(item); mimicBeamState.mimicBeamRejected++; return; }
            // Transfer ownership, never lend the published geometry to a new
            // generation. A nested receive must also leave an active draw alone.
            if (previous != null && mimicBeamState.mimicBeamDrawDepth == 0)
            {
                item.frame = previous;
                RecycleMimicBeamFrame(item);
            }
            PruneMimicBeamPending(complete.BeamId);
            mimicBeamState.mimicBeamReceived++;
            if ((complete.Flags & MimicBeamWire.Visible) != 0) mimicBeamState.mimicBeamRxVisible++;
            else mimicBeamState.mimicBeamRxCease++;
        }

        private static ulong MimicBeamPendingKey(int id, uint sequence)
        {
            return ((ulong)id << 32) | sequence;
        }

        private void ExpireMimicBeamPending(ulong key)
        {
            MimicBeamPending pending;
            if (!mimicBeamPending.TryGetValue(key, out pending)) return;
            int id = pending.frame.BeamId;
            mimicBeamReplay.RejectThrough(id, pending.frame.Sequence);
            mimicBeamState.mimicBeamDropped++;
            RecycleMimicBeamFrame(DetachMimicBeamFragment(key));
            PruneMimicBeamPending(id);
        }

        private void DropMimicBeamPending(ushort id)
        {
            mimicBeamState.mimicBeamPendingRemoved.Clear();
            foreach (KeyValuePair<ulong, MimicBeamPending> pair in mimicBeamPending)
                if (pair.Value.frame.EnemyId == id) mimicBeamState.mimicBeamPendingRemoved.Add(pair.Key);
            foreach (ulong key in mimicBeamState.mimicBeamPendingRemoved) RecycleMimicBeamFrame(DetachMimicBeamFragment(key));
        }

        private void PruneMimicBeamPending(int id)
        {
            mimicBeamState.mimicBeamPendingRemoved.Clear();
            foreach (KeyValuePair<ulong, MimicBeamPending> pair in mimicBeamPending)
                if (pair.Value.frame.BeamId == id
                    && !mimicBeamReplay.CanAcceptSequence(id, pair.Value.frame.Sequence))
                    mimicBeamState.mimicBeamPendingRemoved.Add(pair.Key);
            foreach (ulong key in mimicBeamState.mimicBeamPendingRemoved) RecycleMimicBeamFrame(DetachMimicBeamFragment(key));
        }

        private MimicBeamPending DetachMimicBeamFragment(ulong key)
        {
            MimicBeamPending item = mimicBeamPending[key];
            mimicBeamPending.Remove(key);
            mimicBeamState.mimicBeamPendingBytes -= item.bytes;
            return item;
        }

        private MimicBeamTemplate GetMimicBeamTemplate()
        {
            if (mimicBeamState.mimicBeamTemplate != null) return mimicBeamState.mimicBeamTemplate;
            MimicBeamTemplate template = new MimicBeamTemplate();
            // The template's OWN renderer/material are never applied to a view; they are
            // read only to register the authored sprite-definition set and the mimic's
            // authored layer/sorting (fallback if the host frame omits them).
            GameObject prefab = BraveResources.Load(MimicBeamTemplatePath) as GameObject;
            if (prefab == null) { template.valid = false; template.resolved = true; mimicBeamState.mimicBeamTemplate = template; return template; }
            tk2dBaseSprite sprite = prefab.GetComponent<tk2dBaseSprite>();
            if (sprite == null || sprite.Collection == null) { template.valid = false; template.resolved = true; mimicBeamState.mimicBeamTemplate = template; return template; }
            template.layer = prefab.layer;
            if (prefab.GetComponent<Renderer>() != null)
            {
                template.sortingLayerName = prefab.GetComponent<Renderer>().sortingLayerName;
                template.sortingOrder = prefab.GetComponent<Renderer>().sortingOrder;
            }
            AddMimicBeamCollection(template, sprite.Collection);
            template.valid = template.collections.Count > 0;
            template.resolved = true;
            mimicBeamState.mimicBeamTemplate = template;
            return template;
        }

        private void AddMimicBeamCollection(MimicBeamTemplate template, tk2dSpriteCollectionData collection)
        {
            if (collection == null) return;
            string name = collection.name;
            if (string.IsNullOrEmpty(name)) return;
            MimicBeamSource existing;
            if (template.collections.TryGetValue(name, out existing))
            {
                if (!ReferenceEquals(existing.collection, collection))
                    template.ambiguous[name] = collection;
                return;
            }
            template.collections[name] = new MimicBeamSource { collection = collection };
        }

        private MimicBeamTemplate GetBeholsterBeamTemplate()
        {
            if (mimicBeamState.beholsterBeamTemplate != null) return mimicBeamState.beholsterBeamTemplate;
            MimicBeamTemplate template = new MimicBeamTemplate();
            AIActor prefab = EnemyDatabase.GetOrLoadByGuid(BeholsterBeamGuid);
            BeholsterController owner = prefab != null ? prefab.GetComponent<BeholsterController>() : null;
            if (owner != null && owner.beamModule != null && owner.beamModule.projectiles != null)
                foreach (Projectile projectile in owner.beamModule.projectiles)
                {
                    tk2dBaseSprite sprite = projectile != null ? projectile.GetComponent<tk2dBaseSprite>() : null;
                    if (sprite != null) AddMimicBeamCollection(template, sprite.Collection);
                }
            template.valid = template.collections.Count > 0;
            template.resolved = true;
            mimicBeamState.beholsterBeamTemplate = template;
            return template;
        }

        private MimicBeamTemplate GetMetalGearRatBeamTemplate()
        {
            if (mimicBeamState.metalGearRatBeamTemplate != null) return mimicBeamState.metalGearRatBeamTemplate;
            MimicBeamTemplate template = new MimicBeamTemplate();
            AIActor prefab = EnemyDatabase.GetOrLoadByGuid(MetalGearRatBeamGuid);
            AIBeamShooter shooter = prefab != null ? prefab.GetComponent<AIBeamShooter>() : null;
            if (shooter != null)
            {
                if (shooter.beamProjectile != null)
                {
                    tk2dBaseSprite sprite = shooter.beamProjectile.GetComponent<tk2dBaseSprite>();
                    if (sprite != null) AddMimicBeamCollection(template, sprite.Collection);
                }
                if (shooter.beamModule != null && shooter.beamModule.projectiles != null)
                    foreach (Projectile projectile in shooter.beamModule.projectiles)
                    {
                        tk2dBaseSprite sprite = projectile != null ? projectile.GetComponent<tk2dBaseSprite>() : null;
                        if (sprite != null) AddMimicBeamCollection(template, sprite.Collection);
                    }
            }
            template.valid = template.collections.Count > 0;
            template.resolved = true;
            mimicBeamState.metalGearRatBeamTemplate = template;
            return template;
        }

        private MimicBeamTemplate GetActorBeamTemplate(AIActor actor, byte emitterSlot)
        {
            string key = actor != null && !string.IsNullOrEmpty(actor.EnemyGuid)
                ? actor.EnemyGuid + ":" + emitterSlot : "";
            MimicBeamTemplate cached;
            if (!string.IsNullOrEmpty(key) && mimicBeamState.genericBeamTemplates.TryGetValue(key, out cached) && cached.valid)
                return cached;
            MimicBeamTemplate template = new MimicBeamTemplate();
            if (actor != null)
            {
                AIBeamShooter[] shooters = actor.GetComponents<AIBeamShooter>();
                if (emitterSlot < shooters.Length)
                {
                    AIBeamShooter shooter = shooters[emitterSlot];
                    if (shooter != null)
                    {
                        if (shooter.beamProjectile != null)
                        {
                            tk2dBaseSprite sprite = shooter.beamProjectile.GetComponent<tk2dBaseSprite>();
                            if (sprite != null) AddMimicBeamCollection(template, sprite.Collection);
                        }
                        if (shooter.beamModule != null && shooter.beamModule.projectiles != null)
                            foreach (Projectile projectile in shooter.beamModule.projectiles)
                            {
                                tk2dBaseSprite sprite = projectile != null ? projectile.GetComponent<tk2dBaseSprite>() : null;
                                if (sprite != null) AddMimicBeamCollection(template, sprite.Collection);
                            }
                    }
                }
            }
            if (template.collections.Count == 0) return GetMimicBeamTemplate();
            template.valid = template.collections.Count > 0;
            template.resolved = true;
            if (!string.IsNullOrEmpty(key) && template.valid) mimicBeamState.genericBeamTemplates[key] = template;
            return template;
        }

        private void ResolveMimicBeamCollection(MimicBeamTemplate template, uint id, out tk2dSpriteCollectionData collection)
        {
            collection = null;
            string name;
            if (!template.collectionNames.TryGetValue(id, out name))
            {
                name = null;
                foreach (KeyValuePair<string, MimicBeamSource> pair in template.collections)
                {
                    if (BossChildrenWire.Key(pair.Key) != id) continue;
                    name = pair.Key; break;
                }
                if (name == null) return;
                template.collectionNames[id] = name;
            }
            if (template.ambiguous.ContainsKey(name)) { mimicBeamState.mimicBeamAmbiguous++; return; }
            MimicBeamSource source;
            if (template.collections.TryGetValue(name, out source)) collection = source.collection;
        }

        private void TickMimicBeams(float dt)
        {
            float now = Time.unscaledTime;
            if (!sessionStarted || !CanCreateEnemyDummies())
            {
                foreach (int id in mimicBeamViews.Keys) HideMimicBeam(id);
                return;
            }
            if (!IsClient)
            {
                if (!hosting) return;
                mimicBeamState.mimicBeamSampleTimer += dt;
                if (mimicBeamState.mimicBeamSampleTimer < MimicBeamWire.SampleInterval) return;
                mimicBeamState.mimicBeamSampleTimer = 0f;
                mimicBeamState.mimicBeamExpired.Clear();
                foreach (int id in hostMimicBeamCandidates)
                {
                    EnemyState state;
                    if (!enemyStates.TryGetValue(id, out state)) { mimicBeamState.mimicBeamExpired.Add(id); continue; }
                    AIActor actor = state.actor;
                    if (actor == null || !state.hasCapturedBeam) continue;
                    if (actor.EnemyGuid == BeholsterBeamGuid)
                    {
                        BeholsterController beholster = actor.GetComponent<BeholsterController>();
                        if (beholster != null)
                            CaptureMimicBeam(id, actor, null, beholster.LaserBeam);
                        continue;
                    }
                    AIBeamShooter[] shooters = actor.GetComponents<AIBeamShooter>();
                    for (int slot = 0; slot < shooters.Length; slot++)
                    {
                        if (actor.EnemyGuid == MetalGearRatBeamGuid && slot > 0) break;
                        AIBeamShooter shooter = shooters[slot];
                        Component beam = MimicBeamBeam(shooter);
                        CaptureMimicBeam(id, actor, shooter, beam);
                    }
                }
                foreach (int id in mimicBeamState.mimicBeamExpired) hostMimicBeamCandidates.Remove(id);
                mimicBeamState.mimicBeamExpired.Clear();
                foreach (int id in hostMimicBeams.Keys)
                    if (!enemyStates.ContainsKey(id & ushort.MaxValue)) mimicBeamState.mimicBeamExpired.Add(id & ushort.MaxValue);
                foreach (int id in mimicBeamState.mimicBeamExpired) DropMimicBeam(id);
            }
            else
            {
                // Expire stale partial reassemblies before drawing.
                mimicBeamState.mimicBeamPendingExpired.Clear();
                foreach (KeyValuePair<ulong, MimicBeamPending> pair in mimicBeamPending)
                    if (now - pair.Value.startedAt > MimicBeamWire.PendingReassemblySeconds)
                        mimicBeamState.mimicBeamPendingExpired.Add(pair.Key);
                foreach (ulong key in mimicBeamState.mimicBeamPendingExpired) ExpireMimicBeamPending(key);

                foreach (KeyValuePair<int, MimicBeamWire.Replay.Entry> pair in mimicBeamReplay)
                {
                    int enemyId = pair.Key & ushort.MaxValue;
                    EnemyState state;
                    bool present = enemyStates.TryGetValue(enemyId, out state) && state.actor != null
                        && HasCapturedEnemyBeam(state.actor)
                        && state.floor == myFloor && state.actor.gameObject.activeInHierarchy
                        && state.actor.healthHaver != null && !state.actor.healthHaver.IsDead && !state.actor.IsGone;
                    MimicBeamWire.Replay.Entry entry = pair.Value;
                    if (MimicBeamWire.CanDraw(entry.Frame, entry.ReceivedAt, now, present,
                        IsEnemyTombstoned(enemyId), present && state.visible && !state.gunHidden))
                    {
                        mimicBeamState.mimicBeamDrawDepth++;
                        try { DrawMimicBeam(entry.Frame); }
                        finally { mimicBeamState.mimicBeamDrawDepth--; }
                    }
                    else HideMimicBeam(pair.Key);
                }
                mimicBeamState.mimicBeamExpired.Clear();
                foreach (KeyValuePair<int, MimicBeamView> pair in mimicBeamViews)
                    if (now - pair.Value.usedAt > 2f) mimicBeamState.mimicBeamExpired.Add(pair.Key);
                foreach (int id in mimicBeamState.mimicBeamExpired) DestroyMimicBeamView(id);
            }
            if (now - mimicBeamState.mimicBeamDiagAt > 10f && (mimicBeamState.mimicBeamSent != 0 || mimicBeamState.mimicBeamReceived != 0
                || mimicBeamState.mimicBeamGeometryRejected != 0 || mimicBeamState.mimicBeamRejected != 0))
            {
                mimicBeamState.mimicBeamDiagAt = now;
                bool quiet = mimicBeamViews.Count == 0 && mimicBeamPending.Count == 0 && mimicBeamState.mimicBeamRejected == 0
                    && mimicBeamState.mimicBeamResourceMisses == 0 && mimicBeamState.mimicBeamAmbiguous == 0
                    && mimicBeamState.mimicBeamGeometryRejected == 0 && mimicBeamState.mimicBeamDropped == 0;
                if (quiet && !verboseLogs && mimicBeamState.mimicBeamStatusLog.Text != null
                    && now < mimicBeamState.mimicBeamStatusLog.RepeatAt && mimicBeamState.loggedSent == mimicBeamState.mimicBeamSent
                    && mimicBeamState.loggedReceived == mimicBeamState.mimicBeamReceived && mimicBeamState.loggedCreated == mimicBeamState.mimicBeamCreated)
                {
                    LogMimicBeamDetails(now);
                    return;
                }
                mimicBeamState.loggedSent = mimicBeamState.mimicBeamSent;
                mimicBeamState.loggedReceived = mimicBeamState.mimicBeamReceived;
                mimicBeamState.loggedCreated = mimicBeamState.mimicBeamCreated;
                string message = "Mimic beam sync tx=" + mimicBeamState.mimicBeamSent + " rx=" + mimicBeamState.mimicBeamReceived
                    + " rejected=" + mimicBeamState.mimicBeamRejected + " created=" + mimicBeamState.mimicBeamCreated
                    + " views=" + mimicBeamViews.Count + " resources=" + mimicBeamState.mimicBeamResourceMisses
                    + " ambiguous=" + mimicBeamState.mimicBeamAmbiguous + " pending=" + mimicBeamPending.Count
                    + " txVisible=" + mimicBeamState.mimicBeamTxVisible + " txCease=" + mimicBeamState.mimicBeamTxCease
                    + " rxVisible=" + mimicBeamState.mimicBeamRxVisible + " rxCease=" + mimicBeamState.mimicBeamRxCease
                    + " geometryRejected=" + mimicBeamState.mimicBeamGeometryRejected
                    + (mimicBeamState.mimicBeamGeometryRejected > 0
                        ? " geomRejDetail=v:" + mimicBeamState.mimicBeamRejVertexCount
                            + "/t:" + mimicBeamState.mimicBeamRejTriangleCount
                            + "/col:" + mimicBeamState.mimicBeamRejCollection
                            + "/idx:" + mimicBeamState.mimicBeamRejIndexRange
                            + "/hdr:" + mimicBeamState.mimicBeamRejHeader
                            + "/pos:" + mimicBeamState.mimicBeamRejPos
                            + "/nrm:" + mimicBeamState.mimicBeamRejNormal
                            + "/uv:" + mimicBeamState.mimicBeamRejUv
                            + "/oth:" + mimicBeamState.mimicBeamRejOther
                            + "/dmg:" + mimicBeamState.mimicBeamRejDamaging
                            + (mimicBeamState.mimicBeamRejHasUvExtrema
                                ? "/uvRange=" + mimicBeamState.mimicBeamRejMinU.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                                    + ".." + mimicBeamState.mimicBeamRejMaxU.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                                    + "," + mimicBeamState.mimicBeamRejMinV.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                                    + ".." + mimicBeamState.mimicBeamRejMaxV.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                                : "")
                            + (mimicBeamState.mimicBeamRejHasNormalExtrema
                                ? "/nrmMax=" + mimicBeamState.mimicBeamRejMaxNormalAbs.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                                : "")
                            + (mimicBeamState.mimicBeamRejHasPosExtrema
                                ? "/posMax=" + mimicBeamState.mimicBeamRejMaxPosAbs.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                                : "")
                        : "")
                    + " assemblyExpired=" + mimicBeamState.mimicBeamDropped;
                LogStatusSample(ref mimicBeamState.mimicBeamStatusLog, message, now, quiet);
                LogMimicBeamDetails(now);
            }
        }

        private void LogMimicBeamDetails(float now)
        {
            int remaining = 8;
            if (!IsClient)
            {
                foreach (KeyValuePair<int, HostMimicBeam> pair in hostMimicBeams)
                {
                    if (remaining-- == 0) break;
                    HostMimicBeam host = pair.Value;
                    LogBoth("Mimic beam host id=" + (pair.Key & ushort.MaxValue)
                        + " slot=" + (pair.Key >> 16) + " floor=" + host.floor
                        + " seq=" + host.sequence + " status=" + host.captureStatus
                        + " vertices=" + host.observedVertices + " visible=" + host.visible);
                }
                return;
            }
            foreach (KeyValuePair<int, MimicBeamWire.Replay.Entry> pair in mimicBeamReplay)
            {
                if (remaining-- == 0) break;
                MimicBeamWire.Replay.Entry entry = pair.Value;
                EnemyState state;
                enemyStates.TryGetValue(pair.Key & ushort.MaxValue, out state);
                AIActor actor = state != null ? state.actor : null;
                MimicBeamView view;
                mimicBeamViews.TryGetValue(pair.Key, out view);
                LogBoth("Mimic beam client id=" + (pair.Key & ushort.MaxValue)
                    + " slot=" + (pair.Key >> 16) + " seq=" + entry.Sequence
                    + " frameSeq=" + (entry.Frame == null ? 0u : entry.Frame.Sequence)
                    + " age=" + (now - entry.ReceivedAt)
                    + " flags=" + (entry.Frame == null ? 0 : entry.Frame.Flags)
                    + " present=" + (actor != null) + " owner=" + HasCapturedEnemyBeam(actor)
                    + " floor=" + (state == null ? -1 : state.floor) + " localFloor=" + myFloor
                    + " active=" + (actor != null && actor.gameObject.activeInHierarchy)
                    + " alive=" + (actor != null && actor.healthHaver != null && !actor.healthHaver.IsDead)
                    + " gone=" + (actor != null && actor.IsGone)
                    + " bodyVisible=" + (state != null && state.visible)
                    + " gunHidden=" + (state != null && state.gunHidden)
                    + " tombstone=" + IsEnemyTombstoned(pair.Key & ushort.MaxValue)
                    + " drawn=" + (view != null && view.renderer != null && view.renderer.enabled));
            }
        }

        // Build the view as a pure MeshFilter + MeshRenderer, mirroring the
        // player-mesh lane. No beam controller, animator, collider or damage object.
        private bool DrawMimicBeam(MimicBeamWire.Frame frame)
        {
            EnemyState state;
            if (!enemyStates.TryGetValue(frame.EnemyId, out state) || state.actor == null) return false;
            MimicBeamTemplate template = state.actor.EnemyGuid == MetalGearRatBeamGuid
                ? GetMetalGearRatBeamTemplate()
                : state.actor.EnemyGuid == BeholsterBeamGuid
                    ? GetBeholsterBeamTemplate()
                    : state.actor.EnemyGuid == MimicBeamGuid
                        ? GetMimicBeamTemplate() : GetActorBeamTemplate(state.actor, frame.EmitterSlot);
            tk2dSpriteCollectionData collection;
            if (!template.valid) { MimicBeamResourceMiss(frame); HideMimicBeam(frame.BeamId); return false; }
            ResolveMimicBeamCollection(template, frame.Collection, out collection);
            if (collection == null || collection.spriteDefinitions == null
                || frame.SpriteId >= collection.spriteDefinitions.Length
                || collection.spriteDefinitions[frame.SpriteId] == null)
            { MimicBeamResourceMiss(frame); HideMimicBeam(frame.BeamId); return false; }

            int id = frame.BeamId;
            MimicBeamView view;
            if (mimicBeamViews.TryGetValue(id, out view) && view.mesh == null) view = null;
            tk2dSpriteDefinition definition = collection.spriteDefinitions[frame.SpriteId];
            Material authored = definition.material != null ? definition.material : definition.materialInst;
            if (view != null && view.authoredMaterial != authored)
            {
                DestroyMimicBeamView(id);
                view = null;
            }
            if (view == null)
            {
                if (view == null) DestroyMimicBeamView(id);
                view = CreateMimicBeamView(id, template, collection, frame);
                if (view == null) return false;
            }

            if (view.sequence != frame.Sequence) UploadMimicBeamMesh(view, frame);
            view.gameObject.layer = frame.Layer;
            view.renderer.sortingLayerName = frame.SortingLayerName;
            view.renderer.sortingOrder = MimicBeamWire.RoundToInt(frame.SortingOrder);
            view.sequence = frame.Sequence;
            view.lastVertexCount = frame.Vertices.Length;
            view.usedAt = Time.unscaledTime;
            view.damaging = (frame.Flags & MimicBeamWire.Damaging) != 0;
            view.renderer.enabled = true;
            return true;
        }

        private MimicBeamView CreateMimicBeamView(int id, MimicBeamTemplate template,
            tk2dSpriteCollectionData collection, MimicBeamWire.Frame frame)
        {
            GameObject go = null;
            Mesh mesh = null;
            Material material = null;
            try
            {
                go = new GameObject("EtgmMimicBeam_" + id);
                tk2dSpriteDefinition definition = collection.spriteDefinitions[frame.SpriteId];
                // The authored material for this sprite in the authored collection.
                Material authored = definition.material != null ? definition.material : definition.materialInst;
                if (authored == null) throw new InvalidOperationException("beam sprite has no authored material");
                material = new Material(authored);
                mesh = new Mesh();
                mesh.MarkDynamic();
                MeshFilter filter = go.AddComponent<MeshFilter>();
                filter.sharedMesh = mesh;
                MeshRenderer renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                go.layer = frame.Layer;
                renderer.sortingLayerName = frame.SortingLayerName != null ? frame.SortingLayerName : template.sortingLayerName;
                renderer.sortingOrder = MimicBeamWire.RoundToInt(frame.SortingOrder);
            }
            catch (Exception error)
            {
                // A construction failure must not be registered as a live view.
                if (material != null) UnityEngine.Object.Destroy(material);
                if (mesh != null) UnityEngine.Object.Destroy(mesh);
                if (go != null) UnityEngine.Object.Destroy(go);
                LogBoth("Mimic beam view construction failed id=" + id + ": " + error.Message);
                mimicBeamState.mimicBeamRejected++;
                return null;
            }
            MimicBeamView view = new MimicBeamView {
                enemyId = frame.EnemyId,
                gameObject = go, filter = go.GetComponent<MeshFilter>(), renderer = go.GetComponent<MeshRenderer>(),
                mesh = mesh, material = material,
                authoredMaterial = collection.spriteDefinitions[frame.SpriteId].material != null
                    ? collection.spriteDefinitions[frame.SpriteId].material : collection.spriteDefinitions[frame.SpriteId].materialInst,
            };
            mimicBeamViews[id] = view;
            mimicBeamState.mimicBeamCreated++;
            return view;
        }

        private void UploadMimicBeamMesh(MimicBeamView view, MimicBeamWire.Frame frame)
        {
            int count = frame.Vertices.Length;
            Vector3[] vertices = view.vertices.Get(count);
            Vector2[] uv = view.uv.Get(count);
            Color32[] colors = view.colors.Get(count);
            Vector3[] normals = view.normals.Get(count);
            for (int i = 0; i < count; i++)
            {
                MimicBeamVertex v = frame.Vertices[i];
                vertices[i] = new Vector3(v.X, v.Y, v.Z);
                uv[i] = new Vector2(v.U, v.V);
                colors[i] = new Color32(v.R, v.G, v.B, v.A);
                normals[i] = new Vector3(v.NX, v.NY, v.NZ);
            }
            int[] triangles = view.triangles.Get(frame.Indices.Length);
            for (int i = 0; i < triangles.Length; i++) triangles[i] = frame.Indices[i];
            Mesh mesh = view.mesh;
            mesh.Clear();
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.colors32 = colors;
            mesh.normals = normals;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            // Capture already baked the native transform into pivot-relative vertices.
            Transform pivot = view.transform;
            pivot.position = new Vector3(frame.X, frame.Y, frame.Z);
            pivot.rotation = Quaternion.identity;
            pivot.localScale = new Vector3(frame.ScaleX, frame.ScaleY, frame.ScaleZ);
        }

        private void MimicBeamResourceMiss(MimicBeamWire.Frame frame)
        {
            if (++mimicBeamState.mimicBeamResourceMisses <= 8)
                LogBoth("Mimic beam resource rejected id=" + frame.EnemyId
                    + " slot=" + frame.EmitterSlot
                    + " collection=" + frame.Collection + " sprite=" + frame.SpriteId);
        }

        private void HideMimicBeam(int id)
        {
            MimicBeamView view;
            if (mimicBeamViews.TryGetValue(id, out view))
            {
                view.damaging = false;
                if (view.renderer != null) view.renderer.enabled = false;
            }
        }

        private void DestroyMimicBeamView(int id)
        {
            MimicBeamView view;
            if (mimicBeamViews.TryGetValue(id, out view))
            {
                if (view.renderer != null) view.renderer.enabled = false;
                if (view.gameObject != null) UnityEngine.Object.Destroy(view.gameObject);
                if (view.mesh != null) UnityEngine.Object.Destroy(view.mesh);
                if (view.material != null) UnityEngine.Object.Destroy(view.material);
                mimicBeamViews.Remove(id);
            }
        }

        private void DropMimicBeam(int id)
        {
            mimicBeamState.mimicBeamOwnerRemoved.Clear();
            foreach (int beamId in hostMimicBeams.Keys)
                if ((beamId & ushort.MaxValue) == id) mimicBeamState.mimicBeamOwnerRemoved.Add(beamId);
            foreach (int beamId in mimicBeamState.mimicBeamOwnerRemoved)
            {
                HostMimicBeam host = hostMimicBeams[beamId];
                if (!ReferenceEquals(host.shooter, null)) hostMimicBeamShooters.Remove(host.shooter);
                hostMimicBeams.Remove(beamId);
            }
            if (id >= 0 && id <= ushort.MaxValue)
            {
                mimicBeamState.mimicBeamOwnerRemoved.Clear();
                foreach (KeyValuePair<int, MimicBeamWire.Replay.Entry> pair in mimicBeamReplay)
                    if ((pair.Key & ushort.MaxValue) == id) mimicBeamState.mimicBeamOwnerRemoved.Add(pair.Key);
                foreach (int beamId in mimicBeamState.mimicBeamOwnerRemoved) mimicBeamReplay.Remove(beamId);
                DropMimicBeamPending((ushort)id);
            }
            mimicBeamState.mimicBeamOwnerRemoved.Clear();
            foreach (int beamId in mimicBeamViews.Keys)
                if ((beamId & ushort.MaxValue) == id) mimicBeamState.mimicBeamOwnerRemoved.Add(beamId);
            foreach (int beamId in mimicBeamState.mimicBeamOwnerRemoved) DestroyMimicBeamView(beamId);
        }

        private void ClearMimicBeams()
        {
            ClearMimicBeamScratch();
            foreach (MimicBeamView view in mimicBeamViews.Values)
            {
                if (view.renderer != null) view.renderer.enabled = false;
                if (view.gameObject != null) UnityEngine.Object.Destroy(view.gameObject);
                if (view.mesh != null) UnityEngine.Object.Destroy(view.mesh);
                if (view.material != null) UnityEngine.Object.Destroy(view.material);
            }
            mimicBeamViews.Clear(); mimicBeamReplay.Clear(); mimicBeamPending.Clear();
            mimicBeamIdle.Clear(); mimicBeamState.mimicBeamIdleBytes = 0;
            mimicBeamState.mimicBeamPendingExpired.Clear(); mimicBeamState.mimicBeamPendingRemoved.Clear();
            hostMimicBeamCandidates.Clear(); hostMimicBeams.Clear(); hostMimicBeamShooters.Clear(); mimicBeamState.mimicBeamTemplate = null;
            mimicBeamState.beholsterBeamTemplate = null; mimicBeamState.metalGearRatBeamTemplate = null;
            mimicBeamState.genericBeamTemplates.Clear();
            mimicBeamState.mimicBeamExpired.Clear(); mimicBeamState.mimicBeamSequence = 0; mimicBeamState.mimicBeamSampleTimer = 0f;
            mimicBeamState.mimicBeamOwnerRemoved.Clear();
            mimicBeamState.mimicBeamSent = 0; mimicBeamState.mimicBeamReceived = 0; mimicBeamState.mimicBeamRejected = 0; mimicBeamState.mimicBeamCreated = 0;
            mimicBeamState.mimicBeamResourceMisses = 0; mimicBeamState.mimicBeamAmbiguous = 0; mimicBeamState.mimicBeamBegins = 0; mimicBeamState.mimicBeamCeases = 0;
            mimicBeamState.mimicBeamPendingBytes = 0; mimicBeamState.mimicBeamDropped = 0; mimicBeamState.mimicBeamDiagAt = 0f;
            mimicBeamState.mimicBeamStatusLog = default(StatusLogSample);
            mimicBeamState.mimicBeamTxVisible = 0; mimicBeamState.mimicBeamTxCease = 0; mimicBeamState.mimicBeamRxVisible = 0; mimicBeamState.mimicBeamRxCease = 0;
            mimicBeamState.mimicBeamGeometryRejected = 0;
            mimicBeamState.mimicBeamRejVertexCount = 0;
            mimicBeamState.mimicBeamRejTriangleCount = 0;
            mimicBeamState.mimicBeamRejCollection = 0;
            mimicBeamState.mimicBeamRejIndexRange = 0;
            mimicBeamState.mimicBeamRejHeader = 0;
            mimicBeamState.mimicBeamRejPos = 0;
            mimicBeamState.mimicBeamRejNormal = 0;
            mimicBeamState.mimicBeamRejUv = 0;
            mimicBeamState.mimicBeamRejOther = 0;
            mimicBeamState.mimicBeamRejDamaging = 0;
            mimicBeamState.mimicBeamRejHasUvExtrema = false;
            mimicBeamState.mimicBeamRejMinU = 0f;
            mimicBeamState.mimicBeamRejMaxU = 0f;
            mimicBeamState.mimicBeamRejMinV = 0f;
            mimicBeamState.mimicBeamRejMaxV = 0f;
            mimicBeamState.mimicBeamRejHasNormalExtrema = false;
            mimicBeamState.mimicBeamRejMaxNormalAbs = 0f;
            mimicBeamState.mimicBeamRejHasPosExtrema = false;
            mimicBeamState.mimicBeamRejMaxPosAbs = 0f;
        }
    }
}
