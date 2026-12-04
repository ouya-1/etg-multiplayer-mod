using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Dungeonator;
using HutongGames.PlayMaker;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo NpcJailKeyPicked = typeof(NPCCellKeyItem).GetField(
            "m_pickedUp", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly GungeonFlags[] NpcJailFlags = {
            GungeonFlags.FRIFLE_ACTIVE_IN_FOYER, GungeonFlags.LOST_ADVENTURER_RESCUED_FROM_CELL,
            GungeonFlags.SHOP_GOOP_ACTIVE, GungeonFlags.SHOP_HAS_MET_BEETLE,
            GungeonFlags.META_SHOP_ACTIVE_IN_FOYER, GungeonFlags.SHOP_KEY_ACTIVE,
            GungeonFlags.GUNSLING_KING_RESCUED_FROM_CELL, GungeonFlags.GUNSLING_KING_ACTIVE_IN_FOYER,
            GungeonFlags.SHOP_BLANK_ACTIVE, GungeonFlags.SHOP_CURSE_ACTIVE,
            GungeonFlags.LEDGEGOBLIN_ACTIVE_IN_FOYER, GungeonFlags.LEDGEGOBLIN_COMPLETED_FIRST_DUNGEON,
            GungeonFlags.LEDGEGOBLIN_COMPLETED_SECOND_DUNGEON, GungeonFlags.LEDGEGOBLIN_COMPLETED_THIRD_DUNGEON,
            GungeonFlags.VAMPIRE_RELEASED, GungeonFlags.SYNERGRACE_UNLOCKED
        };
        private Dungeon npcJailFsmDungeon;
        private FloorScenes npcJailScenes;
        private readonly List<PlayMakerFSM> npcJailFsms = new List<PlayMakerFSM>();
        private readonly List<GameObject> npcJailRoots = new List<GameObject>();
        private readonly List<PlayMakerFSM> npcJailFsmScratch = new List<PlayMakerFSM>();

        private sealed class NpcJailRecovery
        {
            public int held;
            public readonly List<int> unlocked = new List<int>();
            public readonly List<GungeonFlags> flags = new List<GungeonFlags>();
            public readonly List<NpcJailFsmRecovery> npcs = new List<NpcJailFsmRecovery>();
        }

        private sealed class NpcJailFsmRecovery
        {
            public Vector2 position;
            public string fsm, mode;
            public bool talked, hasTalked;
        }

        private NpcJailRecovery CaptureNpcJailRecovery(PlayerController player)
        {
            NpcJailRecovery saved = new NpcJailRecovery();
            foreach (PickupObject item in player.additionalItems)
                if (item is NPCCellKeyItem) saved.held++;
            HashSet<RoomHandler> rooms = new HashSet<RoomHandler>();
            foreach (InteractableLock jail in StaticReferenceManager.AllLocks)
            {
                if (jail == null || jail.lockMode != InteractableLock.InteractableLockMode.NPC_JAIL || jail.IsLocked) continue;
                saved.unlocked.Add(DoorIdFor(DoorLockWire.ClassInteractableLock, (byte)jail.lockMode, jail.transform.position));
                rooms.Add(jail.transform.position.GetAbsoluteRoom());
            }
            saved.unlocked.Sort();
            foreach (GungeonFlags flag in NpcJailFlags)
                if (GameStatsManager.Instance.m_flags.Contains(flag)) saved.flags.Add(flag);
            if (rooms.Count == 0) return saved;
            CollectNpcJailFsms(GameManager.Instance.Dungeon, false);
            for (int index = 0; index < npcJailFsms.Count; index++)
            {
                PlayMakerFSM fsm = npcJailFsms[index];
                if (fsm == null || !fsm.enabled || !rooms.Contains(fsm.transform.position.GetAbsoluteRoom())) continue;
                FsmString mode = fsm.FsmVariables.FindFsmString("currentMode");
                FsmBool talked = fsm.FsmVariables.FindFsmBool("talked");
                FsmBool hasTalked = fsm.FsmVariables.FindFsmBool("hasTalked");
                NpcJailRestoredFsm pending = fsm.GetComponent<NpcJailRestoredFsm>();
                bool deferred = pending != null && pending.target == fsm && !pending.applied;
                saved.npcs.Add(new NpcJailFsmRecovery { position = fsm.transform.position,
                    fsm = fsm.FsmName, mode = deferred ? pending.mode : mode == null ? "" : mode.Value,
                    talked = deferred ? pending.talked : talked != null && talked.Value,
                    hasTalked = deferred ? pending.hasTalked : hasTalked != null && hasTalked.Value });
            }
            return saved;
        }

        private void CollectNpcJailFsms(Dungeon dungeon, bool refresh)
        {
            if (!refresh && npcJailFsmDungeon == dungeon) return;
            npcJailFsmDungeon = dungeon;
            npcJailFsms.Clear();
            npcJailScenes = new FloorScenes(dungeon);
            for (int pass = 0; npcJailScenes.ReadRoots(pass, npcJailRoots); pass++)
            {
                foreach (GameObject root in npcJailRoots)
                {
                    root.GetComponentsInChildren(true, npcJailFsmScratch);
                    foreach (PlayMakerFSM fsm in npcJailFsmScratch)
                        if (fsm != null && IsNpcJailFsm(fsm)) npcJailFsms.Add(fsm);
                }
            }
            npcJailRoots.Clear();
            npcJailFsmScratch.Clear();
        }

        private void ClearNpcJailFsmIndex()
        {
            npcJailFsmDungeon = null;
            npcJailScenes = default(FloorScenes);
            npcJailFsms.Clear();
        }

        private static bool IsNpcJailFsm(PlayMakerFSM fsm)
        {
            return (fsm.Fsm != null && fsm.Fsm.GlobalTransitions != null
                    && Array.Exists(fsm.Fsm.GlobalTransitions, transition => transition.EventName == "npcCellUnlocked"))
                || (fsm.FsmName == "Jail FSM" && fsm.gameObject.name.StartsWith("NPC_Synergrace", StringComparison.Ordinal));
        }

        private void TrackNpcJailFsm(PlayMakerFSM fsm)
        {
            if (npcJailFsmDungeon != null && npcJailScenes.Contains(fsm.gameObject)
                && IsNpcJailFsm(fsm) && !npcJailFsms.Contains(fsm)) npcJailFsms.Add(fsm);
        }

        private static void WriteNpcJailRecovery(BinaryWriter writer, NpcJailRecovery saved)
        {
            writer.Write(saved != null);
            if (saved == null) return;
            RequireRecovery(saved.held >= 0 && saved.held <= 256 && saved.unlocked.Count <= 256
                && saved.flags.Count <= NpcJailFlags.Length && saved.npcs.Count <= 256, "Invalid jail recovery size.");
            writer.Write((ushort)saved.held);
            writer.Write((ushort)saved.unlocked.Count);
            foreach (int id in saved.unlocked) writer.Write(id);
            writer.Write((byte)saved.flags.Count);
            foreach (GungeonFlags flag in saved.flags) writer.Write((int)flag);
            writer.Write((ushort)saved.npcs.Count);
            foreach (NpcJailFsmRecovery npc in saved.npcs)
            {
                writer.Write(npc.position.x); writer.Write(npc.position.y);
                writer.Write(npc.fsm); writer.Write(npc.mode);
                writer.Write(npc.talked); writer.Write(npc.hasTalked);
            }
        }

        private static NpcJailRecovery ReadNpcJailRecovery(BinaryReader reader)
        {
            byte present = reader.ReadByte();
            RequireRecovery(present <= 1, "Invalid jail recovery presence.");
            if (present == 0) return null;
            NpcJailRecovery saved = new NpcJailRecovery();
            saved.held = reader.ReadUInt16();
            int count = reader.ReadUInt16();
            RequireRecovery(saved.held <= 256 && count <= 256, "Invalid jail recovery count.");
            for (int index = 0; index < count; index++)
            {
                int id = reader.ReadInt32();
                RequireRecovery(id > 0 && !saved.unlocked.Contains(id), "Invalid recovered jail identity.");
                saved.unlocked.Add(id);
            }
            count = reader.ReadByte();
            RequireRecovery(count <= NpcJailFlags.Length, "Invalid jail flag count.");
            for (int index = 0; index < count; index++)
            {
                GungeonFlags flag = (GungeonFlags)reader.ReadInt32();
                RequireRecovery(Array.IndexOf(NpcJailFlags, flag) >= 0 && !saved.flags.Contains(flag), "Invalid jail flag.");
                saved.flags.Add(flag);
            }
            count = reader.ReadUInt16();
            RequireRecovery(count <= 256, "Invalid jail NPC count.");
            for (int index = 0; index < count; index++)
            {
                NpcJailFsmRecovery npc = new NpcJailFsmRecovery {
                    position = new Vector2(reader.ReadSingle(), reader.ReadSingle()),
                    fsm = reader.ReadString(), mode = reader.ReadString() };
                byte talked = reader.ReadByte(), hasTalked = reader.ReadByte();
                RequireRecovery(IsFinite(npc.position.x) && IsFinite(npc.position.y)
                    && npc.position.sqrMagnitude < 1e10f && npc.fsm.Length > 0 && npc.fsm.Length <= 128
                    && npc.mode.Length <= 128 && talked <= 1 && hasTalked <= 1, "Invalid jail NPC state.");
                npc.talked = talked != 0; npc.hasTalked = hasTalked != 0;
                saved.npcs.Add(npc);
            }
            return saved;
        }

        private void RestoreNpcJailRecovery(ClientJournalRestore restore)
        {
            NpcJailRecovery saved = restore.snapshot.jail;
            if (saved == null) return;
            foreach (GungeonFlags flag in saved.flags)
                if (!GameStatsManager.Instance.m_flags.Contains(flag)) GameStatsManager.Instance.SetFlag(flag, true);
            int held = 0;
            foreach (PickupObject item in restore.player.additionalItems)
                if (item is NPCCellKeyItem) held++;
            for (; held < saved.held; held++)
            {
                PickupObject prefab = PickupObjectDatabase.GetById(NpcJailKeyId);
                RequireRecovery(prefab is NPCCellKeyItem, "The saved jail key asset is unavailable.");
                GameObject created = UnityEngine.Object.Instantiate(prefab.gameObject);
                restore.created.Add(created);
                NPCCellKeyItem key = created.GetComponent<NPCCellKeyItem>();
                key.enabled = false;
                NpcJailKeyPicked.SetValue(key, true);
                key.specRigidbody.enabled = false;
                key.renderer.enabled = false;
                key.GetRidOfMinimapIcon();
                restore.player.AcquirePuzzleItem(key);
            }
            HashSet<RoomHandler> restoredRooms = new HashSet<RoomHandler>();
            List<InteractableLock> restoredLocks = new List<InteractableLock>();
            foreach (InteractableLock jail in StaticReferenceManager.AllLocks)
            {
                if (jail == null || jail.lockMode != InteractableLock.InteractableLockMode.NPC_JAIL
                    || !jail.IsLocked
                    || !saved.unlocked.Contains(DoorIdFor(DoorLockWire.ClassInteractableLock,
                        (byte)jail.lockMode, jail.transform.position))) continue;
                restoredRooms.Add(jail.transform.position.GetAbsoluteRoom());
                restoredLocks.Add(jail);
            }
            if (saved.npcs.Count != 0 && restoredRooms.Count != 0)
                CollectNpcJailFsms(GameManager.Instance.Dungeon, true);
            foreach (NpcJailFsmRecovery npc in saved.npcs)
            {
                if (!restoredRooms.Contains(npc.position.GetAbsoluteRoom())) continue;
                for (int index = 0; index < npcJailFsms.Count; index++)
                {
                    PlayMakerFSM fsm = npcJailFsms[index];
                    if (fsm == null || fsm.FsmName != npc.fsm
                        || ((Vector2)fsm.transform.position - npc.position).sqrMagnitude > 0.01f) continue;
                    NpcJailRestoredFsm binding = fsm.GetComponent<NpcJailRestoredFsm>();
                    if (binding == null) binding = fsm.gameObject.AddComponent<NpcJailRestoredFsm>();
                    binding.target = fsm;
                    binding.mode = npc.mode; binding.talked = npc.talked; binding.hasTalked = npc.hasTalked;
                    foreach (PlayMakerFSM sibling in fsm.GetComponents<PlayMakerFSM>())
                    {
                        if (sibling != fsm && (sibling.FsmName == "Location Check FSM"
                            || sibling.FsmName == "Dungeon FSM" || sibling.FsmName == "Foyer FSM"
                            || sibling.FsmName == "Jail FSM")) sibling.enabled = false;
                    }
                    bool wasEnabled = fsm.enabled;
                    fsm.enabled = true;
                    if (wasEnabled && fsm.gameObject.activeInHierarchy) NpcJailFsmEnabled(fsm);
                }
            }
            foreach (InteractableLock jail in restoredLocks) jail.ForceUnlock();
            GameUIRoot.Instance.UpdatePlayerConsumables(restore.player.carriedConsumables);
        }

        public static void NpcJailFsmEnabled(PlayMakerFSM __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.TrackNpcJailFsm(__instance);
            NpcJailRestoredFsm binding = __instance.GetComponent<NpcJailRestoredFsm>();
            if (binding == null || binding.target != __instance || binding.applied || !__instance.Fsm.Started) return;
            binding.applied = true;
            __instance.Fsm.RestartOnEnable = false;
            if (__instance.FsmName == "Jail FSM")
                foreach (PlayMakerFSM sibling in __instance.GetComponents<PlayMakerFSM>())
                    if (sibling.FsmName == "Location Check FSM") sibling.Fsm.SetState("Set Jail FSM Active");
            FsmString mode = __instance.FsmVariables.FindFsmString("currentMode");
            if (mode != null) mode.Value = binding.mode;
            FsmBool talked = __instance.FsmVariables.FindFsmBool("talked");
            if (talked != null) talked.Value = binding.talked;
            FsmBool hasTalked = __instance.FsmVariables.FindFsmBool("hasTalked");
            if (hasTalked != null) hasTalked.Value = binding.hasTalked;
            __instance.Fsm.SetState(__instance.FsmName == "Ledge Goblin Dungeon FSM" ? "Standing Around" : "Idle");
        }
    }

    internal sealed class NpcJailRestoredFsm : MonoBehaviour
    {
        public PlayMakerFSM target;
        public string mode;
        public bool talked, hasTalked, applied;
    }
}
