using System;
using System.Collections.Generic;
using Dungeonator;
using HutongGames.PlayMaker;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static bool EnsureHiddenFloorSceneCache(Dungeon dungeon)
        {
            EtgMultiplayerPlugin plugin = Instance;
            int floor = plugin == null ? 0 : plugin.IsClient ? plugin.myFloor : plugin.hostFloorCounter;
            return HiddenFloorSceneCache.Shared.RefreshIfNeeded(dungeon, floor, Time.unscaledTime, false);
        }

        private static T[] HiddenFloorCandidates<T>() where T : Component
        {
            Dungeon dungeon = GameManager.HasInstance ? GameManager.Instance.Dungeon : null;
            return EnsureHiddenFloorSceneCache(dungeon)
                ? HiddenFloorSceneCache.Shared.Candidates<T>() : HiddenFloorSceneCache.Empty<T>.Items;
        }

        private static RoomHandler RemoteRoomAt(Peer remote, Dungeon dungeon)
        {
            if (remote == null || !remote.hasPos || dungeon == null || dungeon.data == null) return null;
            IntVector2 cell = new IntVector2(Mathf.FloorToInt(remote.netPos.x), Mathf.FloorToInt(remote.netPos.y));
            if (!dungeon.data.CheckInBoundsAndValid(cell.x, cell.y)) return null;
            return dungeon.data.GetAbsoluteRoomFromPosition(cell);
        }

        private static RoomHandler ResolveHiddenFloorRoom(Component comp, Dungeon dungeon)
        {
            if (comp == null || dungeon == null || dungeon.data == null) return null;
            RoomHandler room = comp.transform.position.GetAbsoluteRoom();
            if (room != null) return room;
            IntVector2 cell = new IntVector2(Mathf.FloorToInt(comp.transform.position.x),
                Mathf.FloorToInt(comp.transform.position.y));
            return dungeon.data.CheckInBoundsAndValid(cell.x, cell.y)
                ? dungeon.data.GetAbsoluteRoomFromPosition(cell) : null;
        }

        partial void TryWakeCrestDoorRoom(CrestOfferingFrame frame, ref CrestDoorBinding binding)
        {
            if (binding != null || IsClient || !hosting || !sessionStarted) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            CrestDoorController[] doors = HiddenFloorCandidates<CrestDoorController>();
            for (int i = 0; i < doors.Length; i++)
            {
                CrestDoorController door = doors[i];
                if (door == null || !door.gameObject.scene.IsValid()) continue;
                if (EnvironmentId(CrestDoorWire.EnvironmentKind, door) != frame.door) continue;
                Vector3 position = door.transform.position;
                if (Math.Abs(position.x - frame.x) > 1f / 16f || Math.Abs(position.y - frame.y) > 1f / 16f) continue;
                RoomHandler room = ResolveHiddenFloorRoom(door, gm.Dungeon);
                WakeHiddenFloorRoom(room, door.transform);
                RegisterCrestDoor(door, gm.Dungeon);
                CrestDoorBinding resolved = FindCrestDoor(new CrestDoorEvent { Id = frame.door, X = frame.x, Y = frame.y });
                if (resolved != null)
                {
                    binding = resolved;
                    return;
                }
            }
        }

        partial void CheckCrestOfferingRange(CrestDoorBinding binding, CrestOfferingFrame frame, Vector2 remotePos, ref bool rejected)
        {
            if (binding == null || binding.door == null) return;
            float doorSqrDist = (remotePos - new Vector2(frame.x, frame.y)).sqrMagnitude;
            float altarSqrDist = binding.door.AltarRigidbody != null
                ? (remotePos - binding.door.AltarRigidbody.UnitCenter).sqrMagnitude
                : -1f;
            float nativeDist = -1f;
            try
            {
                nativeDist = binding.door.GetDistanceToPoint(remotePos);
            }
            catch (Exception) { nativeDist = -1f; }
            rejected = !MasteryHiddenFloorRules.ShouldAcceptCrestOfferingRange(doorSqrDist, altarSqrDist, nativeDist);
        }

        private void TickHiddenFloorForLivingRemotes(GameManager gm)
        {
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                Peer remote;
                if (!TryLivingRemotePos(slot, out remote)) continue;
                hiddenFloorCache.RefreshIfNeeded(gm.Dungeon, hostFloorCounter, Time.unscaledTime, false);
                hiddenFloorWitness.ObserveLivingRemote();
                WakeOccupiedHiddenFloorRooms(gm.Dungeon);
                TickRemoteHiddenFloorEntries(gm, gm.Dungeon);
                return;
            }
            // No consumer until a living peer returns; don't carry partial stair dwell across the gap.
            if (hiddenFloorWitness.EndLivingRemotePeriod())
            {
                hiddenFloorEntryDwell.ClearAll();
            }
        }

        private void WakeOccupiedHiddenFloorRooms(Dungeon dungeon)
        {
            for (int i = 0; i < hiddenFloorCache.CrestDoors.Length; i++)
            {
                CrestDoorController door = hiddenFloorCache.CrestDoors[i];
                if (door == null || !door.gameObject.scene.IsValid()) continue;
                RoomHandler room = ResolveHiddenFloorRoom(door, dungeon);
                if (AnyLivingRemoteInRoom(room, dungeon))
                {
                    WakeHiddenFloorRoom(room, door.transform);
                    RegisterCrestDoor(door, dungeon);
                }
            }
            for (int i = 0; i < hiddenFloorCache.SecretInteractables.Length; i++)
            {
                SecretFloorInteractableController secret = hiddenFloorCache.SecretInteractables[i];
                if (secret == null || !secret.gameObject.scene.IsValid()) continue;
                RoomHandler room = secret.GetAbsoluteParentRoom() ?? ResolveHiddenFloorRoom(secret, dungeon);
                if (AnyLivingRemoteInRoom(room, dungeon))
                {
                    WakeHiddenFloorRoom(room, secret.transform);
                }
            }
            for (int i = 0; i < hiddenFloorCache.Fireplaces.Length; i++)
            {
                FireplaceController fp = hiddenFloorCache.Fireplaces[i];
                if (fp == null || !fp.gameObject.scene.IsValid()) continue;
                RoomHandler room = ResolveHiddenFloorRoom(fp, dungeon);
                if (AnyLivingRemoteInRoom(room, dungeon))
                {
                    WakeHiddenFloorRoom(room, fp.transform);
                    RegisterFireplaceBinding(fp, dungeon);
                }
            }
            for (int i = 0; i < hiddenFloorCache.RatTrapdoors.Length; i++)
            {
                ResourcefulRatMinesHiddenTrapdoor trapdoor = hiddenFloorCache.RatTrapdoors[i];
                if (trapdoor == null || !trapdoor.gameObject.scene.IsValid()) continue;
                RoomHandler room = ResolveHiddenFloorRoom(trapdoor, dungeon);
                if (AnyLivingRemoteInRoom(room, dungeon))
                {
                    WakeHiddenFloorRoom(room, trapdoor.transform);
                    BindRatTrapdoor(trapdoor);
                }
            }
            for (int i = 0; i < hiddenFloorCache.SellCells.Length; i++)
            {
                SellCellController sell = hiddenFloorCache.SellCells[i];
                if (sell == null || !sell.gameObject.scene.IsValid()) continue;
                RoomHandler room = sell.GetAbsoluteParentRoom() ?? ResolveHiddenFloorRoom(sell, dungeon);
                if (AnyLivingRemoteInRoom(room, dungeon))
                {
                    WakeHiddenFloorRoom(room, sell.transform);
                }
            }
            for (int i = 0; i < hiddenFloorCache.SimpleSecretSwitches.Length; i++)
            {
                SimpleSecretRoomTrigger sw = hiddenFloorCache.SimpleSecretSwitches[i];
                if (sw == null || !sw.gameObject.scene.IsValid()) continue;
                RoomHandler room = ResolveHiddenFloorRoom(sw, dungeon);
                if (AnyLivingRemoteInRoom(room, dungeon))
                {
                    WakeHiddenFloorRoom(room, sw.transform);
                }
            }
            for (int i = 0; i < hiddenFloorCache.BabyDragunJails.Length; i++)
            {
                BabyDragunJailController jail = hiddenFloorCache.BabyDragunJails[i];
                if (jail == null || !jail.gameObject.scene.IsValid()) continue;
                RoomHandler room = ResolveHiddenFloorRoom(jail, dungeon);
                if (AnyLivingRemoteInRoom(room, dungeon))
                {
                    WakeHiddenFloorRoom(room, jail.transform);
                }
            }
            for (int i = 0; i < hiddenFloorCache.DemonFaces.Length; i++)
            {
                DemonFaceController face = hiddenFloorCache.DemonFaces[i];
                if (face == null || !face.gameObject.scene.IsValid()) continue;
                RoomHandler room = ResolveHiddenFloorRoom(face, dungeon);
                if (AnyLivingRemoteInRoom(room, dungeon))
                {
                    WakeHiddenFloorRoom(room, face.transform);
                    EnsureDemonFaceWaterBinding(face, dungeon);
                }
            }
            if (dungeon != null && dungeon.data != null && dungeon.data.rooms != null)
            {
                for (int i = 0; i < dungeon.data.rooms.Count; i++)
                {
                    RoomHandler room = dungeon.data.rooms[i];
                    if (room == null || room.area == null) continue;
                    if (room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.SPECIAL
                        && room.area.PrototypeRoomName == "Black Market"
                        && AnyLivingRemoteInRoom(room, dungeon))
                    {
                        WakeHiddenFloorRoom(room, room.hierarchyParent);
                    }
                }
            }
        }

        private bool AnyLivingRemoteInRoom(RoomHandler room, Dungeon dungeon)
        {
            if (room == null) return false;
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                Peer remote;
                if (!remotePlayers.TryGetValue(slot, out remote) || remote == null || !remote.hasPos || remote.floor != hostFloorCounter)
                    continue;
                if (IsSlotDownOrDeadForMastery(slot)) continue;
                if (RemoteRoomAt(remote, dungeon) == room) return true;
            }
            return false;
        }

        private void WakeHiddenFloorRoom(RoomHandler room, Transform target)
        {
            if (room != null && room.SetRoomActive(true))
            {
                LogBoth("Woke hidden floor room " + room.GetRoomName() + " for remote interaction.");
            }
            Transform node = target;
            while (node != null)
            {
                if (!node.gameObject.activeSelf)
                {
                    node.gameObject.SetActive(true);
                }
                node = node.parent;
            }
        }

        private void TickRemoteHiddenFloorEntries(GameManager gm, Dungeon dungeon)
        {
            if (hostFloorLoading || hiddenFloorWitness.TransitionTriggered
                || settlementPending || settlementFinalized
                || HostResumeRosterPending || hostCheckpointBarrier != null || hostContinuationPending)
            {
                hiddenFloorEntryDwell.ClearAll();
                return;
            }

            uint abbeySeenMask = 0u;
            for (int i = 0; i < hiddenFloorCache.CrestDoors.Length; i++)
            {
                CrestDoorController door = hiddenFloorCache.CrestDoors[i];
                if (door == null || !door.gameObject.scene.IsValid()) continue;
                bool isOpen = MasteryCrestOpenField != null && (bool)MasteryCrestOpenField.GetValue(door);
                FsmBool cryo = MasteryCrestCryoField != null ? MasteryCrestCryoField.GetValue(door) as FsmBool : null;
                bool cryoLocked = cryo != null && cryo.Value;
                bool canTrigger = MasteryHiddenFloorRules.CanHostTriggerHiddenFloorTransition(
                    true, sessionStarted, cryoLocked, gm.IsLoadingLevel || hostFloorLoading, hiddenFloorWitness.TransitionTriggered);
                if (!canTrigger || !isOpen) continue;

                Vector2 stairsPos = door.specRigidbody != null ? door.specRigidbody.UnitCenter : (Vector2)door.transform.position;
                for (int slot = 1; slot <= MaxPeers; slot++)
                {
                    Peer remote;
                    if (!TryLivingRemotePos(slot, out remote)) continue;
                    float sqrDist = ((Vector2)remote.netPos - stairsPos).sqrMagnitude;
                    if (MasteryHiddenFloorRules.ShouldTriggerRemoteStairsEntry(canTrigger, isOpen, isOpen, false, sqrDist, 2.56f))
                    {
                        abbeySeenMask |= (1u << slot);
                        if (hiddenFloorEntryDwell.AddAbbey(slot, Time.unscaledDeltaTime) >= 0.45f)
                        {
                            hiddenFloorWitness.MarkTransitionTriggered();
                            Pixelator.Instance.FadeToBlack(0.5f);
                            GameManager.DoMidgameSave(GlobalDungeonData.ValidTilesets.CATHEDRALGEON);
                            gm.DelayedLoadCustomLevel(0.5f, "tt_cathedral");
                            LogBoth("REMOTE-HIDDEN-ENTRY Abbey triggered by slot=" + slot);
                            return;
                        }
                    }
                }
            }
            hiddenFloorEntryDwell.ClearUnseenAbbey(abbeySeenMask);

            uint secretStairsSeenMask = 0u;
            for (int i = 0; i < hiddenFloorCache.SecretInteractables.Length; i++)
            {
                SecretFloorInteractableController secret = hiddenFloorCache.SecretInteractables[i];
                if (secret == null || !secret.gameObject.scene.IsValid() || string.IsNullOrEmpty(secret.targetLevelName)) continue;
                bool validForUse = MasterySecretValidMethod != null && (bool)MasterySecretValidMethod.Invoke(secret, null);
                bool hasOpened = !secret.IsResourcefulRatPit
                    || (MasterySecretOpenedField != null && (bool)MasterySecretOpenedField.GetValue(secret));
                bool isLoading = MasterySecretLoadingField != null && (bool)MasterySecretLoadingField.GetValue(secret);
                FsmBool cryo = MasterySecretCryoField != null ? MasterySecretCryoField.GetValue(secret) as FsmBool : null;
                bool cryoLocked = cryo != null && cryo.Value;
                bool canTrigger = MasteryHiddenFloorRules.CanHostTriggerHiddenFloorTransition(
                    true, sessionStarted, cryoLocked, gm.IsLoadingLevel || hostFloorLoading, hiddenFloorWitness.TransitionTriggered);
                if (!canTrigger) continue;

                Vector2 entryPos = secret.specRigidbody != null ? secret.specRigidbody.UnitCenter : (Vector2)secret.transform.position;
                float maxSqrDist = secret.IsResourcefulRatPit ? 2.56f : 2.25f;
                for (int slot = 1; slot <= MaxPeers; slot++)
                {
                    Peer remote;
                    if (!TryLivingRemotePos(slot, out remote)) continue;
                    float sqrDist = ((Vector2)remote.netPos - entryPos).sqrMagnitude;
                    if (MasteryHiddenFloorRules.ShouldTriggerRemoteStairsEntry(canTrigger, validForUse, hasOpened, isLoading, sqrDist, maxSqrDist))
                    {
                        secretStairsSeenMask |= (1u << slot);
                        float dwell = hiddenFloorEntryDwell.AddSecretStairs(slot, Time.unscaledDeltaTime);
                        PlayerVitals vitals;
                        bool falling = playerVitals.TryGetValue(slot, out vitals) && vitals != null && (vitals.flags & 2) != 0;
                        float requiredDwell = falling ? 0f : (secret.IsResourcefulRatPit ? 0.25f : 0.45f);
                        if (dwell >= requiredDwell)
                        {
                            hiddenFloorWitness.MarkTransitionTriggered();
                            if (MasterySecretLoadingField != null) MasterySecretLoadingField.SetValue(secret, true);
                            Pixelator.Instance.FadeToBlack(0.35f);
                            gm.DelayedLoadCustomLevel(0.35f, secret.targetLevelName);
                            LogBoth("REMOTE-HIDDEN-ENTRY SecretFloor target=" + secret.targetLevelName + " slot=" + slot);
                            return;
                        }
                    }
                }
            }
            hiddenFloorEntryDwell.ClearUnseenSecretStairs(secretStairsSeenMask);

            if (dungeon.tileIndices != null && dungeon.tileIndices.tilesetId == GlobalDungeonData.ValidTilesets.CATACOMBGEON)
            {
                uint sellPitSeenMask = 0u;
                for (int i = 0; i < hiddenFloorCache.SellCells.Length; i++)
                {
                    SellCellController sell = hiddenFloorCache.SellCells[i];
                    if (sell == null || !sell.gameObject.scene.IsValid()) continue;
                    bool exploded = MasterySellExplodedField != null && (bool)MasterySellExplodedField.GetValue(sell);
                    bool grateBroken = sell.CellTopSprite == null
                        || (sell.CellTopSprite.CurrentSprite != null
                            && sell.CellTopSprite.CurrentSprite.name == sell.ExplodedSellSpriteName);
                    bool canTrigger = MasteryHiddenFloorRules.CanHostTriggerHiddenFloorTransition(
                        true, sessionStarted, false, gm.IsLoadingLevel || hostFloorLoading, hiddenFloorWitness.TransitionTriggered);
                    if (!canTrigger || !exploded || !grateBroken) continue;
                    if (sell.CellTopSprite != null) PublishSellPitState(sell, 3);

                    int w = MasterySellWidthMethod != null ? (int)MasterySellWidthMethod.Invoke(sell, null) : 3;
                    int h = MasterySellHeightMethod != null ? (int)MasterySellHeightMethod.Invoke(sell, null) : 3;
                    Vector3 basePos = sell.transform.position;
                    float minX = basePos.x + 1f;
                    float maxX = basePos.x + w;
                    float minY = basePos.y;
                    float maxY = basePos.y + h;

                    for (int slot = 1; slot <= MaxPeers; slot++)
                    {
                        Peer remote;
                        if (!TryLivingRemotePos(slot, out remote)) continue;
                        PlayerVitals vitals;
                        bool falling = playerVitals.TryGetValue(slot, out vitals) && vitals != null && (vitals.flags & 2) != 0;
                        if (MasteryHiddenFloorRules.ShouldTriggerRemotePitEntry(
                            canTrigger, exploded && grateBroken, true, true, false,
                            remote.netPos.x, remote.netPos.y, minX, maxX, minY, maxY))
                        {
                            sellPitSeenMask |= (1u << slot);
                            if (!falling)
                            {
                                if (hiddenFloorEntryDwell.AddSellPit(slot, Time.unscaledDeltaTime) < 2.0f) continue;
                            }
                            hiddenFloorEntryDwell.ClearSellPit(slot);
                            hiddenFloorWitness.MarkTransitionTriggered();
                            Pixelator.Instance.FadeToBlack(0.5f, false, 0.5f);
                            gm.DelayedLoadCustomLevel(0.5f, "tt_nakatomi");
                            LogBoth("REMOTE-HIDDEN-ENTRY RnGDept triggered by slot=" + slot + " falling=" + falling);
                            return;
                        }
                    }
                }
                hiddenFloorEntryDwell.ClearUnseenSellPit(sellPitSeenMask);
            }

            for (int i = 0; i < hiddenFloorCache.HellDragZones.Length; i++)
            {
                HellDragZoneController hell = hiddenFloorCache.HellDragZones[i];
                if (hell == null || !hell.gameObject.scene.IsValid()) continue;
                bool holeActive = MasteryHellHoleActiveField != null && (bool)MasteryHellHoleActiveField.GetValue(hell);
                bool hasVisited = GameStatsManager.HasInstance
                    && GameStatsManager.Instance.GetPlayerStatValue(TrackedStats.TIMES_REACHED_BULLET_HELL) >= 1f;
                bool paradoxUnlockDrag = gm.PrimaryPlayer != null
                    && gm.PrimaryPlayer.characterIdentity == PlayableCharacters.Eevee
                    && GameStatsManager.HasInstance
                    && GameStatsManager.Instance.AllCorePastsBeaten()
                    && !GameStatsManager.Instance.GetFlag(GungeonFlags.GUNSLINGER_UNLOCKED);
                bool firstTimeEligible = (!hasVisited || paradoxUnlockDrag)
                    && hell.specRigidbody != null && hell.specRigidbody.OnEnterTrigger != null;
                FsmBool cryo = MasteryHellCryoField != null ? MasteryHellCryoField.GetValue(hell) as FsmBool : null;
                bool cryoLocked = cryo != null && cryo.Value;
                bool canTrigger = MasteryHiddenFloorRules.CanHostTriggerHiddenFloorTransition(
                    true, sessionStarted, cryoLocked, gm.IsLoadingLevel || hostFloorLoading, hiddenFloorWitness.TransitionTriggered);
                if (!canTrigger) continue;

                Vector2 holePos = (holeActive && hell.HoleObject != null)
                    ? (Vector2)hell.HoleObject.transform.position
                    : (hell.specRigidbody != null ? hell.specRigidbody.UnitCenter : (Vector2)hell.transform.position);
                for (int slot = 1; slot <= MaxPeers; slot++)
                {
                    Peer remote;
                    if (!TryLivingRemotePos(slot, out remote)) continue;
                    float sqrDist = ((Vector2)remote.netPos - holePos).sqrMagnitude;
                    if (MasteryHiddenFloorRules.ShouldTriggerRemoteHellEntry(
                        canTrigger, holeActive, !firstTimeEligible, sqrDist, 6.25f))
                    {
                        hiddenFloorWitness.MarkTransitionTriggered();
                        if (MasteryHellHoleActiveField != null) MasteryHellHoleActiveField.SetValue(hell, false);
                        Pixelator.Instance.FadeToBlack(0.5f);
                        GameManager.DoMidgameSave(GlobalDungeonData.ValidTilesets.HELLGEON);
                        gm.DelayedLoadNextLevel(0.5f);
                        LogBoth("REMOTE-HIDDEN-ENTRY BulletHell triggered by slot=" + slot);
                        return;
                    }
                }
            }
        }

        private bool TryLivingRemotePos(int slot, out Peer remote)
        {
            if (!remotePlayers.TryGetValue(slot, out remote) || remote == null || !remote.hasPos
                || remote.floor != hostFloorCounter || remote.lastRx >= PeerTimeout
                || Time.unscaledTime - remote.lastPacketTime > 1.5f)
            {
                remote = null;
                return false;
            }
            if (IsSlotDownOrDeadForMastery(slot)) return false;
            return true;
        }

        private static void EnsureDemonFaceWaterBinding(DemonFaceController face, Dungeon dungeon)
        {
            if (face == null || dungeon == null) return;
            for (int i = 0; i < demonFaceWaterBindings.Count; i++)
            {
                DemonFaceWaterBinding existing = demonFaceWaterBindings[i];
                if (existing != null && existing.Face == face && existing.Dungeon == dungeon) return;
            }
            demonFaceWaterBindings.Add(new DemonFaceWaterBinding
            {
                Face = face,
                Dungeon = dungeon,
                Id = EnvironmentId(DemonFaceWaterWire.EnvironmentKind, face)
            });
        }

        private static bool SharedRatSolutionHashPrefix(ref int __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !MasteryHiddenFloorRules.ShouldUseSharedRatSolutionHash(
                plugin.sessionStarted, plugin.wireSessionId != Guid.Empty))
            {
                return true;
            }
            __result = MasteryHiddenFloorRules.ComputeSharedRatSolutionHash(plugin.wireSessionId.ToByteArray());
            return false;
        }

        private static bool DemonFaceWaterBeamPrefix(DemonFaceController __instance, BasicBeamController __0)
        {
            if (__instance == null || __0 == null) return true;
            EtgMultiplayerPlugin plugin = Instance;
            bool hasWater = __0.projectile != null
                && (__0.projectile.damageTypes | CoreDamageTypes.Water) == __0.projectile.damageTypes;
            if (MasteryHiddenFloorRules.ShouldInterceptClientDemonFaceWaterBeam(
                plugin != null && plugin.IsClient, plugin != null && plugin.sessionStarted, hasWater))
            {
                SubmitDemonFaceWater(__instance);
                return false;
            }
            return true;
        }

        private static void WakeDemonFaceBeforeWaterRequestPrefix(EtgMultiplayerPlugin __instance, DemonFaceWaterEvent value)
        {
            if (__instance == null) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            bool alreadyBound = false;
            for (int i = 0; i < demonFaceWaterBindings.Count; i++)
            {
                DemonFaceWaterBinding binding = demonFaceWaterBindings[i];
                if (binding != null && binding.Face != null && binding.Dungeon == gm.Dungeon && binding.Id == value.Id)
                {
                    alreadyBound = true;
                    break;
                }
            }
            if (!MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted, alreadyBound))
            {
                return;
            }
            DemonFaceController[] faces = HiddenFloorCandidates<DemonFaceController>();
            for (int i = 0; i < faces.Length; i++)
            {
                DemonFaceController face = faces[i];
                if (face == null || !face.gameObject.scene.IsValid()) continue;
                if (EnvironmentId(DemonFaceWaterWire.EnvironmentKind, face) != value.Id) continue;
                RoomHandler room = ResolveHiddenFloorRoom(face, gm.Dungeon);
                __instance.WakeHiddenFloorRoom(room, face.transform);
                EnsureDemonFaceWaterBinding(face, gm.Dungeon);
                return;
            }
        }

        private static void WakeSleepingShrinePostfix(EtgMultiplayerPlugin __instance, Component __result)
        {
            if (__instance == null || __instance.IsClient || !__instance.hosting || !__instance.sessionStarted
                || __result == null || __result.gameObject.activeInHierarchy)
            {
                return;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            __instance.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(__result, gm.Dungeon), __result.transform);
        }

        private static bool DemonFaceCoopEntryPrefix(DemonFaceController __instance, SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || __0 == null || plugin == null || !plugin.sessionStarted) return true;
            if (DemonFaceHandleEjectionMethod == null) return true;
            PlayerController player = __0.GetComponent<PlayerController>();
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (player == null || gm == null || gm.PrimaryPlayer != player || gm.Dungeon == null || gm.Dungeon.data == null)
                return true;
            int localCurse = 0;
            try { localCurse = PlayerStats.GetTotalCurse(); }
            catch (Exception) { }
            bool localQualified = (player.carriedConsumables != null
                    && player.carriedConsumables.Currency >= __instance.RequiredCurrency)
                || (float)localCurse >= __instance.RequiredCurse;
            if (localQualified) return true;

            float teamCurse = (float)localCurse;
            int localSlot = plugin.IsClient ? plugin.mySlot : 0;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (slot == localSlot) continue;
                if (!plugin.IsClient)
                {
                    if (!plugin.CoopSlotConnected(slot)) continue;
                }
                else if (slot != 0)
                {
                    Peer remote;
                    if (!plugin.remotePlayers.TryGetValue(slot, out remote) || remote == null || remote.lastRx >= PeerTimeout)
                        continue;
                }
                PlayerVitals vitals;
                if (plugin.playerVitals.TryGetValue(slot, out vitals) && vitals != null)
                {
                    teamCurse += (float)vitals.curse;
                }
            }

            bool teammateInBlackMarket = false;
            int expectedFloor = plugin.IsClient ? plugin.myFloor : plugin.hostFloorCounter;
            foreach (KeyValuePair<int, Peer> kv in plugin.remotePlayers)
            {
                int slot = kv.Key;
                Peer remote = kv.Value;
                if (remote == null || !remote.hasPos || remote.floor != expectedFloor
                    || plugin.IsRemoteSlotDownForRatTheft(slot))
                {
                    continue;
                }
                RoomHandler peerRoom = RemoteRoomAt(remote, gm.Dungeon);
                if (peerRoom != null && peerRoom.area != null
                    && peerRoom.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.SPECIAL
                    && peerRoom.area.PrototypeRoomName == "Black Market")
                {
                    teammateInBlackMarket = true;
                    break;
                }
            }

            if (!MasteryHiddenFloorRules.ShouldAllowCoopDemonFaceEntry(
                plugin.sessionStarted, localQualified, teamCurse, __instance.RequiredCurse, teammateInBlackMarket))
            {
                return true;
            }
            List<PlayerController> contained = DemonFaceContainedPlayersField != null
                ? DemonFaceContainedPlayersField.GetValue(__instance) as List<PlayerController> : null;
            if (contained != null && !contained.Contains(player))
            {
                contained.Add(player);
            }
            gm.Dungeon.StartCoroutine((System.Collections.IEnumerator)DemonFaceHandleEjectionMethod.Invoke(
                __instance, new object[] { player, true }));
            return false;
        }
    }
}
