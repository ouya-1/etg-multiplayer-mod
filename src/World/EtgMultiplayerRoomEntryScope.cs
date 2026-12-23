using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static void RemoteRoomEnteredScopePrefix(RoomHandler __instance,
            PlayerController __0, out object __state)
        {
            __state = null;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            __state = plugin.remoteRoomEntryScope.Enter(__instance, __0, NativeRoomEntered);
        }

        public static Exception RemoteRoomEnteredScopeFinalizer(Exception __exception, object __state)
        {
            RemoteRoomEntryScopeCore.Leave(__state);
            return __exception;
        }

        public static IEnumerable<CodeInstruction> RemoteRoomEnteredPhysicsTranspiler(
            IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            return RemoteRoomEntryScopeCore.RewritePhysics(instructions, generator);
        }
    }

    internal sealed class RemoteRoomEntryScopeCore
    {
        private sealed class RemoteRoomEntryToken
        {
            public RoomHandler room;
            public PlayerController player;
        }

        private sealed class NativeRoomEntryScope
        {
            public RemoteRoomEntryScopeCore owner;
            public NativeRoomEntryScope previous;
            public RoomHandler room;
            public PlayerController player;
            public bool remote;
        }

        private RemoteRoomEntryToken pendingRemoteRoomEntry;
        private NativeRoomEntryScope activeNativeRoomEntry;

        private static void AssertRemoteRoomEntryPrefixFirst(MethodInfo nativeRoomEntered)
        {
            Patches info = Harmony.GetPatchInfo(nativeRoomEntered);
            if (info == null) throw new InvalidOperationException("Remote room entry prefix order unavailable");
            Patch[] prefixes = new Patch[info.Prefixes.Count]; info.Prefixes.CopyTo(prefixes, 0);
            List<MethodInfo> sorted = PatchProcessor.GetSortedPatchMethods(nativeRoomEntered, prefixes);
            MethodInfo expected = typeof(EtgMultiplayerPlugin).GetMethod("RemoteRoomEnteredScopePrefix");
            if (sorted.Count == 0 || sorted[0] != expected)
                throw new InvalidOperationException("Remote room entry has an unsupported earlier prefix");
        }

        internal void InvokeRemoteRoomEntered(RoomHandler room, PlayerController player, MethodInfo nativeRoomEntered,
            NetworkRoomApplyLedgerCore networkRoomLedger, bool physicsReady)
        {
            if (!physicsReady)
                throw new InvalidOperationException("Remote room entry physics isolation unavailable");
            // Priority.First alone is not an ownership guarantee: another prefix
            // can have higher priority or a before constraint and re-enter with
            // identical arguments before our token is claimed. Refuse synthetic
            // entry before invoking any callback; ordinary native entry is intact.
            AssertRemoteRoomEntryPrefixFirst(nativeRoomEntered);
            RemoteRoomEntryToken previous = pendingRemoteRoomEntry;
            pendingRemoteRoomEntry = new RemoteRoomEntryToken { room = room, player = player };
            networkRoomLedger.EnterRemoteEntry();
            try { nativeRoomEntered.Invoke(room, new object[] { player }); }
            finally { pendingRemoteRoomEntry = previous; networkRoomLedger.LeaveRemoteEntry(); }
        }

        // Claim exactly the requested invocation, before any original entry code.
        // A genuine native re-entry (including the same room/player) gets its own
        // non-remote scope. A global depth alone cannot make that distinction.
        internal object Enter(RoomHandler room, PlayerController player, MethodInfo nativeRoomEntered)
        {
            RemoteRoomEntryToken pending = pendingRemoteRoomEntry;
            bool remote = pending != null && Object.ReferenceEquals(pending.room, room)
                && Object.ReferenceEquals(pending.player, player);
            if (remote)
            {
                AssertRemoteRoomEntryPrefixFirst(nativeRoomEntered);
                pendingRemoteRoomEntry = null;
            }
            NativeRoomEntryScope scope = new NativeRoomEntryScope { owner = this,
                previous = activeNativeRoomEntry, room = room, player = player, remote = remote };
            activeNativeRoomEntry = scope;
            return scope;
        }

        internal static void Leave(object state)
        {
            NativeRoomEntryScope scope = state as NativeRoomEntryScope;
            if (scope != null) scope.owner.activeNativeRoomEntry = scope.previous;
        }

        internal bool ShouldSkipPhysics(RoomHandler room, PlayerController player)
        {
            NativeRoomEntryScope scope = activeNativeRoomEntry;
            return scope != null && scope.remote && Object.ReferenceEquals(scope.room, room)
                && Object.ReferenceEquals(scope.player, player);
        }

        internal bool IsSyntheticRemoteRoomEvent(NetworkRoomApplyLedgerCore networkRoomLedger)
        {
            // Boss-trigger forwarding also owns a depth, but a real OnEntered
            // nested inside it must retain its original behavior.
            return activeNativeRoomEntry != null ? activeNativeRoomEntry.remote : networkRoomLedger.InRemoteEntry;
        }

        private static bool RoomEntryMember(object operand, string type, string name)
        {
            MemberInfo member = operand as MemberInfo;
            return member != null && member.DeclaringType != null
                && member.DeclaringType.FullName == type && member.Name == name;
        }
        private static bool RoomEntryCall(CodeInstruction instruction, string type, string name)
        {
            return (instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt)
                && RoomEntryMember(instruction.operand, type, name);
        }

        // Preserve the original body and all ordinary local entry behavior. Only
        // the claimed synthetic invocation branches over the native TileMap/cache
        // selection block; it still executes SetRoomActive and every later native
        // event. No PhysicsEngine methods, map, collider or player fields are patched.
        // Unknown IL shape is a hard failure, never a guessed or partial rewrite.
        internal static IEnumerable<CodeInstruction> RewritePhysics(
            IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            List<CodeInstruction> body = new List<CodeInstruction>();
            foreach (CodeInstruction instruction in instructions) body.Add(new CodeInstruction(instruction));
            int active = -1, end = -1, start = -1, clearCalls = 0, mapStores = 0, overrideReads = 0;
            for (int i = 0; i < body.Count; i++)
            {
                if (RoomEntryCall(body[i], "Dungeonator.RoomHandler", "SetRoomActive"))
                {
                    if (active >= 0) throw new InvalidOperationException("Room entry physics patch: duplicate activation anchor");
                    active = i;
                }
                if (RoomEntryCall(body[i], "GameManager", "get_CurrentLevelOverrideState"))
                {
                    if (end >= 0 || i == 0 || !RoomEntryCall(body[i - 1], "GameManager", "get_Instance"))
                        throw new InvalidOperationException("Room entry physics patch: invalid continuation anchor");
                    end = i - 1;
                }
            }
            if (active < 0 || active + 1 >= body.Count || body[active + 1].opcode != OpCodes.Pop)
                throw new InvalidOperationException("Room entry physics patch: activation anchor missing");
            start = active + 2;
            if (end <= start) throw new InvalidOperationException("Room entry physics patch: continuation anchor missing");
            for (int i = start; i < end; i++)
            {
                if (body[i].blocks.Count != 0)
                    throw new InvalidOperationException("Room entry physics patch: exception region intersects selection block");
                if (RoomEntryCall(body[i], "PhysicsEngine", "ClearAllCachedTiles")) clearCalls++;
                if (body[i].opcode == OpCodes.Stfld && RoomEntryMember(body[i].operand, "PhysicsEngine", "TileMap")) mapStores++;
                if (body[i].opcode == OpCodes.Ldfld && RoomEntryMember(body[i].operand, "Dungeonator.RoomHandler", "OverrideTilemap")) overrideReads++;
                MemberInfo member = body[i].operand as MemberInfo;
                if (member != null)
                {
                    string type = member.DeclaringType == null ? "" : member.DeclaringType.FullName;
                    bool known = type == "PhysicsEngine" && (member.Name == "get_Instance" || member.Name == "TileMap" || member.Name == "ClearAllCachedTiles")
                        || type == "Dungeonator.RoomHandler" && member.Name == "OverrideTilemap"
                        || type == "UnityEngine.Object" && (member.Name == "op_Equality" || member.Name == "op_Inequality")
                        || type == "GameManager" && (member.Name == "get_Instance" || member.Name == "get_Dungeon" || member.Name == "Dungeon")
                        || type == "Dungeonator.Dungeon" && member.Name == "get_MainTilemap";
                    if (!known) throw new InvalidOperationException("Room entry physics patch: unexpected member in selection block " + type + "." + member.Name);
                }
            }
            if (clearCalls != 2 || mapStores != 2 || overrideReads < 3)
                throw new InvalidOperationException("Room entry physics patch: incomplete native selection block");
            // No branch from outside may jump into the middle of the block and
            // bypass the per-invocation gate. Existing internal branch labels stay.
            HashSet<Label> inside = new HashSet<Label>();
            for (int i = start + 1; i < end; i++) foreach (Label label in body[i].labels) inside.Add(label);
            for (int i = 0; i < body.Count; i++)
            {
                if (i >= start && i < end) continue;
                if (body[i].operand is Label && inside.Contains((Label)body[i].operand))
                    throw new InvalidOperationException("Room entry physics patch: external branch into selection block");
                Label[] targets = body[i].operand as Label[];
                if (targets != null) foreach (Label label in targets) if (inside.Contains(label))
                    throw new InvalidOperationException("Room entry physics patch: external switch into selection block");
            }
            Label resume = generator.DefineLabel();
            body[end].labels.Add(resume);
            CodeInstruction first = new CodeInstruction(OpCodes.Ldarg_0);
            first.labels.AddRange(body[start].labels); body[start].labels.Clear();
            body.InsertRange(start, new CodeInstruction[] { first, new CodeInstruction(OpCodes.Ldarg_1),
                new CodeInstruction(OpCodes.Call, typeof(EtgMultiplayerPlugin).GetMethod("ShouldSkipRemoteRoomEntryPhysics")),
                new CodeInstruction(OpCodes.Brtrue, resume) });
            return body;
        }
    }
}
