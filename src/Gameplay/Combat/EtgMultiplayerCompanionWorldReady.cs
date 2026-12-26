using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;

namespace EtgMultiplayer
{
    internal static class CompanionWorldReadyCore
    {
        public struct CompanionWorldReadyInput
        {
            public bool SessionStarted;
            public bool HasGameManager;
            public bool IsLoadingLevel;
            public bool DungeonIsGenerating;
            public bool HasDungeon;
            public bool HasDungeonData;
            public bool HasPhysicsEngine;
            public bool CheckpointRestoreActive;
            public bool ContinuationFloorLoadPending;
        }

        public static bool IsContinuationFloorLoadPending(
            bool isClient,
            bool clientResumeRequired,
            bool clientResumeApplied,
            bool clientLoadingNativeFloor,
            bool clientNativeFloorReady,
            bool hostResumePending,
            bool hostResumePrepared,
            bool hostNativeFloorReady)
        {
            if (isClient)
            {
                return clientResumeRequired && !clientResumeApplied
                    && (clientLoadingNativeFloor || !clientNativeFloorReady);
            }
            return hostResumePending && (!hostResumePrepared || !hostNativeFloorReady);
        }

        public static bool ShouldDeferCompanionSynergyUpdate(CompanionWorldReadyInput input)
        {
            if (!input.SessionStarted) return false;
            return !input.HasGameManager
                || input.IsLoadingLevel
                || input.DungeonIsGenerating
                || !input.HasDungeon
                || !input.HasDungeonData
                || !input.HasPhysicsEngine
                || input.CheckpointRestoreActive
                || input.ContinuationFloorLoadPending;
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private static readonly HashSet<CompanionItem> deferredCompanionItemCreates =
            new HashSet<CompanionItem>();
        private static readonly Dictionary<CompanionItem, PlayerController> deferredCompanionItemFloors =
            new Dictionary<CompanionItem, PlayerController>();
        private static readonly Dictionary<CompanionSynergyProcessor, PlayerController> deferredCompanionSynergyFloors =
            new Dictionary<CompanionSynergyProcessor, PlayerController>();
        private static readonly MethodInfo CompanionItemCreateCompanion =
            AccessTools.Method(typeof(CompanionItem), "CreateCompanion");
        private static readonly MethodInfo CompanionItemHandleNewFloor =
            AccessTools.Method(typeof(CompanionItem), "HandleNewFloor");
        private static readonly MethodInfo CompanionSynergyHandleNewFloor =
            AccessTools.Method(typeof(CompanionSynergyProcessor), "HandleNewFloor");
        private static bool drainingDeferredCompanionWork;

        private void InstallCompanionWorldReadyHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(CompanionSynergyProcessor), "Update"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CompanionSynergyProcessorUpdatePrefix"));
            harmony.Patch(AccessTools.Method(typeof(CompanionItem), "Update"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CompanionItemUpdatePrefix"));
            harmony.Patch(AccessTools.Method(typeof(OrbitalSynergyProcessor), "Update"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "OrbitalSynergyProcessorUpdatePrefix"));
            harmony.Patch(AccessTools.Method(typeof(CompanionItem), "CreateCompanion"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CompanionItemCreateCompanionPrefix"));
            harmony.Patch(AccessTools.Method(typeof(CompanionItem), "HandleNewFloor"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CompanionItemHandleNewFloorPrefix"));
            harmony.Patch(AccessTools.Method(typeof(CompanionSynergyProcessor), "HandleNewFloor"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CompanionSynergyHandleNewFloorPrefix"));
        }

        private static CompanionWorldReadyCore.CompanionWorldReadyInput CaptureCompanionWorldReadyInput(
            EtgMultiplayerPlugin plugin)
        {
            bool hasGm = GameManager.HasInstance && GameManager.Instance != null;
            GameManager gm = hasGm ? GameManager.Instance : null;
            Dungeon dungeon = gm != null ? gm.Dungeon : null;
            bool hasPhysics = PhysicsEngine.HasInstance && PhysicsEngine.Instance != null;
            bool continuationActive = plugin != null && (plugin.IsClient
                ? plugin.clientHostResumeRequired && !plugin.clientHostResumeApplied
                : plugin.hostContinuationPending);
            bool checkpointRestoreActive = plugin != null && plugin.activeCheckpointNativeRestore != null;
            bool nativeFloorReady = continuationActive && !checkpointRestoreActive
                && plugin.currentFloorDescriptor != null
                && NativeFloorReady(plugin.currentFloorDescriptor);
            bool continuationPending = plugin != null
                && CompanionWorldReadyCore.IsContinuationFloorLoadPending(
                    plugin.IsClient,
                    plugin.clientHostResumeRequired,
                    plugin.clientHostResumeApplied,
                    plugin.clientLoadingFloor != null,
                    nativeFloorReady,
                    plugin.hostContinuationPending,
                    plugin.hostContinuationPrepared,
                    nativeFloorReady);
            return new CompanionWorldReadyCore.CompanionWorldReadyInput
            {
                SessionStarted = plugin != null && plugin.sessionStarted,
                HasGameManager = hasGm,
                IsLoadingLevel = gm != null && gm.IsLoadingLevel,
                DungeonIsGenerating = Dungeon.IsGenerating,
                HasDungeon = dungeon != null,
                HasDungeonData = dungeon != null && dungeon.data != null,
                HasPhysicsEngine = hasPhysics,
                CheckpointRestoreActive = checkpointRestoreActive,
                ContinuationFloorLoadPending = continuationPending
            };
        }

        private static bool ShouldDeferCompanionWorldWork(EtgMultiplayerPlugin plugin)
        {
            return CompanionWorldReadyCore.ShouldDeferCompanionSynergyUpdate(
                CaptureCompanionWorldReadyInput(plugin));
        }

        private static void InvokeDeferredCompanionWork(MethodInfo method, object instance,
            PlayerController owner)
        {
            bool previous = drainingDeferredCompanionWork;
            drainingDeferredCompanionWork = true;
            try
            {
                method.Invoke(instance, new object[] { owner });
            }
            finally
            {
                drainingDeferredCompanionWork = previous;
            }
        }

        private static void DrainDeferredCompanionItemWork(CompanionItem item)
        {
            PlayerController owner;
            if (deferredCompanionItemFloors.TryGetValue(item, out owner))
            {
                deferredCompanionItemFloors.Remove(item);
                deferredCompanionItemCreates.Remove(item);
                InvokeDeferredCompanionWork(CompanionItemHandleNewFloor, item, owner);
            }
            else if (deferredCompanionItemCreates.Remove(item))
            {
                InvokeDeferredCompanionWork(CompanionItemCreateCompanion, item, item.Owner);
            }
        }

        private static void DrainDeferredCompanionSynergyWork(CompanionSynergyProcessor processor)
        {
            PlayerController owner;
            if (!deferredCompanionSynergyFloors.TryGetValue(processor, out owner)) return;
            deferredCompanionSynergyFloors.Remove(processor);
            InvokeDeferredCompanionWork(CompanionSynergyHandleNewFloor, processor, owner);
        }

        public static bool CompanionItemCreateCompanionPrefix(CompanionItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (drainingDeferredCompanionWork || plugin == null || !plugin.sessionStarted
                || !ShouldDeferCompanionWorldWork(plugin)) return true;
            deferredCompanionItemCreates.Add(__instance);
            return false;
        }

        public static bool CompanionItemHandleNewFloorPrefix(CompanionItem __instance,
            PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (drainingDeferredCompanionWork || plugin == null || !plugin.sessionStarted
                || !ShouldDeferCompanionWorldWork(plugin)) return true;
            deferredCompanionItemCreates.Remove(__instance);
            deferredCompanionItemFloors[__instance] = __0;
            return false;
        }

        public static bool CompanionSynergyHandleNewFloorPrefix(
            CompanionSynergyProcessor __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (drainingDeferredCompanionWork || plugin == null || !plugin.sessionStarted
                || !ShouldDeferCompanionWorldWork(plugin)) return true;
            deferredCompanionSynergyFloors[__instance] = __0;
            return false;
        }

        // Defer world/physics-dependent companion synergy activation before the floor is ready,
        // without setting m_active prematurely and without swallowing exceptions.
        public static bool CompanionSynergyProcessorUpdatePrefix(CompanionSynergyProcessor __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (ShouldDeferCompanionWorldWork(plugin)) return false;
            DrainDeferredCompanionSynergyWork(__instance);
            return true;
        }

        public static bool CompanionItemUpdatePrefix(CompanionItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (ShouldDeferCompanionWorldWork(plugin)) return false;
            DrainDeferredCompanionItemWork(__instance);
            return true;
        }

        public static bool OrbitalSynergyProcessorUpdatePrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            return !ShouldDeferCompanionWorldWork(plugin);
        }
    }
}
