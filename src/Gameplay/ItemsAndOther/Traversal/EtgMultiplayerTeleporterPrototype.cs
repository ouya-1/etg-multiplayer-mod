using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte TeleporterSynergy = 1;
        private const byte TeleporterInCombat = 2;
        private const byte TeleporterRoom = 0;
        private const byte TeleporterNone = 1;
        private const byte TeleporterEye = 2;
        private const byte TeleporterNextFloor = 3;
        private const byte TeleporterSewer = 4;
        private const byte TeleporterCathedral = 5;
        private const byte TeleporterFlash = 6;
        private const byte TeleporterDestinationMask = 7;
        private const byte TeleporterHalfCooldown = 8;
        private static readonly MethodInfo TeleporterNativeEffect = AccessTools.Method(typeof(TeleporterPrototypeItem), "PlayTeleporterEffect");
        private static readonly MethodInfo TeleporterNativeSingle = AccessTools.Method(typeof(TeleporterPrototypeItem), "TelefragRandomEnemy");
        private static readonly MethodInfo TeleporterNativeRoom = AccessTools.Method(typeof(TeleporterPrototypeItem), "TelefragRoom");
        private sealed class TeleporterPrototypeResultLatchCore
        {
            // The untouched result means Room (zero); an explicit reset means None.
            private byte pendingTeleporterResult;
            public byte Result { get { return pendingTeleporterResult; } }

            public void ClearDestination() { pendingTeleporterResult = TeleporterNone; }
            public void SelectNextFloor() { pendingTeleporterResult = TeleporterNextFloor; }
            public void SelectEye() { pendingTeleporterResult = TeleporterEye; }
            public void SelectSecretFloor(bool sewer)
            {
                pendingTeleporterResult = sewer ? TeleporterSewer : TeleporterCathedral;
            }
            public void MarkHalfCooldown() { pendingTeleporterResult |= TeleporterHalfCooldown; }
            public void SelectRoom()
            {
                pendingTeleporterResult = (byte)(TeleporterRoom | (pendingTeleporterResult & TeleporterHalfCooldown));
            }
        }

        private readonly TeleporterPrototypeResultLatchCore teleporterResultLatch = new TeleporterPrototypeResultLatchCore();
        private byte pendingTeleporterResult { get { return teleporterResultLatch.Result; } }
        private uint teleporterTelefragOrdinal;
        private readonly List<ulong> teleporterFlashApplied = new List<ulong>();

        internal sealed class TeleporterUse
        {
            public TeleporterPrototypeItem Item;
            public float DamageCooldown;
            public PlayerController Player;
            public IEnumerator Movement;
            public bool Moved, ReceiptPending;
        }

        private readonly Dictionary<uint, TeleporterUse> teleporterUses = new Dictionary<uint, TeleporterUse>();
        private TeleporterUse teleporterApplyingUse;

        public static void TeleporterMovementStarted(PlayerController __instance, IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.teleporterApplyingUse != null
                && plugin.teleporterApplyingUse.Player == __instance)
                plugin.teleporterApplyingUse.Movement = __result;
        }

        public static IEnumerable<CodeInstruction> TeleporterMovementTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (CodeInstruction instruction in instructions)
            {
                yield return instruction;
                MethodInfo method = instruction.operand as MethodInfo;
                if (method != null && method.DeclaringType == typeof(SpeculativeRigidbody)
                    && method.Name == "set_Position")
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Call,
                        AccessTools.Method(typeof(EtgMultiplayerPlugin), "TeleporterMovementApplied"));
                }
            }
        }

        public static void TeleporterMovementApplied(object movement)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            foreach (TeleporterUse use in plugin.teleporterUses.Values)
                if (ReferenceEquals(use.Movement, movement)) use.Moved = true;
        }

        private IEnumerator ConfirmTeleporterMovement(PendingActiveItemRequest pending, TeleporterUse use)
        {
            // A native position write is the proof; the presentation clock may be paused.
            TeleporterUse current;
            while (teleporterUses.TryGetValue(pending.ordinal, out current) && ReferenceEquals(current, use))
            {
                if (use.Moved && HasManualPeer)
                {
                    SendActiveItemReceipt(pending, 1);
                    // Sending may synchronously retire a binding. Never consume a
                    // replacement use that happens to have the same ordinal.
                    if (!teleporterUses.TryGetValue(pending.ordinal, out current) || !ReferenceEquals(current, use))
                        yield break;
                    if (ActiveItemAckLookup(mySlot, pending.ordinal) != null)
                    {
                        teleporterUses.Remove(pending.ordinal);
                        yield break;
                    }
                }
                yield return null;
            }
        }

        public static bool TeleporterCooldownPrefix(TeleporterPrototypeItem __instance, PlayerController user)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient
                || user != GameManager.Instance.PrimaryPlayer) return true;
            TeleporterUse use;
            if (plugin.teleporterUses.TryGetValue(plugin.activeEffectsState.activeItemUseOrdinal, out use) && use.Item == __instance)
                use.DamageCooldown = __instance.CurrentDamageCooldown;
            return false;
        }

        private RoomHandler PickTeleporterDestination(TeleporterPrototypeItem item, RoomHandler from, byte flags)
        {
            teleporterResultLatch.ClearDestination();
            if (from.CompletelyPreventLeaving) return null;
            Dungeon dungeon = GameManager.Instance.Dungeon;
            GlobalDungeonData.ValidTilesets tileset = dungeon.tileIndices.tilesetId;
            float chance = UnityEngine.Random.value;
            bool synergy = (flags & TeleporterSynergy) != 0;
            RoomHandler target = null;
            if (chance < item.ChanceToGoToNextFloor)
            {
                if (tileset != GlobalDungeonData.ValidTilesets.FORGEGEON && tileset != GlobalDungeonData.ValidTilesets.HELLGEON)
                    teleporterResultLatch.SelectNextFloor();
            }
            else if (chance < item.ChanceToGoToNextFloor + item.ChanceToGoToEyeballRoom
                && (flags & TeleporterInCombat) == 0)
            {
                teleporterResultLatch.SelectEye();
                if (synergy) teleporterResultLatch.MarkHalfCooldown();
            }
            else if (chance < item.ChanceToGoToNextFloor + item.ChanceToGoToEyeballRoom + item.ChanceToGoToSpecialRoom)
            {
                List<RoomHandler> rooms = new List<RoomHandler>(dungeon.data.rooms).Shuffle();
                foreach (RoomHandler room in rooms)
                    if (room.IsSecretRoom) target = room;
                if (target == null)
                    foreach (RoomHandler room in rooms)
                        if (room.IsShop || room.IsSecretRoom || room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.REWARD)
                        {
                            if (room.IsSecretRoom)
                                room.secretRoomManager.HandleDoorBrokenOpen(room.secretRoomManager.doorObjects[0]);
                            target = room;
                            break;
                        }
                if (synergy) teleporterResultLatch.MarkHalfCooldown();
            }
            else if (chance < item.ChanceToGoToNextFloor + item.ChanceToGoToEyeballRoom
                + item.ChanceToGoToSpecialRoom + item.ChanceToGoToBossFoyer)
            {
                target = ChestTeleporterItem.FindBossFoyer();
                if (synergy) teleporterResultLatch.MarkHalfCooldown();
            }
            else if (chance < item.ChanceToGoToNextFloor + item.ChanceToGoToEyeballRoom
                + item.ChanceToGoToSpecialRoom + item.ChanceToGoToSecretFloor
                && (tileset == GlobalDungeonData.ValidTilesets.CASTLEGEON || tileset == GlobalDungeonData.ValidTilesets.GUNGEON))
            {
                teleporterResultLatch.SelectSecretFloor(tileset == GlobalDungeonData.ValidTilesets.CASTLEGEON);
            }
            else
            {
                List<RoomHandler> rooms = new List<RoomHandler>(dungeon.data.rooms).Shuffle();
                foreach (RoomHandler room in rooms)
                    if ((room.area.PrototypeRoomNormalSubcategory != PrototypeDungeonRoom.RoomNormalSubCategory.TRAP
                        && room.IsStandardRoom && room.EverHadEnemies)
                        || room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.REWARD || room.IsShop)
                    {
                        target = room;
                        break;
                    }
            }
            if (target != null) teleporterResultLatch.SelectRoom();
            return target;
        }

        private IEnumerator TeleporterRemoteTelefrag(TeleporterPrototypeItem item, RoomHandler target, int slot,
            uint ordinal, bool allEnemies)
        {
            if (!(target.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.NORMAL
                && target.area.PrototypeRoomNormalSubcategory == PrototypeDungeonRoom.RoomNormalSubCategory.COMBAT)
                && !target.area.IsProceduralRoom) yield break;

            // Native movement lands at 0.6s and telefrag samples enemies at 1.5s.
            // HostEscapeWorldHalf already confirmed the landing and its owner.
            int generation = activeEffectsState.activeItemAnswerGeneration;
            var incarnation = activeEffectsState.activeItemAnswerIncarnation[slot];
            yield return new WaitForSeconds(0.9f);
            Peer owner;
            if (generation != activeEffectsState.activeItemAnswerGeneration
                || !ActiveItemAuthorityFlow.TryPeerBySlot(this, slot, out owner)
                || owner.incarnationId != incarnation) yield break;
            if (!target.HasActiveEnemies(RoomHandler.ActiveEnemyType.All)) yield break;
            CombatHitScopeCore.EffectFrame previousEffect = combatHitScope.CaptureEffect();
            uint previousOrdinal = teleporterTelefragOrdinal;
            combatHitScope.BeginEffect(slot);
            combatHitScope.DescribeEffect("profile=7 item=" + item.PickupObjectId + " ordinal=" + ordinal);
            teleporterTelefragOrdinal = ordinal;
            try
            {
                (allEnemies ? TeleporterNativeRoom : TeleporterNativeSingle).Invoke(item, new object[] { target });
            }
            finally
            {
                combatHitScope.RestoreEffect(previousEffect);
                teleporterTelefragOrdinal = previousOrdinal;
            }
        }

        private void PlayRemoteTeleporterEffect(TeleporterPrototypeItem item, PlayerController local)
        {
            TeleporterNativeEffect.Invoke(item, new object[] { local });
        }

        private IEnumerator EnterRemoteTeleporterEye(PlayerController local, RoomHandler room)
        {
            GameManager manager = GameManager.Instance;
            if (!sessionStarted || manager == null || manager.Dungeon == null || local == null || room == null) yield break;
            uint epoch = sessionEpoch;
            int floor = IsClient ? myFloor : hostFloorCounter;
            Dungeon dungeon = manager.Dungeon;
            yield return new WaitForSeconds(0.25f);
            manager = GameManager.Instance;
            if (!sessionStarted || epoch != sessionEpoch || floor != (IsClient ? myFloor : hostFloorCounter)
                || manager == null || manager.IsLoadingLevel || manager.Dungeon == null || !ReferenceEquals(dungeon, manager.Dungeon)
                || local == null) yield break;
            local.WarpToPoint((room.area.basePosition + new IntVector2(12, 4)).ToVector2());
            if (GameManager.Instance.CurrentGameType == GameManager.GameType.COOP_2_PLAYER)
                GameManager.Instance.GetOtherPlayer(local).ReuniteWithOtherPlayer(local);
        }

        public static IEnumerable<CodeInstruction> TeleporterTelefragTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (CodeInstruction original in instructions)
            {
                CodeInstruction instruction = new CodeInstruction(original);
                MethodInfo method = instruction.operand as MethodInfo;
                bool flash = method != null && method.DeclaringType == typeof(Pixelator) && method.Name == "FadeToColor";
                if (flash || (method != null && method.DeclaringType == typeof(UnityEngine.Object)
                    && method.Name == "Instantiate" && method.ReturnType == typeof(GameObject)
                    && method.GetParameters().Length == 3))
                {
                    CodeInstruction item = new CodeInstruction(OpCodes.Ldarg_0);
                    item.labels.AddRange(instruction.labels);
                    item.blocks.AddRange(instruction.blocks);
                    instruction.labels.Clear();
                    instruction.blocks.Clear();
                    yield return item;
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin),
                        flash ? "TeleporterTelefragFlash" : "TeleporterInstantiateTelefrag");
                }
                yield return instruction;
            }
        }

        public static GameObject TeleporterInstantiateTelefrag(GameObject prefab, Vector3 position, Quaternion rotation,
            TeleporterPrototypeItem item)
        {
            GameObject effect = UnityEngine.Object.Instantiate(prefab, position, rotation);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && plugin.hosting && !plugin.IsClient)
            {
                Vector3 at = effect.transform.position;
                plugin.playerItemPoofQueue.Enqueue(new PlayerItemPoofWire.Record {
                    itemId = (uint)item.PickupObjectId, eventSeq = plugin.itemPoofCaptureCounter.AllocateSequence(),
                    field = "TelefragVFXPrefab", x = at.x, y = at.y, z = at.z
                });
                plugin.itemPoofCaptureCounter.RecordEnqueued();
            }
            return effect;
        }

        public static void TeleporterTelefragFlash(Pixelator pixelator, float duration, Color color, bool reverse, float hold,
            TeleporterPrototypeItem item)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.applyingEffectSlot <= 0)
            {
                pixelator.FadeToColor(duration, color, reverse, hold);
                return;
            }
            Peer peer;
            if (plugin.remotePlayers.TryGetValue(plugin.applyingEffectSlot, out peer))
            {
                byte[] packet = plugin.BuildActiveItemUsedPacket(plugin.applyingEffectSlot, item.PickupObjectId,
                    plugin.teleporterTelefragOrdinal, ActiveProfileEscape, Vector2.zero,
                    ActiveItemResultExecuted, ActiveItemReasonNone);
                if (packet == null) return;
                packet[27] = TeleporterFlash;
                plugin.SendWorldPacket(packet, peer.handle);
            }
        }
    }
}
