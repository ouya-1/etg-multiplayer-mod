using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using Mono.Cecil;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int checks, failures, errors, cases;
        private static string currentCase;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + currentCase + ": " + name); }
        }
        private static void Case(string name, Action action)
        {
            currentCase = name; cases++;
            try { action(); }
            catch (Exception exception) { errors++; Console.WriteLine("ERROR " + name + ": " + exception); }
        }
        private static EtgMultiplayerPlugin Reset(bool client)
        {
            GameManager.Instance = new GameManager();
            StaticReferenceManager.AllChests.Clear();
            ChestFixture.client = client; ChestFixture.delayBirth = false; ChestFixture.shiftOnSpawn = false; ChestFixture.spawns = 0;
            ChestFixture.coopAtSpawn = false;
            ChestFixture.flags = 72; ChestFixture.chestType = 2; ChestFixture.identifier = 0; ChestFixture.lootKind = 2;
            UnityEngine.Random.reads = 0; Time.unscaledTime = 0;
            Instance = new EtgMultiplayerPlugin { IsClient = client };
            return Instance;
        }
        private static byte[] Author(byte prefab, ushort flags, out EtgMultiplayerPlugin host, out Chest chest)
        {
            host = Reset(false); ChestFixture.flags = flags;
            ChestFixture.chestType = (byte)(prefab % 3); ChestFixture.identifier = (byte)(prefab % 3);
            ChestFixture.lootKind = (byte)(prefab % 2 + 1);
            RoomHandler room = GameManager.Instance.Dungeon.room;
            chest = room.Reward(prefab == 7, ShrineChestPrefab(GameManager.Instance.RewardManager, prefab), new IntVector2(12, 24));
            Check(host.broadcasts.Count == 1, "host-birth-published");
            return host.broadcasts.Count == 0 ? null : host.broadcasts[0];
        }
        private void Receive(byte[] packet)
        {
            Instance = this; environmentReplaysThisFrame = 0;
            if (IsCompletePacket(packet)) HandleEnvironmentState(packet);
        }
        private void Advance(float seconds)
        {
            Time.unscaledTime += seconds; environmentReplaysThisFrame = 0;
            DrainEnvironmentReplays(2);
        }
        private static Chest OnlyChest() { return StaticReferenceManager.AllChests.Single(); }
        private static ushort Flags(Chest chest)
        {
            return (ushort)((chest.IsRainbowChest ? 1 : 0) | (chest.IsGlitched ? 2 : 0) | (chest.IsMimic ? 4 : 0)
                | (chest.IsLocked ? 8 : 0) | (chest.IsLockBroken ? 16 : 0) | (chest.IsSealed ? 32 : 0) | (chest.PreventFuse ? 64 : 0));
        }
        private static void NativeCalls(string gameAssembly)
        {
            using (AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(gameAssembly))
            {
                TypeDefinition room = assembly.MainModule.Types.Single(type => type.FullName == "Dungeonator.RoomHandler");
                MethodDefinition reward = room.Methods.Single(method => method.Name == "HandleBossClearReward");
                List<MethodReference> calls = reward.Body.Instructions.Where(instruction => instruction.Operand is MethodReference)
                    .Select(instruction => (MethodReference)instruction.Operand)
                    .Where(method => method.DeclaringType.Name == "Chest" && method.Name == "Spawn").ToList();
                Check(calls.Count == 2, "native-boss-exact-two-spawn-sites");
                Check(calls.Count(method => method.Parameters.Count == 2) == 1 && calls.Count(method => method.Parameters.Count == 4) == 1,
                    "native-boss-both-overloads");
                Check(calls.All(method => method.Parameters[1].ParameterType.Name == "IntVector2"), "native-integer-position-overloads");
                Check(reward.Body.Instructions.Any(instruction => instruction.Operand is FieldReference
                    && ((FieldReference)instruction.Operand).Name == "Synergy_Chest"), "native-synergy-prefab-referenced");
                DynamicMethod dynamic = new DynamicMethod("labels", typeof(void), Type.EmptyTypes);
                Label label = dynamic.GetILGenerator().DefineLabel();
                foreach (MethodReference native in calls)
                {
                    Type[] parameters = native.Parameters.Count == 2 ? new[] { typeof(Chest), typeof(IntVector2) }
                        : new[] { typeof(Chest), typeof(IntVector2), typeof(RoomHandler), typeof(bool) };
                    CodeInstruction original = new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(Chest), "Spawn", parameters));
                    original.labels.Add(label);
                    original.blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
                    CodeInstruction changed = BossRewardChestTranspiler(new[] { original }).Single();
                    string expected = parameters.Length == 2 ? "BossRewardChestSpawn" : "BossRewardChestSpawnInRoom";
                    Check(((MethodInfo)changed.operand).Name == expected, "native-call-maps-to-" + expected);
                    Check(changed.labels.Contains(label) && changed.blocks.Count == 1 && original.operand != changed.operand,
                        "transpiler-preserves-branch-and-exception-metadata");
                }
                TypeDefinition nativeChest = assembly.MainModule.Types.Single(type => type.Name == "Chest");
                TypeDefinition iterator = nativeChest.NestedTypes.Single(type => type.Name.StartsWith("<SpawnBehavior_CR>"));
                MethodDefinition move = iterator.Methods.Single(method => method.Name == "MoveNext");
                Check(move.Body.Instructions.Any(instruction => instruction.Operand is MethodReference
                    && ((MethodReference)instruction.Operand).Name == "RegisterInteractable"), "native-birth-coroutine-registers-interactable");
            }
        }
        private static void RoundTrip()
        {
            for (byte prefab = 1; prefab <= 7; prefab++)
            {
                ushort[] variants = { 0, 1, 2, 4, 8, 16, 32, 64, 127 };
                foreach (ushort flags in variants)
                {
                    EtgMultiplayerPlugin host; Chest authored;
                    byte[] packet = Author(prefab, flags, out host, out authored);
                    if (packet == null) return;
                    ushort actualFlags = Flags(authored);
                    Check(packet.Length == 50 && packet[4] == 0x7D && packet[25] == 5 && packet[27] == 8, "birth-wire-header");
                    Check(packet[40] == prefab && packet[41] == ChestFixture.lootKind
                        && packet[42] == (byte)authored.ChestType && packet[43] == (byte)authored.ChestIdentifier
                        && BitConverter.ToUInt16(packet, 44) == actualFlags, "birth-wire-actual-type-flags");
                    Vector3 position = authored.transform.position;
                    Check(BitConverter.ToSingle(packet, 16) == position.x && BitConverter.ToSingle(packet, 20) == position.y
                        && BitConverter.ToSingle(packet, 46) == position.z, "birth-wire-actual-xyz");
                    EtgMultiplayerPlugin client = Reset(true); client.Receive(packet);
                    Check(ChestFixture.spawns == 1, "client-single-birth");
                    Chest restored = OnlyChest();
                    Check(restored.prefabKind == prefab && restored.ChestType == authored.ChestType
                        && restored.ChestIdentifier == authored.ChestIdentifier && Flags(restored) == actualFlags, "client-actual-type-flags");
                    Check(restored.transform.position.x == position.x && restored.transform.position.y == position.y
                        && restored.transform.position.z == position.z, "client-actual-xyz");
                    GenericLootTable loot = packet[41] == 1 ? GameManager.Instance.RewardManager.GunsLootTable : GameManager.Instance.RewardManager.ItemsLootTable;
                    Check(restored.lootTable.lootTable == loot && restored.lootTable.overrideItemLootTables[0] == loot, "client-actual-loot-table");
                    Check(UnityEngine.Random.reads == 0 && restored.physicalInitializations == 1, "client-no-reroll-keeps-initialization");
                    Check(restored.minimap && GameManager.Instance.Dungeon.room.IsRegistered(restored), "client-room-minimap-registration");
                    client.Receive(packet); client.Advance(1);
                    Check(ChestFixture.spawns == 1, "duplicate-does-not-respawn");
                }
            }
        }
        private static void SoloAndLegacy()
        {
            EtgMultiplayerPlugin plugin = Reset(false); plugin.sessionStarted = false;
            Chest chest = GameManager.Instance.Dungeon.room.Reward(true, GameManager.Instance.RewardManager.Synergy_Chest, new IntVector2(2, 3));
            Check(chest != null && ChestFixture.spawns == 1 && UnityEngine.Random.reads == 1 && plugin.broadcasts.Count == 0, "solo-native-spawn-no-publish");
            Instance = null;
            Check(GameManager.Instance.Dungeon.room.Reward(false, GameManager.Instance.RewardManager.D_Chest, new IntVector2(3, 4)) != null, "no-plugin-native-spawn");
            plugin = Reset(false);
            Chest ordinary = Chest.Spawn(GameManager.Instance.RewardManager.D_Chest, new IntVector2(8, 9));
            Check(plugin.broadcasts.Count == 0, "unpatched-map-spawn-no-boss-birth");
            ordinary.IsOpen = true; ChestOpenPostfix(ordinary, null);
            byte[] legacy = plugin.broadcasts.Single();
            Check(legacy.Length == 40 && legacy[27] == 0 && legacy[24] == EnvironmentOpened, "legacy-open-remains-40");
            EtgMultiplayerPlugin client = Reset(true);
            client.Receive(legacy);
            Check(ChestFixture.spawns == 0 && client.pendingEnvironmentReplays.Count == 1, "legacy-never-invents-birth");
        }
        private static void OpenAndLateJoin()
        {
            EtgMultiplayerPlugin host; Chest chest;
            byte[] birth = Author(7, 72, out host, out chest); if (birth == null) return;
            chest.IsOpen = true; ChestOpenPostfix(chest, null);
            byte[] opened = host.broadcasts.Last();
            Check(opened.Length == 50 && opened[24] == EnvironmentOpened, "opened-retains-birth");
            Time.unscaledTime = 1; host.FixtureRepeatEnvironmentStates();
            Check(host.broadcasts.Last()[24] == EnvironmentOpened && host.broadcasts.Last().Length == 50, "latejoin-repeat-retains-birth");
            EtgMultiplayerPlugin client = Reset(true); client.Receive(opened);
            Chest restored = OnlyChest();
            Check(restored.IsOpen && restored.pickedUp && !GameManager.Instance.Dungeon.room.IsRegistered(restored), "opened-first-restores-open-chest");
            Check(!restored.majorBreakable.usesTemporaryZeroHitPointsState && restored.spriteAnimator.plays == 1, "opened-uses-existing-presentation");
            client.Receive(birth); client.Receive(opened);
            Check(ChestFixture.spawns == 1 && restored.spriteAnimator.plays == 1, "opened-old-birth-and-duplicate-no-respawn");
            client = Reset(true); client.Receive(birth); client.Receive(opened);
            Check(ChestFixture.spawns == 1 && OnlyChest().IsOpen, "birth-then-open-no-respawn");
            host.broadcasts.Clear(); Time.unscaledTime = 2; host.FixtureRepeatEnvironmentStates();
            client = Reset(true); client.Receive(host.broadcasts.Single());
            Check(OnlyChest().IsOpen, "fresh-latejoin-from-repeat-only");
        }
        private static void Carry()
        {
            EtgMultiplayerPlugin host; Chest chest;
            byte[] birth = Author(7, 72, out host, out chest); if (birth == null) return;
            int id = BitConverter.ToInt32(birth, 8);
            host.PublishChestCarrySource(chest, new ChestCarryWire.Record { sourceId = id,
                x = chest.transform.position.x, y = chest.transform.position.y }, 1, 321, new ChestTeleporterItem());
            byte[] carried = host.broadcasts.Last();
            Check(carried.Length == 50 && carried[24] == EnvironmentChestCarried && (carried[27] & 8) != 0,
                "real-carry-publish-retains-birth");
            Check(carried[26] == 1 && BitConverter.ToUInt32(carried, 32) == 321 && chest.retired, "real-carry-slot-token-retirement");
            EtgMultiplayerPlugin client = Reset(true); client.Receive(carried); client.Receive(birth); client.Receive(carried); client.Advance(1);
            Check(ChestFixture.spawns == 0 && client.environmentStates[id].chestCarryApplied && client.pendingEnvironmentReplays.Count == 0,
                "carried-first-no-birth-and-no-pending");
            client = Reset(true); client.Receive(birth); Chest source = OnlyChest(); client.Receive(carried); client.Receive(birth);
            Check(ChestFixture.spawns == 1 && source.retired && StaticReferenceManager.AllChests.Count == 0, "birth-then-carried-retires-no-respawn");
        }
        private static void DeferredBirth()
        {
            EtgMultiplayerPlugin host; Chest chest;
            byte[] birth = Author(7, 72, out host, out chest); if (birth == null) return;
            chest.IsOpen = true; ChestOpenPostfix(chest, null); byte[] opened = host.broadcasts.Last();
            int id = BitConverter.ToInt32(birth, 8);
            EtgMultiplayerPlugin client = Reset(true); client.ready = false; client.Receive(birth);
            for (int attempt = 0; attempt < 12; attempt++) client.Advance(0.25f);
            Check(ChestFixture.spawns == 0 && client.pendingEnvironmentReplays.ContainsKey(id), "unready-preserves-slow-retry");
            Check(client.pendingEnvironmentReplayAt[id] > Time.unscaledTime, "unready-retry-paced");
            client.ready = true; client.Advance(5.1f);
            Check(ChestFixture.spawns == 1 && client.pendingEnvironmentReplays.Count == 0, "ready-drains-birth");
            client = Reset(true); client.clientRecoveryRequired = true; client.Receive(birth); client.Receive(opened); client.Advance(1);
            Check(ChestFixture.spawns == 0 && client.environmentStates[id].lastStatus == EnvironmentOpened, "held-update-preserves-latest-birth");
            client.clientRecoveryRequired = false; client.Advance(1);
            Check(ChestFixture.spawns == 1 && OnlyChest().IsOpen, "held-release-restores-open");
            client = Reset(true); RoomHandler room = GameManager.Instance.Dungeon.room; GameManager.Instance.Dungeon.room = null;
            client.Receive(birth); Check(ChestFixture.spawns == 0 && client.pendingEnvironmentReplays.Count == 1, "missing-room-defers");
            GameManager.Instance.Dungeon.room = room; client.Advance(1);
            Check(ChestFixture.spawns == 1, "room-ready-restores");
            client = Reset(true); client.ready = false; client.Receive(birth); client.myFloor++; client.ready = true; client.Advance(1);
            Check(ChestFixture.spawns == 0 && client.pendingEnvironmentReplays.Count == 0, "old-floor-pending-not-spawned");
        }
        private static void BirthAnimation()
        {
            EtgMultiplayerPlugin host; Chest chest;
            byte[] birth = Author(7, 72, out host, out chest); if (birth == null) return;
            chest.IsOpen = true; ChestOpenPostfix(chest, null); byte[] opened = host.broadcasts.Last();
            int id = BitConverter.ToInt32(birth, 8);
            EtgMultiplayerPlugin client = Reset(true); ChestFixture.delayBirth = true; client.Receive(birth);
            Chest restored = OnlyChest();
            client.Advance(0.3f); client.Receive(opened);
            for (int attempt = 0; attempt < 5; attempt++) client.Advance(0.3f);
            Check(ChestFixture.spawns == 1 && !restored.IsOpen && !client.environmentStates[id].bossRewardChestSpawned,
                "animation-pending-open-waits-single-instance");
            Check(client.environmentStates[id].bossRewardChestInstance == restored && !GameManager.Instance.Dungeon.room.IsRegistered(restored),
                "animation-state-update-keeps-instance");
            restored.FinishBirth(); client.Advance(5.1f);
            Check(restored.IsOpen && !GameManager.Instance.Dungeon.room.IsRegistered(restored) && client.pendingEnvironmentReplays.Count == 0,
                "animation-finish-before-open-deregistration");
            Check(client.environmentStates[id].bossRewardChestSpawned && client.environmentStates[id].bossRewardChestInstance == restored,
                "animation-complete-retains-instance");
        }
        private static void MajorBeforeBirth()
        {
            EtgMultiplayerPlugin host; Chest chest;
            byte[] birth = Author(7, 72, out host, out chest); if (birth == null) return;
            int majorId = EnvironmentId(EnvironmentMajor, chest.majorBreakable);
            EnvironmentState major = new EnvironmentState { id = majorId, kind = EnvironmentMajor, revision = 3,
                position = chest.transform.position, destroyed = true, lastStatus = EnvironmentBroken };
            byte[] broken = host.BuildEnvironmentStatePacket(major, EnvironmentBroken);
            EtgMultiplayerPlugin client = Reset(true); client.Receive(broken);
            client.ClearPendingEnvironmentReplay(majorId);
            ChestFixture.delayBirth = true; client.Receive(birth); Chest restored = OnlyChest();
            client.Advance(0.3f);
            Check(!restored.majorBreakable.IsDestroyed && !client.pendingEnvironmentReplays.ContainsKey(majorId), "major-not-requeued-before-birth-complete");
            byte[] damaged = host.BuildEnvironmentStatePacket(new EnvironmentState { id = majorId, kind = EnvironmentMajor,
                revision = 4, position = chest.transform.position, hitPoints = 25 }, EnvironmentAlive);
            client.Receive(damaged);
            Check(restored.majorBreakable.HitPoints == 100, "major-hp-during-animation-waits");
            major.revision = 5; broken = host.BuildEnvironmentStatePacket(major, EnvironmentBroken);
            client.Receive(broken); client.Advance(0.3f);
            Check(!restored.majorBreakable.IsDestroyed, "major-during-animation-waits");
            restored.FinishBirth(); client.Advance(0.3f);
            Check(client.pendingEnvironmentReplays.ContainsKey(majorId), "known-major-requeued-after-birth");
            client.Advance(0.3f);
            Check(restored.majorBreakable.IsDestroyed && restored.majorBreakable.breaks == 1, "known-major-real-replay-breaks-once");
            client.Receive(birth); client.Receive(broken); client.Advance(1);
            Check(ChestFixture.spawns == 1 && restored.majorBreakable.breaks == 1, "broken-duplicate-does-not-respawn");
        }
        private static void Malformed()
        {
            EtgMultiplayerPlugin host; Chest chest;
            byte[] valid = Author(7, 72, out host, out chest); if (valid == null) return;
            for (int length = 0; length <= 51; length++)
            {
                if (length == 50) continue;
                byte[] packet = new byte[length]; Array.Copy(valid, packet, Math.Min(valid.Length, length));
                EtgMultiplayerPlugin client = Reset(true); client.Receive(packet);
                Check(client.environmentStates.Count == 0 && ChestFixture.spawns == 0, "reject-length-" + length);
            }
            Action<byte[]>[] corruptions = {
                packet => packet[7]--, packet => packet[27] = 0, packet => packet[27] = 24,
                packet => packet[25] = EnvironmentMajor, packet => packet[40] = 0, packet => packet[40] = 8,
                packet => packet[41] = 0, packet => packet[41] = 3, packet => packet[42] = 3, packet => packet[43] = 3,
                packet => BitConverter.GetBytes((ushort)128).CopyTo(packet, 44),
                packet => BitConverter.GetBytes(float.NaN).CopyTo(packet, 46),
                packet => BitConverter.GetBytes(float.PositiveInfinity).CopyTo(packet, 16),
                packet => BitConverter.GetBytes(float.NegativeInfinity).CopyTo(packet, 20),
                packet => BitConverter.GetBytes(float.NaN).CopyTo(packet, 28),
                packet => BitConverter.GetBytes(0).CopyTo(packet, 8), packet => BitConverter.GetBytes(0u).CopyTo(packet, 12),
                packet => { packet[24] = EnvironmentChestCarried; packet[26] = 255; BitConverter.GetBytes(1u).CopyTo(packet, 32); },
                packet => { packet[24] = EnvironmentChestCarried; packet[26] = 1; }
            };
            foreach (Action<byte[]> corrupt in corruptions)
            {
                byte[] packet = (byte[])valid.Clone(); corrupt(packet);
                EtgMultiplayerPlugin client = Reset(true); client.Receive(packet);
                Check(client.environmentStates.Count == 0 && client.pendingEnvironmentReplays.Count == 0 && ChestFixture.spawns == 0,
                    "malformed-rejected-before-mutation");
            }
            EtgMultiplayerPlugin server = Reset(false); server.Receive(valid);
            Check(server.environmentStates.Count == 0, "host-does-not-accept-client-birth");
        }
        private static void Envelope()
        {
            EtgMultiplayerPlugin host; Chest chest;
            byte[] birth = Author(7, 72, out host, out chest); if (birth == null) return;
            Check(IsCompletePacket(birth), "envelope-admits-birth");
            byte[] bad = (byte[])birth.Clone(); bad[27] = 0;
            Check(!IsCompletePacket(bad), "envelope-needs-birth-marker");
            bad = (byte[])birth.Clone(); bad[25] = EnvironmentMajor;
            Check(!IsCompletePacket(bad), "envelope-needs-chest-kind");
            bad = (byte[])birth.Clone(); bad[0] ^= 1;
            Check(!IsCompletePacket(bad) && !IsCompletePacket(null), "envelope-checks-magic-and-null");
        }
        private static void Shifted()
        {
            EtgMultiplayerPlugin host = Reset(false); ChestFixture.shiftOnSpawn = true;
            Chest chest = GameManager.Instance.Dungeon.room.Reward(true, GameManager.Instance.RewardManager.Synergy_Chest, new IntVector2(12, 24));
            byte[] birth = host.broadcasts.Single(); int id = BitConverter.ToInt32(birth, 8);
            Check(BitConverter.ToSingle(birth, 16) == 12 && BitConverter.ToSingle(birth, 20) == 24 && BitConverter.ToSingle(birth, 46) == 0,
                "shifted-preserves-spawn-origin");
            Check(host.FindChestCarrySource(id, new Vector2(12, 24)) == chest, "shifted-instance-source-lookup");
            EtgMultiplayerPlugin client = Reset(true); ChestFixture.shiftOnSpawn = true; client.Receive(birth);
            Chest restored = OnlyChest(); restored.transform.position = new Vector3(18, 29, -3);
            Check(client.FindChestCarrySource(id, new Vector2(12, 24)) == restored, "shifted-instance-source-lookup");
            Instance = host; chest.IsOpen = true; ChestOpenPostfix(chest, null);
            client.Receive(host.broadcasts.Last());
            Check(restored.IsOpen && ChestFixture.spawns == 1, "shifted-open-finds-existing-instance");
        }
        private static void CoopLock()
        {
            foreach (bool locked in new[] { false, true })
            {
                EtgMultiplayerPlugin host = Reset(false); ChestFixture.coopAtSpawn = true; ChestFixture.flags = locked ? (ushort)8 : (ushort)0;
                Chest chest = GameManager.Instance.Dungeon.room.Reward(true, GameManager.Instance.RewardManager.Synergy_Chest, new IntVector2(12, 24));
                byte[] birth = host.broadcasts.Single();
                Check(!chest.IsLocked && (bool)AccessTools.Field(typeof(Chest), "m_cachedLockedState").GetValue(chest) == locked,
                    "native-host-coop-caches-original-lock");
                Check((birth[27] & 1) != 0 && ((BitConverter.ToUInt16(birth, 44) & 8) != 0) == locked, "coop-birth-retains-original-lock");
                host.ChangeCoopChest(chest, false);
                Check(chest.IsLocked == locked, "native-host-uncoop-restores-lock");
                EtgMultiplayerPlugin client = Reset(true); ChestFixture.coopAtSpawn = true; client.Receive(birth);
                Chest restored = OnlyChest();
                Check(!restored.IsLocked && (bool)AccessTools.Field(typeof(Chest), "m_cachedLockedState").GetValue(restored) == locked,
                    "native-client-coop-caches-original-lock");
                client.ChangeCoopChest(restored, false);
                Check(restored.IsLocked == locked && restored.overrideOpenAnimName == string.Empty, "native-client-uncoop-restores-lock");
                host.broadcasts.Clear(); Time.unscaledTime = 1; host.FixtureRepeatEnvironmentStates();
                client = Reset(true); ChestFixture.coopAtSpawn = true; client.Receive(host.broadcasts.Single());
                restored = OnlyChest(); client.ChangeCoopChest(restored, false);
                Check(restored.IsLocked == locked && UnityEngine.Random.reads == 0, "latejoin-coop-original-lock-restored");
            }
        }
        private static void Coordinates()
        {
            EtgMultiplayerPlugin host = Reset(false);
            Chest prefab = GameManager.Instance.RewardManager.Synergy_Chest;
            Vector3 origin = new Vector3(-12.25f, 24.125f, -2.75f);
            Chest chest = Chest.Spawn(prefab, origin, GameManager.Instance.Dungeon.room);
            host.RecordBossRewardChest(prefab, chest, origin);
            byte[] birth = host.broadcasts.Single();
            Check(BitConverter.ToSingle(birth, 16) == origin.x && BitConverter.ToSingle(birth, 20) == origin.y
                && BitConverter.ToSingle(birth, 46) == origin.z, "record-full-precision-xyz");
            EtgMultiplayerPlugin client = Reset(true); client.Receive(birth); Chest restored = OnlyChest();
            Check(restored.transform.position.x == origin.x && restored.transform.position.y == origin.y
                && restored.transform.position.z == origin.z, "restore-full-precision-xyz");
        }
        public static int Main(string[] arguments)
        {
            try
            {
                Harmony harmony = new Harmony("etgm.tests.boss-reward-chest");
                harmony.Patch(AccessTools.Method(typeof(RoomHandler), "Reward"),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossRewardPrefix"),
                    transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossRewardChestTranspiler"));
                harmony.Patch(AccessTools.Method(typeof(Chest), "Initialize"),
                    transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ShrineChestInitializeTranspiler"));
                string selected = arguments[0];
                if (selected == "all" || selected == "native") Case("native", () => NativeCalls(arguments[1]));
                if (selected == "all" || selected == "roundtrip") Case("roundtrip", RoundTrip);
                if (selected == "all" || selected == "solo") Case("solo", SoloAndLegacy);
                if (selected == "all" || selected == "opened") Case("opened", OpenAndLateJoin);
                if (selected == "all" || selected == "carry") Case("carry", Carry);
                if (selected == "all" || selected == "deferred") Case("deferred", DeferredBirth);
                if (selected == "all" || selected == "animation") Case("animation", BirthAnimation);
                if (selected == "all" || selected == "major") Case("major", MajorBeforeBirth);
                if (selected == "all" || selected == "malformed") Case("malformed", Malformed);
                if (selected == "all" || selected == "envelope") Case("envelope", Envelope);
                if (selected == "all" || selected == "shifted") Case("shifted", Shifted);
                if (selected == "all" || selected == "coop") Case("coop", CoopLock);
                if (selected == "all" || selected == "coordinates") Case("coordinates", Coordinates);
            }
            catch (Exception exception) { errors++; Console.WriteLine("ERROR harness: " + exception); }
            Console.WriteLine("BOSS-REWARD-CHEST cases=" + cases + " checks=" + checks + " failures=" + failures + " errors=" + errors);
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}
