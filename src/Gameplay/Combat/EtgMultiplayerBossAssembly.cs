using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private uint bossDeathViewSequence;
        private BossDeathViewStream bossDeathView;
        private CameraController bossDeathCamera;
        internal sealed class BossDeathViewState
        {
            public Pixelator bossDeathPixelator;
            public PlayerController bossDeathPlayer;
            public GameUIRoot bossDeathUi;
            public GameManager bossDeathManager;
            public bool bossDeathSavedManual, bossDeathSavedPause, bossDeathViewLocked;
            public Vector3 bossDeathSavedPosition, bossDeathAppliedPosition;
            public float bossDeathSavedZoom, bossDeathSavedCurrentZoom, bossDeathSavedFade;
            public float bossDeathAppliedZoom, bossDeathAppliedCurrentZoom, bossDeathAppliedFade;
            public Color bossDeathSavedColor, bossDeathAppliedColor;
            public int ReplacedDragunBodiesSilenced { get; set; }
        }

        private readonly BossDeathViewState bossDeathViewState = new BossDeathViewState();

        private static bool IsAdvancedDragunActor(AIActor actor) { return EnemyResourceResolver.IsAdvancedDragunActor(actor); }
        internal static string OrbitalItemResourceIdentity(int itemId) { return EnemyResourceResolver.OrbitalItemResourceIdentity(itemId); }
        private static string EnemyResourceIdentity(AIActor actor) { return EnemyResourceResolver.EnemyResourceIdentity(actor); }
        private static void ClearEnemyResourcePrefabCache() { EnemyResourceResolver.Clear(); }
        private static AIActor ResolveEnemyResourcePrefab(string identity) { return EnemyResourceResolver.Resolve(identity); }
        private static AIActor FindLoadedEnemyRoomClearPrefab(string identity) { return EnemyResourceResolver.FindLoadedEnemyRoomClearPrefab(identity); }
        private static AIActor FindEnemyDummyRealBody(AIActorDummy dummy) { return EnemyResourceResolver.FindEnemyDummyRealBody(dummy); }

        internal static int MapEnemyOrbitalItemId(int id, bool toWire)
        {
            CompatPickupWireMap map = Instance == null ? null : Instance.pickupWireMap;
            if (map == null) return -1;
            return toWire ? map.ToWirePickupId(id) : map.FromWirePickupId(id);
        }

        // #93：原生 `ConvertToGold` 先 Spawn 高级体、再 `Object.Destroy` 旧体
        // （`decompiled/DraGunController.cs:506,510`）；旧体不是战死。被替换掉的普通枪龙 id 必须走
        // 既有的静默退役通道（`CompanionAdmission.DeathFlagsSilentRetire`，`EtgMultiplayerWorld.cs`
        // 的移除 flags 构建），否则客机会把这条"无 descriptor 的移除"当成尸体去演一次死亡。
        // 只在主机注册高级体的同一拍执行；判据只认 `DraGunController.isAdvanced == false`。
        private void MarkReplacedDragunBodiesSilentRetired(AIActor advanced)
        {
            if (advanced == null || IsClient) return;
            int marked = 0;
            foreach (var entry in enemyStates)
            {
                AIActor other = entry.Value.actor;
                if (!BossDeathViewPlayback.TryRetireBody(new BossDeathViewPort(this), entry.Key, other, advanced)) continue;
                marked++;
            }
            if (marked > 0)
                LogBoth("BP93-GOLD: replaced dragun body marked silent retire ids=" + marked
                    + " (total " + bossDeathViewState.ReplacedDragunBodiesSilenced + ")");
        }

        internal struct BossDeathViewPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal BossDeathViewPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal BossDeathViewState State { get { return owner.bossDeathViewState; } }
            internal BossDeathViewStream Stream { get { return owner.bossDeathView; } set { owner.bossDeathView = value; } }
            internal CameraController Camera { get { return owner.bossDeathCamera; } set { owner.bossDeathCamera = value; } }
            internal bool IsClient { get { return owner.IsClient; } }
            internal bool SessionStarted { get { return owner.sessionStarted; } }
            internal bool VictorySettlementRequested { get { return owner.victorySettlementRequested; } }
            internal bool NoOtherBossOwner { get { return !owner.clientBossIntro && !owner.bossCameraLeaseApplied && !owner.bossHostManualCamera; } }
            internal bool YieldedZoom { get { return owner.clientBossIntro || GameManager.IsBossIntro || owner.pastSceneActive
                || owner.minigameAuthority.IsActive || owner.IsParallelPunchoutActive()
                || owner.clientMechCameraApplied || owner.bossCombatViewLeaseApplied
                || (GameManager.HasInstance && GameManager.Instance != null && GameManager.Instance.IsLoadingLevel); } }
            internal const uint Magic = EtgMultiplayerPlugin.Magic;
            internal const byte Revision = EtgMultiplayerPlugin.ProtocolRevision;
            internal uint NextSequence() { return BossDeathViewPlayback.NextSequence(ref owner.bossDeathViewSequence); }
            internal void LogBoth(string value) { owner.LogBoth(value); }
            internal void Broadcast(byte[] packet) { owner.BroadcastWorldPacket(packet); }
            internal float NormalizeHostZoom(float value) { return owner.NormalizeHostZoom(value); }
            internal void CaptureZoom(CameraController camera) { owner.AcquireZoomLease(ZoomLeaseBossDeath, camera); }
            internal float BaselineZoom() { return owner.LocalZoomBaselineTarget(); }
            internal void ApplyZoom(CameraController camera, float target, float current)
            { owner.ApplyZoomLeaseRelative(ZoomLeaseBossDeath, camera, target, current, true, false); }
            internal void RestoreZoom(CameraController camera, bool yielded)
            { owner.ReleaseZoomLease(ZoomLeaseBossDeath, camera, false, yielded); }
            internal bool MarkSilent(int id)
            {
                if (owner.silentRetiredEnemyIds.Contains(id)) return false;
                owner.silentRetiredEnemyIds.Add(id);
                owner.bossDeathViewState.ReplacedDragunBodiesSilenced++;
                return true;
            }
        }

        private void BeginBossDeathView(int id, AIActor actor) { BossDeathViewPlayback.Begin(new BossDeathViewPort(this), id, actor); }
        private void BroadcastBossDeathView(int id, BossChildrenRetirement retirement)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.MainCameraController == null || !Pixelator.HasInstance) return;
            BossDeathViewPlayback.Broadcast(new BossDeathViewPort(this), id, gm, retirement.lifetime, ref retirement.viewEnded, retirement.room);
        }
        private void HandleBossDeathView(byte[] packet) { BossDeathViewPlayback.Handle(new BossDeathViewPort(this), packet); }
        private void SetBossDeathViewLocked(bool locked) { BossDeathViewPlayback.SetLocked(new BossDeathViewPort(this), locked); }
        private void TickBossDeathView() { BossDeathViewPlayback.Tick(new BossDeathViewPort(this)); }
        private void ClearBossDeathView() { BossDeathViewPlayback.Clear(new BossDeathViewPort(this)); }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct BossAssemblyWireBits
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public uint Word;
            [System.Runtime.InteropServices.FieldOffset(0)] public float Single;
            [System.Runtime.InteropServices.FieldOffset(0)] public byte B0;
            [System.Runtime.InteropServices.FieldOffset(1)] public byte B1;
            [System.Runtime.InteropServices.FieldOffset(2)] public byte B2;
            [System.Runtime.InteropServices.FieldOffset(3)] public byte B3;
        }

        private static void WriteBossAssemblyWire(byte[] target, int offset, int value)
        {
            WriteBossAssemblyWire(target, offset, unchecked((uint)value));
        }

        private static void WriteBossAssemblyWire(byte[] target, int offset, uint value)
        {
            CopyBossAssemblyWire(target, offset, new BossAssemblyWireBits { Word = value });
        }

        private static void WriteBossAssemblyWire(byte[] target, int offset, float value)
        {
            CopyBossAssemblyWire(target, offset, new BossAssemblyWireBits { Single = value });
        }

        private static void CopyBossAssemblyWire(byte[] target, int offset, BossAssemblyWireBits bits)
        {
            if (target == null) throw new ArgumentNullException("destinationArray");
            if (offset < 0) throw new ArgumentOutOfRangeException("destinationIndex");
            if (offset > target.Length - 4) throw new ArgumentException();
            target[offset] = bits.B0;
            target[offset + 1] = bits.B1;
            target[offset + 2] = bits.B2;
            target[offset + 3] = bits.B3;
        }

        private const byte MsgBossAssembly = ActorPacketWire.MsgBossAssembly;
        private const byte MsgBossAssemblyAck = ActorPacketWire.MsgBossAssemblyAck;
        private const int BossAssemblyPacketSize = ActorPacketWire.BossAssemblyPacketSize;
        private const float BossBoardingTimeout = 7f;
        private const float BossAssemblyPositionGrace = 7f;
        private readonly Dictionary<int, BossAssembly> bossAssemblies = new Dictionary<int, BossAssembly>();
        // `TickBossAssemblies` walks a snapshot of that map on every frame; the
        // snapshot is reused instead of being copied each tick.
        private readonly List<BossAssembly> scratchBossAssemblySnapshot = new List<BossAssembly>();
        private uint bossAssemblySequence;
        private uint nextBossBoardingToken;
        private float bossAssemblyTimer;
        private bool applyingBossBoarding;
        private int localBossBoardingKey;
        private long bossBoardingsApplied;
        private long bossAssemblyIntrosStarted;
        private static readonly System.Reflection.FieldInfo FinalBossDoorOpenedField =
            AccessTools.Field(typeof(DungeonDoorController), "m_finalBossDoorHasOpened");

        private static bool IsFinalBossDoorAlreadyOpened(DungeonDoorController door)
        {
            return door != null
                && door.Mode == DungeonDoorController.DungeonDoorMode.FINAL_BOSS_DOOR
                && FinalBossDoorOpenedField != null
                && (bool)FinalBossDoorOpenedField.GetValue(door);
        }

        private static void UnsealFinalBossDoorColliders(DungeonDoorController door, RoomHandler room)
        {
            if (door == null) return;
            if (door.IsSealed) door.DoUnseal(room);
            if (door.sealAnimators != null)
            {
                for (int i = 0; i < door.sealAnimators.Length; i++)
                {
                    tk2dSpriteAnimator anim = door.sealAnimators[i];
                    if (anim == null) continue;
                    SpeculativeRigidbody rb = anim.specRigidbody ?? anim.GetComponent<SpeculativeRigidbody>();
                    if (rb != null)
                    {
                        if (rb.PrimaryPixelCollider != null) rb.PrimaryPixelCollider.Enabled = false;
                        rb.enabled = false;
                    }
                }
            }
            if (door.subsidiaryDoor != null && door.subsidiaryDoor.IsSealed) door.subsidiaryDoor.DoUnseal(room);
            if (door.subsidiaryBlocker != null && door.subsidiaryBlocker.isSealed) door.subsidiaryBlocker.Unseal();
        }

        private sealed class BossAssembly
        {
            public const byte FlagCleared = 1;
            public int key;
            public RoomHandler room;
            public Component selectedIntro;
            public DungeonDoorController door;
            public bool bound;
            public Vector2 meeting;
            public Vector2 inside;
            public byte phase;
            public byte present;
            public byte required;
            public byte mask;
            public byte acknowledgements;
            public uint sequence;
            public uint token;
            public uint localToken;
            public float nextAck;
            public float boardingDeadline;
            public bool introPending;
            public bool encounterSeenActive;
            public bool encounterCleared;
            private float hostPositionDeadline, firstPositionDeadline, secondPositionDeadline, thirdPositionDeadline;
            public readonly Vector2[] landing = new Vector2[4];
            public readonly Guid[] identities = new Guid[4];

            public float PositionDeadline(int slot)
            {
                if (slot == 0) return hostPositionDeadline;
                if (slot == 1) return firstPositionDeadline;
                return slot == 2 ? secondPositionDeadline : thirdPositionDeadline;
            }

            public void SetPositionDeadline(int slot, float deadline)
            {
                if (slot == 0) hostPositionDeadline = deadline;
                else if (slot == 1) firstPositionDeadline = deadline;
                else if (slot == 2) secondPositionDeadline = deadline;
                else thirdPositionDeadline = deadline;
            }
        }

        private void InstallBossAssemblyHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(DraGunRoomPlaceable), "Start"),
                prefix: new HarmonyMethod(hooks, "ClientDraGunRoomStart"));
            harmony.Patch(AccessTools.Method(typeof(DraGunRoomPlaceable), "Update"),
                prefix: new HarmonyMethod(hooks, "ClientDraGunRoomUpdatePrefix"));
            harmony.Patch(AccessTools.Method(typeof(DraGunRoomPlaceable), "ExtendDeathBridge"),
                postfix: new HarmonyMethod(hooks, "DragunDeathBridgePostfix"));
            System.Reflection.MethodInfo dragunRestrict = AccessTools.Method(typeof(DraGunController), "PlayerMovementRestrictor");
            if (dragunRestrict != null)
                harmony.Patch(dragunRestrict, prefix: new HarmonyMethod(hooks, "DragunMovementRestrictorPrefix"));
            harmony.Patch(AccessTools.Method(typeof(DemonWallController), "Update"),
                prefix: new HarmonyMethod(hooks, "DemonWallUpdatePrefix"));
            harmony.Patch(AccessTools.Method(typeof(DemonWallController), "PlayerEnteredRoom"),
                prefix: new HarmonyMethod(hooks, "DemonWallPlayerEnteredPrefix"));
            harmony.Patch(typeof(RoomHandler).GetMethod("PlayerEnter"),
                prefix: new HarmonyMethod(hooks.GetMethod("BossRoomEntryPrefix")));
            foreach (Type type in new Type[] { typeof(GenericIntroDoer), typeof(GatlingGullIntroDoer) })
                harmony.Patch(type.GetMethod("TriggerSequence"),
                    prefix: new HarmonyMethod(hooks.GetMethod("BossAssemblyIntroPrefix")));
            harmony.Patch(AccessTools.Method(typeof(GatlingGullIntroDoer), "InvariantUpdate"),
                transpiler: new HarmonyMethod(hooks, "GullDispatchedPhaseTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(BehaviorSpeculator), "Update"),
                prefix: new HarmonyMethod(hooks.GetMethod("BossAssemblyBehaviorPrefix")));
            foreach (Type type in new Type[] { typeof(MetalGearRatIntroDoer), typeof(MegalichIntroDoer), typeof(InfinilichIntroDoer) })
                harmony.Patch(AccessTools.Method(type, "EndIntro"),
                    postfix: new HarmonyMethod(hooks, "HostSpecificIntroEndPostfix"));
            harmony.Patch(AccessTools.Method(typeof(GenericIntroDoer), "EndSequence"),
                postfix: new HarmonyMethod(hooks, "HostHelicopterIntroEndPostfix"));
            System.Reflection.MethodInfo heliSeekUpdate = AccessTools.Method(typeof(HelicopterSeekTargetBehavior), "Update", Type.EmptyTypes);
            if (heliSeekUpdate != null)
                harmony.Patch(heliSeekUpdate,
                    prefix: new HarmonyMethod(hooks.GetMethod("HelicopterSeekTargetUpdatePrefix")));
            harmony.Patch(typeof(HealthHaver).GetMethod("ApplyDamage", new Type[] {
                typeof(float), typeof(Vector2), typeof(string), typeof(CoreDamageTypes),
                typeof(DamageCategory), typeof(bool), typeof(PixelCollider), typeof(bool) }),
                prefix: new HarmonyMethod(hooks.GetMethod("BossAssemblyDamagePrefix")));
            // Native proximity Update calls UnsealInternal directly (and FINAL consumes its
            // first-open latch beforehand), bypassing DoUnseal. Hold that whole entry while
            // assembly owns the door. After commit native clear/open paths remain available;
            // client proximity opening additionally obeys the authoritative combat state.
            foreach (string method in new[] { "DoUnseal", "Update", "UnsealInternal", "Open" })
                harmony.Patch(AccessTools.Method(typeof(DungeonDoorController), method),
                    prefix: new HarmonyMethod(hooks.GetMethod("BossAssemblyDoorPrefix")));
            InstallBossSilentIntroHooks(harmony);
            LogBoth("Boss assembly hooks applied: gather, acknowledge native arrival, then start the intro.");
        }

        public static bool ClientDraGunRoomStart(DraGunRoomPlaceable __instance, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin p = Instance;
            if (p == null || !p.sessionStarted || !p.IsClient) return true;
            __result = InitializeClientDraGunRoom(__instance);
            return false;
        }

        public static void ClientDraGunRoomUpdatePrefix(DraGunRoomPlaceable __instance)
        {
            EtgMultiplayerPlugin p = Instance;
            if (p == null || !p.sessionStarted || !p.IsClient || __instance == null || __instance.DraGunKilled) return;
            RoomHandler room = __instance.m_room;
            if (room == null) return;
            DraGunController ctrl = __instance.m_dragunController;
            if (ctrl == null)
            {
                List<DraGunController> controllers = room.GetComponentsAbsoluteInRoom<DraGunController>();
                if (controllers != null && controllers.Count > 0)
                {
                    ctrl = controllers[0];
                    __instance.m_dragunController = ctrl;
                }
            }
            if (ctrl != null && !ctrl.HasDoneIntro && (p.clientBossIntro || p.bossCombatViewLeaseApplied || p.HasActiveBossFrameInRoom(room)))
            {
                // #2001 / #20261129-11: DraGunController.set_HasDoneIntro(true) calls RestrictMotion(true),
                // which locks AllPlayers above HallHeight. Do not trigger RestrictMotion while the local
                // player is still in the prep hallway below HallHeight.
                if (ctrl.aiActor != null && ctrl.aiActor.ParentRoom == null)
                    ctrl.aiActor.ParentRoom = room;
                PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
                int minArenaY = (room.area.basePosition.y + DraGunRoomPlaceable.HallHeight) * 16 + 8;
                bool playerPastHall = primary != null && primary.CurrentRoom == room
                    && primary.specRigidbody != null
                    && primary.specRigidbody.PixelColliders.Count > 0
                    && primary.specRigidbody.PixelColliders[0].MinY >= minArenaY;
                if (playerPastHall && ctrl.aiActor != null && ctrl.aiActor.ParentRoom != null && ctrl.aiActor.ParentRoom.area != null)
                    ctrl.HasDoneIntro = true;
            }
        }

        public static bool DragunMovementRestrictorPrefix(DraGunController __instance, SpeculativeRigidbody __0)
        {
            if (__instance == null || __instance.aiActor == null || __instance.aiActor.ParentRoom == null
                || __instance.aiActor.ParentRoom.area == null || __0 == null || __0.PixelColliders == null
                || __0.PixelColliders.Count == 0)
                return true;
            // Never apply DraGun's arena bounds to a player outside DraGun's room.
            PlayerController pc = __0.gameActor as PlayerController;
            if (pc != null && pc.CurrentRoom != __instance.aiActor.ParentRoom) return false;
            int minArenaY = (__instance.aiActor.ParentRoom.area.basePosition.y + DraGunRoomPlaceable.HallHeight) * 16 + 8;
            // If the player is still in the prep hallway below the arena threshold, do not restrict movement.
            if (__0.PixelColliders[0].MinY < minArenaY) return false;
            return true;
        }

        private static IEnumerator InitializeClientDraGunRoom(DraGunRoomPlaceable placeable)
        {
            yield return null;
            if (placeable == null) yield break;
            RoomHandler room = placeable.m_room;
            while (room == null && placeable != null)
            {
                yield return null;
                room = placeable.m_room;
            }
            if (placeable == null) yield break;
            List<DraGunController> controllers = room.GetComponentsAbsoluteInRoom<DraGunController>();
            // Native Update already rebinds a missing controller. Start must still
            // initialize the bridge/bounds when the authoritative boss has not arrived.
            placeable.m_dragunController = controllers.Count == 0 ? null : controllers[0];
            placeable.m_deathBridge = placeable.GetComponentInChildren<MovingPlatform>();
            placeable.FindPitBounds();
        }

        private BossAssembly GetBossAssembly(RoomHandler room)
        {
            if (!sessionStarted || room == null || room.area == null
                || room.area.PrototypeRoomCategory != PrototypeDungeonRoom.RoomCategory.BOSS
                || room.area.PrototypeRoomBossSubcategory == PrototypeDungeonRoom.RoomBossSubCategory.MINI_BOSS) return null;
            if (room.GetRoomName() == "ManfredsRivalRoom01") return null;
            int key = NetworkRoomKey(room.area.basePosition);
            BossAssembly gate;
            if (bossAssemblies.TryGetValue(key, out gate) && gate.bound) return gate;
            RoomHandler approach = null;
            foreach (RoomHandler candidate in room.connectedRooms)
                if (candidate.area.PrototypeRoomCategory != PrototypeDungeonRoom.RoomCategory.EXIT
                    && (approach == null || candidate.distanceFromEntrance < approach.distanceFromEntrance))
                    approach = candidate;
            if (approach == null) return null;
            RuntimeExitDefinition exit = room.GetExitDefinitionForConnectedRoom(approach);
            if (exit == null) return null;
            if (gate == null) gate = new BossAssembly();
            gate.key = key; gate.room = room; gate.door = exit.linkedDoor;
            gate.bound = true;
            bool downstream = exit.downstreamRoom == room;
            Vector2 meeting = (downstream ? exit.GetUpstreamNearDoorPosition() : exit.GetDownstreamNearDoorPosition()).ToCenterVector2();
            gate.inside = (downstream ? exit.GetDownstreamNearDoorPosition() : exit.GetUpstreamNearDoorPosition()).ToCenterVector2();
            Vector2 direction = (gate.inside - meeting).normalized;
            if (direction.sqrMagnitude < 0.5f) direction = (room.area.UnitCenter - meeting).normalized;
            if (gate.sequence == 0) gate.meeting = meeting - direction;
            gate.inside += direction * 2f;
            bossAssemblies[key] = gate;
            return gate;
        }

        // DoSeal(sourceRoom) seals only the part facing sourceRoom: this door, its subsidiaryDoor
        // or its subsidiaryBlocker (decompiled/DungeonDoorController.cs DoSeal), and only that
        // part records isSealed. Every SealInternal/Seal call appends OnSealAnimationEvent to the
        // seal animators again. Testing the main door alone re-sealed a subsidiary-side boss
        // door every frame (MeduziRoom01, 2026-10-28): the handler list grew ~100/s, each Combine
        // cloned it (host GC every 0.5-2 s), and its seal event finally overflowed the stack.
        private static bool BossGateDoorSealed(DungeonDoorController door)
        {
            return door.IsSealed
                || door.subsidiaryDoor != null && door.subsidiaryDoor.IsSealed
                || door.subsidiaryBlocker != null && door.subsidiaryBlocker.isSealed;
        }

        private bool BossAssemblyHolding(RoomHandler room)
        {
            BossAssembly gate = GetBossAssembly(room);
            return gate != null && gate.phase < 2;
        }

        private bool IsBossIntroPending(RoomHandler room)
        {
            BossAssembly gate;
            return room != null && room.area != null
                && bossAssemblies.TryGetValue(NetworkRoomKey(room.area.basePosition), out gate) && gate.introPending;
        }

        private bool BossAssemblyOwnsArrival(RoomHandler room)
        {
            BossAssembly gate;
            return room != null && room.area != null
                && bossAssemblies.TryGetValue(NetworkRoomKey(room.area.basePosition), out gate)
                && gate.token != 0;
        }

        public static bool BossRoomEntryPrefix(RoomHandler __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.applyingBossBoarding) return true;
            BossAssembly gate = plugin.GetBossAssembly(__instance);
            // WarpToPoint only changes the body position. PlayerEnter arrives
            // on a later native update and must initialize visibility and AI.
            return gate == null || gate.phase == 2 || (gate.phase == 1 && gate.token != 0
                && gate.localToken == gate.token && plugin.localBossBoardingKey == gate.key);
        }

        public static bool BossAssemblyIntroPrefix(Component __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            // Clients read native intro metadata but never execute its gameplay/camera
            // lifecycle. Room-owned intros are not beneath a quarantined replica actor.
            if (plugin.IsClient) return false;
            BossAssembly gate = plugin.GetBossAssembly(BossIntroRoom(__instance));
            return gate == null || (gate.phase == 2 && !gate.introPending);
        }

        private static RoomHandler BossIntroRoom(Component intro)
        {
            if (intro == null) return null;
            AIActor actor = intro.GetComponent<AIActor>();
            if (actor != null) return actor.ParentRoom;
            GenericIntroDoer generic = intro as GenericIntroDoer;
            return generic != null ? generic.m_room : null;
        }

        public static bool HelicopterSeekTargetUpdatePrefix(HelicopterSeekTargetBehavior __instance,
            ref BehaviorResult __result, AIActor ___m_aiActor)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient
                || __instance == null || ___m_aiActor == null || ___m_aiActor.ParentRoom == null
                || ___m_aiActor.specRigidbody == null)
                return true;
            RoomHandler bossRoom = ___m_aiActor.ParentRoom;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return true;

            bool anyRemoteInRoom = false;
            float maxTargetY = 0f;
            foreach (KeyValuePair<int, Peer> kv in plugin.remotePlayers)
            {
                Peer peer = kv.Value;
                if (peer == null || !peer.hasPos || peer.floor != plugin.hostFloorCounter
                    || plugin.IsCoopDown(kv.Key)) continue;
                Vector2 remotePos = peer.netPos;
                if (gm.Dungeon.data.GetAbsoluteRoomFromPosition(remotePos.ToIntVector2(VectorConversions.Floor)) != bossRoom)
                    continue;
                PlayerVitals vitals;
                if (plugin.playerVitals.TryGetValue(kv.Key, out vitals) && vitals != null)
                    remotePos += vitals.hitboxOffset;
                anyRemoteInRoom = true;
                maxTargetY = Mathf.Max(maxTargetY, remotePos.y);
            }
            if (!anyRemoteInRoom) return true;

            for (int i = 0; i < gm.AllPlayers.Length; i++)
            {
                PlayerController p = gm.AllPlayers[i];
                if (p != null && p.healthHaver != null && p.healthHaver.IsAlive && !p.IsGhost
                    && p.CurrentRoom == bossRoom && p.specRigidbody != null)
                {
                    maxTargetY = Mathf.Max(maxTargetY, p.specRigidbody.UnitCenter.y);
                }
            }

            float dt = __instance.m_deltaTime;
            float timer = __instance.m_timer + dt;
            __instance.m_timer = timer;

            Vector2 unitBottomLeft = bossRoom.area.UnitBottomLeft;
            float localOffsetY = Mathf.Max(0f, maxTargetY - unitBottomLeft.y);
            float px = __instance.period.x > 0.0001f ? Mathf.PingPong(timer, __instance.period.x) / __instance.period.x : 0f;
            float py = __instance.period.y > 0.0001f ? Mathf.PingPong(timer, __instance.period.y) / __instance.period.y : 0f;
            Vector2 desired = unitBottomLeft + new Vector2(
                Mathf.SmoothStep(__instance.minPoint.x, __instance.maxPoint.x, px),
                Mathf.SmoothStep(__instance.minPoint.y, __instance.maxPoint.y, py) + localOffsetY);
            Vector2 delta = desired - ___m_aiActor.specRigidbody.UnitCenter;
            Vector2 vel = Vector2.zero;
            if (dt > 0f && BraveTime.DeltaTime > 0f && delta.magnitude > 0f)
            {
                vel = delta / BraveTime.DeltaTime;
                if (__instance.MaxSpeed >= 0f && vel.magnitude > __instance.MaxSpeed)
                    vel = __instance.MaxSpeed * vel.normalized;
            }
            __instance.m_isMoving = true;
            ___m_aiActor.OverridePathVelocity = vel;
            __result = BehaviorResult.Continue;
            return false;
        }

        public static void HostSpecificIntroEndPostfix(ref bool ___m_isFinished)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient) return;
            ___m_isFinished = true;
        }

        private int heliWalkInPendingId;
        private int heliWalkInPendingFrames;

        public static void HostHelicopterIntroEndPostfix(SpecificIntroDoer ___m_specificIntroDoer)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient) return;
            HelicopterIntroDoer intro = ___m_specificIntroDoer as HelicopterIntroDoer;
            if (intro != null) intro.m_isFinished = true;
        }

        public static bool BossAssemblyBehaviorPrefix(AIActor ___m_aiActor)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient) return true;
            if (___m_aiActor == null || ___m_aiActor.healthHaver == null || !___m_aiActor.healthHaver.IsBoss)
                return true;
            if (plugin.BossAssemblyHolding(___m_aiActor.ParentRoom)) return false;
            // #20261129-1 + sibling multi-phase bosses: Keep phase-2/phase-3 boss AI paused until its
            // SpecificIntroDoer finishes its intro animation (only multi-phase/mid-fight bosses whose
            // intro starts after BossAssembly has already released).
            MetalGearRatIntroDoer ratIntro = ___m_aiActor.GetComponent<MetalGearRatIntroDoer>();
            if (ratIntro != null && !ratIntro.IsIntroFinished) return false;
            AdvancedDraGunIntroDoer advDragunIntro = ___m_aiActor.GetComponent<AdvancedDraGunIntroDoer>();
            if (advDragunIntro != null && !advDragunIntro.IsIntroFinished) return false;
            MegalichIntroDoer megalichIntro = ___m_aiActor.GetComponent<MegalichIntroDoer>();
            if (megalichIntro != null && !megalichIntro.IsIntroFinished) return false;
            InfinilichIntroDoer infinilichIntro = ___m_aiActor.GetComponent<InfinilichIntroDoer>();
            if (infinilichIntro != null && !infinilichIntro.IsIntroFinished) return false;
            HelicopterIntroDoer heliIntro = ___m_aiActor.GetComponent<HelicopterIntroDoer>();
            if (heliIntro != null && !heliIntro.IsIntroFinished)
            {
                // #9: If a client already engaged/damaged Agunim on R&G Dept (4.5 floor)
                // before the host walked in, do not keep the boss frozen indefinitely.
                if (___m_aiActor.healthHaver.GetCurrentHealth() < ___m_aiActor.healthHaver.GetMaxHealth())
                {
                    plugin.BindDifficultyBossOnFirstActive(___m_aiActor);
                    return true;
                }
                GenericIntroDoer genIntro = ___m_aiActor.GetComponent<GenericIntroDoer>();
                int actorId = ___m_aiActor.GetInstanceID();
                if (genIntro != null && genIntro.m_hasTriggeredWalkIn && !genIntro.m_isRunning
                    && plugin.hostTriggeredBossIntros.Contains(actorId))
                {
                    // Native FrameDelayedTriggerSequence has exactly 2 yields before starting
                    // (decompiled/GenericIntroDoer.cs:633-637). Hold 3 updates to cover their
                    // startup ordering, then release on update 4 if m_isRunning never started
                    // or ended without EndSequence firing.
                    if (plugin.heliWalkInPendingId != actorId)
                    {
                        plugin.heliWalkInPendingId = actorId;
                        plugin.heliWalkInPendingFrames = 0;
                    }
                    if (plugin.heliWalkInPendingFrames < 4) plugin.heliWalkInPendingFrames++;
                    if (plugin.heliWalkInPendingFrames >= 4)
                        plugin.BindDifficultyBossOnFirstActive(___m_aiActor);
                    return plugin.heliWalkInPendingFrames >= 4;
                }
                if (plugin.heliWalkInPendingId == actorId)
                {
                    plugin.heliWalkInPendingId = 0;
                    plugin.heliWalkInPendingFrames = 0;
                }
                return false;
            }
            plugin.BindDifficultyBossOnFirstActive(___m_aiActor);
            return true;
        }

        public static bool DemonWallUpdatePrefix(DemonWallController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return true;
            // #21: Frozen client replicas must never run DemonWallController.Update
            // (which locks camera and computes local m_cachedCameraMinY).
            if (plugin.IsClient) return false;
            // On host, do not transition into LockCamera while BossAssembly still holds the room.
            if (__instance.aiActor != null && plugin.BossAssemblyHolding(__instance.aiActor.ParentRoom))
                return false;
            return true;
        }

        public static bool DemonWallPlayerEnteredPrefix(DemonWallController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            // #21: Never install DemonWallController.PlayerMovementRestrictor on client replicas.
            return !plugin.IsClient;
        }

        public static bool BossAssemblyDamagePrefix(HealthHaver __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.sessionStarted || !__instance.IsBoss || __instance.aiActor == null
                || !plugin.BossAssemblyHolding(__instance.aiActor.ParentRoom);
        }

        public static bool BossAssemblyDoorPrefix(DungeonDoorController __instance, System.Reflection.MethodBase __originalMethod = null)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return true;
            bool proximity = __originalMethod != null && __originalMethod.Name == "Update"
                && (__instance.Mode == DungeonDoorController.DungeonDoorMode.BOSS_DOOR_ONLY_UNSEALS
                    || __instance.Mode == DungeonDoorController.DungeonDoorMode.FINAL_BOSS_DOOR);
            foreach (BossAssembly gate in plugin.bossAssemblies.Values)
                if (gate.bound && gate.door == __instance)
                {
                    if (gate.phase < 2) return false;
                    if (proximity && plugin.ClientBossDoorProximityHeld(gate)) return false;
                }
            return true;
        }

        private bool ClientBossDoorProximityHeld(BossAssembly gate)
        {
            if (!IsClient || gate.phase != 2 || gate.room == null) return false;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.PrimaryPlayer == null || gm.PrimaryPlayer.CurrentRoom != gate.room) return false;
            // Frozen replicas leave the native enemy list empty, so native proximity
            // alone cannot decide that our encounter cleared. Never seize an outside
            // player's door or block the explicit authoritative DoUnseal path.
            NetworkRoom state;
            return !networkRooms.TryGetValue(gate.key, out state) || (state.flags & 1) != 0 || state.enemies > 0;
        }

        private bool EvaluateBossAssembly(BossAssembly gate)
        {
            int present = 0, required = 0;
            byte mask = 0;
            float now = Time.unscaledTime;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (!CoopSlotConnected(slot) || IsCoopDown(slot))
                {
                    gate.SetPositionDeadline(slot, 0f);
                    continue;
                }
                Vector2 point;
                bool hasPosition = TryCoopPosition(slot, out point);
                if (hasPosition) gate.SetPositionDeadline(slot, 0f);
                else
                {
                    float deadline = gate.PositionDeadline(slot);
                    if (deadline == 0f)
                    {
                        deadline = now + BossAssemblyPositionGrace;
                        gate.SetPositionDeadline(slot, deadline);
                    }
                    if (now >= deadline) continue;
                }
                required++; mask |= (byte)(1 << slot);
                if (hasPosition && (point - gate.meeting).sqrMagnitude <= ExitGateRadius * ExitGateRadius) present++;
            }
            gate.present = (byte)present; gate.required = (byte)required;
            if (required == 0 || present != required) return false;
            gate.mask = mask;
            return true;
        }

        private bool PrepareBossLanding(BossAssembly gate)
        {
            DungeonData data = GameManager.Instance.Dungeon.data;
            List<Vector2> cells = new List<Vector2>();
            for (int x = gate.room.area.basePosition.x; x < gate.room.area.basePosition.x + gate.room.area.dimensions.x - 1; x++)
                for (int y = gate.room.area.basePosition.y; y < gate.room.area.basePosition.y + gate.room.area.dimensions.y - 1; y++)
                {
                    bool valid = true;
                    for (int dx = 0; dx < 2; dx++)
                        for (int dy = 0; dy < 2; dy++)
                        {
                            int cx = x + dx, cy = y + dy;
                            if (!data.CheckInBoundsAndValid(cx, cy) || data[cx, cy].type != CellType.FLOOR
                                || data[cx, cy].isOccupied || data[cx, cy].containsTrap
                                || data.GetAbsoluteRoomFromPosition(new IntVector2(cx, cy)) != gate.room) valid = false;
                        }
                    if (valid) cells.Add(new Vector2(x + 0.5f, y + 0.5f));
                }
            cells.Sort(delegate(Vector2 a, Vector2 b) { return (a - gate.inside).sqrMagnitude.CompareTo((b - gate.inside).sqrMagnitude); });
            List<Vector2> chosen = new List<Vector2>();
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if ((gate.mask & (1 << slot)) == 0) continue;
                bool found = false;
                foreach (Vector2 cell in cells)
                {
                    bool separate = true;
                    foreach (Vector2 other in chosen) if ((cell - other).sqrMagnitude < 2.25f) separate = false;
                    if (!separate) continue;
                    gate.landing[slot] = cell; chosen.Add(cell); found = true;
                    gate.identities[slot] = ParticipantForSlot(slot);
                    break;
                }
                if (!found || gate.identities[slot] == Guid.Empty) return false;
            }
            return true;
        }

        private byte[] BuildBossAssemblyPacket(BossAssembly gate)
        {
            byte[] packet = new byte[BossAssemblyPacketSize];
            WriteBossAssemblyWire(packet, 0, Magic);
            packet[4] = MsgBossAssembly; packet[5] = gate.phase; packet[6] = gate.present; packet[7] = ProtocolRevision;
            WriteBossAssemblyWire(packet, 8, gate.key);
            WriteBossAssemblyWire(packet, 12, ++bossAssemblySequence);
            WriteBossAssemblyWire(packet, 16, gate.token);
            WriteBossAssemblyWire(packet, 20, gate.meeting.x);
            WriteBossAssemblyWire(packet, 24, gate.meeting.y);
            packet[28] = gate.required; packet[29] = gate.mask; packet[30] = gate.acknowledgements;
            packet[31] = gate.encounterCleared ? BossAssembly.FlagCleared : (byte)0;
            for (int slot = 0; slot < 4; slot++)
            {
                WriteBossAssemblyWire(packet, 32 + slot * 8, gate.landing[slot].x);
                WriteBossAssemblyWire(packet, 36 + slot * 8, gate.landing[slot].y);
                Array.Copy(gate.identities[slot].ToByteArray(), 0, packet, 64 + slot * 16, 16);
            }
            return packet;
        }

        private void HandleBossAssembly(byte[] packet)
        {
            int key = BitConverter.ToInt32(packet, 8);
            uint sequence = BitConverter.ToUInt32(packet, 12);
            uint token = BitConverter.ToUInt32(packet, 16);
            byte phase = packet[5], mask = packet[29];
            if (key <= 0 || sequence == 0 || phase > 2 || packet[6] > packet[28] || packet[28] > 4
                || (mask & ~15) != 0 || (packet[30] & ~mask) != 0 || (packet[31] & ~BossAssembly.FlagCleared) != 0
                || (phase > 0 && (token == 0 || mask == 0)) || (phase == 0 && token != 0)) return;
            Vector2 meeting = new Vector2(BitConverter.ToSingle(packet, 20), BitConverter.ToSingle(packet, 24));
            Vector2[] landing = new Vector2[4];
            Guid[] identities = new Guid[4];
            if (!IsFinite(meeting.x) || !IsFinite(meeting.y)) return;
            for (int slot = 0; slot < 4; slot++)
            {
                landing[slot] = new Vector2(BitConverter.ToSingle(packet, 32 + slot * 8), BitConverter.ToSingle(packet, 36 + slot * 8));
                identities[slot] = ReadParticipantId(packet, 64 + slot * 16);
                if (!IsFinite(landing[slot].x) || !IsFinite(landing[slot].y)
                    || (phase > 0 && (mask & (1 << slot)) != 0 && identities[slot] == Guid.Empty)) return;
            }
            BossAssembly gate;
            if (!bossAssemblies.TryGetValue(key, out gate))
            {
                gate = new BossAssembly(); gate.key = key;
                bossAssemblies[key] = gate;
            }
            if (unchecked((int)(sequence - gate.sequence)) <= 0 || phase < gate.phase
                || (gate.token != 0 && gate.token != token)) return;
            gate.sequence = sequence; gate.token = token; gate.phase = phase;
            gate.meeting = meeting; gate.present = packet[6]; gate.required = packet[28];
            gate.mask = mask; gate.acknowledgements = packet[30];
            gate.encounterCleared = phase == 2 && (packet[31] & BossAssembly.FlagCleared) != 0;
            for (int slot = 0; slot < 4; slot++) { gate.landing[slot] = landing[slot]; gate.identities[slot] = identities[slot]; }
            if (phase == 2) ReleaseBossBoarding(gate);
        }

        private bool BossArrivalMatches(BossAssembly gate, int slot)
        {
            GameManager gm = GameManager.Instance;
            if (slot == (IsClient ? mySlot : 0))
                return gm.PrimaryPlayer.CurrentRoom == gate.room
                    && ((Vector2)gm.PrimaryPlayer.transform.position - gate.landing[slot]).sqrMagnitude <= 0.5625f;
            Peer peer;
            return remotePlayers.TryGetValue(slot, out peer) && peer.hasPos && peer.floor == hostFloorCounter
                && Time.unscaledTime - peer.lastPacketTime <= 1.5f
                && ((Vector2)peer.netPos - gate.landing[slot]).sqrMagnitude <= 0.5625f;
        }

        private void ApplyBossBoarding(BossAssembly gate)
        {
            if (gate.phase == 2) ReleaseBossBoarding(gate);
            int slot = IsClient ? mySlot : 0;
            if (gate.token == 0 || (gate.mask & (1 << slot)) == 0 || gate.identities[slot] != participantId
                || gate.room == null || localDowned || ClientRecoveryBlocked || !LocalVitalsReady()) return;
            if (gate.localToken != gate.token)
            {
                if (gate.phase == 2 && localBossBoardingKey != 0) return;
                bool cleared = IsClient
                    ? gate.encounterCleared
                    : (!gate.introPending && !gate.room.IsSealed
                        && !gate.room.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear));
                if (gate.phase == 2 && cleared)
                {
                    gate.localToken = gate.token;
                    return;
                }
                Vector2 landing = gate.landing[slot];
                DungeonData data = GameManager.Instance.Dungeon.data;
                IntVector2 cell = landing.ToIntVector2(VectorConversions.Floor);
                if (!data.CheckInBoundsAndValid(cell) || data[cell].type != CellType.FLOOR
                    || data.GetAbsoluteRoomFromPosition(cell) != gate.room) return;
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                if (gate.phase == 1)
                {
                    localBossBoardingKey = gate.key;
                    player.SetInputOverride("etgm-boss-assembly");
                }
                applyingBossBoarding = true;
                try { player.WarpToPoint(landing, false, true); }
                finally { applyingBossBoarding = false; }
                player.specRigidbody.Velocity = Vector2.zero;
                // 入场镜头必须从 boss 房内开始。`WarpToPoint` 只动玩家，镜头仍在门外；
                // 原生入场紧接着 `StopTrackingPlayer` 并冻结当前镜头位置，于是客机会把整段
                // 入场固定在走廊（run32 逐秒截图：同一墙钟时刻 A 在 boss 房、B 仍在走廊）。
                // 这里把镜头本体搬到落点，随后原生/复制入场都在房内接管。
                CameraController camera = GameManager.Instance.MainCameraController;
                if (camera != null)
                {
                    // CameraController 的 Rig transform 不是实际渲染相机；只改它会看到玩家已经在
                    // boss 房、画面却仍停在走廊（run32/33 逐秒截图）。同时写 OverridePosition 和
                    // Camera 子物体的 transform，原生入场随后的 SetManualControl 才不会把走廊
                    // 位置当成演出起点。
                    Vector3 at = camera.transform.position;
                    camera.OverridePosition = new Vector3(landing.x, landing.y, at.z);
                    if (camera.Camera != null)
                    {
                        Vector3 cam = camera.Camera.transform.position;
                        camera.Camera.transform.position = new Vector3(landing.x, landing.y, cam.z);
                    }
                    camera.transform.position = new Vector3(landing.x, landing.y, at.z);
                }
                gate.localToken = gate.token;
                bossBoardingsApplied++;
            }
            if (gate.phase == 2) return;
            if (!BossArrivalMatches(gate, slot)) return;
            if (!IsClient) { gate.acknowledgements |= 1; return; }
            if (Time.unscaledTime < gate.nextAck) return;
            gate.nextAck = Time.unscaledTime + 0.2f;
            byte[] ack = BuildPickupControl(MsgBossAssemblyAck, gate.key);
            WriteBossAssemblyWire(ack, 12, gate.token);
            SendWorldPacket(ack, manualPeer);
        }

        private void ReleaseBossBoarding(BossAssembly gate)
        {
            if (gate != null && gate.phase == 2 && gate.door != null && gate.room != null
                && IsFinalBossDoorAlreadyOpened(gate.door))
                UnsealFinalBossDoorColliders(gate.door, gate.room);
            if (localBossBoardingKey == gate.key)
            {
                localBossBoardingKey = 0;
                if (GameManager.HasInstance && GameManager.Instance.PrimaryPlayer != null)
                    GameManager.Instance.PrimaryPlayer.ClearInputOverride("etgm-boss-assembly");
            }
        }

        private bool BossBoardingSlotEligible(BossAssembly gate, int slot)
        {
            if ((gate.mask & (1 << slot)) == 0 || IsCoopDown(slot)) return false;
            if (slot == 0) return gate.identities[0] == participantId && !localDowned && LocalVitalsReady();
            foreach (Peer peer in peers.Values)
                if (peer.assignedSlot == slot && peer.participantId == gate.identities[slot]
                    && peer.lastRx < PeerTimeout && !peer.recoveryRequired && !peer.hostResumeRequired
                    && !peer.transportRecoveryPending) return true;
            return false;
        }

        private void HandleBossAssemblyAck(byte[] packet, PeerHandle source)
        {
            Peer peer; BossAssembly gate;
            if (!peers.TryGetValue(source, out peer) || peer.assignedSlot <= 0
                || !bossAssemblies.TryGetValue(BitConverter.ToInt32(packet, 8), out gate) || gate.phase != 1
                || gate.token != BitConverter.ToUInt32(packet, 12)) return;
            int slot = peer.assignedSlot;
            if (gate.identities[slot] == peer.participantId && BossBoardingSlotEligible(gate, slot) && BossArrivalMatches(gate, slot))
                gate.acknowledgements |= (byte)(1 << slot);
        }

        private static Component FindAssembledBossIntro(RoomHandler room)
        {
            List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            // Reveal every trigger-zone actor before waiting for native Update,
            // which binds the twin animators and shadows. Either sibling may be first.
            bool twinsReady = true;
            if (enemies != null) foreach (AIActor actor in enemies)
            {
                if (actor == null || actor.healthHaver == null || !actor.healthHaver.IsBoss) continue;
                GenericIntroDoer generic = actor.GetComponent<GenericIntroDoer>();
                if (actor.gameObject.activeInHierarchy && generic != null && generic.enabled
                    && generic.triggerType == GenericIntroDoer.TriggerType.BossTriggerZone)
                {
                    ObjectVisibilityManager visibility = actor.GetComponent<ObjectVisibilityManager>();
                    if (visibility != null) visibility.ChangeToVisibility(RoomHandler.VisibilityStatus.CURRENT);
                }
                BulletBrosIntroDoer twins = actor.GetComponent<BulletBrosIntroDoer>();
                if (twins != null && (!twins.enabled || !twins.gameObject.activeInHierarchy
                    || !twins.m_initialized))
                    twinsReady = false;
            }
            if (!twinsReady) return null;
            Component intro = null;
            if (enemies != null) foreach (AIActor actor in enemies)
            {
                if (actor == null || actor.healthHaver == null || !actor.healthHaver.IsBoss
                    || !actor.gameObject.activeInHierarchy) continue;
                GenericIntroDoer generic = actor.GetComponent<GenericIntroDoer>();
                if (!actor.enabled || (actor.HasShadow && actor.ShadowObject == null)) continue;
                intro = actor.GetComponent<GatlingGullIntroDoer>();
                if (intro == null && generic != null && generic.enabled) intro = generic;
                if (intro != null) break;
            }
            if (intro != null) return intro;
            // Four Pillars uses a room-owned intro, not an intro on each boss actor.
            foreach (GenericIntroDoer generic in room.GetComponentsAbsoluteInRoom<GenericIntroDoer>())
            {
                if (generic == null || !generic.enabled || !generic.gameObject.activeInHierarchy
                    || generic.GetComponent<AIActor>() != null || BossIntroRoom(generic) != room) continue;
                if (intro != null) return null;
                intro = generic;
            }
            return intro;
        }

        private void StartAssembledBossIntro(BossAssembly gate)
        {
            if (GameManager.Instance.PreventPausing) return;
            Component intro = FindAssembledBossIntro(gate.room);
            if (intro == null) return;
            gate.selectedIntro = intro;
            gate.introPending = false;
            if (gate.phase == 1) CommitBossBoarding(gate);
            GenericIntroDoer zoneIntro = intro as GenericIntroDoer;
            if (zoneIntro != null)
            {
                zoneIntro.SkipWalkIn();
                zoneIntro.TriggerSequence(GameManager.Instance.PrimaryPlayer);
            }
            else ((GatlingGullIntroDoer)intro).TriggerSequence(GameManager.Instance.PrimaryPlayer);
            if (zoneIntro != null && zoneIntro.triggerType == GenericIntroDoer.TriggerType.BossTriggerZone
                && gate.room.bossTriggerZones != null)
                foreach (BossTriggerZone zone in gate.room.bossTriggerZones)
                    if (zone != null && zone.ParentRoom == gate.room) zone.HasTriggered = true;
            bossAssemblyIntrosStarted++;
            LogBoth("Boss assembly committed: " + gate.room.GetRoomName() + " token=" + gate.token
                + " intro=" + intro.name + " actor=" + (intro.GetComponent<AIActor>() != null));
        }

        private void CommitBossBoarding(BossAssembly gate)
        {
            gate.phase = 2;
            gate.encounterSeenActive = false;
            gate.encounterCleared = false;
            ReleaseBossBoarding(gate);
            BroadcastWorldPacket(BuildBossAssemblyPacket(gate));
        }

        private void TickBossBoardingCommit(BossAssembly gate, bool canStartIntro)
        {
            if (gate.phase != 1) return;
            bool timedOut = Time.unscaledTime >= gate.boardingDeadline;
            if (canStartIntro)
            {
                byte required = 0;
                for (int slot = 0; slot <= MaxPeers; slot++)
                    if (BossBoardingSlotEligible(gate, slot)) required |= (byte)(1 << slot);
                if (timedOut || (gate.acknowledgements & required) == required) StartAssembledBossIntro(gate);
            }
            if (!timedOut || gate.phase != 1) return;
            gate.introPending = true;
            CommitBossBoarding(gate);
        }

        private bool BossAssemblyHasLivingArrival(BossAssembly gate)
        {
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (gate.phase == 1 ? !BossBoardingSlotEligible(gate, slot) : IsCoopDown(slot)) continue;
                if (slot == 0)
                {
                    if (GameManager.Instance.PrimaryPlayer.CurrentRoom == gate.room) return true;
                }
                else
                {
                    Vector2 point;
                    if (TryCoopPosition(slot, out point) && point.GetAbsoluteRoom() == gate.room) return true;
                }
            }
            return false;
        }

        private static GenericIntroDoer FindRoomBossPresentationIntro(RoomHandler room)
        {
            if (room == null) return null;
            GenericIntroDoer selected = null;
            foreach (GenericIntroDoer intro in room.GetComponentsAbsoluteInRoom<GenericIntroDoer>())
            {
                // Presentation metadata is safe to read even when native client behaviour is disabled.
                if (intro == null || intro.GetComponent<AIActor>() != null || BossIntroRoom(intro) != room) continue;
                if (selected != null) return null;
                selected = intro;
            }
            return selected;
        }

        private static GenericIntroDoer BossStateIntro(AIActor actor, BossAssembly gate)
        {
            GenericIntroDoer direct = actor.GetComponent<GenericIntroDoer>();
            if (direct != null) return direct;
            if (gate == null || gate.phase != 2 || gate.room != actor.ParentRoom) return null;
            GenericIntroDoer selected = gate.selectedIntro as GenericIntroDoer;
            return selected != null && selected.GetComponent<AIActor>() == null
                && BossIntroRoom(selected) == actor.ParentRoom ? selected : null;
        }

        private void TickBossAssemblies(float dt)
        {
            if (!sessionStarted || settlementPending || settlementFinalized) return;
            if (IsClient && mySlot <= 0) return;
            if (!CanCreateEnemyDummies())
            {
                if (!IsClient)
                    foreach (BossAssembly gate in bossAssemblies.Values) TickBossBoardingCommit(gate, false);
                return;
            }
            GameManager gm = GameManager.Instance;
            foreach (RoomHandler room in gm.Dungeon.data.rooms)
            {
                GetBossAssembly(room);
            }
            bossAssemblyTimer -= dt;
            bool publish = bossAssemblyTimer <= 0f;
            if (publish) bossAssemblyTimer = 0.25f;
            scratchBossAssemblySnapshot.Clear();
            foreach (BossAssembly assembly in bossAssemblies.Values) scratchBossAssemblySnapshot.Add(assembly);
            foreach (BossAssembly gate in scratchBossAssemblySnapshot)
            {
                if (gate.room == null || !gate.bound) continue;
                if (gate.phase < 2 && IsFinalBossDoorAlreadyOpened(gate.door)) gate.phase = 2;
                if (gate.phase < 2 && gate.door != null && gate.door.gameObject.activeInHierarchy
                    && !BossGateDoorSealed(gate.door)) gate.door.DoSeal(gate.room);
                if (gate.phase == 0)
                {
                    if (gm.PrimaryPlayer != null && gm.PrimaryPlayer.CurrentRoom == gate.room && !applyingBossBoarding)
                    {
                        applyingBossBoarding = true;
                        try { gm.PrimaryPlayer.WarpToPoint(gate.meeting, false, true); }
                        finally { applyingBossBoarding = false; }
                    }
                    if (!IsClient && !gm.IsPaused && EvaluateBossAssembly(gate) && PrepareBossLanding(gate))
                    {
                        gate.phase = 1; gate.token = ++nextBossBoardingToken;
                        gate.boardingDeadline = Time.unscaledTime + BossBoardingTimeout;
                        BroadcastWorldPacket(BuildBossAssemblyPacket(gate));
                    }
                }
                if (gate.phase > 0)
                {
                    // One line per boarding token: without it, a client that never warped and a client
                    // that warped but never acknowledged read identically in the logs (2026-10-18 run).
                    long boardingsBefore = bossBoardingsApplied;
                    ApplyBossBoarding(gate);
                    PlayerController boarded = gm.PrimaryPlayer;
                    if (bossBoardingsApplied != boardingsBefore && boarded != null)
                        LogBoth("Boss boarding: room=" + gate.room.GetRoomName() + " slot="
                            + (IsClient ? mySlot : 0) + " token=" + gate.token + " phase=" + gate.phase
                            + " at=" + boarded.transform.position.x.ToString("F2")
                            + "," + boarded.transform.position.y.ToString("F2"));
                }
                if (!IsClient && (gate.phase == 1 || gate.introPending))
                {
                    bool canStartIntro = !gm.IsPaused && gm.PrimaryPlayer != null && BossAssemblyHasLivingArrival(gate);
                    if (gate.introPending && canStartIntro)
                        StartAssembledBossIntro(gate);
                    TickBossBoardingCommit(gate, canStartIntro);
                }
                if (!IsClient && gate.phase == 2 && !gate.introPending)
                {
                    bool active = gate.room.IsSealed || gate.room.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear);
                    if (active)
                    {
                        gate.encounterSeenActive = true;
                        if (gate.encounterCleared)
                        {
                            gate.encounterCleared = false;
                            BroadcastWorldPacket(BuildBossAssemblyPacket(gate));
                        }
                    }
                    else if (gate.encounterSeenActive && !gate.encounterCleared)
                    {
                        gate.encounterCleared = true;
                        BroadcastWorldPacket(BuildBossAssemblyPacket(gate));
                    }
                }
                if (!IsClient && publish) BroadcastWorldPacket(BuildBossAssemblyPacket(gate));
            }
        }

        private void DrawBossAssemblyHint()
        {
            if (!sessionStarted) return;
            foreach (BossAssembly gate in bossAssemblies.Values)
                if (gate.phase < 2 && gate.required > 0)
                    DrawAssemblyHint(gate.meeting, "\u9996\u9886\u5f85\u5168\u5458\u5c31\u4f4d "
                        + gate.present + "/" + gate.required);
        }

        private void ClearBossAssemblies()
        {
            // Quit destroys the native camera/physics singletons before this plugin. Do not
            // start door coroutines (or recreate GameManager) while only discarding the ledger.
            GameManager gm = !applicationQuitting && GameManager.HasInstance ? GameManager.Instance : null;
            if (gm != null && gm.PrimaryPlayer != null) gm.PrimaryPlayer.ClearInputOverride("etgm-boss-assembly");
            foreach (BossAssembly gate in bossAssemblies.Values)
                if (gate.phase < 2 && gate.door != null && gate.room != null && !gate.room.IsSealed
                    && gm != null && !gm.IsLoadingLevel && !Dungeon.IsGenerating)
                {
                    gate.phase = 2;
                    gate.door.DoUnseal(gate.room);
                }
            ClearDifficultyBossBindings();
            bossAssemblies.Clear();
            bossAssemblySequence = nextBossBoardingToken = 0;
            bossAssemblyTimer = 0f;
            localBossBoardingKey = 0;
            heliWalkInPendingId = 0;
            heliWalkInPendingFrames = 0;
        }
    }
}
