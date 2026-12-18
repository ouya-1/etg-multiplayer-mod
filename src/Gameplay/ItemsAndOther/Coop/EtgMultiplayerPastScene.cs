using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        internal bool ClientPilotPlayActive
        {
            get { return sessionStarted && IsClient && pastSceneActive && pastSceneIsPilot; }
        }

        internal bool ClientPilotLocked { get { return pastSceneLocked; } }
        internal bool ClientPilotCheckBeams { get { return reconnectWait.Slot == 0; } }
        internal Dictionary<uint, PastSceneVisual>.ValueCollection ClientPilotVisuals
        {
            get { return pastSceneViews.Values; }
        }

        internal static bool IsClientPilotGhost(PlayerController player) { return IsNetworkGhost(player); }
        private void TickClientPilotPastPlay() { pastState.Pilot.TickClientPilotPastPlay(this); }
        private void ClearClientPilotPastPlay() { pastState.Pilot.ClearClientPilotPastPlay(); }

        private static bool BeamMeshOverlapsWorldBox(Mesh mesh, Transform tf,
            Vector3 c0, Vector3 c1, Vector3 c2, Vector3 c3)
        {
            return PilotPastPlay.BeamMeshOverlapsWorldBox(mesh, tf, c0, c1, c2, c3);
        }

        internal static bool RogueBeamMeshOverlapsLocalQuad(Vector3[] verts, int[] tris,
            Vector2 q0, Vector2 q1, Vector2 q2, Vector2 q3)
        {
            return PilotPastPlay.RogueBeamMeshOverlapsLocalQuad(verts, tris, q0, q1, q2, q3);
        }

        internal static float ComputeShipRotatePointZ(float aimDegrees)
        {
            return PilotPastPlay.ComputeShipRotatePointZ(aimDegrees);
        }

        private static void ApplyGhostShipRotation(Peer p, tk2dBaseSprite shipSpr, bool isDodgeRolling)
        {
            PilotPastPlay.ApplyGhostShipRotation(p, shipSpr, isDodgeRolling);
        }

        private const string PastSceneInput = "etgm-host-past-scene";
        private static readonly Dictionary<Type, Dictionary<string, FieldInfo>> PastSceneFields = new Dictionary<Type, Dictionary<string, FieldInfo>>();
        private static readonly Dictionary<Type, FieldInfo[]> PastSceneControllerFields = new Dictionary<Type, FieldInfo[]>();
        private static readonly Dictionary<Type, FieldInfo[]> PastSceneDeathFields = new Dictionary<Type, FieldInfo[]>();

        private static FieldInfo PastSceneField(Type type, string name)
        {
            Dictionary<string, FieldInfo> fields;
            if (!PastSceneFields.TryGetValue(type, out fields))
                PastSceneFields[type] = fields = new Dictionary<string, FieldInfo>();
            FieldInfo field;
            if (!fields.TryGetValue(name, out field)) fields[name] = field = AccessTools.Field(type, name);
            return field;
        }

        internal sealed class PastSceneSource
        {
            internal const int HazardTransitionRetransmits = 3;
            internal const float MinChangeIntervalSeconds = 0.10f;
            internal const float StaticRefreshSeconds = 1.0f;
            internal const float DamagingRefreshSeconds = 0.25f;
            internal const float MeshRefreshSeconds = 2.0f;
            internal const float MeshKeyframeSeconds = 8.0f;
            internal const string RogueBeamFiringText = "rogue-beam-firing";

            public Renderer Renderer;
            public uint Id;
            public string Identity;
            public bool IsRogueBeam;
            public bool HasSent;
            public bool LastVisible;
            public bool LastDamaging;
            public ulong LastHash;
            public float LastPublishAt;
            public float NextRefreshAt;
            public int HazardRetransmitRemaining;
            public float NextSampleAt;
            internal bool CacheMeshSnapshots;
            internal bool LastPublishWasRefresh;
            internal byte[][] CachedPackets;
            internal float NextMeshKeyframeAt;
            internal PastSceneWire.Frame LastMeshFrame;
            private int lastControlBits;

            internal bool ShouldPublishSample(PastSceneWire.Frame frame, float now)
            {
                int controlBits = 0;
                if (frame.Kind == PastSceneWire.Rigidbody)
                {
                    for (int index = 3; index <= 5; index++)
                        if (frame.Values[index] != 0f) controlBits |= 1 << (index - 3);
                }
                else if (frame.Kind == PastSceneWire.View)
                {
                    for (int index = 10; index <= 16; index++)
                        if (frame.Values[index] != 0f) controlBits |= 1 << (index - 10);
                    if (frame.Values[18] != 0f) controlBits |= 1 << 7;
                    for (int index = 22; index <= 24; index++)
                        if (frame.Values[index] != 0f) controlBits |= 1 << (index - 14);
                    controlBits |= (int)frame.Values[25] << 11;
                }
                if (HasSent && frame.Kind != PastSceneWire.Door && frame.Visible == LastVisible
                    && controlBits == lastControlBits && now < NextSampleAt) return false;
                if (!ShouldPublishFrame(frame, now)) return false;
                lastControlBits = controlBits;
                NextSampleAt = now + 0.1f;
                return true;
            }

            private static void MixInt(ref ulong hash, int value)
            {
                hash ^= (uint)value;
                hash *= 1099511628211UL;
            }

            private static void MixString(ref ulong hash, string value)
            {
                if (value == null) { MixInt(ref hash, -1); return; }
                MixInt(ref hash, value.Length);
                for (int i = 0; i < value.Length; i++) MixInt(ref hash, value[i]);
            }

            public static ulong ComputeFrameHash(PastSceneWire.Frame frame)
            {
                ulong hash = 14695981039346656037UL;
                MixInt(ref hash, frame.Kind);
                MixInt(ref hash, frame.Visible ? 1 : 0);
                MixInt(ref hash, frame.Layer);
                MixInt(ref hash, frame.SortingLayer);
                MixInt(ref hash, frame.SortingOrder);
                MixString(ref hash, frame.Source);
                MixString(ref hash, frame.Text);
                if (frame.Values != null)
                {
                    MixInt(ref hash, frame.Values.Length);
                    for (int i = 0; i < frame.Values.Length; i++) MixInt(ref hash, frame.Values[i].GetHashCode());
                }
                if (frame.Vertices != null)
                {
                    MixInt(ref hash, frame.Vertices.Length);
                    for (int i = 0; i < frame.Vertices.Length; i++) MixInt(ref hash, frame.Vertices[i].GetHashCode());
                }
                if (frame.Uv != null)
                {
                    MixInt(ref hash, frame.Uv.Length);
                    for (int i = 0; i < frame.Uv.Length; i++) MixInt(ref hash, frame.Uv[i].GetHashCode());
                }
                if (frame.Uv2 != null)
                {
                    MixInt(ref hash, frame.Uv2.Length);
                    for (int i = 0; i < frame.Uv2.Length; i++) MixInt(ref hash, frame.Uv2[i].GetHashCode());
                }
                if (frame.Normals != null)
                {
                    MixInt(ref hash, frame.Normals.Length);
                    for (int i = 0; i < frame.Normals.Length; i++) MixInt(ref hash, frame.Normals[i].GetHashCode());
                }
                if (frame.Colors != null)
                {
                    MixInt(ref hash, frame.Colors.Length);
                    for (int i = 0; i < frame.Colors.Length; i++) MixInt(ref hash, frame.Colors[i]);
                }
                if (frame.Triangles != null)
                {
                    MixInt(ref hash, frame.Triangles.Length);
                    for (int s = 0; s < frame.Triangles.Length; s++)
                    {
                        int[] tris = frame.Triangles[s];
                        if (tris == null) { MixInt(ref hash, -1); continue; }
                        MixInt(ref hash, tris.Length);
                        for (int i = 0; i < tris.Length; i++) MixInt(ref hash, tris[i]);
                    }
                }
                if (frame.Materials != null)
                {
                    MixInt(ref hash, frame.Materials.Length);
                    for (int m = 0; m < frame.Materials.Length; m++)
                    {
                        PastSceneWire.MaterialState mat = frame.Materials[m];
                        if (mat == null) { MixInt(ref hash, -1); continue; }
                        MixString(ref hash, mat.Shader);
                        MixString(ref hash, mat.Texture);
                        if (mat.Keywords != null)
                        {
                            MixInt(ref hash, mat.Keywords.Length);
                            for (int k = 0; k < mat.Keywords.Length; k++) MixString(ref hash, mat.Keywords[k]);
                        }
                        if (mat.Properties != null)
                        {
                            MixInt(ref hash, mat.Properties.Length);
                            for (int p = 0; p < mat.Properties.Length; p++)
                            {
                                PastSceneWire.Property prop = mat.Properties[p];
                                if (prop == null) { MixInt(ref hash, -1); continue; }
                                MixInt(ref hash, prop.Type);
                                MixString(ref hash, prop.Name);
                                MixString(ref hash, prop.Texture);
                                if (prop.Values != null)
                                {
                                    MixInt(ref hash, prop.Values.Length);
                                    for (int v = 0; v < prop.Values.Length; v++) MixInt(ref hash, prop.Values[v].GetHashCode());
                                }
                            }
                        }
                    }
                }
                return hash;
            }

            internal bool CanFastSkipInvisible(bool visibleNow, float now)
            {
                return HasSent && !LastVisible && !visibleNow
                    && !LastDamaging && HazardRetransmitRemaining <= 0
                    && now < NextRefreshAt;
            }

            internal bool ShouldPublishFrame(PastSceneWire.Frame frame, float now)
            {
                ulong frameHash = ComputeFrameHash(frame);
                bool damagingNow = IsRogueBeam && frame.Visible
                    && string.Equals(frame.Text, RogueBeamFiringText, StringComparison.Ordinal);
                bool hazardTransition = IsRogueBeam && HasSent && (LastDamaging != damagingNow);
                if (hazardTransition) HazardRetransmitRemaining = HazardTransitionRetransmits;
                bool forcedRetransmit = !hazardTransition && HazardRetransmitRemaining > 0;
                bool visibleChanged = HasSent && LastVisible != frame.Visible;
                bool hashChanged = LastHash != frameHash;
                bool changeAllowed = hashChanged && (!HasSent || visibleChanged || now >= LastPublishAt + MinChangeIntervalSeconds);
                if (!HasSent || hazardTransition || forcedRetransmit
                    || changeAllowed || now >= NextRefreshAt)
                {
                    bool replayMesh = CacheMeshSnapshots && frame.Kind == PastSceneWire.Mesh && !IsRogueBeam;
                    LastPublishWasRefresh = replayMesh && HasSent && LastHash == frameHash;
                    if (forcedRetransmit) HazardRetransmitRemaining--;
                    HasSent = true;
                    LastVisible = frame.Visible;
                    LastDamaging = damagingNow;
                    LastHash = frameHash;
                    LastPublishAt = now;
                    NextRefreshAt = now + (damagingNow ? DamagingRefreshSeconds : replayMesh ? MeshRefreshSeconds : StaticRefreshSeconds);
                    return true;
                }
                return false;
            }
        }

        private sealed class PastSceneBody
        {
            public AIActor Actor;
            public GameObject Root;
            public int Token;
        }

        private sealed class PastSceneSend
        {
            public byte[][] Packets;
            public int Next;
        }

        private sealed class PastSceneState
        {
            internal readonly PilotPastPlay Pilot = new PilotPastPlay();
            public readonly Dictionary<Component, string> pastSceneControllers = new Dictionary<Component, string>();
            public readonly Dictionary<PlayerController, bool> localArkScenePlayers = new Dictionary<PlayerController, bool>();
            public readonly Dictionary<PlayerController, bool> localArkFollowerVisibility = new Dictionary<PlayerController, bool>();
            public readonly Dictionary<Renderer, bool> localArkFollowerRenderers = new Dictionary<Renderer, bool>();
            public readonly Dictionary<Behaviour, bool> localArkFollowerBehaviours = new Dictionary<Behaviour, bool>();
            public readonly Dictionary<string, dfPanel> clientPastCompletePanels = new Dictionary<string, dfPanel>();
            public readonly Dictionary<uint, PastSceneSource> pastSceneSampleStates = new Dictionary<uint, PastSceneSource>();
            public BulletPastRoomController cachedBulletPastRoomController;
            public bool cachedBulletPastRoomChecked;
            public readonly Dictionary<uint, Transform> pastSceneTextAnchors = new Dictionary<uint, Transform>();
            public readonly Dictionary<Transform, uint> hostPastSceneTextIds = new Dictionary<Transform, uint>();
            public readonly Dictionary<Transform, PastSceneWire.Frame> hostPastSceneTexts = new Dictionary<Transform, PastSceneWire.Frame>();
            public readonly Dictionary<uint, string> pastSceneShownTexts = new Dictionary<uint, string>();
            public readonly Dictionary<uint, Camera> pastSceneCameras = new Dictionary<uint, Camera>();
            public readonly Dictionary<uint, Material> pastScenePasses = new Dictionary<uint, Material>();
            public readonly Dictionary<uint, Kvant.Tunnel> pastSceneTunnels = new Dictionary<uint, Kvant.Tunnel>();
            public GameObject pastSceneTunnelTemplate;
            public GameObject pastSceneTunnelContainer;
            public ClockhairController hostPastClockhair;
            public Dungeon arkSceneDungeon;
            public bool arkSceneSavedEndTimes;
            public bool arkSceneSavedMinimap;
            public EndTimesNebulaController arkSceneNebula;
            public bool arkSceneSavedNebulaActive;
            public Camera arkSceneSavedBackgroundCamera;
            public dfPanel hostPastCompletePanel;
            public string hostPastCompletePanelSource;
            public Material pastClockDistortion;
            public Material pastClockDesaturation;
            public TerminatorPanelController hostPastTerminator;
            public dfPanel clientPastTerminator;
            public bool pastSceneSavedManual;
            public bool pastSceneSavedPause;
            public bool pastSceneSavedVisible;
            public Vector3 pastSceneSavedPosition;
            public float pastSceneSavedZoom;
            public float pastSceneSavedCurrentZoom;
            public float pastSceneSavedFade;
            public Color pastSceneSavedFadeColor;
            public Material pastSceneSavedCorePass;
            public Camera pastSceneSavedPreCamera;
            public bool pastSceneSavedGBuffer, pastSceneSavedFinalLayer, pastSceneSavedOcclusion, pastSceneSavedMinimap;
            public bool pastSceneSavedUICamera, pastSceneSavedLockToRoom, pastSceneSavedTransitioning;
            public float pastSceneSavedTubiness, pastSceneSavedBloom, pastSceneSavedSaturation, pastSceneSavedGamma;
            public SENaturalBloomAndDirtyLens pastSceneBloom;
            public CameraController pastSceneCamera;
            public readonly List<GameObject> pastScenePrunedRoots = new List<GameObject>();
            public readonly List<Component> pastScenePrunedControllers = new List<Component>();
            public float pastSceneSampleAt;
            public float pastSceneControllerScanAt;
            public float pastSceneControlAt;
            public float pastSceneHostScanAt;
            public bool pastSceneHostInitialScanComplete;
            public int pastSceneHostScanStage;
            public Component[] pastSceneCachedDioramas = EmptyPastComponents;
            public Component[] pastSceneCachedTunnels = EmptyPastComponents;
            public float pastSceneDiagAt;
            public StatusLogSample pastSceneQuadLog;
            public long pastBeamCalls;
            public long pastBeamNonNull;
        }

        private readonly PastSceneState pastState = new PastSceneState();
        private readonly Dictionary<Renderer, PastSceneSource> hostPastSceneSources = new Dictionary<Renderer, PastSceneSource>();
        private readonly Dictionary<string, Renderer> localPastSceneSources = new Dictionary<string, Renderer>();
        private readonly Dictionary<Renderer, bool> localArkSceneRenderers = new Dictionary<Renderer, bool>();
        private readonly Dictionary<string, Component> localPastSceneTargets = new Dictionary<string, Component>();
        private readonly Dictionary<uint, PastSceneVisual> pastSceneViews = new Dictionary<uint, PastSceneVisual>();
        private readonly Dictionary<string, uint> pastSceneIds = new Dictionary<string, uint>();
        private readonly Dictionary<uint, byte[][]> pastSceneControls = new Dictionary<uint, byte[][]>();
        private byte[][] hostSeqTransitionPackets;
        private float hostSeqTransitionResendAt;
        private int hostSeqTransitionToken;
        private readonly Dictionary<uint, byte[][]> pastSceneLatestStates = new Dictionary<uint, byte[][]>();
        private readonly Dictionary<uint, PastSceneSend> pastSceneSends = new Dictionary<uint, PastSceneSend>();
        private readonly HashSet<uint> pastSceneEndedViews = new HashSet<uint>();
        private readonly Dictionary<int, PastSceneBody> pastSceneBodies = new Dictionary<int, PastSceneBody>();
        private readonly HashSet<int> pastSceneEndedBodies = new HashSet<int>();
        private readonly HashSet<GameObject> pastSceneVfxPrefabs = new HashSet<GameObject>();
        private readonly SceneAssetCache<string, Texture> pastSceneTextures = new SceneAssetCache<string, Texture>();
        private static readonly SceneAssetCache<string, tk2dSpriteCollectionData> pastSceneCollections =
            new SceneAssetCache<string, tk2dSpriteCollectionData>();
        // #20261210-r2 #10: per-bundle prefab name index + one-time static preload + throttled
        // loaded-texture index so client PastScene packet handling avoids repeated GetAllAssetNames()
        // and Resources.FindObjectsOfTypeAll<Texture>() full-engine scans on the main thread.
        private static readonly Dictionary<AssetBundle, Dictionary<string, List<string>>> pastSceneBundlePrefabIndex =
            new Dictionary<AssetBundle, Dictionary<string, List<string>>>();
        private static readonly List<AssetBundle> pastSceneStaleBundlesScratch = new List<AssetBundle>();
        private static readonly HashSet<AssetBundle> pastSceneLiveBundlesScratch = new HashSet<AssetBundle>();
        private static readonly Dictionary<string, Texture> pastSceneLoadedTextureIndex =
            new Dictionary<string, Texture>(StringComparer.Ordinal);
        private static float pastSceneTextureIndexBuiltAt = -10f;
        private static bool pastSceneStaticResourcesLoaded;
        private readonly Dictionary<uint, PastSceneWire.Frame> pastSceneDeferredTargets = new Dictionary<uint, PastSceneWire.Frame>();
        private readonly PastSceneWire.Assembler pastSceneAssembler = new PastSceneWire.Assembler();
        private PastSceneWire.Frame pastScenePlayerFrame;
        private ArkController pastSceneArk;
        private PastSceneWire.Frame pastSceneWorldFrame;
        private PastSceneWire.Frame pastSceneViewFrame;
        private float pastSceneLastViewAt;
        private PastSceneWire.ViewFlags pastSceneViewFlags;
        private bool pastSceneActive;
        // #619：当前 Past 是 Pilot 的（场景里有 `PilotPastController`）。
        // 原版据此把所有合作玩家换成 `PlayerCoopShip`（`Dungeon.cs:1596-1601`）。
        private bool pastSceneIsPilot;
        private bool pastSceneApplyingControl;
        private bool pastSceneLocked;
        private bool pastSceneViewAcquired;
        private PlayerController pastScenePlayer;
        private uint pastSceneNextId = 32;
        private uint pastSceneSequence;
        private static readonly Component[] EmptyPastComponents = new Component[0];
        private readonly List<Renderer> pastSceneRemovedScratch = new List<Renderer>();
        private readonly Dictionary<GameObject, float> pastSceneRootScans = new Dictionary<GameObject, float>();
        private readonly List<uint> pastSceneSendIds = new List<uint>();
        private float pastSceneClientFogAt;
        private float pastSceneDiscoverAt;
        private int pastSceneDiscoverStage;
        private Component[] pastSceneCachedFog = EmptyPastComponents;
        private long pastSceneSent;
        private long pastSceneReceived;
        // #620：`body/` 视图从没在客机建成（m17 `deathBodyViews=none(body/)`），而主机确实
        // 登记并解析到 id。这两个计数分开回答「主机有没有真的发布 body 帧」与「有没有读成 null」。
        private long pastBodyFrames;
        private long pastBodyNullFrames;
        private long pastBodyPackets;
        private long pastBodyFramesClient;
        private long pastBodyBlocked;
        private long pastBodyEndsClient;
        // #620：End 有两个发布点——:753 用 renderer 的完整身份（带 `/`）、:780 用
        // `body/<纯数字>` 的合成身份。独立核验指出把两者混在 bodyEnds 里会推出
        // 「4 个 End = 4 个视图建成后 Dispose」这种错误结论。分开计数。
        private long pastBodyEndsRenderer;
        private long pastBodyEndsSynthetic;
        private string pastBodyEndFirst;
        private string pastBodyLast;

        private static readonly string[] PastSceneDeathTypes = { "LichDeathController", "MegalichDeathController",
            "InfinilichDeathController", "BossFinalRogueDeathController", "BossFinalMarineDeathController",
            "BossFinalRobotDeathController", "AgunimDeathController" };

        // Only Bullet Past has the ROOM_C director for Agunim. The stream itself also serves
        // the Ark and Lich, so pastSceneActive is not a Bullet Past context check.
        private bool CanStreamPastSceneDeath(string type)
        {
            return type != "AgunimDeathController" || (currentFloorDescriptor != null
                && string.Equals(currentFloorDescriptor.scene, "fs_bullet", StringComparison.OrdinalIgnoreCase));
        }

        private void InstallPastSceneHooks(Harmony harmony)
        {
            InstallPastCombatDirectorHooks(harmony);
            foreach (string name in PastSceneDeathTypes)
                harmony.Patch(AccessTools.Method(AccessTools.TypeByName(name), "OnBossDeath"),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneDeathPrefix"),
                    postfix: name == "AgunimDeathController"
                        ? new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneAgunimDeathPostfix") : null);
            harmony.Patch(AccessTools.Method(typeof(PilotPastController), "Start"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneStartPrefix"));
            harmony.Patch(AccessTools.Method(typeof(PastLabMarineController), "Start"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneStartPrefix"));
            harmony.Patch(AccessTools.Method(typeof(RobotPastController), "Start"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneRobotStartPrefix"));
            foreach (Type type in new[] { typeof(PilotPastController), typeof(PastLabMarineController), typeof(RobotPastController) })
            {
                string update = type == typeof(RobotPastController) ? "LateUpdate" : "Update";
                // PilotPastController.Update only scrolls the Quad starfield shader (_PositionX/_PositionY).
                // Keep it running on clients so the space background scrolls normally.
                if (type != typeof(PilotPastController))
                    harmony.Patch(AccessTools.Method(type, update),
                        prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneClientDirectorPrefix"));
                harmony.Patch(AccessTools.Method(type, "OnBossKilled"),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneClientDirectorPrefix"));
            }
            harmony.Patch(AccessTools.Method(typeof(BulletPastRoomController), "Start"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneBulletStartPrefix"));
            harmony.Patch(AccessTools.Method(typeof(BulletPastRoomController), "HandleRoomBCleared"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneBulletRoomBClearedPostfix"));
            harmony.Patch(AccessTools.Method(typeof(BulletPastRoomController), "PitfallIntoGunonRoom"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneBulletGunonPitfallPrefix"));
            harmony.Patch(AccessTools.Method(typeof(BulletPastRoomController), "HandleAgunimDeath"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneAgunimDirectorPrefix"));
            foreach (string name in new[] { "TriggerBulletmanEnding", "EnteredThroneDoorTrigger" })
                harmony.Patch(AccessTools.Method(typeof(BulletPastRoomController), name),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneClientDirectorPrefix"));
            harmony.Patch(AccessTools.Method(typeof(BulletPastRoomController), "TriggerAgumimFloorBreak"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneFloorBreakPostfix"));
            harmony.Patch(AccessTools.Method(typeof(BossFinalRogueLaserGun), "LateUpdate"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneRogueBeamPostfix"));
            harmony.Patch(AccessTools.Method(typeof(ClockhairController), "Start"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneClockStartPrefix"));
            harmony.Patch(AccessTools.Method(typeof(TerminatorPanelController), "Trigger"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneTerminatorPostfix"));
            harmony.Patch(AccessTools.Method(typeof(SpawnManager), "SpawnVFX", new[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) }),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneSpawnPostfix"));
            harmony.Patch(AccessTools.Method(typeof(SpawnManager), "SpawnVFX", new[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(bool) }),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneSpawnPostfix"));
            harmony.Patch(AccessTools.Method(typeof(SpawnManager), "SpawnDebris", new[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) }),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneSpawnPostfix"));
            harmony.Patch(AccessTools.Method(typeof(GameActor), "PlayEffectOnActor", new[] { typeof(GameObject), typeof(Vector3), typeof(bool), typeof(bool), typeof(bool) }),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneActorEffectPostfix"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "WarpToPoint", new[] { typeof(Vector2), typeof(bool), typeof(bool) }),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneWarpPostfix"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "DoSpinfallSpawn"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneSpinfallPostfix"));
            harmony.Patch(AccessTools.Method(typeof(TextBoxManager), "ShowTextBox"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneTextPrefix"));
            harmony.Patch(AccessTools.Method(typeof(TextBoxManager), "ClearTextBox"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneClearTextPrefix"));
            harmony.Patch(AccessTools.Method(typeof(TextBoxManager), "ClearTextBoxImmediate"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneClearTextPrefix"));
            harmony.Patch(AccessTools.Method(typeof(TimeTubeCreditsController), "HandleTimeTubeCredits"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneCreditsPrefix"));
            harmony.Patch(AccessTools.Method(typeof(EndTimesNebulaController), "BecomeInactive"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ArkSceneNebulaInactivePostfix"));
            harmony.Patch(AccessTools.Method(typeof(dfGUIManager), "AddPrefab", new[] { typeof(GameObject) }),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneCompletePanelPostfix"));
            harmony.Patch(AccessTools.Method(typeof(DimensionFogController), "Update"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneFogUpdatePrefix"));
            harmony.Patch(AccessTools.Method(typeof(InfinilichIntroDoer), "ModifyWorld"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneWorldPostfix"));
            harmony.Patch(AccessTools.Method(typeof(MegalichIntroDoer), "BlockPitTiles"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastScenePitTilesPostfix"));
            harmony.Patch(AccessTools.Method(typeof(GameManager), "QuickRestart", new[] { typeof(QuickRestartOptions) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastSceneRestartPrefix") { priority = Priority.First });
        }

        public static bool PastSceneDeathPrefix(Component __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            Type controllerType = __instance.GetType();
            if (!plugin.CanStreamPastSceneDeath(controllerType.Name)) return true;
            if (plugin.IsClient) return false;
            plugin.pastSceneActive = true;
            AIActor actor = __instance.GetComponent<AIActor>();
            int id = -1;
            bool resolved = actor != null && plugin.TryFindEnemyActor(actor, out id);
            // #620：客机死亡看不看得到 boss 全押在这一句上，而 `TryFindEnemyActor` 要求
            // `enemyStates` 里有这具 actor 且 `floor == hostFloorCounter`。原先这两点都是
            // 从 `PAST-SCENE sources` 的增量倒推的，而那个计数每 5 秒才打一行，
            // 而登记后身体很快被 `Object.Destroy` 退掉——m15 就是因此把「漏采」读成了
            // 「没登记」。这一行直接给出解析结果，不再靠推断。
            plugin.LogBoth("PAST-DEATH-PREFIX type=" + controllerType.Name
                + " actor=" + (actor != null ? 1 : 0) + " id=" + (resolved ? id.ToString() : "-")
                + " floor=" + plugin.hostFloorCounter);
            if (resolved)
            {
                plugin.pastSceneBodies[id] = new PastSceneBody { Actor = actor, Root = actor.gameObject };
                plugin.RegisterPastSceneObject(actor.gameObject, "body/" + id);
            }
            FieldInfo[] deathFields;
            if (!PastSceneDeathFields.TryGetValue(controllerType, out deathFields))
                PastSceneDeathFields[controllerType] = deathFields = controllerType.GetFields(BindingFlags.Instance | BindingFlags.Public);
            foreach (FieldInfo field in deathFields)
            {
                object fieldValue = field.GetValue(__instance);
                GameObject prefab = fieldValue as GameObject;
                if (prefab != null) plugin.pastSceneVfxPrefabs.Add(prefab);
                IList prefabs = fieldValue as IList;
                if (prefabs != null) foreach (object value in prefabs)
                {
                    GameObject effect = value as GameObject;
                    if (effect != null) plugin.pastSceneVfxPrefabs.Add(effect);
                }
            }
            LichDeathController lich = __instance as LichDeathController;
            if (lich != null && lich.HellDragVFX != null)
            {
                HellDraggerArbitrary dragger = lich.HellDragVFX.GetComponent<HellDraggerArbitrary>();
                if (dragger != null && dragger.HellDragVFX != null) plugin.pastSceneVfxPrefabs.Add(dragger.HellDragVFX);
            }
            return true;
        }

        public static void PastSceneAgunimDeathPostfix(Component __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient
                || plugin.CanStreamPastSceneDeath("AgunimDeathController")) return;

            // HandlePostDeathExplosionCR sets persistsOnDeath next frame and removes only
            // components. Outside Bullet Past there is no ROOM_C handoff. Release the root
            // once on completion (OnBossDeath starts that coroutine twice), not at timeout.
            HealthHaver health = __instance.GetComponent<HealthHaver>();
            if (health == null) return;
            Action<Vector2> release = null;
            release = delegate
            {
                health.OnDeath -= release;
                UnityEngine.Object.Destroy(health.gameObject);
            };
            health.OnDeath += release;
        }

        public static bool PastSceneAgunimDirectorPrefix()
        {
            return PastSceneClientDirectorPrefix() || !Instance.CanStreamPastSceneDeath("AgunimDeathController");
        }

        public static bool PastSceneStartPrefix(Component __instance, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            plugin.RegisterPastSceneController(__instance);
            if (!plugin.IsClient) return true;
            __result = PastSceneNoLocalDirector();
            return false;
        }

        public static bool PastSceneRobotStartPrefix(RobotPastController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            plugin.RegisterPastSceneController(__instance);
            return !plugin.IsClient;
        }

        public static void PastSceneBulletStartPrefix(BulletPastRoomController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted) plugin.RegisterPastSceneController(__instance);
        }

        public static bool PastSceneClientDirectorPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.sessionStarted || !plugin.IsClient || plugin.pastSceneApplyingControl;
        }

        public static bool PastSceneFogUpdatePrefix(DimensionFogController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || !plugin.pastSceneActive) return true;
            if (__instance != null && GameManager.HasInstance && !GameManager.Instance.IsPaused
                && !GameManager.Instance.IsLoadingLevel && __instance.particleSystem != null)
            {
                __instance.UpdateParticleSystem();
                __instance.UpdateBitsParticleSystem();
            }
            return false;
        }

        public static void PastSceneWorldPostfix(bool value)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted || !plugin.pastSceneActive) return;
            plugin.PublishPastScene(new PastSceneWire.Frame { Kind = PastSceneWire.World, Id = 7,
                Values = new[] { value ? 1f : 0f, 0f } }, true);
        }

        public static void PastScenePitTilesPostfix(MegalichIntroDoer __instance, bool value)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted || !plugin.pastSceneActive
                || __instance.aiActor.ParentRoom == null) return;
            RoomHandler room = __instance.aiActor.ParentRoom;
            plugin.PublishPastScene(new PastSceneWire.Frame { Kind = PastSceneWire.PitTiles, Id = 9,
                Values = new[] { (float)room.area.basePosition.x, room.area.basePosition.y, room.area.dimensions.x,
                    room.area.dimensions.y, value ? 1f : 0f } }, true);
        }

        private static IEnumerator PastSceneNoLocalDirector() { yield break; }

        private void BeginArkScene(ArkController controller)
        {
            RegisterPastSceneController(controller);
            pastSceneVfxPrefabs.Add(ResourceCache.Acquire("Global VFX/VFX_Item_Pickup") as GameObject);
        }

        public static void ArkSceneNebulaInactivePostfix(bool destroy)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || !plugin.sessionStarted || plugin.IsClient || plugin.pastSceneArk == null) return;
            plugin.PublishPastScene(new PastSceneWire.Frame { Kind = PastSceneWire.World, Id = 7,
                Values = new[] { 0f, destroy ? 1f : 0f } }, true);
        }

        public static void PastSceneCompletePanelPostfix(GameObject prefab, dfControl __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || plugin.IsClient || !plugin.sessionStarted || !plugin.pastSceneActive) return;
            if (prefab.name != "PastGameCompletePanel" && prefab.name != "StandardGameCompletePanel") return;
            plugin.pastState.hostPastCompletePanel = (dfPanel)__result;
            plugin.pastState.hostPastCompletePanelSource = "complete/" + prefab.name;
        }

        private void RegisterPastSceneController(Component controller)
        {
            if (pastState.pastSceneControllers.ContainsKey(controller)) return;
            string identity = controller.GetType().Name + "/" + BossChildPath(controller.transform, controller.transform.root);
            BulletPastRoomController bullet = controller as BulletPastRoomController;
            if (bullet != null) identity = "BulletPastRoomController/" + bullet.RoomIdentifier;
            pastState.pastSceneControllers[controller] = identity;
            localPastSceneTargets[identity] = controller;
            pastSceneActive = true;
            if (controller is ArkController) pastSceneArk = (ArkController)controller;
            // #619：这段 Past 是谁的 Past，由**场景里的控制器**决定，不看 `PrimaryPlayer`
            // ——客机上 `PrimaryPlayer` 是本地玩家，他未必就是开场那个角色。
            if (controller is PilotPastController) pastSceneIsPilot = true;
            CollectPastSceneController(controller, identity);
            if (IsClient)
            {
                (controller as MonoBehaviour).StopAllCoroutines();
                PilotPastController pilot = controller as PilotPastController;
                if (pilot != null)
                {
                    pilot.m_pilot = GameManager.Instance.PrimaryPlayer;
                    pilot.m_coop = GameManager.Instance.CurrentGameType == GameManager.GameType.COOP_2_PLAYER
                        ? GameManager.Instance.SecondaryPlayer
                        : null;
                }
                foreach (TalkDoerLite talker in controller.GetComponentsInChildren<TalkDoerLite>(true))
                {
                    talker.StopAllCoroutines();
                    talker.enabled = false;
                }
                ArkController ark = controller as ArkController;
                if (ark != null)
                {
                    SpriteOutlineManager.RemoveOutlineFromSprite(ark.sprite);
                    SpriteOutlineManager.RemoveOutlineFromSprite(ark.LidAnimator.sprite);
                }
            }
        }

        private void CollectPastSceneController(Component controller, string identity)
        {
            Type type = controller.GetType();
            FieldInfo[] fields;
            if (!PastSceneControllerFields.TryGetValue(type, out fields))
            {
                string[] names;
                if (controller is PilotPastController) names = new[] { "FriendTalker", "HegemonyShip", "AdditionalHegemonyShips", "FloatingCrap", "TheRock", "Quad" };
                else if (controller is PastLabMarineController) names = new[] { "LeftRedMarine", "LeftGreenMarine", "RightRedMarine", "RightGreenMarine", "AreaDoor", "CellDoor", "VictoryTalkDoer", "TerrorPortal" };
                else if (controller is RobotPastController) names = new[] { "WelcomeBot", "EmperorBot", "EmperorSprite" };
                else if (controller is BulletPastRoomController) names = new[] { "AgunimPreDeathTalker", "AgunimPostDeathTalker", "AgunimFloorChunk", "ThroneRoomDoor", "ThroneRoomDoorTrigger", "EntranceWarp", "ExitWarp" };
                else if (controller is ArkController) names = new[] { "LidAnimator", "ChestAnimator", "PoofAnimator", "LightSpriteBeam", "HellCrackSprite" };
                else names = new string[0];
                fields = new FieldInfo[names.Length];
                for (int index = 0; index < names.Length; index++) fields[index] = PastSceneField(type, names[index]);
                PastSceneControllerFields[type] = fields;
            }
            ArkController ark = controller as ArkController;
            if (ark != null)
            {
                RegisterPastSceneObject(ark.gameObject, identity);
                for (int index = 0; index < ark.ParallaxTransforms.Count; index++)
                    RegisterPastSceneValue(ark.ParallaxTransforms[index], identity + "/parallax/" + index);
                if (!IsClient)
                {
                    Transform heldGun = ark.m_heldPastGun;
                    if (heldGun != null) RegisterPastSceneObject(heldGun.gameObject, identity + "/held-gun");
                }
            }
            foreach (FieldInfo field in fields)
            {
                if (field == null) continue;
                object value = field.GetValue(controller);
                string path = identity + "/" + field.Name;
                Array array = value as Array;
                if (array != null)
                {
                    for (int index = 0; index < array.Length; index++) RegisterPastSceneValue(array.GetValue(index), path + "/" + index);
                }
                else RegisterPastSceneValue(value, path);
            }
            RobotPastController robot = controller as RobotPastController;
            if (robot != null && !IsClient)
            {
                IDictionary robots = robot.m_extantRobots;
                foreach (DictionaryEntry entry in robots) RegisterPastSceneValue(entry.Value, identity + "/robot/" + entry.Key);
            }
        }

        private void RegisterPastSceneValue(object value, string identity)
        {
            Component component = value as Component;
            GameObject root = component != null ? component.gameObject : value as GameObject;
            if (root == null) return;
            Component previous;
            bool alreadyRegistered = localPastSceneTargets.TryGetValue(identity, out previous) && previous == component;
            if (component != null) localPastSceneTargets[identity] = component;
            RegisterPastSceneObject(root, identity);
            if (IsClient && !alreadyRegistered && component is TalkDoerLite)
            {
                MonoBehaviour behaviour = (MonoBehaviour)component;
                behaviour.StopAllCoroutines();
                behaviour.enabled = false;
            }
        }

        private uint PastSceneId(string identity)
        {
            uint id;
            if (!pastSceneIds.TryGetValue(identity, out id)) { id = ++pastSceneNextId; pastSceneIds[identity] = id; }
            return id;
        }

        private void RegisterPastSceneObject(GameObject root, string identity)
        {
            if (root == null) return;
            if (!IsClient)
            {
                float now = Time.unscaledTime;
                float scanAt;
                if (pastSceneRootScans.TryGetValue(root, out scanAt) && now < scanAt) return;
                pastSceneRootScans[root] = now + 0.5f;
            }
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null || renderer.GetComponent<ParticleSystem>() == null && renderer.GetComponent<MeshFilter>() == null) continue;
                string path = identity + "/" + BossChildPath(renderer.transform, root.transform);
                if (IsClient)
                {
                    localPastSceneSources[path] = renderer;
                    if (identity.StartsWith("ArkController/", StringComparison.Ordinal) && !localArkSceneRenderers.ContainsKey(renderer))
                        localArkSceneRenderers[renderer] = renderer.enabled;
                }
                else if (!hostPastSceneSources.ContainsKey(renderer))
                    hostPastSceneSources[renderer] = new PastSceneSource
                    {
                        Renderer = renderer,
                        Id = ++pastSceneNextId,
                        Identity = path,
                        CacheMeshSnapshots = true,
                        IsRogueBeam = path != null && path.StartsWith("rogue-beam/", StringComparison.Ordinal)
                    };
            }
        }

        public static void PastSceneRogueBeamPostfix(BossFinalRogueLaserGun __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted || !plugin.pastSceneActive) return;
            // #619：w32 实测 rogue-beam 一条都没登记，但 rogue-gun 每帧都在——
            // 要么这个 postfix 根本没被调（patch 没挂上），要么 `m_laserBeam` 一直 null。
            // 两个计数直接分开这两种情况。
            plugin.pastState.pastBeamCalls++;
            BasicBeamController beam = __instance.m_laserBeam;
            if (beam != null) { plugin.pastState.pastBeamNonNull++; plugin.RegisterPastSceneObject(beam.gameObject, "rogue-beam/" + plugin.PastSceneId("rogue-beam-instance/" + beam.GetInstanceID())); }
            plugin.RegisterPastSceneObject(__instance.gameObject, "rogue-gun/" + BossChildPath(__instance.transform, __instance.ship.transform));
        }

        public static void PastSceneClockStartPrefix(ClockhairController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && !plugin.IsClient && plugin.pastSceneActive)
            {
                plugin.pastState.hostPastClockhair = __instance;
                plugin.RegisterPastSceneObject(__instance.gameObject, "Clockhair");
            }
        }

        public static void PastSceneTerminatorPostfix(TerminatorPanelController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && !plugin.IsClient && plugin.pastSceneActive) plugin.pastState.hostPastTerminator = __instance;
        }

        public static void PastSceneSpawnPostfix(GameObject prefab, GameObject __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted || __result == null
                || !plugin.pastSceneVfxPrefabs.Contains(prefab)) return;
            plugin.RegisterPastSceneObject(__result, "death-effect/" + plugin.PastSceneId("effect-instance/" + __result.GetInstanceID()));
        }

        public static void PastSceneActorEffectPostfix(GameObject effect, GameObject __result)
        {
            if (__result != null) PastSceneSpawnPostfix(effect, __result);
        }

        private bool TryRetainPastSceneTerminal(int id, AIActor actor)
        {
            if (!IsClient || actor == null) return false;
            bool supported = false;
            foreach (string type in PastSceneDeathTypes)
                if (actor.GetComponent(type) != null && CanStreamPastSceneDeath(type)) { supported = true; break; }
            if (!supported) return false;
            pastSceneActive = true;
            int token = actor.gameObject.GetInstanceID();
            retiringVisuals.Begin(token, Time.unscaledTime);
            pastSceneBodies[id] = new PastSceneBody { Actor = actor, Root = actor.gameObject, Token = token };
            foreach (Renderer renderer in actor.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
            foreach (SpeculativeRigidbody body in actor.GetComponentsInChildren<SpeculativeRigidbody>(true)) body.enabled = false;
            actor.gameObject.SetActive(false);
            if (pastSceneEndedBodies.Contains(id)) ReleasePastSceneBody(id, RetiringVisualReason.ClipDone);
            return true;
        }

        private void ReleasePastSceneBody(int id, RetiringVisualReason reason)
        {
            PastSceneBody body;
            if (!pastSceneBodies.TryGetValue(id, out body)) return;
            pastSceneBodies.Remove(id);
            if (IsClient)
            {
                retiringVisuals.Dispose(body.Token, reason, Time.unscaledTime);
                if (body.Root != null) UnityEngine.Object.Destroy(body.Root);
            }
        }

        public static void PastSceneWarpPostfix(PlayerController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted || !plugin.pastSceneActive
                || !__instance.IsPrimaryPlayer) return;
            Vector3 point = __instance.transform.position;
            plugin.PublishPastScene(new PastSceneWire.Frame { Kind = PastSceneWire.Warp, Id = 5,
                Values = new[] { point.x, point.y, -1f } }, true);
        }

        public static void PastSceneSpinfallPostfix(PlayerController __instance, float invisibleDelay)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted || !plugin.pastSceneActive
                || !__instance.IsPrimaryPlayer) return;
            Vector3 point = __instance.transform.position;
            plugin.PublishPastScene(new PastSceneWire.Frame { Kind = PastSceneWire.Warp, Id = 5,
                Values = new[] { point.x, point.y, invisibleDelay } }, true);
        }

        public static void PastSceneFloorBreakPostfix(BulletPastRoomController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted || __instance.AgunimFloorChunk == null) return;
            IntVector2 cell = __instance.m_agunimFloorBasePosition;
            plugin.PublishPastScene(new PastSceneWire.Frame { Kind = PastSceneWire.FloorBreak, Id = 6,
                Source = "BulletPastRoomController/" + __instance.RoomIdentifier, Values = new[] { (float)cell.x, cell.y } }, true);
        }

        public static void PastSceneBulletRoomBClearedPostfix(BulletPastRoomController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted || __instance == null) return;
            plugin.PublishPastScene(new PastSceneWire.Frame { Kind = PastSceneWire.Door, Id = 11,
                Source = "BulletPastRoomController/" + __instance.RoomIdentifier, Values = new[] { 1f, 0f } }, true);
        }

        public static bool PastSceneBulletGunonPitfallPrefix(BulletPastRoomController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) return true;
            // Client does not spawn a native GunonIntroDoer during pitfall transition; running vanilla
            // DoGunonPitfall() dereferences gunonIntroDoer.GetComponent<GenericIntroDoer>() and throws NRE.
            if (Pixelator.HasInstance) Pixelator.Instance.FadeToBlack(1.5f, true);
            return false;
        }

        public static void PastSceneTextPrefix(Vector3 worldPosition, Transform parent, float duration, string text, string audioTag)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted || !plugin.pastSceneActive || parent == null) return;
            uint id;
            if (!plugin.pastState.hostPastSceneTextIds.TryGetValue(parent, out id))
            {
                id = ++plugin.pastSceneNextId;
                plugin.pastState.hostPastSceneTextIds[parent] = id;
            }
            PastSceneWire.Frame frame = new PastSceneWire.Frame { Kind = PastSceneWire.Dialogue, Id = id, Visible = true,
                Source = audioTag, Text = text, Values = new[] { worldPosition.x, worldPosition.y, worldPosition.z, duration } };
            plugin.pastState.hostPastSceneTexts[parent] = frame;
            plugin.PublishPastScene(frame, true);
        }

        public static void PastSceneClearTextPrefix(Transform parent)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || parent == null) return;
            PastSceneWire.Frame frame;
            if (!plugin.pastState.hostPastSceneTexts.TryGetValue(parent, out frame)) return;
            frame.Visible = false;
            plugin.PublishPastScene(frame, true);
        }

        private bool clientEndingAnthemPlayed;
        private bool hostEndingWatchdogActive;

        partial void OnSequentialPastCreditsIntercept(ref bool intercepted, ref IEnumerator waitRoutine);
        partial void OnClientSequentialPastTransitionFrame(PastSceneWire.Frame frame);
        partial void OnClientSeqPastOverlayFilter(byte kind, ushort pktFloor, ref bool block);

        public static bool PastSceneCreditsPrefix(ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (!plugin.IsClient)
            {
                bool intercepted = false;
                IEnumerator waitRoutine = null;
                plugin.OnSequentialPastCreditsIntercept(ref intercepted, ref waitRoutine);
                if (intercepted)
                {
                    __result = waitRoutine;
                    return false;
                }
                // #12/#13: Stop boss music loop (e.g. Play_MUS_Lich_Transition_01) when
                // TimeTube credits begin so the ending anthem plays cleanly without being
                // overwritten, and arm a settlement watchdog for Double Lich / Lich endings.
                plugin.bossMusicPlayback.StopHostForCredits();
                if (!plugin.hostEndingWatchdogActive)
                {
                    plugin.hostEndingWatchdogActive = true;
                    plugin.StartCoroutine(plugin.HostEndingSettlementWatchdogCR(plugin.hostFloorCounter, plugin.sessionEpoch));
                }
                return true;
            }
            if (!plugin.pastSceneActive) return true;
            __result = PastSceneNoLocalDirector();
            return false;
        }

        private IEnumerator HostEndingSettlementWatchdogCR(int floorAtStart, uint epochAtStart)
        {
            try
            {
                // Wait for TimeTube credits to start and finish.
                float waitStart = 0f;
                while (waitStart < 15f && !TimeTubeCreditsController.IsTimeTubing)
                {
                    if (!sessionStarted || IsClient || hostFloorCounter != floorAtStart || sessionEpoch != epochAtStart
                        || IsSequentialPastTransitionLocked() || HasEligibleQueuedSequentialPast())
                        yield break;
                    waitStart += Time.unscaledDeltaTime;
                    yield return null;
                }
                while (TimeTubeCreditsController.IsTimeTubing)
                {
                    if (!sessionStarted || IsClient || hostFloorCounter != floorAtStart || sessionEpoch != epochAtStart
                        || IsSequentialPastTransitionLocked() || HasEligibleQueuedSequentialPast())
                        yield break;
                    yield return null;
                }
                // After TimeTube credits end, vanilla HandlePastBeingShot takes ~20.65s scaled to open
                // Ammonomicon victory page. Wait up to 30s; if settlement still hasn't opened,
                // force-open victory settlement so host and clients never stall (#13).
                float postWait = 0f;
                while (postWait < 30f)
                {
                    if (!sessionStarted || IsClient || hostFloorCounter != floorAtStart || sessionEpoch != epochAtStart
                        || settlementPending || settlementFinalized || victorySettlementRequested
                        || IsSequentialPastTransitionLocked() || HasEligibleQueuedSequentialPast())
                        yield break;
                    postWait += Time.unscaledDeltaTime;
                    yield return null;
                }
                if (sessionStarted && !IsClient && hostFloorCounter == floorAtStart && sessionEpoch == epochAtStart
                    && !settlementPending && !settlementFinalized && !victorySettlementRequested
                    && !IsSequentialPastTransitionLocked() && !HasEligibleQueuedSequentialPast())
                {
                    LogBoth("ENDING-WATCHDOG: forcing victory settlement after Lich/Past credits completed.");
                    PublishHostVictoryOutcome();
                    RequestVictorySettlement(2, nativeVictoryPage: false);
                }
            }
            finally
            {
                hostEndingWatchdogActive = false;
            }
        }

        public static bool PastSceneRestartPrefix(QuickRestartOptions options)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.pastSceneActive || plugin.coordinatedRestart) return true;
            if (plugin.IsClient) return plugin.pastSceneApplyingControl;
            plugin.PublishPastScene(new PastSceneWire.Frame { Kind = PastSceneWire.Outcome, Id = 4,
                Text = GameManager.LastUsedPlayerPrefab != null ? GameManager.LastUsedPlayerPrefab.name : "",
                Values = new[] { 1f, options.GunGame ? 1f : 0f, (float)options.ChallengeMode, options.BossRush ? 1f : 0f,
                    options.NumMetas, 0f } }, true);
            return true;
        }

        private void PublishPastSceneSample(PastSceneWire.Frame frame, bool control)
        {
            if (frame == null) return;
            if (!IsClient && IsSequentialPastTransitionLocked()
                && frame.Kind != PastSceneWire.SequentialTransition
                && frame.Kind != PastSceneWire.Outcome)
                return;
            PastSceneSource source;
            if (!pastState.pastSceneSampleStates.TryGetValue(frame.Id, out source))
                pastState.pastSceneSampleStates[frame.Id] = source = new PastSceneSource();
            if (!source.ShouldPublishSample(frame, Time.unscaledTime)) return;
            PublishPastScene(frame, control);
        }

        private byte[][] PublishPastScene(PastSceneWire.Frame frame, bool control)
        {
            if (frame == null) return null;
            if (frame.Kind == PastSceneWire.End)
            {
                pastSceneLatestStates.Remove(frame.Id);
                pastSceneSends.Remove(frame.Id);
            }
            frame.Floor = (ushort)hostFloorCounter;
            frame.Sequence = ++pastSceneSequence;
            byte[][] packets = PastSceneWire.Encode(frame, ProtocolRevision);
            if (frame.Source != null && frame.Source.StartsWith("body/", StringComparison.Ordinal))
            {
                // #620：一条 body 帧要拆成几个包，直接决定它能不能在
                // `pastSceneLatestStates[id]` 被下一帧覆盖之前发完。
                pastBodyPackets += packets.Length;
            }
            if (frame.Kind != PastSceneWire.SequentialTransition && control)
            {
                pastSceneControls[frame.Id] = packets;
            }
            if (PastSceneWire.IsControl(frame.Kind))
            {
                foreach (byte[] packet in packets) if (BroadcastWorldPacket(packet)) pastSceneSent++;
            }
            else pastSceneLatestStates[frame.Id] = packets;
            return packets;
        }

        private void PublishPastSceneRenderer(PastSceneSource source, PastSceneWire.Frame frame, float now)
        {
            if (frame == null) return;
            if (!IsClient && IsSequentialPastTransitionLocked()
                && frame.Kind != PastSceneWire.SequentialTransition
                && frame.Kind != PastSceneWire.Outcome)
                return;
            if (!(source.IsRogueBeam ? source.ShouldPublishFrame(frame, now) : source.ShouldPublishSample(frame, now))) return;
            if (!source.LastPublishWasRefresh || source.CachedPackets == null)
            {
                byte[][] packets = PublishPastScene(frame, false);
                if (source.CacheMeshSnapshots && frame.Kind == PastSceneWire.Mesh && !source.IsRogueBeam)
                {
                    source.CachedPackets = packets;
                    source.NextMeshKeyframeAt = now + PastSceneSource.MeshKeyframeSeconds;
                }
                else source.CachedPackets = null;
                return;
            }
            if (pastSceneSends.ContainsKey(frame.Id)) return;
            if (now >= source.NextMeshKeyframeAt)
            {
                source.CachedPackets = PastSceneWire.WithSequence(source.CachedPackets, ++pastSceneSequence);
                source.NextMeshKeyframeAt = now + PastSceneSource.MeshKeyframeSeconds;
            }
            pastSceneLatestStates[frame.Id] = source.CachedPackets;
        }

        private void SendPastSceneStates()
        {
            foreach (KeyValuePair<uint, byte[][]> state in pastSceneLatestStates)
            {
                PastSceneSend send;
                if (!pastSceneSends.TryGetValue(state.Key, out send)) pastSceneSends[state.Key] = send = new PastSceneSend();
                send.Packets = state.Value;
                send.Next = 0;
            }
            pastSceneLatestStates.Clear();
            int budget = 48;
            while (budget > 0 && pastSceneSends.Count > 0)
            {
                bool progressed = false;
                pastSceneSendIds.Clear();
                pastSceneSendIds.AddRange(pastSceneSends.Keys);
                foreach (uint id in pastSceneSendIds)
                {
                    PastSceneSend send = pastSceneSends[id];
                    if (!BroadcastWorldPacket(send.Packets[send.Next])) continue;
                    pastSceneSent++;
                    send.Next++;
                    budget--;
                    progressed = true;
                    if (send.Next == send.Packets.Length) pastSceneSends.Remove(id);
                    if (budget == 0) break;
                }
                if (!progressed) break;
            }
        }

        private static PastSceneWire.Frame ReadPastSceneRenderer(PastSceneSource source)
        {
            PastSceneWire.Frame frame = PastSceneCapture.ReadRenderer(source.Renderer, source.Id, source.Identity);
            if (frame != null)
            {
                if (!source.IsRogueBeam) source.LastMeshFrame = frame.Kind == PastSceneWire.Mesh ? frame : null;
                return frame;
            }
            if (source.LastMeshFrame != null) source.LastMeshFrame.Visible = false;
            return source.LastMeshFrame;
        }

        private void RefreshPastSceneRoots(float now)
        {
            if (now < pastState.pastSceneControllerScanAt) return;
            pastState.pastSceneControllerScanAt = now + 0.5f;
            pastState.pastScenePrunedControllers.Clear();
            foreach (KeyValuePair<Component, string> entry in pastState.pastSceneControllers)
            {
                if (entry.Key == null) pastState.pastScenePrunedControllers.Add(entry.Key);
                else CollectPastSceneController(entry.Key, entry.Value);
            }
            foreach (Component destroyed in pastState.pastScenePrunedControllers) pastState.pastSceneControllers.Remove(destroyed);
            pastState.pastScenePrunedRoots.Clear();
            foreach (GameObject root in pastSceneRootScans.Keys)
                if (root == null) pastState.pastScenePrunedRoots.Add(root);
            foreach (GameObject destroyed in pastState.pastScenePrunedRoots) pastSceneRootScans.Remove(destroyed);
        }

        private void TickPastScene()
        {
            if (pastSceneViewFrame != null && (!sessionStarted || !IsClient))
            {
                ClearPastScene();
                return;
            }
            if (!sessionStarted || !GameManager.HasInstance) return;
            GameManager manager = GameManager.Instance;
            if (settlementPending || settlementFinalized)
            {
                if (pastSceneActive)
                {
                    ClearPastScene();
                    if (!nativeDeathPageOwnsSettlement)
                    {
                        FreezeLocalRunControls();
                        manager.PauseRaw(true);
                    }
                }
                return;
            }
            if (pastSceneViewFrame != null && (sinceLastRx >= PeerTimeout
                || (!manager.IsLoadingLevel && Time.unscaledTime - pastSceneLastViewAt > 5f)))
            {
                ClearPastScene();
                return;
            }
            if (manager.IsLoadingLevel) return;
            if (IsClient && pastSceneArk == null && (pastSceneViewFlags & PastSceneWire.ViewFlags.Ark) != 0
                && float.IsPositiveInfinity(pastSceneDiscoverAt))
            {
                pastSceneDiscoverStage = 4;
                pastSceneDiscoverAt = Time.unscaledTime;
            }
            if (Time.unscaledTime >= pastSceneDiscoverAt)
            {
                int stage = pastSceneDiscoverStage;
                pastSceneDiscoverStage = (stage + 1) % 5;
                pastSceneDiscoverAt = pastSceneDiscoverStage == 0 ? float.PositiveInfinity : Time.unscaledTime;
                if (stage == 0)
                    foreach (PilotPastController controller in UnityEngine.Object.FindObjectsOfType<PilotPastController>()) RegisterPastSceneController(controller);
                else if (stage == 1)
                    foreach (PastLabMarineController controller in UnityEngine.Object.FindObjectsOfType<PastLabMarineController>()) RegisterPastSceneController(controller);
                else if (stage == 2)
                    foreach (RobotPastController controller in UnityEngine.Object.FindObjectsOfType<RobotPastController>()) RegisterPastSceneController(controller);
                else if (stage == 3)
                    foreach (BulletPastRoomController controller in UnityEngine.Object.FindObjectsOfType<BulletPastRoomController>()) RegisterPastSceneController(controller);
                else if (IsClient && (pastSceneViewFlags & PastSceneWire.ViewFlags.Ark) != 0)
                {
                    foreach (ArkController controller in UnityEngine.Object.FindObjectsOfType<ArkController>()) RegisterPastSceneController(controller);
                    if (pastSceneArk == null)
                    {
                        pastSceneDiscoverStage = 4;
                        pastSceneDiscoverAt = Time.unscaledTime + 0.5f;
                    }
                }
            }
            if (!IsClient && IsSequentialPastTransitionLocked()) return;
            if (!pastSceneActive) return;
            RefreshPastSceneRoots(Time.unscaledTime);
            if (Time.unscaledTime >= pastState.pastSceneDiagAt)
            {
                pastState.pastSceneDiagAt = Time.unscaledTime + 5f;
                LogBoth("PAST-SCENE tx=" + pastSceneSent + " rx=" + pastSceneReceived + " sources=" + hostPastSceneSources.Count
                    + " views=" + pastSceneViews.Count + " controls=" + pastSceneControls.Count + " pending=" + pastSceneSends.Count
                    + " bodyFrames=" + pastBodyFrames + " bodyNull=" + pastBodyNullFrames
                    + " bodyPkts=" + pastBodyPackets + " bodyRx=" + pastBodyFramesClient
                    + " bodyBlocked=" + pastBodyBlocked + " bodyEnds=" + pastBodyEndsClient
                    + " endRenderer=" + pastBodyEndsRenderer + " endSynthetic=" + pastBodyEndsSynthetic
                    + " bodyEndFirst=" + (pastBodyEndFirst == null ? "-" : pastBodyEndFirst)
                    + " bodyLast=" + (pastBodyLast == null ? "-" : pastBodyLast));
                // #619：`ShaderCache.Acquire` 取不到时材质会是坏的，此后每帧 ApplyMaterial 都 NRE。
                // 这里把取不到的 shader 名一次性打出来，用来区分「换层后被卸载」与「客机根本没有」。
                string[] missing = PastSceneVisual.TakeMissingShaderNames();
                if (missing.Length > 0)
                    LogBoth("PAST-SHADER-MISSING count=" + missing.Length + " names=" + string.Join(" | ", missing)
                        + " owners=" + string.Join(" | ", PastSceneVisual.TakeMissingShaderOwners()));
                else PastSceneVisual.TakeMissingShaderOwners();
                // #619：客机背景是浅白雾、主机是深紫星空。已排除「星云系统不同步」
                // （Pilot Past 不碰 EndTimesNebulaController）。剩下的候选需要读数区分：
                // 场景里到底有没有那块背景、Pixelator 的背景相关开关两端是否一致。
                Pixelator pix = Pixelator.HasInstance ? Pixelator.Instance : null;
                int camCount = Camera.allCamerasCount;
                LogBoth("PAST-BG-DIAG client=" + (IsClient ? 1 : 0)
                    + " gbuffer=" + (pix != null && pix.DoRenderGBuffer ? 1 : 0)
                    + " finalNonFaded=" + (pix != null && pix.DoFinalNonFadedLayer ? 1 : 0)
                    + " occlusion=" + (pix != null && pix.DoOcclusionLayer ? 1 : 0)
                    + " additionalBG=" + (pix != null && pix.AdditionalBGCamera != null ? 1 : 0)
                    + " cameras=" + camCount
                    + " fade=" + (pix != null ? pix.fade.ToString("F2") : "?")
                    + " fadeColor=" + (pix != null ? pix.FadeColor.ToString() : "?"));
                // #619：`Quad` 是 fs_pilot 的星空背景（bundle 直读：material=`starnest_test`、
                // shader=`Starnest_Replacement_Cheap`），它被 `PilotPastController.Quad` 字段
                // 登记进 `localPastSceneSources`，客机每帧把该表里的 renderer 全 `enabled=false`。
                // 这里把两端各自的身份表打出来，确认 Quad 是否在主机发布名单里、客机是否关掉了它。
                if (IsClient)
                {
                    int quadLocal = 0, quadOff = 0;
                    System.Text.StringBuilder namesBuilder = new System.Text.StringBuilder();
                    foreach (KeyValuePair<string, Renderer> entry in localPastSceneSources)
                    {
                        namesBuilder.Append(" [").Append(entry.Key).Append("]=")
                            .Append(entry.Value != null && entry.Value.enabled ? '1' : '0');
                        if (entry.Key.IndexOf("/Quad", StringComparison.Ordinal) < 0) continue;
                        quadLocal++;
                        if (entry.Value != null && !entry.Value.enabled) quadOff++;
                    }
                    LogStatusSample(ref pastState.pastSceneQuadLog, "PAST-QUAD-DIAG local=" + quadLocal + " disabled=" + quadOff
                        + " tracked=" + localPastSceneSources.Count + " names=" + namesBuilder.ToString(), Time.unscaledTime, quadLocal == quadOff);
                }
                else
                {
                    int quadHost = 0;
                    foreach (KeyValuePair<Renderer, PastSceneSource> entry in hostPastSceneSources)
                        if (entry.Value.Identity.IndexOf("/Quad", StringComparison.Ordinal) >= 0) quadHost++;
                    LogStatusSample(ref pastState.pastSceneQuadLog, "PAST-QUAD-DIAG host=" + quadHost
                        + " tracked=" + hostPastSceneSources.Count, Time.unscaledTime, true);
                }
                // #619：主机那两道巨型激光（`BossFinalRogueLaserGun`，`FireBeam` 里
                // `Instantiate(projectile.gameObject)` 出的 `BasicBeamController`）。
                // w32 实测：两端的 rogue-beam 条目**都在**，客机侧 renderer 开着、层级激活、
                // 材质槽满、位置正确，画面上却没有。所以「没发/没建/不可见」都已排除，
                // 现在两端各读一次网格的顶点数与三角形数，看几何本身是不是空的。
                if (IsClient)
                {
                    string beams = "";
                    foreach (KeyValuePair<uint, PastSceneVisual> entry in pastSceneViews)
                        if (entry.Value.Source.IndexOf("rogue-", StringComparison.Ordinal) >= 0)
                            beams += " [" + entry.Key + "]" + entry.Value.Describe();
                    LogBoth("PAST-BEAM-DIAG client views=" + pastSceneViews.Count
                        + " rogue=" + (beams.Length == 0 ? "none" : beams));
                }
                else
                {
                    string beams = "";
                    foreach (KeyValuePair<Renderer, PastSceneSource> entry in hostPastSceneSources)
                    {
                        if (entry.Value.Identity.IndexOf("rogue-", StringComparison.Ordinal) < 0) continue;
                        MeshFilter filter = entry.Key != null ? entry.Key.GetComponent<MeshFilter>() : null;
                        Mesh mesh = filter != null ? filter.sharedMesh : null;
                        int points = mesh != null ? mesh.vertexCount : 0;
                        Material beamMat = entry.Key != null ? entry.Key.sharedMaterial : null;
                        beams += " " + entry.Value.Identity + "=" + (entry.Key != null && entry.Key.enabled ? 1 : 0)
                            + ":g" + (points > 0 ? points + "/" + (mesh.subMeshCount > 0 ? mesh.GetTriangles(0).Length : 0) : "0")
                            // 顶点数相同不代表铺开得一样远。光束的网格由 `tk2dTiledSprite` 按
                            // `dimensions` 现算，顶点塌在原点时数量不变、长度却是 0。
                            + ":b" + (mesh != null ? mesh.bounds.size.x.ToString("F1") + "x" + mesh.bounds.size.y.ToString("F1") : "0")
                            + ":L" + (entry.Key != null ? entry.Key.gameObject.layer : -1) + ":"
                            + (entry.Key != null ? entry.Key.sortingLayerID : 0) + ":"
                            + (entry.Key != null ? entry.Key.sortingOrder : 0)
                            // w35：客机 laser view 的 `_EmissivePower` 读到 0.0，而 shader 是
                            // `Brave/LitTk2dCustomFalloffTiltedCutoutEmissive`。主机侧同样的读数
                            // 才能判断这是「客机丢了值」还是「两端本来就 0」。
                            + ":s{" + (beamMat != null && beamMat.shader != null ? beamMat.shader.name : "-") + "}"
                            + ":e" + (beamMat != null && beamMat.HasProperty("_EmissivePower")
                                ? beamMat.GetFloat("_EmissivePower").ToString("F1") : "n/a")
                            // 客机侧 `_OverrideColor` 读到 n/a（材质没这个属性）。主机若也是 n/a，
                            // 说明 beam 材质本来就不带它；若有，就是客机少建了属性。
                            + ":o" + (beamMat != null && beamMat.HasProperty("_OverrideColor")
                                ? beamMat.GetVector("_OverrideColor").w.ToString("F2") : "n/a")
                            + ":t" + (beamMat != null && beamMat.mainTexture != null ? beamMat.mainTexture.name : "none")
                            // 303 张纹理都叫 `atlas0`，名字分不出客机取到的是哪一张。
                            // 尺寸可以，两端一致才证明用的是同一张图集。
                            + ":ts" + (beamMat != null && beamMat.mainTexture != null
                                ? beamMat.mainTexture.width + "x" + beamMat.mainTexture.height : "0x0");
                    }
                    LogBoth("PAST-BEAM-DIAG host sources=" + hostPastSceneSources.Count
                        + " calls=" + pastState.pastBeamCalls + " beamNonNull=" + pastState.pastBeamNonNull
                        + " rogue=" + (beams.Length == 0 ? "none" : beams));
                }
            }
            if (IsClient)
            {
                ApplyPastSceneView();
                ApplyPastScenePlayer();
                // 本地原件让位给远端复制品——但 `PilotPastController.Quad` 是滚动星空背景板
                // （bundle 直读：material=`starnest_test`）。它由 `PilotPastController.Update()`
                // 每帧改 `_PositionX/_PositionY` 滚动（`PilotPastController.cs:162-175`），
                // 滚动量是本端自己的时间积分，远端复制品反而对不上；而且客机的复制品实测
                // 没建出来（w30：主机 sources=21 / 客机 views=20），关掉本地就等于背景全黑。
                // 所以背景板保持本地可见，其余照旧。
                foreach (KeyValuePair<string, Renderer> entry in localPastSceneSources)
                    if (entry.Value != null && (entry.Key.StartsWith("ArkController/", StringComparison.Ordinal)
                        || entry.Key.IndexOf("/Quad", StringComparison.Ordinal) < 0))
                        entry.Value.enabled = false;
                foreach (PastSceneWire.Frame frame in new List<PastSceneWire.Frame>(pastSceneDeferredTargets.Values))
                    if (localPastSceneTargets.ContainsKey(frame.Source))
                    {
                        pastSceneDeferredTargets.Remove(frame.Id);
                        ApplyPastSceneFrame(frame);
                    }
                return;
            }
            if (!hosting) return;
            SendPastSceneStates();
            if (Time.unscaledTime < pastState.pastSceneSampleAt) return;
            pastState.pastSceneSampleAt = Time.unscaledTime + 0.05f;
            bool marine = false;
            bool bullet = false;
            foreach (Component controller in pastState.pastSceneControllers.Keys)
            {
                if (controller is PastLabMarineController) marine = true;
                if (controller is BulletPastRoomController) bullet = true;
            }
            bool hostScanDue = Time.unscaledTime >= pastState.pastSceneHostScanAt;
            int scanStage = pastState.pastSceneHostScanStage;
            if (hostScanDue)
            {
                pastState.pastSceneHostScanStage = (scanStage + 1) % 6;
                if (pastState.pastSceneHostScanStage == 0) pastState.pastSceneHostInitialScanComplete = true;
                pastState.pastSceneHostScanAt = Time.unscaledTime + (pastState.pastSceneHostInitialScanComplete ? 0.25f : 0.05f);
                if (scanStage == 0) pastState.pastSceneCachedDioramas = UnityEngine.Object.FindObjectsOfType<TitleDioramaController>();
                else if (scanStage == 1) pastState.pastSceneCachedTunnels = UnityEngine.Object.FindObjectsOfType<TunnelThatCanKillThePast>();
                else if (scanStage == 5 && marine) pastSceneCachedFog = UnityEngine.Object.FindObjectsOfType<DimensionFogController>();
            }
            if (marine)
            {
                foreach (DimensionFogController fog in pastSceneCachedFog)
                {
                    if (fog == null) continue;
                    string identity = "marine-fog/" + BossChildPath(fog.transform, fog.transform.root);
                    RegisterPastSceneObject(fog.gameObject, identity);
                    PublishPastSceneSample(new PastSceneWire.Frame { Kind = PastSceneWire.Fog, Id = PastSceneId(identity + "/state"), Source = identity,
                        Values = new[] { fog.radius, fog.targetRadius, (float)(int)fog.m_state } }, false);
                }
            }
            foreach (TitleDioramaController diorama in pastState.pastSceneCachedDioramas)
                if (diorama != null && diorama.PastIslandSprite != null)
                {
                    RegisterPastSceneObject(diorama.gameObject, "past-diorama");
                    if (diorama.m_fadeCamera != null) PublishPastSceneCamera(diorama.m_fadeCamera, "past-diorama/camera");
                }
            foreach (TunnelThatCanKillThePast tunnel in pastState.pastSceneCachedTunnels)
            {
                if (tunnel == null) continue;
                RegisterPastSceneObject(tunnel.gameObject, "credits-tunnel");
                if (tunnel.targetTunnel != null) PublishPastSceneTunnel(tunnel.targetTunnel);
                Camera camera = tunnel.GetComponentInChildren<Camera>();
                if (camera != null) PublishPastSceneCamera(camera, "credits-tunnel/camera");
            }
            foreach (tk2dSpriteFromTexture sprite in (hostScanDue && scanStage == 2 && bullet
                ? (Component[])UnityEngine.Object.FindObjectsOfType<tk2dSpriteFromTexture>()
                : EmptyPastComponents))
                if (sprite != null && sprite.name == "ending sprite") RegisterPastSceneObject(sprite.gameObject, "bullet-ending-art");
            if (hostScanDue && scanStage == 3)
                foreach (Component candidate in pastState.pastSceneControllers.Keys)
                {
                    BulletPastRoomController controller = candidate as BulletPastRoomController;
                    if (controller == null || controller.RoomIdentifier != BulletPastRoomController.BulletRoomCategory.ROOM_D
                        || controller.BulletmanEndingQuad == null) continue;
                    foreach (MeshRenderer quad in UnityEngine.Object.FindObjectsOfType<MeshRenderer>())
                        if (quad.name == controller.BulletmanEndingQuad.name + "(Clone)") RegisterPastSceneObject(quad.gameObject, "bullet-ending-quad");
                    break;
                }
            foreach (tk2dSpriteAnimator animator in (hostScanDue && scanStage == 4
                ? (Component[])UnityEngine.Object.FindObjectsOfType<tk2dSpriteAnimator>()
                : EmptyPastComponents))
            {
                if (animator == null) continue;
                if (animator.name == "TimefallCorpse(Clone)") RegisterPastSceneObject(animator.gameObject,
                    "timefall-corpse/" + PastSceneId("timefall-instance/" + animator.GetInstanceID()));
                if (pastSceneArk != null && animator.transform.root.name == pastSceneArk.GunPrefab.name + "(Clone)")
                    RegisterPastSceneObject(animator.transform.root.gameObject, pastState.pastSceneControllers[pastSceneArk] + "/gun");
            }
            pastSceneRemovedScratch.Clear();
            float now = Time.unscaledTime;
            foreach (KeyValuePair<Renderer, PastSceneSource> entry in hostPastSceneSources)
            {
                PastSceneSource source = entry.Value;
                if (source.Renderer == null)
                {
                    PublishPastScene(new PastSceneWire.Frame { Kind = PastSceneWire.End, Id = source.Id, Source = source.Identity }, true);
                    pastSceneRemovedScratch.Add(entry.Key);
                    continue;
                }
                bool visibleNow = source.Renderer.enabled && source.Renderer.gameObject.activeInHierarchy;
                if (source.CanFastSkipInvisible(visibleNow, now)) continue;
                if (!source.IsRogueBeam && source.HasSent && visibleNow == source.LastVisible && now < source.NextSampleAt) continue;
                PastSceneWire.Frame frame = ReadPastSceneRenderer(source);
                if (frame != null) PilotPastPlay.StampRogueBeamDamageFlag(source.Renderer, source.Identity, frame);
                if (frame == null) pastBodyNullFrames++;
                else if (source.Identity.StartsWith("body/", StringComparison.Ordinal))
                {
                    pastBodyFrames++;
                    pastBodyLast = source.Identity + "#" + source.Id;
                }
                if (frame != null) PublishPastSceneRenderer(source, frame, now);
            }
            for (int i = 0; i < pastSceneRemovedScratch.Count; i++) hostPastSceneSources.Remove(pastSceneRemovedScratch[i]);
            foreach (Transform parent in new List<Transform>(pastState.hostPastSceneTexts.Keys))
            {
                PastSceneWire.Frame frame = pastState.hostPastSceneTexts[parent];
                if (frame.Visible && (parent == null || !TextBoxManager.HasTextBox(parent)))
                {
                    frame.Visible = false;
                    PublishPastScene(frame, true);
                }
            }
            foreach (int id in new List<int>(pastSceneBodies.Keys))
                if (pastSceneBodies[id].Root == null)
                {
                    PublishPastScene(new PastSceneWire.Frame { Kind = PastSceneWire.End,
                        Id = PastSceneId("body-end/" + id), Source = "body/" + id }, true);
                    pastSceneBodies.Remove(id);
                }
            foreach (KeyValuePair<string, Component> target in localPastSceneTargets)
            {
                DungeonDoorController door = target.Value as DungeonDoorController;
                if (door != null) PublishPastSceneSample(new PastSceneWire.Frame { Kind = PastSceneWire.Door,
                    Id = PastSceneId(target.Key + "/state"), Source = target.Key,
                    Values = new[] { door.IsOpen ? 1f : 0f, door.IsSealed ? 1f : 0f } }, false);
                SpeculativeRigidbody body = target.Value as SpeculativeRigidbody;
                if (body != null)
                {
                    Vector3 position = body.transform.position;
                    PublishPastSceneSample(new PastSceneWire.Frame { Kind = PastSceneWire.Rigidbody, Id = PastSceneId(target.Key + "/state"), Source = target.Key,
                        Values = new[] { position.x, position.y, position.z, body.enabled ? 1f : 0f,
                            body.CollideWithOthers ? 1f : 0f, body.CollideWithTileMap ? 1f : 0f } }, false);
                }
            }
            PublishPastSceneView(manager);
            PublishPastScenePlayer(manager);
            PublishPastClockhair();
            PublishPastSceneUi();
            if (Time.unscaledTime >= pastState.pastSceneControlAt)
            {
                pastState.pastSceneControlAt = Time.unscaledTime + 0.2f;
                foreach (byte[][] packets in pastSceneControls.Values)
                    foreach (byte[] packet in packets) BroadcastWorldPacket(packet);
            }
        }

        private void PublishPastSceneView(GameManager manager)
        {
            CameraController camera = manager.MainCameraController;
            PlayerController player = manager.PrimaryPlayer;
            if (camera == null || player == null || !Pixelator.HasInstance) return;
            Pixelator pixelator = Pixelator.Instance;
            Vector3 position = camera.transform.position;
            Color color = pixelator.FadeColor;
            List<PastSceneWire.MaterialState> passes = new List<PastSceneWire.MaterialState> { PastSceneCapture.ReadMaterial(pixelator.FadeMaterial) };
            if (pixelator.AdditionalCoreStackRenderPass != null) passes.Add(PastSceneCapture.ReadMaterial(pixelator.AdditionalCoreStackRenderPass));
            SENaturalBloomAndDirtyLens bloom = pixelator.GetComponent<SENaturalBloomAndDirtyLens>();
            pastSceneViewFlags = PastSceneWire.ViewFlags.None;
            if (pastSceneArk != null)
            {
                pastSceneViewFlags = PastSceneWire.ViewFlags.Ark;
                bool gunVisible = player.CurrentGun != null && player.CurrentGun.renderer.enabled
                    && player.CurrentGun.gameObject.activeInHierarchy;
                bool secondaryGunVisible = player.CurrentSecondaryGun != null && player.CurrentSecondaryGun.renderer.enabled
                    && player.CurrentSecondaryGun.gameObject.activeInHierarchy;
                if (!gunVisible && !secondaryGunVisible) pastSceneViewFlags |= PastSceneWire.ViewFlags.GunsHidden;
                bool handVisible = player.primaryHand != null && player.primaryHand.renderer.enabled
                    && player.primaryHand.gameObject.activeInHierarchy;
                bool secondaryHandVisible = player.secondaryHand != null && player.secondaryHand.renderer.enabled
                    && player.secondaryHand.gameObject.activeInHierarchy;
                if (!handVisible && !secondaryHandVisible) pastSceneViewFlags |= PastSceneWire.ViewFlags.HandsHidden;
                if (!player.IsVisible || !player.renderer.enabled || !player.gameObject.activeInHierarchy)
                    pastSceneViewFlags |= PastSceneWire.ViewFlags.HostBodyHidden;
                bool allPlayersHidden = true;
                foreach (PlayerController participant in manager.AllPlayers)
                    if (participant.healthHaver.IsAlive && participant.IsVisible) { allPlayersHidden = false; break; }
                if (allPlayersHidden) pastSceneViewFlags |= PastSceneWire.ViewFlags.AllPlayersHidden;
                bool followersHidden = true;
                foreach (PlayerController participant in manager.AllPlayers)
                    if (participant.healthHaver.IsAlive && participant.LastFollowerVisibilityState) { followersHidden = false; break; }
                if (followersHidden) pastSceneViewFlags |= PastSceneWire.ViewFlags.FollowersHidden;
            }
            // Isolate Lich Phase 2/3 live co-op combat: if the host dies while pastSceneActive is still set,
            // do not push dead-host lock/camera/invisibility onto surviving clients.
            // Spec §7.6: Exempt fs_coop final dialogue & credits so clients still receive ending when host died first.
            bool hostDeadNonArk = !CoopPastDuelFinalDialogueOrCreditsActive()
                && pastSceneArk == null && player.healthHaver != null && !player.healthHaver.IsAlive;
            bool publishManual = !hostDeadNonArk && camera.ManualControl;
            bool publishLocked = !hostDeadNonArk && player.CurrentInputState == PlayerInputState.NoInput;
            bool publishVisible = hostDeadNonArk || player.IsVisible;
            PublishPastSceneSample(new PastSceneWire.Frame { Kind = PastSceneWire.View, Id = 1, Visible = true,
                Values = new[] { position.x, position.y, position.z, NormalizeHostZoom(camera.OverrideZoomScale), NormalizeHostZoom(camera.CurrentZoomScale),
                    pixelator.fade, color.r, color.g, color.b, color.a, publishManual ? 1f : 0f,
                    publishLocked ? 1f : 0f, publishVisible ? 1f : 0f,
                    manager.PreventPausing ? 1f : 0f, pixelator.DoRenderGBuffer ? 1f : 0f,
                    pixelator.DoFinalNonFadedLayer ? 1f : 0f, pixelator.DoOcclusionLayer ? 1f : 0f,
                    Shader.GetGlobalFloat("_Tubiness"), pixelator.DoMinimap ? 1f : 0f,
                    bloom != null ? bloom.bloomIntensity : 0f, pixelator.saturation,
                    pixelator.m_gammaAdjustment,
                    (GameUIRoot.HasInstance && GameUIRoot.Instance != null && GameUIRoot.Instance.Manager != null && GameUIRoot.Instance.Manager.RenderCamera != null && GameUIRoot.Instance.Manager.RenderCamera.enabled) ? 1f : 0f,
                    camera.LockToRoom ? 1f : 0f,
                    (camera.controllerCamera != null && camera.controllerCamera.isTransitioning) ? 1f : 0f, (float)pastSceneViewFlags }, Materials = passes.ToArray() }, false);
        }

        private void PublishPastClockhair()
        {
            if (pastState.hostPastClockhair == null)
            {
                if (pastSceneIds.ContainsKey("clockhair-observed"))
                {
                    PublishPastSceneSample(new PastSceneWire.Frame { Kind = PastSceneWire.Clockhair, Id = 2,
                        Values = new float[8] }, false);
                }
                return;
            }
            PastSceneId("clockhair-observed");
            Vector2 center = pastState.hostPastClockhair.sprite.WorldCenter;
            PublishPastSceneSample(new PastSceneWire.Frame { Kind = PastSceneWire.Clockhair, Id = 2, Visible = true,
                Values = new[] { center.x, center.y, pastState.hostPastClockhair.transform.position.z,
                    pastState.hostPastClockhair.m_shouldDesat ? 1f : 0f,
                    pastState.hostPastClockhair.m_desatRadius,
                    pastState.hostPastClockhair.m_distortIntensity,
                    pastState.hostPastClockhair.m_distortRadius,
                    pastState.hostPastClockhair.m_edgeRadius } }, false);
        }

        private void PublishPastSceneCamera(Camera camera, string identity)
        {
            Vector3 position = camera.transform.position;
            Vector3 rotation = camera.transform.eulerAngles;
            Rect rect = camera.rect;
            Color color = camera.backgroundColor;
            PublishPastSceneSample(new PastSceneWire.Frame { Kind = PastSceneWire.Camera, Id = PastSceneId(identity), Source = identity,
                Visible = camera.enabled && camera.gameObject.activeInHierarchy,
                Values = new[] { position.x, position.y, position.z, rotation.x, rotation.y, rotation.z,
                    camera.orthographic ? 1f : 0f, camera.orthographicSize, camera.fieldOfView, camera.nearClipPlane,
                    camera.farClipPlane, camera.cullingMask, rect.x, rect.y, rect.width, rect.height,
                    (float)camera.clearFlags, color.r, color.g, color.b, color.a } }, false);
        }

        private void PublishPastScenePlayer(GameManager manager)
        {
            PlayerController player = manager.PrimaryPlayer;
            if (player == null || player.CurrentInputState != PlayerInputState.NoInput || player.IsFalling) return;
            if (pastSceneArk == null && player.healthHaver != null && !player.healthHaver.IsAlive) return;
            tk2dSpriteAnimator animator = player.spriteAnimator;
            Vector3 position = player.transform.position;
            PublishPastSceneSample(new PastSceneWire.Frame { Kind = PastSceneWire.Player, Id = 10,
                Visible = player.IsVisible, Text = animator != null && animator.CurrentClip != null ? animator.CurrentClip.name : "",
                Values = new[] { position.x, position.y, position.z, animator != null ? animator.CurrentFrame : 0f,
                    player.sprite != null ? player.sprite.HeightOffGround : 0f } }, false);
        }

        private void ApplyPastScenePlayer()
        {
            if ((pastSceneViewFlags & PastSceneWire.ViewFlags.Ark) != 0) return;
            if (CoopPastDuelOwnsCamera()) return;
            PastSceneWire.Frame frame = pastScenePlayerFrame;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (frame == null || player == null || !pastSceneLocked || player.IsFalling) return;
            Vector3 point = new Vector3(frame.Values[0], frame.Values[1], frame.Values[2]);
            if ((player.transform.position - point).sqrMagnitude > 0.0001f)
            {
                player.transform.position = point;
                player.specRigidbody.Reinitialize();
            }
            player.IsVisible = frame.Visible;
            tk2dSpriteAnimator animator = player.spriteAnimator;
            if (animator != null && frame.Text != "")
            {
                tk2dSpriteAnimationClip clip = animator.GetClipByName(frame.Text);
                if (clip != null && frame.Values[3] < clip.frames.Length)
                {
                    if (animator.CurrentClip != clip) animator.Play(clip);
                    animator.SetFrame((int)frame.Values[3], false);
                }
            }
            if (player.sprite != null) { player.sprite.HeightOffGround = frame.Values[4]; player.sprite.UpdateZDepth(); }
        }

        private void PublishPastSceneUi()
        {
            if (pastState.hostPastTerminator != null)
            {
                PublishPastSceneLabel(pastState.hostPastTerminator.GetComponent<dfPanel>(), "terminator/panel");
                PublishPastSceneLabel(pastState.hostPastTerminator.leftLabel, "terminator/left");
                PublishPastSceneLabel(pastState.hostPastTerminator.rightLabel, "terminator/right");
                PublishPastSceneLabel(pastState.hostPastTerminator.bottomLabel, "terminator/bottom");
            }
            GameUIRoot ui = GameUIRoot.Instance;
            if (ui == null || ui.Manager == null) return;
            if (pastState.hostPastCompletePanel != null)
            {
                PublishPastSceneLabel(pastState.hostPastCompletePanel, pastState.hostPastCompletePanelSource);
                foreach (dfLabel label in pastState.hostPastCompletePanel.GetComponentsInChildren<dfLabel>(true))
                    PublishPastSceneLabel(label, pastState.hostPastCompletePanelSource + "/" + BossChildPath(label.transform, pastState.hostPastCompletePanel.transform));
            }
            else if (pastState.hostPastCompletePanelSource != null)
                PublishPastSceneSample(new PastSceneWire.Frame { Kind = PastSceneWire.Label,
                    Id = PastSceneId(pastState.hostPastCompletePanelSource), Source = pastState.hostPastCompletePanelSource, Values = new float[6] }, false);
            Transform panelTransform = ui.Manager.transform.Find("CreditsPanel");
            dfScrollPanel panel = panelTransform != null ? panelTransform.GetComponent<dfScrollPanel>() : null;
            if (panel == null)
            {
                if (pastSceneIds.ContainsKey("credits-observed"))
                    PublishPastSceneSample(new PastSceneWire.Frame { Kind = PastSceneWire.Credits, Id = 3,
                        Values = new[] { 0f, 0f, 0f, 0f, 0f, 0f, 0f, TimeTubeCreditsController.IsTimeTubing ? 1f : 0f } }, false);
                return;
            }
            if (panel.IsVisible) PastSceneId("credits-observed");
            Vector2 scroll = panel.ScrollPosition;
            Vector3 relative = panel.RelativePosition;
            RectOffset padding = panel.ScrollPadding;
            PublishPastSceneSample(new PastSceneWire.Frame { Kind = PastSceneWire.Credits, Id = 3, Visible = panel.IsVisible,
                Values = new[] { scroll.x, scroll.y, relative.x, relative.y, relative.z, padding.top, padding.bottom,
                    TimeTubeCreditsController.IsTimeTubing ? 1f : 0f } }, false);
        }

        private void PublishPastSceneLabel(dfControl control, string identity)
        {
            if (control == null) return;
            Vector3 relative = control.RelativePosition;
            dfLabel label = control as dfLabel;
            PublishPastSceneSample(new PastSceneWire.Frame { Kind = PastSceneWire.Label, Id = PastSceneId(identity), Source = identity,
                Text = label != null ? label.Text : "", Visible = control.IsVisible && control.gameObject.activeInHierarchy,
                Values = new[] { control.Width, control.Height, relative.x, relative.y, relative.z, control.Opacity } }, false);
        }

        private void HandlePastScene(byte[] packet)
        {
            if (!IsClient) return;
            byte kind = packet[5];
            ushort pktFloor = BitConverter.ToUInt16(packet, 16);
            // SequentialTransition(20) 必须允许跨楼层送达（防乱序/切层瞬间的 floor 差丢包）
            if (kind != PastSceneWire.SequentialTransition && pktFloor != myFloor) return;
            if (kind != PastSceneWire.SequentialTransition && kind != PastSceneWire.Outcome)
            {
                bool blockOverlay = false;
                OnClientSeqPastOverlayFilter(kind, pktFloor, ref blockOverlay);
                if (blockOverlay) return;
            }
            bool reapply = false;
            if (kind == PastSceneWire.Mesh || kind == PastSceneWire.Particles)
            {
                uint id = BitConverter.ToUInt32(packet, 12);
                PastSceneVisual view;
                reapply = pastSceneViews.TryGetValue(id, out view) && !view.IsAlive();
            }
            PastSceneWire.Frame frame = pastSceneAssembler.Accept(packet, reapply);
            if (frame == null) return;
            if ((settlementPending || settlementFinalized) && frame.Kind != PastSceneWire.Outcome) return;
            if (frame.Kind == PastSceneWire.Outcome && frame.Values[0] == 0f)
            {
                pastSceneReceived++;
                ApplyPastSceneFrame(frame);
                return;
            }
            if (frame.Kind == PastSceneWire.SequentialTransition)
            {
                OnClientSequentialPastTransitionFrame(frame);
                return;
            }
            if (!pastSceneActive) pastSceneDiscoverAt = 0f;
            pastSceneActive = true;
            pastSceneReceived++;
            if (frame.Source != null && frame.Source.StartsWith("body/", StringComparison.Ordinal)) pastBodyFramesClient++;
            ApplyPastSceneFrame(frame);
        }

        private void ApplyPastSceneFrame(PastSceneWire.Frame frame)
        {
            if (frame.Kind == PastSceneWire.Outcome && frame.Values[0] == 0f
                && (frame.Values[1] == 0f || frame.Values[2] == 0f)) return;
            if (frame.Kind == PastSceneWire.Outcome && frame.Values[0] == 0f)
            {
                ReceiveHostVictoryOutcome();
                return;
            }
            if (frame.Kind == PastSceneWire.View)
            {
                pastSceneViewFrame = frame;
                pastSceneLastViewAt = Time.unscaledTime;
                if ((pastSceneViewFlags & PastSceneWire.ViewFlags.Ark) == 0
                    && ((PastSceneWire.ViewFlags)(int)frame.Values[25] & PastSceneWire.ViewFlags.Ark) != 0)
                {
                    pastSceneDiscoverStage = 4;
                    pastSceneDiscoverAt = 0f;
                }
                pastSceneViewFlags = (PastSceneWire.ViewFlags)(int)frame.Values[25];
                return;
            }
            if (frame.Kind == PastSceneWire.Player) { pastScenePlayerFrame = frame; return; }
            if (frame.Kind == PastSceneWire.Mesh || frame.Kind == PastSceneWire.Particles)
            {
                if (pastSceneEndedViews.Contains(frame.Id))
                {
                    // #620：m19 客机 bodyRx=94 全收到、却一个 body/ 视图都没建成。
                    // 唯一能造成这个结果的机制就是这里。分开记「被已在表里的 id 挡掉」
                    // 与「End 帧先到」两种情形。
                    if (frame.Source != null && frame.Source.StartsWith("body/", StringComparison.Ordinal))
                    {
                        pastBodyBlocked++;
                        if (pastBodyEndFirst == null) pastBodyEndFirst = frame.Source + "#" + frame.Id;
                    }
                    return;
                }
                PastSceneVisual visual;
                if (pastSceneViews.TryGetValue(frame.Id, out visual) && !visual.IsAlive())
                {
                    visual.Dispose();
                    pastSceneViews.Remove(frame.Id);
                    visual = null;
                }
                if (visual == null)
                {
                    Renderer source;
                    localPastSceneSources.TryGetValue(frame.Source, out source);
                    visual = new PastSceneVisual(frame, source != null ? source.GetComponent<ParticleSystem>() : null, ResolvePastSceneTexture);
                    pastSceneViews[frame.Id] = visual;
                }
                visual.Apply(frame);
                return;
            }
            if (frame.Kind == PastSceneWire.End)
            {
                pastSceneEndedViews.Add(frame.Id);
                if (frame.Source != null && frame.Source.StartsWith("body/", StringComparison.Ordinal))
                {
                    pastBodyEndsClient++;
                    // :753 的身份是 "body/<id>/<子物体路径>/"（必带第二个 `/`）；
                    // :780 的是 "body/<id>"，去掉前缀后是纯数字。分开记才回答得了谁发了几个 End。
                    string tail = frame.Source.Substring(5);
                    int bodyId;
                    if (int.TryParse(tail, out bodyId)) pastBodyEndsSynthetic++;
                    else pastBodyEndsRenderer++;
                }
                PastSceneVisual visual;
                if (pastSceneViews.TryGetValue(frame.Id, out visual)) { visual.Dispose(); pastSceneViews.Remove(frame.Id); }
                int id;
                if (frame.Source.StartsWith("body/", StringComparison.Ordinal) && int.TryParse(frame.Source.Substring(5), out id))
                {
                    pastSceneEndedBodies.Add(id);
                    ReleasePastSceneBody(id, RetiringVisualReason.ClipDone);
                }
                return;
            }
            if (frame.Kind == PastSceneWire.Dialogue) { ApplyPastSceneDialogue(frame); return; }
            if (frame.Kind == PastSceneWire.Clockhair) { ApplyPastClockhair(frame); return; }
            if (frame.Kind == PastSceneWire.Label) { ApplyPastSceneLabel(frame); return; }
            if (frame.Kind == PastSceneWire.Credits) { ApplyPastSceneCredits(frame); return; }
            if (frame.Kind == PastSceneWire.Camera) { ApplyPastSceneCamera(frame); return; }
            if (frame.Kind == PastSceneWire.Tunnel) { ApplyPastSceneTunnel(frame); return; }
            if (frame.Kind == PastSceneWire.World)
            {
                pastSceneWorldFrame = frame;
                EndTimesNebulaController nebula = UnityEngine.Object.FindObjectOfType<EndTimesNebulaController>();
                if (nebula != null)
                {
                    if (frame.Values[0] != 0f) nebula.BecomeActive(); else nebula.BecomeInactive(frame.Values[1] != 0f);
                }
                return;
            }
            if (frame.Kind == PastSceneWire.PitTiles)
            {
                DungeonData data = GameManager.Instance != null && GameManager.Instance.Dungeon != null
                    ? GameManager.Instance.Dungeon.data : null;
                if (data == null) return;
                float rawWidth = frame.Values[2], rawHeight = frame.Values[3];
                if (!(rawWidth > 0f && rawWidth <= PastSceneWire.MaxPitTileDimension)
                    || !(rawHeight > 0f && rawHeight <= PastSceneWire.MaxPitTileDimension)) return;
                float rawBaseX = frame.Values[0], rawBaseY = frame.Values[1];
                if (!(rawBaseX >= -1048576f && rawBaseX <= 1048576f)
                    || !(rawBaseY >= -1048576f && rawBaseY <= 1048576f)) return;
                int baseX = (int)rawBaseX, baseY = (int)rawBaseY;
                int width = (int)rawWidth, height = (int)rawHeight;
                if (width <= 0 || height <= 0) return;
                bool inaccessible = frame.Values[4] != 0f;
                for (int column = 0; column < width; column++)
                    for (int row = 0; row < height; row++)
                    {
                        int x = baseX + column, y = baseY + row;
                        if (!data.CheckInBoundsAndValid(x, y)) continue;
                        CellData cell = data[new IntVector2(x, y)];
                        if (cell != null && cell.type == CellType.PIT) cell.IsPlayerInaccessible = inaccessible;
                    }
                return;
            }
            Component target;
            localPastSceneTargets.TryGetValue(frame.Source, out target);
            if (target == null && (frame.Kind == PastSceneWire.Door || frame.Kind == PastSceneWire.Rigidbody
                || frame.Kind == PastSceneWire.FloorBreak))
            {
                pastSceneDeferredTargets[frame.Id] = frame;
                return;
            }
            if (frame.Kind == PastSceneWire.Door)
            {
                DungeonDoorController door = target as DungeonDoorController;
                if (door != null)
                {
                    door.SetSealedSilently(frame.Values[1] != 0f);
                    if (door.IsOpen != (frame.Values[0] != 0f)) { if (frame.Values[0] != 0f) door.Open(); else door.Close(); }
                }
                BulletPastRoomController bulletRoom = target as BulletPastRoomController;
                if (bulletRoom != null)
                {
                    bool unlocked = frame.Values[0] != 0f;
                    SpeculativeRigidbody trigger = bulletRoom.ThroneRoomDoorTrigger;
                    if (trigger != null) trigger.enabled = unlocked;
                    WarpPointHandler exitWarp = bulletRoom.ExitWarp;
                    if (exitWarp != null) exitWarp.DISABLED_TEMPORARILY = !unlocked;
                }
                return;
            }
            if (frame.Kind == PastSceneWire.Rigidbody)
            {
                SpeculativeRigidbody body = target as SpeculativeRigidbody;
                if (body != null)
                {
                    body.transform.position = new Vector3(frame.Values[0], frame.Values[1], frame.Values[2]);
                    body.enabled = frame.Values[3] != 0f;
                    body.CollideWithOthers = frame.Values[4] != 0f;
                    body.CollideWithTileMap = frame.Values[5] != 0f;
                    body.Reinitialize();
                    if (body.enabled && body.CollideWithOthers) OnPastSceneObstacleReinitialized(body);
                }
                return;
            }
            if (frame.Kind == PastSceneWire.Fog)
            {
                if (Time.unscaledTime >= pastSceneClientFogAt)
                {
                    pastSceneClientFogAt = Time.unscaledTime + 0.5f;
                    pastSceneCachedFog = UnityEngine.Object.FindObjectsOfType<DimensionFogController>();
                }
                foreach (DimensionFogController fog in pastSceneCachedFog)
                    if (fog != null && "marine-fog/" + BossChildPath(fog.transform, fog.transform.root) == frame.Source)
                    {
                        fog.enabled = true;
                        fog.radius = frame.Values[0]; fog.targetRadius = frame.Values[1];
                        fog.m_state = (DimensionFogController.State)(int)frame.Values[2];
                    }
                return;
            }
            bool previousControl = pastSceneApplyingControl;
            pastSceneApplyingControl = true;
            try { ApplyPastSceneControl(frame, target); }
            finally { pastSceneApplyingControl = previousControl; }
        }

        private void ApplyPastSceneControl(PastSceneWire.Frame frame, Component target)
        {
            if (frame.Kind == PastSceneWire.Warp && GameManager.Instance.PrimaryPlayer != null)
            {
                // #622：换层加载期间不能传送。`SpeculativeRigidbody.Reinitialize()`
                // （decompiled/SpeculativeRigidbody.cs:627-643）与 `ForceRegenerate()`（`:553-568`）
                // 都**无条件**访问 `PhysicsEngine.Instance`，而 `Initialize()`（`:599-626`）
                // 同一处有 `if (PhysicsEngine.Instance != null)`。世界未就绪时 `m_instance` 为空，
                // 前两者抛 NRE，整条接收栈被中断。
                //
                // 实测频率：w21/w23/w25 各 1 次、w24 为 0（四个窗口三次，且每次都让 runner 判
                // `RUNTIME_EXCEPTION B`），不是罕见边界。触发条件是客机正在
                // `Unloading ... Assets` 重建玩家时收到主机发来的 Warp 帧
                // （`PastSceneWarpPostfix`，本文件 :418-426）。
                //
                // 丢弃而不是排队：Warp 帧记录的是**主机玩家**当时的位置，而客机此时正在加载
                // 自己的 Past 场景、玩家由场景自己的 `Start` 放置；事后再补一个旧坐标反而把人
                // 拽回错误的地方。`TickPastScene`（`:543`）对整条 tick 已经是同样的处理。
                if (GameManager.Instance.IsLoadingLevel) return;
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                player.WarpToPoint(new Vector2(frame.Values[0], frame.Values[1]), false, false);
                if (frame.Values[2] >= 0f) player.DoSpinfallSpawn(frame.Values[2]);
            }
            else if (frame.Kind == PastSceneWire.FloorBreak)
            {
                BulletPastRoomController controller = target as BulletPastRoomController;
                if (controller != null)
                {
                    controller.TriggerAgumimFloorBreak();
                    if (controller.AgunimFlightCollider != null)
                        controller.AgunimFlightCollider.OnTriggerCollision += controller.HandleFlightCollider;
                }
                for (int column = 0; column < 4; column++)
                    for (int row = 0; row < 4; row++) GameManager.Instance.Dungeon.data[
                        new IntVector2((int)frame.Values[0] + column, (int)frame.Values[1] + row)].fallingPrevented = false;
            }
            else if (frame.Kind == PastSceneWire.Outcome)
            {
                foreach (int id in new List<int>(pastSceneBodies.Keys)) ReleasePastSceneBody(id, RetiringVisualReason.ClipDone);
                LogBoth("PAST-SCENE host restart result; existing coordinated floor restart owns the load");
            }
        }

        // #619：`FindObjectsOfTypeAll` 只看已加载对象。客机不跑本地导演，boss / 结局
        // 那些 collection 要到演出时才进内存——实测 w40 它们根本没进来。这里按
        // tk2d 的容器约定 `<...>/<collectionName> data/<collectionName>.prefab`
        // 在所有已加载 bundle 里精确找 prefab，取它身上的 `tk2dSpriteCollectionData`。
        private static tk2dSpriteCollectionData LoadPastSceneCollection(string collectionName)
        {
            if (string.IsNullOrEmpty(collectionName)) return null;
            float now = Time.unscaledTime;
            tk2dSpriteCollectionData cached;
            if (pastSceneCollections.TryGet(collectionName, now, out cached)) return cached;
            cached = FindPastSceneCollection(collectionName);
            pastSceneCollections.Record(collectionName, cached, now);
            return cached;
        }

        internal static Dictionary<string, List<string>> BuildBundlePrefabIndexFromNames(string[] assetNames)
        {
            Dictionary<string, List<string>> map = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            if (assetNames == null) return map;
            const string prefabExt = ".prefab";
            for (int i = 0; i < assetNames.Length; i++)
            {
                string path = assetNames[i];
                if (string.IsNullOrEmpty(path) || !path.EndsWith(prefabExt, StringComparison.OrdinalIgnoreCase))
                    continue;
                int slash = path.LastIndexOf('/');
                int bslash = path.LastIndexOf('\\');
                if (bslash > slash) slash = bslash;
                int nameStart = slash + 1;
                int nameLen = path.Length - nameStart - prefabExt.Length;
                if (nameLen <= 0) continue;
                string key = path.Substring(nameStart, nameLen);
                List<string> paths;
                if (!map.TryGetValue(key, out paths))
                {
                    paths = new List<string>(1);
                    map[key] = paths;
                }
                paths.Add(path);
            }
            return map;
        }

        private static tk2dSpriteCollectionData FindPastSceneCollectionInBundles(
            Dictionary<string, AssetBundle> bundles, string collectionName)
        {
            if (bundles == null || string.IsNullOrEmpty(collectionName)) return null;
            pastSceneLiveBundlesScratch.Clear();
            try
            {
                foreach (AssetBundle live in bundles.Values)
                    if (live != null && !live.isStreamedSceneAssetBundle) pastSceneLiveBundlesScratch.Add(live);
                if (pastSceneBundlePrefabIndex.Count > 0)
                {
                    pastSceneStaleBundlesScratch.Clear();
                    foreach (AssetBundle indexed in pastSceneBundlePrefabIndex.Keys)
                        if (indexed == null || !pastSceneLiveBundlesScratch.Contains(indexed))
                            pastSceneStaleBundlesScratch.Add(indexed);
                    for (int i = 0; i < pastSceneStaleBundlesScratch.Count; i++)
                        pastSceneBundlePrefabIndex.Remove(pastSceneStaleBundlesScratch[i]);
                    pastSceneStaleBundlesScratch.Clear();
                }
                foreach (AssetBundle bundle in pastSceneLiveBundlesScratch)
                {
                    Dictionary<string, List<string>> map;
                    if (!pastSceneBundlePrefabIndex.TryGetValue(bundle, out map))
                    {
                        map = BuildBundlePrefabIndexFromNames(bundle.GetAllAssetNames());
                        pastSceneBundlePrefabIndex[bundle] = map;
                    }
                    List<string> paths;
                    if (!map.TryGetValue(collectionName, out paths)) continue;
                    for (int i = 0; i < paths.Count; i++)
                    {
                        GameObject prefab = bundle.LoadAsset<GameObject>(paths[i]);
                        if (prefab == null) continue;
                        tk2dSpriteCollectionData collection = prefab.GetComponent<tk2dSpriteCollectionData>();
                        if (collection != null) return collection;
                    }
                }
                return null;
            }
            finally
            {
                pastSceneLiveBundlesScratch.Clear();
            }
        }

        private static void EnsurePastSceneStaticResourcesLoaded()
        {
            if (pastSceneStaticResourcesLoaded) return;
            pastSceneStaticResourcesLoaded = true;
            BraveResources.Load("Clockhair");
            BraveResources.Load("Global VFX/shatter_mask");
            BraveResources.Load("Global Prefabs/ModTunnel_02");
        }

        private Texture FindBulletmanEndingTexture(string textureName)
        {
            if (string.IsNullOrEmpty(textureName)) return null;
            if (currentFloorDescriptor != null && !string.IsNullOrEmpty(currentFloorDescriptor.scene)
                && !string.Equals(currentFloorDescriptor.scene, "fs_bullet", StringComparison.OrdinalIgnoreCase))
                return null;
            if (pastState.cachedBulletPastRoomController == null && !pastState.cachedBulletPastRoomChecked)
            {
                pastState.cachedBulletPastRoomChecked = true;
                BulletPastRoomController[] controllers = UnityEngine.Object.FindObjectsOfType<BulletPastRoomController>();
                if (controllers != null)
                {
                    for (int i = 0; i < controllers.Length; i++)
                    {
                        BulletPastRoomController ctrl = controllers[i];
                        if (ctrl != null && ctrl.BulletmanEndingFrames != null && ctrl.BulletmanEndingFrames.Length > 0)
                        {
                            pastState.cachedBulletPastRoomController = ctrl;
                            break;
                        }
                    }
                }
            }
            BulletPastRoomController roomCtrl = pastState.cachedBulletPastRoomController;
            if (roomCtrl == null || roomCtrl.BulletmanEndingFrames == null) return null;
            Texture2D[] frames = roomCtrl.BulletmanEndingFrames;
            for (int j = 0; j < frames.Length; j++)
            {
                Texture2D tex = frames[j];
                if (tex != null && string.Equals(tex.name, textureName, StringComparison.Ordinal))
                    return tex;
            }
            return null;
        }

        private static Texture FindLoadedTextureIndexed(string textureName, float now, out bool scanned)
        {
            scanned = false;
            if (string.IsNullOrEmpty(textureName)) return null;
            Texture cached;
            if (pastSceneLoadedTextureIndex.TryGetValue(textureName, out cached) && cached != null)
                return cached;
            if (pastSceneLoadedTextureIndex.Count == 0 || now - pastSceneTextureIndexBuiltAt >= 1f)
            {
                scanned = true;
                pastSceneLoadedTextureIndex.Clear();
                pastSceneTextureIndexBuiltAt = now;
                foreach (Texture tex in Resources.FindObjectsOfTypeAll<Texture>())
                {
                    if (tex == null || string.IsNullOrEmpty(tex.name)) continue;
                    if (!pastSceneLoadedTextureIndex.ContainsKey(tex.name))
                        pastSceneLoadedTextureIndex[tex.name] = tex;
                }
                if (pastSceneLoadedTextureIndex.TryGetValue(textureName, out cached) && cached != null)
                    return cached;
            }
            return null;
        }

        private static tk2dSpriteCollectionData FindPastSceneCollection(string collectionName)
        {
            foreach (tk2dSpriteCollectionData candidate in Resources.FindObjectsOfTypeAll<tk2dSpriteCollectionData>())
                if (candidate != null && candidate.spriteCollectionName == collectionName) return candidate;
            Dictionary<string, AssetBundle> bundles = ResourceManager.LoadedBundles;
            if (bundles == null) return null;
            tk2dSpriteCollectionData bundleCollection = FindPastSceneCollectionInBundles(bundles, collectionName);
            if (bundleCollection != null) return bundleCollection;
            // 极少数 collection 没有 `<名字>.prefab` 这条容器路径：`Timefall_Collection`
            // 的 GameObject 是 bundle 里的游离根对象（father=0、无 container 条目）。
            // 但它被 `timefallcorpse.prefab` 的根 `tk2dSprite.collection` 直接引用，
            // 加载那个 prefab 就会把它带进内存。w43 实测客机
            // `PAST-SCENE texture unavailable: Timefall_Collection` 7556 次——产品确实会
            // 登记 `TimefallCorpse(Clone)`（`EtgMultiplayerPastScene.cs:709`），走得到。
            // #620：Marine 的结局图集同样没有 `<名字>.prefab`——`Marine_Ending_Collection`
            // 是 `dungeons/finalscenario_soldier` 里 `FinalScenario_Soldier` 的子资源，
            // 该包 `m_Container` 只有那一条 prefab 路径。加载宿主管家后 collection 就进内存。
            if (collectionName == "PastDioramaCollection")
            {
                BraveResources.Load("GungeonPastDiorama");
                BraveResources.Load("GungeonTruePastDiorama");
                foreach (tk2dSpriteCollectionData candidate in Resources.FindObjectsOfTypeAll<tk2dSpriteCollectionData>())
                    if (candidate != null && candidate.spriteCollectionName == collectionName) return candidate;
            }
            string host = collectionName == "Timefall_Collection"
                ? "assets/resourcesbundle/global prefabs/timefallcorpse.prefab"
                : collectionName == "Marine_Ending_Collection"
                    ? "assets/data/dungeons/finalscenario_soldier.prefab" : null;
            if (host == null) return null;
            foreach (AssetBundle bundle in bundles.Values)
            {
                if (bundle == null || bundle.isStreamedSceneAssetBundle) continue;
                if (bundle.LoadAsset<GameObject>(host) == null) continue;
                foreach (tk2dSpriteCollectionData candidate in Resources.FindObjectsOfTypeAll<tk2dSpriteCollectionData>())
                    if (candidate != null && candidate.spriteCollectionName == collectionName) return candidate;
            }
            return null;
        }

        private Texture ResolvePastSceneTexture(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            float now = Time.unscaledTime;
            Texture value;
            if (pastSceneTextures.TryGet(name, now, out value)) return value;
            // #619：tk2d 图集纹理**名字不能当身份**。2026-11-08 直读全部 asset bundle：
            //   - 有 303 张 Texture2D 叫 `atlas0`，其中 126 张的容器路径都以
            //     `.../atlas0.png` 结尾，只是目录不同（例如光束那张是
            //     `assets/sprites/enemies/boss_final_pilot_collection data/atlas0.png`）。
            //   - 304 个 `tk2dSpriteCollectionData` 的 `spriteCollectionName` 全部唯一，
            //     且 `allowMultipleAtlases` 全为 false、每个只有一张 `textures`。
            // 主机原先传 `material.mainTexture.name`（即 "atlas0"），客机按名捞到的是
            // 303 张里的任意一张：UV 相同、像素无关 → 巨型激光画成重复菱形，
            // 而主机是连续渐变（用户截图 2026-11-08 第四组）。
            // 现在主机改传 collection 名，这里按名找回同一个 collection 的那张图集。
            // 实测（w40，2026-11-08）客机内存里**没有**这些 collection：
            //   `Boss_Final_Pilot_Collection` 失败 5 次、`Pilot_Ending_Collection` 16 次。
            // 它们只在 boss / 结局演出真正实例化时才被带进内存，而客机不跑本地导演。
            // `FindObjectsOfTypeAll` 只看已加载对象，所以必须在找不到时按容器路径补加载
            // ——否则结局演出与巨型激光永远拿不到正确图集。
            bool isDynamicSpriteFromTexture = name.StartsWith(PastSceneCapture.SpriteFromTexturePrefix, StringComparison.Ordinal);
            if (isDynamicSpriteFromTexture && name.Length <= PastSceneCapture.SpriteFromTexturePrefix.Length)
                return null;
            string rawTextureName = isDynamicSpriteFromTexture
                ? name.Substring(PastSceneCapture.SpriteFromTexturePrefix.Length)
                : name;
            Texture endingFrame = FindBulletmanEndingTexture(rawTextureName);
            if (endingFrame != null)
            {
                pastSceneTextures.Record(name, endingFrame, now);
                LogBoth("PAST-SCENE texture resolved (ending-frame): " + name);
                return endingFrame;
            }
            if (!isDynamicSpriteFromTexture)
            {
                tk2dSpriteCollectionData found = LoadPastSceneCollection(name);
                // `materialInsts` 是 `[NonSerialized]`，只有 `Init()` 填得出来
                // （`decompiled/tk2dSpriteCollectionData.cs:392-450`）。客机这边没有精灵
                // 引用过该 collection 时它还是 null——`inst` 是唯一会触发 `Init()` 的
                // 公开入口，必须走它而不是直接读字段。
                tk2dSpriteCollectionData collection = found != null ? found.inst : null;
                if (collection != null)
                {
                    // 主机渲染用的是 `materialInsts[materialId].mainTexture`；单图集 collection
                    // 下它就是 `textures[0]` 同一张。
                    Material template = collection.materialInsts != null && collection.materialInsts.Length > 0
                        ? collection.materialInsts[0] : null;
                    Texture atlas = template != null && template.mainTexture != null
                        ? template.mainTexture
                        : collection.textures != null && collection.textures.Length > 0 ? collection.textures[0] : null;
                    if (atlas != null) { pastSceneTextures.Record(name, atlas, now); LogBoth("PAST-SCENE texture resolved: " + name); return atlas; }
                }
            }
            EnsurePastSceneStaticResourcesLoaded();
            bool scanned;
            Texture indexed = FindLoadedTextureIndexed(rawTextureName, now, out scanned);
            if (indexed != null)
            {
                pastSceneTextures.Record(name, indexed, now);
                return indexed;
            }
            if (scanned)
            {
                pastSceneTextures.Record(name, null, now);
                LogBoth("PAST-SCENE texture unavailable: " + name);
            }
            return null;
        }

        private void PublishPastSceneTunnel(Kvant.Tunnel tunnel)
        {
            Vector3 position = tunnel.transform.position;
            Vector3 rotation = tunnel.transform.eulerAngles;
            Vector3 scale = tunnel.transform.lossyScale;
            Color line = tunnel.lineColor;
            PublishPastSceneSample(new PastSceneWire.Frame { Kind = PastSceneWire.Tunnel, Id = 8, Visible = tunnel.gameObject.activeInHierarchy,
                Values = new[] { position.x, position.y, position.z, rotation.x, rotation.y, rotation.z, scale.x, scale.y, scale.z,
                    tunnel.radius, tunnel.height, tunnel.offset, tunnel.noiseRepeat, tunnel.noiseFrequency, tunnel.noiseDepth,
                    tunnel.noiseClampMin, tunnel.noiseClampMax, tunnel.noiseElevation, tunnel.noiseWarp, line.r, line.g, line.b, line.a },
                Materials = new[] { PastSceneCapture.ReadMaterial(tunnel.sharedMaterial) } }, false);
        }

        private void ApplyPastSceneTunnel(PastSceneWire.Frame frame)
        {
            Kvant.Tunnel tunnel;
            if (!pastState.pastSceneTunnels.TryGetValue(frame.Id, out tunnel))
            {
                GameObject prefab = (GameObject)BraveResources.Load("Global Prefabs/ModTunnel_02");
                pastState.pastSceneTunnelContainer = new GameObject("EtgmPastTunnelContainer");
                pastState.pastSceneTunnelContainer.SetActive(false);
                pastState.pastSceneTunnelTemplate = UnityEngine.Object.Instantiate(prefab, pastState.pastSceneTunnelContainer.transform);
                tunnel = pastState.pastSceneTunnelTemplate.GetComponentInChildren<Kvant.Tunnel>(true);
                foreach (MonoBehaviour behaviour in pastState.pastSceneTunnelTemplate.GetComponentsInChildren<MonoBehaviour>(true))
                    if (!(behaviour is Kvant.Tunnel)) UnityEngine.Object.DestroyImmediate(behaviour);
                foreach (Renderer renderer in pastState.pastSceneTunnelTemplate.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
                pastState.pastSceneTunnelTemplate.SetActive(true);
                pastState.pastSceneTunnelContainer.SetActive(true);
                pastState.pastSceneTunnels[frame.Id] = tunnel;
            }
            tunnel.transform.position = new Vector3(frame.Values[0], frame.Values[1], frame.Values[2]);
            tunnel.transform.rotation = Quaternion.Euler(frame.Values[3], frame.Values[4], frame.Values[5]);
            tunnel.transform.localScale = new Vector3(frame.Values[6], frame.Values[7], frame.Values[8]);
            tunnel.radius = frame.Values[9]; tunnel.height = frame.Values[10]; tunnel.offset = frame.Values[11];
            tunnel.noiseRepeat = (int)frame.Values[12]; tunnel.noiseFrequency = frame.Values[13]; tunnel.noiseDepth = (int)frame.Values[14];
            tunnel.noiseClampMin = frame.Values[15]; tunnel.noiseClampMax = frame.Values[16];
            tunnel.noiseElevation = frame.Values[17]; tunnel.noiseWarp = frame.Values[18];
            tunnel.lineColor = new Color(frame.Values[19], frame.Values[20], frame.Values[21], frame.Values[22]);
            if (frame.Materials.Length != 0) PastSceneCapture.ApplyMaterial(tunnel.material, frame.Materials[0], ResolvePastSceneTexture);
            tunnel.enabled = frame.Visible;
        }

        private bool CanFocusPastSceneBoss()
        {
            // The view packet can be newer than the manual/input flags applied in LateUpdate.
            return pastSceneViewAcquired && activeZoomLeases == ZoomLeasePastScene && !pastSceneLocked
                && (pastSceneViewFlags & PastSceneWire.ViewFlags.Ark) == 0 && pastSceneViewFrame != null
                && Time.unscaledTime >= pastSceneLastViewAt && Time.unscaledTime - pastSceneLastViewAt <= 5f
                && pastSceneViewFrame.Values[10] == 0f && pastSceneViewFrame.Values[11] == 0f
                && pastSceneViewFrame.Values[24] == 0f;
        }

        private void ApplyPastSceneView()
        {
            if (CoopPastDuelOwnsCamera()) return;
            PastSceneWire.Frame frame = pastSceneViewFrame;
            GameManager manager = GameManager.Instance;
            if (frame == null || manager.PrimaryPlayer == null || manager.MainCameraController == null || !Pixelator.HasInstance) return;
            PlayerController player = manager.PrimaryPlayer;
            CameraController camera = manager.MainCameraController;
            Pixelator pixelator = Pixelator.Instance;
            if (!pastSceneViewAcquired)
            {
                pastScenePlayer = player; pastState.pastSceneCamera = camera;
                pastState.pastSceneSavedManual = camera.ManualControl; pastState.pastSceneSavedPosition = camera.OverridePosition;
                AcquireZoomLease(ZoomLeasePastScene, camera);
                pastState.pastSceneSavedZoom = LocalZoomBaselineTarget(); pastState.pastSceneSavedCurrentZoom = camera.CurrentZoomScale;
                pastState.pastSceneSavedFade = pixelator.fade; pastState.pastSceneSavedFadeColor = pixelator.FadeColor;
                pastState.pastSceneSavedPause = manager.PreventPausing; pastState.pastSceneSavedVisible = player.IsVisible;
                pastState.pastSceneSavedCorePass = pixelator.AdditionalCoreStackRenderPass;
                pastState.pastSceneSavedPreCamera = pixelator.AdditionalPreBGCamera;
                pastState.pastSceneSavedGBuffer = pixelator.DoRenderGBuffer;
                pastState.pastSceneSavedFinalLayer = pixelator.DoFinalNonFadedLayer;
                pastState.pastSceneSavedOcclusion = pixelator.DoOcclusionLayer;
                pastState.pastSceneSavedMinimap = pixelator.DoMinimap;
                pastState.pastSceneSavedTubiness = Shader.GetGlobalFloat("_Tubiness");
                pastState.pastSceneBloom = pixelator.GetComponent<SENaturalBloomAndDirtyLens>();
                if (pastState.pastSceneBloom != null) pastState.pastSceneSavedBloom = pastState.pastSceneBloom.bloomIntensity;
                pastState.pastSceneSavedSaturation = pixelator.saturation;
                pastState.pastSceneSavedGamma = pixelator.m_gammaAdjustment;
                pastState.pastSceneSavedUICamera = true;
                if (GameUIRoot.HasInstance && GameUIRoot.Instance != null
                    && GameUIRoot.Instance.gunNameLabels != null
                    && GameUIRoot.Instance.gunNameLabels.Count > 0
                    && GameUIRoot.Instance.gunNameLabels[0] != null)
                {
                    dfGUIManager uiMgr = GameUIRoot.Instance.gunNameLabels[0].GetManager();
                    if (uiMgr != null && uiMgr.RenderCamera != null)
                        pastState.pastSceneSavedUICamera = uiMgr.RenderCamera.enabled;
                }
                pastState.pastSceneSavedLockToRoom = camera.LockToRoom;
                pastState.pastSceneSavedTransitioning = camera.controllerCamera != null && camera.controllerCamera.isTransitioning;
                pastSceneViewAcquired = true;
            }
            bool manual = frame.Values[10] != 0f;
            camera.SetManualControl(manual, false);
            if (manual) camera.OverridePosition = new Vector3(frame.Values[0], frame.Values[1], frame.Values[2]);
            ApplyZoomLeaseRelative(ZoomLeasePastScene, camera, frame.Values[3], frame.Values[4], true, false);
            pixelator.fade = frame.Values[5];
            pixelator.FadeColor = new Color(frame.Values[6], frame.Values[7], frame.Values[8], frame.Values[9]);
            bool locked = frame.Values[11] != 0f;
            bool arkScene = (pastSceneViewFlags & PastSceneWire.ViewFlags.Ark) != 0;
            if (pastScenePlayer != player)
            {
                if (pastScenePlayer != null)
                {
                    pastScenePlayer.ClearInputOverride(PastSceneInput);
                    pastScenePlayer.IsVisible = pastState.pastSceneSavedVisible;
                }
                pastScenePlayer = player;
                pastState.pastSceneSavedVisible = player.IsVisible;
                if (pastSceneLocked && !arkScene)
                    player.SetInputOverride(PastSceneInput);
            }
            if (pastSceneLocked != locked)
            {
                pastSceneLocked = locked;
                if (!arkScene)
                {
                    if (locked) player.SetInputOverride(PastSceneInput);
                    else
                    {
                        player.ClearInputOverride(PastSceneInput);
                        if (player.healthHaver == null || player.healthHaver.IsAlive) player.IsVisible = true;
                    }
                }
                if (GameUIRoot.HasInstance && GameUIRoot.Instance != null)
                {
                    GameUIRoot.Instance.ToggleLowerPanels(!locked, false, PastSceneInput);
                    if (locked) GameUIRoot.Instance.HideCoreUI(PastSceneInput); else GameUIRoot.Instance.ShowCoreUI(PastSceneInput);
                }
            }
            if (arkScene)
            {
                if (pastState.arkSceneDungeon == null)
                {
                    pastState.arkSceneDungeon = manager.Dungeon;
                    pastState.arkSceneSavedEndTimes = pastState.arkSceneDungeon.IsEndTimes;
                    pastState.arkSceneSavedMinimap = Minimap.Instance.TemporarilyPreventMinimap;
                    pastState.arkSceneSavedBackgroundCamera = pixelator.AdditionalBGCamera;
                    pastState.arkSceneNebula = UnityEngine.Object.FindObjectOfType<EndTimesNebulaController>();
                    pastState.arkSceneSavedNebulaActive = pastState.arkSceneNebula != null && pastState.arkSceneNebula.m_isActive;
                    pastState.arkSceneDungeon.IsEndTimes = true;
                    Minimap.Instance.ToggleMinimap(false);
                    Minimap.Instance.TemporarilyPreventMinimap = true;
                    if (pastState.arkSceneNebula != null && (pastSceneWorldFrame == null || pastSceneWorldFrame.Values[0] != 0f))
                        pastState.arkSceneNebula.BecomeActive();
                }
                bool allPlayersHidden = (pastSceneViewFlags & PastSceneWire.ViewFlags.AllPlayersHidden) != 0;
                foreach (PlayerController participant in manager.AllPlayers)
                {
                    bool wasVisible;
                    if (!pastState.localArkScenePlayers.TryGetValue(participant, out wasVisible))
                    {
                        wasVisible = participant.IsVisible;
                        pastState.localArkScenePlayers[participant] = wasVisible;
                    }
                    if (locked) participant.SetInputOverride(PastSceneInput); else participant.ClearInputOverride(PastSceneInput);
                    participant.IsVisible = wasVisible && !allPlayersHidden;
                    participant.ToggleGunRenderers((pastSceneViewFlags & PastSceneWire.ViewFlags.GunsHidden) == 0, PastSceneInput);
                    participant.ToggleHandRenderers((pastSceneViewFlags & PastSceneWire.ViewFlags.HandsHidden) == 0, PastSceneInput);
                }
                ApplyArkSceneFollowers((pastSceneViewFlags & PastSceneWire.ViewFlags.FollowersHidden) != 0);
            }
            else if (locked) player.IsVisible = frame.Values[12] != 0f;
            manager.PreventPausing = frame.Values[13] != 0f;
            pixelator.DoRenderGBuffer = frame.Values[14] != 0f;
            pixelator.DoFinalNonFadedLayer = frame.Values[15] != 0f;
            pixelator.DoOcclusionLayer = frame.Values[16] != 0f;
            Shader.SetGlobalFloat("_Tubiness", frame.Values[17]);
            pixelator.DoMinimap = frame.Values[18] != 0f;
            SENaturalBloomAndDirtyLens bloom = pixelator.GetComponent<SENaturalBloomAndDirtyLens>();
            if (bloom != null) bloom.bloomIntensity = frame.Values[19];
            pixelator.saturation = frame.Values[20];
            pixelator.m_gammaAdjustment = frame.Values[21];
            if (GameUIRoot.HasInstance && GameUIRoot.Instance != null)
                GameUIRoot.Instance.ToggleUICamera(frame.Values[22] != 0f);
            camera.LockToRoom = frame.Values[23] != 0f;
            if (camera.controllerCamera != null)
                camera.controllerCamera.isTransitioning = frame.Values[24] != 0f;
            if (frame.Materials.Length > 0) PastSceneCapture.ApplyMaterial(pixelator.FadeMaterial, frame.Materials[0], ResolvePastSceneTexture);
            if (frame.Materials.Length > 1)
            {
                Material material;
                if (!pastState.pastScenePasses.TryGetValue(1, out material) || material == null)
                {
                    Shader shader = PastSceneVisual.FindLoadedShader(frame.Materials[1].Shader);
                    if (shader == null) return;
                    material = new Material(shader);
                    pastState.pastScenePasses[1] = material;
                }
                PastSceneCapture.ApplyMaterial(material, frame.Materials[1], ResolvePastSceneTexture);
                pixelator.AdditionalCoreStackRenderPass = material;
            }
            else if (pastState.pastScenePasses.ContainsKey(1)) pixelator.AdditionalCoreStackRenderPass = pastState.pastSceneSavedCorePass;
        }

        private void ApplyPastClockhair(PastSceneWire.Frame frame)
        {
            if (!frame.Visible)
            {
                if (pastState.pastClockDistortion != null)
                {
                    Pixelator.Instance.DeregisterAdditionalRenderPass(pastState.pastClockDistortion);
                    Pixelator.Instance.DeregisterAdditionalRenderPass(pastState.pastClockDesaturation);
                    UnityEngine.Object.Destroy(pastState.pastClockDistortion); UnityEngine.Object.Destroy(pastState.pastClockDesaturation);
                    pastState.pastClockDistortion = null; pastState.pastClockDesaturation = null;
                }
                return;
            }
            Vector3 center = new Vector3(frame.Values[0], frame.Values[1], frame.Values[2]);
            if (pastState.pastClockDistortion == null)
            {
                Shader distortion = PastSceneVisual.FindLoadedShader("Brave/Internal/DistortionWave");
                Shader desaturation = PastSceneVisual.FindLoadedShader("Brave/Internal/RadialDesaturateAndDarken");
                if (distortion == null || desaturation == null) return;
                pastState.pastClockDistortion = new Material(distortion);
                pastState.pastClockDesaturation = new Material(desaturation);
                Pixelator.Instance.RegisterAdditionalRenderPass(pastState.pastClockDistortion);
                Pixelator.Instance.RegisterAdditionalRenderPass(pastState.pastClockDesaturation);
            }
            Vector3 viewport = GameManager.Instance.MainCameraController.Camera.WorldToViewportPoint(center);
            pastState.pastClockDistortion.SetVector("_WaveCenter", new Vector4(viewport.x, viewport.y, frame.Values[6], frame.Values[5]));
            pastState.pastClockDistortion.SetFloat("_DistortProgress", Mathf.Clamp01(frame.Values[7] / 30f));
            pastState.pastClockDesaturation.SetVector("_WaveCenter", new Vector4(viewport.x, viewport.y, frame.Values[4], frame.Values[3]));
        }

        private void ApplyPastSceneDialogue(PastSceneWire.Frame frame)
        {
            Transform anchor;
            // #620：本端建的 anchor 可能在字典里变成 Unity 假 null（对象已被销毁、引用还在；
            // `== null` 为 true 但 `TryGetValue` 照样命中）。此时 `anchor.position = …` 抛 NRE——
            // m10 实测 `ApplyPastSceneDialogue` 抛出过一次。拿到假 null 就重建，不追查销毁来源。
            if (!pastState.pastSceneTextAnchors.TryGetValue(frame.Id, out anchor) || anchor == null)
            {
                anchor = new GameObject("EtgmPastDialogue_" + frame.Id).transform;
                pastState.pastSceneTextAnchors[frame.Id] = anchor;
                // 重建了 anchor 就等于这条对白已经不在画面上，把「上次显示过的文本」一并清掉，
                // 否则主机继续发同一句时 `shown == frame.Text` 会让新 anchor 不再弹出。
                pastState.pastSceneShownTexts.Remove(frame.Id);
            }
            anchor.position = new Vector3(frame.Values[0], frame.Values[1], frame.Values[2]);
            string shown;
            pastState.pastSceneShownTexts.TryGetValue(frame.Id, out shown);
            if (!frame.Visible)
            {
                TextBoxManager.ClearTextBox(anchor);
                pastState.pastSceneShownTexts.Remove(frame.Id);
            }
            else if (shown != frame.Text)
            {
                TextBoxManager.ShowTextBox(anchor.position, anchor, frame.Values[3], frame.Text, frame.Source,
                    true, TextBoxManager.BoxSlideOrientation.NO_ADJUSTMENT, true);
                pastState.pastSceneShownTexts[frame.Id] = frame.Text;
            }
        }

        private void ApplyPastSceneLabel(PastSceneWire.Frame frame)
        {
            if (frame.Source.StartsWith("complete/", StringComparison.Ordinal))
            {
                string[] path = frame.Source.Split(new[] { '/' }, 3);
                if (path[1] != "PastGameCompletePanel" && path[1] != "StandardGameCompletePanel") return;
                dfPanel panel;
                if (!pastState.clientPastCompletePanels.TryGetValue(path[1], out panel))
                {
                    if (!frame.Visible) return;
                    panel = (dfPanel)GameUIRoot.Instance.Manager.AddPrefab((GameObject)BraveResources.Load("Global Prefabs/" + path[1]));
                    pastState.clientPastCompletePanels[path[1]] = panel;
                    panel.BringToFront();
                    panel.PerformLayout();
                }
                dfControl completeTarget = panel;
                if (path.Length == 3)
                {
                    completeTarget = null;
                    foreach (dfLabel label in panel.GetComponentsInChildren<dfLabel>(true))
                        if (BossChildPath(label.transform, panel.transform) == path[2]) { completeTarget = label; break; }
                    if (completeTarget == null) return;
                }
                completeTarget.gameObject.SetActive(frame.Visible);
                completeTarget.IsVisible = frame.Visible;
                completeTarget.Width = frame.Values[0]; completeTarget.Height = frame.Values[1];
                completeTarget.RelativePosition = new Vector3(frame.Values[2], frame.Values[3], frame.Values[4]);
                completeTarget.Opacity = frame.Values[5];
                dfLabel completeText = completeTarget as dfLabel;
                if (completeText != null) completeText.Text = frame.Text;
                return;
            }
            if (pastState.clientPastTerminator == null)
            {
                dfControl control = GameUIRoot.Instance.Manager.AddPrefab((GameObject)BraveResources.Load("Global Prefabs/TerminatorPanel"));
                pastState.clientPastTerminator = control as dfPanel;
                TerminatorPanelController controller = control.GetComponent<TerminatorPanelController>();
                if (controller != null) UnityEngine.Object.Destroy(controller);
                pastState.clientPastTerminator.BringToFront();
            }
            dfControl target = pastState.clientPastTerminator;
            if (frame.Source != "terminator/panel")
            {
                string label = frame.Source.Substring("terminator/".Length);
                foreach (dfLabel candidate in pastState.clientPastTerminator.GetComponentsInChildren<dfLabel>(true))
                    if (candidate.name.IndexOf(label, StringComparison.OrdinalIgnoreCase) >= 0) { target = candidate; break; }
            }
            target.gameObject.SetActive(frame.Visible);
            target.IsVisible = frame.Visible;
            target.Width = frame.Values[0]; target.Height = frame.Values[1];
            target.RelativePosition = new Vector3(frame.Values[2], frame.Values[3], frame.Values[4]);
            target.Opacity = frame.Values[5];
            dfLabel text = target as dfLabel;
            if (text != null) text.Text = frame.Text;
        }

        private void ApplyPastSceneCredits(PastSceneWire.Frame frame)
        {
            // 客机在 credits 帧到达时 UI 根可能还没建好（w27 实测 3 次 NRE，
            // 栈顶就是这一行）。credits 面板本来就要等它存在才有意义，先等一下即可。
            if (GameUIRoot.Instance == null || GameUIRoot.Instance.Manager == null) return;
            Transform manager = GameUIRoot.Instance.Manager.transform;
            Transform panelTransform = manager.Find("CreditsPanel");
            if (panelTransform == null) return;
            dfScrollPanel panel = panelTransform.GetComponent<dfScrollPanel>();
            panel.IsVisible = frame.Visible;
            panel.IsInteractive = false;
            panel.RelativePosition = new Vector3(frame.Values[2], frame.Values[3], frame.Values[4]);
            panel.ScrollPadding = new RectOffset(0, 0, (int)frame.Values[5], (int)frame.Values[6]);
            panel.ScrollPosition = new Vector2(frame.Values[0], frame.Values[1]);
            bool nowTimeTubing = frame.Values[7] != 0f;
            if (nowTimeTubing && !clientEndingAnthemPlayed)
            {
                clientEndingAnthemPlayed = true;
                bossMusicPlayback.StopClient();
                try
                {
                    if (GameManager.HasInstance)
                    {
                        GameManager.Instance.FlushMusicAudio();
                        AkSoundEngine.PostEvent("Play_MUS_Anthem_Winner_Short_01", GameManager.Instance.gameObject);
                        AkSoundEngine.PostEvent("Play_ENV_time_shatter_01", GameManager.Instance.gameObject);
                    }
                }
                catch { }
            }
            else if (!nowTimeTubing)
            {
                clientEndingAnthemPlayed = false;
            }
            TimeTubeCreditsController.IsTimeTubing = nowTimeTubing;
            foreach (string name in new[] { "CreditsTopBar", "CreditsBottomBar" })
            {
                Transform bar = manager.Find(name);
                if (bar != null) { dfControl control = bar.GetComponent<dfControl>(); control.IsVisible = frame.Visible; control.BringToFront(); }
            }
            if (frame.Visible) panel.SendToBack();
        }

        private void ApplyPastSceneCamera(PastSceneWire.Frame frame)
        {
            Camera camera;
            if (!pastState.pastSceneCameras.TryGetValue(frame.Id, out camera))
            {
                camera = new GameObject("EtgmPastCamera_" + frame.Id).AddComponent<Camera>();
                pastState.pastSceneCameras[frame.Id] = camera;
            }
            camera.transform.position = new Vector3(frame.Values[0], frame.Values[1], frame.Values[2]);
            camera.transform.rotation = Quaternion.Euler(frame.Values[3], frame.Values[4], frame.Values[5]);
            camera.orthographic = frame.Values[6] != 0f; camera.orthographicSize = frame.Values[7];
            camera.fieldOfView = frame.Values[8]; camera.nearClipPlane = frame.Values[9]; camera.farClipPlane = frame.Values[10];
            camera.cullingMask = (int)frame.Values[11];
            camera.rect = new Rect(frame.Values[12], frame.Values[13], frame.Values[14], frame.Values[15]);
            camera.clearFlags = (CameraClearFlags)(int)frame.Values[16];
            camera.backgroundColor = new Color(frame.Values[17], frame.Values[18], frame.Values[19], frame.Values[20]);
            camera.enabled = frame.Visible;
            if (Pixelator.HasInstance)
            {
                if (frame.Visible) Pixelator.Instance.AdditionalPreBGCamera = camera;
                else if (Pixelator.Instance.AdditionalPreBGCamera == camera) Pixelator.Instance.AdditionalPreBGCamera = null;
            }
        }

        private void ApplyArkSceneFollowers(bool hidden)
        {
            if (hidden)
            {
                foreach (PlayerController participant in GameManager.Instance.AllPlayers)
                {
                    if (!pastState.localArkFollowerVisibility.ContainsKey(participant))
                        pastState.localArkFollowerVisibility[participant] = participant.LastFollowerVisibilityState;
                    List<Transform> followers = new List<Transform>();
                    foreach (IPlayerOrbital orbital in participant.orbitals) followers.Add(orbital.GetTransform());
                    foreach (PlayerOrbitalFollower orbital in participant.trailOrbitals) if (orbital != null) followers.Add(orbital.transform);
                    foreach (AIActor companion in participant.companions) if (companion != null) followers.Add(companion.transform);
                    foreach (Transform follower in followers)
                    {
                        foreach (Renderer renderer in follower.GetComponentsInChildren<Renderer>(true))
                            if (!pastState.localArkFollowerRenderers.ContainsKey(renderer)) pastState.localArkFollowerRenderers[renderer] = renderer.enabled;
                        foreach (Behaviour behaviour in follower.GetComponentsInChildren<Behaviour>(true))
                            if ((behaviour is tk2dBaseSprite || behaviour is tk2dSpriteAnimator) && !pastState.localArkFollowerBehaviours.ContainsKey(behaviour))
                                pastState.localArkFollowerBehaviours[behaviour] = behaviour.enabled;
                    }
                    participant.ToggleFollowerRenderers(false);
                }
                foreach (Dictionary<uint, CompanionProxy> proxies in companionProxies.Values)
                    foreach (CompanionProxy proxy in proxies.Values)
                        if (proxy.go != null)
                            foreach (Renderer renderer in proxy.go.GetComponentsInChildren<Renderer>(true))
                            {
                                if (!pastState.localArkFollowerRenderers.ContainsKey(renderer)) pastState.localArkFollowerRenderers[renderer] = renderer.enabled;
                                renderer.enabled = false;
                            }
                return;
            }
            foreach (KeyValuePair<PlayerController, bool> entry in pastState.localArkFollowerVisibility)
                if (entry.Key != null) entry.Key.LastFollowerVisibilityState = entry.Value;
            foreach (KeyValuePair<Renderer, bool> entry in pastState.localArkFollowerRenderers)
                if (entry.Key != null) entry.Key.enabled = entry.Value;
            foreach (KeyValuePair<Behaviour, bool> entry in pastState.localArkFollowerBehaviours)
                if (entry.Key != null) entry.Key.enabled = entry.Value;
            pastState.localArkFollowerVisibility.Clear(); pastState.localArkFollowerRenderers.Clear(); pastState.localArkFollowerBehaviours.Clear();
        }

        private void ClearPastScene()
        {
            // DropConnection and ResetCurrentClientForReconnect both pass here,
            // even outside a past and after the main camera has gone away.
            clientBossFocus.Clear();
            bool preserveOpaqueSeqPast = IsClient
                && seqPastOverlayPhase == SeqPastOverlayPhase.Opaque
                && !settlementPending && !settlementFinalized && sessionStarted;
            ClearClientPilotPastPlay();
            ApplyArkSceneFollowers(false);
            if (pastState.arkSceneDungeon != null)
            {
                pastState.arkSceneDungeon.IsEndTimes = pastState.arkSceneSavedEndTimes;
                if (Minimap.Instance != null) Minimap.Instance.TemporarilyPreventMinimap = pastState.arkSceneSavedMinimap;
                if (pastState.arkSceneNebula != null && !pastState.arkSceneSavedNebulaActive)
                {
                    pastState.arkSceneNebula.BecomeInactive(false);
                    if (pastState.arkSceneNebula.m_partiallyActiveRenderTarget == null)
                    {
                        if (GameManager.Options.ShaderQuality == GameOptions.GenericHighMedLowOption.LOW
                            || GameManager.Options.ShaderQuality == GameOptions.GenericHighMedLowOption.VERY_LOW)
                        {
                            RenderTexture target = RenderTexture.GetTemporary(Pixelator.Instance.CurrentMacroResolutionX,
                                Pixelator.Instance.CurrentMacroResolutionY, 0, RenderTextureFormat.Default);
                            pastState.arkSceneNebula.m_partiallyActiveRenderTarget = target;
                            pastState.arkSceneNebula.NebulaCamera.targetTexture = target;
                            pastState.arkSceneNebula.NebulaCamera.enabled = true;
                            Material portal = pastState.arkSceneNebula.m_portalMaterial;
                            if (portal != null) portal.SetTexture("_PortalTex", target);
                            Shader.SetGlobalTexture("_EndTimesVortex", target);
                        }
                        else pastState.arkSceneNebula.BecomePartiallyActive();
                    }
                }
                if (Pixelator.HasInstance) Pixelator.Instance.AdditionalBGCamera = pastState.arkSceneSavedBackgroundCamera;
            }
            pastState.arkSceneDungeon = null; pastState.arkSceneNebula = null; pastState.arkSceneSavedBackgroundCamera = null; pastSceneWorldFrame = null;
            if (pastSceneViewAcquired)
            {
                if (pastScenePlayer != null)
                {
                    pastScenePlayer.ClearInputOverride(PastSceneInput);
                    pastScenePlayer.IsVisible = pastState.pastSceneSavedVisible;
                }
                if (GameManager.HasInstance && GameManager.Instance != null
                    && GameManager.Instance.PrimaryPlayer != null
                    && GameManager.Instance.PrimaryPlayer != pastScenePlayer)
                {
                    GameManager.Instance.PrimaryPlayer.ClearInputOverride(PastSceneInput);
                }
                if (GameManager.HasInstance) GameManager.Instance.PreventPausing = pastState.pastSceneSavedPause;
                if (pastState.pastSceneCamera != null)
                {
                    pastState.pastSceneCamera.SetManualControl(pastState.pastSceneSavedManual, false);
                    pastState.pastSceneCamera.OverridePosition = pastState.pastSceneSavedPosition;
                    ReleaseZoomLease(ZoomLeasePastScene, pastState.pastSceneCamera, false, false);
                    if (pastState.pastSceneSavedZoom < 0f && pastState.pastSceneSavedCurrentZoom < 0f) { }
                    pastState.pastSceneCamera.LockToRoom = pastState.pastSceneSavedLockToRoom;
                    if (pastState.pastSceneCamera.controllerCamera != null)
                        pastState.pastSceneCamera.controllerCamera.isTransitioning = pastState.pastSceneSavedTransitioning;
                }
                Shader.SetGlobalFloat("_Tubiness", pastState.pastSceneSavedTubiness);
                if (pastState.pastSceneBloom != null) pastState.pastSceneBloom.bloomIntensity = pastState.pastSceneSavedBloom;
                if (Pixelator.HasInstance && !preserveOpaqueSeqPast)
                {
                    Pixelator.Instance.fade = pastState.pastSceneSavedFade; Pixelator.Instance.FadeColor = pastState.pastSceneSavedFadeColor;
                    Pixelator.Instance.AdditionalCoreStackRenderPass = pastState.pastSceneSavedCorePass;
                    Pixelator.Instance.AdditionalPreBGCamera = pastState.pastSceneSavedPreCamera;
                    Pixelator.Instance.DoRenderGBuffer = pastState.pastSceneSavedGBuffer;
                    Pixelator.Instance.DoFinalNonFadedLayer = pastState.pastSceneSavedFinalLayer;
                    Pixelator.Instance.DoOcclusionLayer = pastState.pastSceneSavedOcclusion;
                    Pixelator.Instance.DoMinimap = pastState.pastSceneSavedMinimap;
                    Pixelator.Instance.saturation = pastState.pastSceneSavedSaturation;
                    Pixelator.Instance.m_gammaAdjustment = pastState.pastSceneSavedGamma;
                }
                if (GameUIRoot.Instance != null)
                {
                    GameUIRoot.Instance.ShowCoreUI(PastSceneInput);
                    GameUIRoot.Instance.ToggleLowerPanels(true, false, PastSceneInput);
                    GameUIRoot.Instance.ToggleUICamera(pastState.pastSceneSavedUICamera);
                }
            }
            pastState.pastSceneBloom = null;
            foreach (PastSceneVisual visual in pastSceneViews.Values) visual.Dispose();
            foreach (Transform anchor in pastState.pastSceneTextAnchors.Values)
                if (anchor != null) { TextBoxManager.ClearTextBoxImmediate(anchor); UnityEngine.Object.Destroy(anchor.gameObject); }
            foreach (int id in new List<int>(pastSceneBodies.Keys)) ReleasePastSceneBody(id, RetiringVisualReason.Reset);
            foreach (Camera camera in pastState.pastSceneCameras.Values) if (camera != null) UnityEngine.Object.Destroy(camera.gameObject);
            foreach (Material material in pastState.pastScenePasses.Values) UnityEngine.Object.Destroy(material);
            if (pastState.pastSceneTunnelTemplate != null) UnityEngine.Object.Destroy(pastState.pastSceneTunnelTemplate);
            if (pastState.pastSceneTunnelContainer != null) UnityEngine.Object.Destroy(pastState.pastSceneTunnelContainer);
            if (pastState.pastClockDistortion != null)
            {
                if (Pixelator.HasInstance)
                {
                    Pixelator.Instance.DeregisterAdditionalRenderPass(pastState.pastClockDistortion);
                    Pixelator.Instance.DeregisterAdditionalRenderPass(pastState.pastClockDesaturation);
                }
                UnityEngine.Object.Destroy(pastState.pastClockDistortion); UnityEngine.Object.Destroy(pastState.pastClockDesaturation);
            }
            if (pastState.clientPastTerminator != null) UnityEngine.Object.Destroy(pastState.clientPastTerminator.gameObject);
            foreach (dfPanel panel in pastState.clientPastCompletePanels.Values) if (panel != null) UnityEngine.Object.Destroy(panel.gameObject);
            pastState.clientPastCompletePanels.Clear(); pastState.hostPastCompletePanel = null; pastState.hostPastCompletePanelSource = null;
            if (!preserveOpaqueSeqPast)
            {
                foreach (KeyValuePair<Renderer, bool> entry in localArkSceneRenderers)
                    if (entry.Key != null) entry.Key.enabled = entry.Value;
            }
            foreach (KeyValuePair<PlayerController, bool> entry in pastState.localArkScenePlayers)
                if (entry.Key != null)
                {
                    entry.Key.ClearInputOverride(PastSceneInput);
                    entry.Key.IsVisible = entry.Value;
                    entry.Key.ToggleGunRenderers(true, PastSceneInput);
                    entry.Key.ToggleHandRenderers(true, PastSceneInput);
                }
            pastState.localArkScenePlayers.Clear(); pastSceneViewFlags = PastSceneWire.ViewFlags.None;
            localArkSceneRenderers.Clear(); pastSceneArk = null;
            pastState.pastSceneControllers.Clear(); hostPastSceneSources.Clear(); localPastSceneSources.Clear(); localPastSceneTargets.Clear();
            pastSceneViews.Clear(); pastSceneIds.Clear(); pastSceneControls.Clear(); pastSceneBodies.Clear(); pastSceneEndedBodies.Clear();
            pastSceneSends.Clear(); pastSceneLatestStates.Clear(); pastSceneEndedViews.Clear();
            pastState.pastSceneSampleStates.Clear();
            pastSceneVfxPrefabs.Clear(); pastSceneTextures.Clear(); pastState.pastSceneTextAnchors.Clear(); pastState.hostPastSceneTextIds.Clear();
            pastSceneCollections.Clear();
            pastSceneBundlePrefabIndex.Clear();
            pastSceneLiveBundlesScratch.Clear();
            pastSceneStaleBundlesScratch.Clear();
            pastSceneLoadedTextureIndex.Clear();
            pastSceneTextureIndexBuiltAt = -10f;
            pastSceneStaticResourcesLoaded = false;
            pastState.cachedBulletPastRoomController = null;
            pastState.cachedBulletPastRoomChecked = false;
            pastState.hostPastSceneTexts.Clear(); pastState.pastSceneShownTexts.Clear(); pastSceneDeferredTargets.Clear();
            pastState.pastSceneCameras.Clear(); pastState.pastScenePasses.Clear(); pastSceneAssembler.Clear();
            pastState.pastSceneTunnels.Clear(); pastState.pastSceneTunnelTemplate = null; pastState.pastSceneTunnelContainer = null;
            pastSceneActive = false; pastSceneIsPilot = false; pastSceneApplyingControl = false; pastSceneLocked = false; pastSceneViewAcquired = false;
            pastSceneViewFrame = null; pastSceneLastViewAt = 0f; pastScenePlayer = null; pastState.pastSceneCamera = null; pastState.hostPastClockhair = null;
            pastScenePlayerFrame = null;
            pastState.hostPastTerminator = null; pastState.clientPastTerminator = null; pastState.pastClockDistortion = null; pastState.pastClockDesaturation = null;
            pastSceneRemovedScratch.Clear();
            pastSceneRootScans.Clear(); pastState.pastScenePrunedRoots.Clear(); pastState.pastScenePrunedControllers.Clear(); pastSceneSendIds.Clear();
            if (!preserveOpaqueSeqPast)
                localArkSceneRenderers.Clear();
            pastState.localArkScenePlayers.Clear();
            pastSceneNextId = 32; pastSceneSequence = 0; pastState.pastSceneSampleAt = 0f; pastState.pastSceneControlAt = 0f; pastSceneDiscoverAt = 0f;
            pastState.pastSceneHostScanAt = 0f; pastState.pastSceneDiagAt = Time.unscaledTime + 5f;
            pastState.pastSceneControllerScanAt = 0f; pastSceneClientFogAt = 0f; pastState.pastSceneHostInitialScanComplete = false;
            pastState.pastSceneQuadLog = default(StatusLogSample);
            pastState.pastSceneHostScanStage = 0; pastSceneDiscoverStage = 0;
            pastSceneCachedFog = EmptyPastComponents;
            clientEndingAnthemPlayed = false; hostEndingWatchdogActive = false;
            pastState.pastSceneCachedDioramas = EmptyPastComponents; pastState.pastSceneCachedTunnels = EmptyPastComponents;
        }

        static partial void OnPastSceneObstacleReinitialized(object obstacle);
    }
}
