using System;
using System.Collections.Generic;
using System.Net;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgPlayerMesh = 0x79;
        private const byte MsgPlayerMeshEnds = 0x7A;
        private const int PlayerMeshHeaderSize = 64;
        private const int PlayerMeshVertexSize = 14;
        private const int PlayerMeshChunkVertices = 72;
        private const int MaxPlayerMeshVertices = 2048;
        private readonly SteamSocketSend[] meshChunkSends = new SteamSocketSend[
            (MaxPlayerMeshVertices + PlayerMeshChunkVertices - 1) / PlayerMeshChunkVertices];
        // Plan 6.6: reassembly is bounded by bytes as well as by frame count.
        // One vertex costs 12B position + 8B uv + 4B color.
        private const int PlayerMeshVertexBytes = 24;
        private const int MaxPendingPlayerMeshBytes = 4 * 1024 * 1024;
        private long pendingPlayerMeshBytes;
        // R6-P08 (plan 9.3 "Dirty mesh" + 9.4 step 6): the sender side is bounded by
        // bytes and uniquified by state.  Each mesh keeps the packets of the frame
        // it is currently committing; a tick may only spend MeshSendBytesPerTick of
        // them, and a newer native state replaces a frame that has not been fully
        // sent yet (latest wins) instead of queueing behind it.  A frame is still
        // committed as one complete chunked sequence - a deferred frame is a later
        // commit, never a partial one. Unchanged active meshes refresh every 250ms
        // so the receiver's 750ms lease survives stable geometry and lost fragments.
        // R6-P09 calibration: the budget limits how many frames a tick MAY START,
        // not how many bytes it may send.  A frame that is started is always
        // finished in the same tick (its chunks are sent regardless of the leftover
        // budget), because the receiver's reassembly window is 250ms: a frame whose
        // chunks span more than that can never commit (measured: a 16KiB/tick
        // budget produced 601ms frame send times and 64 uncommittable frames on the
        // three-way load).  With atomic frames the send time is bounded by one tick
        // (50ms), and the budget bounds the *throughput* of new frames.
        private const int MeshSendBytesPerTick = 12 * 1024;
        // R6-P09 calibration (measured): the three-way load asks for ~1000-1280
        // frames/s (~800KB/s) when 128 meshes churn.  Atomic frames make every
        // started frame commit inside one tick (no expiry), so the *throughput* is
        // what has to be capped: 24 frames/tick is half the measured demand, which
        // keeps the newest state ahead of the render without letting the channel
        // spend the whole budget of the link.  Both caps are re-measured below.
        private const int MeshSendFramesPerTick = 8;
        private long meshFramesStartedThisTick;
        private const int MaxQueuedMeshSendBytes = 4 * 1024 * 1024;
        private long meshQueuedSendBytes;
        private int meshServiceCursor;
        private long meshSkippedUnchanged, meshSupersededFrames, meshChunksSent;
        private long meshBudgetDeferrals, meshWindowRejects, meshQueuedFrames;
        // Calibration evidence (R6-P09): how long a frame actually took to send, and
        // how many frames took longer than the receiver's reassembly window - a frame
        // whose chunks span that window can never commit, so this number has to stay
        // at zero for a budget to be safe.
        private long meshFrameSendMsMax, meshFramesOverWindow;
        // Budget calibration inputs (R6-P09): the worst single frame the sender ever
        // queued (one frame must fit in the per-tick byte budget or the channel is
        // unservable), and the worst bytes/frames actually started inside one tick.
        // Those two measured numbers, not a guess, set MeshSendBytesPerTick.
        private long meshFrameBytesMax, meshTickBytes, meshTickBytesMax, meshTickFramesMax;
        // Honest freshness metric (R6-P09): how long a frame stayed dirty before it
        // committed, worst case over the run.
        private long meshDirtyLatencyMsMax;
        // Plan 6.6: up to two incomplete frames per mesh.  A newer sequence
        // pushes the previous partial frame here instead of destroying it, so a
        // chunk that arrives after the reordering can still complete it (and it
        // publishes only if it is still newer than the rendered frame).
        private readonly Dictionary<ulong, PlayerMeshFrame> supersededPlayerMeshes =
            new Dictionary<ulong, PlayerMeshFrame>();
        // Plan 8.4 step 5: the newest sequence rejected for conflicting content,
        // so its remaining fragments cannot reopen it.
        private readonly Dictionary<ulong, uint> rejectedMeshSequences = new Dictionary<ulong, uint>();
        private long supersededPlayerMeshBytes;
        private const float PendingMeshReassemblySeconds = 0.25f;
        private long supersededMeshCompletions;
        // Plan 8.4 reporting: why an in-flight slot gave up its bytes.
        private long supersededMeshEvictions, meshConflictRejects, meshStaleCompletions;
        private readonly Dictionary<MeshFilter, LocalPlayerMesh> localPlayerMeshes = new Dictionary<MeshFilter, LocalPlayerMesh>();
        private readonly Dictionary<TrailController, PlayerTrailSource> localPlayerTrails = new Dictionary<TrailController, PlayerTrailSource>();
        private readonly Dictionary<ulong, PlayerMeshFrame> pendingPlayerMeshes = new Dictionary<ulong, PlayerMeshFrame>();
        private readonly Dictionary<ulong, RemotePlayerMesh> teammateMeshes = new Dictionary<ulong, RemotePlayerMesh>();
        private readonly HashSet<ulong> endedPlayerMeshes = new HashSet<ulong>();
        private readonly Dictionary<uint, float> pendingPlayerMeshEnds = new Dictionary<uint, float>();
        private readonly HashSet<string> unresolvedPlayerMeshes = new HashSet<string>();
        // Reused by the per-tick mesh passes; each used to allocate a full
        // dictionary snapshot every 50ms while any mesh was active.
        private readonly List<KeyValuePair<TrailController, PlayerTrailSource>> scratchTrailSnapshot =
            new List<KeyValuePair<TrailController, PlayerTrailSource>>();
        private readonly List<KeyValuePair<MeshFilter, LocalPlayerMesh>> scratchMeshSnapshot =
            new List<KeyValuePair<MeshFilter, LocalPlayerMesh>>();
        private readonly List<KeyValuePair<uint, float>> scratchMeshEndSnapshot =
            new List<KeyValuePair<uint, float>>();
        private readonly List<uint> scratchMeshEndIds = new List<uint>();
        // The three retirement passes at the end of `TickPlayerMeshes` run on
        // EVERY frame (they are outside the 50ms send cadence), so their snapshots
        // are reused as well: each one used to copy a whole map per frame for the
        // entire duration of a fight.
        private readonly List<KeyValuePair<ulong, PlayerMeshFrame>> scratchPendingMeshSnapshot =
            new List<KeyValuePair<ulong, PlayerMeshFrame>>();
        private readonly List<KeyValuePair<ulong, PlayerMeshFrame>> scratchSupersededMeshSnapshot =
            new List<KeyValuePair<ulong, PlayerMeshFrame>>();
        private readonly List<KeyValuePair<ulong, RemotePlayerMesh>> scratchTeammateMeshSnapshot =
            new List<KeyValuePair<ulong, RemotePlayerMesh>>();
        private readonly List<tk2dBaseSprite> playerMeshSpriteScratch = new List<tk2dBaseSprite>();
        private readonly CompatBeamVertex[] genericBeamEncodeScratch =
            new CompatBeamVertex[CompatBeamMeshWire.ChunkVertices];
        private CompatBeamMeshReceiver genericBeamReceiver;
        private uint nextPlayerMeshId, playerMeshSequence;
        private float playerMeshTimer;
        private long playerMeshFramesReceived, playerMeshBytesSent;
        private static readonly List<int> playerMeshIndices = new List<int>();
        private static readonly List<Vector3> playerMeshVertices = new List<Vector3>();
        private static readonly List<Vector2> playerMeshUvs = new List<Vector2>();
        private static readonly List<Color32> playerMeshColors = new List<Color32>();

        private sealed class PlayerMeshFrame
        {
            public NetworkProjectile shot = new NetworkProjectile();
            public byte part, flags, shader, layer;
            public ushort pattern;
            public int order;
            public float emission, blackBullet, emissiveColorPower;
            public Color32 tint;
            public Vector3[] vertices;
            public Vector2[] uv;
            public Color32[] colors;
            public bool[] received;
            public int chunks;
            public int pendingBytes;
            // Plan 6.6: a reassembly only lives 250ms, measured from the first
            // fragment.  A partial frame that keeps receiving a stray chunk must
            // not extend that window forever.
            public float pendingSince;
        }

        private sealed class LocalPlayerMesh
        {
            public Projectile projectile;
            public tk2dBaseSprite sprite;
            public tk2dSpriteCollectionData collection;
            public PlayerMeshFrame frame;
            // R6-P08: the wire signature of the last fully committed frame, and the
            // queue of packets for the frame being committed right now.
            public long signature;
            public bool hasSignature;
            public readonly List<byte[]> sendQueue = new List<byte[]>();
            public int sentChunks;
            public int queuedBytes;
            public float queuedAt;
            // Full frame send attempt, not SDK acceptance: the void wrappers cannot
            // acknowledge delivery, so a later refresh compensates for lost chunks.
            public float lastFullSendAttemptAt;
            // Latency of a dirty frame: set when the wire signature first differs
            // from the last committed one, cleared when the frame commits.  (The
            // earlier attempt measured "time since the last queue", which is not the
            // same thing: a mesh whose frames are skipped as unchanged keeps a stale
            // timestamp, and the reported age then belongs to the skip, not to a
            // waiting update.)
            public float dirtySince;
            public bool dirty;
        }

        private sealed class RemotePlayerMesh
        {
            public PlayerMeshFrame frame;
            public Mesh mesh;
            public MeshRenderer renderer;
            public Material material, sourceMaterial;
            public int[] indices;
            public Vector3[] normals;
            public int cachedPattern = -1;
        }

        private sealed class PlayerTrailSource
        {
            public Projectile projectile;
            public NetworkProjectile description;
            // #304 P2: the only sprite memo P2 keeps. The optimized scan resolves the trail's
            // tk2dBaseSprite once and reuses it while the component stays alive; a Unity fake-null
            // (destroyed component) falls back to GetComponent on the next scan, exactly like the
            // legacy pass. Cleared from ForgetReusedPlayerMeshes (before its early return, F1).
            public tk2dBaseSprite trailSprite;
        }

        private void InstallPlayerMeshHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(TrailController), "Start"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("PlayerTrailStarted")));
            harmony.Patch(AccessTools.Method(typeof(ChainLightningModifier), "UpdateLinkToProjectile"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("PlayerChainLightningLinkUpdated")));
            harmony.Patch(AccessTools.Method(typeof(ChainLightningModifier), "ClearLink"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("PlayerChainLightningLinkClearing")));
            // #304 P2: installs the 0.10 s scan prefixes only when ETGM_PERF_P2=1; with the
            // switch unset this returns before touching Harmony (original path is not patched).
            InstallPerfP2(harmony);
        }

        public static void PlayerTrailStarted(TrailController __instance)
        {
            EtgMultiplayerPlugin mod = Instance;
            if (mod == null || !mod.LocalVitalsReady() || __instance == null || __instance.specRigidbody == null) return;
            Projectile projectile = __instance.specRigidbody.projectile;
            tk2dBaseSprite sprite = PlayerShotSprite(projectile);
            if (projectile == null || projectile.Owner != GameManager.Instance.PrimaryPlayer || sprite == null || sprite.Collection == null
                || mod.ShadowDrawsPlayerShot(GameManager.Instance.PrimaryPlayer, projectile)) return;
            NetworkProjectile description = mod.DescribePlayerShot(projectile);
            if (description != null) mod.localPlayerTrails[__instance] = new PlayerTrailSource {
                projectile = projectile, description = description };
        }

        public static void PlayerChainLightningLinkUpdated(ChainLightningModifier __instance, tk2dTiledSprite ___m_extantLink)
        {
            EtgMultiplayerPlugin mod = Instance;
            if (mod == null || !mod.LocalVitalsReady() || __instance == null) return;
            Projectile projectile = __instance.projectile;
            if (projectile == null || projectile.Owner != GameManager.Instance.PrimaryPlayer
                || mod.ShadowDrawsPlayerShot(GameManager.Instance.PrimaryPlayer, projectile)) return;
            NetworkProjectile description = null;
            mod.CaptureLocalPlayerMesh(projectile, ___m_extantLink, ref description, 33);
        }

        public static void PlayerChainLightningLinkClearing(tk2dTiledSprite ___m_extantLink)
        {
            EtgMultiplayerPlugin mod = Instance;
            if (mod == null || ___m_extantLink == null) return;
            MeshFilter filter = ___m_extantLink.GetComponent<MeshFilter>();
            if (filter != null) mod.ForgetLocalPlayerMesh(filter);
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct MeshFloatBits
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public float Value;
            [System.Runtime.InteropServices.FieldOffset(0)] public uint Bits;
        }

        private static void WriteMeshShort(byte[] packet, int offset, int value)
        {
            packet[offset] = (byte)value;
            packet[offset + 1] = (byte)(value >> 8);
        }

        private static void WriteMeshUInt32(byte[] packet, int offset, uint value)
        {
            packet[offset] = (byte)value;
            packet[offset + 1] = (byte)(value >> 8);
            packet[offset + 2] = (byte)(value >> 16);
            packet[offset + 3] = (byte)(value >> 24);
        }

        private static void WriteMeshSingle(byte[] packet, int offset, float value)
        {
            MeshFloatBits fb = default(MeshFloatBits);
            fb.Value = value;
            WriteMeshUInt32(packet, offset, fb.Bits);
        }

        private static bool IsCompletePlayerMesh(byte[] packet)
        {
            return IsCompletePlayerMeshSlice(new PacketSlice(packet));
        }

        private static bool IsCompletePlayerMeshSlice(PacketSlice packet)
        {
            if (packet.Length < PlayerMeshHeaderSize || packet[7] != ProtocolRevision) return false;
            int count = packet[6], total = packet.ReadUInt16(26), start = packet.ReadUInt16(28);
            return count > 0 && count <= PlayerMeshChunkVertices && count % 4 == 0
                && total > 0 && total <= MaxPlayerMeshVertices && total % 4 == 0
                && start < total && start % PlayerMeshChunkVertices == 0
                && count == Math.Min(PlayerMeshChunkVertices, total - start)
                && packet.Length == PlayerMeshHeaderSize + count * PlayerMeshVertexSize;
        }

        private tk2dBaseSprite ResolvePlayerMeshSprite(PlayerMeshFrame frame)
        {
            Projectile prefab = ResolveProjectilePrefab(frame.shot, null);
            if (prefab == null) return null;
            if (frame.part == 0) return PlayerShotSprite(prefab);
            if (frame.part == 33)
            {
                ChainLightningModifier modifier = prefab.GetComponent<ChainLightningModifier>();
                return modifier != null && modifier.LinkVFXPrefab != null
                    ? modifier.LinkVFXPrefab.GetComponent<tk2dTiledSprite>() : null;
            }
            tk2dBaseSprite[] sprites = prefab.GetComponentsInChildren<tk2dBaseSprite>(true);
            return frame.part <= sprites.Length ? sprites[frame.part - 1] : null;
        }

        private static bool ValidQuadPattern(int pattern)
        {
            if (pattern < 0 || pattern >= 4096) return false;
            int mask = 0;
            for (int i = 0; i < 2; i++)
            {
                int a = (pattern >> (i * 6)) & 3, b = (pattern >> (i * 6 + 2)) & 3, c = (pattern >> (i * 6 + 4)) & 3;
                if (a == b || b == c || a == c) return false;
                mask |= (1 << a) | (1 << b) | (1 << c);
            }
            return mask == 15;
        }

        private static bool ReadQuadPattern(Mesh mesh, out ushort pattern, out int activeVertices)
        {
            pattern = 0;
            activeVertices = 0;
            List<int> indices = playerMeshIndices;
            mesh.GetTriangles(indices, 0);
            if (indices.Count < 6 || indices.Count % 6 != 0) return false;
            int used = indices.Count;
            // Native vertex/index buffers grow independently; only the nonzero quad prefix is drawn.
            while (used >= 6)
            {
                bool empty = true;
                for (int i = used - 6; i < used; i++) if (indices[i] != 0) empty = false;
                if (!empty) break;
                used -= 6;
            }
            if (used == 0) return false;
            activeVertices = used / 6 * 4;
            if (activeVertices > mesh.vertexCount) return false;
            for (int i = 0; i < used; i++)
            {
                int local = indices[i] - i / 6 * 4;
                if (local < 0 || local > 3) return false;
                if (i < 6) pattern |= (ushort)(local << (i * 2));
                else if (local != ((pattern >> (i % 6 * 2)) & 3)) return false;
            }
            return ValidQuadPattern(pattern);
        }

        private void DiscoverLocalPlayerMeshes()
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            foreach (Projectile projectile in StaticReferenceManager.AllProjectiles)
            {
                if (projectile == null || !projectile.gameObject.activeInHierarchy || projectile.Owner != player
                    || ShadowDrawsPlayerShot(player, projectile)) continue;
                bool isBeam = projectile.GetComponent<BeamController>() != null;
                // Cap concurrent 0x79 vertex-mesh beam captures (e.g. Mutation + Gunslinger / Shellegun
                // synergy multi-beam bursts) so 0x79 never starves the frame or network queue.
                if (isBeam && localPlayerMeshes.Count >= 4) continue;
                tk2dBaseSprite body = PlayerShotSprite(projectile);
                bool customBody = isBeam || body is tk2dTiledSprite;
                NetworkProjectile description = null;
                playerMeshSpriteScratch.Clear();
                projectile.GetComponentsInChildren<tk2dBaseSprite>(true, playerMeshSpriteScratch);
                foreach (tk2dBaseSprite sprite in playerMeshSpriteScratch)
                {
                    if ((!customBody && sprite == body) || (!customBody && (body == null || body.Collection == null))) continue;
                    CaptureLocalPlayerMesh(projectile, sprite, ref description);
                }
            }
            scratchTrailSnapshot.Clear();
            foreach (KeyValuePair<TrailController, PlayerTrailSource> entry in localPlayerTrails) scratchTrailSnapshot.Add(entry);
            foreach (KeyValuePair<TrailController, PlayerTrailSource> pair in scratchTrailSnapshot)
            {
                if (pair.Key == null) { localPlayerTrails.Remove(pair.Key); continue; }
                CaptureLocalPlayerMesh(pair.Value.projectile, pair.Key.GetComponent<tk2dBaseSprite>(), ref pair.Value.description);
            }
            playerMeshSpriteScratch.Clear();
        }

        private void CaptureLocalPlayerMesh(Projectile projectile, tk2dBaseSprite sprite, ref NetworkProjectile description, byte part = 0)
        {
            if (sprite == null || !sprite.gameObject.activeInHierarchy || sprite.Collection == null
                || sprite.renderer == null || !sprite.renderer.enabled) return;
            MeshFilter filter = sprite.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null || filter.sharedMesh.vertexCount == 0) return;
            LocalPlayerMesh previous;
            if (localPlayerMeshes.TryGetValue(filter, out previous))
            {
                if (previous.collection == sprite.Collection) return;
                ForgetLocalPlayerMesh(filter);
            }
            ushort pattern;
            int activeVertices;
            if (filter.sharedMesh.vertexCount % 4 != 0 || filter.sharedMesh.subMeshCount != 1
                || !ReadQuadPattern(filter.sharedMesh, out pattern, out activeVertices)
                || activeVertices > MaxPlayerMeshVertices || localPlayerMeshes.Count >= 128) return;
            bool isBeam = projectile != null && projectile.GetComponent<BeamController>() != null;
            tk2dBaseSprite bodySprite = projectile != null ? PlayerShotSprite(projectile) : null;
            if (description == null && bodySprite != null && bodySprite.Collection != null)
                description = DescribePlayerShot(projectile);
            PlayerMeshFrame frame = new PlayerMeshFrame();
            bool useGenericBeam = false;
            if (description == null)
            {
                if (!isBeam) return;
                useGenericBeam = true;
            }
            else
            {
                frame.part = part;
                frame.shot.kind = description.kind; frame.shot.template = description.template;
                frame.shot.module = description.module; frame.shot.variant = description.variant;
                Projectile prefab = ResolveProjectilePrefab(frame.shot, null);
                if (prefab == null)
                {
                    if (!isBeam) return;
                    useGenericBeam = true;
                }
                else
                {
                    tk2dBaseSprite root = PlayerShotSprite(prefab);
                    bool found = part == 33 || (root != null && root.Collection == sprite.Collection);
                    if (!found)
                    {
                        tk2dBaseSprite[] candidates = prefab.GetComponentsInChildren<tk2dBaseSprite>(true);
                        for (int i = 0; i < candidates.Length && i < 32; i++)
                            if (candidates[i].Collection == sprite.Collection)
                            { frame.part = (byte)(i + 1); found = true; break; }
                    }
                    if (!found)
                    {
                        if (!isBeam)
                        {
                            string key = description.template + ":" + sprite.Collection.name;
                            if (unresolvedPlayerMeshes.Count < 30 && unresolvedPlayerMeshes.Add(key))
                                LogBoth("Teammate mesh asset unresolved: " + key);
                            return;
                        }
                        useGenericBeam = true;
                    }
                }
            }
            if (useGenericBeam)
            {
                frame.part = 0;
                frame.shot.kind = CompatBeamMeshWire.GenericBeamKind;
                frame.shot.template = CompatBeamRelayPolicy.ResolveStableWireGunId(
                    pickupWireMap, ResolveLocalBeamGunId(projectile));
                frame.shot.module = 0;
                frame.shot.variant = 0;
            }
            frame.shot.id = ++nextPlayerMeshId;
            if (frame.shot.id == 0) frame.shot.id = ++nextPlayerMeshId;
            localPlayerMeshes[filter] = new LocalPlayerMesh {
                projectile = projectile, sprite = sprite, collection = sprite.Collection, frame = frame };
        }

        private static bool ReadLocalPlayerMesh(MeshFilter filter, LocalPlayerMesh local)
        {
            tk2dBaseSprite sprite = local.sprite;
            if (filter == null || sprite == null || !filter.gameObject.activeInHierarchy || !sprite.renderer.enabled) return false;
            Mesh mesh = filter.sharedMesh;
            if (mesh == null || mesh.vertexCount <= 0
                || mesh.vertexCount % 4 != 0 || mesh.subMeshCount != 1) return false;
            PlayerMeshFrame frame = local.frame;
            int activeVertices;
            if (!ReadQuadPattern(mesh, out frame.pattern, out activeVertices) || activeVertices > MaxPlayerMeshVertices) return false;
            mesh.GetVertices(playerMeshVertices);
            mesh.GetUVs(0, playerMeshUvs);
            mesh.GetColors(playerMeshColors);
            if (playerMeshUvs.Count < activeVertices) return false;
            if (frame.vertices == null || frame.vertices.Length != activeVertices)
            {
                frame.vertices = new Vector3[activeVertices];
                frame.uv = new Vector2[activeVertices];
                frame.colors = new Color32[activeVertices];
            }
            playerMeshVertices.CopyTo(0, frame.vertices, 0, activeVertices);
            playerMeshUvs.CopyTo(0, frame.uv, 0, activeVertices);
            if (playerMeshColors.Count >= activeVertices) playerMeshColors.CopyTo(0, frame.colors, 0, activeVertices);
            else for (int index = 0; index < activeVertices; index++) frame.colors[index] = sprite.color;
            frame.shot.position = filter.transform.position;
            for (int i = 0; i < frame.vertices.Length; i++)
            {
                Vector3 vertex = filter.transform.TransformPoint(frame.vertices[i]) - frame.shot.position;
                if (!IsFinite(vertex.x) || !IsFinite(vertex.y) || !IsFinite(vertex.z)
                    || Mathf.Abs(vertex.x) >= 511f || Mathf.Abs(vertex.y) >= 511f || Mathf.Abs(vertex.z) >= 511f
                    || !IsFinite(frame.uv[i].x) || !IsFinite(frame.uv[i].y)
                    || frame.uv[i].x < 0f || frame.uv[i].x > 1f || frame.uv[i].y < 0f || frame.uv[i].y > 1f) return false;
                frame.vertices[i] = vertex;
            }
            frame.shot.spriteId = (ushort)sprite.spriteId;
            frame.flags = (byte)(1 | (sprite.renderer.sortingLayerName == "Player" ? 2 : 0));
            frame.order = sprite.renderer.sortingOrder;
            frame.layer = (byte)sprite.gameObject.layer;
            Material material = sprite.renderer.sharedMaterial;
            if (material == null || material.shader == null) return false;
            frame.shader = material.shader.name == "tk2d/CutoutVertexColorTintableTilted" ? (byte)1
                : material.shader.name == "Brave/LitTk2dCustomFalloffTintableTiltedCutoutEmissive" ? (byte)2 : (byte)0;
            frame.emission = material.HasProperty("_EmissivePower") ? material.GetFloat("_EmissivePower") : 0f;
            frame.blackBullet = frame.part == 33 && material.HasProperty("_BlackBullet") ? material.GetFloat("_BlackBullet") : 0f;
            frame.emissiveColorPower = frame.part == 33 && material.HasProperty("_EmissiveColorPower")
                ? material.GetFloat("_EmissiveColorPower") : 0f;
            frame.tint = Color.white;
            if (material.HasProperty("_OverrideColor"))
            { frame.flags |= 4; frame.tint = material.GetColor("_OverrideColor"); }
            else if (material.HasProperty("_TintColor"))
            { frame.flags |= 8; frame.tint = material.GetColor("_TintColor"); }
            return true;
        }

        private int ResolveLocalBeamGunId(Projectile projectile)
        {
            if (projectile == null) return -1;
            int sourceId = PlayerShotSourceId(projectile);
            if (sourceId >= 0) return sourceId;
            BeamController beam = projectile.GetComponent<BeamController>();
            if (beam != null && beam.Gun != null) return beam.Gun.PickupObjectId;
            return projectile.PossibleSourceGun != null ? projectile.PossibleSourceGun.PickupObjectId : -1;
        }

        private byte[] BuildPlayerMeshPacket(PlayerMeshFrame frame, int start, int count)
        {
            if (frame.shot.kind == CompatBeamMeshWire.GenericBeamKind)
            {
                CompatBeamMeshHeader header = default(CompatBeamMeshHeader);
                header.Slot = IsClient ? mySlot : (byte)0;
                header.Id = frame.shot.id;
                header.Sequence = frame.shot.sequence;
                header.WireGunId = frame.shot.template;
                header.Kind = CompatBeamMeshWire.GenericBeamKind;
                header.Flags = frame.flags;
                header.Shader = frame.shader;
                header.SpriteId = frame.shot.spriteId;
                header.Pattern = frame.pattern;
                header.PosX = frame.shot.position.x;
                header.PosY = frame.shot.position.y;
                header.PosZ = frame.shot.position.z;
                header.Emission = frame.emission;
                header.TintR = frame.tint.r;
                header.TintG = frame.tint.g;
                header.TintB = frame.tint.b;
                header.TintA = frame.tint.a;
                header.SortingOrder = (short)frame.order;
                header.Layer = frame.layer;
                header.BlackBullet = frame.blackBullet;
                header.EmissiveColorPower = frame.emissiveColorPower;
                for (int i = 0; i < count; i++)
                {
                    int index = start + i;
                    Vector3 v = frame.vertices[index];
                    Vector2 uv = frame.uv[index];
                    Color32 c = frame.colors[index];
                    genericBeamEncodeScratch[i].X = v.x;
                    genericBeamEncodeScratch[i].Y = v.y;
                    genericBeamEncodeScratch[i].Z = v.z;
                    genericBeamEncodeScratch[i].U = uv.x;
                    genericBeamEncodeScratch[i].V = uv.y;
                    genericBeamEncodeScratch[i].R = c.r;
                    genericBeamEncodeScratch[i].G = c.g;
                    genericBeamEncodeScratch[i].B = c.b;
                    genericBeamEncodeScratch[i].A = c.a;
                }
                byte[] genericPacket = new byte[CompatBeamMeshCodec.PacketLength(count)];
                int written;
                return CompatBeamMeshCodec.TryEncodeChunkSlice(Magic, ProtocolRevision, header,
                    genericBeamEncodeScratch, 0, frame.vertices.Length, start, count,
                    MaxPeers, genericPacket, out written) ? genericPacket : null;
            }
            byte[] packet = new byte[PlayerMeshHeaderSize + count * PlayerMeshVertexSize];
            WriteMeshUInt32(packet, 0, Magic);
            packet[4] = MsgPlayerMesh; packet[5] = IsClient ? mySlot : (byte)0;
            packet[6] = (byte)count; packet[7] = ProtocolRevision;
            WriteMeshUInt32(packet, 8, frame.shot.id);
            WriteMeshUInt32(packet, 12, frame.shot.sequence);
            WriteMeshShort(packet, 16, frame.shot.template);
            packet[18] = frame.shot.module; packet[19] = frame.shot.variant;
            packet[20] = frame.shot.kind; packet[21] = frame.part; packet[22] = frame.flags; packet[23] = frame.shader;
            WriteMeshShort(packet, 24, frame.shot.spriteId); WriteMeshShort(packet, 26, frame.vertices.Length);
            WriteMeshShort(packet, 28, start); WriteMeshShort(packet, 30, frame.pattern);
            WriteMeshSingle(packet, 32, frame.shot.position.x);
            WriteMeshSingle(packet, 36, frame.shot.position.y);
            WriteMeshSingle(packet, 40, frame.shot.position.z);
            WriteMeshSingle(packet, 44, frame.emission);
            packet[48] = frame.tint.r; packet[49] = frame.tint.g; packet[50] = frame.tint.b; packet[51] = frame.tint.a;
            WriteMeshShort(packet, 52, frame.order);
            packet[54] = frame.layer;
            WriteMeshSingle(packet, 56, frame.blackBullet);
            WriteMeshSingle(packet, 60, frame.emissiveColorPower);
            for (int i = 0; i < count; i++)
            {
                int offset = PlayerMeshHeaderSize + i * PlayerMeshVertexSize, index = start + i;
                Vector3 vertex = frame.vertices[index];
                WriteMeshShort(packet, offset, Mathf.RoundToInt(vertex.x * 64f));
                WriteMeshShort(packet, offset + 2, Mathf.RoundToInt(vertex.y * 64f));
                WriteMeshShort(packet, offset + 4, Mathf.RoundToInt(vertex.z * 64f));
                WriteMeshShort(packet, offset + 6, Mathf.RoundToInt(frame.uv[index].x * 65535f));
                WriteMeshShort(packet, offset + 8, Mathf.RoundToInt(frame.uv[index].y * 65535f));
                Color32 color = frame.colors[index];
                packet[offset + 10] = color.r; packet[offset + 11] = color.g;
                packet[offset + 12] = color.b; packet[offset + 13] = color.a;
            }
            return packet;
        }

        private static bool SamePlayerMeshAsset(PlayerMeshFrame a, PlayerMeshFrame b)
        {
            return a.shot.template == b.shot.template && a.shot.module == b.shot.module
                && a.shot.variant == b.shot.variant && a.shot.kind == b.shot.kind && a.part == b.part;
        }

        private static bool SameMeshPayload(PlayerMeshFrame stored, PlayerMeshFrame frame, int total)
        {
            return SamePlayerMeshAsset(stored, frame) && stored.vertices.Length == total
                && stored.pattern == frame.pattern && stored.shot.spriteId == frame.shot.spriteId
                && stored.flags == frame.flags && stored.shader == frame.shader
                && stored.shot.position == frame.shot.position && stored.order == frame.order
                && stored.layer == frame.layer && stored.emission == frame.emission
                && stored.blackBullet == frame.blackBullet && stored.emissiveColorPower == frame.emissiveColorPower
                && stored.tint.Equals(frame.tint);
        }

        // Plan 8.4 step 5: one fragment counts once; the same index with
        // different content means the sender is inconsistent about that frame,
        // so the frame is rejected instead of being assembled from mixed data.
        private static bool SameMeshFragment(PlayerMeshFrame frame, byte[] packet, int start, int count)
        {
            for (int i = 0; i < count; i++)
            {
                int offset = PlayerMeshHeaderSize + i * PlayerMeshVertexSize, index = start + i;
                if (BitConverter.ToInt16(packet, offset) != (short)Mathf.RoundToInt(frame.vertices[index].x * 64f)
                    || BitConverter.ToInt16(packet, offset + 2) != (short)Mathf.RoundToInt(frame.vertices[index].y * 64f)
                    || BitConverter.ToInt16(packet, offset + 4) != (short)Mathf.RoundToInt(frame.vertices[index].z * 64f)
                    || BitConverter.ToUInt16(packet, offset + 6) != (ushort)Mathf.RoundToInt(frame.uv[index].x * 65535f)
                    || BitConverter.ToUInt16(packet, offset + 8) != (ushort)Mathf.RoundToInt(frame.uv[index].y * 65535f)
                    || frame.colors[index].r != packet[offset + 10] || frame.colors[index].g != packet[offset + 11]
                    || frame.colors[index].b != packet[offset + 12] || frame.colors[index].a != packet[offset + 13]) return false;
            }
            return true;
        }

        private void ReleaseMeshSlot(ulong key, bool superseded)
        {
            if (superseded)
            {
                PlayerMeshFrame stale;
                if (!supersededPlayerMeshes.TryGetValue(key, out stale)) return;
                supersededPlayerMeshBytes -= stale.pendingBytes;
                supersededPlayerMeshes.Remove(key);
                return;
            }
            PlayerMeshFrame pending;
            if (!pendingPlayerMeshes.TryGetValue(key, out pending)) return;
            pendingPlayerMeshBytes -= pending.pendingBytes;
            pendingPlayerMeshes.Remove(key);
        }

        private sealed class GenericBeamVisualHandle
        {
            public Mesh Mesh;
            public MeshRenderer Renderer;
            public Material Material;
            public Vector3[] Vertices;
            public Vector2[] Uv;
            public Color32[] Colors;
            public Vector3[] Normals;
            public int[] Indices;
        }

        private sealed class UnityGenericBeamRenderSink : ICompatBeamRenderSink
        {
            private readonly EtgMultiplayerPlugin plugin;
            private Shader cachedDefaultSpriteShader;

            public UnityGenericBeamRenderSink(EtgMultiplayerPlugin owner)
            {
                plugin = owner;
            }

            private Shader GetDefaultSpriteShader()
            {
                if (cachedDefaultSpriteShader == null)
                    cachedDefaultSpriteShader = Shader.Find("Sprites/Default");
                return cachedDefaultSpriteShader;
            }

            public object Apply(object existingHandle, CompatBeamMeshFrame frame)
            {
                if (!plugin.CanCreateEnemyDummies() || frame == null || frame.VertexCount <= 0)
                    return existingHandle;
                GenericBeamVisualHandle handle = existingHandle as GenericBeamVisualHandle;
                if (handle == null || handle.Renderer == null)
                {
                    if (handle != null)
                    {
                        if (handle.Mesh != null) UnityEngine.Object.Destroy(handle.Mesh);
                        if (handle.Material != null) UnityEngine.Object.Destroy(handle.Material);
                    }
                    GameObject visual = new GameObject("EtgmGenericBeamMesh_"
                        + frame.Header.Slot + "_" + frame.Header.Id);
                    handle = new GenericBeamVisualHandle();
                    handle.Mesh = new Mesh();
                    handle.Mesh.name = visual.name;
                    handle.Mesh.MarkDynamic();
                    visual.AddComponent<MeshFilter>().sharedMesh = handle.Mesh;
                    handle.Renderer = visual.AddComponent<MeshRenderer>();
                    Shader fallback = GetDefaultSpriteShader();
                    if (fallback != null)
                    {
                        handle.Material = new Material(fallback);
                        handle.Renderer.sharedMaterial = handle.Material;
                    }
                }
                if (handle.Material != null && handle.Renderer != null
                    && handle.Renderer.sharedMaterial != handle.Material)
                    handle.Renderer.sharedMaterial = handle.Material;
                if (handle.Material != null)
                {
                    Shader desired = frame.Header.Shader == 1
                        ? ShaderCache.Acquire("tk2d/CutoutVertexColorTintableTilted")
                        : frame.Header.Shader == 2
                            ? ShaderCache.Acquire("Brave/LitTk2dCustomFalloffTintableTiltedCutoutEmissive")
                            : GetDefaultSpriteShader();
                    if (desired != null && handle.Material.shader != desired)
                        handle.Material.shader = desired;
                    if (handle.Material.HasProperty("_EmissivePower"))
                        handle.Material.SetFloat("_EmissivePower", frame.Header.Emission);
                    Color32 tint = new Color32(frame.Header.TintR, frame.Header.TintG,
                        frame.Header.TintB, frame.Header.TintA);
                    if (handle.Material.HasProperty("_OverrideColor"))
                        handle.Material.SetColor("_OverrideColor",
                            (frame.Header.Flags & CompatBeamMeshWire.FlagOverrideColor) != 0 ? tint : new Color32(0, 0, 0, 0));
                    if (handle.Material.HasProperty("_TintColor"))
                        handle.Material.SetColor("_TintColor",
                            (frame.Header.Flags & CompatBeamMeshWire.FlagTintColor) != 0 ? tint : new Color32(255, 255, 255, 255));
                }

                int count = frame.VertexCount;
                int indexCount = count / 4 * 6;
                if (handle.Vertices == null || handle.Vertices.Length != count)
                {
                    handle.Vertices = new Vector3[count];
                    handle.Uv = new Vector2[count];
                    handle.Colors = new Color32[count];
                    handle.Normals = new Vector3[count];
                    handle.Indices = new int[indexCount];
                    for (int i = 0; i < count; i++) handle.Normals[i] = Vector3.back;
                }
                for (int i = 0; i < count; i++)
                {
                    CompatBeamVertex v = frame.Vertices[i];
                    handle.Vertices[i] = new Vector3(v.X, v.Y, v.Z);
                    handle.Uv[i] = new Vector2(v.U, v.V);
                    handle.Colors[i] = new Color32(v.R, v.G, v.B, v.A);
                }
                ushort pattern = frame.Header.Pattern;
                for (int i = 0; i < indexCount; i++)
                    handle.Indices[i] = i / 6 * 4 + ((pattern >> (i % 6 * 2)) & 3);

                handle.Mesh.Clear();
                handle.Mesh.vertices = handle.Vertices;
                handle.Mesh.uv = handle.Uv;
                handle.Mesh.colors32 = handle.Colors;
                handle.Mesh.normals = handle.Normals;
                handle.Mesh.triangles = handle.Indices;
                handle.Mesh.RecalculateBounds();
                handle.Renderer.transform.position = new Vector3(
                    frame.Header.PosX, frame.Header.PosY, frame.Header.PosZ);
                handle.Renderer.gameObject.layer = frame.Header.Layer;
                handle.Renderer.sortingLayerName =
                    (frame.Header.Flags & CompatBeamMeshWire.FlagPlayerSortingLayer) != 0 ? "Player" : "Default";
                handle.Renderer.sortingOrder = frame.Header.SortingOrder;
                handle.Renderer.enabled = (frame.Header.Flags & CompatBeamMeshWire.FlagVisible) != 0;
                return handle;
            }

            public void Destroy(object existingHandle)
            {
                GenericBeamVisualHandle handle = existingHandle as GenericBeamVisualHandle;
                if (handle == null) return;
                if (handle.Renderer != null) UnityEngine.Object.Destroy(handle.Renderer.gameObject);
                if (handle.Mesh != null) UnityEngine.Object.Destroy(handle.Mesh);
                if (handle.Material != null) UnityEngine.Object.Destroy(handle.Material);
            }
        }

        private CompatBeamMeshReceiver EnsureGenericBeamReceiver()
        {
            if (genericBeamReceiver == null)
                genericBeamReceiver = new CompatBeamMeshReceiver(new UnityGenericBeamRenderSink(this));
            return genericBeamReceiver;
        }

        private bool HandleGenericBeamMesh(byte[] packet, out PlayerShotOwnerLease lease)
        {
            lease = null;
            CompatBeamMeshHeader header;
            int localSlot = IsClient ? mySlot : 0;
            if (!CompatBeamMeshCodec.TryDecodeHeader(packet, packet.Length, Magic, ProtocolRevision,
                MaxPeers, localSlot, pickupWireMap, out header))
                return false;
            if (!TryPlayerShotOwner(header.Slot, IsClient ? myFloor : hostFloorCounter,
                currentEnvelopeBinding, out lease))
                return false;
            int ownerSlot;
            uint beamId;
            bool committed;
            if (!EnsureGenericBeamReceiver().IngestPacket(packet, packet.Length, Magic, ProtocolRevision,
                MaxPeers, localSlot, pickupWireMap, SampleArrivalTime(),
                out ownerSlot, out beamId, out committed))
                return false;
            if (committed) playerMeshFramesReceived++;
            return true;
        }

        private bool HandlePlayerMesh(byte[] packet, out PlayerShotOwnerLease lease)
        {
            lease = null;
            byte packetKind;
            if (CompatBeamMeshCodec.TryPeekPacketKind(packet, out packetKind)
                && packetKind == CompatBeamMeshWire.GenericBeamKind)
                return HandleGenericBeamMesh(packet, out lease);
            if (!IsCompletePlayerMesh(packet)) return false;
            int slot = packet[5], count = packet[6], start = BitConverter.ToUInt16(packet, 28);
            if (slot > MaxPeers || slot == (IsClient ? mySlot : 0)) return false;
            PlayerMeshFrame frame = new PlayerMeshFrame();
            frame.shot.owner = slot; frame.shot.id = BitConverter.ToUInt32(packet, 8);
            frame.shot.sequence = BitConverter.ToUInt32(packet, 12);
            frame.shot.template = BitConverter.ToUInt16(packet, 16); frame.shot.module = packet[18]; frame.shot.variant = packet[19];
            frame.shot.kind = packet[20]; frame.part = packet[21]; frame.flags = packet[22]; frame.shader = packet[23];
            frame.shot.spriteId = BitConverter.ToUInt16(packet, 24);
            int total = BitConverter.ToUInt16(packet, 26);
            frame.pattern = BitConverter.ToUInt16(packet, 30);
            frame.shot.position = new Vector3(BitConverter.ToSingle(packet, 32), BitConverter.ToSingle(packet, 36),
                BitConverter.ToSingle(packet, 40));
            frame.emission = BitConverter.ToSingle(packet, 44);
            frame.tint = new Color32(packet[48], packet[49], packet[50], packet[51]);
            frame.order = BitConverter.ToInt16(packet, 52);
            frame.layer = packet[54];
            frame.blackBullet = BitConverter.ToSingle(packet, 56);
            frame.emissiveColorPower = BitConverter.ToSingle(packet, 60);
            if (frame.shot.id == 0 || frame.shot.sequence == 0 || frame.shot.kind < 1 || frame.shot.kind > 2 || frame.part > 33
                || (frame.flags & ~15) != 0 || frame.shader > 2 || !ValidQuadPattern(frame.pattern)
                || !IsFinite(frame.shot.position.x) || !IsFinite(frame.shot.position.y) || !IsFinite(frame.shot.position.z)
                || frame.shot.position.sqrMagnitude > 1e10f || !IsFinite(frame.emission) || Mathf.Abs(frame.emission) > 50000f
                || !IsFinite(frame.blackBullet) || Mathf.Abs(frame.blackBullet) > 50000f
                || !IsFinite(frame.emissiveColorPower) || Mathf.Abs(frame.emissiveColorPower) > 50000f
                || frame.layer > 31 || packet[55] != 0) return false;
            if (!TryPlayerShotOwner(slot, IsClient ? myFloor : hostFloorCounter,
                currentEnvelopeBinding, out lease)) return false;
            ulong key = PlayerShotKey(slot, frame.shot.id);
            if (endedPlayerMeshes.Contains(key)) return true;
            // Plan 8.4 step 2: a fragment belongs to the in-flight slot that
            // already holds its sequence.  Slots are matched before any
            // freshness decision, so the frame a newer sequence displaced keeps
            // receiving its remaining fragments instead of losing them.
            PlayerMeshFrame pending, superseded, stored = null;
            pendingPlayerMeshes.TryGetValue(key, out pending);
            supersededPlayerMeshes.TryGetValue(key, out superseded);
            bool inSuperseded = false;
            if (pending != null && pending.shot.sequence == frame.shot.sequence) stored = pending;
            else if (superseded != null && superseded.shot.sequence == frame.shot.sequence)
            { stored = superseded; inSuperseded = true; }
            if (stored != null)
            {
                if (!SameMeshPayload(stored, frame, total)) return false;
                frame = stored;
            }
            else
            {
                RemotePlayerMesh rendered;
                bool hasRendered = teammateMeshes.TryGetValue(key, out rendered);
                if (hasRendered && !SamePlayerMeshAsset(rendered.frame, frame)) return true;
                // A frame rejected for conflicting content stays rejected: its
                // remaining fragments must not reopen the same sequence (plan
                // 8.4 step 5, "old fragments do not resurrect").
                uint rejected;
                if (rejectedMeshSequences.TryGetValue(key, out rejected)
                    && unchecked((int)(frame.shot.sequence - rejected)) <= 0) return true;
                // Only a genuinely new sequence opens a slot; the two slots hold
                // the two newest in-flight sequences, and a stranger older than
                // them has no freshness evidence to justify a third (plan 8.4
                // steps 1 and 3).
                uint newest = pending != null ? pending.shot.sequence
                    : superseded != null ? superseded.shot.sequence : 0u;
                if (newest != 0u && unchecked((int)(frame.shot.sequence - newest)) < 0) return true;
                if (pending == null && superseded == null && hasRendered
                    && unchecked((int)(frame.shot.sequence - rendered.frame.shot.sequence)) <= 0) return true;
                if (pendingPlayerMeshes.Count >= 384 || (!hasRendered && teammateMeshes.Count >= 256)) return false;
                int frameBytes = total * PlayerMeshVertexBytes;
                if (pendingPlayerMeshBytes + supersededPlayerMeshBytes + frameBytes > MaxPendingPlayerMeshBytes) return false;
                tk2dBaseSprite source = ResolvePlayerMeshSprite(frame);
                if (source == null || source.Collection == null || frame.shot.spriteId >= source.Collection.spriteDefinitions.Length) return false;
                frame.vertices = new Vector3[total]; frame.uv = new Vector2[total]; frame.colors = new Color32[total];
                frame.received = new bool[(total + PlayerMeshChunkVertices - 1) / PlayerMeshChunkVertices];
                frame.pendingBytes = frameBytes;
                if (pending == null)
                {
                    // A conflicting fragment can release the newest slot while
                    // its predecessor still reassembles; promote it so the
                    // newest in-flight frame is always the pending one.
                    if (superseded != null)
                    {
                        pendingPlayerMeshes[key] = superseded;
                        pendingPlayerMeshBytes += superseded.pendingBytes;
                        supersededPlayerMeshes.Remove(key);
                        supersededPlayerMeshBytes -= superseded.pendingBytes;
                        pending = superseded;
                        superseded = null;
                    }
                }
                else if (superseded != null)
                {
                    // A third newer sequence is bounded by two slots: the oldest
                    // incomplete one is evicted with its exact bytes (plan 8.4
                    // step 3).
                    supersededPlayerMeshes.Remove(key);
                    supersededPlayerMeshBytes -= superseded.pendingBytes;
                    supersededMeshEvictions++;
                }
                if (pending != null)
                {
                    pendingPlayerMeshes.Remove(key);
                    pendingPlayerMeshBytes -= pending.pendingBytes;
                    // The displaced frame keeps its own 250ms window, measured
                    // from its own first fragment (plan 8.4 step 4).
                    supersededPlayerMeshes[key] = pending;
                    supersededPlayerMeshBytes += pending.pendingBytes;
                }
                frame.pendingSince = Time.unscaledTime;
                pendingPlayerMeshes[key] = frame;
                pendingPlayerMeshBytes += frameBytes;
            }
            frame.shot.lastPacket = SampleArrivalTime();
            int chunk = start / PlayerMeshChunkVertices;
            if (frame.received[chunk])
            {
                if (SameMeshFragment(frame, packet, start, count)) return true;
                ReleaseMeshSlot(key, inSuperseded);
                if (rejectedMeshSequences.Count < 256 || rejectedMeshSequences.ContainsKey(key))
                    rejectedMeshSequences[key] = frame.shot.sequence;
                meshConflictRejects++;
                return false;
            }
            for (int i = 0; i < count; i++)
            {
                int offset = PlayerMeshHeaderSize + i * PlayerMeshVertexSize, index = start + i;
                frame.vertices[index] = new Vector3(BitConverter.ToInt16(packet, offset) / 64f,
                    BitConverter.ToInt16(packet, offset + 2) / 64f, BitConverter.ToInt16(packet, offset + 4) / 64f);
                frame.uv[index] = new Vector2(BitConverter.ToUInt16(packet, offset + 6) / 65535f,
                    BitConverter.ToUInt16(packet, offset + 8) / 65535f);
                frame.colors[index] = new Color32(packet[offset + 10], packet[offset + 11], packet[offset + 12], packet[offset + 13]);
            }
            frame.received[chunk] = true;
            frame.chunks++;
            // Incomplete or reordered fragments never replace an already rendered beam.
            if (frame.chunks != frame.received.Length) return true;
            if (inSuperseded)
            {
                supersededPlayerMeshes.Remove(key);
                supersededPlayerMeshBytes -= frame.pendingBytes;
                supersededMeshCompletions++;
            }
            else
            {
                pendingPlayerMeshes.Remove(key);
                pendingPlayerMeshBytes -= frame.pendingBytes;
                // Committing the newest frame ends the race for this key: the
                // displaced frame can never render anymore and must not linger
                // as a ghost with counted bytes (plan 8.4 steps 5 and 7).
                if (superseded != null && superseded != frame)
                {
                    supersededPlayerMeshes.Remove(key);
                    supersededPlayerMeshBytes -= superseded.pendingBytes;
                }
            }
            RemotePlayerMesh remote;
            if (teammateMeshes.TryGetValue(key, out remote)
                && unchecked((int)(frame.shot.sequence - remote.frame.shot.sequence)) <= 0)
            {
                meshStaleCompletions++;
                return true;
            }
            if (remote == null) remote = new RemotePlayerMesh();
            remote.frame = frame;
            teammateMeshes[key] = remote;
            ApplyPlayerMeshVisual(remote);
            playerMeshFramesReceived++;
            return true;
        }

        private void ApplyPlayerMeshVisual(RemotePlayerMesh remote)
        {
            if (!CanCreateEnemyDummies()) return;
            PlayerMeshFrame frame = remote.frame;
            tk2dBaseSprite source = ResolvePlayerMeshSprite(frame);
            if (source == null || frame.shot.spriteId >= source.Collection.spriteDefinitions.Length) return;
            Material sourceMaterial = source.Collection.spriteDefinitions[frame.shot.spriteId].material;
            if (sourceMaterial == null) return;
            if (remote.renderer == null)
            {
                if (remote.mesh != null)
                {
                    UnityEngine.Object.Destroy(remote.mesh);
                    remote.mesh = null;
                }
                GameObject visual = new GameObject("EtgmTeammateMesh_" + frame.shot.owner + "_" + frame.shot.id);
                visual.layer = source.gameObject.layer;
                remote.mesh = new Mesh();
                remote.mesh.name = visual.name;
                remote.mesh.MarkDynamic();
                visual.AddComponent<MeshFilter>().sharedMesh = remote.mesh;
                remote.renderer = visual.AddComponent<MeshRenderer>();
            }
            if (remote.material == null || remote.sourceMaterial != sourceMaterial)
            {
                if (remote.material != null) UnityEngine.Object.Destroy(remote.material);
                remote.material = new Material(sourceMaterial);
                remote.sourceMaterial = sourceMaterial;
                remote.renderer.sharedMaterial = remote.material;
            }
            else if (remote.renderer.sharedMaterial != remote.material)
                remote.renderer.sharedMaterial = remote.material;
            Shader desiredShader = frame.shader == 1 ? ShaderCache.Acquire("tk2d/CutoutVertexColorTintableTilted")
                : frame.shader == 2 ? ShaderCache.Acquire("Brave/LitTk2dCustomFalloffTintableTiltedCutoutEmissive") : sourceMaterial.shader;
            if (desiredShader != null && remote.material.shader != desiredShader)
                remote.material.shader = desiredShader;
            if (remote.material.HasProperty("_EmissivePower")) remote.material.SetFloat("_EmissivePower", frame.emission);
            if (remote.material.HasProperty("_BlackBullet"))
                remote.material.SetFloat("_BlackBullet", frame.part == 33 ? frame.blackBullet : 0f);
            if (remote.material.HasProperty("_EmissiveColorPower"))
                remote.material.SetFloat("_EmissiveColorPower", frame.part == 33 ? frame.emissiveColorPower : 0f);
            if (remote.material.HasProperty("_OverrideColor"))
                remote.material.SetColor("_OverrideColor", (frame.flags & 4) != 0 ? frame.tint : new Color32(0, 0, 0, 0));
            if (remote.material.HasProperty("_TintColor"))
                remote.material.SetColor("_TintColor", (frame.flags & 8) != 0 ? frame.tint : new Color32(255, 255, 255, 255));
            int vertexCount = frame.vertices.Length;
            int indexCount = vertexCount / 4 * 6;
            if (remote.indices == null || remote.indices.Length != indexCount || remote.cachedPattern != frame.pattern)
            {
                if (remote.indices == null || remote.indices.Length != indexCount)
                    remote.indices = new int[indexCount];
                for (int i = 0; i < indexCount; i++)
                    remote.indices[i] = i / 6 * 4 + ((frame.pattern >> (i % 6 * 2)) & 3);
                remote.cachedPattern = frame.pattern;
            }
            if (remote.normals == null || remote.normals.Length != vertexCount)
            {
                remote.normals = new Vector3[vertexCount];
                for (int i = 0; i < vertexCount; i++) remote.normals[i] = Vector3.back;
            }
            remote.mesh.Clear();
            remote.mesh.vertices = frame.vertices; remote.mesh.uv = frame.uv; remote.mesh.colors32 = frame.colors;
            remote.mesh.normals = remote.normals; remote.mesh.triangles = remote.indices;
            remote.mesh.RecalculateBounds();
            remote.renderer.transform.position = frame.shot.position;
            remote.renderer.gameObject.layer = frame.layer;
            remote.renderer.sortingLayerName = (frame.flags & 2) != 0 ? "Player" : source.renderer.sortingLayerName;
            remote.renderer.sortingOrder = frame.order;
            remote.renderer.enabled = (frame.flags & 1) != 0;
        }

        private void RelayPlayerMeshPacket(byte[] packet, PeerHandle source, bool ending)
        {
            Peer peer;
            if (!peers.TryGetValue(source, out peer) || peer.assignedSlot <= 0) return;
            byte[] canonical = (byte[])packet.Clone();
            canonical[5] = (byte)peer.assignedSlot;
            PlayerShotOwnerLease lease;
            if (ending)
            {
                if (!HandlePlayerMeshEnds(canonical, out lease)) return;
            }
            else if (!HandlePlayerMesh(canonical, out lease)) return;
            if (ending)
                for (int i = 0; i < canonical[6]; i++)
                    peer.highestPlayerMeshId = Math.Max(peer.highestPlayerMeshId, BitConverter.ToUInt32(canonical, 8 + i * 4));
            else peer.highestPlayerMeshId = Math.Max(peer.highestPlayerMeshId, BitConverter.ToUInt32(canonical, 8));
            bool hasOtherRecipient = false;
            foreach (Peer recipient in peers.Values)
            {
                if (recipient != peer && recipient.assignedSlot > 0) { hasOtherRecipient = true; break; }
            }
            if (!hasOtherRecipient) return;
            byte[] wrapped = EnvelopeCodec.RentForSend(canonical, canonical.Length, WireProtocol.ScopeFloor,
                (ushort)lease.floor, lease.epoch, lease.session, lease.binding);
            try
            {
                foreach (Peer recipient in peers.Values)
                    if (recipient != peer && recipient.assignedSlot > 0) SendTo(wrapped, recipient.handle);
            }
            finally { EnvelopeCodec.ReturnAfterSend(wrapped); }
        }

        private void ForgetLocalPlayerMesh(MeshFilter filter)
        {
            // #304 P2 F1: counted before the TryGetValue early return. P2 keeps no per-MeshFilter
            // state of its own; the MeshFilter cache cleared here is localPlayerMeshes itself.
            if (perfP2Patched) PerfP2MeshForgets++;
            LocalPlayerMesh local;
            if (!localPlayerMeshes.TryGetValue(filter, out local)) return;
            pendingPlayerMeshEnds[local.frame.shot.id] = Time.unscaledTime + 1f;
            localPlayerMeshes.Remove(filter);
        }

        private void ForgetReusedPlayerMeshes(Projectile projectile)
        {
            // #304 P2 F1: the trail-sprite memo must be invalidated before ANY early return, so a
            // pooled projectile that owns no registered local mesh still cannot keep a stale memo
            // (counter: PerfP2ReuseInvalidations in PerfP2Receipt).
            if (perfP2Patched) PerfP2ForgetTrailSprites(projectile);
            if (localPlayerMeshes.Count == 0) return;
            scratchMeshSnapshot.Clear();
            foreach (KeyValuePair<MeshFilter, LocalPlayerMesh> entry in localPlayerMeshes) scratchMeshSnapshot.Add(entry);
            foreach (KeyValuePair<MeshFilter, LocalPlayerMesh> pair in scratchMeshSnapshot)
                if (pair.Value.projectile == projectile) ForgetLocalPlayerMesh(pair.Key);
        }

        private bool HandlePlayerMeshEnds(byte[] packet, out PlayerShotOwnerLease lease)
        {
            lease = null;
            int slot = packet[5];
            if (slot > MaxPeers || slot == (IsClient ? mySlot : 0)) return false;
            if (!TryPlayerShotOwner(slot, IsClient ? myFloor : hostFloorCounter,
                currentEnvelopeBinding, out lease)) return false;
            for (int i = 0; i < packet[6]; i++)
            {
                uint id = BitConverter.ToUInt32(packet, 8 + i * 4);
                if (id == 0) continue;
                ulong key = PlayerShotKey(slot, id);
                endedPlayerMeshes.Add(key);
                // Plan 8.4 step 6: an ending releases both in-flight slots and
                // the rendered mesh, so no late fragment can keep counting
                // bytes or resurrect the beam.
                PlayerMeshFrame pendingFrame, supersededFrame;
                if (pendingPlayerMeshes.TryGetValue(key, out pendingFrame))
                {
                    pendingPlayerMeshBytes -= pendingFrame.pendingBytes;
                    pendingPlayerMeshes.Remove(key);
                }
                if (supersededPlayerMeshes.TryGetValue(key, out supersededFrame))
                {
                    supersededPlayerMeshBytes -= supersededFrame.pendingBytes;
                    supersededPlayerMeshes.Remove(key);
                }
                DestroyPlayerMesh(key);
                if (genericBeamReceiver != null) genericBeamReceiver.EndBeam(slot, id);
            }
            return true;
        }

        private void RetirePlayerMeshes(int slot)
        {
            if (genericBeamReceiver != null) genericBeamReceiver.RetireSlot(slot);
            foreach (ulong key in new List<ulong>(pendingPlayerMeshes.Keys))
                if ((int)(key >> 32) == slot) ReleaseMeshSlot(key, false);
            foreach (ulong key in new List<ulong>(supersededPlayerMeshes.Keys))
                if ((int)(key >> 32) == slot) ReleaseMeshSlot(key, true);
            foreach (ulong key in new List<ulong>(rejectedMeshSequences.Keys))
                if ((int)(key >> 32) == slot) rejectedMeshSequences.Remove(key);
            endedPlayerMeshes.RemoveWhere(delegate(ulong key) { return (int)(key >> 32) == slot; });
            List<KeyValuePair<ulong, RemotePlayerMesh>> retiring =
                new List<KeyValuePair<ulong, RemotePlayerMesh>>(teammateMeshes);
            foreach (KeyValuePair<ulong, RemotePlayerMesh> pair in retiring)
                if ((int)(pair.Key >> 32) == slot) teammateMeshes.Remove(pair.Key);
            foreach (KeyValuePair<ulong, RemotePlayerMesh> pair in retiring)
                if ((int)(pair.Key >> 32) == slot) DestroyPlayerMeshVisual(pair.Value);
        }

        private void DestroyPlayerMesh(ulong key)
        {
            RemotePlayerMesh remote;
            if (!teammateMeshes.TryGetValue(key, out remote)) return;
            teammateMeshes.Remove(key);
            DestroyPlayerMeshVisual(remote);
        }

        private static void DestroyPlayerMeshVisual(RemotePlayerMesh remote)
        {
            if (remote.renderer != null) UnityEngine.Object.Destroy(remote.renderer.gameObject);
            if (remote.mesh != null) UnityEngine.Object.Destroy(remote.mesh);
            if (remote.material != null) UnityEngine.Object.Destroy(remote.material);
        }

        // R6-P08: a signature over exactly the bytes BuildPlayerMeshPacket writes,
        // so "unchanged" means the receiver would rebuild a bit-identical mesh.  The
        // values are quantized the same way the packet builder quantizes them
        // (1/64 world units, uv in 1/65535), which keeps the fold cheap: a mesh that
        // did not move, did not resize and did not change its sprite is skipped.
        private static long MeshWireSignature(PlayerMeshFrame frame)
        {
            unchecked
            {
                long hash = 1469598103934665603L;
                hash = (hash ^ frame.shot.id) * 1099511628211L;
                hash = (hash ^ frame.shot.template) * 1099511628211L;
                hash = (hash ^ frame.shot.module) * 1099511628211L;
                hash = (hash ^ frame.shot.variant) * 1099511628211L;
                hash = (hash ^ frame.shot.kind) * 1099511628211L;
                hash = (hash ^ frame.part) * 1099511628211L;
                hash = (hash ^ frame.flags) * 1099511628211L;
                hash = (hash ^ frame.shader) * 1099511628211L;
                hash = (hash ^ frame.shot.spriteId) * 1099511628211L;
                hash = (hash ^ frame.vertices.Length) * 1099511628211L;
                hash = (hash ^ frame.pattern) * 1099511628211L;
                hash = (hash ^ (short)frame.order) * 1099511628211L;
                hash = (hash ^ frame.layer) * 1099511628211L;
                hash = (hash ^ frame.shot.position.x.GetHashCode()) * 1099511628211L;
                hash = (hash ^ frame.shot.position.y.GetHashCode()) * 1099511628211L;
                hash = (hash ^ frame.shot.position.z.GetHashCode()) * 1099511628211L;
                hash = (hash ^ frame.emission.GetHashCode()) * 1099511628211L;
                hash = (hash ^ frame.blackBullet.GetHashCode()) * 1099511628211L;
                hash = (hash ^ frame.emissiveColorPower.GetHashCode()) * 1099511628211L;
                hash = (hash ^ frame.tint.r) * 1099511628211L;
                hash = (hash ^ frame.tint.g) * 1099511628211L;
                hash = (hash ^ frame.tint.b) * 1099511628211L;
                hash = (hash ^ frame.tint.a) * 1099511628211L;
                for (int i = 0; i < frame.vertices.Length; i++)
                {
                    Vector3 vertex = frame.vertices[i];
                    hash = (hash ^ (short)Mathf.RoundToInt(vertex.x * 64f)) * 1099511628211L;
                    hash = (hash ^ (short)Mathf.RoundToInt(vertex.y * 64f)) * 1099511628211L;
                    hash = (hash ^ (short)Mathf.RoundToInt(vertex.z * 64f)) * 1099511628211L;
                    Vector2 uv = frame.uv[i];
                    hash = (hash ^ (ushort)Mathf.RoundToInt(uv.x * 65535f)) * 1099511628211L;
                    hash = (hash ^ (ushort)Mathf.RoundToInt(uv.y * 65535f)) * 1099511628211L;
                    Color32 color = frame.colors[i];
                    hash = (hash ^ color.r) * 1099511628211L;
                    hash = (hash ^ color.g) * 1099511628211L;
                    hash = (hash ^ color.b) * 1099511628211L;
                    hash = (hash ^ color.a) * 1099511628211L;
                }
                return hash;
            }
        }

        // R6-P08: one mesh's turn inside the tick's byte budget.  A frame that is
        // already queued is resumed (never rebuilt half-way through), a frame whose
        // wire bytes would not change is skipped until its 250ms refresh is due, and
        // a frame that changed while an older one was still queued replaces it - the
        // newer state is what the receivers must end up with, and the abandoned chunks expire in their
        // 250ms reassembly window without ever completing a sequence.
        private void ServiceLocalPlayerMesh(LocalPlayerMesh local, uint sequence, ref int budget)
        {
            PlayerMeshFrame frame = local.frame;
            long signature = MeshWireSignature(frame);
            if (local.sendQueue.Count == 0)
            {
                if (local.hasSignature && local.signature == signature
                    && Time.unscaledTime - local.lastFullSendAttemptAt < 0.35f)
                {
                    meshSkippedUnchanged++;
                    local.dirty = false;
                    return;
                }
                if (!local.dirty)
                {
                    local.dirty = true;
                    local.dirtySince = Time.unscaledTime;
                }
                if (budget <= 0 || meshFramesStartedThisTick >= MeshSendFramesPerTick)
                {
                    // No start budget left this tick: the frame waits for the next
                    // tick's turn (the round-robin cursor keeps the wait fair).  The
                    // wait itself is reported by meshDirtyLatencyMsMax - the time from
                    // the state first differing to the frame committing - which is the
                    // only freshness number that cannot be confused with "time since
                    // the mesh last sent anything".
                    meshBudgetDeferrals++;
                    return;
                }
                int chunks = (frame.vertices.Length + PlayerMeshChunkVertices - 1) / PlayerMeshChunkVertices;
                if (meshQueuedSendBytes + chunks * (PlayerMeshHeaderSize + PlayerMeshChunkVertices * PlayerMeshVertexSize)
                    > MaxQueuedMeshSendBytes)
                {
                    meshWindowRejects++;
                    return;
                }
                frame.shot.sequence = sequence;
                local.sendQueue.Clear();
                local.sentChunks = 0;
                local.queuedBytes = 0;
                for (int start = 0; start < frame.vertices.Length; start += PlayerMeshChunkVertices)
                {
                    byte[] packet = BuildPlayerMeshPacket(frame, start,
                        Math.Min(PlayerMeshChunkVertices, frame.vertices.Length - start));
                    if (packet == null)
                    {
                        local.sendQueue.Clear();
                        local.queuedBytes = 0;
                        return;
                    }
                    local.sendQueue.Add(packet);
                    local.queuedBytes += packet.Length;
                }
                meshQueuedSendBytes += local.queuedBytes;
                meshQueuedFrames++;
                if (local.queuedBytes > meshFrameBytesMax) meshFrameBytesMax = local.queuedBytes;
                meshTickBytes += local.queuedBytes;
                local.queuedAt = Time.unscaledTime;
                budget -= local.queuedBytes;
                meshFramesStartedThisTick++;
                local.signature = signature;
                local.hasSignature = true;
            }
            else
            {
                // The native state moved on while this frame was still queueing: keep
                // the state the receivers will get correct by restarting with the
                // newer frame, and count the supersede.
                if (local.hasSignature && local.signature != signature)
                {
                    meshQueuedSendBytes -= local.queuedBytes;
                    local.sendQueue.Clear();
                    local.sentChunks = 0;
                    local.queuedBytes = 0;
                    meshSupersededFrames++;
                    ServiceLocalPlayerMesh(local, sequence, ref budget);
                    return;
                }
            }
            // Atomic frame: all chunks and the frame's budget reservation already exist here.
            IReadySendBatch batch = IsClient && local.sendQueue.Count - local.sentChunks > 1
                ? activeTransport as IReadySendBatch : null;
            int ready = 0;
            while (local.sentChunks < local.sendQueue.Count)
            {
                byte[] packet = local.sendQueue[local.sentChunks];
                if (batch != null)
                {
                    byte[] wrapped = WrapWorldPacket(packet);
                    if (wrapped == null) worldPacketsDroppedNoSession++;
                    else
                    {
                        TransportSendPolicy policy;
                        if (!RejectSendTo(wrapped, manualPeer, out policy).HasValue)
                            meshChunkSends[ready++] = new SteamSocketSend { Peer = manualPeer,
                                Policy = policy, Buffer = wrapped, Count = wrapped.Length };
                    }
                }
                else if (IsClient) SendWorldPacket(packet, manualPeer); else BroadcastWorldPacket(packet);
                // Producer counters count chunks offered, not SDK admissions, just as for the single path.
                playerMeshBytesSent += packet.Length * (IsClient ? 1 : CountAssigned());
                meshChunksSent++;
                local.sentChunks++;
            }
            if (ready > 0) SubmitReadySends(batch, meshChunkSends, ready, true);
            local.lastFullSendAttemptAt = Time.unscaledTime;
            meshQueuedSendBytes -= local.queuedBytes;
            local.sendQueue.Clear();
            local.sentChunks = 0;
            local.queuedBytes = 0;
            if (local.dirty)
            {
                long dirtyMs = (long)((Time.unscaledTime - local.dirtySince) * 1000f);
                if (dirtyMs > meshDirtyLatencyMsMax) meshDirtyLatencyMsMax = dirtyMs;
                local.dirty = false;
            }
            float sendMs = (Time.unscaledTime - local.queuedAt) * 1000f;
            if (sendMs > meshFrameSendMsMax) meshFrameSendMsMax = (long)sendMs;
            if (Time.unscaledTime - local.queuedAt > PendingMeshReassemblySeconds) meshFramesOverWindow++;
        }

        private void TickPlayerMeshes(float dt)
        {
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                PlayerShotOwnerLease lease;
                if (playerShotOwners.TryGetValue(slot, out lease) && !PlayerShotOwnerCurrent(lease))
                    RetirePlayerShotOwner(slot, lease);
            }
            if (!sessionStarted || !CanCreateEnemyDummies()) return;
            playerMeshTimer -= dt;
            if (playerMeshTimer <= 0f)
            {
                playerMeshTimer = localPlayerMeshes.Count > 2 ? 0.12f : 0.08f;
                if (LocalVitalsReady()) DiscoverLocalPlayerMeshes();
                uint sequence = ++playerMeshSequence;
                if (sequence == 0) sequence = ++playerMeshSequence;
                scratchMeshSnapshot.Clear();
                foreach (KeyValuePair<MeshFilter, LocalPlayerMesh> entry in localPlayerMeshes) scratchMeshSnapshot.Add(entry);
                // R6-P08: the tick's mesh work is a bounded service pass over the
                // meshes' send queues, starting where the previous tick stopped so a
                // mesh-heavy frame cannot starve the tail of the list.
                int budget = MeshSendBytesPerTick;
                meshFramesStartedThisTick = 0;
                meshTickBytes = 0;
                int meshCount = scratchMeshSnapshot.Count;
                if (meshCount > 0)
                {
                    int start = meshServiceCursor % meshCount;
                    int inspected = 0;
                    for (; inspected < meshCount && budget > 0 && meshFramesStartedThisTick < MeshSendFramesPerTick; inspected++)
                    {
                        KeyValuePair<MeshFilter, LocalPlayerMesh> pair = scratchMeshSnapshot[(start + inspected) % meshCount];
                        // A stale mesh is dropped, but the tick's service pass keeps
                        // going: the snapshot is a copy, so the removal cannot
                        // invalidate it, and one disappearing mesh must not stop the
                        // others' delivery for the whole tick.
                        if (!ReadLocalPlayerMesh(pair.Key, pair.Value)) { ForgetLocalPlayerMesh(pair.Key); continue; }
                        ServiceLocalPlayerMesh(pair.Value, sequence, ref budget);
                    }
                    meshServiceCursor = start + inspected;
                    if (meshTickBytes > meshTickBytesMax) meshTickBytesMax = meshTickBytes;
                    if (meshFramesStartedThisTick > meshTickFramesMax) meshTickFramesMax = meshFramesStartedThisTick;
                }
                scratchMeshEndIds.Clear();
                List<uint> ends = scratchMeshEndIds;
                scratchMeshEndSnapshot.Clear();
                foreach (KeyValuePair<uint, float> entry in pendingPlayerMeshEnds) scratchMeshEndSnapshot.Add(entry);
                foreach (KeyValuePair<uint, float> pair in scratchMeshEndSnapshot)
                    if (Time.unscaledTime > pair.Value) pendingPlayerMeshEnds.Remove(pair.Key);
                    else if (ends.Count < 240) ends.Add(pair.Key);
                if (ends.Count > 0)
                {
                    byte[] packet = new byte[8 + ends.Count * 4];
                    WriteMeshUInt32(packet, 0, Magic);
                    packet[4] = MsgPlayerMeshEnds; packet[5] = IsClient ? mySlot : (byte)0;
                    packet[6] = (byte)ends.Count; packet[7] = ProtocolRevision;
                    for (int i = 0; i < ends.Count; i++) WriteMeshUInt32(packet, 8 + i * 4, ends[i]);
                    if (IsClient) SendWorldPacket(packet, manualPeer); else BroadcastWorldPacket(packet);
                }
            }
            scratchPendingMeshSnapshot.Clear();
            foreach (KeyValuePair<ulong, PlayerMeshFrame> entry in pendingPlayerMeshes) scratchPendingMeshSnapshot.Add(entry);
            foreach (KeyValuePair<ulong, PlayerMeshFrame> pair in scratchPendingMeshSnapshot)
                if (Time.unscaledTime - pair.Value.pendingSince > PendingMeshReassemblySeconds)
                {
                    // 250ms from the first fragment (plan 6.6), not refreshed by
                    // later fragments.
                    pendingPlayerMeshBytes -= pair.Value.pendingBytes;
                    pendingPlayerMeshes.Remove(pair.Key);
                }
            scratchSupersededMeshSnapshot.Clear();
            foreach (KeyValuePair<ulong, PlayerMeshFrame> entry in supersededPlayerMeshes) scratchSupersededMeshSnapshot.Add(entry);
            foreach (KeyValuePair<ulong, PlayerMeshFrame> pair in scratchSupersededMeshSnapshot)
                if (Time.unscaledTime - pair.Value.pendingSince > PendingMeshReassemblySeconds)
                {
                    supersededPlayerMeshBytes -= pair.Value.pendingBytes;
                    supersededPlayerMeshes.Remove(pair.Key);
                }
            scratchTeammateMeshSnapshot.Clear();
            foreach (KeyValuePair<ulong, RemotePlayerMesh> entry in teammateMeshes) scratchTeammateMeshSnapshot.Add(entry);
            foreach (KeyValuePair<ulong, RemotePlayerMesh> pair in scratchTeammateMeshSnapshot)
                if (Time.unscaledTime - pair.Value.frame.shot.lastPacket > 1.25f) DestroyPlayerMesh(pair.Key);
                else if (pair.Value.renderer == null) ApplyPlayerMeshVisual(pair.Value);
            if (genericBeamReceiver != null) genericBeamReceiver.Tick(Time.unscaledTime);
        }

        private void ClearPlayerMeshState()
        {
            if (genericBeamReceiver != null) genericBeamReceiver.Clear();
            foreach (ulong key in new List<ulong>(teammateMeshes.Keys)) DestroyPlayerMesh(key);
            // Drain the local queues before the map is cleared: the reset used to run
            // after localPlayerMeshes.Clear(), so it never touched a single mesh.
            foreach (LocalPlayerMesh local in localPlayerMeshes.Values)
            {
                local.sendQueue.Clear();
                local.sentChunks = 0;
                local.queuedBytes = 0;
                local.hasSignature = false;
            }
            localPlayerMeshes.Clear();
            localPlayerTrails.Clear();
            firedShotSources.Clear();
            pendingPlayerMeshes.Clear();
            pendingPlayerMeshBytes = 0;
            supersededPlayerMeshes.Clear();
            supersededPlayerMeshBytes = 0;
            rejectedMeshSequences.Clear();
            pendingPlayerMeshEnds.Clear();
            endedPlayerMeshes.Clear();
            meshQueuedSendBytes = 0;
            meshServiceCursor = 0;
            playerMeshTimer = 0f;
        }
    }
}
