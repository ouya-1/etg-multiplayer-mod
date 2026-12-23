using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcRewardSite
        {
            public string name;
            public FieldInfo owner, player;
        }

        private sealed class NpcRewardOrigin
        {
            public EtgMultiplayerPlugin plugin;
            public UnityEngine.Object owner;
            public PlayerController player;
            public PickupObject pickup;
            public DebrisObject debris;
            public string source;
            public long sequence;
            public Guid operation;
            public uint epoch;
            public int floor, generation, requestedId;
        }

        private sealed class NpcSpawnFrame
        {
            public NpcSpawnFrame previous;
            public NpcRewardOrigin origin;
            public bool cloneSeen;
        }

        private delegate DebrisObject NpcSpawnInternal(GameObject item, Vector3 position, Vector2 direction,
            float force, bool invalid, bool poof, bool disablePostprocessing, bool disableHeightBoost);
        private static readonly Dictionary<Type, NpcRewardSite> NpcRewardSites = new Dictionary<Type, NpcRewardSite>();
        private static readonly MethodInfo NpcSpawnItemMethod = AccessTools.Method(typeof(LootEngine), "SpawnItem",
            new Type[] { typeof(GameObject), typeof(Vector3), typeof(Vector2), typeof(float),
                typeof(bool), typeof(bool), typeof(bool) });
        private static readonly MethodInfo NpcSpawnInternalMethod = AccessTools.Method(typeof(LootEngine), "SpawnInternal",
            new Type[] { typeof(GameObject), typeof(Vector3), typeof(Vector2), typeof(float),
                typeof(bool), typeof(bool), typeof(bool), typeof(bool) });
        private static NpcSpawnInternal npcSpawnInternal;
        [ThreadStatic] private static NpcRewardOrigin npcSpawnPending;
        [ThreadStatic] private static NpcSpawnFrame npcSpawnFrame;
        private readonly Dictionary<PickupObject, NpcRewardOrigin> npcRewardOrigins =
            new Dictionary<PickupObject, NpcRewardOrigin>();
        private sealed class RewardOriginTraceState
        {
            public bool npcRewardOriginReady;
            public int npcRewardOriginLogs;
            public long npcRewardOriginSequence;
        }

        private readonly RewardOriginTraceState rewardOriginTrace = new RewardOriginTraceState();
        private int npcRewardOriginGeneration;

        private void InstallNpcRewardOriginHooks(Harmony harmony)
        {
            if (NpcSpawnItemMethod == null || NpcSpawnInternalMethod == null)
                throw new MissingMemberException("LootEngine NPC reward spawn signatures");
            npcSpawnInternal = (NpcSpawnInternal)Delegate.CreateDelegate(typeof(NpcSpawnInternal), NpcSpawnInternalMethod);
            // GunberMuncherController rewards are tagged as personal rewards in EtgMultiplayerNpcPersonalRewards.cs
            // so they never stall at authority=unverified; only WitchCauldronController uses NpcRewardOrigin.
            MethodInfo witch = FindNpcRewardIterator(typeof(WitchCauldronController), "DelayedItemSpawn", false);
            harmony.Patch(NpcSpawnItemMethod,
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcSpawnItemPrefix"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcSpawnItemTranspiler"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcSpawnItemFinalizer"));
            harmony.Patch(witch, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcRewardSiteTranspiler"));
            rewardOriginTrace.npcRewardOriginReady = true;
        }

        private static MethodInfo FindNpcRewardIterator(Type owner, string factory, bool hasPlayer)
        {
            Type found = null;
            foreach (Type nested in owner.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
                if (nested.Name.StartsWith("<" + factory + ">", StringComparison.Ordinal))
                {
                    if (found != null) throw new InvalidOperationException("Ambiguous NPC reward iterator: " + factory);
                    found = nested;
                }
            if (found == null) throw new MissingMemberException(owner.Name, factory + " iterator");
            NpcRewardSite site = new NpcRewardSite { name = owner.Name + "." + factory };
            foreach (FieldInfo field in found.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (field.FieldType == owner)
                {
                    if (site.owner != null) throw new InvalidOperationException("Ambiguous NPC reward owner");
                    site.owner = field;
                }
                if (hasPlayer && field.FieldType == typeof(PlayerController))
                {
                    if (site.player != null) throw new InvalidOperationException("Ambiguous NPC reward player");
                    site.player = field;
                }
            }
            MethodInfo body = AccessTools.Method(found, "MoveNext", Type.EmptyTypes);
            if (site.owner == null || (hasPlayer && site.player == null) || body == null
                || body.IsStatic || body.ReturnType != typeof(bool))
                throw new MissingMemberException("NPC reward iterator fields: " + factory);
            NpcRewardSites[found] = site;
            return body;
        }

        public static IEnumerable<CodeInstruction> NpcRewardSiteTranspiler(IEnumerable<CodeInstruction> original)
        {
            List<CodeInstruction> body = new List<CodeInstruction>();
            int calls = 0;
            foreach (CodeInstruction instruction in original)
            {
                body.Add(new CodeInstruction(instruction));
                if (instruction.opcode == OpCodes.Call && Equals(instruction.operand, NpcSpawnItemMethod)) calls++;
            }
            if (calls != 1) throw new InvalidOperationException("NPC reward requires exactly one native SpawnItem call.");
            for (int i = 0; i < body.Count; i++)
            {
                CodeInstruction call = body[i];
                if (call.opcode != OpCodes.Call || !Equals(call.operand, NpcSpawnItemMethod)) continue;
                CodeInstruction load = new CodeInstruction(OpCodes.Ldarg_0);
                load.labels.AddRange(call.labels);
                call.labels.Clear();
                for (int b = call.blocks.Count - 1; b >= 0; b--)
                    if (call.blocks[b].blockType != ExceptionBlockType.EndExceptionBlock)
                    {
                        load.blocks.Insert(0, call.blocks[b]);
                        call.blocks.RemoveAt(b);
                    }
                call.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "NpcRewardSpawnItem");
                body.Insert(i, load);
                break;
            }
            return body;
        }

        public static IEnumerable<CodeInstruction> NpcSpawnItemTranspiler(IEnumerable<CodeInstruction> original)
        {
            List<CodeInstruction> body = new List<CodeInstruction>();
            int calls = 0;
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                if (copy.opcode == OpCodes.Call && Equals(copy.operand, NpcSpawnInternalMethod))
                {
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "NpcRewardSpawnInternal");
                    calls++;
                }
                body.Add(copy);
            }
            if (calls != 1) throw new InvalidOperationException("NPC reward requires exactly one native SpawnInternal call.");
            return body;
        }

        public static DebrisObject NpcRewardSpawnItem(GameObject item, Vector3 position, Vector2 direction,
            float force, bool invalid, bool poof, bool disableHeightBoost, object routine)
        {
            NpcRewardOrigin previous = npcSpawnPending;
            EtgMultiplayerPlugin plugin = Instance;
            NpcRewardOrigin origin = null;
            if (plugin != null && plugin.rewardOriginTrace.npcRewardOriginReady && plugin.sessionStarted)
                try { origin = plugin.CreateNpcRewardOrigin(item, routine); }
                catch (Exception e) { plugin.ReportNpcInteractionError(e); }
            npcSpawnPending = origin;
            try
            {
                DebrisObject result;
                try { result = LootEngine.SpawnItem(item, position, direction, force, invalid, poof, disableHeightBoost); }
                catch (Exception e)
                {
                    ObserveNpcRewardReturn(origin, null, e);
                    throw;
                }
                ObserveNpcRewardReturn(origin, result, null);
                return result;
            }
            finally { npcSpawnPending = previous; }
        }

        private static void ObserveNpcRewardReturn(NpcRewardOrigin origin, DebrisObject result, Exception failure)
        {
            if (origin == null) return;
            try
            {
                if (origin.plugin.NpcRewardOriginCurrent(origin))
                    origin.plugin.CompleteNpcContributionReward(origin, result, failure);
            }
            catch (Exception e) { origin.plugin.ReportNpcInteractionError(e); }
        }

        public static void NpcSpawnItemPrefix(out object __state)
        {
            __state = null;
            if (npcSpawnPending == null && npcSpawnFrame == null) return;
            NpcSpawnFrame frame = new NpcSpawnFrame { previous = npcSpawnFrame, origin = npcSpawnPending };
            // Consume once BEFORE Instantiate/OnEnable; nested ordinary spawns must not inherit the origin.
            npcSpawnPending = null;
            npcSpawnFrame = frame;
            __state = frame;
        }

        public static Exception NpcSpawnItemFinalizer(object __state, Exception __exception)
        {
            NpcSpawnFrame frame = __state as NpcSpawnFrame;
            if (frame != null && ReferenceEquals(npcSpawnFrame, frame)) npcSpawnFrame = frame.previous;
            return __exception;
        }

        public static DebrisObject NpcRewardSpawnInternal(GameObject item, Vector3 position, Vector2 direction,
            float force, bool invalid, bool poof, bool disablePostprocessing, bool disableHeightBoost)
        {
            NpcSpawnFrame frame = npcSpawnFrame;
            if (frame != null && !frame.cloneSeen)
            {
                frame.cloneSeen = true;
                NpcRewardOrigin origin = frame.origin;
                if (origin != null)
                    try { origin.plugin.ObserveNpcRewardClone(origin, item); }
                    catch (Exception e) { origin.plugin.ReportNpcInteractionError(e); }
            }
            // A typed delegate preserves native exceptions and all eight arguments.
            DebrisObject result = npcSpawnInternal(item, position, direction, force, invalid, poof, disablePostprocessing, disableHeightBoost);
            if (frame != null && frame.origin != null) frame.origin.debris = result;
            return result;
        }

        private NpcRewardOrigin CreateNpcRewardOrigin(GameObject requested, object routine)
        {
            NpcRewardSite site;
            if (routine == null || !NpcRewardSites.TryGetValue(routine.GetType(), out site)
                || !GameManager.HasInstance || GameManager.Instance.IsLoadingLevel) return null;
            UnityEngine.Object owner = site.owner.GetValue(routine) as UnityEngine.Object;
            if (owner == null) return null;
            PickupObject prefab = requested != null ? requested.GetComponent<PickupObject>() : null;
            NpcRewardOrigin origin = new NpcRewardOrigin { plugin = this, owner = owner,
                player = site.player != null ? site.player.GetValue(routine) as PlayerController : null,
                source = site.name, sequence = ++rewardOriginTrace.npcRewardOriginSequence, epoch = sessionEpoch,
                floor = IsClient ? myFloor : hostFloorCounter, generation = npcRewardOriginGeneration,
                requestedId = prefab != null ? prefab.PickupObjectId : -1 };
            BindNpcRewardContribution(origin, routine);
            return origin;
        }

        private bool NpcRewardOriginCurrent(NpcRewardOrigin origin)
        {
            return origin.plugin == this && Instance == this && sessionStarted
                && origin.epoch == sessionEpoch && origin.floor == (IsClient ? myFloor : hostFloorCounter)
                && origin.generation == npcRewardOriginGeneration && GameManager.HasInstance
                && !GameManager.Instance.IsLoadingLevel;
        }

        private void ObserveNpcRewardClone(NpcRewardOrigin origin, GameObject clone)
        {
            if (!NpcRewardOriginCurrent(origin) || clone == null) return;
            PickupObject pickup = clone.GetComponent<PickupObject>();
            if (pickup == null) return;
            List<PickupObject> expired = null;
            foreach (KeyValuePair<PickupObject, NpcRewardOrigin> entry in npcRewardOrigins)
                if (entry.Key == null || !NpcRewardOriginCurrent(entry.Value))
                {
                    if (expired == null) expired = new List<PickupObject>();
                    expired.Add(entry.Key);
                }
            if (expired != null)
                foreach (PickupObject key in expired) npcRewardOrigins.Remove(key);
            if (npcRewardOrigins.Count >= 256)
                throw new InvalidOperationException("NPC reward observation capacity reached; no pickup permission inferred.");
            origin.pickup = pickup;
            npcRewardOrigins[pickup] = origin;
            RecordNpcContributionReward(origin);
        }

        partial void BindNpcRewardContribution(NpcRewardOrigin origin, object routine);
        partial void RecordNpcContributionReward(NpcRewardOrigin origin);
        partial void CompleteNpcContributionReward(NpcRewardOrigin origin, DebrisObject result, Exception failure);
        partial void ResetNpcRewardDelivery();
        partial void ResetNpcMuncherCycles();

        private void TraceNpcRewardOrigin(PickupObject pickup, string stage, DebrisObject debris = null)
        {
            try
            {
                NpcRewardOrigin origin;
                if (pickup == null || !npcRewardOrigins.TryGetValue(pickup, out origin)
                    || !ReferenceEquals(origin.pickup, pickup) || !NpcRewardOriginCurrent(origin)
                    || rewardOriginTrace.npcRewardOriginLogs >= 16) return;
                rewardOriginTrace.npcRewardOriginLogs++;
                LogBoth("NPC reward origin seq=" + origin.sequence + " source=" + origin.source
                    + " owner=" + (origin.owner != null ? origin.owner.GetInstanceID() : 0)
                    + " player=" + (origin.player != null ? origin.player.GetInstanceID() : 0)
                    + " requested=" + origin.requestedId + " actual=" + pickup.PickupObjectId
                    + " object=" + pickup.GetInstanceID() + " epoch=" + origin.epoch + " floor=" + origin.floor
                    + " debris=" + (debris != null ? debris.GetInstanceID() : 0)
                    + " stage=" + stage + " authority=unverified");
            }
            catch (Exception e) { ReportNpcInteractionError(e); }
        }

        private void ResetNpcRewardOrigins()
        {
            ResetNpcRewardDelivery();
            ResetNpcMuncherCycles();
            npcRewardOrigins.Clear();
            npcRewardOriginGeneration++;
            // Do not tear down a native call's thread-local stack during a reentrant session reset.
        }
    }
}
