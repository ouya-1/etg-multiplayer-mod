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
        private static readonly FieldInfo RatBossRoomField = AccessTools.Field(typeof(ResourcefulRatBossRoomController), "m_ratRoom");
        private static readonly MethodInfo RatBossRoomPitfallMethod = AccessTools.Method(typeof(ResourcefulRatBossRoomController), "PitfallIntoMetalGearRatRoom");
        private static readonly MethodInfo RatBossRoomResetMethod = AccessTools.Method(typeof(ResourcefulRatBossRoomController), "OnDarkSoulsReset");
        private static readonly MethodInfo RatBossRoomSpecialSealMethod = AccessTools.Method(typeof(ResourcefulRatBossRoomController), "SpecialSealRoom");

        private sealed class RatBossRoomsState
        {
            public int ratBossRoomKey;
            public byte ratBossRoomFlags;
            public uint ratBossRoomSequence;
            public float ratBossRoomPublishTimer;
            public uint clientRatBossRoomReceivedSequence;
            public uint clientRatBossRoomAppliedSequence;
            public bool clientRatGrateOpenedApplied;
            public bool clientRatPitfallsApplied;
            public bool clientRatPhaseTwoWarped;
            public ResourcefulRatController hostRatControllerCache;
            public float hostRatControllerLookupAt;
            public readonly List<RatBossRoomFrame> hostRatMouseTraps = new List<RatBossRoomFrame>();
            public readonly List<BasicTrapController> hostRatMouseTrapInstances = new List<BasicTrapController>();
            public readonly Queue<uint> clientRatMouseTrapOrder = new Queue<uint>();
            public bool hostRatPhaseTwoRemoteTriggered;
            public bool hostRatRewardRemoteTriggered;
            public bool hostBulletGunonRemoteTriggered;
            public ResourcefulRatBossRoomController hostRatRoomController;
            public MetalGearRatRoomController hostMechRoomController;
        }

        private readonly RatBossRoomsState ratBossRoomsState = new RatBossRoomsState();

        private sealed class RatRoomCacheState
        {
            public byte clientRatBossRoomFlags;
            public bool clientMechDestroyedApplied;
            public ResourcefulRatBossRoomController clientRatRoomController;
            public RoomHandler clientRatRoom;
            public MetalGearRatRoomController clientMechRoomController;
            public RoomHandler clientMechRoom;
            public ResourcefulRatRewardRoomController clientRewardRoomController;
            public RoomHandler clientRewardRoom;
            public float clientRatRoomLookupAt;
            public ResourcefulRatController clientRatControllerCache;
            public float clientRatControllerLookupAt, clientMouseTrapRetryAt;
            public readonly HashSet<uint> clientRatMouseTrapSequences = new HashSet<uint>();
            public readonly List<PendingRatMouseTrap> clientPendingRatMouseTraps = new List<PendingRatMouseTrap>();
            public readonly List<GameObject> clientRatMouseTraps = new List<GameObject>();
            public BulletPastRoomController[] hostBulletRoomCandidates;
            public float hostRatRoomLookupAt, hostMechRoomLookupAt, hostBulletRoomLookupAt;
        }

        private readonly RatRoomCacheState ratRoomCacheState = new RatRoomCacheState();

        private sealed class RatMechCameraLeaseCore
        {
            private bool clientMechCameraApplied;

            internal bool Applied { get { return clientMechCameraApplied; } }

            internal bool TryAcquire()
            {
                if (clientMechCameraApplied) return false;
                clientMechCameraApplied = true;
                return true;
            }

            internal bool TryRelease()
            {
                if (!clientMechCameraApplied) return false;
                clientMechCameraApplied = false;
                return true;
            }

            internal void Reset() { clientMechCameraApplied = false; }
        }

        private readonly RatMechCameraLeaseCore ratMechCameraLease = new RatMechCameraLeaseCore();
        private bool clientMechCameraApplied { get { return ratMechCameraLease.Applied; } }

        private const string ResourcefulRatBossGuid = "6868795625bd46f3ae3e4377adce288b";
        private const int MaxSyncedMouseTraps = 64;

        private struct PendingRatMouseTrap
        {
            public RatBossRoomFrame Frame;
            public float ExpiresAt;
        }

        private void InstallRatBossRoomHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(ResourcefulRatBossRoomController), "LateStart"),
                prefix: new HarmonyMethod(hooks, "ClientRatBossRoomLateStartPrefix"));
            harmony.Patch(AccessTools.Method(typeof(ResourcefulRatBossRoomController), "OpenGrate"),
                postfix: new HarmonyMethod(hooks, "HostRatBossRoomOpenGratePostfix"));
            harmony.Patch(AccessTools.Method(typeof(ResourcefulRatBossRoomController), "EnablePitfalls"),
                postfix: new HarmonyMethod(hooks, "HostRatBossRoomEnablePitfallsPostfix"));
            harmony.Patch(RatBossRoomResetMethod,
                postfix: new HarmonyMethod(hooks, "HostRatBossRoomResetPostfix"));
            harmony.Patch(RatBossRoomPitfallMethod,
                prefix: new HarmonyMethod(hooks, "ClientRatBossRoomPitfallPrefix"),
                postfix: new HarmonyMethod(hooks, "HostRatBossRoomPitfallPostfix"));
            if (MechRoomRewardPitfallMethod != null)
            {
                harmony.Patch(MechRoomRewardPitfallMethod,
                    postfix: new HarmonyMethod(hooks, "HostMechRoomRewardPitfallPostfix"));
            }
            harmony.Patch(AccessTools.Method(typeof(MetalGearRatRoomController), "EnablePitfalls"),
                prefix: new HarmonyMethod(hooks, "ClientMechRoomEnablePitfallsPrefix"));
            harmony.Patch(AccessTools.Method(typeof(MetalGearRatRoomController), "TransformToDestroyedRoom"),
                postfix: new HarmonyMethod(hooks, "HostMechRoomDestroyedPostfix"));
            harmony.Patch(AccessTools.Method(typeof(MetalGearRatIntroDoer), "ModifyCamera"),
                postfix: new HarmonyMethod(hooks, "HostMechModifyCameraPostfix"));
            MethodInfo trapAwake = AccessTools.Method(typeof(BasicTrapController), "Awake", Type.EmptyTypes);
            if (trapAwake != null)
                harmony.Patch(trapAwake, postfix: new HarmonyMethod(hooks, "HostRatMouseTrapAwakePostfix"));
        }

        public static bool ClientMechRoomEnablePitfallsPrefix(bool __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) return true;
            if (!__0 && plugin.IsParallelPunchoutPitfallHeld()) return true;
            return __0 || (plugin.ratRoomCacheState.clientRatBossRoomFlags & RatBossRoomWire.FlagMechDestroyed) == 0;
        }

        public static bool ClientRatBossRoomLateStartPrefix(ResourcefulRatBossRoomController __instance, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) return true;
            __result = plugin.ClientRatBossRoomLateStart(__instance);
            return false;
        }

        private IEnumerator ClientRatBossRoomLateStart(ResourcefulRatBossRoomController controller)
        {
            yield return null;
            while (Dungeon.IsGenerating) yield return null;
            if (controller == null || !GameManager.HasInstance || GameManager.Instance.Dungeon == null
                || GameManager.Instance.Dungeon.data == null) yield break;
            ratRoomCacheState.clientRatRoomController = controller;
            ResolveClientRatBossRooms();
            EnsureClientRatBossRoomLinks(controller);
            bool pitfalls = (ratRoomCacheState.clientRatBossRoomFlags & RatBossRoomWire.FlagGratePitfallsEnabled) != 0
                && ((ratRoomCacheState.clientRatBossRoomFlags & RatBossRoomWire.FlagPhaseTwoEntered) != 0 || IsCoopDown(0));
            controller.EnablePitfalls(pitfalls);
            ratBossRoomsState.clientRatPitfallsApplied = pitfalls;
            if ((ratRoomCacheState.clientRatBossRoomFlags & RatBossRoomWire.FlagGrateOpened) != 0 && !ratBossRoomsState.clientRatGrateOpenedApplied)
            {
                PlayClientRatGrate(controller);
                ratBossRoomsState.clientRatGrateOpenedApplied = true;
            }
        }

        private void ResolveClientRatBossRooms()
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null || gm.Dungeon.data.rooms == null) return;
            if (ratRoomCacheState.clientRatRoomController != null && ratRoomCacheState.clientMechRoomController != null && ratRoomCacheState.clientRewardRoomController != null) return;
            float now = Time.unscaledTime;
            if (now < ratRoomCacheState.clientRatRoomLookupAt) return;
            ratRoomCacheState.clientRatRoomLookupAt = now + 0.5f;
            if (ratRoomCacheState.clientRatRoomController == null) ratRoomCacheState.clientRatRoom = null;
            if (ratRoomCacheState.clientMechRoomController == null) ratRoomCacheState.clientMechRoom = null;
            if (ratRoomCacheState.clientRewardRoomController == null) ratRoomCacheState.clientRewardRoom = null;
            System.Collections.Generic.List<RoomHandler> rooms = gm.Dungeon.data.rooms;
            for (int i = 0; i < rooms.Count; i++)
            {
                RoomHandler room = rooms[i];
                if (room == null || room.hierarchyParent == null) continue;
                if (ratRoomCacheState.clientRatRoomController == null)
                {
                    ResourcefulRatBossRoomController ratCtrl = room.hierarchyParent.GetComponentInChildren<ResourcefulRatBossRoomController>(true);
                    if (ratCtrl != null)
                    {
                        ratRoomCacheState.clientRatRoomController = ratCtrl;
                        ratRoomCacheState.clientRatRoom = room;
                    }
                }
                if (ratRoomCacheState.clientMechRoomController == null)
                {
                    MetalGearRatRoomController mechCtrl = room.hierarchyParent.GetComponentInChildren<MetalGearRatRoomController>(true);
                    if (mechCtrl != null)
                    {
                        ratRoomCacheState.clientMechRoomController = mechCtrl;
                        ratRoomCacheState.clientMechRoom = room;
                    }
                }
                if (ratRoomCacheState.clientRewardRoomController == null)
                {
                    ratRoomCacheState.clientRewardRoomController = room.hierarchyParent.GetComponentInChildren<ResourcefulRatRewardRoomController>(true);
                    if (ratRoomCacheState.clientRewardRoomController != null) ratRoomCacheState.clientRewardRoom = room;
                }
            }
        }

        private static bool HasDelegateTarget(Action action, object target, MethodInfo method)
        {
            if (action == null) return false;
            Delegate[] list = action.GetInvocationList();
            for (int i = 0; i < list.Length; i++)
                if (ReferenceEquals(list[i].Target, target) && list[i].Method == method) return true;
            return false;
        }

        private bool EnsureClientRatBossRoomLinks(ResourcefulRatBossRoomController controller)
        {
            if (controller == null) return false;
            RoomHandler ratRoom = RatBossRoomField != null ? RatBossRoomField.GetValue(controller) as RoomHandler : null;
            if (ratRoom == null) ratRoom = controller.transform.position.GetAbsoluteRoom();
            if (ratRoom == null) return false;
            if (RatBossRoomField != null) RatBossRoomField.SetValue(controller, ratRoom);
            ratRoomCacheState.clientRatRoom = ratRoom;
            if (ratRoomCacheState.clientMechRoom != null)
            {
                ratRoom.TargetPitfallRoom = ratRoomCacheState.clientMechRoom;
                ratRoom.ForcePitfallForFliers = true;
                if (RatBossRoomPitfallMethod != null && !HasDelegateTarget(ratRoom.OnTargetPitfallRoom, controller, RatBossRoomPitfallMethod))
                {
                    Action pitfallAction = (Action)Delegate.CreateDelegate(typeof(Action), controller, RatBossRoomPitfallMethod);
                    ratRoom.OnTargetPitfallRoom = (Action)Delegate.Combine(ratRoom.OnTargetPitfallRoom, pitfallAction);
                }
                if (RatBossRoomResetMethod != null && !HasDelegateTarget(ratRoom.OnDarkSoulsReset, controller, RatBossRoomResetMethod))
                {
                    Action resetAction = (Action)Delegate.CreateDelegate(typeof(Action), controller, RatBossRoomResetMethod);
                    ratRoom.OnDarkSoulsReset = (Action)Delegate.Combine(ratRoom.OnDarkSoulsReset, resetAction);
                }
                ratRoomCacheState.clientMechRoom.AddDarkSoulsRoomResetDependency(ratRoom);
            }
            return true;
        }

        public static bool ClientRatBossRoomPitfallPrefix(ResourcefulRatBossRoomController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) return true;
            plugin.ClientPitfallIntoMetalGearRatRoom(__instance);
            return false;
        }

        private void ClientPitfallIntoMetalGearRatRoom(ResourcefulRatBossRoomController controller)
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null) return;
            PlayerController[] allPlayers = gm.AllPlayers;
            for (int i = 0; allPlayers != null && i < allPlayers.Length; i++)
            {
                PlayerController p = allPlayers[i];
                if (p == null) continue;
                p.IsOnFire = false;
                p.CurrentFireMeterValue = 0f;
                p.CurrentPoisonMeterValue = 0f;
            }
            if (controller != null && EnsureClientRatBossRoomLinks(controller) && RatBossRoomSpecialSealMethod != null)
                RatBossRoomSpecialSealMethod.Invoke(controller, new object[] { false });
            StartCoroutine(DoClientMetalGearPitfallCR());
        }

        private IEnumerator DoClientMetalGearPitfallCR()
        {
            BossKillCam extantCam = UnityEngine.Object.FindObjectOfType<BossKillCam>();
            if (extantCam != null) extantCam.ForceCancelSequence();
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (player == null) yield break;
            int entryFloor = myFloor;
            uint entryEpoch = sessionEpoch;
            player.SetInputOverride("lich transition");
            try
            {
                if (!clientBossIntro && Pixelator.HasInstance)
                    Pixelator.Instance.FadeToBlack(0.5f, true);
                player.DoSpinfallSpawn(3f);
                player.WarpFollowersToPlayer();
                float timer = 0f;
                float duration = 3f;
                while (timer < duration && sessionStarted && IsClient && !applicationQuitting
                    && myFloor == entryFloor && sessionEpoch == entryEpoch && !IsHostOrClientLoading())
                {
                    yield return null;
                    timer += BraveTime.DeltaTime;
                }
            }
            finally
            {
                GameManager activeGm = !applicationQuitting && GameManager.HasInstance ? GameManager.Instance : null;
                PlayerController activePlayer = activeGm != null ? activeGm.PrimaryPlayer : null;
                if (activePlayer != null) activePlayer.ClearInputOverride("lich transition");
                if (player != null && player != activePlayer) player.ClearInputOverride("lich transition");
            }
        }

        private void SetHostRatBossRoomFlag(byte flag, bool set, Component context)
        {
            if (!sessionStarted || IsClient || !hosting || applicationQuitting) return;
            if (GameManager.HasInstance && GameManager.Instance.IsLoadingLevel) return;
            byte next = set ? (byte)(ratBossRoomsState.ratBossRoomFlags | flag) : (byte)(ratBossRoomsState.ratBossRoomFlags & ~flag);
            if (ratBossRoomsState.ratBossRoomKey == 0 && context != null)
            {
                RoomHandler room = null;
                if (context is ResourcefulRatBossRoomController && RatBossRoomField != null)
                    room = RatBossRoomField.GetValue(context) as RoomHandler;
                if (room == null) room = context.transform.position.GetAbsoluteRoom();
                if (room != null && room.area != null) ratBossRoomsState.ratBossRoomKey = NetworkRoomKey(room.area.basePosition);
            }
            if (next == ratBossRoomsState.ratBossRoomFlags && ratBossRoomsState.ratBossRoomSequence != 0) return;
            if (next == 0 && ratBossRoomsState.ratBossRoomSequence == 0) return;
            ratBossRoomsState.ratBossRoomFlags = next;
            if (++ratBossRoomsState.ratBossRoomSequence == 0) ratBossRoomsState.ratBossRoomSequence++;
            PublishRatBossRoomState();
        }

        public static void HostRatBossRoomOpenGratePostfix(ResourcefulRatBossRoomController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            plugin.SetHostRatBossRoomFlag(RatBossRoomWire.FlagGrateOpened, true, __instance);
            if (!plugin.IsClient && plugin.hosting && plugin.sessionStarted && __instance != null)
            {
                RoomHandler ratRoom = RatBossRoomField != null ? RatBossRoomField.GetValue(__instance) as RoomHandler : null;
                if (ratRoom == null) ratRoom = __instance.transform.position.GetAbsoluteRoom();
                if (ratRoom != null)
                    plugin.RelocateDownedAnchorsTo(ratRoom.GetBestRewardLocation(IntVector2.One).ToCenterVector2());
            }
        }

        public static void HostRatBossRoomEnablePitfallsPostfix(ResourcefulRatBossRoomController __instance, bool __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.SetHostRatBossRoomFlag(RatBossRoomWire.FlagGratePitfallsEnabled, __0, __instance);
        }

        public static void HostRatBossRoomResetPostfix(ResourcefulRatBossRoomController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || !plugin.hosting) return;
            byte next = (byte)(plugin.ratBossRoomsState.ratBossRoomFlags & ~(RatBossRoomWire.FlagGrateOpened | RatBossRoomWire.FlagGratePitfallsEnabled | RatBossRoomWire.FlagPhaseTwoEntered));
            if (next == plugin.ratBossRoomsState.ratBossRoomFlags) return;
            plugin.ratBossRoomsState.ratBossRoomFlags = next;
            if (++plugin.ratBossRoomsState.ratBossRoomSequence == 0) plugin.ratBossRoomsState.ratBossRoomSequence++;
            plugin.PublishRatBossRoomState();
        }

        public static void HostRatBossRoomPitfallPostfix(ResourcefulRatBossRoomController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted || __instance == null) return;
            plugin.SetHostRatBossRoomFlag(RatBossRoomWire.FlagPhaseTwoEntered, true, __instance);
            RoomHandler ratRoom = RatBossRoomField != null ? RatBossRoomField.GetValue(__instance) as RoomHandler : null;
            if (ratRoom == null) ratRoom = __instance.transform.position.GetAbsoluteRoom();
            RoomHandler mechRoom = ratRoom != null ? ratRoom.TargetPitfallRoom : null;
            if (mechRoom != null)
            {
                Vector2? arrival = null;
                foreach (Transform child in mechRoom.hierarchyParent.GetComponentsInChildren<Transform>(true))
                    if (child.name == "Arrival") arrival = child.position.XY();
                if (!arrival.HasValue)
                {
                    IntVector2? cell = mechRoom.GetRandomAvailableCell(IntVector2.One * 2, CellTypes.FLOOR);
                    if (cell.HasValue) arrival = cell.Value.ToCenterVector2();
                }
                if (arrival.HasValue) plugin.RelocateDownedAnchorsTo(arrival.Value);
                plugin.RelocateRatPhaseCollapseLoot(ratRoom, mechRoom, "rat-phase1-to-2");
            }
        }

        public static void HostMechRoomRewardPitfallPostfix(MetalGearRatRoomController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted || __instance == null) return;
            RoomHandler mechRoom = __instance.transform.position.GetAbsoluteRoom();
            RoomHandler rewardRoom = mechRoom != null ? mechRoom.TargetPitfallRoom : null;
            if (mechRoom != null && rewardRoom != null)
                plugin.RelocateRatPhaseCollapseLoot(mechRoom, rewardRoom, "rat-phase2-to-3");
        }

        public static void HostMechRoomDestroyedPostfix(MetalGearRatRoomController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            plugin.SetHostRatBossRoomFlag(RatBossRoomWire.FlagMechDestroyed, true, __instance);
            if (!plugin.IsClient && plugin.hosting && plugin.sessionStarted && __instance != null)
            {
                Vector2 safeSpot = __instance.transform.position.XY() + new Vector2(17.25f, 14.5f);
                plugin.RelocateDownedAnchorsTo(safeSpot);
                plugin.ProcessBossRoomRevival(__instance.transform.position.GetAbsoluteRoom(), true);
            }
        }

        public static void HostMechModifyCameraPostfix(MetalGearRatIntroDoer __instance, bool __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.SetHostRatBossRoomFlag(RatBossRoomWire.FlagMechCameraActive, __0, __instance);
        }

        private void PublishRatBossRoomState()
        {
            if (IsClient || !hosting || !sessionStarted || ratBossRoomsState.ratBossRoomSequence == 0) return;
            byte[] packet = RatBossRoomWire.WriteState(ratBossRoomsState.ratBossRoomKey, ratBossRoomsState.ratBossRoomSequence, ratBossRoomsState.ratBossRoomFlags, Magic, ProtocolRevision);
            BroadcastWorldPacket(packet);
            ratBossRoomsState.ratBossRoomPublishTimer = 1f;
        }

        private void ReplayRatBossRoomStateTo(PeerHandle target)
        {
            if (IsClient || !hosting || !sessionStarted) return;
            if (ratBossRoomsState.ratBossRoomSequence != 0)
            {
                byte[] packet = RatBossRoomWire.WriteState(ratBossRoomsState.ratBossRoomKey, ratBossRoomsState.ratBossRoomSequence, ratBossRoomsState.ratBossRoomFlags, Magic, ProtocolRevision);
                SendWorldPacket(packet, target);
            }
            for (int i = 0; i < ratBossRoomsState.hostRatMouseTraps.Count; i++)
            {
                BasicTrapController trapObj = i < ratBossRoomsState.hostRatMouseTrapInstances.Count ? ratBossRoomsState.hostRatMouseTrapInstances[i] : null;
                if (trapObj == null || trapObj.gameObject == null || !trapObj.gameObject.activeInHierarchy
                    || trapObj.m_state != BasicTrapController.State.Ready) continue;
                RatBossRoomFrame trap = ratBossRoomsState.hostRatMouseTraps[i];
                SendWorldPacket(RatBossRoomWire.WriteMouseTrap(trap.RoomKey, trap.Sequence, trap.FlagsOrVariant,
                    trap.X, trap.Y, Magic, ProtocolRevision), target);
            }
        }

        public static void HostRatMouseTrapAwakePostfix(BasicTrapController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || !plugin.hosting
                || plugin.applicationQuitting || Dungeon.IsGenerating || __instance == null || __instance.gameObject == null) return;
            if (plugin.currentFloorDescriptor == null || plugin.currentFloorDescriptor.scene != ResourcefulRatScene) return;
            for (int i = plugin.ratBossRoomsState.hostRatMouseTraps.Count - 1; i >= 0; i--)
            {
                BasicTrapController trapObj = i < plugin.ratBossRoomsState.hostRatMouseTrapInstances.Count
                    ? plugin.ratBossRoomsState.hostRatMouseTrapInstances[i] : null;
                if (trapObj == null || trapObj.gameObject == null || !trapObj.gameObject.activeInHierarchy
                    || trapObj.m_state != BasicTrapController.State.Ready)
                {
                    plugin.ratBossRoomsState.hostRatMouseTraps.RemoveAt(i);
                    if (i < plugin.ratBossRoomsState.hostRatMouseTrapInstances.Count) plugin.ratBossRoomsState.hostRatMouseTrapInstances.RemoveAt(i);
                }
            }
            if (plugin.ratBossRoomsState.hostRatMouseTraps.Count >= MaxSyncedMouseTraps) return;
            ResourcefulRatController ratCtrl = FindRatSceneController(ref plugin.ratBossRoomsState.hostRatControllerCache,
                ref plugin.ratBossRoomsState.hostRatControllerLookupAt);
            if (ratCtrl == null || ratCtrl.MouseTraps == null) return;
            string instanceName = __instance.gameObject.name;
            int foundVariant = -1;
            int limit = Math.Min(ratCtrl.MouseTraps.Length, RatBossRoomWire.MaxMouseTrapVariant + 1);
            for (int v = 0; v < limit; v++)
            {
                GameObject prefab = ratCtrl.MouseTraps[v];
                if (prefab != null && instanceName.StartsWith(prefab.name, StringComparison.Ordinal))
                {
                    foundVariant = v;
                    break;
                }
            }
            if (foundVariant < 0) return;
            if (plugin.ratBossRoomsState.ratBossRoomKey == 0)
            {
                RoomHandler room = __instance.transform.position.GetAbsoluteRoom();
                if (room != null && room.area != null) plugin.ratBossRoomsState.ratBossRoomKey = NetworkRoomKey(room.area.basePosition);
            }
            if (++plugin.ratBossRoomsState.ratBossRoomSequence == 0) plugin.ratBossRoomsState.ratBossRoomSequence++;
            Vector3 pos = __instance.transform.position;
            RatBossRoomFrame frame = new RatBossRoomFrame
            {
                RoomKey = plugin.ratBossRoomsState.ratBossRoomKey,
                Sequence = plugin.ratBossRoomsState.ratBossRoomSequence,
                Operation = RatBossRoomWire.OperationMouseTrap,
                FlagsOrVariant = (byte)foundVariant,
                X = pos.x,
                Y = pos.y
            };
            plugin.ratBossRoomsState.hostRatMouseTraps.Add(frame);
            plugin.ratBossRoomsState.hostRatMouseTrapInstances.Add(__instance);
            plugin.BroadcastWorldPacket(RatBossRoomWire.WriteMouseTrap(frame.RoomKey, frame.Sequence,
                frame.FlagsOrVariant, frame.X, frame.Y, Magic, ProtocolRevision));
        }

        private bool TrySpawnClientRatMouseTrap(RatBossRoomFrame frame)
        {
            if (ratRoomCacheState.clientRatControllerCache == null)
            {
                float now = Time.unscaledTime;
                if (now < ratRoomCacheState.clientRatControllerLookupAt) return false;
                ratRoomCacheState.clientRatControllerLookupAt = now + 0.5f;
                ratRoomCacheState.clientRatControllerCache = UnityEngine.Object.FindObjectOfType<ResourcefulRatController>();
                if (ratRoomCacheState.clientRatControllerCache == null)
                {
                    AIActor prefab = EnemyDatabase.GetOrLoadByGuid(ResourcefulRatBossGuid);
                    if (prefab != null) ratRoomCacheState.clientRatControllerCache = prefab.GetComponent<ResourcefulRatController>();
                }
            }
            ResourcefulRatController ratCtrl = ratRoomCacheState.clientRatControllerCache;
            if (ratCtrl == null || ratCtrl.MouseTraps == null || frame.FlagsOrVariant >= ratCtrl.MouseTraps.Length)
                return false;
            GameObject trapPrefab = ratCtrl.MouseTraps[frame.FlagsOrVariant];
            if (trapPrefab == null) return false;
            GameObject go = UnityEngine.Object.Instantiate(trapPrefab, new Vector3(frame.X, frame.Y, 0f), Quaternion.identity);
            if (go == null) return true;
            SpeculativeRigidbody rb = go.GetComponent<SpeculativeRigidbody>();
            if (rb != null) rb.Initialize();
            ratRoomCacheState.clientRatMouseTraps.Add(go);
            return true;
        }

        private void HandleRatBossRoomPacket(byte[] packet)
        {
            RatBossRoomFrame frame;
            if (!IsClient || !sessionStarted || !RatBossRoomWire.TryRead(packet, Magic, ProtocolRevision, out frame)) return;
            if (frame.Operation == RatBossRoomWire.OperationState)
            {
                if (ratBossRoomsState.clientRatBossRoomReceivedSequence != 0 && unchecked((int)(frame.Sequence - ratBossRoomsState.clientRatBossRoomReceivedSequence)) <= 0)
                    return;
                ratBossRoomsState.clientRatBossRoomReceivedSequence = frame.Sequence;
                ratRoomCacheState.clientRatBossRoomFlags = frame.FlagsOrVariant;
            }
            else if (frame.Operation == RatBossRoomWire.OperationMouseTrap)
            {
                if (!ratRoomCacheState.clientRatMouseTrapSequences.Add(frame.Sequence)) return;
                ratBossRoomsState.clientRatMouseTrapOrder.Enqueue(frame.Sequence);
                while (ratRoomCacheState.clientRatMouseTrapSequences.Count > MaxSyncedMouseTraps && ratBossRoomsState.clientRatMouseTrapOrder.Count > 0)
                    ratRoomCacheState.clientRatMouseTrapSequences.Remove(ratBossRoomsState.clientRatMouseTrapOrder.Dequeue());
                if (!EnvironmentSceneReady() || !TrySpawnClientRatMouseTrap(frame))
                    ratRoomCacheState.clientPendingRatMouseTraps.Add(new PendingRatMouseTrap { Frame = frame });
            }
        }

        private static void PlayClientRatGrate(ResourcefulRatBossRoomController controller)
        {
            if (controller == null || controller.grateAnimator == null) return;
            if (controller.grateAnimator.CurrentClip != null && controller.grateAnimator.CurrentClip.name == "rat_grate") return;
            tk2dSpriteAnimationClip opening = controller.grateAnimator.GetClipByName("rat_grate");
            if (opening != null) controller.grateAnimator.Play(opening);
        }

        private void ApplyClientRatBossRoomState()
        {
            if (ratBossRoomsState.clientRatBossRoomReceivedSequence == 0)
                return;
            bool grateOpened = (ratRoomCacheState.clientRatBossRoomFlags & RatBossRoomWire.FlagGrateOpened) != 0;
            bool pitfallsEnabled = (ratRoomCacheState.clientRatBossRoomFlags & RatBossRoomWire.FlagGratePitfallsEnabled) != 0;
            bool mechDestroyed = (ratRoomCacheState.clientRatBossRoomFlags & RatBossRoomWire.FlagMechDestroyed) != 0;
            bool phaseTwoEntered = (ratRoomCacheState.clientRatBossRoomFlags & RatBossRoomWire.FlagPhaseTwoEntered) != 0;
            // Keep the Phase 1 grate non-lethal for Client while Host is still alive upstairs so Client
            // cannot jump into Phase 2 solo and soft-freeze MetalGearRat; once Host jumps down
            // (FlagPhaseTwoEntered) or is downed (IsCoopDown(0)), enable pitfalls and pull Client down.
            bool wantPitfalls = pitfallsEnabled && (phaseTwoEntered || IsCoopDown(0));
            bool pitfallGateChanged = pitfallsEnabled && ratBossRoomsState.clientRatPitfallsApplied != wantPitfalls;
            if (ratBossRoomsState.clientRatBossRoomAppliedSequence == ratBossRoomsState.clientRatBossRoomReceivedSequence
                && !pitfallGateChanged)
                return;
            ResolveClientRatBossRooms();

            bool ready = true;
            if (!phaseTwoEntered) ratBossRoomsState.clientRatPhaseTwoWarped = false;
            if (grateOpened || pitfallsEnabled || phaseTwoEntered || ratBossRoomsState.clientRatGrateOpenedApplied || ratBossRoomsState.clientRatPitfallsApplied)
            {
                if (ratRoomCacheState.clientRatRoomController == null) ready = false;
                else
                {
                    EnsureClientRatBossRoomLinks(ratRoomCacheState.clientRatRoomController);
                    if ((pitfallsEnabled || phaseTwoEntered) && ratRoomCacheState.clientMechRoom == null) ready = false;
                    if (grateOpened && !ratBossRoomsState.clientRatGrateOpenedApplied)
                    {
                        PlayClientRatGrate(ratRoomCacheState.clientRatRoomController);
                        ratBossRoomsState.clientRatGrateOpenedApplied = true;
                    }
                    else if (!grateOpened && ratBossRoomsState.clientRatGrateOpenedApplied)
                    {
                        if (ratRoomCacheState.clientRatRoomController.grateAnimator != null)
                            ratRoomCacheState.clientRatRoomController.grateAnimator.StopAndResetFrameToDefault();
                        ratBossRoomsState.clientRatGrateOpenedApplied = false;
                    }
                    if (wantPitfalls && !ratBossRoomsState.clientRatPitfallsApplied)
                    {
                        ratRoomCacheState.clientRatRoomController.EnablePitfalls(true);
                        ratBossRoomsState.clientRatPitfallsApplied = true;
                    }
                    else if (!wantPitfalls && ratBossRoomsState.clientRatPitfallsApplied)
                    {
                        ratRoomCacheState.clientRatRoomController.EnablePitfalls(false);
                        ratBossRoomsState.clientRatPitfallsApplied = false;
                    }
                    if (phaseTwoEntered && !ratBossRoomsState.clientRatPhaseTwoWarped && ratRoomCacheState.clientMechRoom != null)
                    {
                        ratBossRoomsState.clientRatPhaseTwoWarped = true;
                        GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                        PlayerController localPlayer = gm != null ? gm.PrimaryPlayer : null;
                        if (localPlayer != null && localPlayer.CurrentRoom != ratRoomCacheState.clientMechRoom
                            && localPlayer.CurrentRoom != ratRoomCacheState.clientRewardRoom)
                        {
                            Vector2 arrival = ratRoomCacheState.clientMechRoom.area != null
                                ? ratRoomCacheState.clientMechRoom.area.UnitCenter
                                : localPlayer.CenterPosition;
                            if (ratRoomCacheState.clientMechRoom.hierarchyParent != null)
                            {
                                Transform[] children = ratRoomCacheState.clientMechRoom.hierarchyParent.GetComponentsInChildren<Transform>(true);
                                for (int i = 0; i < children.Length; i++)
                                {
                                    if (children[i] != null && children[i].name == "Arrival")
                                    {
                                        arrival = children[i].position.XY();
                                        break;
                                    }
                                }
                            }
                            localPlayer.WarpToPoint(arrival, false, false);
                            ClientPitfallIntoMetalGearRatRoom(ratRoomCacheState.clientRatRoomController);
                        }
                    }
                }
            }
            if (mechDestroyed)
            {
                if (ratRoomCacheState.clientMechRoomController == null) ready = false;
                else
                {
                    if (ratRoomCacheState.clientRewardRoom == null) ready = false;
                    if (ratRoomCacheState.clientMechRoom != null && ratRoomCacheState.clientRewardRoom != null && ratRoomCacheState.clientMechRoom.TargetPitfallRoom == null)
                    {
                        ratRoomCacheState.clientMechRoom.TargetPitfallRoom = ratRoomCacheState.clientRewardRoom;
                        ratRoomCacheState.clientMechRoom.ForcePitfallForFliers = true;
                    }
                    if (!ratRoomCacheState.clientMechDestroyedApplied)
                    {
                        ratRoomCacheState.clientMechRoomController.TransformToDestroyedRoom();
                        if (IsParallelPunchoutPitfallHeld())
                            ratRoomCacheState.clientMechRoomController.EnablePitfalls(false);
                        ratRoomCacheState.clientMechDestroyedApplied = true;
                    }
                }
            }
            if (ready) ratBossRoomsState.clientRatBossRoomAppliedSequence = ratBossRoomsState.clientRatBossRoomReceivedSequence;
        }

        private bool CanFocusRatMech(RoomHandler room)
        {
            return activeZoomLeases == ZoomLeaseRatMech && room == ratRoomCacheState.clientMechRoom && !ratRoomCacheState.clientMechDestroyedApplied
                && (ratRoomCacheState.clientRatBossRoomFlags & RatBossRoomWire.FlagMechCameraActive) != 0
                && (ratRoomCacheState.clientRatBossRoomFlags & RatBossRoomWire.FlagMechDestroyed) == 0;
        }

        private bool ShouldHoldClientMechCamera()
        {
            if (!IsClient || !sessionStarted || applicationQuitting || !EnvironmentSceneReady()) return false;
            if ((ratRoomCacheState.clientRatBossRoomFlags & RatBossRoomWire.FlagMechCameraActive) == 0) return false;
            if (clientBossIntro || minigameAuthority.IsActive || IsParallelPunchoutActive()) return false;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.PrimaryPlayer == null || gm.MainCameraController == null) return false;
            ResolveClientRatBossRooms();
            return ratRoomCacheState.clientMechRoom != null && gm.PrimaryPlayer.CurrentRoom == ratRoomCacheState.clientMechRoom;
        }

        private void UpdateClientMechCamera()
        {
            bool want = ShouldHoldClientMechCamera();
            if (want)
            {
                CameraController camera = GameManager.Instance.MainCameraController;
                if (ratMechCameraLease.TryAcquire())
                {
                    ApplyZoomLeaseRelative(ZoomLeaseRatMech, camera, 0.66f, 0.66f, true, true);
                    camera.LockToRoom = true;
                    Projectile.SetGlobalProjectileDepth(4f);
                    BasicBeamController.SetGlobalBeamHeight(4f);
                }
                else
                {
                    float baseTarget = LocalZoomBaselineTarget();
                    float wantZoom = Mathf.Clamp(baseTarget * 0.66f, Mathf.Min(0.2f, baseTarget), Mathf.Max(4f, baseTarget));
                    if (Mathf.Abs(camera.OverrideZoomScale - wantZoom) > 0.001f)
                        ApplyZoomLeaseRelative(ZoomLeaseRatMech, camera, 0.66f, 0.66f, true, true);
                    if (!camera.LockToRoom) camera.LockToRoom = true;
                }
                return;
            }
            if (clientMechCameraApplied) ReleaseClientMechCamera();
        }

        private void ReleaseClientMechCamera()
        {
            if (!ratMechCameraLease.TryRelease()) return;
            clientBossFocus.Clear();
            if (applicationQuitting) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            bool canRestore = gm != null && !gm.IsLoadingLevel && gm.MainCameraController != null && !clientBossIntro
                && !minigameAuthority.IsActive && !IsParallelPunchoutActive();
            ReleaseZoomLease(ZoomLeaseRatMech, gm != null ? gm.MainCameraController : null, true, !canRestore);
            if (canRestore)
                gm.MainCameraController.LockToRoom = false;
            Projectile.ResetGlobalProjectileDepth();
            BasicBeamController.ResetGlobalBeamHeight();
        }

        private void TickRatBossRooms(float dt)
        {
            if (!sessionStarted || !EnvironmentSceneReady()) return;
            int flags = IsClient ? ratRoomCacheState.clientRatBossRoomFlags : ratBossRoomsState.ratBossRoomFlags;
            if ((flags & RatBossRoomWire.FlagMechDestroyed) != 0 && ratRewardPedestals == null && SharedKeysActive)
            {
                ResolveClientRatBossRooms();
                var controller = ratRoomCacheState.clientRewardRoomController;
                if (controller != null && controller.m_pedestals != null)
                    RegisterRatKeyPedestals(controller.m_pedestals);
            }
            if (IsClient)
            {
                ApplyClientRatBossRoomState();
                RetryClientRatMouseTraps(Time.unscaledTime);
                UpdateClientMechCamera();
                return;
            }
            if (!hosting) return;
            CheckHostRatPhaseTwoRemotePitfall();
            if (ratBossRoomsState.ratBossRoomSequence == 0 || ratBossRoomsState.ratBossRoomFlags == 0) return;
            ratBossRoomsState.ratBossRoomPublishTimer -= dt;
            if (ratBossRoomsState.ratBossRoomPublishTimer <= 0f) PublishRatBossRoomState();
        }

        private void RetryClientRatMouseTraps(float now)
        {
            if (ratRoomCacheState.clientPendingRatMouseTraps.Count == 0 || now < ratRoomCacheState.clientMouseTrapRetryAt) return;
            ratRoomCacheState.clientMouseTrapRetryAt = now + 0.5f;
            for (int i = ratRoomCacheState.clientPendingRatMouseTraps.Count - 1; i >= 0; i--)
            {
                PendingRatMouseTrap pending = ratRoomCacheState.clientPendingRatMouseTraps[i];
                if (pending.ExpiresAt == 0f)
                {
                    pending.ExpiresAt = now + 20f;
                    ratRoomCacheState.clientPendingRatMouseTraps[i] = pending;
                }
                if (now >= pending.ExpiresAt)
                {
                    ratRoomCacheState.clientRatMouseTrapSequences.Remove(pending.Frame.Sequence);
                    ratRoomCacheState.clientPendingRatMouseTraps.RemoveAt(i);
                }
                else if (TrySpawnClientRatMouseTrap(pending.Frame)) ratRoomCacheState.clientPendingRatMouseTraps.RemoveAt(i);
            }
        }

        private static readonly MethodInfo MechRoomRewardPitfallMethod =
            AccessTools.Method(typeof(MetalGearRatRoomController), "HandlePitfallIntoReward", Type.EmptyTypes);
        private static readonly MethodInfo BulletPastGunonPitfallMethod =
            AccessTools.Method(typeof(BulletPastRoomController), "PitfallIntoGunonRoom", Type.EmptyTypes);

        private bool TryTriggerRemotePitfallTarget(RoomHandler srcRoom, Component controller,
            MethodInfo pitfallMethod, ref bool triggered, string tag)
        {
            if (triggered || srcRoom == null || srcRoom.TargetPitfallRoom == null || controller == null) return false;
            if (!GameManager.HasInstance || GameManager.Instance.Dungeon == null || GameManager.Instance.Dungeon.data == null)
                return false;
            RoomHandler dstRoom = srcRoom.TargetPitfallRoom;
            PlayerController hostPlayer = GameManager.Instance.PrimaryPlayer;
            if (hostPlayer != null && hostPlayer.CurrentRoom == dstRoom)
            {
                triggered = true;
                return false;
            }
            bool remoteInDst = false;
            foreach (KeyValuePair<int, Peer> kv in remotePlayers)
            {
                Peer peer = kv.Value;
                if (peer == null || !peer.hasPos || peer.floor != hostFloorCounter || IsCoopDown(kv.Key)) continue;
                RoomHandler peerRoom = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(
                    ((Vector2)peer.netPos).ToIntVector2(VectorConversions.Floor));
                if (peerRoom == dstRoom) { remoteInDst = true; break; }
            }
            if (!remoteInDst) return false;
            triggered = true;
            LogBoth(tag + ": living client entered TargetPitfallRoom while host downed; triggering host pitfall transition.");
            if (hostPlayer != null && dstRoom.area != null)
                hostPlayer.WarpToPoint(dstRoom.area.UnitCenter);
            if (pitfallMethod != null)
            {
                try { pitfallMethod.Invoke(controller, null); }
                catch (Exception ex) { LogBoth(tag + " invoke error: " + ex.Message); }
            }
            return true;
        }

        private static bool HasLivingGunonInDungeon()
        {
            List<AIActor> enemies = StaticReferenceManager.AllEnemies;
            if (enemies == null) return false;
            for (int i = 0; i < enemies.Count; i++)
            {
                AIActor a = enemies[i];
                if (a != null && a.GetComponent<GunonIntroDoer>() != null
                    && !a.IsGone && a.healthHaver != null && a.healthHaver.IsAlive)
                    return true;
            }
            return false;
        }

        private static T FindRatSceneController<T>(ref T controller, ref float retryAt) where T : Component
        {
            if (controller != null) return controller;
            float now = Time.unscaledTime;
            if (now < retryAt) return null;
            controller = UnityEngine.Object.FindObjectOfType<T>();
            retryAt = controller == null ? now + 0.5f : 0f;
            return controller;
        }

        private BulletPastRoomController[] FindHostBulletRoomCandidates()
        {
            if (ratRoomCacheState.hostBulletRoomCandidates != null)
                foreach (BulletPastRoomController room in ratRoomCacheState.hostBulletRoomCandidates)
                    if (room != null && room.RoomIdentifier == BulletPastRoomController.BulletRoomCategory.ROOM_C)
                        return ratRoomCacheState.hostBulletRoomCandidates;
            float now = Time.unscaledTime;
            if (now >= ratRoomCacheState.hostBulletRoomLookupAt)
            {
                ratRoomCacheState.hostBulletRoomLookupAt = now + 0.5f;
                ratRoomCacheState.hostBulletRoomCandidates = UnityEngine.Object.FindObjectsOfType<BulletPastRoomController>();
            }
            return ratRoomCacheState.hostBulletRoomCandidates;
        }

        private void CheckHostRatPhaseTwoRemotePitfall()
        {
            // #18: If the host is downed (ghost) after multi-phase boss Phase 1/2 dies, a living client
            // jumping into the pitfall warps into TargetPitfallRoom locally, so trigger host transition too.
            if (!localDowned || !GameManager.HasInstance || GameManager.Instance.Dungeon == null
                || GameManager.Instance.Dungeon.data == null)
                return;
            if (!ratBossRoomsState.hostRatPhaseTwoRemoteTriggered && (ratBossRoomsState.ratBossRoomFlags & RatBossRoomWire.FlagGratePitfallsEnabled) != 0)
            {
                ResourcefulRatBossRoomController controller = FindRatSceneController(ref ratBossRoomsState.hostRatRoomController, ref ratRoomCacheState.hostRatRoomLookupAt);
                RoomHandler ratRoom = controller != null && RatBossRoomField != null
                    ? RatBossRoomField.GetValue(controller) as RoomHandler : null;
                TryTriggerRemotePitfallTarget(ratRoom, controller, RatBossRoomPitfallMethod,
                    ref ratBossRoomsState.hostRatPhaseTwoRemoteTriggered, "RAT-PHASE2-REMOTE-TRIGGER");
            }
            if (!ratBossRoomsState.hostRatRewardRemoteTriggered && (ratBossRoomsState.ratBossRoomFlags & RatBossRoomWire.FlagMechDestroyed) != 0)
            {
                MetalGearRatRoomController mechCtrl = FindRatSceneController(ref ratBossRoomsState.hostMechRoomController, ref ratRoomCacheState.hostMechRoomLookupAt);
                RoomHandler mechRoom = mechCtrl != null
                    ? GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(mechCtrl.transform.position.IntXY()) : null;
                TryTriggerRemotePitfallTarget(mechRoom, mechCtrl, MechRoomRewardPitfallMethod,
                    ref ratBossRoomsState.hostRatRewardRemoteTriggered, "RAT-REWARD-REMOTE-TRIGGER");
            }
            if (!ratBossRoomsState.hostBulletGunonRemoteTriggered && HasLivingGunonInDungeon())
            {
                BulletPastRoomController[] rooms = FindHostBulletRoomCandidates();
                for (int index = 0; index < rooms.Length; index++)
                {
                    BulletPastRoomController room = rooms[index];
                    if (room == null || room.RoomIdentifier != BulletPastRoomController.BulletRoomCategory.ROOM_C) continue;
                    RoomHandler roomC = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(room.transform.position.IntXY());
                    if (TryTriggerRemotePitfallTarget(roomC, room, BulletPastGunonPitfallMethod,
                        ref ratBossRoomsState.hostBulletGunonRemoteTriggered, "BULLET-PAST-GUNON-REMOTE-TRIGGER")) break;
                }
            }
        }

        private void ClearRatBossRooms()
        {
            ratBossRoomsState.hostRatPhaseTwoRemoteTriggered = false;
            ratBossRoomsState.hostRatRewardRemoteTriggered = false;
            ratBossRoomsState.hostBulletGunonRemoteTriggered = false;
            ReleaseClientMechCamera();
            ratBossRoomsState.ratBossRoomKey = 0;
            ratBossRoomsState.ratBossRoomFlags = 0;
            ratBossRoomsState.ratBossRoomSequence = 0;
            ratBossRoomsState.ratBossRoomPublishTimer = 0f;
            ratRoomCacheState.clientRatBossRoomFlags = 0;
            ratBossRoomsState.clientRatBossRoomReceivedSequence = 0;
            ratBossRoomsState.clientRatBossRoomAppliedSequence = 0;
            ratBossRoomsState.clientRatGrateOpenedApplied = false;
            ratBossRoomsState.clientRatPitfallsApplied = false;
            ratBossRoomsState.clientRatPhaseTwoWarped = false;
            ratRoomCacheState.clientMechDestroyedApplied = false;
            ratRoomCacheState.clientRatRoomController = null;
            ratRoomCacheState.clientRatRoom = null;
            ratRoomCacheState.clientMechRoomController = null;
            ratRoomCacheState.clientMechRoom = null;
            ratRoomCacheState.clientRewardRoomController = null;
            ratRoomCacheState.clientRewardRoom = null;
            ratBossRoomsState.hostRatRoomController = null;
            ratBossRoomsState.hostMechRoomController = null;
            ratRoomCacheState.hostBulletRoomCandidates = null;
            ratRoomCacheState.clientRatRoomLookupAt = ratRoomCacheState.hostRatRoomLookupAt = ratRoomCacheState.hostMechRoomLookupAt = ratRoomCacheState.hostBulletRoomLookupAt = 0f;
            ratBossRoomsState.hostRatControllerCache = null;
            ratBossRoomsState.hostRatControllerLookupAt = ratRoomCacheState.clientRatControllerLookupAt = ratRoomCacheState.clientMouseTrapRetryAt = 0f;
            ratBossRoomsState.hostRatMouseTraps.Clear();
            ratBossRoomsState.hostRatMouseTrapInstances.Clear();
            ratRoomCacheState.clientRatControllerCache = null;
            ratRoomCacheState.clientRatMouseTrapSequences.Clear();
            ratBossRoomsState.clientRatMouseTrapOrder.Clear();
            ratRoomCacheState.clientPendingRatMouseTraps.Clear();
            for (int i = 0; i < ratRoomCacheState.clientRatMouseTraps.Count; i++)
                if (ratRoomCacheState.clientRatMouseTraps[i] != null) UnityEngine.Object.Destroy(ratRoomCacheState.clientRatMouseTraps[i]);
            ratRoomCacheState.clientRatMouseTraps.Clear();
        }
    }
}
