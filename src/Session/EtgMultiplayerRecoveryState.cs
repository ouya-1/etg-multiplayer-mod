using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int MaxRecoveryBytes = 1024 * 1024;
        private const uint RecoveryMagic = 0x52475445;
        // 3: the income watermark became a branch/commit/cumulative triple (R3).
        // A format-2 journal carried a generation counter under a different
        // currency model, so it is rejected instead of being mixed with a
        // protocol-19 wallet; the same holds for every older format.
        // 4: a checkpoint statistic row is now a whole `StatsRecordSize` (52)
        // participant record - statistics plus the participant identity that
        // owns them (plan 14.3.2).  A format-3 file laid its rows out 36 bytes
        // apart, so reading one with this build would hand a record the wrong
        // bytes; older formats are rejected rather than reinterpreted.
        // 5: the same row grew its trailing participation seconds (plan 14.3.7,
        // `StatsRecordSize` 52 -> 56).  A format-4 file would give the last
        // field of every row the next row's first bytes; rejected, not read.
        // 6 (P5-9): the host checkpoint's opaque native context grew a shrine meta block
        // (`ShrineMeta`: Beholster donation mask + per-shrine use counters + cleansed room hashes).
        // A format-5 file has no such block, so reading it with this build would decode the
        // following section at the wrong offset - rejected rather than half-decoded, the same
        // discipline every earlier bump follows. Disk framing alone cannot protect raw
        // checkpoint player payloads transferred between peers; their wire revision must match.
        // 7: checkpoint players carry NPC evidence with the same inventory vintage.
        // Client 8 also preserves each contribution's immutable origin epoch.
        // Raw checkpoint payloads travel on the wire, so protocol 92 rejects older peers.
        // Host 8 / client 9 add native-return reward evidence and equipment; wire revision 93.
        // Host 9 / client 10 atomically store NPC authorizations and applied claim receipts.
        // Protocol 94 also changes raw checkpoint-player payloads; no old payload is inferred.
        // Host 10 stores the native Boss Rush destination mode; client journals are unchanged.
        private const ushort RecoveryFormat = 10;
        // Host 12 adds each participant's native save slot to the current checkpoint payload.
        // Original PR482 used host 11; do not accept that older candidate as this merged layout.
        // HCP21/22 add team mastery before DIF1. HCP19/20 have only DIF1, HCP16–18 predate it.
        private const ushort HostCheckpointFormat = HostCheckpointFormatVersion,
            HostCheckpointFormatVersion = 21, HostCheckpointStableFormatVersion = 22;
        // Client 11 binds native currency to its applied in-memory income cut.
        // Older client snapshots may contain credits above their stored watermark.
        // Client 12 adds the participant's native save slot; income 10 and NPC 2 stay unchanged.
        // Client 17 adds the Winchester game tail after Gun Soul; CJ16 is accepted without that tail.
        // Client 16 adds the participant's Gun Soul snapshot after the NPC sections.
        // Client 15 has no Gun Soul tail and is refused, not decoded as CJ16.
        // Host 15 adds each participant's Gun Soul snapshot after the vitals record.
        // Older host checkpoints decode Gun Soul bytes as statistics; refuse them.
        // CJ20 (stock) / CJ21 (catalog) adds the client damage-credit cut.
        private const ushort ClientJournalFormat = 20;
        private static readonly FieldInfo RecoverySelectedItem = typeof(PlayerController).GetField(
            "m_selectedItemIndex", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo PlatinumProgress = RecoveryItemField(typeof(PlatinumBulletsItem),
            "m_totalBulletsFiredNormalizedByFireRate", typeof(float));
        private static readonly FieldInfo PlatinumDamage = RecoveryItemField(typeof(PlatinumBulletsItem), "DamageStat", typeof(StatModifier));
        private static readonly FieldInfo PlatinumRate = RecoveryItemField(typeof(PlatinumBulletsItem), "RateOfFireStat", typeof(StatModifier));
        private static readonly MethodInfo PlatinumRebuild = typeof(PlatinumBulletsItem).GetMethod(
            "UpdateContributions", BindingFlags.Instance | BindingFlags.NonPublic);
        private readonly RecoveryApplyScopeCore recoveryApplyScope = new RecoveryApplyScopeCore();
        private bool applyingRecovery { get { return recoveryApplyScope.IsApplying; } }

        private sealed class RecoveryApplyScopeCore
        {
            private bool applyingRecovery;

            internal bool IsApplying { get { return applyingRecovery; } }
            internal void BeginApply() { applyingRecovery = true; }
            internal void RestoreApply(bool previous) { applyingRecovery = previous; }
        }

        private static bool recoveryChallengeNoneKnown;
        private static int recoveryChallengeChangeDepth;
        private readonly List<PlayerController> recoveryInventoryQuarantine = new List<PlayerController>();
        private readonly List<KeyValuePair<WeakReference, StatModifier>> recoveryTemporaryModifiers =
            new List<KeyValuePair<WeakReference, StatModifier>>();
        private PickupObject[] recoveryActiveItems;

        private static int CaptureRecoveryChallengeMode()
        {
            if (recoveryChallengeNoneKnown && recoveryChallengeChangeDepth == 0) return (int)ChallengeModeType.None;
            ChallengeModeType mode = ChallengeManager.ChallengeModeType;
            recoveryChallengeNoneKnown = recoveryChallengeChangeDepth == 0 && mode == ChallengeModeType.None;
            return (int)mode;
        }

        private static void InvalidateRecoveryChallengeMode()
        {
            recoveryChallengeNoneKnown = false;
        }

        private static void RecoveryChallengeSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            InvalidateRecoveryChallengeMode();
        }

        private static Exception RecoveryChallengeChangeFinished(Exception __exception)
        {
            recoveryChallengeChangeDepth--;
            InvalidateRecoveryChallengeMode();
            return __exception;
        }

        private static void RecoveryChallengeChangeBegin()
        {
            recoveryChallengeChangeDepth++;
            InvalidateRecoveryChallengeMode();
        }

        private static void InstallRecoveryChallengeHooks(HarmonyLib.Harmony harmony)
        {
            recoveryChallengeNoneKnown = false;
            recoveryChallengeChangeDepth = 0;
            harmony.Patch(HarmonyLib.AccessTools.PropertySetter(typeof(ChallengeManager), "ChallengeModeType"),
                prefix: new HarmonyLib.HarmonyMethod(typeof(EtgMultiplayerPlugin), "RecoveryChallengeChangeBegin"),
                finalizer: new HarmonyLib.HarmonyMethod(typeof(EtgMultiplayerPlugin), "RecoveryChallengeChangeFinished"));
            harmony.Patch(HarmonyLib.AccessTools.Method(typeof(ChallengeManager), "Start"),
                prefix: new HarmonyLib.HarmonyMethod(typeof(EtgMultiplayerPlugin), "InvalidateRecoveryChallengeMode"));
            harmony.Patch(HarmonyLib.AccessTools.Method(typeof(ChallengeManager), "OnDestroy"),
                postfix: new HarmonyLib.HarmonyMethod(typeof(EtgMultiplayerPlugin), "InvalidateRecoveryChallengeMode"));
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += RecoveryChallengeSceneLoaded;
            harmony.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(MachoBraceItem), "HandleDamageBoost")),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "RecoveryTemporaryModifierTranspiler"));
            harmony.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(MachoBraceSynergyProcessor), "HandleDamageBoost")),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "RecoveryTemporaryModifierTranspiler"));
            harmony.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(ThrownGunPassiveItem), "HandleDamageBoost")),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "RecoveryTemporaryModifierTranspiler"));
            harmony.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(EyeOfTheTigerItem), "HandleTimedKillStatBoost")),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "RecoveryTemporaryModifierTranspiler"));
            harmony.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(RagePassiveItem), "HandleRage")),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "RecoveryTemporaryModifierTranspiler"));
            harmony.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(NanomachinesItem), "HandleRageCooldown")),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "RecoveryTemporaryModifierTranspiler"));
            harmony.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(TableFlipItem), "HandleRageCooldown")),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "RecoveryTemporaryModifierTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(MotionTriggeredStatSynergyProcessor), "Update"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "RecoveryTemporaryModifierTranspiler"));
        }

        private static IEnumerable<CodeInstruction> RecoveryTemporaryModifierTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            var additions = new Dictionary<FieldInfo, CodeInstruction>();
            FieldInfo ownerless = typeof(PlayerController).GetField("ownerlessStatModifiers");
            MethodInfo add = typeof(List<StatModifier>).GetMethod("Add");
            MethodInfo remove = typeof(List<StatModifier>).GetMethod("Remove");
            for (int index = 3; index < code.Count; index++)
            {
                CodeInstruction call = code[index];
                if (!call.Calls(add) && !call.Calls(remove)) continue;
                FieldInfo modifier = code[index - 1].operand as FieldInfo;
                if (code[index - 1].opcode != OpCodes.Ldfld || modifier == null || modifier.FieldType != typeof(StatModifier)) continue;
                int list = code[index - 2].opcode == OpCodes.Ldarg_0 ? index - 3 : index - 4;
                if (list < 0 || code[list].opcode != OpCodes.Ldfld || !ownerless.Equals(code[list].operand)) continue;
                if (call.Calls(add)) additions[modifier] = call;
                else
                {
                    CodeInstruction added;
                    if (!additions.TryGetValue(modifier, out added)) continue;
                    added.opcode = call.opcode = OpCodes.Call;
                    added.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "AddRecoveryTemporaryModifier");
                    call.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "RemoveRecoveryTemporaryModifier");
                }
            }
            return code;
        }

        private static void AddRecoveryTemporaryModifier(List<StatModifier> modifiers, StatModifier modifier)
        {
            modifiers.Add(modifier);
            if (Instance != null && Instance.sessionStarted)
                Instance.recoveryTemporaryModifiers.Add(new KeyValuePair<WeakReference, StatModifier>(new WeakReference(modifiers), modifier));
        }

        private static bool RemoveRecoveryTemporaryModifier(List<StatModifier> modifiers, StatModifier modifier)
        {
            bool removed = modifiers.Remove(modifier);
            if (Instance != null)
            {
                var active = Instance.recoveryTemporaryModifiers;
                for (int index = active.Count - 1; index >= 0; index--)
                    if (ReferenceEquals(active[index].Value, modifier) && ReferenceEquals(active[index].Key.Target, modifiers))
                    {
                        active.RemoveAt(index);
                        break;
                    }
            }
            return removed;
        }

        private sealed class RecoveryEquipment
        {
            public PickupState state;
            public readonly List<int> mergedGuns = new List<int>();

            private const string ScalarTag = "etgm:scalar:1";
            public object Scalar
            {
                get { return state.extra.Count == 2 && ScalarTag.Equals(state.extra[0]) ? state.extra[1] : null; }
                set { state.extra.Add(ScalarTag); state.extra.Add(value); }
            }
        }

        // A credential starts before the first native change. Only its owner can publish it.
        private enum ClientInventoryPreparationPhase { Restoring, Prepared, Retired }

        private sealed class ClientInventoryPreparation
        {
            public PlayerController player;
            public object inventory, consumables;
            public ClientRecoveryJournal journal;
            public FloorDescriptor destination;
            public Guid wire, run, participant, host;
            public uint epoch;
            public byte slot;
            public int floor;
            public byte[] bytes;
            public ClientInventoryPreparationPhase phase;
        }

        private sealed class RecoveryInventory
        {
            public byte character, flags;
            public int mastery, challenge, keys, currency, blanks, ratKeys, spiceCount, selectedGun = -1, selectedItem = -1;
            public float health, armor;
            public readonly List<RecoveryEquipment> guns = new List<RecoveryEquipment>();
            public readonly List<RecoveryEquipment> passives = new List<RecoveryEquipment>();
            public readonly List<RecoveryEquipment> actives = new List<RecoveryEquipment>();
            public readonly List<StatModifier> modifiers = new List<StatModifier>();

            private static class Defined<T> where T : struct
            {
                internal static readonly T[] Values = (T[])Enum.GetValues(typeof(T));
            }

            public static bool IsDefined<T>(T value) where T : struct
            {
                return Array.IndexOf(Defined<T>.Values, value) >= 0;
            }
        }

        private static RecoveryEquipment CaptureRecoveryEquipment(PickupObject pickup)
        {
            if (pickup == null || pickup.PreventSaveSerialization)
                throw new InvalidDataException("A temporary item cannot be checkpointed yet.");
            RecoveryEquipment result = new RecoveryEquipment();
            result.state = CapturePickupStateCore(pickup);
            Gun gun = pickup as Gun;
            if (gun != null && gun.DuctTapeMergedGunIDs != null)
                result.mergedGuns.AddRange(gun.DuctTapeMergedGunIDs);
            return result;
        }

        private static Assembly RecoveryPluginAssembly(string guid, Version version)
        {
            BepInEx.PluginInfo plugin;
            return BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(guid, out plugin)
                && plugin.Instance != null && plugin.Metadata.Version == version ? plugin.Instance.GetType().Assembly : null;
        }

        private static Component RecoveryPluginComponent(Component host, string guid, Version version, string name)
        {
            Assembly assembly = RecoveryPluginAssembly(guid, version);
            Type type = assembly == null ? null : assembly.GetType(name);
            return type == null ? null : host.GetComponent(type);
        }

        private static FieldInfo RecoveryItemField(Type type, string name, Type expected,
            BindingFlags visibility = BindingFlags.NonPublic)
        {
            FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.DeclaredOnly | visibility);
            if (field == null || field.FieldType != expected || (visibility == BindingFlags.NonPublic && !field.IsPrivate)) return null;
            return field;
        }

        private static void ExcludeRecoveryModifier(Component item, HashSet<StatModifier> excluded, string name,
            BindingFlags visibility = BindingFlags.NonPublic)
        {
            FieldInfo field = RecoveryItemField(item.GetType(), name, typeof(StatModifier), visibility);
            if (field == null) return;
            StatModifier modifier = (StatModifier)field.GetValue(item);
            if (modifier != null) excluded.Add(modifier);
        }

        private static FieldInfo ResolveRecoveryPassive(PassiveItem item, PlayerController player,
            HashSet<StatModifier> excluded = null)
        {
            Type type = item.GetType();
            FieldInfo field;
            switch (type.FullName)
            {
                case "GungeonCOTL.passive_items.DoctrineOfSin":
                case "GungeonCOTL.passive_items.CrownUpgradeResurrection":
                    if (type.Assembly != RecoveryPluginAssembly("Ricky2148.etg.GungeonCOTL", new Version(1, 1, 1))) return null;
                    string name = type.Name == "DoctrineOfSin" ? "ChestSpawned" : "hasRevived";
                    field = RecoveryItemField(type, name, typeof(bool), BindingFlags.Public | BindingFlags.NonPublic);
                    break;
                case "BankerItems.BankerItem":
                    if (type.Assembly != RecoveryPluginAssembly("spapi.etg.bankeritems", new Version(1, 2, 6))) return null;
                    if (excluded != null && item.Owner == player)
                        ExcludeRecoveryModifier(item, excluded, "mod", BindingFlags.Public);
                    field = RecoveryItemField(type, "gaveMoney", typeof(bool), BindingFlags.Public);
                    break;
                case "LOLItems.passive_items.GuardianAngel":
                    if (type.Assembly != RecoveryPluginAssembly("Ricky2148.etg.LOLItems", new Version(3, 2, 1))) return null;
                    field = RecoveryItemField(type, "hasRevived", typeof(bool));
                    break;
                case "LccMod.Chunkan":
                    if (type.Assembly != RecoveryPluginAssembly("creator.etg.lordfortress", new Version(1, 0, 3))) return null;
                    field = RecoveryItemField(type, "effectsApplied", typeof(bool));
                    break;
                case "DimensionHopper.Goggles":
                    if (excluded != null && item.Owner == player
                        && type.Assembly == RecoveryPluginAssembly("somebunny.etg.ellerymod", new Version(1, 0, 2)))
                        ExcludeRecoveryModifier(item, excluded, "Coolness", BindingFlags.Public);
                    return null;
                case "Minstrel.Neumetronome":
                    if (type.Assembly != RecoveryPluginAssembly("Lynceus.etg.Minstrel", new Version(1, 2, 0))) return null;
                    field = RecoveryItemField(type, "m_sequentialKills", typeof(int));
                    break;
                default: return null;
            }
            return field != null && !field.IsInitOnly ? field : null;
        }

        private static void ExcludeRecoveryActiveModifiers(PlayerItem item, PlayerController player, HashSet<StatModifier> excluded)
        {
            Type type = item.GetType();
            bool soda = type.FullName == "TF2Stuff.Bonk_Soda";
            if (soda || type.FullName == "TF2Stuff.Buffalo_Steak")
            {
                if (item.LastOwner != player || type.Assembly != RecoveryPluginAssembly("qaday.etg.blammcocatalogue", new Version(2, 2, 3))) return;
                FieldInfo active = soda ? RecoveryItemField(type, "isCurrentlyActive", typeof(bool))
                    : RecoveryItemField(type, "isActive", typeof(bool), BindingFlags.Public);
                if (active == null || !(bool)active.GetValue(item)) return;
                ExcludeRecoveryModifier(item, excluded, "speed");
                if (soda) ExcludeRecoveryModifier(item, excluded, "rollDamage");
                else
                {
                    ExcludeRecoveryModifier(item, excluded, "firerate");
                    ExcludeRecoveryModifier(item, excluded, "damage");
                    ExcludeRecoveryModifier(item, excluded, "reloadspeed");
                }
                return;
            }
            if (type.FullName != "LichItems.LichsBookItem"
                || type.Assembly != RecoveryPluginAssembly("spapi.etg.lichitems", new Version(1, 0, 11))) return;
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            FieldInfo instance = type.GetField("m_instanceBook", fields);
            GameObject root = instance == null ? null : instance.GetValue(item) as GameObject;
            if (root == null) return;
            Type zoneType = type.Assembly.GetType("LichItems.LichsBook");
            FieldInfo bonuses = zoneType == null ? null : zoneType.GetField("statModifiers", fields);
            if (bonuses == null) return;
            var zone = root.GetComponent(zoneType);
            var byPlayer = zone == null ? null : bonuses.GetValue(zone) as Dictionary<PlayerController, StatModifier>;
            StatModifier modifier;
            if (byPlayer != null && byPlayer.TryGetValue(player, out modifier) && modifier != null) excluded.Add(modifier);
        }

        private static void ExcludeRecoveryPlayerModifiers(PlayerController player, HashSet<StatModifier> excluded)
        {
            if (Instance != null)
            {
                var timed = Instance.recoveryTemporaryModifiers;
                for (int index = timed.Count - 1; index >= 0; index--)
                {
                    var modifiers = timed[index].Key.Target as List<StatModifier>;
                    if (modifiers == null || !modifiers.Contains(timed[index].Value)) timed.RemoveAt(index);
                    else if (ReferenceEquals(modifiers, player.ownerlessStatModifiers)) excluded.Add(timed[index].Value);
                }
            }
            Component effect = RecoveryPluginComponent(player, "milz.etg.loopthegungeon", new Version(1, 1, 5),
                "HellRage+HellRageOnCombat");
            if (effect == null) return;
            FieldInfo owner = RecoveryItemField(effect.GetType(), "_owner", typeof(PlayerController));
            FieldInfo active = RecoveryItemField(effect.GetType(), "_buffActive", typeof(bool));
            if (owner != null && ReferenceEquals(owner.GetValue(effect), player) && active != null && (bool)active.GetValue(effect))
                ExcludeRecoveryModifier(effect, excluded, "_damageMod");
        }

        private static T RecoveryEffectValue<T>(Type type, object source, string name)
        {
            FieldInfo field = RecoveryItemField(type, name, typeof(T), BindingFlags.Public | BindingFlags.NonPublic);
            return field == null ? default(T) : (T)field.GetValue(source);
        }

        private static void ExcludeRecoveryCompanionModifiers(CompanionItem item, PlayerController player,
            Assembly assembly, HashSet<StatModifier> excluded)
        {
            if (item.Owner != player || item.ExtantCompanion == null) return;
            Type type = assembly.GetType("GunRev.EnergyCell+EnergyModuleCompanionBehaviour");
            Component effect = type == null ? null : item.ExtantCompanion.GetComponent(type);
            if (effect == null || !ReferenceEquals(RecoveryEffectValue<PlayerController>(type, effect, "Owner"), player)
                || !RecoveryEffectValue<bool>(type, effect, "m_ModifiedStats")) return;
            StatModifier fire = RecoveryEffectValue<StatModifier>(type, effect, "fireSpeedMod");
            StatModifier reload = RecoveryEffectValue<StatModifier>(type, effect, "reloadSpeedMod");
            if (fire != null) excluded.Add(fire);
            if (reload != null) excluded.Add(reload);
        }

        private static void ExcludeRecoveryGunModifiers(Gun gun, PlayerController player,
            Assembly assembly, HashSet<StatModifier> excluded)
        {
            Type type = assembly.GetType("GunRev.GunAffixBehaviour");
            Component effect = type == null ? null : gun.GetComponent(type);
            if (effect == null || !ReferenceEquals(RecoveryEffectValue<PlayerController>(type, effect, "player"), player)
                || !RecoveryEffectValue<bool>(type, effect, "StatsApplied")) return;
            Type affixType = type.GetNestedType("Affix");
            if (affixType == null) return;
            FieldInfo affixes = RecoveryItemField(type, "CurrentAffixes", typeof(List<>).MakeGenericType(affixType), BindingFlags.Public);
            if (affixes == null) return;
            foreach (object affix in (System.Collections.IEnumerable)affixes.GetValue(effect))
            {
                List<StatModifier> modifiers = RecoveryEffectValue<List<StatModifier>>(affixType, affix, "StatModifiers");
                if (modifiers != null) excluded.UnionWith(modifiers);
            }
        }

        private static bool TransferRecoveryGunGrowth(Gun gun, RecoveryEquipment equipment, bool restoring,
            HashSet<StatModifier> excluded = null)
        {
            Component behavior = RecoveryPluginComponent(gun, "spapi.etg.cutcharactersreborn", new Version(1, 1, 4),
                "ReturnUnusedCharacters.Characters.Lamey.Items.DotZipCarbine");
            if (behavior == null) return false;
            Type type = behavior.GetType();
            FieldInfo value = RecoveryItemField(type, "stats", typeof(float), BindingFlags.Public);
            FieldInfo capacity = RecoveryItemField(type, "ammoMod", typeof(StatModifier));
            FieldInfo clip = RecoveryItemField(type, "clipMod", typeof(StatModifier));
            if (value == null || value.IsInitOnly || capacity == null || clip == null) return false;
            StatModifier ammoMod = (StatModifier)capacity.GetValue(behavior);
            StatModifier clipMod = (StatModifier)clip.GetValue(behavior);
            if (restoring)
            {
                float amount = (float)equipment.Scalar;
                value.SetValue(behavior, amount);
                if (ammoMod != null) ammoMod.amount = amount;
                if (clipMod != null) clipMod.amount = amount;
            }
            else
            {
                equipment.Scalar = value.GetValue(behavior);
                if (excluded != null && ammoMod != null) excluded.Add(ammoMod);
                if (excluded != null && clipMod != null) excluded.Add(clipMod);
            }
            return true;
        }

        private static RecoveryInventory CaptureRecoveryInventory(PlayerController player)
        {
            if (Instance != null) Instance.AssertNpcTradeInventoryCapture();
            if (player == null || player.inventory == null || player.healthHaver == null)
                throw new InvalidDataException("The native player is not ready for a checkpoint.");
            RecoveryInventory result = new RecoveryInventory();
            result.character = (byte)player.characterIdentity;
            result.flags = (byte)((player.IsUsingAlternateCostume ? 1 : 0)
                | (player.CharacterUsesRandomGuns ? 2 : 0) | (player.HasTakenDamageThisRun ? 4 : 0)
                | (player.HasFiredNonStartingGun ? 8 : 0) | (player.GetComponent<Bloodthirst>() != null ? 16 : 0)
                | (player.IsTemporaryEeveeForUnlock ? 32 : 0));
            result.flags |= NpcOxHeldItemRecovery.Capture(player);
            result.mastery = player.MasteryTokensCollectedThisRun;
            result.challenge = CaptureRecoveryChallengeMode();
            result.health = player.healthHaver.GetCurrentHealth();
            result.armor = player.healthHaver.Armor;
            result.keys = player.carriedConsumables.KeyBullets;
            result.currency = player.carriedConsumables.Currency;
            result.blanks = player.Blanks;
            result.ratKeys = player.carriedConsumables.ResourcefulRatKeys;
            result.spiceCount = player.spiceCount;
            result.selectedGun = -1;
            HashSet<StatModifier> excluded = player.ownerlessStatModifiers != null && player.ownerlessStatModifiers.Count > 0
                ? new HashSet<StatModifier>() : null;
            Assembly equipmentEffects = excluded == null ? null : RecoveryPluginAssembly("notsoai.etg.gunrev", new Version(0, 1, 0));
            if (excluded != null) ExcludeRecoveryPlayerModifiers(player, excluded);
            if (player.inventory.AllGuns != null)
            {
                foreach (Gun gun in player.inventory.AllGuns)
                {
                    if (gun == null || gun.PreventSaveSerialization) continue;
                    if (ReferenceEquals(gun, player.CurrentGun)) result.selectedGun = result.guns.Count;
                    RecoveryEquipment equipment = CaptureRecoveryEquipment(gun);
                    if (gun.CurrentOwner == player)
                    {
                        if (equipmentEffects != null) ExcludeRecoveryGunModifiers(gun, player, equipmentEffects, excluded);
                        if (equipment.state.extra.Count == 0) TransferRecoveryGunGrowth(gun, equipment, false, excluded);
                    }
                    result.guns.Add(equipment);
                }
            }
            if (player.passiveItems != null)
            {
                foreach (PassiveItem item in player.passiveItems)
                {
                    if (item == null || item.PreventSaveSerialization) continue;
                    RecoveryEquipment equipment = CaptureRecoveryEquipment(item);
                    if (item is PlatinumBulletsItem && item.Owner == player && equipment.state.pickupId == 627)
                    {
                        StatModifier damage = (StatModifier)PlatinumDamage.GetValue(item);
                        equipment.state.extra.Add(PlatinumProgress.GetValue(item));
                        equipment.state.extra.Add(damage != null);
                        if (damage != null && excluded != null)
                        {
                            excluded.Add(damage);
                            excluded.Add((StatModifier)PlatinumRate.GetValue(item));
                        }
                    }
                    if (equipmentEffects != null && item is CompanionItem)
                        ExcludeRecoveryCompanionModifiers((CompanionItem)item, player, equipmentEffects, excluded);
                    FieldInfo field = ResolveRecoveryPassive(item, player, excluded);
                    if (field != null && equipment.state.extra.Count == 0)
                    {
                        object value = field.GetValue(item);
                        if (true.Equals(value)) equipment.state.extra.Add(true);
                        else if (value is int && (int)value > 0 && item.Owner == player) equipment.Scalar = value;
                    }
                    result.passives.Add(equipment);
                }
            }
            result.selectedItem = -1;
            if (player.activeItems != null)
            {
                foreach (PlayerItem item in player.activeItems)
                {
                    if (item == null || item.PreventSaveSerialization) continue;
                    if (ReferenceEquals(item, player.CurrentItem)) result.selectedItem = result.actives.Count;
                    RecoveryEquipment active = CaptureRecoveryEquipment(item);
                    // These native items leave MidGameSerialize empty. Keep this state local to recovery.
                    if (active.state.extra.Count == 0)
                    {
                        Type type = item.GetType();
                        if (type == typeof(EstusFlaskItem)) active.Scalar = ((EstusFlaskItem)item).RemainingDrinks;
                        else if (type == typeof(RatPackItem)) active.Scalar = ((RatPackItem)item).ContainedBullets;
                        else if (type == typeof(FoldingTableItem) && item.m_cachedNumberOfUses > 0)
                            active.Scalar = item.m_cachedNumberOfUses;
                    }
                    result.actives.Add(active);
                    if (excluded != null) ExcludeRecoveryActiveModifiers(item, player, excluded);
                }
            }
            if (player.ownerlessStatModifiers != null)
                foreach (StatModifier modifier in player.ownerlessStatModifiers)
                    if (!modifier.ignoredForSaveData && (excluded == null || !excluded.Contains(modifier)))
                        result.modifiers.Add(new StatModifier {
                            statToBoost = modifier.statToBoost, modifyType = modifier.modifyType, amount = modifier.amount,
                            isMeatBunBuff = modifier.isMeatBunBuff });
            EncodeRecoveryInventory(result);
            return result;
        }

        private static void RequireRecovery(bool valid, string message)
        {
            if (!valid) throw new InvalidDataException(message);
        }

        private static void ValidateRecoveryInventory(RecoveryInventory inventory)
        {
            RequireRecovery(inventory != null, "Missing recovery inventory.");
            bool validCharacter = RecoveryInventory.IsDefined((PlayableCharacters)inventory.character)
                || (inventory.character > 10 && inventory.character < byte.MaxValue);
            RequireRecovery(validCharacter
                && RecoveryInventory.IsDefined((ChallengeModeType)inventory.challenge),
                "Invalid recovery character.");
            RequireRecovery(IsFinite(inventory.health) && inventory.health >= 0f && inventory.health <= 1000f
                && IsFinite(inventory.armor) && inventory.armor >= 0f && inventory.armor <= 1000f,
                "Invalid recovery health.");
            RequireRecovery(inventory.mastery >= 0 && inventory.mastery <= 1000
                && inventory.keys >= 0 && inventory.keys <= 1000000
                && inventory.currency >= 0 && inventory.currency <= 1000000
                && inventory.blanks >= 0 && inventory.blanks <= 1000000
                && inventory.ratKeys >= 0 && inventory.ratKeys <= 1000
                && inventory.spiceCount >= 0 && inventory.spiceCount <= 1000,
                "Invalid recovery resources.");
            RequireRecovery(inventory.guns.Count <= 128 && inventory.passives.Count <= 256
                && inventory.actives.Count <= 32 && inventory.modifiers.Count <= 256,
                "Recovery inventory exceeds its bounded capacity.");
            RequireRecovery(inventory.selectedGun >= -1 && inventory.selectedGun < inventory.guns.Count
                && inventory.selectedItem >= -1 && inventory.selectedItem < inventory.actives.Count,
                "Invalid selected recovery equipment.");
            foreach (StatModifier modifier in inventory.modifiers)
                RequireRecovery(modifier != null && RecoveryInventory.IsDefined(modifier.statToBoost)
                    && RecoveryInventory.IsDefined(modifier.modifyType)
                    && IsFinite(modifier.amount) && Mathf.Abs(modifier.amount) <= 1000000f,
                    "Invalid recovery stat modifier.");
        }

        private static byte[] EncodeRecoveryPickupState(PickupState state, RecoveryPickupRefs refs)
        {
            if (refs == null || state == null) return EncodePickupState(state);
            int gun;
            Type layout;
            RequireRecovery(TryMetronomeGun(state, out gun, out layout), "Invalid saved Metronome gun link.");
            gun = RecoveryPickupStateCodec.WriteGunId(gun, refs);
            byte[] bytes = EncodePickupStateCore(state, null, refs.StoreId, gun);
            RecoveryPickupStateCodec.MarkExternalGun(bytes, layout, gun);
            return bytes;
        }

        private static PickupState DecodeRecoveryPickupState(byte[] bytes, RecoveryPickupRefs refs)
        {
            PickupState state = DecodePickupStateCore(bytes, 0, bytes.Length, null, refs != null);
            if (refs == null || state == null) return state;
            RecoveryPickupStateCodec.ReadPickupIds(refs, ref state.pickupId, state.kind, state.mergedGunIds);
            int gun;
            Type layout;
            RequireRecovery(TryMetronomeGun(state, out gun, out layout), "Invalid saved Metronome gun link.");
            RecoveryPickupStateCodec.ReadGunLink(refs, state.extra, bytes[3], layout, gun);
            return state;
        }

        private static void WriteRecoveryEquipment(BinaryWriter writer, List<RecoveryEquipment> items, byte kind, RecoveryPickupRefs refs = null)
        {
            writer.Write((ushort)items.Count);
            foreach (RecoveryEquipment item in items)
            {
                RequireRecovery(item != null && item.state != null && item.state.kind == kind
                    && item.mergedGuns.Count <= 32 && (kind == 1 || item.mergedGuns.Count == 0),
                    "Invalid recovery equipment.");
                byte[] state = EncodeRecoveryPickupState(item.state, refs);
                writer.Write((ushort)state.Length);
                writer.Write(state);
                writer.Write((byte)item.mergedGuns.Count);
                foreach (int id in item.mergedGuns)
                {
                    if (refs == null) RequireRecovery((uint)id <= ushort.MaxValue, "Invalid merged gun id.");
                    writer.Write((ushort)(refs == null ? id : refs.WriteId(id, 1)));
                }
            }
        }

        private static void ReadRecoveryEquipment(BinaryReader reader, List<RecoveryEquipment> items, byte kind, int maximum, RecoveryPickupRefs refs = null)
        {
            int count = reader.ReadUInt16();
            RequireRecovery(count <= maximum, "Too many recovery items.");
            for (int i = 0; i < count; i++)
            {
                int length = reader.ReadUInt16();
                RequireRecovery(length >= PickupStateMinimum && length <= MaxPickupStateBytes,
                    "Invalid recovery item length.");
                byte[] encoded = reader.ReadBytes(length);
                RequireRecovery(encoded.Length == length, "Truncated recovery item.");
                RecoveryEquipment item = new RecoveryEquipment();
                item.state = DecodeRecoveryPickupState(encoded, refs);
                RequireRecovery(item.state != null && item.state.kind == kind, "Malformed recovery item.");
                if (kind == 2 && item.state.pickupId == 627 && item.state.extra.Count != 0)
                    RequireRecovery(item.state.extra.Count == 2 && item.state.extra[0] is float
                        && (float)item.state.extra[0] >= 0f && item.state.extra[1] is bool, "Invalid Platinum Bullets progress.");
                int merged = reader.ReadByte();
                RequireRecovery(merged <= 32 && (kind == 1 || merged == 0), "Malformed merged gun list.");
                for (int n = 0; n < merged; n++)
                {
                    int id = reader.ReadUInt16();
                    item.mergedGuns.Add(refs == null ? id : refs.ReadId(id, 1));
                }
                items.Add(item);
            }
        }

        private static byte[] EncodeRecoveryInventory(RecoveryInventory inventory, RecoveryPickupRefs refs = null,
            BinaryWriter destination = null)
        {
            ValidateRecoveryInventory(inventory);
            using (MemoryStream stream = destination == null ? new MemoryStream() : null)
            {
                BinaryWriter writer = destination ?? new BinaryWriter(stream, Encoding.UTF8);
                long start = writer.BaseStream.Position;
                writer.Write(inventory.character); writer.Write(inventory.flags);
                writer.Write(inventory.mastery); writer.Write(inventory.challenge);
                writer.Write(inventory.health); writer.Write(inventory.armor);
                writer.Write(inventory.keys); writer.Write(inventory.currency); writer.Write(inventory.blanks);
                writer.Write(inventory.selectedGun); writer.Write(inventory.selectedItem);
                WriteRecoveryEquipment(writer, inventory.guns, 1, refs);
                WriteRecoveryEquipment(writer, inventory.passives, 2, refs);
                WriteRecoveryEquipment(writer, inventory.actives, 3, refs);
                writer.Write((ushort)inventory.modifiers.Count);
                foreach (StatModifier modifier in inventory.modifiers)
                {
                    writer.Write((int)modifier.statToBoost);
                    writer.Write((byte)modifier.modifyType);
                    writer.Write(modifier.amount);
                }
                if (inventory.modifiers.Exists(modifier => modifier.isMeatBunBuff))
                {
                    writer.Write(0x3146424Du);
                    foreach (StatModifier modifier in inventory.modifiers) writer.Write(modifier.isMeatBunBuff);
                }
                if (inventory.ratKeys > 0 || inventory.spiceCount > 0)
                {
                    writer.Write(0x31535243u); // "CRS1"
                    writer.Write(inventory.ratKeys);
                    writer.Write(inventory.spiceCount);
                }
                RequireRecovery(writer.BaseStream.Position - start <= MaxRecoveryBytes, "Recovery inventory is too large.");
                return stream == null ? null : stream.ToArray();
            }
        }

        private static RecoveryInventory DecodeRecoveryInventory(byte[] encoded, RecoveryPickupRefs refs = null)
        {
            if (encoded == null || encoded.Length > MaxRecoveryBytes) return null;
            try
            {
                using (MemoryStream stream = new MemoryStream(encoded, false))
                using (BinaryReader reader = new BinaryReader(stream, Encoding.UTF8))
                {
                    RecoveryInventory result = new RecoveryInventory();
                    result.character = reader.ReadByte(); result.flags = reader.ReadByte();
                    result.mastery = reader.ReadInt32(); result.challenge = reader.ReadInt32();
                    result.health = reader.ReadSingle(); result.armor = reader.ReadSingle();
                    result.keys = reader.ReadInt32(); result.currency = reader.ReadInt32(); result.blanks = reader.ReadInt32();
                    result.selectedGun = reader.ReadInt32(); result.selectedItem = reader.ReadInt32();
                    ReadRecoveryEquipment(reader, result.guns, 1, 128, refs);
                    ReadRecoveryEquipment(reader, result.passives, 2, 256, refs);
                    ReadRecoveryEquipment(reader, result.actives, 3, 32, refs);
                    int modifiers = reader.ReadUInt16();
                    RequireRecovery(modifiers <= 256, "Too many recovery modifiers.");
                    for (int i = 0; i < modifiers; i++)
                        result.modifiers.Add(new StatModifier {
                            statToBoost = (PlayerStats.StatType)reader.ReadInt32(),
                            modifyType = (StatModifier.ModifyMethod)reader.ReadByte(), amount = reader.ReadSingle() });
                    bool sawMeatBun = false;
                    bool sawConsumables = false;
                    while (stream.Position < stream.Length)
                    {
                        uint tag = reader.ReadUInt32();
                        if (tag == 0x3146424Du && !sawMeatBun)
                        {
                            sawMeatBun = true;
                            foreach (StatModifier modifier in result.modifiers) modifier.isMeatBunBuff = reader.ReadBoolean();
                        }
                        else if (tag == 0x31535243u && !sawConsumables)
                        {
                            sawConsumables = true;
                            result.ratKeys = reader.ReadInt32();
                            result.spiceCount = reader.ReadInt32();
                        }
                        else
                        {
                            RequireRecovery(false, "Invalid recovery inventory tail tag.");
                        }
                    }
                    RequireRecovery(stream.Position == stream.Length, "Unexpected recovery inventory suffix.");
                    ValidateRecoveryInventory(result);
                    return result;
                }
            }
            catch (InvalidDataException) { return null; }
            catch (IOException) { return null; }
            catch (ArgumentException) { return null; }
        }

        private static void ValidateRecoveryAssets(RecoveryInventory inventory)
        {
            ValidateRecoveryInventory(inventory);
            foreach (List<RecoveryEquipment> list in new List<RecoveryEquipment>[] {
                inventory.guns, inventory.passives, inventory.actives })
                foreach (RecoveryEquipment item in list)
                {
                    PickupObject source = PickupObjectDatabase.GetById(item.state.pickupId);
                    RequireRecovery(source != null && EquipmentKind(source) == item.state.kind,
                        "A saved equipment asset is unavailable.");
                    if (source is PlayerItem && item.Scalar is int)
                    {
                        int value = (int)item.Scalar;
                        if (source is EstusFlaskItem)
                            RequireRecovery(value >= 0 && value <= ((EstusFlaskItem)source).numDrinksPerFloor, "Invalid flask charges.");
                        else if (source is RatPackItem)
                            RequireRecovery(value >= 0 && value <= ((RatPackItem)source).MaxContainedBullets, "Invalid sack count.");
                        else if (source is FoldingTableItem)
                            RequireRecovery(value >= item.state.uses && value > 0 && value <= ((FoldingTableItem)source).numberOfUses,
                                "Invalid table capacity.");
                    }
                    foreach (int id in item.mergedGuns)
                        RequireRecovery(PickupObjectDatabase.GetById(id) is Gun, "A saved merged gun is unavailable.");
                }
        }

        // F.115/P5-29 (A) 恢复的"创建阶段"：只做纯创建 —— 查 id、Instantiate、写入地面态，
        // 全程不触碰玩家现有的枪/被动/主动件。调用方只有在**全部**件都创建成功之后才清空装备，
        // 所以这里抛出的任何失败（查不到 id、kind 不符、类实例化失败）都发生在"摧毁之前"。
        private PickupObject CreateRecoveryItem(RecoveryEquipment item, PlayerController player)
        {
            PickupObject source = PickupObjectDatabase.GetById(item.state.pickupId);
            RequireRecovery(source != null && EquipmentKind(source) == item.state.kind,
                "A saved equipment asset is unavailable (id=" + item.state.pickupId + ").");
            GameObject clone = UnityEngine.Object.Instantiate(source.gameObject, player.CenterPosition, Quaternion.identity);
            PickupObject pickup = clone != null ? clone.GetComponent<PickupObject>() : null;
            if (pickup == null || EquipmentKind(pickup) != item.state.kind)
            {
                // 单件创建失败也要自己收尾，别把克隆体留在世界里。
                if (clone != null) UnityEngine.Object.Destroy(clone);
                throw new InvalidDataException("A saved equipment asset could not be instantiated (id="
                    + item.state.pickupId + ").");
            }
            try
            {
                ApplyPickupState(pickup, item.state, false);
                PlayerItem active = pickup as PlayerItem;
                if (active != null) active.ForceAsExtant = true;
                return pickup;
            }
            catch
            {
                UnityEngine.Object.Destroy(clone);
                throw;
            }
        }

        private static bool RecoveryItemMounted(PickupObject pickup, PlayerController player)
        {
            if (pickup is PassiveItem) return player.passiveItems.Contains((PassiveItem)pickup);
            if (pickup is PlayerItem) return player.activeItems.Contains((PlayerItem)pickup);
            return false;
        }

        // A partially mounted object is not a completed recovery.
        private bool MountRecoveryItem(PickupObject prepared, RecoveryEquipment item, PlayerController player)
        {
            try
            {
                if (prepared is PassiveItem && item.state.extra.Count != 0)
                {
                    FieldInfo field = ResolveRecoveryPassive((PassiveItem)prepared, player);
                    if (field != null && field.FieldType == typeof(bool) && item.state.extra.Count == 1 && true.Equals(item.state.extra[0]))
                        field.SetValue(prepared, true);
                    else if (field != null && field.FieldType == typeof(int) && item.Scalar is int && (int)item.Scalar > 0)
                        field.SetValue(prepared, item.Scalar);
                }
                prepared.Pickup(player);
                RequireRecovery(RecoveryItemMounted(prepared, player), "The native inventory rejected a saved item.");
                ApplyPickupState(prepared, item.state, true);
                if (prepared is PlatinumBulletsItem && item.state.pickupId == 627 && item.state.extra.Count != 0)
                {
                    PlatinumProgress.SetValue(prepared, item.state.extra[0]);
                    if ((bool)item.state.extra[1]) PlatinumRebuild.Invoke(prepared, null);
                }
                return true;
            }
            catch (Exception error)
            {
                bool mounted = RecoveryItemMounted(prepared, player);
                LogBoth("Recovery: saved " + (item.state.kind == 2 ? "passive" : "active") + " id="
                    + item.state.pickupId + (mounted ? " mounted only partially" : " skipped")
                    + " after a mounting failure: " + error.Message);
                if (!mounted) UnityEngine.Object.Destroy(prepared.gameObject);
                throw new InvalidDataException("A saved item was not fully restored.", error);
            }
        }

        // Native callbacks may have run before an exception; never retry blindly.
        private Gun MountRecoveryGun(RecoveryEquipment item, PlayerController player)
        {
            Gun gun = null;
            try
            {
                Gun source = PickupObjectDatabase.GetById(item.state.pickupId) as Gun;
                RequireRecovery(source != null, "A saved gun is unavailable (id=" + item.state.pickupId + ").");
                gun = player.inventory.AddGunToInventory(source, false);
                RequireRecovery(gun != null, "The native inventory rejected a saved gun.");
                foreach (int id in item.mergedGuns)
                    DuctTapeItem.DuctTapeGuns(PickupObjectDatabase.GetById(id) as Gun, gun);
                bool growth = item.Scalar is float && TransferRecoveryGunGrowth(gun, item, true);
                ApplyPickupState(gun, item.state, true);
                ApplyTransformGunSynergyAmmo(gun, item.state.ammo);
                gun.MidGameDeserialize(growth ? new List<object>() : new List<object>(item.state.extra));
                return gun;
            }
            catch (Exception error)
            {
                bool mounted = gun != null && player.inventory.AllGuns.Contains(gun);
                LogBoth("Recovery: saved gun id=" + item.state.pickupId
                    + (mounted ? " mounted only partially" : " skipped")
                    + " after a mounting failure: " + error.Message);
                throw new InvalidDataException("A saved gun was not fully restored.", error);
            }
        }

        private static void ApplyTransformGunSynergyAmmo(Gun gun, int ammo)
        {
            if (gun == null || gun.InfiniteAmmo || ammo < 0) return;
            TransformGunSynergyProcessor[] processors = gun.GetComponentsInChildren<TransformGunSynergyProcessor>();
            if (processors == null) return;
            for (int i = 0; i < processors.Length; i++)
            {
                if (processors[i] == null) continue;
                processors[i].ShouldResetAmmoAfterTransformation = true;
                processors[i].ResetAmmoCount = ammo;
            }
        }

        private void DeserializeRecoveryItem(PickupObject pickup, RecoveryEquipment item)
        {
            RequireRecovery(pickup != null, "A saved item is missing before deserialization.");
            try { pickup.MidGameDeserialize(new List<object>(item.state.extra)); }
            catch (Exception error)
            {
                LogBoth("Recovery: saved " + (item.state.kind == 2 ? "passive" : "active") + " id="
                    + item.state.pickupId + " failed deserialization: " + error.Message);
                throw new InvalidDataException("A saved item could not be deserialized.", error);
            }
        }

        private void CheckRecoveryInventoryQuarantine(PlayerController player)
        {
            for (int i = recoveryInventoryQuarantine.Count - 1; i >= 0; i--)
                if (recoveryInventoryQuarantine[i] == null) recoveryInventoryQuarantine.RemoveAt(i);
            RequireRecovery(!recoveryInventoryQuarantine.Contains(player) && recoveryInventoryQuarantine.Count < 8,
                "An uncertain native inventory restore requires a fresh player instance.");
        }

        private static IEnumerable<Delegate> ReplacedItemListeners(PlayerController player, Delegate listeners)
        {
            if (listeners == null) yield break;
            foreach (Delegate callback in listeners.GetInvocationList())
            {
                object target = callback.Target;
                if (target is PickupObject && !callback.Method.IsStatic
                    && (player.passiveItems.Exists(item => ReferenceEquals(item, target))
                        || player.activeItems.Exists(item => ReferenceEquals(item, target))))
                    yield return callback;
            }
        }

        private void ApplyRecoveryInventory(PlayerController player, RecoveryInventory inventory,
            GunSoulRecovery gunSoul = null)
        {
            RequireRecovery(!applyingRecovery, "Recovery inventory restore is already active.");
            ValidateRecoveryAssets(inventory);
            // F.115/P5-29 (B) 角色一致性：这是本方法**第一处**可能失败的地方 —— 在创建/销毁
            // 任何装备之前就必须是断线前的角色。不匹配时这里直接中止（装备原样留在身上），
            // 客户端侧的纠正由 SelectRecoveredCharacter 负责（Recovery: 强制回到断线前角色 X）。
            RequireRecovery(player != null && (byte)player.characterIdentity == inventory.character,
                "The saved character must be instantiated before restoring inventory: saved="
                + (PlayableCharacters)inventory.character + " actual="
                + (player != null ? player.characterIdentity.ToString() : "none") + ".");
            CheckRecoveryInventoryQuarantine(player);
            bool oldGrant = applyingPickupGrant, oldState = pickupStateReplay.IsReplaying, oldSpawn = spawningSharedPickup;
            bool oldNative = MidGameSaveData.IsInitializingPlayerData, oldNotify = EncounterTrackable.SuppressNextNotification;
            bool oldRecovery = applyingRecovery;
            Guid inventoryWire = wireSessionId, inventoryRun = runId, inventoryParticipant = participantId;
            uint inventoryEpoch = sessionEpoch;
            byte inventorySlot = mySlot;
            bool inventoryClient = IsClient;
            int inventoryFloor = IsClient ? myFloor : hostFloorCounter;
            PickupObject[] createdPassives = new PickupObject[inventory.passives.Count];
            PickupObject[] createdActives = new PickupObject[inventory.actives.Count];
            bool completed = false;
            // Reserve before native creation. Failure keeps the exact actor fenced,
            // including after a reconnect or floor change; destroyed actors are pruned.
            recoveryInventoryQuarantine.Add(player);
            pickupsLocalState.spawn.Enter();
            pickupStateReplay.BeginReplay();
            pickupGrantAndIdentity.BeginGrant();
            recoveryApplyScope.BeginApply();
            MidGameSaveData.IsInitializingPlayerData = EncounterTrackable.SuppressNextNotification = true;
            suppressEncounterRecordDepth++;
            suppressEncounterNotifyDepth++;
            suppressRecoveryCustomNotifyDepth++;
            try
            {
                RestoreGunSoulRecoveryPlayer(player, gunSoul);
                for (int i = 0; i < inventory.passives.Count; i++)
                    createdPassives[i] = CreateRecoveryItem(inventory.passives[i], player);
                for (int i = 0; i < inventory.actives.Count; i++)
                    createdActives[i] = CreateRecoveryItem(inventory.actives[i], player);
                if (player.CurrentGun != null) player.CurrentGun.CeaseAttack(false);
                player.inventory.DestroyAllGuns();
                foreach (Action<float, bool, HealthHaver> callback in ReplacedItemListeners(player, player.OnAnyEnemyReceivedDamage))
                    player.OnAnyEnemyReceivedDamage -= callback;
                Delegate killListeners = PlayerOnKilledEnemyContextField == null ? null : (Delegate)PlayerOnKilledEnemyContextField.GetValue(player);
                foreach (Action<PlayerController, HealthHaver> callback in ReplacedItemListeners(player, killListeners))
                    player.OnKilledEnemyContext -= callback;
                FieldInfo clearEvent = RecoveryItemField(typeof(PlayerController), "OnRoomClearEvent", typeof(Action<PlayerController>));
                Delegate clearListeners = clearEvent == null ? null : (Delegate)clearEvent.GetValue(player);
                foreach (Action<PlayerController> callback in ReplacedItemListeners(player, clearListeners))
                    player.OnRoomClearEvent -= callback;
                FieldInfo shotEvent = RecoveryItemField(typeof(PlayerController), "PostProcessProjectile", typeof(Action<Projectile, float>));
                Delegate shotListeners = shotEvent == null ? null : (Delegate)shotEvent.GetValue(player);
                foreach (Action<Projectile, float> callback in ReplacedItemListeners(player, shotListeners))
                    player.PostProcessProjectile -= callback;
                foreach (PassiveItem item in player.passiveItems)
                {
                    if (item == null || item.GetType() != typeof(PlatinumBulletsItem) || item.Owner != player) continue;
                    player.PostProcessBeam -= (Action<BeamController>)Delegate.CreateDelegate(
                        typeof(Action<BeamController>), item, "HandlePostProcessBeam");
                    player.PostProcessBeamTick -= (Action<BeamController, SpeculativeRigidbody, float>)Delegate.CreateDelegate(
                        typeof(Action<BeamController, SpeculativeRigidbody, float>), item, "HandlePostProcessBeamTick");
                    player.GunChanged -= (Action<Gun, Gun, bool>)Delegate.CreateDelegate(
                        typeof(Action<Gun, Gun, bool>), item, "HandleGunChanged");
                }
                FieldInfo volleyEvent = RecoveryItemField(typeof(PlayerStats), "AdditionalVolleyModifiers", typeof(Action<ProjectileVolleyData>));
                Delegate volleyListeners = volleyEvent == null ? null : (Delegate)volleyEvent.GetValue(player.stats);
                foreach (Action<ProjectileVolleyData> callback in ReplacedItemListeners(player, volleyListeners))
                    player.stats.AdditionalVolleyModifiers -= callback;
                player.RemoveAllPassiveItems();
                player.RemoveAllActiveItems();
                player.ownerlessStatModifiers = new List<StatModifier>();
                foreach (string field in new[] { "m_turboSpeedModifier", "m_turboRollSpeedModifier", "m_turboEnemyBulletModifier" })
                    typeof(PlayerController).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(player, null);
                foreach (StatModifier modifier in inventory.modifiers)
                    player.ownerlessStatModifiers.Add(new StatModifier {
                        statToBoost = modifier.statToBoost, modifyType = modifier.modifyType, amount = modifier.amount,
                        isMeatBunBuff = modifier.isMeatBunBuff });
                player.CharacterUsesRandomGuns = (inventory.flags & 2) != 0;
                // The native setter binds _EeveeTex immediately, so restore its input first.
                bool temporaryEevee = (inventory.flags & 32) != 0;
                if (temporaryEevee && player.portalEeveeTex == null)
                    player.portalEeveeTex = ResolvePlayerCosmicTexture();
                player.IsTemporaryEeveeForUnlock = temporaryEevee;
                // Challenge mode belongs to the run, never to an individual recovery journal.
                for (int i = 0; i < inventory.passives.Count; i++)
                    if (!MountRecoveryItem(createdPassives[i], inventory.passives[i], player)) createdPassives[i] = null;
                recoveryActiveItems = createdActives;
                for (int i = 0; i < inventory.actives.Count; i++)
                    if (!MountRecoveryItem(createdActives[i], inventory.actives[i], player)) createdActives[i] = null;
                Gun[] restoredGuns = new Gun[inventory.guns.Count];
                for (int i = 0; i < inventory.guns.Count; i++) restoredGuns[i] = MountRecoveryGun(inventory.guns[i], player);
                for (int i = 0; i < inventory.passives.Count; i++)
                    DeserializeRecoveryItem(createdPassives[i], inventory.passives[i]);
                for (int i = 0; i < inventory.actives.Count; i++)
                {
                    PlayerItem active = (PlayerItem)createdActives[i];
                    RecoveryEquipment saved = inventory.actives[i];
                    DeserializeRecoveryItem(active, saved);
                    Type type = active.GetType();
                    if (type == typeof(EstusFlaskItem) && saved.Scalar is int)
                    {
                        EstusFlaskItem flask = (EstusFlaskItem)active;
                        flask.m_remainingDrinksThisFloor = (int)saved.Scalar;
                        flask.sprite.SetSprite(flask.RemainingDrinks > 0 ? flask.HasDrinkSprite : flask.NoDrinkSprite);
                    }
                    else if (type == typeof(RatPackItem) && saved.Scalar is int)
                        ((RatPackItem)active).m_containedBullets = (int)saved.Scalar;
                    else if (type == typeof(FoldingTableItem) && active.UsesNumberOfUsesBeforeCooldown)
                    {
                        // Older snapshots have only the remaining uses. Start caches that value on the clone.
                        int capacity = saved.Scalar is int ? (int)saved.Scalar
                            : ((PlayerItem)PickupObjectDatabase.GetById(active.PickupObjectId)).numberOfUses;
                        if (capacity > active.numberOfUses)
                            active.StartCoroutine(RestoreChargeCapacityAfterStart(active, capacity));
                    }
                }
                RequireRecovery(player.inventory.AllGuns.Count == inventory.guns.Count
                    && player.passiveItems.Count == inventory.passives.Count
                    && player.activeItems.Count == inventory.actives.Count,
                    "The native inventory does not match the saved counts.");
                player.stats.RecalculateStats(player, false, false);
                for (int i = 0; i < inventory.guns.Count; i++)
                {
                    Gun gun = restoredGuns[i];
                    RequireRecovery(gun != null && player.inventory.AllGuns.Contains(gun),
                        "A restored gun left the native inventory.");
                    ApplyPickupState(gun, inventory.guns[i].state, true);
                    ApplyTransformGunSynergyAmmo(gun, inventory.guns[i].state.ammo);
                    gun.HasEverBeenAcquiredByPlayer = (inventory.guns[i].state.flags & 8) != 0;
                }
                if (Instance == null || !Instance.sessionStarted) player.carriedConsumables.KeyBullets = inventory.keys;
                player.carriedConsumables.Currency = inventory.currency;
                player.Blanks = inventory.blanks;
                player.carriedConsumables.ResourcefulRatKeys = inventory.ratKeys;
                player.spiceCount = inventory.spiceCount;
                player.MasteryTokensCollectedThisRun = inventory.mastery;
                player.HasTakenDamageThisRun = (inventory.flags & 4) != 0;
                player.HasFiredNonStartingGun = (inventory.flags & 8) != 0;
                player.healthHaver.ForceSetCurrentHealth(inventory.health);
                player.healthHaver.Armor = inventory.armor;
                int selectedGun = inventory.selectedGun >= 0 && inventory.selectedGun < restoredGuns.Length
                    ? player.inventory.AllGuns.IndexOf(restoredGuns[inventory.selectedGun]) : -1;
                Gun currentGun = player.inventory.GetTargetGunWithChange(0);
                if (selectedGun >= 0 && currentGun != null)
                    player.inventory.ChangeGun(selectedGun - player.inventory.AllGuns.IndexOf(currentGun), true, true);
                if (RecoverySelectedItem != null) RecoverySelectedItem.SetValue(player, Math.Max(0, inventory.selectedItem));
                if (player.IsUsingAlternateCostume != ((inventory.flags & 1) != 0))
                    player.SwapToAlternateCostume();
                if ((inventory.flags & 16) != 0 && player.GetComponent<Bloodthirst>() == null)
                    player.gameObject.AddComponent<Bloodthirst>();
                else if ((inventory.flags & 16) == 0 && player.GetComponent<Bloodthirst>() != null)
                    UnityEngine.Object.Destroy(player.GetComponent<Bloodthirst>());
                RequireRecovery(Instance == this && GameManager.HasInstance
                    && ReferenceEquals(GameManager.Instance.PrimaryPlayer, player)
                    && wireSessionId == inventoryWire && runId == inventoryRun && participantId == inventoryParticipant
                    && sessionEpoch == inventoryEpoch && mySlot == inventorySlot && IsClient == inventoryClient
                    && (IsClient ? myFloor : hostFloorCounter) == inventoryFloor,
                    "Recovery inventory ownership changed during native restoration.");
                RequireRecovery(player.inventory.AllGuns.Count == restoredGuns.Length
                    && player.passiveItems.Count == createdPassives.Length && player.activeItems.Count == createdActives.Length,
                    "The restored inventory changed during native finalization.");
                foreach (Gun restored in restoredGuns)
                    RequireRecovery(restored != null && player.inventory.AllGuns.Contains(restored),
                        "A restored gun was replaced during native finalization.");
                foreach (PickupObject restored in createdPassives)
                    RequireRecovery(RecoveryItemMounted(restored, player),
                        "A restored passive was replaced during native finalization.");
                foreach (PickupObject restored in createdActives)
                    RequireRecovery(RecoveryItemMounted(restored, player),
                        "A restored active was replaced during native finalization.");
                completed = true;
                recoveryInventoryQuarantine.Remove(player);
            }
            finally
            {
                try
                {
                    if (!completed)
                        foreach (PickupObject[] createdItems in new[] { createdPassives, createdActives })
                            foreach (PickupObject created in createdItems)
                                if (created != null && !RecoveryItemMounted(created, player))
                                    try { UnityEngine.Object.Destroy(created.gameObject); }
                                    catch (Exception error) { LogBoth("Recovery clone cleanup failed: " + error.Message); }
                }
                finally
                {
                    recoveryActiveItems = null;
                    if (suppressRecoveryCustomNotifyDepth > 0) suppressRecoveryCustomNotifyDepth--;
                    if (suppressEncounterNotifyDepth > 0) suppressEncounterNotifyDepth--;
                    if (suppressEncounterRecordDepth > 0) suppressEncounterRecordDepth--;
                    recoveryApplyScope.RestoreApply(oldRecovery);
                    pickupGrantAndIdentity.RestoreGrant(oldGrant);
                    pickupStateReplay.RestoreReplay(oldState);
                    pickupsLocalState.spawn.Restore(oldSpawn);
                    MidGameSaveData.IsInitializingPlayerData = oldNative;
                    EncounterTrackable.SuppressNextNotification = oldNotify;
                }
            }
        }

        // Disk versions describe the body that was actually encoded (including a cached upload).
        // Income has no pickup catalog. The other legacy bodies start with a nonempty identity.
        private static ushort RecoveryBodyFormat(byte kind, byte[] bytes, int offset)
        {
            ushort stock = kind == RecoveryKindNpcHost ? NpcHostJournalFormat
                : kind == 2 ? ClientJournalFormat : kind == 1 ? HostCheckpointFormat : RecoveryFormat;
            if ((kind == 1 || kind == 2 || kind == RecoveryKindNpcHost) && bytes.Length - offset >= 16
                && BitConverter.ToUInt64(bytes, offset) == 0 && BitConverter.ToUInt64(bytes, offset + 8) == 0)
                return kind == 1 ? HostCheckpointStableFormatVersion : (ushort)(stock + 1); // CJ21 / NPC3
            return stock;
        }

        private static byte[] PackRecoveryFile(byte kind, byte[] payload)
        {
            RequireRecovery(payload != null && payload.Length <= MaxRecoveryBytes, "Recovery file is too large.");
            byte[] encoded = new byte[44 + payload.Length];
            using (MemoryStream stream = new MemoryStream(encoded))
            using (BinaryWriter writer = new BinaryWriter(stream, Encoding.UTF8))
            using (SHA256 digest = SHA256.Create())
            {
                writer.Write(RecoveryMagic); writer.Write(RecoveryBodyFormat(kind, payload, 0));
                writer.Write(kind); writer.Write((byte)0);
                writer.Write(payload.Length); writer.Write(digest.ComputeHash(payload)); writer.Write(payload);
                return encoded;
            }
        }

        private static byte[] UnpackRecoveryFile(byte kind, byte[] encoded)
        {
            if (encoded == null || encoded.Length < 44 || encoded.Length > MaxRecoveryBytes + 44
                || BitConverter.ToUInt32(encoded, 0) != RecoveryMagic
                || encoded[6] != kind || encoded[7] != 0 || BitConverter.ToInt32(encoded, 8) != encoded.Length - 44)
                return null;
            ushort version = BitConverter.ToUInt16(encoded, 4), expected = RecoveryBodyFormat(kind, encoded, 44);
            if (version != expected
                && !(kind == 1 && expected == HostCheckpointFormatVersion && (version == 16 || version == 17 || version == 19))
                && !(kind == 1 && expected == HostCheckpointStableFormatVersion && (version == 18 || version == 20))
                && !(kind == 2 && version == expected - 2) // CJ18 / CJ19 without the damage cut
                && !(kind == 2 && expected == ClientJournalFormat
                    && (version == 12 || version == 13 || version == 14 || version == 16 || version == 17))) return null;
            byte[] payload = new byte[encoded.Length - 44];
            Array.Copy(encoded, 44, payload, 0, payload.Length);
            using (SHA256 digest = SHA256.Create())
            {
                byte[] actual = digest.ComputeHash(payload);
                for (int i = 0; i < actual.Length; i++) if (actual[i] != encoded[12 + i]) return null;
            }
            return payload;
        }

        private static readonly RecoveryFileWriter recoveryFileWriter = new RecoveryFileWriter(WriteRecoveryFileCore);
        private const float RecoveryPersistSeconds = 3f;
        internal const float ClientRecoveryPersistInterval = RecoveryPersistSeconds;

        private readonly ClientRecoveryProgressCore clientRecoveryProgress = new ClientRecoveryProgressCore();
        private bool clientRecoveryApplied { get { return clientRecoveryProgress.Applied; } }
        private uint clientRecoveryCompletedEpoch { get { return clientRecoveryProgress.CompletedEpoch; } }
        private PlayerController recoveryProtectedPlayer { get { return clientRecoveryProgress.ProtectedPlayer; } }
        private bool recoverySavedPreventDamage { get { return clientRecoveryProgress.SavedPreventDamage; } }
        internal void ForwardPendingRecoveryHandshake(byte[] packet) { ProcessPendingRecoveryHandshake(packet); }

        private static void WriteRecoveryFile(string path, byte kind, byte[] payload)
        {
            recoveryFileWriter.RequireSuccess(recoveryFileWriter.Enqueue(path, kind, payload));
        }

        private static void WriteRecoveryFileCore(string path, byte kind, byte[] payload)
        {
            path = Path.GetFullPath(path);
            string temporary = path + ".tmp";
            byte[] encoded = PackRecoveryFile(kind, payload);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (FileStream stream = new FileStream(temporary, FileMode.Create, FileAccess.Write,
                FileShare.None, 4096, FileOptions.WriteThrough))
            {
                stream.Write(encoded, 0, encoded.Length);
                stream.Flush();
            }
            if (File.Exists(path)) File.Replace(temporary, path, path + ".bak");
            else File.Move(temporary, path);
        }

        private static byte[] ReadRecoveryFile(string path, byte kind)
        {
            ushort version;
            return ReadVersionedRecoveryFile(path, kind, out version);
        }

        private static byte[] ReadVersionedRecoveryFile(string path, byte kind, out ushort version)
        {
            version = 0;
            if (!File.Exists(path)) return null;
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length < 44 || stream.Length > MaxRecoveryBytes + 44) return null;
                byte[] encoded = new byte[(int)stream.Length];
                int read = 0;
                while (read < encoded.Length)
                {
                    int count = stream.Read(encoded, read, encoded.Length - read);
                    if (count == 0) return null;
                    read += count;
                }
                byte[] payload = UnpackRecoveryFile(kind, encoded);
                if (payload != null) version = BitConverter.ToUInt16(encoded, 4);
                return payload;
            }
        }
    }
}
