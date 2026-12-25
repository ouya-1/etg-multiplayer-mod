using System;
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
        private void InstallCompanionWorldReadyHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(CompanionSynergyProcessor), "Update"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CompanionSynergyProcessorUpdatePrefix"));
            harmony.Patch(AccessTools.Method(typeof(CompanionItem), "Update"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CompanionItemUpdatePrefix"));
            harmony.Patch(AccessTools.Method(typeof(OrbitalSynergyProcessor), "Update"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "OrbitalSynergyProcessorUpdatePrefix"));
        }

        private static CompanionWorldReadyCore.CompanionWorldReadyInput CaptureCompanionWorldReadyInput(
            EtgMultiplayerPlugin plugin)
        {
            bool hasGm = GameManager.HasInstance && GameManager.Instance != null;
            GameManager gm = hasGm ? GameManager.Instance : null;
            Dungeon dungeon = gm != null ? gm.Dungeon : null;
            bool hasPhysics = PhysicsEngine.HasInstance && PhysicsEngine.Instance != null;
            bool nativeFloorReady = plugin != null && plugin.currentFloorDescriptor != null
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
                CheckpointRestoreActive = plugin != null && plugin.activeCheckpointNativeRestore != null,
                ContinuationFloorLoadPending = continuationPending
            };
        }

        // Defer world/physics-dependent companion synergy activation before the floor is ready,
        // without setting m_active prematurely and without swallowing exceptions.
        public static bool CompanionSynergyProcessorUpdatePrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            return !CompanionWorldReadyCore.ShouldDeferCompanionSynergyUpdate(
                CaptureCompanionWorldReadyInput(plugin));
        }

        public static bool CompanionItemUpdatePrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            return !CompanionWorldReadyCore.ShouldDeferCompanionSynergyUpdate(
                CaptureCompanionWorldReadyInput(plugin));
        }

        public static bool OrbitalSynergyProcessorUpdatePrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            return !CompanionWorldReadyCore.ShouldDeferCompanionSynergyUpdate(
                CaptureCompanionWorldReadyInput(plugin));
        }
    }
}
