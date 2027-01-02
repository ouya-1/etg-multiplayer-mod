using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcWinchesterChest
        {
            public bool spawned, open, broken, taken, presenting, presented, resumePresentation;
            public bool rainbow, glitch, secretRevealed, locked, lockBroken, sealedChest, preventFuse;
            public bool forceDropForRainbow, rainbowHighFirst;
            public byte template;
            public int identifier, chestType, spewedContents;
            public float magnificence;
            public Vector3 position;
            public List<int> contentIds, forceContentIds = new List<int>();
            public readonly List<NpcWinchesterChestItem> ground = new List<NpcWinchesterChestItem>();
            public Chest chest;
            public GameObject dungeon;
        }

        private sealed class NpcWinchesterChestItem
        {
            public PickupState state;
            public Vector3 position;
            public PickupObject pickup;
            public bool mimic, ignoredByRat, clearIgnoredByRatOnPickup;
        }

        [ThreadStatic] private static NpcWinchesterChest npcWinchesterChestInitializing;
        private static readonly FieldInfo NpcWinchesterSecretRevealed = AccessTools.Field(typeof(Chest), "m_secretRainbowRevealed");
        private static readonly FieldInfo NpcWinchesterForceRainbowDrop = AccessTools.Field(typeof(Chest), "m_forceDropOkayForRainbowRun");

        private void InstallNpcWinchesterChestRecoveryHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(Chest), "Initialize"),
                transpiler: new HarmonyMethod(hooks, "NpcWinchesterChestInitializeTranspiler") { priority = Priority.Last });
            harmony.Patch(AccessTools.Method(typeof(Chest), "BecomeRainbowChest"),
                transpiler: new HarmonyMethod(hooks, "NpcWinchesterChestInitializeTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(Chest), "PresentItem"),
                postfix: new HarmonyMethod(hooks, "NpcWinchesterChestPresenting"));
            harmony.Patch(AccessTools.Method(typeof(Chest), "SpewContentsOntoGround"),
                postfix: new HarmonyMethod(hooks, "NpcWinchesterChestPresented"));
            harmony.Patch(AccessTools.Method(typeof(Chest), "DetermineContents"),
                prefix: new HarmonyMethod(hooks, "NpcWinchesterChestContentsPrefix"));
        }

        private static void TrackNpcWinchesterChest(Chest chest, Chest prefab, RoomHandler room)
        {
            if (Instance == null || !Instance.sessionStarted || chest == null || !IsNpcPersonalReward(chest)) return;
            NpcWinchesterGame game = Instance.FindNpcWinchesterGame(NetworkRoomKey(room.area.basePosition));
            if (game == null) return;
            byte template = 0;
            for (byte candidate = 0; candidate <= 5; candidate++)
                if (NpcPersonalChestTemplate(candidate) == prefab) template = candidate;
            game.rewardChest = new NpcWinchesterChest {
                spawned = true, template = template, chest = chest,
                dungeon = GameManager.Instance.Dungeon.gameObject };
        }

        private static NpcWinchesterChest FindNpcWinchesterChest(Chest chest)
        {
            if (Instance == null || !Instance.sessionStarted || chest == null) return null;
            RoomHandler room = (RoomHandler)NpcPersonalNativeRoom.GetValue(chest);
            if (room == null) return null;
            NpcWinchesterGame game = Instance.FindNpcWinchesterGame(NetworkRoomKey(room.area.basePosition));
            return game != null && game.rewardChest != null && game.rewardChest.chest == chest
                ? game.rewardChest : null;
        }

        private static void TrackNpcWinchesterChestLoot(Chest chest, int count, List<DebrisObject> spawned)
        {
            NpcWinchesterChest runtime = FindNpcWinchesterChest(chest);
            if (runtime == null) return;
            runtime.spewedContents += count;
            foreach (DebrisObject debris in spawned)
            {
                PickupObject pickup = debris == null ? null : debris.GetComponentInChildren<PickupObject>();
                if (pickup != null) runtime.ground.Add(new NpcWinchesterChestItem { pickup = pickup });
            }
        }

        private static void NpcWinchesterChestPresenting(Chest __instance)
        {
            NpcWinchesterChest runtime = FindNpcWinchesterChest(__instance);
            if (runtime != null) runtime.presenting = true;
        }

        private static void NpcWinchesterChestPresented(Chest __instance)
        {
            NpcWinchesterChest runtime = FindNpcWinchesterChest(__instance);
            if (runtime == null) return;
            runtime.presenting = false;
            runtime.presented = true;
            Instance.PersistClientRecovery();
        }

        private static bool NpcWinchesterChestContentsPrefix(Chest __instance)
        {
            NpcWinchesterChest runtime = FindNpcWinchesterChest(__instance);
            return runtime == null || runtime.contentIds == null || runtime.contentIds.Count == 0 || __instance.IsBroken;
        }

        private static NpcWinchesterChest CaptureNpcWinchesterChest(NpcWinchesterChest runtime)
        {
            if (runtime == null) return null;
            NpcWinchesterChest saved = new NpcWinchesterChest {
                spawned = runtime.spawned, template = runtime.template, open = runtime.open,
                broken = runtime.broken, taken = runtime.taken, presenting = runtime.presenting,
                presented = runtime.presented,
                position = runtime.position, spewedContents = runtime.spewedContents,
                contentIds = runtime.contentIds == null ? null : new List<int>(runtime.contentIds),
                forceContentIds = new List<int>(runtime.forceContentIds), rainbow = runtime.rainbow,
                glitch = runtime.glitch, identifier = runtime.identifier, chestType = runtime.chestType,
                magnificence = runtime.magnificence, secretRevealed = runtime.secretRevealed,
                locked = runtime.locked, lockBroken = runtime.lockBroken, sealedChest = runtime.sealedChest,
                preventFuse = runtime.preventFuse, forceDropForRainbow = runtime.forceDropForRainbow,
                rainbowHighFirst = runtime.rainbowHighFirst };
            Chest chest = runtime.chest;
            if (chest != null)
            {
                saved.position = chest.transform.position;
                saved.open = chest.IsOpen; saved.broken = chest.IsBroken; saved.taken = chest.pickedUp;
                saved.rainbow = chest.IsRainbowChest; saved.glitch = chest.IsGlitched;
                saved.identifier = (int)chest.ChestIdentifier; saved.chestType = (int)chest.ChestType;
                saved.magnificence = chest.GeneratedMagnificence;
                saved.locked = chest.IsLocked; saved.lockBroken = chest.IsLockBroken;
                saved.sealedChest = chest.IsSealed; saved.preventFuse = chest.PreventFuse;
                saved.secretRevealed = (bool)NpcWinchesterSecretRevealed.GetValue(chest);
                saved.forceDropForRainbow = (bool)NpcWinchesterForceRainbowDrop.GetValue(chest);
                saved.rainbowHighFirst = chest.lootTable.overrideItemQualities != null
                    && chest.lootTable.overrideItemQualities.Count > 0
                    && chest.lootTable.overrideItemQualities[0] == PickupObject.ItemQuality.S;
                saved.forceContentIds = new List<int>(chest.forceContentIds);
                saved.contentIds = chest.contents == null ? null : chest.contents.ConvertAll(item => item.PickupObjectId);
                if (chest.IsOpen && !runtime.presented && chest.contents != null) saved.presenting = true;
            }
            else if (runtime.spawned) saved.taken = true;
            foreach (NpcWinchesterChestItem item in runtime.ground)
            {
                PickupObject pickup = item.pickup;
                if (pickup == null) continue;
                if (pickup is Gun || pickup is PassiveItem || pickup is PlayerItem)
                {
                    if (NpcPersonalSource(pickup) == null) continue;
                }
                FieldInfo picked = AccessTools.Field(pickup.GetType(), "m_pickedUp")
                    ?? AccessTools.Field(pickup.GetType(), "m_hasBeenPickedUp");
                if (picked != null && (bool)picked.GetValue(pickup)) continue;
                PickupState state = CaptureNpcPersonalGroundState(pickup);
                if (state != null) saved.ground.Add(new NpcWinchesterChestItem {
                    state = state, position = pickup.transform.position,
                    mimic = pickup.GetComponent<MimicGunMimicModifier>() != null,
                    ignoredByRat = pickup.IgnoredByRat,
                    clearIgnoredByRatOnPickup = pickup.ClearIgnoredByRatFlagOnPickup });
            }
            return saved;
        }

        private static void WriteNpcWinchesterChest(BinaryWriter writer, NpcWinchesterChest saved, RecoveryPickupRefs refs = null)
        {
            writer.Write(saved != null);
            if (saved == null) return;
            writer.Write(saved.spawned); writer.Write(saved.open); writer.Write(saved.broken); writer.Write(saved.taken);
            writer.Write(saved.presenting); writer.Write(saved.template);
            writer.Write(saved.position.x); writer.Write(saved.position.y); writer.Write(saved.position.z);
            writer.Write(saved.rainbow); writer.Write(saved.glitch); writer.Write(saved.secretRevealed);
            writer.Write(saved.locked); writer.Write(saved.lockBroken); writer.Write(saved.sealedChest);
            writer.Write(saved.preventFuse); writer.Write(saved.forceDropForRainbow); writer.Write(saved.rainbowHighFirst);
            writer.Write(saved.identifier); writer.Write(saved.chestType); writer.Write(saved.magnificence);
            writer.Write(saved.spewedContents);
            writer.Write(saved.contentIds == null ? -1 : saved.contentIds.Count);
            if (saved.contentIds != null)
                foreach (int id in saved.contentIds) writer.Write(refs == null ? id : refs.WriteId(id));
            writer.Write(saved.forceContentIds.Count);
            foreach (int id in saved.forceContentIds) writer.Write(refs == null ? id : refs.WriteId(id));
            writer.Write(saved.ground.Count);
            foreach (NpcWinchesterChestItem item in saved.ground)
            {
                byte[] state = EncodeRecoveryPickupState(item.state, refs);
                writer.Write(state.Length); writer.Write(state);
                writer.Write(item.position.x); writer.Write(item.position.y); writer.Write(item.position.z);
                writer.Write(item.mimic);
                writer.Write(item.ignoredByRat); writer.Write(item.clearIgnoredByRatOnPickup);
            }
        }

        private static NpcWinchesterChest ReadNpcWinchesterChest(BinaryReader reader, RecoveryPickupRefs refs = null)
        {
            if (!reader.ReadBoolean()) return null;
            NpcWinchesterChest saved = new NpcWinchesterChest {
                spawned = reader.ReadBoolean(), open = reader.ReadBoolean(), broken = reader.ReadBoolean(),
                taken = reader.ReadBoolean(), presenting = reader.ReadBoolean(), template = reader.ReadByte(),
                position = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()),
                rainbow = reader.ReadBoolean(), glitch = reader.ReadBoolean(), secretRevealed = reader.ReadBoolean(),
                locked = reader.ReadBoolean(), lockBroken = reader.ReadBoolean(), sealedChest = reader.ReadBoolean(),
                preventFuse = reader.ReadBoolean(), forceDropForRainbow = reader.ReadBoolean(),
                rainbowHighFirst = reader.ReadBoolean(), identifier = reader.ReadInt32(), chestType = reader.ReadInt32(),
                magnificence = reader.ReadSingle(), spewedContents = reader.ReadInt32() };
            RequireRecovery(saved.template <= 5 && saved.identifier >= 0 && saved.identifier <= 2
                && saved.chestType >= 0 && saved.chestType <= 2 && saved.spewedContents >= 0
                && IsFinite(saved.position.x) && IsFinite(saved.position.y) && IsFinite(saved.position.z)
                && IsFinite(saved.magnificence), "Invalid Winchester chest state.");
            int count = reader.ReadInt32();
            RequireRecovery(count >= -1 && count <= (reader.BaseStream.Length - reader.BaseStream.Position) / 4,
                "Invalid Winchester chest contents.");
            if (count >= 0)
            {
                saved.contentIds = new List<int>();
                for (int index = 0; index < count; index++)
                {
                    int id = reader.ReadInt32();
                    if (refs != null) id = refs.ReadId(id);
                    RequireRecovery(id >= 0 && id <= ushort.MaxValue, "Invalid Winchester chest content.");
                    saved.contentIds.Add(id);
                }
            }
            count = reader.ReadInt32();
            RequireRecovery(count >= 0 && count <= (reader.BaseStream.Length - reader.BaseStream.Position) / 4,
                "Invalid Winchester forced contents.");
            for (int index = 0; index < count; index++)
            {
                int id = reader.ReadInt32();
                if (refs != null) id = refs.ReadId(id);
                RequireRecovery(id >= 0 && id <= ushort.MaxValue, "Invalid Winchester forced content.");
                saved.forceContentIds.Add(id);
            }
            count = reader.ReadInt32();
            RequireRecovery(count >= 0 && count <= reader.BaseStream.Length - reader.BaseStream.Position,
                "Invalid Winchester ground item count.");
            for (int index = 0; index < count; index++)
            {
                int length = reader.ReadInt32();
                RequireRecovery(length >= PickupStateMinimum && length <= MaxPickupStateBytes,
                    "Invalid Winchester ground item size.");
                byte[] bytes = reader.ReadBytes(length);
                NpcWinchesterChestItem item = new NpcWinchesterChestItem {
                    state = DecodeRecoveryPickupState(bytes, refs),
                    position = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()),
                    mimic = reader.ReadBoolean(), ignoredByRat = reader.ReadBoolean(),
                    clearIgnoredByRatOnPickup = reader.ReadBoolean() };
                RequireRecovery(item.state != null
                    && IsFinite(item.position.x) && IsFinite(item.position.y) && IsFinite(item.position.z),
                    "Invalid Winchester ground item.");
                saved.ground.Add(item);
            }
            return saved;
        }

        private NpcWinchesterChest RestoreNpcWinchesterChest(NpcWinchesterChest saved, RoomHandler room,
            ClientJournalRestore restore)
        {
            if (saved == null) return null;
            if (saved.dungeon != null && saved.dungeon == GameManager.Instance.Dungeon.gameObject)
            {
                NpcPersonalRewardSource source = NpcPersonalSource(saved.chest);
                if (source != null) source.player = restore.player;
                foreach (NpcWinchesterChestItem item in saved.ground)
                {
                    source = NpcPersonalSource(item.pickup);
                    if (source != null) source.player = restore.player;
                }
                return saved;
            }
            NpcWinchesterChest live = new NpcWinchesterChest {
                spawned = saved.spawned, template = saved.template, open = saved.open,
                broken = saved.broken, taken = saved.taken, position = saved.position,
                spewedContents = saved.spewedContents,
                contentIds = saved.contentIds == null ? null : new List<int>(saved.contentIds),
                forceContentIds = new List<int>(saved.forceContentIds), rainbow = saved.rainbow,
                glitch = saved.glitch, identifier = saved.identifier, chestType = saved.chestType,
                magnificence = saved.magnificence, secretRevealed = saved.secretRevealed,
                locked = saved.locked, lockBroken = saved.lockBroken, sealedChest = saved.sealedChest,
                preventFuse = saved.preventFuse, forceDropForRainbow = saved.forceDropForRainbow,
                rainbowHighFirst = saved.rainbowHighFirst, dungeon = GameManager.Instance.Dungeon.gameObject };
            PlayerController previousPlayer = npcPersonalSpawnPlayer;
            Guid previousOwner = npcPersonalSpawnOwner;
            bool previousSpawning = spawningSharedPickup;
            NpcWinchesterChest previousInitializing = npcWinchesterChestInitializing;
            npcPersonalSpawnPlayer = restore.player;
            npcPersonalSpawnOwner = Guid.Empty;
            pickupsLocalState.spawn.Enter();
            try
            {
                if (saved.spawned && (saved.open || saved.broken || !saved.taken))
                {
                    GameObject root = UnityEngine.Object.Instantiate(NpcPersonalChestTemplate(saved.template).gameObject,
                        saved.position, Quaternion.identity);
                    restore.created.Add(root);
                    NpcPersonalRewardSpawned(root);
                    Chest chest = root.GetComponent<Chest>();
                    live.chest = chest;
                    chest.MimicGuid = null;
                    chest.ChestIdentifier = (Chest.SpecialChestIdentifier)saved.identifier;
                    chest.IsRainbowChest = saved.rainbow; chest.ForceGlitchChest = saved.glitch;
                    chest.forceContentIds = new List<int>(saved.forceContentIds);
                    chest.contents = saved.contentIds == null ? null
                        : saved.contentIds.ConvertAll(id => PickupObjectDatabase.GetById(id));
                    chest.ChestType = (Chest.GeneralChestType)saved.chestType;
                    chest.GeneratedMagnificence = saved.magnificence;
                    chest.PreventFuse = saved.preventFuse;
                    NpcWinchesterForceRainbowDrop.SetValue(chest, saved.forceDropForRainbow);
                    npcWinchesterChestInitializing = live;
                    NpcPersonalNativeRoom.SetValue(chest, room);
                    if (saved.open || saved.broken)
                        AccessTools.Method(typeof(Chest), "Initialize").Invoke(chest, null);
                    else AccessTools.Method(typeof(Chest), "HandleSpawnBehavior").Invoke(chest, null);
                    if (saved.secretRevealed) chest.RevealSecretRainbow();
                    if (!saved.locked) chest.ForceUnlock();
                    chest.IsLockBroken = saved.lockBroken; chest.IsSealed = saved.sealedChest;
                    chest.IsOpen = saved.open; chest.IsBroken = saved.broken; chest.pickedUp = saved.taken;
                    if (saved.open || saved.broken)
                    {
                        tk2dSpriteAnimationClip clip = chest.spriteAnimator.GetClipByName(
                            saved.broken ? chest.breakAnimName : chest.openAnimName);
                        chest.sprite.SetSprite(clip.frames[clip.frames.Length - 1].spriteId);
                        if (chest.LockAnimator != null) chest.LockAnimator.gameObject.SetActive(false);
                        if (saved.broken)
                        {
                            chest.specRigidbody.enabled = false;
                            if (chest.ShadowSprite != null) chest.ShadowSprite.gameObject.SetActive(false);
                            IntVector2 bottom = chest.specRigidbody.UnitBottomLeft.ToIntVector2(VectorConversions.Floor);
                            IntVector2 top = chest.specRigidbody.UnitTopRight.ToIntVector2(VectorConversions.Floor);
                            for (int column = bottom.x; column <= top.x; column++)
                                for (int row = bottom.y; row <= top.y; row++)
                                    GameManager.Instance.Dungeon.data[new IntVector2(column, row)].isOccupied = false;
                        }
                    }
                    else chest.RegisterChestOnMinimap(room);
                }
                npcWinchesterChestInitializing = previousInitializing;
                foreach (NpcWinchesterChestItem item in saved.ground)
                {
                    NpcWinchesterChestItem copy = new NpcWinchesterChestItem {
                        state = item.state, position = item.position, mimic = item.mimic,
                        ignoredByRat = item.ignoredByRat, clearIgnoredByRatOnPickup = item.clearIgnoredByRatOnPickup };
                    RestoreNpcWinchesterChestItem(copy, restore);
                    live.ground.Add(copy);
                }
                live.presenting = saved.presenting;
                live.resumePresentation = saved.presenting;
                live.presented = !saved.presenting && (saved.open || saved.broken || saved.taken);
                if (saved.presenting && live.chest != null && saved.spewedContents > 0)
                {
                    live.chest.contents.RemoveRange(0, saved.spewedContents);
                    live.contentIds = live.chest.contents.ConvertAll(item => item.PickupObjectId);
                    live.spewedContents = 0;
                }
                return live;
            }
            finally
            {
                npcWinchesterChestInitializing = previousInitializing;
                npcPersonalSpawnPlayer = previousPlayer; npcPersonalSpawnOwner = previousOwner;
                pickupsLocalState.spawn.Restore(previousSpawning);
            }
        }

        private void RestoreNpcWinchesterChestItem(NpcWinchesterChestItem item, ClientJournalRestore restore)
        {
            GameObject root = UnityEngine.Object.Instantiate(PickupObjectDatabase.GetById(item.state.pickupId).gameObject,
                item.position, Quaternion.identity);
            restore.created.Add(root);
            NpcPersonalRewardSpawned(root);
            Gun gun = root.GetComponent<Gun>();
            DebrisObject debris;
            if (gun != null)
            {
                if (item.mimic) root.AddComponent<MimicGunMimicModifier>();
                root.SetActive(true);
                ApplyPickupState(gun, item.state, false);
                debris = gun.DropGun(0f);
                restore.created.Add(debris.gameObject);
            }
            else
            {
                debris = LootEngine.DropItemWithoutInstantiating(root, item.position, Vector2.zero,
                    0f, false, false, false, true);
                ApplyPickupState(root.GetComponent<PickupObject>(), item.state, false);
            }
            debris.PreventFallingInPits = true;
            item.pickup = root.GetComponent<PickupObject>();
            RestoreNpcPersonalGroundKey(item.pickup, item.state);
            item.pickup.IgnoredByRat = item.ignoredByRat;
            item.pickup.ClearIgnoredByRatFlagOnPickup = item.clearIgnoredByRatOnPickup;
        }

        private static IEnumerable<CodeInstruction> NpcWinchesterChestInitializeTranspiler(
            IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            MethodInfo random = AccessTools.PropertyGetter(typeof(UnityEngine.Random), "value");
            MethodInfo mimic = AccessTools.Method(typeof(Chest), "MaybeBecomeMimic");
            foreach (CodeInstruction original in instructions)
            {
                CodeInstruction instruction = new CodeInstruction(original);
                if (Equals(instruction.operand, random))
                {
                    CodeInstruction load = new CodeInstruction(OpCodes.Ldarg_0);
                    load.labels.AddRange(instruction.labels); instruction.labels.Clear();
                    yield return load;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin),
                        __originalMethod.Name == "Initialize" ? "NpcWinchesterChestVariantRandom" : "NpcWinchesterChestRainbowRandom");
                }
                else if (Equals(instruction.operand, mimic))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "NpcWinchesterChestMaybeMimic");
                }
                yield return instruction;
            }
        }

        private static float NpcWinchesterChestVariantRandom(Chest chest)
        {
            return npcWinchesterChestInitializing != null && npcWinchesterChestInitializing.chest == chest
                ? 1f : UnityEngine.Random.value;
        }

        private static float NpcWinchesterChestRainbowRandom(Chest chest)
        {
            return npcWinchesterChestInitializing != null && npcWinchesterChestInitializing.chest == chest
                ? (npcWinchesterChestInitializing.rainbowHighFirst ? 0f : 1f) : UnityEngine.Random.value;
        }

        private static void NpcWinchesterChestMaybeMimic(Chest chest)
        {
            if (npcWinchesterChestInitializing == null || npcWinchesterChestInitializing.chest != chest)
                chest.MaybeBecomeMimic();
        }
    }
}
