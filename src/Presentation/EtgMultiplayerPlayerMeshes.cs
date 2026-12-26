using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Keep the renderer and pooled mesh records private. The emitter chooses a snapshot
        // index; the adapter borrows that frame synchronously and never retains its arrays.
        internal int RemoteDispersalMeshCount { get { return scratchTeammateMeshSnapshot.Count; } }

        internal bool CanEmitRemoteDispersal()
        {
            return CanCreateEnemyDummies();
        }

        internal Projectile ResolveRemoteDispersalProjectile(CompatBeamMeshFrame frame)
        {
            return ResolveGenericBeamProjectileForDispersal(frame);
        }

        internal bool TryEmitStandardDispersal(RemoteDispersalParticleEmitter emitter, int index, int count, bool trailsOnly)
        {
            RemotePlayerMesh remote = scratchTeammateMeshSnapshot[index].Value;
            if (remote == null || remote.frame == null || remote.renderer == null)
                return false;
            PlayerMeshFrame frame = remote.frame;
            if (frame.vertices == null || frame.vertexCount < 4) return false;
            if (!remote.renderer.enabled)
            {
                if (remote.trailParticles == null || remote.uploadedGeneration != remote.generation
                    || remote.trailEmitted >= remote.trailLimit) return false;
                int sparks = Math.Min(count, remote.trailLimit - remote.trailEmitted);
                if (!emitter.EmitTrail(remote.trailParticles, frame.shot.position, frame.vertices, frame.vertexCount, sparks))
                    return false;
                remote.trailEmitted += sparks;
                return true;
            }
            if (trailsOnly) return false;
            bool electric = frame.part == 33;
            GameObject electricPrefab = electric ? ResolveDefaultElectricDispersalPrefab() : null;
            if (!electric && frame.sourcePrefab == null) frame.sourcePrefab = ResolveProjectilePrefab(frame.shot, null);
            RemoteDispersalParticleEmitter.CachedSystemInfo info;
            float minCoh, maxCoh;
            if (!emitter.TryPrepareStandard(frame.sourcePrefab, electricPrefab, electric, out info, out minCoh, out maxCoh))
                return false;
            emitter.EmitAlongVector3Quads(info, frame.shot.position, frame.vertices, frame.vertexCount,
                minCoh, maxCoh, count);
            return true;
        }

        private const byte MsgPlayerMesh = 0x79;
        private const byte MsgPlayerMeshEnds = 0x7A;
        private const int PlayerMeshHeaderSize = CompatBeamMeshWire.HeaderSize;
        private const int PlayerMeshVertexSize = CompatBeamMeshWire.VertexSize;
        private const int PlayerMeshChunkVertices = CompatBeamMeshWire.ChunkVertices;
        private const int MaxPlayerMeshVertices = CompatBeamMeshWire.MaxVertices;
        private readonly SteamSocketSend[] meshChunkSends = new SteamSocketSend[
            (MaxPlayerMeshVertices + PlayerMeshChunkVertices - 1) / PlayerMeshChunkVertices];
        // SubmitReadySends borrows all buffers through the synchronous batch and its retries.
        // Every full chunk needs its own slot. Only the last chunk can be short.
        private readonly byte[][] meshChunkEnvelopes = CreateMeshChunkEnvelopes();

        private static byte[][] CreateMeshChunkEnvelopes()
        {
            int full = CompatBeamMeshWire.MaxChunks;
            byte[][] buffers = new byte[full + PlayerMeshChunkVertices / 4 - 1][];
            for (int i = 0; i < buffers.Length; i++)
            {
                int count = i < full ? PlayerMeshChunkVertices : 4 * (i - full + 1);
                buffers[i] = new byte[WireProtocol.EnvelopeSize + PlayerMeshHeaderSize + count * PlayerMeshVertexSize];
            }
            return buffers;
        }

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
        // Soft throughput target, not a gate: short quads can share a tick with
        // enough children to finish a rotation before expiry.
        private const int MeshSendFramesPerTick = 8;
        private long meshFramesStartedThisTick;
        private const int MaxQueuedMeshSendBytes = 4 * 1024 * 1024;
        private long meshQueuedSendBytes;
        private int meshTier0Cursor, meshTier1Cursor, meshEndCursor;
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
        private readonly LocalPlayerMesh.Registry localPlayerMeshes = new LocalPlayerMesh.Registry();
        private readonly PlayerTrailSource.Registry localPlayerTrails = new PlayerTrailSource.Registry();
        private readonly Dictionary<ulong, PlayerMeshFrame> pendingPlayerMeshes = new Dictionary<ulong, PlayerMeshFrame>();
        private readonly Dictionary<ulong, RemotePlayerMesh> teammateMeshes = new Dictionary<ulong, RemotePlayerMesh>();
        private readonly Dictionary<uint, float> pendingPlayerMeshEnds = new Dictionary<uint, float>();
        private readonly HashSet<ulong> unresolvedPlayerMeshes = new HashSet<ulong>();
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
        private readonly CompatBeamVertex[] straightQuad = new CompatBeamVertex[4];
        private const byte PlayerMeshFlagPrimaryBeam = 16;
        // Shared across wire kinds. An end can precede even the first generic receiver.
        private readonly HashSet<ulong> endedPlayerMeshes = new HashSet<ulong>();
        private CompatBeamMeshReceiver genericBeamReceiver;
        private sealed class PlayerMeshIdCursorCore
        {
            private uint nextPlayerMeshId;
            internal bool NonWrapping;

            internal uint CurrentId { get { return nextPlayerMeshId; } }

            internal uint AllocateMeshId()
            {
                unchecked
                {
                    if (NonWrapping && nextPlayerMeshId == uint.MaxValue) return 0;
                    if (++nextPlayerMeshId == 0) ++nextPlayerMeshId;
                    return nextPlayerMeshId;
                }
            }

            // The staged maximum is published only after the recovery snapshot is revalidated.
            internal void PublishRecoveredId(uint recoveredId)
            {
                if (!NonWrapping || recoveredId >= nextPlayerMeshId) nextPlayerMeshId = recoveredId;
            }
        }

        private readonly PlayerMeshIdCursorCore playerMeshIdCursor = new PlayerMeshIdCursorCore();
        private uint nextPlayerMeshId { get { return playerMeshIdCursor.CurrentId; } }
        private uint playerMeshSequence;
        private float playerMeshTimer;
        private long playerMeshFramesReceived, playerMeshBytesSent;
        private static readonly List<int> playerMeshIndices = new List<int>();
        private static readonly List<Vector3> playerMeshVertices = new List<Vector3>();
        private static readonly List<Vector2> playerMeshUvs = new List<Vector2>();
        private static readonly List<Color32> playerMeshColors = new List<Color32>();

        // Batch 2 (#12/#10/#5): event-driven local beam registry, 0-GC pools, shared material pool,
        // unified dirty-token queue, L1-L4 generic atlas resolver, and remote dispersal emitter.
        private const int MaxLiveBeamChildren = 32;
        // Capture may inspect a prefab using playerMeshSpriteScratch; keep the live list independent.
        private readonly List<tk2dBaseSprite> liveBeamSprites = new List<tk2dBaseSprite>(MaxLiveBeamChildren + 1);
        private readonly Stack<LocalPlayerMesh> recycledBeamMeshes = new Stack<LocalPlayerMesh>(MaxLiveBeamChildren);
        private sealed class TrackedLocalBeam
        {
            public BeamController beam;
            public Projectile projectile;
            public tk2dBaseSprite bodySprite;
            public bool resolvedOnce;
            public NetworkProjectile cachedDesc;
            public bool gunIdResolved;
            public int cachedGunId = -1;
            public bool isSubBeam;
            public bool reflected;

            // Bind once but read the current flag on every send, even after pooling.
            public static Func<BasicBeamController, bool> ChargeGetter()
            {
                FieldInfo field = AccessTools.Field(typeof(BasicBeamController), "usesChargeDelay");
                if (field == null || field.IsStatic || field.FieldType != typeof(bool)) return null;
                try
                {
                    var beam = System.Linq.Expressions.Expression.Parameter(typeof(BasicBeamController), "beam");
                    return System.Linq.Expressions.Expression.Lambda<Func<BasicBeamController, bool>>(
                        System.Linq.Expressions.Expression.Field(beam, field), beam).Compile();
                }
                catch (Exception) { return null; } // No dynamic code: use ordinary quads.
            }
        }

        private struct PlayerMeshHeaderLite
        {
            public int slot, count, start, total, order;
            public uint id, sequence;
            public ushort template, spriteId, pattern;
            public byte module, variant, kind, part, flags, shader, layer;
            public Vector3 position;
            public float emission, blackBullet, emissiveColorPower;
            public Color32 tint;
        }

        private struct DirtyMeshToken
        {
            public ulong Key;
            public uint Generation;
            public bool IsGeneric;
        }

        private struct BeamMaterialKey : IEquatable<BeamMaterialKey>
        {
            public int SourceMatInstanceId;
            public byte ShaderId;
            public bool BrightnessClamp;

            public bool Equals(BeamMaterialKey other)
            {
                return SourceMatInstanceId == other.SourceMatInstanceId
                    && ShaderId == other.ShaderId
                    && BrightnessClamp == other.BrightnessClamp;
            }

            public override bool Equals(object obj)
            {
                return obj is BeamMaterialKey && Equals((BeamMaterialKey)obj);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int h = SourceMatInstanceId;
                    h = h * 31 + ShaderId;
                    h = h * 31 + (BrightnessClamp ? 1 : 0);
                    return h;
                }
            }
        }

        private struct GenericBeamAtlasEntry
        {
            public struct Miss
            {
                public ulong Key;
                public float RetryAt;
                public float MinU, MaxU, MinV, MaxV;
            }

            public sealed class Cache : Dictionary<ulong, GenericBeamAtlasEntry>
            {
                public readonly Miss[] misses = new Miss[64];
                public readonly List<FireSubBeamSynergyProcessor> subBeams = new List<FireSubBeamSynergyProcessor>();

                public Cache() : base(64) { }

                public new void Clear()
                {
                    base.Clear();
                    Array.Clear(misses, 0, misses.Length);
                    subBeams.Clear();
                }
            }

            public tk2dBaseSprite SourceSprite;
            public tk2dSpriteCollectionData Collection;
            public Material SourceMaterial;
            public Projectile SourcePrefab;
        }

        private const float PersistentBeamMeshStaleSeconds = 1.25f;
        private const float TransientNonBeamMeshStaleSeconds = 0.55f;
        private const float MeshExpirySweepIntervalSeconds = 0.10f;
        private const float LocalBeamDiffCheckIntervalSeconds = 0.50f;
        private const double MeshSendHardBudgetMs = 1.0;
        private const double MeshReceiveDirtyHardBudgetMs = 1.5;
        private const int MaxPooledPacketBuffersPerSize = 32;
        private const int MaxPooledMeshFrames = 64;
        private const int MaxPooledRemoteVisuals = 32;

        private static readonly FieldInfo LocalBasicBeamSpriteField =
            AccessTools.Field(typeof(BasicBeamController), "m_beamSprite");
        private static readonly FieldInfo LocalRaidenBeamSpriteField =
            AccessTools.Field(typeof(RaidenBeamController), "m_sprite");
        private static readonly FieldInfo LocalReverseBeamSpriteField =
            AccessTools.Field(typeof(ReverseBeamController), "m_sprite");
        private static readonly FieldInfo ModifyProjChainLinkVfxField =
            AccessTools.Field(typeof(ModifyProjectileSynergyProcessor), "ChainLinkVFX");

        private static int propEmissivePower = -1;
        private static int propBlackBullet = -1;
        private static int propEmissiveColorPower = -1;
        private static int propOverrideColor = -1;
        private static int propTintColor = -1;
        private static int propMainTex = -1;
        private static bool meshShaderPropsInitialized;
        private static Shader cachedCutoutBeamShader;
        private static Shader cachedEmissiveBeamShader;
        private static Shader cachedDefaultSpriteBeamShader;
        private static Texture2D cachedWhite4x4Texture;
        private static Material cachedWhiteDefaultMaterial;

        private static readonly List<Vector3> uploadMeshVerts = new List<Vector3>(256);
        private static readonly List<Vector2> uploadMeshUvs = new List<Vector2>(256);
        private static readonly List<Color32> uploadMeshColors = new List<Color32>(256);
        private static readonly List<Vector3> uploadMeshNormals = new List<Vector3>(256);
        private static readonly List<int> uploadMeshIndices = new List<int>(384);
        private static readonly Dictionary<int, int[]> sharedPatternIndicesCache = new Dictionary<int, int[]>(16);
        private static Vector3[] sharedBackNormals;

        private readonly Dictionary<BeamController, TrackedLocalBeam> localBeamRegistry =
            new Dictionary<BeamController, TrackedLocalBeam>(16);
        private readonly List<BeamController> localBeamPruneScratch = new List<BeamController>(16);
        private readonly Dictionary<int, Stack<byte[]>> meshPacketBufferPool =
            new Dictionary<int, Stack<byte[]>>(24);
        private readonly Stack<PlayerMeshFrame> playerMeshFramePool = new Stack<PlayerMeshFrame>(32);
        private readonly Stack<Vector3[]> meshVec3PoolSmall = new Stack<Vector3[]>(16);
        private readonly Stack<Vector3[]> meshVec3PoolMed = new Stack<Vector3[]>(8);
        private readonly Stack<Vector3[]> meshVec3PoolLarge = new Stack<Vector3[]>(4);
        private readonly Stack<Vector2[]> meshVec2PoolSmall = new Stack<Vector2[]>(16);
        private readonly Stack<Vector2[]> meshVec2PoolMed = new Stack<Vector2[]>(8);
        private readonly Stack<Vector2[]> meshVec2PoolLarge = new Stack<Vector2[]>(4);
        private readonly Stack<Color32[]> meshColPoolSmall = new Stack<Color32[]>(16);
        private readonly Stack<Color32[]> meshColPoolMed = new Stack<Color32[]>(8);
        private readonly Stack<Color32[]> meshColPoolLarge = new Stack<Color32[]>(4);
        private readonly Dictionary<BeamMaterialKey, Material> sharedBeamMaterialPool =
            new Dictionary<BeamMaterialKey, Material>(32);
        private readonly Stack<RemotePlayerMesh> remoteBeamVisualPool = new Stack<RemotePlayerMesh>(16);
        private readonly Queue<DirtyMeshToken> dirtyRemoteMeshQueue = new Queue<DirtyMeshToken>(64);
        private readonly HashSet<ulong> dirtyStandardMeshKeys = new HashSet<ulong>();
        private readonly HashSet<ulong> dirtyGenericMeshKeys = new HashSet<ulong>();
        private readonly GenericBeamAtlasEntry.Cache genericBeamAtlasCache = new GenericBeamAtlasEntry.Cache();
        private readonly List<Projectile> globalBeamAtlasPrefabs = new List<Projectile>(128);
        private bool globalBeamAtlasIndexBuilt;
        private tk2dTiledSprite cachedChainLightningVfxSprite;
        private bool cachedChainLightningVfxScanned;
        private GameObject cachedElectricDispersalPrefab;
        private bool cachedElectricDispersalScanned;
        private readonly RemoteDispersalParticleEmitter remoteDispersalEmitter =
            new RemoteDispersalParticleEmitter();
        private readonly List<KeyValuePair<MeshFilter, LocalPlayerMesh>> scratchTier0Meshes =
            new List<KeyValuePair<MeshFilter, LocalPlayerMesh>>(16);
        private readonly List<KeyValuePair<MeshFilter, LocalPlayerMesh>> scratchTier1Meshes =
            new List<KeyValuePair<MeshFilter, LocalPlayerMesh>>(16);
        private readonly Stopwatch meshBudgetStopwatch = new Stopwatch();
        private float localBeamDiffCheckAt;
        private float meshExpiryTimer;
        private uint remoteMeshGenerationCounter;

        private sealed class PlayerMeshFrame
        {
            public NetworkProjectile shot = new NetworkProjectile();
            public Projectile sourcePrefab;
            public tk2dBaseSprite sourceSprite;
            public byte part, flags, shader, layer;
            public bool primaryBeam; // Capture role, not derived from part, atlas or material.
            public ushort pattern;
            public int order;
            public float emission, blackBullet, emissiveColorPower;
            public Color32 tint;
            public Vector3[] vertices;
            public Vector2[] uv;
            public Color32[] colors;
            public int vertexCount;
            public ulong receivedMask;
            public int totalChunks;
            public int chunks;
            public int pendingBytes;
            public Vector3 boundsCenter, boundsSize;
            // Plan 6.6: a reassembly only lives 250ms, measured from the first
            // fragment.  A partial frame that keeps receiving a stray chunk must
            // not extend that window forever.
            public float pendingSince;
            public bool inPool;
        }

        private sealed class LocalPlayerMesh
        {
            public sealed class OwnerIdentity : IEqualityComparer<Projectile>
            {
                public bool Equals(Projectile left, Projectile right) { return ReferenceEquals(left, right); }
                public int GetHashCode(Projectile value) { return value.GetHashCode(); }
            }

            public sealed class Registry : Dictionary<MeshFilter, LocalPlayerMesh>
            {
                public readonly List<KeyValuePair<Projectile, BeamController>> candidates =
                    new List<KeyValuePair<Projectile, BeamController>>(64);
                private readonly Dictionary<Projectile, LocalPlayerMesh> owners = new Dictionary<Projectile, LocalPlayerMesh>(new OwnerIdentity());

                public LocalPlayerMesh First(Projectile projectile)
                {
                    LocalPlayerMesh first;
                    return !ReferenceEquals(projectile, null) && owners.TryGetValue(projectile, out first) ? first : null;
                }

                public void Register(MeshFilter filter, LocalPlayerMesh mesh)
                {
                    Add(filter, mesh);
                    if (ReferenceEquals(mesh.projectile, null)) return;
                    mesh.ownerFilter = filter;
                    owners.TryGetValue(mesh.projectile, out mesh.nextOwned);
                    if (mesh.nextOwned != null) mesh.nextOwned.previousOwned = mesh;
                    owners[mesh.projectile] = mesh;
                }

                public void Unregister(MeshFilter filter, LocalPlayerMesh mesh)
                {
                    Remove(filter);
                    if (ReferenceEquals(mesh.projectile, null)) return;
                    if (mesh.previousOwned != null) mesh.previousOwned.nextOwned = mesh.nextOwned;
                    else if (mesh.nextOwned != null) owners[mesh.projectile] = mesh.nextOwned;
                    else owners.Remove(mesh.projectile);
                    if (mesh.nextOwned != null) mesh.nextOwned.previousOwned = mesh.previousOwned;
                    mesh.previousOwned = mesh.nextOwned = null;
                    mesh.ownerFilter = null;
                }

                public void Reset()
                {
                    Clear();
                    owners.Clear();
                    candidates.Clear();
                }
            }

            public MeshFilter ownerFilter;
            public LocalPlayerMesh nextOwned, previousOwned;

            // Original source identity is independent of the (possibly generic) wire header.
            // Keep a value snapshot: the input is a cached descriptor, not the mesh's identity.
            private bool hasSource;
            private int sourceOwner;
            private byte sourceKind, sourceModule, sourceVariant;
            private ushort sourceTemplate;

            public void RememberSource(NetworkProjectile source)
            {
                hasSource = source != null;
                if (!hasSource) return; // No trusted descriptor, including on a recycled mesh.
                sourceOwner = source.owner; sourceKind = source.kind; sourceTemplate = source.template;
                sourceModule = source.module; sourceVariant = source.variant;
            }

            public bool MatchesSource(NetworkProjectile source)
            {
                return hasSource && source != null && sourceOwner == source.owner
                    && sourceKind == source.kind && sourceTemplate == source.template
                    && sourceModule == source.module && sourceVariant == source.variant;
            }

            public Projectile projectile; // Original Registry owner; never retargeted on reuse.
            public PlayerTrailSource trail, registeringTrail;
            public tk2dBaseSprite sprite;
            public tk2dSpriteCollectionData collection;
            public PlayerMeshFrame frame;
            public bool isBeam;
            public bool isSubSprite;
            // The representation is frozen before the first fragment of this mesh ID.
            public bool formatFrozen;
            public uint associatedShot;
            public ulong associatedLease;
            public bool FreezeTrailFormat(uint shotId, ulong lease)
            {
                if (!formatFrozen)
                {
                    formatFrozen = true;
                    if (shotId != 0 && lease != 0) { associatedShot = shotId; associatedLease = lease; }
                }
                return shotId != 0 && lease != 0 && associatedShot == shotId && associatedLease == lease;
            }
            public TrackedLocalBeam trackedBeam;
            public bool seenOnBeam;
            public Vector3 lastSentOrigin;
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
            // from the last committed one, cleared when the frame commits.
            public float dirtySince;
            public bool dirty;
        }

        private sealed class RemotePlayerMesh
        {
            public PlayerMeshFrame frame;
            public Mesh mesh;
            public MeshRenderer renderer;
            public Material sourceMaterial;
            public MaterialPropertyBlock propBlock;
            public int cachedPattern = -1;
            public int cachedVertexCount;
            public uint generation;
            public uint uploadedGeneration;
            public bool isPersistentBeam;
            public byte beamType;
            public ulong primaryBeamGroup;
            public TrailController trailParticles;
            public int trailLimit, trailEmitted;
        }

        private readonly PlayerTrailSource.ByOwner startingTrails = new PlayerTrailSource.ByOwner();

        private sealed class PlayerTrailSource
        {
            public sealed class ByOwner
            {
                private readonly Dictionary<Projectile, PlayerTrailSource> heads =
                    new Dictionary<Projectile, PlayerTrailSource>(new LocalPlayerMesh.OwnerIdentity());
                public int Count { get; private set; }

                public void Add(PlayerTrailSource source)
                {
                    heads.TryGetValue(source.projectile, out source.nextOwned);
                    heads[source.projectile] = source;
                    Count++;
                }

                public bool Remove(PlayerTrailSource source)
                {
                    PlayerTrailSource current;
                    if (!heads.TryGetValue(source.projectile, out current)) return false;
                    PlayerTrailSource previous = null;
                    while (current != null && current != source) { previous = current; current = current.nextOwned; }
                    if (current == null) return false;
                    if (previous != null) previous.nextOwned = source.nextOwned;
                    else if (source.nextOwned != null) heads[source.projectile] = source.nextOwned;
                    else heads.Remove(source.projectile);
                    source.nextOwned = null;
                    Count--;
                    return true;
                }

                public void EndBorrow(Projectile projectile)
                {
                    PlayerTrailSource source;
                    if (Count == 0 || !heads.TryGetValue(projectile, out source)) return;
                    heads.Remove(projectile);
                    while (source != null)
                    {
                        if (source.phase == Phase.StartPending) source.closed = true;
                        else source.originalEnded = true;
                        var next = source.nextOwned;
                        source.nextOwned = null;
                        source = next;
                        Count--;
                    }
                }

                public void Clear() { heads.Clear(); Count = 0; }
            }

            public sealed class Registry : Dictionary<TrailController, PlayerTrailSource>
            {
                public readonly ByOwner owners = new ByOwner();

                public new void Add(TrailController component, PlayerTrailSource source)
                {
                    base.Add(component, source);
                    owners.Add(source);
                }

                public new bool Remove(TrailController component)
                {
                    PlayerTrailSource source;
                    if (!TryGetValue(component, out source)) return false;
                    owners.Remove(source);
                    return base.Remove(component);
                }

                public new void Clear() { base.Clear(); owners.Clear(); }
            }

            private PlayerTrailSource nextOwned;
            public TrailController component;
            public bool particleOnly;
            public SpeculativeRigidbody originalBody;
            public MeshFilter filter;
            public LocalPlayerMesh binding;
            public uint wire;
            public byte part;
            public enum Phase { StartPending, DetachedVerifiedAwaitingGeometry, Bound, Closed }
            public Phase phase;
            public bool closed { get { return phase == Phase.Closed; } set { if (value) phase = Phase.Closed; } }
            public bool originalEnded, beamSource, sampledSameArt;
            public object frozenRenderer;
            public LocalPlayerMesh firstRegistration;
            public uint firstRegistrationId;
            public string firstReject;
            public void Reject(string reason) { if (firstReject == null) firstReject = reason; }
            public object scope, owner;
            public Guid session;
            public uint epoch, bindingId;
            public tk2dSpriteCollectionData frozenCollection;
            public int slot, floor;
            public ulong lease;
            public uint shotId;
            public tk2dBaseSprite frozenSprite;
            public int resolvedPart;
            public Projectile projectile;
            public NetworkProjectile description;
            // #304 P2: the only sprite memo P2 keeps. The optimized scan resolves the trail's
            // tk2dBaseSprite once and reuses it while the component stays alive; a Unity fake-null
            // (destroyed component) falls back to GetComponent on the next scan, exactly like the
            // legacy pass. Cleared from ForgetReusedPlayerMeshes (before its early return, F1).
            public tk2dBaseSprite trailSprite;
        }

        private static void EnsureMeshShaderProps()
        {
            if (meshShaderPropsInitialized) return;
            meshShaderPropsInitialized = true;
            propEmissivePower = Shader.PropertyToID("_EmissivePower");
            propBlackBullet = Shader.PropertyToID("_BlackBullet");
            propEmissiveColorPower = Shader.PropertyToID("_EmissiveColorPower");
            propOverrideColor = Shader.PropertyToID("_OverrideColor");
            propTintColor = Shader.PropertyToID("_TintColor");
            propMainTex = Shader.PropertyToID("_MainTex");
        }

        private static Shader GetCachedCutoutBeamShader()
        {
            if (cachedCutoutBeamShader == null)
                cachedCutoutBeamShader = ShaderCache.Acquire("tk2d/CutoutVertexColorTintableTilted");
            return cachedCutoutBeamShader;
        }

        private static Shader GetCachedEmissiveBeamShader()
        {
            if (cachedEmissiveBeamShader == null)
                cachedEmissiveBeamShader = ShaderCache.Acquire("Brave/LitTk2dCustomFalloffTintableTiltedCutoutEmissive");
            return cachedEmissiveBeamShader;
        }

        private static Shader GetCachedDefaultSpriteShader()
        {
            if (cachedDefaultSpriteBeamShader == null)
                cachedDefaultSpriteBeamShader = ShaderCache.Acquire("Sprites/Default") ?? Shader.Find("Sprites/Default");
            return cachedDefaultSpriteBeamShader;
        }

        private static Material GetCachedWhiteDefaultMaterial()
        {
            if (cachedWhiteDefaultMaterial != null) return cachedWhiteDefaultMaterial;
            Shader shader = GetCachedDefaultSpriteShader();
            if (shader == null) return null;
            if (cachedWhite4x4Texture == null)
            {
                cachedWhite4x4Texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                Color32[] pixels = new Color32[16];
                Color32 white = new Color32(255, 255, 255, 255);
                for (int i = 0; i < 16; i++) pixels[i] = white;
                cachedWhite4x4Texture.SetPixels32(pixels);
                cachedWhite4x4Texture.Apply(false, true);
            }
            cachedWhiteDefaultMaterial = new Material(shader);
            cachedWhiteDefaultMaterial.mainTexture = cachedWhite4x4Texture;
            return cachedWhiteDefaultMaterial;
        }

        private Material GetOrCreateSharedBeamMaterial(Material sourceMaterial, byte shaderId)
        {
            if (sourceMaterial == null) return null;
            BeamMaterialKey key = default(BeamMaterialKey);
            key.SourceMatInstanceId = sourceMaterial.GetInstanceID();
            key.ShaderId = shaderId;
            key.BrightnessClamp = shaderId == 2;
            Material shared;
            if (sharedBeamMaterialPool.TryGetValue(key, out shared) && shared != null)
                return shared;
            shared = new Material(sourceMaterial);
            Shader desired = shaderId == 1 ? GetCachedCutoutBeamShader()
                : shaderId == 2 ? GetCachedEmissiveBeamShader() : sourceMaterial.shader;
            if (desired != null && shared.shader != desired)
                shared.shader = desired;
            if (key.BrightnessClamp)
                shared.EnableKeyword("BRIGHTNESS_CLAMP_ON");
            sharedBeamMaterialPool[key] = shared;
            return shared;
        }

        private static int[] GetSharedPatternIndices(ushort pattern, int vertexCount)
        {
            int indexCount = vertexCount / 4 * 6;
            int cacheKey = ((int)pattern << 12) | vertexCount;
            int[] cached;
            if (sharedPatternIndicesCache.TryGetValue(cacheKey, out cached)) return cached;
            if (sharedPatternIndicesCache.Count >= 128) return null;
            cached = new int[indexCount];
            for (int i = 0; i < indexCount; i++)
                cached[i] = i / 6 * 4 + ((pattern >> (i % 6 * 2)) & 3);
            sharedPatternIndicesCache[cacheKey] = cached;
            return cached;
        }

        private static void UploadMeshZeroGc(Mesh mesh, List<Vector3> verts, List<Vector2> uvs, List<Color32> colors,
            ushort pattern, ref int cachedVertexCount, ref int cachedPattern, Bounds bounds)
        {
            if (mesh == null) return;
            int newCount = verts.Count;
            if (newCount == 0)
            {
                mesh.Clear(false);
                cachedVertexCount = 0;
                cachedPattern = -1;
                return;
            }
            if (newCount < 0 || newCount % 4 != 0) return;
            int oldCount = mesh.vertexCount;
            if (newCount == oldCount && cachedVertexCount == newCount && cachedPattern == pattern)
            {
                // State 1: same vertex count and pattern — in-place overwrite, no Clear() or IBO upload.
                mesh.SetVertices(verts);
                mesh.SetUVs(0, uvs);
                mesh.SetColors(colors);
                mesh.bounds = bounds;
                return;
            }
            if (sharedBackNormals == null || sharedBackNormals.Length < MaxPlayerMeshVertices)
            {
                sharedBackNormals = new Vector3[MaxPlayerMeshVertices];
                for (int i = 0; i < sharedBackNormals.Length; i++) sharedBackNormals[i] = Vector3.back;
            }
            uploadMeshNormals.Clear();
            for (int i = 0; i < newCount; i++) uploadMeshNormals.Add(Vector3.back);

            int[] idxArr = GetSharedPatternIndices(pattern, newCount);
            uploadMeshIndices.Clear();
            if (idxArr != null)
            {
                uploadMeshIndices.AddRange(idxArr);
            }
            else
            {
                for (int start = 0; start < newCount; start += 4)
                    for (int shift = 0; shift < 12; shift += 2)
                        uploadMeshIndices.Add(start + ((pattern >> shift) & 3));
            }

            if (newCount < oldCount)
            {
                // State 2: shrinking — shrink triangles FIRST so Unity never throws "Mesh.vertices is too small".
                mesh.SetTriangles(uploadMeshIndices, 0, false);
                mesh.SetVertices(verts);
                mesh.SetUVs(0, uvs);
                mesh.SetColors(colors);
                mesh.SetNormals(uploadMeshNormals);
            }
            else
            {
                // State 3: growing or pattern changed — Clear(false) -> vertex attributes -> triangles.
                mesh.Clear(false);
                mesh.SetVertices(verts);
                mesh.SetUVs(0, uvs);
                mesh.SetColors(colors);
                mesh.SetNormals(uploadMeshNormals);
                mesh.SetTriangles(uploadMeshIndices, 0, false);
            }
            cachedVertexCount = newCount;
            cachedPattern = pattern;
            mesh.bounds = bounds;
        }

        private byte[] RentPacketBuffer(int exactLength)
        {
            Stack<byte[]> stack;
            if (meshPacketBufferPool.TryGetValue(exactLength, out stack) && stack.Count > 0)
                return stack.Pop();
            return new byte[exactLength];
        }

        private void ReturnPacketBuffer(byte[] buf)
        {
            if (buf == null) return;
            Stack<byte[]> stack;
            if (!meshPacketBufferPool.TryGetValue(buf.Length, out stack))
            {
                // Up to 240 end counts, 18 quad counts and the compact beam. End bursts
                // must not fill the pool before a later mesh size is first encountered.
                if (meshPacketBufferPool.Count >= 240 + CompatBeamMeshWire.ChunkVertices / 4 + 1) return;
                stack = new Stack<byte[]>(8);
                meshPacketBufferPool[buf.Length] = stack;
            }
            if (stack.Count < MaxPooledPacketBuffersPerSize)
                stack.Push(buf);
        }

        private void ReturnSendQueueBuffers(LocalPlayerMesh local)
        {
            if (local == null || local.sendQueue.Count == 0) return;
            for (int i = 0; i < local.sendQueue.Count; i++)
                ReturnPacketBuffer(local.sendQueue[i]);
            local.sendQueue.Clear();
        }

        private void RentFrameVertexArrays(PlayerMeshFrame frame, int count)
        {
            if (count <= PlayerMeshChunkVertices)
            {
                frame.vertices = meshVec3PoolSmall.Count > 0 ? meshVec3PoolSmall.Pop() : new Vector3[PlayerMeshChunkVertices];
                frame.uv = meshVec2PoolSmall.Count > 0 ? meshVec2PoolSmall.Pop() : new Vector2[PlayerMeshChunkVertices];
                frame.colors = meshColPoolSmall.Count > 0 ? meshColPoolSmall.Pop() : new Color32[PlayerMeshChunkVertices];
            }
            else if (count <= 512)
            {
                frame.vertices = meshVec3PoolMed.Count > 0 ? meshVec3PoolMed.Pop() : new Vector3[512];
                frame.uv = meshVec2PoolMed.Count > 0 ? meshVec2PoolMed.Pop() : new Vector2[512];
                frame.colors = meshColPoolMed.Count > 0 ? meshColPoolMed.Pop() : new Color32[512];
            }
            else
            {
                frame.vertices = meshVec3PoolLarge.Count > 0 ? meshVec3PoolLarge.Pop() : new Vector3[MaxPlayerMeshVertices];
                frame.uv = meshVec2PoolLarge.Count > 0 ? meshVec2PoolLarge.Pop() : new Vector2[MaxPlayerMeshVertices];
                frame.colors = meshColPoolLarge.Count > 0 ? meshColPoolLarge.Pop() : new Color32[MaxPlayerMeshVertices];
            }
            frame.vertexCount = count;
        }

        private void ReturnFrameVertexArrays(PlayerMeshFrame frame)
        {
            if (frame == null) return;
            if (frame.vertices != null)
            {
                if (frame.vertices.Length == PlayerMeshChunkVertices && meshVec3PoolSmall.Count < 32) meshVec3PoolSmall.Push(frame.vertices);
                else if (frame.vertices.Length == 512 && meshVec3PoolMed.Count < 16) meshVec3PoolMed.Push(frame.vertices);
                else if (frame.vertices.Length == MaxPlayerMeshVertices && meshVec3PoolLarge.Count < 8) meshVec3PoolLarge.Push(frame.vertices);
                frame.vertices = null;
            }
            if (frame.uv != null)
            {
                if (frame.uv.Length == PlayerMeshChunkVertices && meshVec2PoolSmall.Count < 32) meshVec2PoolSmall.Push(frame.uv);
                else if (frame.uv.Length == 512 && meshVec2PoolMed.Count < 16) meshVec2PoolMed.Push(frame.uv);
                else if (frame.uv.Length == MaxPlayerMeshVertices && meshVec2PoolLarge.Count < 8) meshVec2PoolLarge.Push(frame.uv);
                frame.uv = null;
            }
            if (frame.colors != null)
            {
                if (frame.colors.Length == PlayerMeshChunkVertices && meshColPoolSmall.Count < 32) meshColPoolSmall.Push(frame.colors);
                else if (frame.colors.Length == 512 && meshColPoolMed.Count < 16) meshColPoolMed.Push(frame.colors);
                else if (frame.colors.Length == MaxPlayerMeshVertices && meshColPoolLarge.Count < 8) meshColPoolLarge.Push(frame.colors);
                frame.colors = null;
            }
            frame.vertexCount = 0;
        }

        private PlayerMeshFrame RentPlayerMeshFrame()
        {
            if (playerMeshFramePool.Count > 0)
            {
                PlayerMeshFrame pooled = playerMeshFramePool.Pop();
                pooled.inPool = false;
                return pooled;
            }
            return new PlayerMeshFrame();
        }

        private void ReturnPlayerMeshFrame(PlayerMeshFrame frame)
        {
            if (frame == null || frame.inPool) return;
            ReturnFrameVertexArrays(frame);
            frame.sourcePrefab = null;
            frame.sourceSprite = null;
            frame.receivedMask = 0UL;
            frame.totalChunks = 0;
            frame.chunks = 0;
            frame.pendingBytes = 0;
            frame.pendingSince = 0f;
            if (playerMeshFramePool.Count < MaxPooledMeshFrames)
            {
                frame.inPool = true;
                playerMeshFramePool.Push(frame);
            }
        }

        private void InstallPlayerMeshHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(TrailController), "Start"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("PlayerTrailStarting")),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("PlayerTrailStarted")));
            harmony.Patch(AccessTools.Method(typeof(ChainLightningModifier), "UpdateLinkToProjectile"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("PlayerChainLightningLinkUpdated")));
            harmony.Patch(AccessTools.Method(typeof(ChainLightningModifier), "ClearLink"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("PlayerChainLightningLinkClearing")));

            // Batch 2 (#12/#10): event-driven local beam registry across all concrete BeamController subclasses.
            MethodInfo beamStartPost = typeof(EtgMultiplayerPlugin).GetMethod("LocalBeamStarted");
            MethodInfo beamDestroyPre = typeof(EtgMultiplayerPlugin).GetMethod("LocalBeamDestroying");
            List<Type> beamTypes = CollectConcreteBeamControllerTypes();
            for (int i = 0; i < beamTypes.Count; i++)
            {
                MethodInfo startM = AccessTools.DeclaredMethod(beamTypes[i], "Start");
                if (startM != null && !startM.IsAbstract && !startM.ContainsGenericParameters)
                {
                    try { harmony.Patch(startM, postfix: new HarmonyMethod(beamStartPost)); } catch (Exception) { }
                }
                MethodInfo destroyBeamM = AccessTools.DeclaredMethod(beamTypes[i], "DestroyBeam");
                if (destroyBeamM != null && !destroyBeamM.IsAbstract && !destroyBeamM.ContainsGenericParameters)
                {
                    try { harmony.Patch(destroyBeamM, prefix: new HarmonyMethod(beamDestroyPre)); } catch (Exception) { }
                }
                MethodInfo onDestroyM = AccessTools.DeclaredMethod(beamTypes[i], "OnDestroy");
                if (onDestroyM != null && !onDestroyM.IsAbstract && !onDestroyM.ContainsGenericParameters)
                {
                    try { harmony.Patch(onDestroyM, prefix: new HarmonyMethod(beamDestroyPre)); } catch (Exception) { }
                }
            }
            // Derived beam creation Postfixes: immediately register and propagate source ownership
            // (eliminates 0.5s diff-check delay and prevents synergy sub-beam invisibility).
            MethodInfo createSubBeam = AccessTools.Method(typeof(FireSubBeamSynergyProcessor), "CreateSubBeam");
            if (createSubBeam != null)
            {
                try
                {
                    harmony.Patch(createSubBeam,
                        postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("OnCreateSubBeamPostfix")));
                }
                catch (Exception) { }
            }
            MethodInfo createReflected = AccessTools.Method(typeof(BasicBeamController), "CreateReflectedBeam");
            if (createReflected != null)
            {
                try
                {
                    harmony.Patch(createReflected,
                        postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("OnCreateReflectedBeamPostfix")));
                }
                catch (Exception) { }
            }
            MethodInfo freeFireBeam = AccessTools.Method(typeof(BeamController), "FreeFireBeam");
            if (freeFireBeam != null)
            {
                try
                {
                    harmony.Patch(freeFireBeam,
                        postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("OnFreeFireBeamPostfix")));
                }
                catch (Exception) { }
            }

            // #304 P2: installs the 0.10 s scan prefixes only when ETGM_PERF_P2=1; with the
            // switch unset this returns before touching Harmony (original path is not patched).
            InstallPerfP2(harmony);
        }

        private static tk2dBaseSprite ResolveBeamMainSprite(BeamController beam)
        {
            if (beam == null) return null;
            BasicBeamController basic = beam as BasicBeamController;
            if (basic != null && LocalBasicBeamSpriteField != null)
            {
                tk2dBaseSprite s = LocalBasicBeamSpriteField.GetValue(basic) as tk2dBaseSprite;
                if (s != null) return s;
            }
            RaidenBeamController raiden = beam as RaidenBeamController;
            if (raiden != null && LocalRaidenBeamSpriteField != null)
            {
                tk2dBaseSprite s = LocalRaidenBeamSpriteField.GetValue(raiden) as tk2dBaseSprite;
                if (s != null) return s;
            }
            ReverseBeamController rev = beam as ReverseBeamController;
            if (rev != null && LocalReverseBeamSpriteField != null)
            {
                tk2dBaseSprite s = LocalReverseBeamSpriteField.GetValue(rev) as tk2dBaseSprite;
                if (s != null) return s;
            }
            if (PrimaryBeamType(beam) != 0) return beam.GetComponent<tk2dTiledSprite>();
            return beam.GetComponent<tk2dBaseSprite>();
        }

        private static byte PrimaryBeamType(BeamController beam)
        {
            if (beam is RaidenBeamController) return 1;
            if (beam is ReverseBeamController) return 2;
            return 0;
        }

        private void RegisterLocalBeamImmediate(BeamController beam, bool isSubBeam)
        {
            if (beam == null || !sessionStarted || !GameManager.HasInstance) return;
            PlayerController primary = GameManager.Instance.PrimaryPlayer;
            if (primary == null || beam.Owner != primary) return;
            Projectile proj = beam.projectile;
            if (proj == null || IsShadowProjectile(proj)) return;
            TrackedLocalBeam tracked;
            if (localBeamRegistry.TryGetValue(beam, out tracked))
            {
                if (isSubBeam) tracked.isSubBeam = true;
                return;
            }
            tracked = new TrackedLocalBeam();
            tracked.beam = beam;
            tracked.projectile = proj;
            tracked.bodySprite = ResolveBeamMainSprite(beam);
            tracked.isSubBeam = isSubBeam;
            localBeamRegistry[beam] = tracked;
        }

        public static void LocalBeamStarted(BeamController __instance)
        {
            EtgMultiplayerPlugin mod = Instance;
            if (mod != null && __instance != null)
                mod.RegisterLocalBeamImmediate(__instance, false);
        }

        public static void LocalBeamDestroying(BeamController __instance)
        {
            EtgMultiplayerPlugin mod = Instance;
            if (mod == null || __instance == null) return;
            RestoreShadowPrimaryBeam(__instance);
            mod.localBeamRegistry.Remove(__instance);
            if (__instance.projectile != null)
                mod.ForgetReusedPlayerMeshes(__instance.projectile);
        }

        public static void OnCreateSubBeamPostfix(BeamController __result)
        {
            EtgMultiplayerPlugin mod = Instance;
            if (mod == null || __result == null) return;
            mod.InheritDerivedBeamSource(null, __result, true);
            mod.RegisterLocalBeamImmediate(__result, true);
        }

        public static void OnCreateReflectedBeamPostfix(BasicBeamController __instance, BasicBeamController __result)
        {
            EtgMultiplayerPlugin mod = Instance;
            if (mod == null || __result == null) return;
            mod.InheritDerivedBeamSource(__instance, __result, false);
            mod.RegisterLocalBeamImmediate(__result, false);
            TrackedLocalBeam entry;
            if (mod.localBeamRegistry.TryGetValue(__result, out entry)) entry.reflected = true;
            if (__instance != null && mod.localBeamRegistry.TryGetValue(__instance, out entry)) entry.reflected = true;
        }

        public static void OnFreeFireBeamPostfix(BeamController __result)
        {
            EtgMultiplayerPlugin mod = Instance;
            if (mod == null || __result == null) return;
            mod.InheritDerivedBeamSource(null, __result, true);
            mod.RegisterLocalBeamImmediate(__result, true);
        }

        // Freeze provenance while the native Start still has its immediate rigidbody parent.
        // No wire is reserved here. __state belongs only to this invocation.
        public static void PlayerTrailStarting(TrailController __instance, bool __runOriginal, out object __state)
        {
            __state = null;
            var mod = Instance;
            if (!__runOriginal || mod == null || !mod.sessionStarted || !mod.LocalVitalsReady() || __instance == null
                || __instance.transform.parent == null) return;
            PlayerTrailSource prior;
            if (mod.localPlayerTrails.TryGetValue(__instance, out prior))
            {
                if (prior.phase == PlayerTrailSource.Phase.DetachedVerifiedAwaitingGeometry)
                { prior.Reject("component_restart"); prior.closed = true; }
                return;
            }
            var body = __instance.transform.parent.GetComponent<SpeculativeRigidbody>();
            var p = body == null ? null : body.projectile;
            var sprite = __instance.GetComponent<tk2dBaseSprite>();
            var filter = __instance.GetComponent<MeshFilter>();
            if (p == null || !ReferenceEquals(body, p.specRigidbody) || !p.gameObject.activeInHierarchy
                || p.Owner == null || p.Owner != GameManager.Instance.PrimaryPlayer || IsShadowProjectile(p)
                || mod.ShadowDrawsPlayerShot(GameManager.Instance.PrimaryPlayer, p)
                || sprite == null || sprite.Collection == null || filter == null) return;
            var scope = mod.ShotLeasePort;
            Guid session = scope.Session;
            uint epoch = scope.Epoch, binding = scope.LocalBinding();
            object lifetime = scope.Lifetime;
            int slot = scope.Slot, floor = scope.Floor;
            if (session == Guid.Empty || epoch == 0 || binding == 0 || floor < 0 || (scope.Client && scope.Blocked)) return;
            var desc = mod.DescribePlayerShot(p);
            if (desc == null) return;
            int resolvedPart = mod.ResolveAttachedTrailPart(desc, sprite);
            LocalPlayerMesh existing;
            bool registered = mod.localPlayerMeshes.TryGetValue(filter, out existing);
            bool beamOwner = p.GetComponent<BeamController>() != null;
            bool beamChild = registered && ProvenTrailBeamChild(existing, p, sprite, __instance);
            if ((beamOwner || (registered && existing.isBeam)) && !beamChild) return;
            bool genericChild = beamChild && existing.frame.shot.kind == CompatBeamMeshWire.GenericBeamKind;
            if (!genericChild && (resolvedPart < 0 || (registered && existing.frame.part != resolvedPart))) return;
            PlayerShot shot;
            mod.localPlayerShots.TryGetValue(p, out shot);
            var pending = new PlayerTrailSource { component = __instance, originalBody = body, projectile = p,
                scope = lifetime, owner = p.Owner, slot = slot, floor = floor, session = session, epoch = epoch, bindingId = binding,
                frozenCollection = sprite.Collection, frozenRenderer = sprite.renderer, beamSource = beamOwner || beamChild,
                firstRegistration = existing, firstRegistrationId = registered ? existing.frame.shot.id : 0,
                sampledSameArt = shot != null && !shot.shell && !beamOwner && !beamChild
                    && ReferenceEquals(shot.sampledTrailArt, sprite) && (shot.frame.flags & PlayerShotTerminalReplay) == 0,
                lease = shot != null ? shot.productionLease : 0,
                shotId = shot != null ? shot.frame.id : 0, frozenSprite = sprite, filter = filter, resolvedPart = resolvedPart,
                description = new NetworkProjectile { owner = desc.owner, kind = desc.kind, template = desc.template,
                    module = desc.module, variant = desc.variant } };
            if (mod.startingTrails.Count >= CompatBeamMeshWire.MaxLocalMeshes) return;
            mod.startingTrails.Add(pending);
            __state = pending;
        }

        private int ResolveAttachedTrailPart(NetworkProjectile description, tk2dBaseSprite live)
        {
            var prefab = ResolveProjectilePrefab(description, null);
            if (prefab == null) return -1;
            var root = PlayerShotSprite(prefab);
            int found = -1;
            playerMeshSpriteScratch.Clear();
            try
            {
                prefab.GetComponentsInChildren<tk2dBaseSprite>(true, playerMeshSpriteScratch);
                for (int i = 0; i < playerMeshSpriteScratch.Count; ++i)
                {
                    var candidate = playerMeshSpriteScratch[i];
                    if (candidate == null || candidate.Collection != live.Collection || candidate.GetComponent<TrailController>() == null) continue;
                    if (found != -1) return -1; // Same collection alone cannot choose between two trails.
                    if (!ReferenceEquals(root,candidate) && i >= 32) return -1;
                    found = ReferenceEquals(root,candidate) ? 0 : i + 1;
                }
                return found;
            }
            finally { playerMeshSpriteScratch.Clear(); }
        }

        private static bool ProvenTrailBeamChild(LocalPlayerMesh local, Projectile p, tk2dBaseSprite sprite, TrailController component)
        {
            return local.isBeam && local.isSubSprite && !local.frame.primaryBeam && local.trackedBeam != null
                && local.trackedBeam.bodySprite != null && !ReferenceEquals(local.trackedBeam.bodySprite, sprite)
                && ReferenceEquals(local.trackedBeam.projectile, p) && ReferenceEquals(local.sprite, sprite)
                && ReferenceEquals(sprite.GetComponent<TrailController>(), component);
        }

        private bool TrailScopeCurrent(PlayerTrailSource s)
        {
            var scope = ShotLeasePort;
            if (!sessionStarted || !LocalVitalsReady() || !ReferenceEquals(s.scope, scope.Lifetime) || s.session != scope.Session
                || s.epoch != scope.Epoch || s.bindingId != scope.LocalBinding() || (scope.Client && scope.Blocked)
                || s.slot != scope.Slot || s.floor != scope.Floor) return false;
            return ReferenceEquals(s.owner, GameManager.Instance.PrimaryPlayer);
        }

        private bool TrailBorrowCurrent(PlayerTrailSource s)
        {
            if (!TrailScopeCurrent(s) || s.originalEnded || s.projectile == null || s.originalBody == null
                || !ReferenceEquals(s.originalBody.projectile, s.projectile)
                || !ReferenceEquals(s.owner, s.projectile.Owner) || s.projectile.Owner != GameManager.Instance.PrimaryPlayer
                || IsShadowProjectile(s.projectile) || ShadowDrawsPlayerShot(GameManager.Instance.PrimaryPlayer,s.projectile)) return false;
            PlayerShot shot;
            return s.shotId == 0 || (localPlayerShots.TryGetValue(s.projectile, out shot) && shot.frame.id == s.shotId
                && shot.productionLease == s.lease && ReferenceEquals(shot.frame.projectile, s.projectile));
        }

        public static void PlayerTrailStarted(TrailController __instance, bool __runOriginal, object __state)
        {
            var mod = Instance;
            var s = __state as PlayerTrailSource;
            if (s == null || mod == null || !mod.startingTrails.Remove(s) || s.closed || !__runOriginal || __instance == null || !ReferenceEquals(s.component,__instance)
                || !mod.TrailBorrowCurrent(s)
                || !ReferenceEquals(__instance.specRigidbody,s.originalBody) || __instance.transform.IsChildOf(s.projectile.transform)
                || !ReferenceEquals(__instance.GetComponent<MeshFilter>(),s.filter)
                || !ReferenceEquals(__instance.GetComponent<tk2dBaseSprite>(),s.frozenSprite)
                || mod.localPlayerTrails.ContainsKey(__instance)) return;
            s.phase = PlayerTrailSource.Phase.DetachedVerifiedAwaitingGeometry;
            s.particleOnly = !s.beamSource && __instance.UsesDispersalParticles
                && __instance.DispersalParticleSystemPrefab != null && s.frozenSprite.renderer != null
                && !s.frozenSprite.renderer.enabled;
            if (s.particleOnly) mod.playerMeshTimer = Mathf.Min(mod.playerMeshTimer, 0.025f);
            mod.localPlayerTrails.Add(__instance,s);
            mod.CaptureRegisteredPlayerTrail(s,s.frozenSprite);
        }

        public static void PlayerChainLightningLinkUpdated(ChainLightningModifier __instance, tk2dTiledSprite ___m_extantLink)
        {
            EtgMultiplayerPlugin mod = Instance;
            if (mod == null || !mod.LocalVitalsReady() || __instance == null) return;
            Projectile projectile = __instance.projectile;
            // Batch 2 (#10): 0x79 part=33 is the single visual truth for ChainLightningModifier;
            // only filter shadow projectiles, never suppress local player's chain links.
            if (projectile == null || projectile.Owner != GameManager.Instance.PrimaryPlayer
                || IsShadowProjectile(projectile)) return;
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
            return CompatBeamMeshWire.IsCompleteShape(packet, ProtocolRevision);
        }

        private tk2dTiledSprite ResolveDefaultChainLightningVfxSprite()
        {
            if (cachedChainLightningVfxSprite != null) return cachedChainLightningVfxSprite;
            if (cachedChainLightningVfxScanned) return null;
            cachedChainLightningVfxScanned = true;
            if (PickupObjectDatabase.Instance == null || PickupObjectDatabase.Instance.Objects == null) return null;
            List<PickupObject> objs = PickupObjectDatabase.Instance.Objects;
            for (int i = 0; i < objs.Count; i++)
            {
                PickupObject obj = objs[i];
                if (obj == null) continue;
                ComplexProjectileModifier cpm = obj.GetComponent<ComplexProjectileModifier>();
                if (cpm != null && cpm.ChainLightningVFX != null)
                {
                    tk2dTiledSprite tiled = cpm.ChainLightningVFX.GetComponent<tk2dTiledSprite>();
                    if (tiled != null)
                    {
                        cachedChainLightningVfxSprite = tiled;
                        return tiled;
                    }
                }
            }
            return null;
        }

        internal GameObject ResolveDefaultElectricDispersalPrefab()
        {
            if (cachedElectricDispersalPrefab != null) return cachedElectricDispersalPrefab;
            if (cachedElectricDispersalScanned) return null;
            cachedElectricDispersalScanned = true;
            if (PickupObjectDatabase.Instance == null || PickupObjectDatabase.Instance.Objects == null) return null;
            List<PickupObject> objs = PickupObjectDatabase.Instance.Objects;
            for (int i = 0; i < objs.Count; i++)
            {
                Gun gun = objs[i] as Gun;
                if (gun == null || gun.Volley == null || gun.Volley.projectiles == null) continue;
                for (int m = 0; m < gun.Volley.projectiles.Count; m++)
                {
                    ProjectileModule mod = gun.Volley.projectiles[m];
                    if (mod == null || mod.projectiles == null) continue;
                    for (int p = 0; p < mod.projectiles.Count; p++)
                    {
                        Projectile proj = mod.projectiles[p];
                        if (proj == null) continue;
                        BasicBeamController basic = proj.GetComponent<BasicBeamController>();
                        if (basic != null && basic.UsesDispersalParticles && basic.DispersalParticleSystemPrefab != null
                            && (proj.damageTypes & CoreDamageTypes.Electric) != 0)
                        {
                            cachedElectricDispersalPrefab = basic.DispersalParticleSystemPrefab;
                            return cachedElectricDispersalPrefab;
                        }
                    }
                }
            }
            return null;
        }

        private tk2dBaseSprite ResolvePlayerMeshSprite(PlayerMeshFrame frame)
        {
            Projectile prefab = ResolveProjectilePrefab(frame.shot, null);
            frame.sourcePrefab = prefab;
            // Batch 2 (#10): check part == 33 BEFORE prefab == null so Host relays and Clients render
            // chain lightning from non-gun / synergy / third-party mod projectiles via 3-tier fallback.
            if (frame.part == 33)
            {
                if (prefab != null)
                {
                    ChainLightningModifier modifier = prefab.GetComponent<ChainLightningModifier>();
                    if (modifier != null && modifier.LinkVFXPrefab != null)
                    {
                        tk2dTiledSprite s = modifier.LinkVFXPrefab.GetComponent<tk2dTiledSprite>();
                        if (s != null) return s;
                    }
                    if (ModifyProjChainLinkVfxField != null)
                    {
                        ModifyProjectileSynergyProcessor syn = prefab.GetComponent<ModifyProjectileSynergyProcessor>();
                        if (syn != null)
                        {
                            GameObject vfx = ModifyProjChainLinkVfxField.GetValue(syn) as GameObject;
                            if (vfx != null)
                            {
                                tk2dTiledSprite s = vfx.GetComponent<tk2dTiledSprite>();
                                if (s != null) return s;
                            }
                        }
                    }
                }
                return ResolveDefaultChainLightningVfxSprite();
            }
            if (prefab == null) return null;
            if (frame.part == 0) return PlayerShotSprite(prefab);
            playerMeshSpriteScratch.Clear();
            prefab.GetComponentsInChildren<tk2dBaseSprite>(true, playerMeshSpriteScratch);
            tk2dBaseSprite matched = frame.part <= playerMeshSpriteScratch.Count ? playerMeshSpriteScratch[frame.part - 1] : null;
            playerMeshSpriteScratch.Clear();
            return matched;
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

        private void DiscoverLocalPlayerMeshesFromRegistry(bool allowDiffScan,
            List<KeyValuePair<Projectile, BeamController>> candidates = null)
        {
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (player == null) return;
            float now = Time.unscaledTime;
            bool diff = allowDiffScan && now >= localBeamDiffCheckAt;
            if (diff || candidates != null)
            {
                if (diff) localBeamDiffCheckAt = now + LocalBeamDiffCheckIntervalSeconds;
                IList<Projectile> allProj = StaticReferenceManager.AllProjectiles;
                if (allProj != null)
                {
                    for (int i = 0; i < allProj.Count; i++)
                    {
                        Projectile proj = allProj[i];
                        if (proj == null || !proj.gameObject.activeInHierarchy || proj.Owner != player) continue;
                        BeamController beam = proj.GetComponent<BeamController>();
                        if (diff && beam != null && !localBeamRegistry.ContainsKey(beam))
                            RegisterLocalBeamImmediate(beam, false);
                        if (candidates != null) candidates.Add(new KeyValuePair<Projectile, BeamController>(proj, beam));
                    }
                }
            }
            if (localBeamRegistry.Count == 0) return;
            foreach (LocalPlayerMesh mesh in localPlayerMeshes.Values)
                if (mesh.trackedBeam != null) mesh.seenOnBeam = false;
            localBeamPruneScratch.Clear();
            foreach (KeyValuePair<BeamController, TrackedLocalBeam> entry in localBeamRegistry)
            {
                BeamController beam = entry.Key;
                TrackedLocalBeam tracked = entry.Value;
                if (beam == null || tracked == null || tracked.projectile == null
                    || !tracked.projectile.gameObject.activeInHierarchy || beam.Owner != player)
                {
                    localBeamPruneScratch.Add(beam);
                    continue;
                }
                // These two controllers need the owner's geometry even on shadow-safe guns.
                if (PrimaryBeamType(beam) == 0 && ShadowDrawsPlayerShot(player, tracked.projectile)) continue;
                if (tracked.bodySprite == null) tracked.bodySprite = ResolveBeamMainSprite(beam);
                ReconcileBeamSprites(tracked);
            }
            for (int i = 0; i < localBeamPruneScratch.Count; i++)
                localBeamRegistry.Remove(localBeamPruneScratch[i]);
            localBeamPruneScratch.Clear();

            // Detached effects can remain active after reparenting. Retire their IDs even if
            // the send budget never reaches this mesh, without mutating during enumeration.
            scratchMeshSnapshot.Clear();
            foreach (KeyValuePair<MeshFilter, LocalPlayerMesh> pair in localPlayerMeshes)
                if (pair.Value.trackedBeam != null && !pair.Value.seenOnBeam) scratchMeshSnapshot.Add(pair);
            for (int i = 0; i < scratchMeshSnapshot.Count; i++) ForgetLocalPlayerMesh(scratchMeshSnapshot[i].Key);
            scratchMeshSnapshot.Clear();
        }

        private void ReconcileBeamSprites(TrackedLocalBeam tracked)
        {
            Projectile projectile = tracked.projectile;
            NetworkProjectile desc = tracked.cachedDesc;
            if (tracked.bodySprite != null)
                CaptureLocalPlayerMeshInternal(projectile, tracked.bodySprite, ref desc, 0, true, tracked.isSubBeam, tracked);
            liveBeamSprites.Clear();
            projectile.GetComponentsInChildren<tk2dBaseSprite>(false, liveBeamSprites);
            int children = 0;
            for (int i = 0; i < liveBeamSprites.Count && children < MaxLiveBeamChildren; i++)
            {
                tk2dBaseSprite sprite = liveBeamSprites[i];
                if (sprite == null || sprite == tracked.bodySprite || !sprite.gameObject.activeInHierarchy
                    || sprite.renderer == null || !sprite.renderer.enabled) continue;
                CaptureLocalPlayerMeshInternal(projectile, sprite, ref desc, 0, true, true, tracked);
                children++;
            }
            liveBeamSprites.Clear();
        }

        private void DiscoverLocalPlayerMeshes()
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            var candidates = localPlayerMeshes.candidates;
            candidates.Clear();
            DiscoverLocalPlayerMeshesFromRegistry(true, candidates);
            for (int index = 0; index < candidates.Count; index++)
            {
                Projectile projectile = candidates[index].Key;
                BeamController beam = candidates[index].Value;
                if (PrimaryBeamType(beam) == 0 && ShadowDrawsPlayerShot(player, projectile)) continue;
                if (beam != null)
                {
                    // A late Start hook must not bypass either the child bound or retirement.
                    if (!localBeamRegistry.ContainsKey(beam) && beam.Owner == player && !IsShadowProjectile(projectile))
                    {
                        TrackedLocalBeam tracked = new TrackedLocalBeam { beam = beam, projectile = projectile,
                            bodySprite = ResolveBeamMainSprite(beam) };
                        if (tracked.bodySprite == null && PrimaryBeamType(beam) == 0)
                            tracked.bodySprite = PlayerShotSprite(projectile);
                        localBeamRegistry.Add(beam, tracked);
                        ReconcileBeamSprites(tracked);
                    }
                    continue;
                }
                tk2dBaseSprite body = PlayerShotSprite(projectile);
                bool customBody = body is tk2dTiledSprite;
                if (!customBody && projectile.transform.childCount == 0) continue;
                NetworkProjectile description = null;
                liveBeamSprites.Clear();
                projectile.GetComponentsInChildren<tk2dBaseSprite>(true, liveBeamSprites);
                for (int si = 0; si < liveBeamSprites.Count; si++)
                {
                    tk2dBaseSprite sprite = liveBeamSprites[si];
                    if (!customBody && (sprite == body || body == null || body.Collection == null)) continue;
                    CaptureLocalPlayerMesh(projectile, sprite, ref description);
                }
                liveBeamSprites.Clear();
            }
            candidates.Clear();
            scratchTrailSnapshot.Clear();
            foreach (KeyValuePair<TrailController, PlayerTrailSource> entry in localPlayerTrails) scratchTrailSnapshot.Add(entry);
            foreach (KeyValuePair<TrailController, PlayerTrailSource> pair in scratchTrailSnapshot)
            {
                if (pair.Key == null) { localPlayerTrails.Remove(pair.Key); continue; }
                CaptureRegisteredPlayerTrail(pair.Value, pair.Key.GetComponent<tk2dBaseSprite>());
            }
        }

        private void CaptureDawnColumns(PlayerController player)
        {
            if (player == null || HammerOwnerField == null || HammerProjectileField == null) return;
            foreach (HammerOfDawnController column in HammerOfDawnController.m_extantHammers)
            {
                if (column == null || (HammerOwnerField.GetValue(column) as PlayerController) != player) continue;
                Projectile beam = HammerProjectileField.GetValue(column) as Projectile;
                if (beam == null || IsShadowProjectile(beam)) continue;
                liveBeamSprites.Clear();
                column.GetComponentsInChildren<tk2dBaseSprite>(false, liveBeamSprites);
                NetworkProjectile description = null;
                foreach (tk2dBaseSprite section in liveBeamSprites)
                    CaptureLocalPlayerMeshInternal(beam, section, ref description, 0, true, true, null, detachedEffect: true);
                liveBeamSprites.Clear();
            }
        }

        private static bool SameTrailBinding(PlayerTrailSource source, MeshFilter filter, LocalPlayerMesh local)
        {
            return source != null && !source.closed && ReferenceEquals(source.binding, local)
                && ReferenceEquals(source.filter, filter) && ReferenceEquals(local.trail, source)
                && source.wire == local.frame.shot.id && source.part == local.frame.part;
        }

        private void CaptureRegisteredPlayerTrail(PlayerTrailSource source, tk2dBaseSprite sprite)
        {
            if (source.closed || source.wire != 0 || source.component == null || sprite == null
                || !ReferenceEquals(sprite.gameObject, source.component.gameObject)) return;
            if (source.phase != PlayerTrailSource.Phase.DetachedVerifiedAwaitingGeometry) return;
            if (!TrailScopeCurrent(source) || !ReferenceEquals(source.frozenSprite,sprite) || sprite.Collection != source.frozenCollection
                || !ReferenceEquals(source.frozenRenderer, sprite.renderer) || !ReferenceEquals(sprite.GetComponent<TrailController>(), source.component))
            { source.Reject("scope_or_art_changed"); source.closed = true; return; }
            // Unity fake-null is not a receipt for this shot id/lease. A lost live borrow
            // must fail TrailBorrowCurrent even if its native Projectile has since been destroyed.
            bool expired = source.originalEnded;
            if (expired && (source.shotId == 0 || source.lease == 0 || source.beamSource || source.resolvedPart < 0))
            { source.Reject("no_frozen_ordinary_ticket"); source.closed = true; return; }
            if (!expired && !TrailBorrowCurrent(source)) { source.Reject("borrow_changed"); source.closed = true; return; }
            MeshFilter candidate = sprite.GetComponent<MeshFilter>();
            if (candidate == null || !ReferenceEquals(source.filter, candidate)) { source.Reject("filter_changed"); source.closed = true; return; }
            LocalPlayerMesh local;
            bool present = localPlayerMeshes.TryGetValue(source.filter, out local);
            if ((present || source.firstRegistration != null) && (!present || !ReferenceEquals(source.firstRegistration, local)
                || local.frame.shot.id != source.firstRegistrationId))
            { source.Reject("registration_replaced"); source.closed = true; return; }
            if (!present)
            {
                // The projectile may already be on its next borrow. Only the frozen descriptor
                // and this component's own view are allowed to choose the original part.
                NetworkProjectile frozen = source.description;
                if (source.beamSource || source.resolvedPart < 0 || candidate.sharedMesh == null || candidate.sharedMesh.subMeshCount != 1
                    || candidate.sharedMesh.GetTopology(0) != MeshTopology.Triangles) { source.Reject("missing_or_unsupported_geometry"); return; }
                CaptureLocalPlayerMeshInternal(null, sprite, ref frozen, (byte)source.resolvedPart, false, false, null, source);
                if (!localPlayerMeshes.TryGetValue(source.filter, out local)) { source.Reject("mesh_admission"); return; }
            }
            // ReconcileBeamSprites can register the child before TrailController.Start detaches it.
            // Never transfer the beam body (including a sub-beam's own body) or an untracked mesh effect.
            bool beamChild = source.beamSource && ProvenTrailBeamChild(local, source.projectile, sprite, source.component);
            bool genericChild = beamChild && local.frame.shot.kind == CompatBeamMeshWire.GenericBeamKind;
            if (local.trail != null || ((local.isBeam || source.beamSource) && !beamChild)
                || (!genericChild && (source.resolvedPart < 0 || local.frame.part != source.resolvedPart)) || !ReferenceEquals(local.projectile, source.projectile)
                || !ReferenceEquals(local.sprite, sprite) || local.collection != sprite.Collection
                || !local.MatchesSource(source.description))
                return;
            // Preserve the admitted part, wire, send state and registry owner; only transfer lifetime.
            source.phase = PlayerTrailSource.Phase.Bound; source.binding = local; source.wire = local.frame.shot.id; source.part = local.frame.part;
            local.trail = source;
            PlayerShot shot;
            if (!expired && localPlayerShots.TryGetValue(source.projectile, out shot))
            {
                if (shot.frame.id == source.shotId && shot.productionLease == source.lease && ReferenceEquals(shot.sampledTrailArt, sprite))
                    shot.fallbackFormat = TeamEntryWire.AssociationTransportReady && source.sampledSameArt
                        && SameTrailBinding(source, source.filter, local) && TrailScopeCurrent(source)
                        && local.FreezeTrailFormat(source.shotId, source.lease);
                BindRegisteredTrailArt(shot, sprite, source.shotId, source.lease);
            }
            if (beamChild) { local.trackedBeam = null; local.seenOnBeam = false; }
        }

        private void CaptureLocalPlayerMesh(Projectile projectile, tk2dBaseSprite sprite, ref NetworkProjectile description, byte part = 0)
        {
            PlayerTrailSource registered;
            TrailController trail = sprite != null ? sprite.GetComponent<TrailController>() : null;
            if (trail != null && localPlayerTrails.TryGetValue(trail, out registered))
            { CaptureRegisteredPlayerTrail(registered, sprite); return; }
            CaptureLocalPlayerMeshInternal(projectile, sprite, ref description, part, false, false, null);
        }

        private void CaptureLocalPlayerMeshInternal(Projectile projectile, tk2dBaseSprite sprite, ref NetworkProjectile description,
            byte part, bool isBeam, bool isSubSprite, TrackedLocalBeam tracked, PlayerTrailSource registered = null,
            bool detachedEffect = false)
        {
            if (sprite == null || !sprite.gameObject.activeInHierarchy || sprite.Collection == null
                || sprite.renderer == null || (!sprite.renderer.enabled && (registered == null || !registered.particleOnly))) return;
            MeshFilter filter = sprite.GetComponent<MeshFilter>();
            Mesh mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null || mesh.vertexCount == 0) return;
            bool primaryBeam = isBeam && !isSubSprite && tracked != null && !tracked.isSubBeam
                && tracked.bodySprite == sprite && PrimaryBeamType(tracked.beam) != 0;
            LocalPlayerMesh previous;
            if (localPlayerMeshes.TryGetValue(filter, out previous))
            {
                if (previous.trail != null) return;
                if (previous.collection == sprite.Collection && previous.projectile == projectile
                    && previous.sprite == sprite && (tracked == null || previous.trackedBeam == tracked))
                {
                    if (tracked != null)
                    {
                        previous.seenOnBeam = true;
                        previous.isSubSprite = isSubSprite;
                        previous.frame.primaryBeam = primaryBeam;
                    }
                    return;
                }
                ForgetLocalPlayerMesh(filter);
            }
            ushort pattern;
            int activeVertices;
            if (mesh.vertexCount % 4 != 0 || mesh.subMeshCount != 1
                || !ReadQuadPattern(mesh, out pattern, out activeVertices)
                || activeVertices > MaxPlayerMeshVertices || localPlayerMeshes.Count >= CompatBeamMeshWire.MaxLocalMeshes) return;
            tk2dBaseSprite bodySprite = projectile != null ? PlayerShotSprite(projectile) : null;
            if (!detachedEffect && description == null && (tracked == null || !tracked.resolvedOnce) && bodySprite != null && bodySprite.Collection != null)
            {
                description = DescribePlayerShot(projectile);
                if (tracked != null) { tracked.cachedDesc = description; tracked.resolvedOnce = true; }
            }
            // Resolve before allocating: an unsupported child is probed again next scan.
            Projectile prefab = description == null ? null : ResolveProjectilePrefab(description, null);
            bool useGenericBeam = prefab == null;
            // A collection-only template match is a texture hint, not beam ownership.
            if (primaryBeam && prefab != null)
            {
                int gunId = ResolveLocalBeamGunIdTracked(projectile, sprite, tracked);
                useGenericBeam = description.template != CompatBeamRelayPolicy.ResolveStableWireGunId(pickupWireMap, gunId)
                    || PrimaryBeamType(prefab.GetComponent<BeamController>()) != PrimaryBeamType(tracked.beam);
            }
            if (!useGenericBeam && part != 33 && registered == null)
            {
                tk2dBaseSprite root = PlayerShotSprite(prefab);
                if (root == null || root.Collection != sprite.Collection)
                {
                    useGenericBeam = true;
                    playerMeshSpriteScratch.Clear();
                    prefab.GetComponentsInChildren<tk2dBaseSprite>(true, playerMeshSpriteScratch);
                    for (int i = 0; i < playerMeshSpriteScratch.Count && i < 32; i++)
                    {
                        if (playerMeshSpriteScratch[i].Collection != sprite.Collection) continue;
                        part = (byte)(i + 1);
                        useGenericBeam = false;
                        break;
                    }
                    playerMeshSpriteScratch.Clear();
                }
            }
            if (useGenericBeam && !isBeam && part != 33)
            {
                if (prefab != null && unresolvedPlayerMeshes.Count < 30)
                {
                    ulong key = ((ulong)description.template << 32) | (uint)sprite.Collection.GetInstanceID();
                    if (unresolvedPlayerMeshes.Add(key))
                        LogBoth("Teammate mesh asset unresolved: " + description.template + ":" + sprite.Collection.name);
                }
                return;
            }
            // Keep the frame arrays and send list when a piercing effect disappears and returns.
            uint meshId = playerMeshIdCursor.AllocateMeshId();
            if (meshId == 0) return; // Never alias the unversioned 0x7A namespace.
            LocalPlayerMesh captured = tracked != null && recycledBeamMeshes.Count != 0
                ? recycledBeamMeshes.Pop() : null;
            PlayerMeshFrame frame = captured != null ? captured.frame : new PlayerMeshFrame();
            if (useGenericBeam)
            {
                frame.part = 0;
                frame.shot.kind = CompatBeamMeshWire.GenericBeamKind;
                int localGunId = part == 33 ? -1 : ResolveLocalBeamGunIdTracked(projectile, sprite, tracked);
                frame.shot.template = CompatBeamRelayPolicy.ResolveStableWireGunId(pickupWireMap, localGunId);
                frame.shot.module = 0;
                frame.shot.variant = 0;
            }
            else
            {
                frame.part = part;
                frame.shot.kind = description.kind; frame.shot.template = description.template;
                frame.shot.module = description.module; frame.shot.variant = description.variant;
            }
            frame.shot.id = meshId;
            if (captured == null) captured = new LocalPlayerMesh();
            captured.formatFrozen = false; captured.associatedShot = 0; captured.associatedLease = 0;
            captured.RememberSource(description);
            captured.projectile = registered != null ? registered.projectile : projectile;
            captured.sprite = sprite;
            captured.collection = sprite.Collection;
            frame.primaryBeam = primaryBeam;
            captured.frame = frame;
            captured.isBeam = isBeam || part == 33 || useGenericBeam;
            captured.trackedBeam = tracked;
            captured.seenOnBeam = tracked != null;
            captured.isSubSprite = isSubSprite;
            captured.registeringTrail = registered;
            try { localPlayerMeshes.Register(filter, captured); }
            finally { captured.registeringTrail = null; }
        }

        private static bool ReadLocalPlayerMesh(MeshFilter filter, LocalPlayerMesh local)
        {
            tk2dBaseSprite sprite = local.sprite;
            if (filter == null || sprite == null || !filter.gameObject.activeInHierarchy) return false;
            var meshRenderer = sprite.renderer;
            if (meshRenderer == null || (!meshRenderer.enabled && (local.trail == null || !local.trail.particleOnly))) return false;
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
            if (frame.vertices == null || frame.vertices.Length < activeVertices)
            {
                int capacity = Math.Max(activeVertices, frame.vertices != null ? frame.vertices.Length * 2 : 64);
                if (capacity > MaxPlayerMeshVertices) capacity = MaxPlayerMeshVertices;
                frame.vertices = new Vector3[capacity];
                frame.uv = new Vector2[capacity];
                frame.colors = new Color32[capacity];
            }
            playerMeshUvs.CopyTo(0, frame.uv, 0, activeVertices);
            if (playerMeshColors.Count >= activeVertices) playerMeshColors.CopyTo(0, frame.colors, 0, activeVertices);
            else
            {
                Color32 fallbackColor = sprite.color;
                for (int index = 0; index < activeVertices; index++) frame.colors[index] = fallbackColor;
            }
            Transform meshTransform = filter.transform;
            frame.shot.position = meshTransform.position;
            for (int i = 0; i < activeVertices; i++)
            {
                Vector3 vertex = meshTransform.TransformPoint(playerMeshVertices[i]) - frame.shot.position;
                if (!IsFinite(vertex.x) || !IsFinite(vertex.y) || !IsFinite(vertex.z)
                    || Mathf.Abs(vertex.x) >= 511f || Mathf.Abs(vertex.y) >= 511f || Mathf.Abs(vertex.z) >= 511f
                    || !IsFinite(frame.uv[i].x) || !IsFinite(frame.uv[i].y)
                    || frame.uv[i].x < 0f || frame.uv[i].x > 1f || frame.uv[i].y < 0f || frame.uv[i].y > 1f) return false;
                frame.vertices[i] = vertex;
            }
            frame.shot.spriteId = (ushort)sprite.spriteId;
            frame.flags = (byte)((meshRenderer.enabled ? CompatBeamMeshWire.FlagVisible : 0)
                | (meshRenderer.sortingLayerName == "Player" ? 2 : 0));
            if (frame.primaryBeam) frame.flags |= PlayerMeshFlagPrimaryBeam;
            frame.order = meshRenderer.sortingOrder;
            frame.layer = (byte)sprite.gameObject.layer;
            Material material = meshRenderer.sharedMaterial;
            Shader shader = material != null ? material.shader : null;
            if (shader == null) return false;
            string shaderName = shader.name;
            frame.shader = shaderName == "tk2d/CutoutVertexColorTintableTilted" ? (byte)1
                : shaderName == "Brave/LitTk2dCustomFalloffTintableTiltedCutoutEmissive" ? (byte)2 : (byte)0;
            frame.emission = material.HasProperty("_EmissivePower") ? material.GetFloat("_EmissivePower") : 0f;
            // Batch 2 (#10): unconditionally read _BlackBullet and _EmissiveColorPower for all 0x79 meshes.
            frame.blackBullet = material.HasProperty("_BlackBullet") ? material.GetFloat("_BlackBullet") : 0f;
            frame.emissiveColorPower = material.HasProperty("_EmissiveColorPower") ? material.GetFloat("_EmissiveColorPower") : 0f;
            frame.tint = Color.white;
            if (material.HasProperty("_OverrideColor"))
            { frame.flags |= 4; frame.tint = material.GetColor("_OverrideColor"); }
            else if (material.HasProperty("_TintColor"))
            { frame.flags |= 8; frame.tint = material.GetColor("_TintColor"); }
            frame.vertexCount = activeVertices;
            return true;
        }

        private enum LocalMeshRead { Readable, Unknown, Terminal }

        private static LocalMeshRead ReadPlayerMeshLifetime(MeshFilter filter, LocalPlayerMesh local)
        {
            PlayerTrailSource source = local.trail;
            if (source == null) return ReadLocalPlayerMesh(filter, local) ? LocalMeshRead.Readable : LocalMeshRead.Terminal;
            if (!SameTrailBinding(source, filter, local)) return LocalMeshRead.Unknown;
            if (source.component == null) return LocalMeshRead.Terminal; // Unity destroyed, not a missing view.
            Mesh view = filter != null ? filter.sharedMesh : null;
            if (view == null || view.subMeshCount != 1 || view.GetTopology(0) != MeshTopology.Triangles)
                return LocalMeshRead.Unknown;
            if (ReadLocalPlayerMesh(filter, local)) return LocalMeshRead.Readable;
            // Never infer retirement from a pool event, disabled renderer, or raw vertex capacity.
            // The rigidbody captured at Start must actually be destroyed; until then the native
            // component can extend again. Unreadable/malformed topology isn't an empty draw.
            if (source.originalBody != null || filter == null || local.sprite == null || !filter.gameObject.activeInHierarchy
                || local.sprite.renderer == null || !local.sprite.renderer.enabled) return LocalMeshRead.Unknown;
            if (view.vertexCount % 4 != 0) return LocalMeshRead.Unknown;
            view.GetTriangles(playerMeshIndices, 0);
            if (playerMeshIndices.Count % 6 != 0) return LocalMeshRead.Unknown;
            for (int i = 0; i < playerMeshIndices.Count; i++)
                if (playerMeshIndices[i] != 0) return LocalMeshRead.Unknown;
            return LocalMeshRead.Terminal;
        }

        private int ResolveLocalBeamGunId(Projectile projectile)
        {
            return ResolveLocalBeamGunIdTracked(projectile, null, null);
        }

        private int ResolveLocalBeamGunIdTracked(Projectile projectile, tk2dBaseSprite sprite, TrackedLocalBeam tracked)
        {
            if (tracked != null && tracked.gunIdResolved) return tracked.cachedGunId;
            if (projectile == null) return -1;
            int sourceId = PlayerShotSourceId(projectile);
            if (sourceId >= 0)
            {
                if (tracked != null) { tracked.cachedGunId = sourceId; tracked.gunIdResolved = true; }
                return sourceId;
            }
            BeamController beam = tracked != null ? tracked.beam : projectile.GetComponent<BeamController>();
            Gun hostGun = beam != null && beam.Gun != null ? beam.Gun : projectile.PossibleSourceGun;
            // Batch 2 (#10): for DuctTape secondary beams (sourceId < 0), reverse-lookup the
            // merged gun whose beam projectile shares sprite.Collection (cached once per beam).
            if (hostGun != null && hostGun.DuctTapeMergedGunIDs != null && hostGun.DuctTapeMergedGunIDs.Count > 0
                && sprite != null && sprite.Collection != null)
            {
                for (int i = 0; i < hostGun.DuctTapeMergedGunIDs.Count; i++)
                {
                    int mergedId = hostGun.DuctTapeMergedGunIDs[i];
                    Gun mergedGun = PickupObjectDatabase.GetById(mergedId) as Gun;
                    if (mergedGun != null && GunContainsSpriteCollection(mergedGun, sprite.Collection))
                    {
                        if (tracked != null) { tracked.cachedGunId = mergedId; tracked.gunIdResolved = true; }
                        return mergedId;
                    }
                }
            }
            int fallbackId = hostGun != null ? hostGun.PickupObjectId : -1;
            if (tracked != null) { tracked.cachedGunId = fallbackId; tracked.gunIdResolved = true; }
            return fallbackId;
        }

        private static bool GunContainsSpriteCollection(Gun gun, tk2dSpriteCollectionData targetCollection)
        {
            if (gun == null || targetCollection == null) return false;
            if (gun.Volley != null && gun.Volley.projectiles != null)
            {
                for (int m = 0; m < gun.Volley.projectiles.Count; m++)
                {
                    ProjectileModule mod = gun.Volley.projectiles[m];
                    if (mod == null) continue;
                    if (mod.projectiles != null)
                    {
                        for (int p = 0; p < mod.projectiles.Count; p++)
                        {
                            tk2dBaseSprite s = PlayerShotSprite(mod.projectiles[p]);
                            if (s != null && s.Collection == targetCollection) return true;
                        }
                    }
                    if (mod.chargeProjectiles != null)
                    {
                        for (int c = 0; c < mod.chargeProjectiles.Count; c++)
                        {
                            Projectile cp = mod.chargeProjectiles[c] != null ? mod.chargeProjectiles[c].Projectile : null;
                            tk2dBaseSprite s = PlayerShotSprite(cp);
                            if (s != null && s.Collection == targetCollection) return true;
                        }
                    }
                }
            }
            return false;
        }

        // Batch 2 (#12/#10): 0-GC topology-preserving collinear/curvature LOD.
        // Locks first/last quads, segment jumps (sqrDist > 0.04f), and color/UV discontinuities,
        // merging collinear middle quads in-place to fit <= 72 verts (or <= 36 for Tier 1 under >3 beams).
        private static void ApplyLocalMeshTopologyLod(LocalPlayerMesh local, int activeBeamCount)
        {
            if (local == null || local.frame == null || !local.isBeam) return;
            PlayerMeshFrame frame = local.frame;
            int vCount = frame.vertexCount > 0 ? frame.vertexCount : (frame.vertices != null ? frame.vertices.Length : 0);
            int targetVerts = (activeBeamCount > 3 && local.isSubSprite) ? 36 : PlayerMeshChunkVertices;
            if (vCount <= targetVerts || vCount < 12) return;
            int quadCount = vCount / 4;
            int targetQuads = targetVerts / 4;
            if (quadCount <= targetQuads) return;

            Vector3[] verts = frame.vertices;
            Vector2[] uvs = frame.uv;
            Color32[] cols = frame.colors;
            int writeQ = 0;
            for (int q = 0; q < quadCount; q++)
            {
                if (q == 0 || writeQ == 0)
                {
                    if (writeQ != q) CopyQuad(verts, uvs, cols, q, writeQ);
                    writeQ++;
                    continue;
                }
                bool isLast = (q == quadCount - 1);
                int prevBase = (writeQ - 1) * 4;
                int curBase = q * 4;
                Vector3 prevStart = (verts[prevBase] + verts[prevBase + 2]) * 0.5f;
                Vector3 prevEnd = (verts[prevBase + 1] + verts[prevBase + 3]) * 0.5f;
                Vector3 curStart = (verts[curBase] + verts[curBase + 2]) * 0.5f;
                Vector3 curEnd = (verts[curBase + 1] + verts[curBase + 3]) * 0.5f;

                bool canMerge = false;
                if (!isLast && (quadCount - q + writeQ) > targetQuads)
                {
                    float gapSqr = (curStart - prevEnd).sqrMagnitude;
                    if (gapSqr <= 0.04f)
                    {
                        Color32 pc = cols[prevBase];
                        Color32 cc = cols[curBase];
                        if (pc.r == cc.r && pc.g == cc.g && pc.b == cc.b && pc.a == cc.a)
                        {
                            Vector3 d1 = prevEnd - prevStart;
                            Vector3 d2 = curEnd - curStart;
                            float m1 = d1.sqrMagnitude;
                            float m2 = d2.sqrMagnitude;
                            if (m1 > 1e-6f && m2 > 1e-6f)
                            {
                                float dot = Vector3.Dot(d1, d2) / Mathf.Sqrt(m1 * m2);
                                if (dot > 0.998f) canMerge = true;
                            }
                        }
                    }
                }
                if (canMerge)
                {
                    // Stretch previous quad's end vertices (v1, v3) to absorb current quad.
                    verts[prevBase + 1] = verts[curBase + 1];
                    verts[prevBase + 3] = verts[curBase + 3];
                    uvs[prevBase + 1] = uvs[curBase + 1];
                    uvs[prevBase + 3] = uvs[curBase + 3];
                    cols[prevBase + 1] = cols[curBase + 1];
                    cols[prevBase + 3] = cols[curBase + 3];
                }
                else
                {
                    if (writeQ != q) CopyQuad(verts, uvs, cols, q, writeQ);
                    writeQ++;
                }
            }
            frame.vertexCount = writeQ * 4;
        }

        private static void CopyQuad(Vector3[] verts, Vector2[] uvs, Color32[] cols, int srcQ, int dstQ)
        {
            int s = srcQ * 4;
            int d = dstQ * 4;
            for (int k = 0; k < 4; k++)
            {
                verts[d + k] = verts[s + k];
                uvs[d + k] = uvs[s + k];
                cols[d + k] = cols[s + k];
            }
        }

        private static readonly FieldInfo StraightReflection =
            AccessTools.Field(typeof(BasicBeamController), "m_reflectedBeam");
        private static readonly Func<BasicBeamController, bool> StraightCharge = TrackedLocalBeam.ChargeGetter();

        private static bool IsEligibleStraightBeamModel(LocalPlayerMesh local)
        {
            TrackedLocalBeam tracked = local.trackedBeam;
            if (local.frame.vertexCount != 4 || local.isSubSprite || tracked == null
                || tracked.isSubBeam || tracked.reflected || tracked.bodySprite != local.sprite) return false;
            BasicBeamController beam = tracked.beam as BasicBeamController;
            // Unknown API versions fail closed. Never invoke native simulation from this path.
            return beam != null && beam.GetType() == typeof(BasicBeamController)
                && beam.boneType == BasicBeamController.BeamBoneType.Straight
                && StraightCharge != null && !StraightCharge(beam)
                && StraightReflection != null && StraightReflection.GetValue(beam) == null;
        }

        private byte[] BuildPlayerMeshPacket(PlayerMeshFrame frame, int start, int count, LocalPlayerMesh local)
        {
            int totalVerts = frame.vertexCount > 0 ? frame.vertexCount : frame.vertices.Length;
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
                if (start == 0 && count == 4 && totalVerts == 4 && IsEligibleStraightBeamModel(local))
                {
                    byte[] compact = RentPacketBuffer(CompatBeamMeshWire.StraightBytes);
                    if (CompatBeamMeshCodec.TryEncodeStraightBeam(Magic, ProtocolRevision, header,
                        genericBeamEncodeScratch, MaxPeers, compact)) return compact;
                    ReturnPacketBuffer(compact);
                }
                int genericLen = CompatBeamMeshCodec.PacketLength(count);
                byte[] genericPacket = RentPacketBuffer(genericLen);
                int written;
                if (!CompatBeamMeshCodec.TryEncodeChunkSlice(Magic, ProtocolRevision, header,
                    genericBeamEncodeScratch, 0, totalVerts, start, count,
                    MaxPeers, genericPacket, out written))
                {
                    ReturnPacketBuffer(genericPacket);
                    return null;
                }
                return genericPacket;
            }
            int packetLen = PlayerMeshHeaderSize + count * PlayerMeshVertexSize;
            byte[] packet = RentPacketBuffer(packetLen);
            WriteMeshUInt32(packet, 0, Magic);
            packet[4] = MsgPlayerMesh; packet[5] = IsClient ? mySlot : (byte)0;
            packet[6] = (byte)count; packet[7] = ProtocolRevision;
            WriteMeshUInt32(packet, 8, frame.shot.id);
            WriteMeshUInt32(packet, 12, frame.shot.sequence);
            WriteMeshShort(packet, 16, frame.shot.template);
            packet[18] = frame.shot.module; packet[19] = frame.shot.variant;
            packet[20] = frame.shot.kind; packet[21] = frame.part; packet[22] = frame.flags; packet[23] = frame.shader;
            WriteMeshShort(packet, 24, frame.shot.spriteId); WriteMeshShort(packet, 26, totalVerts);
            WriteMeshShort(packet, 28, start); WriteMeshShort(packet, 30, frame.pattern);
            WriteMeshSingle(packet, 32, frame.shot.position.x);
            WriteMeshSingle(packet, 36, frame.shot.position.y);
            WriteMeshSingle(packet, 40, frame.shot.position.z);
            WriteMeshSingle(packet, 44, frame.emission);
            packet[48] = frame.tint.r; packet[49] = frame.tint.g; packet[50] = frame.tint.b; packet[51] = frame.tint.a;
            WriteMeshShort(packet, 52, frame.order);
            packet[54] = frame.layer;
            packet[55] = 0;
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

        private static bool SamePlayerMeshAssetHeader(PlayerMeshFrame a, ref PlayerMeshHeaderLite h)
        {
            return a.shot.template == h.template && a.shot.module == h.module
                && a.shot.variant == h.variant && a.shot.kind == h.kind && a.part == h.part;
        }

        private static bool SameMeshPayload(PlayerMeshFrame stored, PlayerMeshFrame frame, int total)
        {
            int storedTotal = stored.vertexCount > 0 ? stored.vertexCount : (stored.vertices != null ? stored.vertices.Length : 0);
            return SamePlayerMeshAsset(stored, frame) && storedTotal == total
                && stored.pattern == frame.pattern && stored.shot.spriteId == frame.shot.spriteId
                && stored.flags == frame.flags && stored.shader == frame.shader
                && stored.shot.position == frame.shot.position && stored.order == frame.order
                && stored.layer == frame.layer && stored.emission == frame.emission
                && stored.blackBullet == frame.blackBullet && stored.emissiveColorPower == frame.emissiveColorPower
                && stored.tint.r == frame.tint.r && stored.tint.g == frame.tint.g
                && stored.tint.b == frame.tint.b && stored.tint.a == frame.tint.a;
        }

        private static bool SameMeshPayloadHeader(PlayerMeshFrame stored, ref PlayerMeshHeaderLite h)
        {
            int storedTotal = stored.vertexCount > 0 ? stored.vertexCount : (stored.vertices != null ? stored.vertices.Length : 0);
            return SamePlayerMeshAssetHeader(stored, ref h) && storedTotal == h.total
                && stored.pattern == h.pattern && stored.shot.spriteId == h.spriteId
                && stored.flags == h.flags && stored.shader == h.shader
                && stored.shot.position.x == h.position.x && stored.shot.position.y == h.position.y
                && stored.shot.position.z == h.position.z && stored.order == h.order
                && stored.layer == h.layer && stored.emission == h.emission
                && stored.blackBullet == h.blackBullet && stored.emissiveColorPower == h.emissiveColorPower
                && stored.tint.r == h.tint.r && stored.tint.g == h.tint.g
                && stored.tint.b == h.tint.b && stored.tint.a == h.tint.a;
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
                ReturnPlayerMeshFrame(stale);
                return;
            }
            PlayerMeshFrame pending;
            if (!pendingPlayerMeshes.TryGetValue(key, out pending)) return;
            pendingPlayerMeshBytes -= pending.pendingBytes;
            pendingPlayerMeshes.Remove(key);
            ReturnPlayerMeshFrame(pending);
        }

        private static bool SpriteDefMatchesFrameUv(tk2dSpriteDefinition def, CompatBeamMeshFrame frame)
        {
            if (def == null || def.material == null) return false;
            if (frame == null || frame.Vertices == null || frame.VertexCount < 4
                || frame.VertexCount > frame.Vertices.Length) return false;
            if (def.uvs == null || def.uvs.Length == 0) return false;
            float minU = def.uvs[0].x, maxU = minU;
            float minV = def.uvs[0].y, maxV = minV;
            for (int i = 1; i < def.uvs.Length; i++)
            {
                Vector2 u = def.uvs[i];
                if (u.x < minU) minU = u.x;
                if (u.x > maxU) maxU = u.x;
                if (u.y < minV) minV = u.y;
                if (u.y > maxV) maxV = u.y;
            }
            int quadIdx = (frame.VertexCount / 4) / 2;
            int vBase = quadIdx * 4;
            const float eps = 2e-3f;
            for (int k = 0; k < 4; k++)
            {
                CompatBeamVertex v = frame.Vertices[vBase + k];
                if (v.U < minU - eps || v.U > maxU + eps || v.V < minV - eps || v.V > maxV + eps)
                    return false;
            }
            return true;
        }

        private static bool TryExtractAtlasFromProjectile(Projectile proj, ushort spriteId, CompatBeamMeshFrame frame,
            out GenericBeamAtlasEntry entry)
        {
            entry = default(GenericBeamAtlasEntry);
            if (proj == null) return false;
            tk2dBaseSprite sprite = proj.GetComponent<tk2dBaseSprite>();
            if (sprite == null) sprite = proj.GetComponentInChildren<tk2dBaseSprite>(true);
            if (!MatchesBeamAtlas(sprite, spriteId, frame))
            {
                GameActorBleedEffect bleed = proj.AppliesBleed ? proj.bleedEffect : null;
                if (bleed == null || bleed.vfxExplosion == null
                    || bleed.vfxExplosion.GetComponent<HammerOfDawnController>() == null) return false;
                sprite = bleed.vfxExplosion.GetComponent<tk2dBaseSprite>();
                if (!MatchesBeamAtlas(sprite, spriteId, frame)) return false;
            }
            entry.SourceSprite = sprite;
            entry.Collection = sprite.Collection;
            entry.SourceMaterial = sprite.Collection.spriteDefinitions[spriteId].material;
            entry.SourcePrefab = proj;
            return true;
        }

        private static bool MatchesBeamAtlas(tk2dBaseSprite sprite, ushort spriteId, CompatBeamMeshFrame frame)
        {
            return sprite != null && sprite.Collection != null && sprite.Collection.spriteDefinitions != null
                && spriteId < sprite.Collection.spriteDefinitions.Length
                && SpriteDefMatchesFrameUv(sprite.Collection.spriteDefinitions[spriteId], frame);
        }

        private void EnsureGlobalBeamAtlasIndex()
        {
            if (globalBeamAtlasIndexBuilt) return;
            if (PickupObjectDatabase.Instance == null || PickupObjectDatabase.Instance.Objects == null
                || PickupObjectDatabase.Instance.Objects.Count == 0) return;
            globalBeamAtlasIndexBuilt = true;
            globalBeamAtlasPrefabs.Clear();
            HashSet<Projectile> seen = new HashSet<Projectile>();
            var subBeams = genericBeamAtlasCache.subBeams;
            for (int i = 0; i < PickupObjectDatabase.Instance.Objects.Count; i++)
            {
                Gun gun = PickupObjectDatabase.Instance.Objects[i] as Gun;
                if (gun == null) continue;
                if (gun.Volley != null && gun.Volley.projectiles != null)
                {
                    for (int m = 0; m < gun.Volley.projectiles.Count; m++)
                        CollectBeamPrefabsFromModule(gun.Volley.projectiles[m], seen);
                }
                else if (gun.DefaultModule != null)
                {
                    CollectBeamPrefabsFromModule(gun.DefaultModule, seen);
                }
                gun.GetComponents<FireSubBeamSynergyProcessor>(subBeams);
                for (int s = 0; s < subBeams.Count; s++)
                {
                    if (subBeams[s] != null && subBeams[s].SubBeamProjectile != null && seen.Add(subBeams[s].SubBeamProjectile))
                        globalBeamAtlasPrefabs.Add(subBeams[s].SubBeamProjectile);
                }
            }
            subBeams.Clear();
        }

        private void CollectBeamPrefabsFromModule(ProjectileModule mod, HashSet<Projectile> seen)
        {
            if (mod == null) return;
            if (mod.projectiles != null)
            {
                for (int i = 0; i < mod.projectiles.Count; i++)
                {
                    Projectile p = mod.projectiles[i];
                    if (p != null && p.GetComponent<BeamController>() != null && seen.Add(p))
                        globalBeamAtlasPrefabs.Add(p);
                }
            }
            if (mod.chargeProjectiles != null)
            {
                for (int i = 0; i < mod.chargeProjectiles.Count; i++)
                {
                    ProjectileModule.ChargeProjectile cp = mod.chargeProjectiles[i];
                    if (cp != null && cp.Projectile != null && cp.Projectile.GetComponent<BeamController>() != null && seen.Add(cp.Projectile))
                        globalBeamAtlasPrefabs.Add(cp.Projectile);
                }
            }
        }

        // Negative hits are valid only for the UV bounds we actually searched.
        // Keep value fields, not a borrowed frame or its pooled vertex buffer.
        private static bool BeamAtlasMissMatches(ref GenericBeamAtlasEntry.Miss entry, CompatBeamMeshFrame frame)
        {
            int start = (frame.VertexCount / 8) * 4;
            CompatBeamVertex first = frame.Vertices[start];
            float minU = first.U, maxU = first.U, minV = first.V, maxV = first.V;
            for (int i = 1; i < 4; ++i)
            {
                CompatBeamVertex v = frame.Vertices[start + i];
                if (v.U < minU) minU = v.U;
                if (v.U > maxU) maxU = v.U;
                if (v.V < minV) minV = v.V;
                if (v.V > maxV) maxV = v.V;
            }
            bool matches = entry.MinU == minU && entry.MaxU == maxU && entry.MinV == minV && entry.MaxV == maxV;
            entry.MinU = minU;
            entry.MaxU = maxU;
            entry.MinV = minV;
            entry.MaxV = maxV;
            return matches;
        }

        private GenericBeamAtlasEntry ResolveGenericBeamAtlas(ushort wireGunId, ushort spriteId, CompatBeamMeshFrame frame)
        {
            if (frame == null || frame.Vertices == null || frame.VertexCount < 4
                || frame.VertexCount > frame.Vertices.Length) return default(GenericBeamAtlasEntry);
            ulong cacheKey = ((ulong)wireGunId << 16) | spriteId;
            GenericBeamAtlasEntry entry;
            if (genericBeamAtlasCache.TryGetValue(cacheKey, out entry) && entry.SourceSprite != null
                && entry.Collection != null && entry.SourceSprite.Collection == entry.Collection
                && entry.SourceMaterial != null && entry.SourcePrefab != null)
            {
                tk2dSpriteDefinition[] defs = entry.Collection.spriteDefinitions;
                if (defs != null && spriteId < defs.Length && SpriteDefMatchesFrameUv(defs[spriteId], frame)
                    && defs[spriteId].material == entry.SourceMaterial) return entry;
            }
            var misses = genericBeamAtlasCache.misses;
            int slot = (wireGunId ^ spriteId) % misses.Length;
            var miss = misses[slot];
            if (miss.Key == cacheKey && Time.unscaledTime < miss.RetryAt && BeamAtlasMissMatches(ref miss, frame))
                return default(GenericBeamAtlasEntry);

            int localGunId = pickupWireMap != null ? pickupWireMap.FromWirePickupId(wireGunId) : -1;
            Gun gun = localGunId >= 0 ? PickupObjectDatabase.GetById(localGunId) as Gun : null;

            // L1: Direct volley / default module beam prefabs on the resolved gun
            if (gun != null)
            {
                if (gun.Volley != null && gun.Volley.projectiles != null)
                {
                    for (int m = 0; m < gun.Volley.projectiles.Count; m++)
                    {
                        ProjectileModule mod = gun.Volley.projectiles[m];
                        if (mod == null) continue;
                        if (mod.projectiles != null)
                        {
                            for (int p = 0; p < mod.projectiles.Count; p++)
                            {
                                if (TryExtractAtlasFromProjectile(mod.projectiles[p], spriteId, frame, out entry))
                                {
                                    genericBeamAtlasCache[cacheKey] = entry;
                                    return entry;
                                }
                            }
                        }
                        if (mod.chargeProjectiles != null)
                        {
                            for (int c = 0; c < mod.chargeProjectiles.Count; c++)
                            {
                                ProjectileModule.ChargeProjectile cp = mod.chargeProjectiles[c];
                                if (cp != null && TryExtractAtlasFromProjectile(cp.Projectile, spriteId, frame, out entry))
                                {
                                    genericBeamAtlasCache[cacheKey] = entry;
                                    return entry;
                                }
                            }
                        }
                    }
                }
                else if (gun.DefaultModule != null && gun.DefaultModule.projectiles != null)
                {
                    for (int p = 0; p < gun.DefaultModule.projectiles.Count; p++)
                    {
                        if (TryExtractAtlasFromProjectile(gun.DefaultModule.projectiles[p], spriteId, frame, out entry))
                        {
                            genericBeamAtlasCache[cacheKey] = entry;
                            return entry;
                        }
                    }
                }

                // L2: Derived synergy / sub-beam components on the gun
                var subBeams = genericBeamAtlasCache.subBeams;
                gun.GetComponents<FireSubBeamSynergyProcessor>(subBeams);
                for (int s = 0; s < subBeams.Count; s++)
                {
                    if (subBeams[s] != null && TryExtractAtlasFromProjectile(subBeams[s].SubBeamProjectile, spriteId, frame, out entry))
                    {
                        subBeams.Clear();
                        genericBeamAtlasCache[cacheKey] = entry;
                        return entry;
                    }
                }
                subBeams.Clear();
            }

            // L3: Lazy global beam atlas index (only built on L1/L2 miss)
            EnsureGlobalBeamAtlasIndex();
            for (int i = 0; i < globalBeamAtlasPrefabs.Count; i++)
            {
                if (TryExtractAtlasFromProjectile(globalBeamAtlasPrefabs[i], spriteId, frame, out entry))
                {
                    genericBeamAtlasCache[cacheKey] = entry;
                    return entry;
                }
            }

            // L4: White 4x4 fallback for this sample only.
            if (globalBeamAtlasIndexBuilt && pickupWireMap != null)
            {
                miss.Key = cacheKey;
                miss.RetryAt = Time.unscaledTime + 0.5f;
                BeamAtlasMissMatches(ref miss, frame);
                misses[slot] = miss;
            }
            return default(GenericBeamAtlasEntry);
        }

        private Projectile ResolveGenericBeamProjectileForDispersal(CompatBeamMeshFrame frame)
        {
            if (frame == null) return null;
            GenericBeamAtlasEntry entry = ResolveGenericBeamAtlas(frame.Header.WireGunId, frame.Header.SpriteId, frame);
            return entry.SourcePrefab;
        }

        private readonly Dictionary<Mesh, RaidenCurve> raidenCurves = new Dictionary<Mesh, RaidenCurve>();

        private sealed class RaidenCurve
        {
            private readonly List<Vector3> displayed = new List<Vector3>();
            private readonly List<Vector3> target = new List<Vector3>();
            private Vector3 origin;
            private float lastUpdate, remaining;

            public void Retarget(Vector3 nextOrigin, List<Vector3> vertices, ref Bounds bounds)
            {
                float now = Time.unscaledTime;
                int oldQuads = displayed.Count / 4;
                int newQuads = vertices.Count / 4;
                target.Clear();
                target.AddRange(vertices);
                if (oldQuads > 0 && now - lastUpdate < 0.35f)
                {
                    Vector3 shift = origin - nextOrigin;
                    for (int index = 0; index < vertices.Count; index++)
                    {
                        float edge = (index / 4 + (index & 1)) * (float)oldQuads / newQuads;
                        int quad = Math.Min((int)edge, oldQuads - 1);
                        int side = quad * 4 + (index & 2);
                        vertices[index] = shift + Vector3.Lerp(displayed[side], displayed[side + 1], edge - quad);
                        bounds.Encapsulate(vertices[index]);
                    }
                    remaining = Mathf.Clamp(now - lastUpdate, 0.04f, 0.12f);
                }
                else remaining = 0f;
                displayed.Clear();
                displayed.AddRange(vertices);
                origin = nextOrigin;
                lastUpdate = now;
            }

            public void Advance(Mesh mesh, float elapsed)
            {
                if (remaining <= 0f || mesh == null) return;
                float weight = Mathf.Min(1f, elapsed / remaining);
                for (int index = 0; index < displayed.Count; index++)
                    displayed[index] = Vector3.Lerp(displayed[index], target[index], weight);
                remaining -= elapsed;
                mesh.SetVertices(displayed);
            }
        }

        private void PrepareRaidenCurve(Mesh mesh, Vector3 origin, ref Bounds bounds)
        {
            RaidenCurve curve;
            if (!raidenCurves.TryGetValue(mesh, out curve)) raidenCurves.Add(mesh, curve = new RaidenCurve());
            curve.Retarget(origin, uploadMeshVerts, ref bounds);
        }

        private sealed class GenericBeamVisualHandle
        {
            public ulong Key;
            public Mesh Mesh;
            public MeshRenderer Renderer;
            public MaterialPropertyBlock PropBlock;
            public int CachedVertexCount;
            public uint MeshId;
            public byte BeamType;
            public ulong PrimaryBeamGroup;
            public int CachedPattern = -1;
        }

        private sealed class UnityGenericBeamRenderSink : ICompatBeamRenderSink
        {
            private readonly EtgMultiplayerPlugin plugin;

            public UnityGenericBeamRenderSink(EtgMultiplayerPlugin owner)
            {
                plugin = owner;
            }

            // Even on one gun, different beam types can share the same atlas.
            // Suppress the native beam only if this gun has one primary type.
            private byte GenericPrimaryBeamType(ushort wireGunId)
            {
                Gun gun = plugin.ResolveWireGun(wireGunId);
                if (gun == null) return 0;
                byte unique = 0;
                for (int index = 0; index < 256; index++)
                {
                    ProjectileModule module;
                    if (!TryGunShotModule(gun, index, out module)) break;
                    if (module == null) continue;
                    for (int kind = 1; kind <= 2; kind++)
                    {
                        int count = kind == 1 ? (module.projectiles == null ? 0 : module.projectiles.Count) + 1
                            : module.chargeProjectiles == null ? 0 : module.chargeProjectiles.Count;
                        for (int v = 0; v < count; v++)
                        {
                            Projectile p = GunShotProjectileAt(module, kind, v);
                            if (p == null) continue;
                            byte type = PrimaryBeamType(p.GetComponent<BeamController>());
                            if (type == 0) continue;
                            if (unique == 0) unique = type;
                            else if (unique != type) unique = byte.MaxValue;
                        }
                    }
                }
                return unique == byte.MaxValue ? (byte)0 : unique;
            }

            public object Apply(object existingHandle, CompatBeamMeshFrame frame)
            {
                if (!plugin.CanCreateEnemyDummies() || frame == null || frame.VertexCount <= 0)
                    return existingHandle;
                EnsureMeshShaderProps();
                GenericBeamVisualHandle handle = existingHandle as GenericBeamVisualHandle;
                if (handle == null || handle.Renderer == null)
                {
                    if (handle != null)
                    {
                        plugin.ReleasePrimaryBeamMesh(ref handle.PrimaryBeamGroup, handle.MeshId);
                        plugin.raidenCurves.Remove(handle.Mesh);
                        if (handle.Mesh != null) UnityEngine.Object.Destroy(handle.Mesh);
                    }
                    GameObject visual = new GameObject("EtgmGenericBeamMesh_"
                        + frame.Header.Slot + "_" + frame.Header.Id);
                    handle = new GenericBeamVisualHandle { MeshId = frame.Header.Id, Key = PlayerShotKey(frame.Header.Slot, frame.Header.Id) };
                    handle.Mesh = new Mesh();
                    handle.Mesh.name = visual.name;
                    handle.Mesh.hideFlags = HideFlags.DontSave;
                    handle.Mesh.MarkDynamic();
                    visual.AddComponent<MeshFilter>().sharedMesh = handle.Mesh;
                    handle.Renderer = visual.AddComponent<MeshRenderer>();
                    handle.PropBlock = new MaterialPropertyBlock();
                }

                GenericBeamAtlasEntry atlas = plugin.ResolveGenericBeamAtlas(
                    frame.Header.WireGunId, frame.Header.SpriteId, frame);
                bool usingWhiteFallback = atlas.SourceMaterial == null;
                Material sharedMat = usingWhiteFallback
                    ? GetCachedWhiteDefaultMaterial()
                    : plugin.GetOrCreateSharedBeamMaterial(atlas.SourceMaterial, frame.Header.Shader);
                if (sharedMat != null && handle.Renderer.sharedMaterial != sharedMat)
                    handle.Renderer.sharedMaterial = sharedMat;

                Color32 tint = new Color32(frame.Header.TintR, frame.Header.TintG,
                    frame.Header.TintB, frame.Header.TintA);
                bool hasOverride = (frame.Header.Flags & CompatBeamMeshWire.FlagOverrideColor) != 0;
                bool hasTint = (frame.Header.Flags & CompatBeamMeshWire.FlagTintColor) != 0;
                if (!usingWhiteFallback && sharedMat != null)
                {
                    bool needsBlock = frame.Header.Emission != 0f || hasOverride || hasTint
                        || frame.Header.BlackBullet != 0f || frame.Header.EmissiveColorPower != 0f;
                    if (!needsBlock)
                    {
                        handle.Renderer.SetPropertyBlock(null);
                    }
                    else
                    {
                        if (handle.PropBlock == null) handle.PropBlock = new MaterialPropertyBlock();
                        handle.PropBlock.Clear();
                        if (sharedMat.HasProperty(propEmissivePower))
                            handle.PropBlock.SetFloat(propEmissivePower, frame.Header.Emission);
                        if (sharedMat.HasProperty(propBlackBullet))
                            handle.PropBlock.SetFloat(propBlackBullet, frame.Header.BlackBullet);
                        if (sharedMat.HasProperty(propEmissiveColorPower))
                            handle.PropBlock.SetFloat(propEmissiveColorPower, frame.Header.EmissiveColorPower);
                        if (sharedMat.HasProperty(propOverrideColor))
                            handle.PropBlock.SetColor(propOverrideColor, hasOverride ? tint : new Color32(0, 0, 0, 0));
                        if (sharedMat.HasProperty(propTintColor))
                            handle.PropBlock.SetColor(propTintColor, hasTint ? tint : new Color32(255, 255, 255, 255));
                        handle.Renderer.SetPropertyBlock(handle.PropBlock);
                    }
                }
                else
                {
                    handle.Renderer.SetPropertyBlock(null);
                }

                int count = frame.VertexCount;
                uploadMeshVerts.Clear();
                uploadMeshUvs.Clear();
                uploadMeshColors.Clear();
                float minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue;
                float maxX = float.MinValue, maxY = float.MinValue, maxZ = float.MinValue;
                Vector2 whiteUv = new Vector2(0.5f, 0.5f);
                for (int i = 0; i < count; i++)
                {
                    CompatBeamVertex v = frame.Vertices[i];
                    if (v.X < minX) minX = v.X; if (v.X > maxX) maxX = v.X;
                    if (v.Y < minY) minY = v.Y; if (v.Y > maxY) maxY = v.Y;
                    if (v.Z < minZ) minZ = v.Z; if (v.Z > maxZ) maxZ = v.Z;
                    uploadMeshVerts.Add(new Vector3(v.X, v.Y, v.Z));
                    uploadMeshUvs.Add(usingWhiteFallback ? whiteUv : new Vector2(v.U, v.V));
                    if (usingWhiteFallback && (hasTint || hasOverride))
                    {
                        byte r = (byte)((v.R * tint.r) / 255);
                        byte g = (byte)((v.G * tint.g) / 255);
                        byte b = (byte)((v.B * tint.b) / 255);
                        byte a = (byte)((v.A * tint.a) / 255);
                        uploadMeshColors.Add(new Color32(r, g, b, a));
                    }
                    else
                    {
                        uploadMeshColors.Add(new Color32(v.R, v.G, v.B, v.A));
                    }
                }
                Bounds bounds = new Bounds(
                    new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, (minZ + maxZ) * 0.5f),
                    new Vector3(Mathf.Max(0.1f, maxX - minX), Mathf.Max(0.1f, maxY - minY), Mathf.Max(0.1f, maxZ - minZ)));

                if (handle.BeamType == 0 && (frame.Header.Flags & PlayerMeshFlagPrimaryBeam) != 0)
                    handle.BeamType = GenericPrimaryBeamType(frame.Header.WireGunId);
                Vector3 origin = new Vector3(frame.Header.PosX, frame.Header.PosY, frame.Header.PosZ);
                if (handle.BeamType == 1) plugin.PrepareRaidenCurve(handle.Mesh, origin, ref bounds);
                UploadMeshZeroGc(handle.Mesh, uploadMeshVerts, uploadMeshUvs, uploadMeshColors,
                    frame.Header.Pattern, ref handle.CachedVertexCount, ref handle.CachedPattern, bounds);

                handle.Renderer.transform.position = origin;
                handle.Renderer.gameObject.layer = frame.Header.Layer;
                handle.Renderer.sortingLayerName =
                    (frame.Header.Flags & CompatBeamMeshWire.FlagPlayerSortingLayer) != 0 ? "Player" : "Default";
                handle.Renderer.sortingOrder = frame.Header.SortingOrder;
                handle.Renderer.enabled = (frame.Header.Flags & CompatBeamMeshWire.FlagVisible) != 0;
                plugin.BindImpactRenderer(handle.Key, frame.Header.Sequence, usingWhiteFallback ? null : handle.Renderer, handle.Mesh);
                plugin.UpdatePrimaryBeamMesh(ref handle.PrimaryBeamGroup, frame.Header.Slot, handle.MeshId,
                    frame.Header.WireGunId, handle.BeamType, frame.Header.Flags, handle.Renderer);
                return handle;
            }

            public void Destroy(object existingHandle)
            {
                GenericBeamVisualHandle handle = existingHandle as GenericBeamVisualHandle;
                if (handle == null) return;
                plugin.beamImpacts.Remove(handle.Key);
                plugin.ReleasePrimaryBeamMesh(ref handle.PrimaryBeamGroup, handle.MeshId);
                plugin.raidenCurves.Remove(handle.Mesh);
                if (handle.Renderer != null) UnityEngine.Object.Destroy(handle.Renderer.gameObject);
                if (handle.Mesh != null) UnityEngine.Object.Destroy(handle.Mesh);
            }
        }

        private void OnGenericBeamDirty(ulong key, uint generation)
        {
            if (dirtyGenericMeshKeys.Add(key))
            {
                DirtyMeshToken token = default(DirtyMeshToken);
                token.Key = key;
                token.Generation = generation;
                token.IsGeneric = true;
                dirtyRemoteMeshQueue.Enqueue(token);
            }
        }

        private CompatBeamMeshReceiver EnsureGenericBeamReceiver()
        {
            if (genericBeamReceiver == null)
                genericBeamReceiver = new CompatBeamMeshReceiver(new UnityGenericBeamRenderSink(this), OnGenericBeamDirty);
            return genericBeamReceiver;
        }

        // Success includes harmless drops. Publish a relay lease only for a new fragment
        // or a committed frame, never merely because the owner passed validation.
        private bool HandleGenericBeamMesh(byte[] packet, byte kind, out PlayerShotOwnerLease relayLease)
        {
            relayLease = null;
            CompatBeamMeshHeader header;
            int localSlot = IsClient ? mySlot : 0;
            CompatBeamVertex[] quad = kind == CompatBeamMeshWire.StraightBeamKind ? straightQuad : null;
            if (quad != null)
            {
                if (!CompatBeamMeshCodec.TryDecodeStraightBeam(packet, Magic, ProtocolRevision,
                    MaxPeers, localSlot, pickupWireMap, quad, out header)) return false;
            }
            else if (!CompatBeamMeshCodec.TryDecodeHeader(packet, packet.Length, Magic, ProtocolRevision,
                MaxPeers, localSlot, pickupWireMap, out header))
                return false;
            PlayerShotOwnerLease lease;
            if (!TryPlayerShotOwner(header.Slot, IsClient ? myFloor : hostFloorCounter,
                currentEnvelopeBinding, out lease))
                return false;
            if (endedPlayerMeshes.Contains(CompatBeamMeshReceiver.MakeKey(header.Slot, header.Id))) return true;
            int ownerSlot;
            uint beamId;
            bool committed, forwardToPeers;
            if (!EnsureGenericBeamReceiver().IngestDecodedHeader(packet, ref header, quad, SampleArrivalTime(),
                out ownerSlot, out beamId, out committed, out forwardToPeers))
                return false;
            if (forwardToPeers) relayLease = lease;
            if (committed) playerMeshFramesReceived++;
            return true;
        }

        private sealed class RemoteTrailScope
        {
            internal PlayerShotOwnerLease owner;
            internal readonly RemoteTrailBindingBook book = new RemoteTrailBindingBook();
        }
        private RemoteTrailScope[] remoteTrailScopes;

        private bool TrailFallbackSuppressed(PlayerShot shot)
        {
            int slot = shot.frame.owner;
            RemoteTrailScope scope = remoteTrailScopes == null ? null : remoteTrailScopes[slot];
            return (shot.frame.flags & CompatShotShell.FallbackOnly) != 0 && scope != null && ReferenceEquals(scope.owner, shot.ownerLease) && scope.book.IsSuppressed(shot.frame.id)
                && scope.book.MatchesArt(shot.frame.id, RemoteTrailBindingBook.ArtKey(shot.frame.kind,
                    shot.frame.template, shot.frame.module, shot.frame.variant));
        }

        private void SetTrailMeshDisplay(int slot, uint mesh, bool drawable, bool terminal)
        {
            RemoteTrailScope scope = remoteTrailScopes == null ? null : remoteTrailScopes[slot];
            uint id;
            if (scope == null || !scope.book.SetDrawable(mesh, drawable, terminal, out id)) return;
            ulong key = PlayerShotKey(slot, id);
            PlayerShot shot;
            if (!teammateShots.TryGetValue(key, out shot) || !ReferenceEquals(scope.owner, shot.ownerLease)
                || !scope.book.MatchesArt(id, RemoteTrailBindingBook.ArtKey(shot.frame.kind, shot.frame.template,
                    shot.frame.module, shot.frame.variant)) || !PlayerShotRenderCurrent(key, shot) || shot.visual == null
                || shot.visual.renderer == null || !shot.visualPrimed) return;
            shot.suppressFallbackArt = (shot.frame.flags & CompatShotShell.FallbackOnly) != 0 && scope.book.IsSuppressed(id);
            bool visible = (shot.frame.flags & 1) != 0 && !shot.suppressFallbackArt;
            shot.visual.renderer.enabled = visible;
            shot.appliedVisible = visible;
        }

        private bool HandleRoutedPlayerMesh(CompatBeamMeshCodec.TrailPacket route, out PlayerShotOwnerLease relayLease)
        {
            relayLease = null;
            byte[] packet = route.Canonical;
            if (packet == null || packet.Length < CompatBeamMeshWire.HeaderSize) return false;
            PlayerShotOwnerLease owner;
            int slot = packet[5];
            if (slot > MaxPeers || !TryPlayerShotOwner(slot, IsClient ? myFloor : hostFloorCounter,
                currentEnvelopeBinding, out owner)) return false;
            uint mesh = BitConverter.ToUInt32(packet, 8);
            bool ended = endedPlayerMeshes.Contains(PlayerShotKey(slot, mesh));
            // An ordinary packet cannot establish which 77 an earlier 7A retired.
            bool endedAssociation = ended && route.Associated != null && route.ShotId != 0
                && route.SourceLease != 0 && (packet[20] == 1 || packet[20] == 2);
            if (ended && !endedAssociation) return true;
            RemoteTrailScope scope = remoteTrailScopes == null ? null : remoteTrailScopes[slot];
            RemoteTrailBindingBook book = scope != null && ReferenceEquals(scope.owner, owner) ? scope.book : null;
            if (book != null && !book.Allows(mesh, route.ShotId, route.SourceLease))
            {
                meshConflictRejects++;
                return false;
            }
            // Neither invalid geometry nor a duplicate/stale fragment reserves an identity.
            bool ok = HandlePlayerMesh(packet, out relayLease);
            // HandlePlayerMesh validated the legacy header and the current owner before
            // its tombstone return. No render slot, dirty entry or forwarding lease is created.
            if (ok && (endedAssociation || ReferenceEquals(relayLease, owner)))
            {
                if (book == null)
                {
                    if (remoteTrailScopes == null) remoteTrailScopes = new RemoteTrailScope[MaxPeers + 1];
                    scope = new RemoteTrailScope { owner = owner };
                    remoteTrailScopes[slot] = scope;
                    book = scope.book;
                }
                book.Remember(mesh, route.ShotId, route.SourceLease);
                if (route.ShotId != 0 && (packet[20] == 1 || packet[20] == 2))
                    book.RememberArt(route.ShotId, RemoteTrailBindingBook.ArtKey(packet[20],
                        BitConverter.ToUInt16(packet, 16), packet[18], packet[19]));
                if (endedAssociation) SetTrailMeshDisplay(slot, mesh, false, true);
            }
            return ok;
        }

        private bool HandleTransportPlayerMesh(byte[] packet, out PlayerShotOwnerLease relayLease)
        {
            // On the client, the authenticated transport peer is the host, not the
            // originating player named by the floor envelope. Never infer capability by slot.
            Peer host;
            if (IsClient && TeamEntryWire.AssociationTransportReady && peers.TryGetValue(manualPeer, out host)
                && host.associatedMeshes)
            {
                relayLease = null;
                CompatBeamMeshCodec.TrailPacket route;
                if (!CompatBeamMeshCodec.TryReadRoute(true, packet, IsCompletePlayerMesh, out route)) return false;
                return HandleRoutedPlayerMesh(route, out relayLease);
            }
            if (packet != null && packet.Length > 20 && packet[20] == 5) { relayLease = null; return false; }
            return HandlePlayerMesh(packet, out relayLease);
        }

        private bool HandlePlayerMesh(byte[] packet, out PlayerShotOwnerLease relayLease)
        {
            relayLease = null;
            if (packet != null && packet.Length > 20 && packet[20] == CompatBeamMeshWire.ImpactKind)
                return HandleBeamImpact(packet, out relayLease);
            byte packetKind;
            if (CompatBeamMeshCodec.TryPeekPacketKind(packet, out packetKind)
                && (packetKind == CompatBeamMeshWire.StraightBeamKind || packetKind == CompatBeamMeshWire.GenericBeamKind))
                return HandleGenericBeamMesh(packet, packetKind, out relayLease);
            if (!IsCompletePlayerMesh(packet)) return false;
            int slot = packet[5], count = packet[6], start = BitConverter.ToUInt16(packet, 28);
            if (slot > MaxPeers || slot == (IsClient ? mySlot : 0)) return false;

            PlayerMeshHeaderLite h = default(PlayerMeshHeaderLite);
            h.slot = slot; h.count = count; h.start = start;
            h.id = BitConverter.ToUInt32(packet, 8);
            h.sequence = BitConverter.ToUInt32(packet, 12);
            h.template = BitConverter.ToUInt16(packet, 16); h.module = packet[18]; h.variant = packet[19];
            h.kind = packet[20]; h.part = packet[21]; h.flags = packet[22]; h.shader = packet[23];
            h.spriteId = BitConverter.ToUInt16(packet, 24);
            h.total = BitConverter.ToUInt16(packet, 26);
            h.pattern = BitConverter.ToUInt16(packet, 30);
            h.position = new Vector3(BitConverter.ToSingle(packet, 32), BitConverter.ToSingle(packet, 36),
                BitConverter.ToSingle(packet, 40));
            h.emission = BitConverter.ToSingle(packet, 44);
            h.tint = new Color32(packet[48], packet[49], packet[50], packet[51]);
            h.order = BitConverter.ToInt16(packet, 52);
            h.layer = packet[54];
            h.blackBullet = BitConverter.ToSingle(packet, 56);
            h.emissiveColorPower = BitConverter.ToSingle(packet, 60);

            if (h.id == 0 || h.sequence == 0 || h.kind < 1 || h.kind > 2 || h.part > 33
                || (h.flags & ~CompatBeamMeshWire.AllowedFlagsMask) != 0 || h.shader > 2 || !ValidQuadPattern(h.pattern)
                || !IsFinite(h.position.x) || !IsFinite(h.position.y) || !IsFinite(h.position.z)
                || h.position.sqrMagnitude > 1e10f || !IsFinite(h.emission) || Mathf.Abs(h.emission) > 50000f
                || !IsFinite(h.blackBullet) || Mathf.Abs(h.blackBullet) > 50000f
                || !IsFinite(h.emissiveColorPower) || Mathf.Abs(h.emissiveColorPower) > 50000f
                || h.layer > 31 || packet[55] != 0) return false;
            int totalChunks = (h.total + PlayerMeshChunkVertices - 1) / PlayerMeshChunkVertices;
            int chunk = h.start / PlayerMeshChunkVertices;
            if (totalChunks <= 0 || totalChunks > 64 || chunk < 0 || chunk >= totalChunks) return false;

            PlayerShotOwnerLease lease;
            if (!TryPlayerShotOwner(slot, IsClient ? myFloor : hostFloorCounter,
                currentEnvelopeBinding, out lease)) return false;
            ulong key = PlayerShotKey(slot, h.id);
            if (endedPlayerMeshes.Contains(key)) return true;

            PlayerMeshFrame pending, superseded, stored = null;
            pendingPlayerMeshes.TryGetValue(key, out pending);
            supersededPlayerMeshes.TryGetValue(key, out superseded);
            bool inSuperseded = false;
            if (pending != null && pending.shot.sequence == h.sequence) stored = pending;
            else if (superseded != null && superseded.shot.sequence == h.sequence)
            { stored = superseded; inSuperseded = true; }

            ulong chunkBit = 1UL << chunk;
            PlayerMeshFrame frame;
            if (stored != null)
            {
                bool duplicate = (stored.receivedMask & chunkBit) != 0UL;
                if (!SameMeshPayloadHeader(stored, ref h)
                    || (duplicate && !SameMeshFragment(stored, packet, start, count)))
                {
                    // Reject the entire sequence. A conflict in the older slot must
                    // not reopen a newer rejection, including across sequence wrap.
                    ReleaseMeshSlot(key, inSuperseded);
                    uint rejected;
                    if (rejectedMeshSequences.TryGetValue(key, out rejected)
                        ? unchecked((int)(h.sequence - rejected)) > 0
                        : rejectedMeshSequences.Count < CompatBeamMeshWire.MaxRejectedEntries)
                        rejectedMeshSequences[key] = h.sequence;
                    meshConflictRejects++;
                    return false;
                }
                if (duplicate) return true;
                frame = stored;
            }
            else
            {
                RemotePlayerMesh rendered;
                bool hasRendered = teammateMeshes.TryGetValue(key, out rendered);
                if (hasRendered && !SamePlayerMeshAssetHeader(rendered.frame, ref h)) return true;
                uint rejected;
                if (rejectedMeshSequences.TryGetValue(key, out rejected)
                    && unchecked((int)(h.sequence - rejected)) <= 0) return true;
                uint newest = pending != null ? pending.shot.sequence
                    : superseded != null ? superseded.shot.sequence : 0u;
                if (newest != 0u && unchecked((int)(h.sequence - newest)) < 0) return true;
                if (pending == null && superseded == null && hasRendered
                    && unchecked((int)(h.sequence - rendered.frame.shot.sequence)) <= 0) return true;
                if (pendingPlayerMeshes.Count >= CompatBeamMeshWire.MaxPendingFrames
                    || (!hasRendered && !CompatBeamMeshWire.CanAdmit(teammateMeshes, slot))) return false;
                int frameBytes = h.total * PlayerMeshVertexBytes;
                if (pendingPlayerMeshBytes + supersededPlayerMeshBytes + frameBytes > MaxPendingPlayerMeshBytes) return false;

                frame = RentPlayerMeshFrame();
                frame.shot.owner = h.slot; frame.shot.id = h.id; frame.shot.sequence = h.sequence;
                frame.shot.template = h.template; frame.shot.module = h.module; frame.shot.variant = h.variant;
                frame.shot.kind = h.kind; frame.part = h.part; frame.flags = h.flags; frame.shader = h.shader;
                frame.shot.spriteId = h.spriteId; frame.pattern = h.pattern; frame.shot.position = h.position;
                frame.emission = h.emission; frame.tint = h.tint; frame.order = h.order; frame.layer = h.layer;
                frame.blackBullet = h.blackBullet; frame.emissiveColorPower = h.emissiveColorPower;

                tk2dBaseSprite source = ResolvePlayerMeshSprite(frame);
                if (source == null || source.Collection == null || frame.shot.spriteId >= source.Collection.spriteDefinitions.Length)
                {
                    ReturnPlayerMeshFrame(frame);
                    return false;
                }
                frame.sourceSprite = source;
                RentFrameVertexArrays(frame, h.total);
                frame.receivedMask = 0UL;
                frame.totalChunks = totalChunks;
                frame.chunks = 0;
                frame.pendingBytes = frameBytes;
                if (pending == null)
                {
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
                    supersededPlayerMeshes.Remove(key);
                    supersededPlayerMeshBytes -= superseded.pendingBytes;
                    ReturnPlayerMeshFrame(superseded);
                    supersededMeshEvictions++;
                }
                if (pending != null)
                {
                    pendingPlayerMeshes.Remove(key);
                    pendingPlayerMeshBytes -= pending.pendingBytes;
                    supersededPlayerMeshes[key] = pending;
                    supersededPlayerMeshBytes += pending.pendingBytes;
                }
                frame.pendingSince = Time.unscaledTime;
                pendingPlayerMeshes[key] = frame;
                pendingPlayerMeshBytes += frameBytes;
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
            frame.shot.lastPacket = SampleArrivalTime();
            frame.receivedMask |= chunkBit;
            frame.chunks++;
            if (frame.chunks != frame.totalChunks)
            {
                relayLease = lease;
                return true;
            }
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
                if (superseded != null && superseded != frame)
                {
                    supersededPlayerMeshes.Remove(key);
                    supersededPlayerMeshBytes -= superseded.pendingBytes;
                    ReturnPlayerMeshFrame(superseded);
                }
            }
            RemotePlayerMesh remote;
            if (teammateMeshes.TryGetValue(key, out remote)
                && unchecked((int)(frame.shot.sequence - remote.frame.shot.sequence)) <= 0)
            {
                ReturnPlayerMeshFrame(frame);
                meshStaleCompletions++;
                return true;
            }
            // Compute local bounds once on frame completion so UploadMeshZeroGc avoids RecalculateBounds()
            float minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue, maxZ = float.MinValue;
            int vCount = frame.vertexCount > 0 ? frame.vertexCount : frame.vertices.Length;
            for (int i = 0; i < vCount; i++)
            {
                Vector3 v = frame.vertices[i];
                if (v.x < minX) minX = v.x; if (v.x > maxX) maxX = v.x;
                if (v.y < minY) minY = v.y; if (v.y > maxY) maxY = v.y;
                if (v.z < minZ) minZ = v.z; if (v.z > maxZ) maxZ = v.z;
            }
            frame.boundsCenter = new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, (minZ + maxZ) * 0.5f);
            frame.boundsSize = new Vector3(Mathf.Max(0.1f, maxX - minX), Mathf.Max(0.1f, maxY - minY), Mathf.Max(0.1f, maxZ - minZ));

            if (remote == null)
            {
                // A partial reserves reassembly bytes, not a rendered slot. Another
                // ID may have taken the last slot; do not relay this completion.
                if (!CompatBeamMeshWire.CanAdmit(teammateMeshes, slot))
                {
                    ReturnPlayerMeshFrame(frame);
                    return false;
                }
                remote = RentRemotePlayerMesh();
                Projectile prefab = ResolvePlayerShotPrefab(frame.shot);
                BeamController beam = prefab != null ? prefab.GetComponent<BeamController>() : null;
                remote.isPersistentBeam = frame.part == 33 || beam != null;
                remote.beamType = frame.part == 33 ? (byte)0 : PrimaryBeamType(beam);
                teammateMeshes[key] = remote;
            }
            else if (remote.frame != null && remote.frame != frame)
            {
                ReturnPlayerMeshFrame(remote.frame);
            }
            remote.frame = frame;
            remote.generation = ++remoteMeshGenerationCounter;
            if (dirtyStandardMeshKeys.Add(key))
            {
                DirtyMeshToken token = default(DirtyMeshToken);
                token.Key = key;
                token.Generation = remote.generation;
                token.IsGeneric = false;
                dirtyRemoteMeshQueue.Enqueue(token);
            }
            playerMeshFramesReceived++;
            relayLease = lease;
            return true;
        }

        private RemotePlayerMesh RentRemotePlayerMesh()
        {
            while (remoteBeamVisualPool.Count > 0)
            {
                RemotePlayerMesh pooled = remoteBeamVisualPool.Pop();
                if (pooled != null && pooled.renderer != null && pooled.mesh != null)
                {
                    pooled.frame = null;
                    pooled.sourceMaterial = null;
                    pooled.cachedVertexCount = 0;
                    pooled.cachedPattern = -1;
                    pooled.uploadedGeneration = 0;
                    pooled.isPersistentBeam = false;
                    pooled.renderer.gameObject.SetActive(true);
                    return pooled;
                }
                if (pooled != null) DestroyPlayerMeshVisual(pooled);
            }
            return new RemotePlayerMesh();
        }

        private void ApplyPlayerMeshVisual(RemotePlayerMesh remote)
        {
            if (!CanCreateEnemyDummies() || remote == null || remote.frame == null) return;
            EnsureMeshShaderProps();
            PlayerMeshFrame frame = remote.frame;
            tk2dBaseSprite source = frame.sourceSprite;
            if (source == null || source.Collection == null || frame.shot.spriteId >= source.Collection.spriteDefinitions.Length)
            {
                source = ResolvePlayerMeshSprite(frame);
                frame.sourceSprite = source;
            }
            if (source == null || source.Collection == null || frame.shot.spriteId >= source.Collection.spriteDefinitions.Length) return;
            Material sourceMaterial = source.Collection.spriteDefinitions[frame.shot.spriteId].material;
            if (sourceMaterial == null) return;
            if (remote.renderer == null)
            {
                if (remote.mesh != null)
                {
                    raidenCurves.Remove(remote.mesh);
                    UnityEngine.Object.Destroy(remote.mesh);
                    remote.mesh = null;
                }
                GameObject visual = new GameObject("EtgmTeammateMesh_" + frame.shot.owner + "_" + frame.shot.id);
                visual.layer = source.gameObject.layer;
                remote.mesh = new Mesh();
                remote.mesh.name = visual.name;
                remote.mesh.hideFlags = HideFlags.DontSave;
                remote.mesh.MarkDynamic();
                visual.AddComponent<MeshFilter>().sharedMesh = remote.mesh;
                remote.renderer = visual.AddComponent<MeshRenderer>();
                remote.cachedVertexCount = 0;
                remote.cachedPattern = -1;
            }
            Material sharedMat = GetOrCreateSharedBeamMaterial(sourceMaterial, frame.shader);
            if (sharedMat != null && remote.renderer.sharedMaterial != sharedMat)
                remote.renderer.sharedMaterial = sharedMat;

            bool hasOverride = (frame.flags & 4) != 0;
            bool hasTint = (frame.flags & 8) != 0;
            bool needsBlock = frame.emission != 0f || hasOverride || hasTint
                || frame.blackBullet != 0f || frame.emissiveColorPower != 0f;
            if (!needsBlock)
            {
                remote.renderer.SetPropertyBlock(null);
            }
            else
            {
                if (remote.propBlock == null) remote.propBlock = new MaterialPropertyBlock();
                remote.propBlock.Clear();
                if (sharedMat != null)
                {
                    if (sharedMat.HasProperty(propEmissivePower))
                        remote.propBlock.SetFloat(propEmissivePower, frame.emission);
                    if (sharedMat.HasProperty(propBlackBullet))
                        remote.propBlock.SetFloat(propBlackBullet, frame.blackBullet);
                    if (sharedMat.HasProperty(propEmissiveColorPower))
                        remote.propBlock.SetFloat(propEmissiveColorPower, frame.emissiveColorPower);
                    if (sharedMat.HasProperty(propOverrideColor))
                        remote.propBlock.SetColor(propOverrideColor, hasOverride ? frame.tint : new Color32(0, 0, 0, 0));
                    if (sharedMat.HasProperty(propTintColor))
                        remote.propBlock.SetColor(propTintColor, hasTint ? frame.tint : new Color32(255, 255, 255, 255));
                }
                remote.renderer.SetPropertyBlock(remote.propBlock);
            }

            int vertexCount = frame.vertexCount > 0 ? frame.vertexCount : (frame.vertices != null ? frame.vertices.Length : 0);
            if (vertexCount <= 0 || vertexCount % 4 != 0) return;
            uploadMeshVerts.Clear();
            uploadMeshUvs.Clear();
            uploadMeshColors.Clear();
            for (int i = 0; i < vertexCount; i++)
            {
                uploadMeshVerts.Add(frame.vertices[i]);
                uploadMeshUvs.Add(frame.uv[i]);
                uploadMeshColors.Add(frame.colors[i]);
            }
            Bounds bounds = new Bounds(frame.boundsCenter, frame.boundsSize);
            if (remote.beamType == 1 && ((frame.flags & PlayerMeshFlagPrimaryBeam) != 0 || vertexCount == 4))
                PrepareRaidenCurve(remote.mesh, frame.shot.position, ref bounds);
            UploadMeshZeroGc(remote.mesh, uploadMeshVerts, uploadMeshUvs, uploadMeshColors,
                frame.pattern, ref remote.cachedVertexCount, ref remote.cachedPattern, bounds);

            remote.renderer.transform.position = frame.shot.position;
            remote.renderer.gameObject.layer = frame.layer;
            remote.renderer.sortingLayerName = (frame.flags & 2) != 0
                ? "Player"
                : (source.renderer != null ? source.renderer.sortingLayerName : "Default");
            remote.renderer.sortingOrder = frame.order;
            remote.renderer.enabled = (frame.flags & 1) != 0;
            BindImpactRenderer(PlayerShotKey(frame.shot.owner, frame.shot.id), frame.shot.sequence,
                sharedMat != null && remote.renderer.sharedMaterial == sharedMat ? remote.renderer : null, remote.mesh);
            if (!remote.renderer.enabled && !remote.isPersistentBeam)
            {
                TrailController trail = source.GetComponent<TrailController>();
                if (!ReferenceEquals(remote.trailParticles, trail))
                {
                    remote.trailParticles = trail;
                    remote.trailEmitted = 0;
                }
                remote.trailLimit = 0;
                if (trail != null && trail.UsesDispersalParticles && trail.DispersalParticleSystemPrefab != null)
                {
                    float length = 0f;
                    for (int index = 0; index < vertexCount; index += 4)
                        length += 0.5f * Vector3.Distance(frame.vertices[index] + frame.vertices[index + 2],
                            frame.vertices[index + 1] + frame.vertices[index + 3]);
                    remote.trailLimit = Mathf.CeilToInt(length * trail.DispersalDensity);
                }
            }
            if (remoteTrailScopes != null)
                SetTrailMeshDisplay(frame.shot.owner, frame.shot.id,
                    remote.renderer.enabled && sharedMat != null && remote.renderer.sharedMaterial == sharedMat
                    && remote.renderer.gameObject.activeInHierarchy && PlayerShotHasIndexedMesh(remote.mesh),
                    !remote.renderer.enabled);
            UpdatePrimaryBeamMesh(ref remote.primaryBeamGroup, frame.shot.owner, frame.shot.id,
                frame.shot.template, remote.beamType, frame.flags, remote.renderer);
        }

        private void RelayPlayerMeshPacket(byte[] packet, PeerHandle source, bool ending)
        {
            Peer peer;
            if (!peers.TryGetValue(source, out peer) || peer.assignedSlot <= 0) return;
            byte[] canonical = RentPacketBuffer(packet.Length);
            try
            {
                Buffer.BlockCopy(packet, 0, canonical, 0, packet.Length);
                canonical[5] = (byte)peer.assignedSlot;
                // Authenticate the sending connection before reading its optional trailer.
                // Older/unassociated sources stay canonical for *all* destinations.
                CompatBeamMeshCodec.TrailPacket route = default(CompatBeamMeshCodec.TrailPacket);
                route.Canonical = canonical;
                if (!ending && canonical.Length > 20 && canonical[20] == 5
                    && (!TeamEntryWire.AssociationTransportReady || !CompatBeamMeshCodec.TryReadRoute(
                        peer.associatedMeshes, canonical, IsCompletePlayerMesh, out route))) return;
                PlayerShotOwnerLease lease;
                bool handled = ending ? HandlePlayerMeshEnds(canonical, out lease)
                    : TeamEntryWire.AssociationTransportReady && peer.associatedMeshes
                        ? HandleRoutedPlayerMesh(route, out lease) : HandlePlayerMesh(route.Canonical, out lease);
                // A valid role-1 fragment following a known End carries the missing
                // association, not a live mesh. Repeat the existing End to modern
                // destinations only; never put retired drawable geometry back on the other channel.
                bool terminalProof = handled && lease == null && !ending && route.Associated != null
                    && (route.Canonical[20] == 1 || route.Canonical[20] == 2)
                    && endedPlayerMeshes.Contains(PlayerShotKey(peer.assignedSlot, BitConverter.ToUInt32(route.Canonical, 8)))
                    && TryPlayerShotOwner(peer.assignedSlot, IsClient ? myFloor : hostFloorCounter, currentEnvelopeBinding, out lease);
                bool forwardToPeers = handled && lease != null;
                if (!forwardToPeers) return;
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
                byte[] wrapped = EnvelopeCodec.RentForSend(route.Canonical, route.Canonical.Length, WireProtocol.ScopeFloor,
                    (ushort)lease.floor, lease.epoch, lease.session, lease.binding);
                try
                {
                    foreach (Peer recipient in peers.Values)
                    {
                        if (recipient == peer || recipient.assignedSlot <= 0) continue;
                        if (terminalProof)
                        {
                            if (!recipient.associatedMeshes) continue;
                            byte[] end = RentPacketBuffer(12);
                            try
                            {
                                Buffer.BlockCopy(route.Canonical, 0, end, 0, 12);
                                end[4] = MsgPlayerMeshEnds; end[6] = 1;
                                byte[] proof = EnvelopeCodec.RentForSend(end, 12, WireProtocol.ScopeFloor,
                                    (ushort)lease.floor, lease.epoch, lease.session, lease.binding);
                                try { SendTo(proof, recipient.handle); }
                                finally { EnvelopeCodec.ReturnAfterSend(proof); }
                            }
                            finally { ReturnPacketBuffer(end); }
                            continue;
                        }
                        byte[] selected = route.ForRecipient(recipient.associatedMeshes);
                        if (ReferenceEquals(selected, route.Canonical)) { SendTo(wrapped, recipient.handle); continue; }
                        byte[] extended = EnvelopeCodec.RentForSend(selected, selected.Length, WireProtocol.ScopeFloor,
                            (ushort)lease.floor, lease.epoch, lease.session, lease.binding);
                        try { SendTo(extended, recipient.handle); }
                        finally { EnvelopeCodec.ReturnAfterSend(extended); }
                    }
                }
                finally { EnvelopeCodec.ReturnAfterSend(wrapped); }
            }
            finally { ReturnPacketBuffer(canonical); }
        }

        private void ForgetLocalPlayerMesh(MeshFilter filter)
        {
            // #304 P2 F1: counted before the TryGetValue early return. P2 keeps no per-MeshFilter
            // state of its own; the MeshFilter cache cleared here is localPlayerMeshes itself.
            if (perfP2Patched) PerfP2MeshForgets++;
            LocalPlayerMesh local;
            if (!localPlayerMeshes.TryGetValue(filter, out local)) return;
            if (pendingPlayerMeshEnds.Count == 0)
                playerMeshTimer = Mathf.Min(playerMeshTimer, 0.016f);
            if (SameTrailBinding(local.trail, filter, local)) { local.trail.closed = true; local.trail.binding = null; }
            pendingPlayerMeshEnds[local.frame.shot.id] = Time.unscaledTime + 1f;
            if (local.queuedBytes > 0)
            {
                meshQueuedSendBytes -= local.queuedBytes;
                if (meshQueuedSendBytes < 0) meshQueuedSendBytes = 0;
                local.queuedBytes = 0;
            }
            ReturnSendQueueBuffers(local);
            localPlayerMeshes.Unregister(filter, local);
            if (local.trackedBeam != null && recycledBeamMeshes.Count < MaxLiveBeamChildren)
            {
                local.projectile = null;
                local.sprite = null;
                local.collection = null;
                local.trackedBeam = null;
                local.sentChunks = 0;
                local.hasSignature = local.dirty = local.seenOnBeam = false;
                local.queuedAt = local.lastFullSendAttemptAt = local.dirtySince = 0f;
                local.frame.vertexCount = 0;
                local.frame.shot.sequence = 0;
                recycledBeamMeshes.Push(local);
            }
        }

        private void ForgetDestroyedPlayerShot(Projectile projectile)
        {
            PlayerShot shot;
            if (!ReferenceEquals(projectile, null) && localPlayerShots.TryGetValue(projectile, out shot)
                && ReferenceEquals(shot.frame.projectile, projectile) && shot.frame.id != 0 && shot.productionLease != 0)
                foreach (var pair in localPlayerTrails)
                {
                    PlayerTrailSource s = pair.Value;
                    if (s.phase == PlayerTrailSource.Phase.DetachedVerifiedAwaitingGeometry
                        && ReferenceEquals(s.projectile, projectile) && s.shotId == shot.frame.id
                        && s.lease == shot.productionLease) s.originalEnded = true;
                }
            ForgetLocalPlayerShot(projectile);
        }

        private void ForgetReusedPlayerMeshes(Projectile projectile)
        {
            // #304 P2 F1: the trail-sprite memo must be invalidated before ANY early return, so a
            // pooled projectile that owns no registered local mesh still cannot keep a stale memo
            // (counter: PerfP2ReuseInvalidations in PerfP2Receipt).
            startingTrails.EndBorrow(projectile);
            localPlayerTrails.owners.EndBorrow(projectile);
            if (perfP2Patched) PerfP2ForgetTrailSprites(projectile);
            var local = localPlayerMeshes.First(projectile);
            while (local != null)
            {
                var next = local.nextOwned;
                if (!(SameTrailBinding(local.trail, local.ownerFilter, local) && local.trail.component != null))
                    ForgetLocalPlayerMesh(local.ownerFilter);
                local = next;
            }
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
                SetTrailMeshDisplay(slot, id, false, true);
                // Plan 8.4 step 6: an ending releases both in-flight slots and
                // the rendered mesh, so no late fragment can keep counting
                // bytes or resurrect the beam.
                PlayerMeshFrame pendingFrame, supersededFrame;
                if (pendingPlayerMeshes.TryGetValue(key, out pendingFrame))
                {
                    pendingPlayerMeshBytes -= pendingFrame.pendingBytes;
                    pendingPlayerMeshes.Remove(key);
                    ReturnPlayerMeshFrame(pendingFrame);
                }
                if (supersededPlayerMeshes.TryGetValue(key, out supersededFrame))
                {
                    supersededPlayerMeshBytes -= supersededFrame.pendingBytes;
                    supersededPlayerMeshes.Remove(key);
                    ReturnPlayerMeshFrame(supersededFrame);
                }
                RemotePlayerMesh endingRemote;
                if (teammateMeshes.TryGetValue(key, out endingRemote) && endingRemote != null && endingRemote.frame != null)
                {
                    float age = Time.unscaledTime - endingRemote.frame.shot.lastPacket;
                    if (age <= 0.35f && endingRemote.frame.vertices != null)
                    {
                        int vCount = endingRemote.frame.vertexCount > 0
                            ? endingRemote.frame.vertexCount
                            : endingRemote.frame.vertices.Length;
                        Projectile prefab = ResolvePlayerShotPrefab(endingRemote.frame.shot);
                        remoteDispersalEmitter.TryEmitDestructionBurst(this, prefab,
                            endingRemote.frame.shot.position, endingRemote.frame.vertices, vCount, age);
                    }
                }
                DestroyPlayerMesh(key);
                if (genericBeamReceiver != null)
                {
                    CompatBeamMeshFrame gFrame;
                    float gLastPacket;
                    if (genericBeamReceiver.TryGetActiveFrameWithLastPacket(key, out gFrame, out gLastPacket))
                    {
                        float gAge = Time.unscaledTime - gLastPacket;
                        if (gAge <= 0.35f)
                            remoteDispersalEmitter.TryEmitGenericDestructionBurst(this, gFrame, gAge);
                    }
                    genericBeamReceiver.EndBeam(slot, id);
                }
            }
            return true;
        }

        private void RetirePlayerMeshes(int slot)
        {
            if (beamImpacts.Count != 0)
                foreach (ulong key in new List<ulong>(beamImpacts.Keys))
                    if ((int)(key >> 32) == slot) beamImpacts.Remove(key);
            if (remoteTrailScopes != null && slot >= 0 && slot < remoteTrailScopes.Length) remoteTrailScopes[slot] = null;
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
            {
                if ((int)(pair.Key >> 32) == slot)
                {
                    teammateMeshes.Remove(pair.Key);
                    dirtyStandardMeshKeys.Remove(pair.Key);
                }
            }
            foreach (KeyValuePair<ulong, RemotePlayerMesh> pair in retiring)
                if ((int)(pair.Key >> 32) == slot) RecycleOrDestroyPlayerMeshVisual(pair.Value);
        }

        private void DestroyPlayerMesh(ulong key)
        {
            beamImpacts.Remove(key);
            RemotePlayerMesh remote;
            if (!teammateMeshes.TryGetValue(key, out remote)) return;
            if (remote.frame != null) SetTrailMeshDisplay(remote.frame.shot.owner, remote.frame.shot.id, false, true);
            teammateMeshes.Remove(key);
            dirtyStandardMeshKeys.Remove(key);
            RecycleOrDestroyPlayerMeshVisual(remote);
        }

        private void RecycleOrDestroyPlayerMeshVisual(RemotePlayerMesh remote)
        {
            if (remote == null) return;
            if (!ReferenceEquals(remote.mesh, null)) raidenCurves.Remove(remote.mesh);
            remote.generation = ++remoteMeshGenerationCounter;
            if (remote.frame != null)
            {
                ReleasePrimaryBeamMesh(ref remote.primaryBeamGroup, remote.frame.shot.id);
                ReturnPlayerMeshFrame(remote.frame);
                remote.frame = null;
            }
            remote.sourceMaterial = null;
            remote.trailParticles = null;
            remote.trailLimit = remote.trailEmitted = 0;
            if (remote.renderer != null && remote.mesh != null && remoteBeamVisualPool.Count < MaxPooledRemoteVisuals)
            {
                remote.renderer.enabled = false;
                remote.renderer.SetPropertyBlock(null);
                remote.renderer.gameObject.SetActive(false);
                remoteBeamVisualPool.Push(remote);
                return;
            }
            DestroyPlayerMeshVisual(remote);
        }

        private static void DestroyPlayerMeshVisual(RemotePlayerMesh remote)
        {
            if (remote == null) return;
            if (remote.renderer != null) UnityEngine.Object.Destroy(remote.renderer.gameObject);
            if (remote.mesh != null) UnityEngine.Object.Destroy(remote.mesh);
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
                int vCount = frame.vertexCount > 0 ? frame.vertexCount : (frame.vertices != null ? frame.vertices.Length : 0);
                hash = (hash ^ vCount) * 1099511628211L;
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
                for (int i = 0; i < vCount; i++)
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
            int vCount = frame.vertexCount > 0 ? frame.vertexCount : (frame.vertices != null ? frame.vertices.Length : 0);
            if (vCount <= 0) return;

            float refreshInterval = local.isBeam || frame.part == 33 ? 0.35f : 0.25f;
            if (local.isSubSprite && localBeamRegistry.Count > 3 && local.hasSignature
                && (frame.shot.position - local.lastSentOrigin).sqrMagnitude < 0.0025f
                && Time.unscaledTime - local.lastFullSendAttemptAt < 0.25f)
            {
                meshSkippedUnchanged++;
                local.dirty = false;
                return;
            }

            long signature = MeshWireSignature(frame);
            if (local.sendQueue.Count == 0)
            {
                if (local.hasSignature && local.signature == signature
                    && Time.unscaledTime - local.lastFullSendAttemptAt < refreshInterval)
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
                if (budget <= 0)
                {
                    meshBudgetDeferrals++;
                    return;
                }
                int chunks = (vCount + PlayerMeshChunkVertices - 1) / PlayerMeshChunkVertices;
                if (meshQueuedSendBytes + chunks * (PlayerMeshHeaderSize + PlayerMeshChunkVertices * PlayerMeshVertexSize)
                    > MaxQueuedMeshSendBytes)
                {
                    meshWindowRejects++;
                    return;
                }
                frame.shot.sequence = sequence;
                ReturnSendQueueBuffers(local);
                local.sentChunks = 0;
                local.queuedBytes = 0;
                for (int start = 0; start < vCount; start += PlayerMeshChunkVertices)
                {
                    byte[] packet = BuildPlayerMeshPacket(frame, start,
                        Math.Min(PlayerMeshChunkVertices, vCount - start), local);
                    if (packet == null)
                    {
                        ReturnSendQueueBuffers(local);
                        local.queuedBytes = 0;
                        return;
                    }
                    if (vCount == 4 && local.isSubSprite) packet = AttachBeamImpact(local, packet);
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
                local.lastSentOrigin = frame.shot.position;
            }
            else
            {
                if (local.hasSignature && local.signature != signature)
                {
                    meshQueuedSendBytes -= local.queuedBytes;
                    ReturnSendQueueBuffers(local);
                    local.sentChunks = 0;
                    local.queuedBytes = 0;
                    meshSupersededFrames++;
                    ServiceLocalPlayerMesh(local, sequence, ref budget);
                    return;
                }
            }
            if (TeamEntryWire.AssociationTransportReady && !local.formatFrozen)
            {
                PlayerTrailSource trail = local.trail;
                if (trail != null && trail.sampledSameArt && trail.shotId != 0 && trail.lease != 0
                    && SameTrailBinding(trail, trail.filter, local) && TrailScopeCurrent(trail))
                    local.FreezeTrailFormat(trail.shotId, trail.lease);
                else local.FreezeTrailFormat(0, 0);
            }
            IReadySendBatch batch = local.associatedShot == 0 && IsClient && local.sendQueue.Count - local.sentChunks > 1
                ? activeTransport as IReadySendBatch : null;
            int ready = 0;
            while (local.sentChunks < local.sendQueue.Count)
            {
                byte[] packet = local.sendQueue[local.sentChunks];
                if (local.associatedShot != 0)
                {
                    // There is no canonical-first publication or retry promotion. A malformed
                    // extended form is not sent as an unassociated replacement to a capable peer.
                    byte[] extended;
                    bool valid = CompatBeamMeshCodec.TryWrapTrail(true, packet, local.associatedShot, local.associatedLease, out extended);
                    if (IsClient)
                    {
                        Peer host;
                        if (peers.TryGetValue(manualPeer, out host) && (!host.associatedMeshes || valid))
                            SendWorldPacket(host.associatedMeshes ? extended : packet, manualPeer);
                    }
                    else foreach (Peer target in peers.Values)
                        if (target.assignedSlot > 0 && (!target.associatedMeshes || valid))
                            SendWorldPacket(target.associatedMeshes ? extended : packet, target.handle);
                }
                else if (batch != null)
                {
                    int count = packet[6];
                    int slot = count == PlayerMeshChunkVertices ? local.sentChunks
                        : CompatBeamMeshWire.MaxChunks + count / 4 - 1;
                    byte[] wrapped = meshChunkEnvelopes[slot];
                    if (!TryWrapWorldPacketInto(packet, wrapped)) enemyReplicaRecovery.RecordNoSessionDrop();
                    else
                    {
                        TransportSendPolicy policy;
                        if (!RejectSendTo(wrapped, manualPeer, out policy).HasValue)
                            meshChunkSends[ready++] = new SteamSocketSend { Peer = manualPeer,
                                Policy = policy, Buffer = wrapped, Count = wrapped.Length };
                    }
                }
                else if (IsClient) SendWorldPacket(packet, manualPeer); else BroadcastWorldPacket(packet);
                playerMeshBytesSent += packet.Length * (IsClient ? 1 : CountAssigned());
                meshChunksSent++;
                local.sentChunks++;
            }
            if (ready > 0) SubmitReadySends(batch, meshChunkSends, ready, true);
            local.lastFullSendAttemptAt = Time.unscaledTime;
            meshQueuedSendBytes -= local.queuedBytes;
            ReturnSendQueueBuffers(local);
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
                float interval = localPlayerMeshes.Count > 2 ? 0.12f : 0.08f;
                // Keep sub-frame overshoot, but never build up a backlog after a hitch.
                playerMeshTimer = Mathf.Max(0f, playerMeshTimer + interval);
                if (LocalVitalsReady())
                {
                    DiscoverLocalPlayerMeshes();
                    CaptureDawnColumns(GameManager.Instance.PrimaryPlayer);
                }
                uint sequence = ++playerMeshSequence;
                if (sequence == 0) sequence = ++playerMeshSequence;

                // Prioritize Tier 0 (primary beams & part=33 chain lightning) ahead of Tier 1 (sub-sprites)
                // with independent round-robin cursors so Tier 1 sub-sprites never starve Tier 0 beams.
                scratchTier0Meshes.Clear();
                scratchTier1Meshes.Clear();
                foreach (KeyValuePair<MeshFilter, LocalPlayerMesh> entry in localPlayerMeshes)
                {
                    if (entry.Value.isSubSprite) scratchTier1Meshes.Add(entry);
                    else scratchTier0Meshes.Add(entry);
                }

                int budget = MeshSendBytesPerTick;
                meshFramesStartedThisTick = 0;
                meshTickBytes = 0;
                int t0Count = scratchTier0Meshes.Count;
                int t1Count = scratchTier1Meshes.Count;
                if (t0Count > 0 || t1Count > 0)
                {
                    meshBudgetStopwatch.Reset();
                    meshBudgetStopwatch.Start();
                    // Size the child rotation against the nominal cadence, not the residual
                    // timer. Charge actual encoded bytes and time, not a full chunk per quad.
                    float window = Mathf.Min(PersistentBeamMeshStaleSeconds, CompatBeamMeshWire.ActiveStaleSeconds)
                        - 2f * MeshExpirySweepIntervalSeconds;
                    int turns = Math.Max(1, (int)(window / interval));
                    int childTarget = Math.Max(MeshSendFramesPerTick - t0Count, (t1Count + turns - 1) / turns);
                    int inspected0 = 0, inspected1 = 0, childStarts = 0;
                    while (budget > 0)
                    {
                        bool primary = inspected0 < t0Count;
                        bool child = inspected1 < t1Count && childStarts < childTarget;
                        if (!primary && !child) break;
                        if (inspected0 + inspected1 > 0 && meshBudgetStopwatch.Elapsed.TotalMilliseconds >= MeshSendHardBudgetMs)
                            break;

                        // Under pressure, give unsent or nearly due children precedence
                        // over a more recently refreshed body. Keep both cursors moving.
                        bool takeChild = !primary;
                        if (primary && child)
                        {
                            LocalPlayerMesh body = scratchTier0Meshes[meshTier0Cursor % t0Count].Value;
                            LocalPlayerMesh next = scratchTier1Meshes[meshTier1Cursor % t1Count].Value;
                            takeChild = body.hasSignature && (!next.hasSignature
                                || (next.lastFullSendAttemptAt < body.lastFullSendAttemptAt
                                    && Time.unscaledTime - next.lastFullSendAttemptAt >= window - interval));
                        }
                        KeyValuePair<MeshFilter, LocalPlayerMesh> pair;
                        if (takeChild)
                        {
                            pair = scratchTier1Meshes[meshTier1Cursor % t1Count];
                            meshTier1Cursor = (meshTier1Cursor + 1) % t1Count;
                            inspected1++;
                        }
                        else
                        {
                            pair = scratchTier0Meshes[meshTier0Cursor % t0Count];
                            meshTier0Cursor = (meshTier0Cursor + 1) % t0Count;
                            inspected0++;
                        }
                        LocalMeshRead read = ReadPlayerMeshLifetime(pair.Key, pair.Value);
                        if (read == LocalMeshRead.Terminal) ForgetLocalPlayerMesh(pair.Key);
                        if (read != LocalMeshRead.Readable) continue;
                        ApplyLocalMeshTopologyLod(pair.Value, localBeamRegistry.Count);
                        long before = meshFramesStartedThisTick;
                        ServiceLocalPlayerMesh(pair.Value, sequence, ref budget);
                        if (takeChild && meshFramesStartedThisTick != before) childStarts++;
                    }
                    meshBudgetStopwatch.Stop();
                    if (meshTickBytes > meshTickBytesMax) meshTickBytesMax = meshTickBytes;
                    if (meshFramesStartedThisTick > meshTickFramesMax) meshTickFramesMax = meshFramesStartedThisTick;
                }
                scratchMeshEndIds.Clear();
                List<uint> ends = scratchMeshEndIds;
                scratchMeshEndSnapshot.Clear();
                foreach (KeyValuePair<uint, float> entry in pendingPlayerMeshEnds)
                {
                    if (Time.unscaledTime > entry.Value) scratchMeshEndSnapshot.Add(entry);
                    else ends.Add(entry.Key);
                }
                for (int i = 0; i < scratchMeshEndSnapshot.Count; i++)
                    pendingPlayerMeshEnds.Remove(scratchMeshEndSnapshot[i].Key);

                // Rotate retries through the live IDs. A fixed prefix can monopolize
                // the entire one-second window during repeated mass retirements.
                int endCount = Math.Min(240, ends.Count);
                if (endCount == ends.Count || meshEndCursor >= ends.Count) meshEndCursor = 0;
                if (endCount > 0)
                {
                    int packetLen = 8 + endCount * 4;
                    byte[] packet = RentPacketBuffer(packetLen);
                    try
                    {
                        WriteMeshUInt32(packet, 0, Magic);
                        packet[4] = MsgPlayerMeshEnds; packet[5] = IsClient ? mySlot : (byte)0;
                        packet[6] = (byte)endCount; packet[7] = ProtocolRevision;
                        for (int i = 0; i < endCount; i++)
                        {
                            WriteMeshUInt32(packet, 8 + i * 4, ends[meshEndCursor]);
                            if (++meshEndCursor == ends.Count) meshEndCursor = 0;
                        }
                        if (IsClient) SendWorldPacket(packet, manualPeer); else BroadcastWorldPacket(packet);
                    }
                    finally { ReturnPacketBuffer(packet); }
                }
            }

            // 10Hz expiry sweep (zero-copy via preallocated scratch lists)
            meshExpiryTimer -= dt;
            if (meshExpiryTimer <= 0f)
            {
                meshExpiryTimer = MeshExpirySweepIntervalSeconds;
                float now = Time.unscaledTime;
                scratchPendingMeshSnapshot.Clear();
                foreach (KeyValuePair<ulong, PlayerMeshFrame> entry in pendingPlayerMeshes) scratchPendingMeshSnapshot.Add(entry);
                for (int i = 0; i < scratchPendingMeshSnapshot.Count; i++)
                {
                    KeyValuePair<ulong, PlayerMeshFrame> pair = scratchPendingMeshSnapshot[i];
                    if (now - pair.Value.pendingSince > PendingMeshReassemblySeconds)
                    {
                        pendingPlayerMeshBytes -= pair.Value.pendingBytes;
                        pendingPlayerMeshes.Remove(pair.Key);
                        ReturnPlayerMeshFrame(pair.Value);
                    }
                }
                scratchSupersededMeshSnapshot.Clear();
                foreach (KeyValuePair<ulong, PlayerMeshFrame> entry in supersededPlayerMeshes) scratchSupersededMeshSnapshot.Add(entry);
                for (int i = 0; i < scratchSupersededMeshSnapshot.Count; i++)
                {
                    KeyValuePair<ulong, PlayerMeshFrame> pair = scratchSupersededMeshSnapshot[i];
                    if (now - pair.Value.pendingSince > PendingMeshReassemblySeconds)
                    {
                        supersededPlayerMeshBytes -= pair.Value.pendingBytes;
                        supersededPlayerMeshes.Remove(pair.Key);
                        ReturnPlayerMeshFrame(pair.Value);
                    }
                }
                scratchTeammateMeshSnapshot.Clear();
                foreach (KeyValuePair<ulong, RemotePlayerMesh> entry in teammateMeshes) scratchTeammateMeshSnapshot.Add(entry);
                for (int i = 0; i < scratchTeammateMeshSnapshot.Count; i++)
                {
                    KeyValuePair<ulong, RemotePlayerMesh> pair = scratchTeammateMeshSnapshot[i];
                    float staleLimit = pair.Value.isPersistentBeam ? PersistentBeamMeshStaleSeconds : TransientNonBeamMeshStaleSeconds;
                    if (now - pair.Value.frame.shot.lastPacket > staleLimit)
                        DestroyPlayerMesh(pair.Key);
                    else if (pair.Value.renderer == null && dirtyStandardMeshKeys.Add(pair.Key))
                    {
                        DirtyMeshToken token = default(DirtyMeshToken);
                        token.Key = pair.Key;
                        token.Generation = pair.Value.generation;
                        token.IsGeneric = false;
                        dirtyRemoteMeshQueue.Enqueue(token);
                    }
                }
                if (genericBeamReceiver != null) genericBeamReceiver.Tick(now);
                if (beamImpacts.Count != 0) ExpireBeamImpacts();
            }

            if (BraveTime.DeltaTime > 0f && raidenCurves.Count != 0)
                foreach (var pair in raidenCurves) pair.Value.Advance(pair.Key, Time.unscaledDeltaTime);

            // Unified dirty-token receive upload queue with 1.5ms hard frame budget
            if (dirtyRemoteMeshQueue.Count > 0)
            {
                meshBudgetStopwatch.Reset();
                meshBudgetStopwatch.Start();
                int processed = 0;
                while (dirtyRemoteMeshQueue.Count > 0)
                {
                    if (processed > 0 && meshBudgetStopwatch.Elapsed.TotalMilliseconds >= MeshReceiveDirtyHardBudgetMs)
                        break;
                    DirtyMeshToken token = dirtyRemoteMeshQueue.Dequeue();
                    if (token.IsGeneric)
                    {
                        dirtyGenericMeshKeys.Remove(token.Key);
                        if (genericBeamReceiver != null)
                            genericBeamReceiver.ApplyDirty(token.Key, token.Generation);
                    }
                    else
                    {
                        dirtyStandardMeshKeys.Remove(token.Key);
                        RemotePlayerMesh remote;
                        if (teammateMeshes.TryGetValue(token.Key, out remote) && remote != null
                            && remote.frame != null && remote.uploadedGeneration != remote.generation)
                        {
                            ApplyPlayerMeshVisual(remote);
                            remote.uploadedGeneration = remote.generation;
                        }
                    }
                    processed++;
                }
                meshBudgetStopwatch.Stop();
            }

            // Remote beam dispersal particles (#10)
            if (teammateMeshes.Count > 0 || genericBeamReceiver != null)
            {
                scratchTeammateMeshSnapshot.Clear();
                foreach (KeyValuePair<ulong, RemotePlayerMesh> entry in teammateMeshes)
                    scratchTeammateMeshSnapshot.Add(entry);
                remoteDispersalEmitter.Tick(this, genericBeamReceiver);
            }
        }

        private void ClearPlayerMeshState()
        {
            beamImpacts.Clear();
            raidenCurves.Clear();
            if (genericBeamReceiver != null) genericBeamReceiver.Clear();
            scratchTeammateMeshSnapshot.Clear();
            foreach (KeyValuePair<ulong, RemotePlayerMesh> entry in teammateMeshes) scratchTeammateMeshSnapshot.Add(entry);
            teammateMeshes.Clear();
            for (int i = 0; i < scratchTeammateMeshSnapshot.Count; i++)
            {
                RemotePlayerMesh r = scratchTeammateMeshSnapshot[i].Value;
                if (r != null && r.frame != null)
                {
                    ReleasePrimaryBeamMesh(ref r.primaryBeamGroup, r.frame.shot.id);
                    ReturnPlayerMeshFrame(r.frame);
                    r.frame = null;
                }
                DestroyPlayerMeshVisual(r);
            }
            scratchTeammateMeshSnapshot.Clear();
            while (remoteBeamVisualPool.Count > 0)
                DestroyPlayerMeshVisual(remoteBeamVisualPool.Pop());
            foreach (Material sharedMat in sharedBeamMaterialPool.Values)
                if (sharedMat != null) UnityEngine.Object.Destroy(sharedMat);
            sharedBeamMaterialPool.Clear();
            foreach (LocalPlayerMesh local in localPlayerMeshes.Values)
            {
                ReturnSendQueueBuffers(local);
                local.sentChunks = 0;
                local.queuedBytes = 0;
                local.hasSignature = false;
            }
            localPlayerMeshes.Reset();
            scratchMeshSnapshot.Clear();
            scratchTrailSnapshot.Clear();
            localBeamRegistry.Clear();
            recycledBeamMeshes.Clear();
            liveBeamSprites.Clear();
            startingTrails.Clear();
            localPlayerTrails.Clear();
            firedShotSources.Clear();
            foreach (PlayerMeshFrame pendingFrame in pendingPlayerMeshes.Values) ReturnPlayerMeshFrame(pendingFrame);
            pendingPlayerMeshes.Clear();
            pendingPlayerMeshBytes = 0;
            foreach (PlayerMeshFrame supFrame in supersededPlayerMeshes.Values) ReturnPlayerMeshFrame(supFrame);
            supersededPlayerMeshes.Clear();
            supersededPlayerMeshBytes = 0;
            dirtyRemoteMeshQueue.Clear();
            dirtyStandardMeshKeys.Clear();
            dirtyGenericMeshKeys.Clear();
            genericBeamAtlasCache.Clear();
            globalBeamAtlasPrefabs.Clear();
            globalBeamAtlasIndexBuilt = false;
            cachedChainLightningVfxSprite = null;
            cachedChainLightningVfxScanned = false;
            cachedElectricDispersalPrefab = null;
            cachedElectricDispersalScanned = false;
            remoteDispersalEmitter.Clear();
            rejectedMeshSequences.Clear();
            pendingPlayerMeshEnds.Clear();
            endedPlayerMeshes.Clear();
            remoteTrailScopes = null;
            meshQueuedSendBytes = 0;
            meshTier0Cursor = 0;
            meshTier1Cursor = 0;
            meshEndCursor = 0;
            playerMeshTimer = 0f;
            meshExpiryTimer = 0f;
            localBeamDiffCheckAt = 0f;
        }

        // Descriptor records retain their nested type identities for the weapons state and renderer.
        // Pose/descriptor views use local IDs, projectile descriptions and relay bytes use wire IDs.
        private ushort ToWireGunId(int localId)
        {
            return pickupWireMap == null || (uint)localId >= NoRemoteGun ? NoRemoteGun
                : unchecked((ushort)pickupWireMap.ToWirePickupId(localId, true));
        }

        private ushort FromWireGunId(int wireId)
        {
            int localId = pickupWireMap != null ? pickupWireMap.FromWirePickupId(wireId, true) : -1;
            return (uint)localId < NoRemoteGun ? (ushort)localId : NoRemoteGun;
        }

        private Gun ResolveWireGun(int wireId)
        {
            ushort localId = FromWireGunId(wireId);
            return localId != NoRemoteGun ? PickupObjectDatabase.GetById(localId) as Gun : null;
        }

        internal sealed class RemoteWeaponDescriptor
        {
            public bool present;
            public byte kind;
            public ushort equipmentRevision;
            public ushort gunId;
            public ushort baseSpriteId;
            public ushort collectionHash;
            public ushort contentHash;
            public Vector2 handAnchor;
            public Vector2 muzzleAnchor;
            public byte clipCount;
            public byte variant;
            public uint sourceTick;
            public long receivedAt;
            public object owner;
            public Guid wireSession;
            public uint epoch, originBinding;
            public int floor;
            public byte[] sample;
            // #225 (protocol 134): the second gun of a native dual-wield pair.  Only meaningful when
            // secondaryFlags bit0 is set; an absent pair is a sentinel gun id plus a zero tail.
            public ushort secondaryGunId;
            public ushort secondaryBaseSpriteId;
            public ushort secondaryCollectionHash;
            public ushort secondaryContentHash;
            public Vector2 secondaryHandAnchor;
            public Vector2 secondaryMuzzleAnchor;
            public byte secondaryClipCount;
            public byte secondaryFlags;
        }

        // #225: one pose sample's secondary weapon block, decoded by IngestWeaponFooter.  It is kept
        // here (Weapons-owned) instead of on Peer so the pose path in Mod.cs stays unchanged.
        internal struct RemoteSecondarySample
        {
            public const byte Versioned = 0x80;
            public const byte PrimaryOverride = FlagFireCaptured | FlagFinalPool | FlagCriticalPool;
            public bool present, versioned;
            public ushort equipmentRevision, gunId;
            public uint sourceTick, binding, epoch;
            public Guid wire;
            public int floor;
            public Peer owner;

            public bool Matches(RemoteWeaponDescriptor descriptor)
            {
                if (!present || descriptor == null || !descriptor.present || (descriptor.secondaryFlags & 1) == 0
                    || descriptor.kind != WeaponDescriptorKindGun || !ReferenceEquals(owner, descriptor.owner)
                    || binding != descriptor.originBinding || wire != descriptor.wireSession
                    || epoch != descriptor.epoch || floor != descriptor.floor) return false;
                // An untagged 402 sample (including primary override) has no
                // equipment witness except a descriptor from the exact same tick.
                return versioned ? equipmentRevision == descriptor.equipmentRevision && gunId == descriptor.secondaryGunId
                    : sourceTick == descriptor.sourceTick;
            }
            public ushort spriteId;
            public ushort angle;
            public byte state;
            public Vector2 offset;
            public byte phase;
            public ushort operationId;
            public byte operationFlags;
        }

        private void LogWeaponFailure(string operation, Exception error)
        {
            if (Time.unscaledTime < weaponsState.operationReplay.FailureLogAt) return;
            weaponsState.operationReplay.RecordFailureLog(Time.unscaledTime);
            LogBoth("WEAPON: " + operation + " failed: " + (error == null ? "send rejected" : error.Message));
        }

        // Gun.ContinueAttack keeps IsFiring set even after a blocked muzzle clears this
        // instance's loop. Read the actual latch without boxing a bool on every pose.
        private static readonly Func<Gun, bool> ContinuousMuzzleOut = BuildContinuousMuzzleReader();

        private static Func<Gun, bool> BuildContinuousMuzzleReader()
        {
            System.Reflection.FieldInfo field = AccessTools.Field(typeof(Gun), "m_isContinuousMuzzleFlashOut");
            if (field == null) return null;
            try
            {
                var getter = new System.Reflection.Emit.DynamicMethod("Etgm_ContinuousMuzzleOut",
                    typeof(bool), new Type[] { typeof(Gun) }, typeof(Gun), true);
                var il = getter.GetILGenerator();
                il.Emit(System.Reflection.Emit.OpCodes.Ldarg_0);
                il.Emit(System.Reflection.Emit.OpCodes.Ldfld, field);
                il.Emit(System.Reflection.Emit.OpCodes.Ret);
                return (Func<Gun, bool>)getter.CreateDelegate(typeof(Func<Gun, bool>));
            }
            catch (Exception) { return null; }
        }

        private static bool GunFireActive(Gun gun)
        {
            if (!gun.IsFiring) return false;
            if (!gun.usesContinuousMuzzleFlash || ContinuousMuzzleOut == null || ContinuousMuzzleOut(gun)) return true;
            // Beam loops have their own presentation and don't depend on a muzzle pool.
            ProjectileModule module = gun.DefaultModule;
            return module != null && module.shootStyle == ProjectileModule.ShootStyle.Beam;
        }

        // The native phase of the held weapon, as far as this process can read it.  A phase is
        // reported only when the native state actually says so; anything unreadable stays Idle.
        private static byte GunPhase(Gun gun, PlayerController player)
        {
            return GunPhase(gun, player, false);
        }

        private static byte GunPhase(Gun gun, PlayerController player, bool secondary)
        { return WeaponDescriptorFlow.GunPhase(gun, player, secondary); }

        internal struct ShadowShotPulse
        {
            private Gun gun;
            private int copies, pending, lastFrame;
            private ushort sentId;

            public void Note(Gun fired)
            {
                if (gun == fired && lastFrame == Time.frameCount) return; // pellet/mirrored setter
                if (gun != fired) pending = 0;
                gun = fired;
                lastFrame = Time.frameCount;
                pending = fired.DefaultModule != null
                    && fired.DefaultModule.shootStyle == ProjectileModule.ShootStyle.SemiAutomatic ? pending + 1 : 1;
            }

            public byte Sample(Gun inHand, byte phase, ref ushort operationId, ushort before)
            {
                if (gun == null) return 0;
                // A 1-clip gun (e.g. Quad Laser) or final bullet in any magazine immediately
                // transitions to PhaseReload on the same frame it fires; preserve the already-noted
                // shot pulse across that transition instead of dropping it.
                bool reloadWithShot = phase == PhaseReload
                    && (pending > 0 || (copies > 0 && operationId == sentId));
                if (gun != inHand || (phase != PhaseFire && phase != PhaseIdle && phase != PhaseSlash && !reloadWithShot))
                {
                    this = default(ShadowShotPulse);
                    return 0;
                }
                if (pending > 0)
                {
                    pending--;
                    if (before == operationId)
                    {
                        operationId++;
                        if (operationId == 0) operationId = 1;
                    }
                    sentId = operationId;
                    copies = 3;
                }
                if (copies == 0 || operationId != sentId) return 0;
                copies--;
                return ShadowShotBit;
            }
        }

        internal static byte UpdateOperation(byte phase, Gun gun, ref ushort operationId,
            ref byte lastPhase, ref float phaseStartedAt)
        {
            return WeaponDescriptorFlow.UpdateOperation(phase, gun, ref operationId, ref lastPhase, ref phaseStartedAt);
        }

        private byte SlashPhase(byte phase, Gun gun)
        { return WeaponDescriptorFlow.SlashPhase(new WeaponDescriptorPort(this), weaponsState, phase, gun); }

        private static void WriteQuantised(byte[] pkt, int offset, float value)
        { WeaponDescriptorFlow.WriteQuantised(pkt, offset, value); }

        private static float ReadQuantised(byte[] data, int offset)
        { return WeaponDescriptorFlow.ReadQuantised(data, offset); }

        // The state bits the receiver needs to pick a sprite phase.  They describe what the gun is
        // doing, not how it is drawn: the actual sprite still comes from the gun's own assets.
        // Only facts this process can read natively are set; a bit nobody sets stays clear.
        private static byte GunStateFlags(Gun gun, PlayerController player)
        {
            return GunStateFlags(gun, player, false);
        }

        private static byte GunStateFlags(Gun gun, PlayerController player, bool secondary)
        { return WeaponDescriptorFlow.GunStateFlags(gun, player, secondary); }

        // Whether the shooter's own game currently has this gun attached to the player's hand.
        // The parent chain is the reading the game moves when a gun is thrown and when it comes
        // back: measured on a real throw, a returned gun sits under the player's GunAttachPoint
        // 0.81 units from the root with its renderer on and the same reference as CurrentGun,
        // while Gun.IsInWorld - which the phase used to be built on - stays true forever
        // afterwards.  A phase built on that sticky flag read "thrown out" for six seconds of
        // samples after the return and hid a gun the shooter's own game was drawing.
        private static bool GunInHand(Gun gun, PlayerController player)
        {
            if (gun == null) return false;
            try
            {
                if (player == null) return false;
                Transform parent = gun.transform.parent;
                return parent != null && parent.IsChildOf(player.transform);
            }
            catch (Exception)
            {
                // Unreadable is treated as "in hand": the other error hides a gun the shooter's
                // own game may be drawing, which a receiver cannot correct for.
                return true;
            }
        }

        internal static ushort CollectionHash(tk2dSpriteCollectionData collection)
        { return WeaponDescriptorFlow.CollectionHash(collection); }

        internal static ushort GunContentHash(Gun gun, ushort wireId)
        { return WeaponDescriptorFlow.GunContentHash(gun, wireId); }

        // Keep Unity pickups and muzzle state, slot/connection identity, and transport on the
        // live plugin. The descriptor flow borrows this value adapter for one synchronous call.
        internal struct WeaponDescriptorPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal WeaponDescriptorPort(EtgMultiplayerPlugin owner) { this.owner = owner; }

            internal const byte PhaseIdle = EtgMultiplayerPlugin.PhaseIdle, PhaseFire = EtgMultiplayerPlugin.PhaseFire,
                PhaseReload = EtgMultiplayerPlugin.PhaseReload, PhaseCharge = EtgMultiplayerPlugin.PhaseCharge,
                PhaseThrowPrep = EtgMultiplayerPlugin.PhaseThrowPrep, PhaseThrownOut = EtgMultiplayerPlugin.PhaseThrownOut,
                PhaseTransform = EtgMultiplayerPlugin.PhaseTransform, PhaseSlash = EtgMultiplayerPlugin.PhaseSlash;
            internal const float HandOffsetScale = EtgMultiplayerPlugin.HandOffsetScale,
                SlashLatchSeconds = EtgMultiplayerPlugin.SlashLatchSeconds;
            internal const uint Magic = EtgMultiplayerPlugin.Magic;
            internal const byte MsgWeaponDescriptor = EtgMultiplayerPlugin.MsgWeaponDescriptor,
                MsgWeaponDescriptorRequest = EtgMultiplayerPlugin.MsgWeaponDescriptorRequest,
                ProtocolRevision = EtgMultiplayerPlugin.ProtocolRevision;

            internal byte Slot { get { return owner.mySlot; } }
            internal Guid WireSession { get { return owner.wireSessionId; } }
            internal uint Epoch { get { return owner.sessionEpoch; } }
            internal ushort CurrentFloor() { return owner.CurrentWorldFloor(); }
            internal uint LocalBinding() { return owner.LocalOriginBinding(); }
            internal bool Ready() { return owner.IsWorldSessionEnvelopeReady(); }
            internal static bool InHand(Gun gun, PlayerController player) { return GunInHand(gun, player); }
            internal static bool FireActive(Gun gun) { return GunFireActive(gun); }
            internal ushort FromWireGunId(int id) { return owner.FromWireGunId(id); }
            internal Peer OwnerForSlot(int slot) { return owner.WeaponOwnerForSlot(slot); }
            internal Peer PeerForSlot(int slot) { return owner.PeerForSlot(slot); }
            internal bool OriginCurrent(Peer peer, RemoteWeaponDescriptor descriptor)
            { return owner.WeaponDescriptorOriginCurrent(peer, descriptor); }
            internal bool SenderCurrent(Peer peer) { return owner.WeaponDescriptorSenderCurrent(peer); }
            internal GunVisualResource ResolveGun(ushort id) { return owner.ResolveGunVisual(id); }
            internal GunVisualResource ResolveForm(ushort id, ushort atlas, ushort sprite)
            { return owner.ResolveProvenFormGunVisual(id, atlas, sprite); }
            internal GunVisualResource ResolveAtlas(ushort atlas, ushort sprite)
            { return owner.ResolveGunVisualByHash(atlas, sprite); }
            internal bool Broadcast(byte[] packet) { return owner.BroadcastWorldPacket(packet); }
            internal void Send(byte[] packet, PeerHandle target) { owner.SendWorldPacket(packet, target); }
            internal void Publish() { owner.SendWeaponDescriptor(); }
            internal void Log(string line) { owner.LogBoth(line); }

            internal void ReadEquipment(out WeaponDescriptorFlow.EquipmentHand primary,
                out WeaponDescriptorFlow.EquipmentHand secondary, out byte variant)
            {
                GameManager gm = GameManager.Instance;
                PlayerController player = gm != null ? gm.PrimaryPlayer : null;
                Gun gun = player != null ? player.CurrentGun : null;
                variant = player != null ? (byte)player.characterIdentity : (byte)0;
                primary = ReadHand(player, gun);
                // The second hand is only meaningful alongside a mapped primary. Never sample the
                // primary as a stand-in for a missing secondary or retain bytes of a previous pair.
                Gun other = player != null ? player.CurrentSecondaryGun : null;
                secondary = primary.gunId != NoRemoteGun ? ReadHand(player, other)
                    : new WeaponDescriptorFlow.EquipmentHand { gunId = NoRemoteGun };
            }

            private WeaponDescriptorFlow.EquipmentHand ReadHand(PlayerController player, Gun gun)
            {
                var sample = new WeaponDescriptorFlow.EquipmentHand { gunId = NoRemoteGun };
                if (gun != null) sample.gunId = owner.ToWireGunId(owner.EffectiveGunPickupId(gun));
                if (sample.gunId == NoRemoteGun) return sample;
                tk2dBaseSprite sprite = gun.sprite;
                if (sprite != null)
                {
                    sample.baseSprite = (ushort)Mathf.Clamp(sprite.spriteId, 0, 65535);
                    sample.collectionHash = CollectionHash(sprite.Collection);
                    sample.clipCount = (byte)Mathf.Clamp(sprite.Collection != null && sprite.Collection.spriteDefinitions != null
                        ? sprite.Collection.spriteDefinitions.Length : 0, 0, 255);
                }
                sample.contentHash = GunContentHash(gun, sample.gunId);
                Vector3 root = player.transform.position;
                Vector3 pos = gun.transform.position;
                sample.hand = new Vector2(pos.x - root.x, pos.y - root.y);
                if (gun.barrelOffset != null)
                {
                    Vector3 barrel = gun.barrelOffset.position;
                    sample.muzzle = new Vector2(barrel.x - root.x, barrel.y - root.y);
                }
                return sample;
            }

            internal void RelayDescriptor(byte[] data, Peer connection)
            {
                byte[] relay = (byte[])data.Clone();
                foreach (KeyValuePair<PeerHandle, Peer> other in owner.peers)
                    if (other.Value.assignedSlot > 0 && other.Value.lastRx < PeerTimeout
                        && !other.Key.Equals(connection.handle))
                        owner.SendWorldPacket(relay, other.Key);
            }
        }

        internal void BuildWeaponDescriptor(byte[] pkt)
        { WeaponDescriptorFlow.BuildWeaponDescriptor(new WeaponDescriptorPort(this), weaponsState, pkt); }

        private void SendWeaponDescriptor(uint? poseTick = null)
        {
            if (!IsWorldSessionEnvelopeReady()) return;
            weaponsState.PublishDescriptor(this, poseTick);
        }

        internal bool BroadcastDescriptor(byte[] packet) { return BroadcastWorldPacket(packet); }
        internal void LogDescriptor(string message) { LogBoth(message); }
        internal void LogDescriptorFailure(Exception error) { LogWeaponFailure("descriptor", error); }

        // The record a weapon descriptor belongs to is the SLOT record (remotePlayers[slot]) on
        // every end, never the *connection* record (peers[handle]).  The two are different objects
        // in this product: a connection record is built at attach time (src/EtgMultiplayerIdentity.cs:432,
        // :472) and the slot record is built from that connection's traffic
        // (src/EtgMultiplayerSession.cs:601-607, src/EtgMultiplayerIdentityAnnouncements.cs:144-150).
        // PeerForSlot() deliberately answers slot 0 with peers[manualPeer] (the connection), and a
        // connection record's originBinding is only ever written by the host's BindPeerOrigin
        // (src/EtgMultiplayerIdentity.cs:130-137) - on a client it stays 0, while the host's binding
        // lives on remotePlayers[0] (src/EtgMultiplayerIdentityAnnouncements.cs:157).  Resolving the
        // owner through PeerForSlot therefore made every descriptor look like it came from another
        // peer (host side) or compared it against binding 0 (client side).
        private Peer WeaponOwnerForSlot(int slot)
        {
            if (slot < 0 || slot > MaxPeers) return null;
            Peer peer;
            return remotePlayers.TryGetValue(slot, out peer) && peer != null && peer.assignedSlot == slot
                ? peer : null;
        }

        private bool WeaponDescriptorOriginCurrent(Peer peer, RemoteWeaponDescriptor descriptor)
        {
            return peer != null && descriptor != null && sessionStarted
                && wireSessionId != Guid.Empty && sessionEpoch != 0
                && peer.assignedSlot >= 0 && peer.assignedSlot <= MaxPeers
                && ReferenceEquals(WeaponOwnerForSlot(peer.assignedSlot), peer)
                && ReferenceEquals(descriptor.owner, peer)
                && descriptor.wireSession == wireSessionId && descriptor.epoch == sessionEpoch
                && descriptor.originBinding != 0 && descriptor.originBinding == peer.originBinding
                && descriptor.floor == (IsClient ? myFloor : hostFloorCounter);
        }

        internal static bool SameWeaponIdentity(byte[] a, byte[] b)
        { return WeaponDescriptorFlow.SameWeaponIdentity(a, b); }

        private static bool SameWeaponSample(byte[] a, byte[] b)
        { return WeaponDescriptorFlow.SameWeaponSample(a, b); }

        private bool IngestWeaponDescriptor(Peer peer, byte[] data)
        { return WeaponDescriptorFlow.IngestWeaponDescriptor(new WeaponDescriptorPort(this), weaponsState, peer, data); }

        private void RequestWeaponDescriptor(Peer peer)
        { WeaponDescriptorFlow.RequestWeaponDescriptor(new WeaponDescriptorPort(this), weaponsState, peer); }

        internal void AcceptWeaponDescriptorPacket(byte[] data)
        { WeaponDescriptorFlow.AcceptWeaponDescriptorPacket(new WeaponDescriptorPort(this), weaponsState, data); }

        internal void HandleWeaponDescriptorRequestFromHost(byte[] data)
        { WeaponDescriptorFlow.HandleWeaponDescriptorRequestFromHost(new WeaponDescriptorPort(this), weaponsState, data); }

        private bool WeaponDescriptorSenderCurrent(Peer connection)
        {
            Peer live;
            return hosting && !IsClient && connection != null && connection.assignedSlot > 0
                && currentEnvelopeBinding != 0 && currentEnvelopeBinding == connection.originBinding
                && peers.TryGetValue(connection.handle, out live) && ReferenceEquals(live, connection);
        }

        private void HandleClientWeaponDescriptor(byte[] data, Peer connection)
        { WeaponDescriptorFlow.HandleClientWeaponDescriptor(new WeaponDescriptorPort(this), weaponsState, data, connection); }

        private void HandleClientWeaponDescriptorRequest(byte[] data, Peer connection)
        { WeaponDescriptorFlow.HandleClientWeaponDescriptorRequest(new WeaponDescriptorPort(this), weaponsState, data, connection); }

        // The peer that owns a slot, on either side of the connection: slot 0 is the host, which a
        // client reaches through its configured endpoint rather than through remotePlayers.
        private Peer PeerForSlot(int slot)
        {
            if (slot == 0)
            {
                Peer host;
                if (IsClient && HasManualPeer && peers.TryGetValue(manualPeer, out host)) return host;
                return null;
            }
            Peer peer;
            return remotePlayers.TryGetValue(slot, out peer) ? peer : null;
        }

        internal RemoteWeaponDescriptor DescriptorFor(int slot)
        {
            RemoteWeaponDescriptor descriptor;
            return weaponsState.remoteGunDescriptors.TryGetValue(slot, out descriptor)
                && WeaponDescriptorOriginCurrent(WeaponOwnerForSlot(slot), descriptor) ? descriptor : null;
        }
    }
}
