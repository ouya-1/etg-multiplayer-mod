using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // #6 + #7: Centralized encounter/unlock/notification isolation guard.
        // Depth counters use Harmony Finalizers (with bool __state) or try/finally so exceptions never leak state.
        private static int unlockCheckReadDepth;
        private static int suppressEncounterRecordDepth;
        private static int suppressEncounterNotifyDepth;
        private static int suppressRecoveryCustomNotifyDepth;
        // #7: Synchronous silent depth for pit-sweep auto-collection (merged into DoNotificationGuardPrefix per blueprint).
        internal static int floorSweepSilentDepth;

        private ConfigEntry<bool> cfgCoopMuteNonSynergyPopups;

        private static bool IsShadowContextActive()
        {
            return creatingShadowPlayer || shadowActionDepth > 0 || shadowEffectDepth > 0;
        }

        private static bool ShouldSuppressEncounterRecord()
        {
            if (suppressEncounterRecordDepth > 0 || IsShadowContextActive()) return true;
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && (plugin.applyingRecovery || plugin.spawningSharedPickup);
        }

        private static bool ShouldSuppressEncounterNotify()
        {
            if (suppressEncounterNotifyDepth > 0 || floorSweepSilentDepth > 0 || IsShadowContextActive()) return true;
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && (plugin.applyingRecovery || plugin.spawningSharedPickup);
        }

        private void BindEncounterGuardConfig()
        {
            cfgCoopMuteNonSynergyPopups = Config.Bind("UI", "CoopMuteNonSynergyPopups", false,
                "When true during multiplayer sessions, mute standard non-synergy pickup banners while keeping synergy (purple) notifications and Ammonomicon unlocks intact.");
        }

        private void InstallEncounterGuardHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            MethodInfo unlockPrefix = hooks.GetMethod("UnlockCheckReadPrefix");
            MethodInfo unlockFinalizer = hooks.GetMethod("UnlockCheckReadFinalizer");

            // Patch 1: GameManager.EncounterableUnlockedChecks() enumerator MoveNext
            MethodInfo unlockChecksMethod = AccessTools.Method(typeof(GameManager), "EncounterableUnlockedChecks");
            MethodInfo unlockChecksMoveNext = unlockChecksMethod != null
                ? AccessTools.EnumeratorMoveNext(unlockChecksMethod) : null;
            if (unlockChecksMoveNext != null)
            {
                HarmonyMethod pre = new HarmonyMethod(unlockPrefix);
                pre.priority = Priority.First;
                harmony.Patch(unlockChecksMoveNext, prefix: pre, finalizer: new HarmonyMethod(unlockFinalizer));
            }

            // Patch 2: GameManager.ConstructSetOfKnownUnlocks()
            MethodInfo constructUnlocks = AccessTools.Method(typeof(GameManager), "ConstructSetOfKnownUnlocks");
            if (constructUnlocks != null)
            {
                HarmonyMethod pre = new HarmonyMethod(unlockPrefix);
                pre.priority = Priority.First;
                harmony.Patch(constructUnlocks, prefix: pre, finalizer: new HarmonyMethod(unlockFinalizer));
            }

            // Patch 3: GameManager.GetQueuedTrackables() — isolate reads + filter null entries from uninstalled mods
            MethodInfo getQueued = AccessTools.Method(typeof(GameManager), "GetQueuedTrackables");
            if (getQueued != null)
            {
                HarmonyMethod pre = new HarmonyMethod(unlockPrefix);
                pre.priority = Priority.First;
                harmony.Patch(getQueued,
                    prefix: pre,
                    postfix: new HarmonyMethod(hooks.GetMethod("GetQueuedTrackablesPostfix")),
                    finalizer: new HarmonyMethod(unlockFinalizer));
            }

            // Patch 4 & 5: GameStatsManager.HandleEncounteredObject / HandleEncounteredObjectRaw
            MethodInfo handleEncounterObj = AccessTools.Method(typeof(GameStatsManager), "HandleEncounteredObject",
                new Type[] { typeof(EncounterTrackable) });
            if (handleEncounterObj != null)
                harmony.Patch(handleEncounterObj, prefix: new HarmonyMethod(hooks.GetMethod("SuppressEncounterRecordPrefix")));

            MethodInfo handleEncounterRaw = AccessTools.Method(typeof(GameStatsManager), "HandleEncounteredObjectRaw",
                new Type[] { typeof(string) });
            if (handleEncounterRaw != null)
                harmony.Patch(handleEncounterRaw, prefix: new HarmonyMethod(hooks.GetMethod("SuppressEncounterRecordPrefix")));

            // Patch 6: EncounterTrackable.HandleEncounter — keep body intact, preserve SuppressNextNotification across scope
            MethodInfo handleEncounter = AccessTools.Method(typeof(EncounterTrackable), "HandleEncounter");
            if (handleEncounter != null)
            {
                harmony.Patch(handleEncounter,
                    prefix: new HarmonyMethod(hooks.GetMethod("HandleEncounterStatePrefix")),
                    finalizer: new HarmonyMethod(hooks.GetMethod("HandleEncounterStateFinalizer")));
            }

            // Patch 7: UINotificationController.DoNotification(EncounterTrackable, bool) — shared by #6 and #7
            MethodInfo doNotify = AccessTools.Method(typeof(UINotificationController), "DoNotification",
                new Type[] { typeof(EncounterTrackable), typeof(bool) });
            if (doNotify != null)
                harmony.Patch(doNotify, prefix: new HarmonyMethod(hooks.GetMethod("DoNotificationGuardPrefix")));

            // Patch 8: EncounterTrackable.ForceDoNotification(tk2dBaseSprite)
            MethodInfo forceNotify = AccessTools.Method(typeof(EncounterTrackable), "ForceDoNotification",
                new Type[] { typeof(tk2dBaseSprite) });
            if (forceNotify != null)
                harmony.Patch(forceNotify, prefix: new HarmonyMethod(hooks.GetMethod("ForceDoNotificationGuardPrefix")));

            // Patch 9: UINotificationController.DoCustomNotification(...) — recovery-scoped suppression only
            MethodInfo doCustom = AccessTools.Method(typeof(UINotificationController), "DoCustomNotification",
                new Type[]
                {
                    typeof(string), typeof(string), typeof(tk2dSpriteCollectionData), typeof(int),
                    typeof(UINotificationController.NotificationColor), typeof(bool), typeof(bool)
                });
            if (doCustom != null)
                harmony.Patch(doCustom, prefix: new HarmonyMethod(hooks.GetMethod("RecoveryCustomNotificationGuardPrefix")));
        }

        public static void UnlockCheckReadPrefix(ref bool __state)
        {
            unlockCheckReadDepth++;
            __state = true;
        }

        public static Exception UnlockCheckReadFinalizer(bool __state, Exception __exception)
        {
            if (__state && unlockCheckReadDepth > 0) unlockCheckReadDepth--;
            return __exception;
        }

        public static void GetQueuedTrackablesPostfix(List<EncounterDatabaseEntry> __result)
        {
            if (__result == null) return;
            for (int i = __result.Count - 1; i >= 0; i--)
                if (__result[i] == null) __result.RemoveAt(i);
        }

        public static bool SuppressEncounterRecordPrefix()
        {
            return !ShouldSuppressEncounterRecord();
        }

        public static void HandleEncounterStatePrefix(ref byte __state)
        {
            if (ShouldSuppressEncounterNotify())
            {
                __state = EncounterTrackable.SuppressNextNotification ? (byte)2 : (byte)1;
                EncounterTrackable.SuppressNextNotification = true;
            }
            else
            {
                __state = 0;
            }
        }

        public static Exception HandleEncounterStateFinalizer(byte __state, Exception __exception)
        {
            // Only restore false if we flipped it from false -> true (__state == 1).
            // If it was already true (__state == 2), let vanilla self-consume it instead of leaking true.
            if (__state == 1)
                EncounterTrackable.SuppressNextNotification = false;
            return __exception;
        }

        public static bool DoNotificationGuardPrefix(ref bool __1)
        {
            if (ShouldSuppressEncounterNotify()) return false;
            EtgMultiplayerPlugin plugin = Instance;
            if (!__1 && plugin != null && plugin.sessionStarted
                && plugin.cfgCoopMuteNonSynergyPopups != null && plugin.cfgCoopMuteNonSynergyPopups.Value)
            {
                __1 = true;
            }
            return true;
        }

        public static bool ForceDoNotificationGuardPrefix()
        {
            return !ShouldSuppressEncounterNotify();
        }

        public static bool RecoveryCustomNotificationGuardPrefix()
        {
            return suppressRecoveryCustomNotifyDepth <= 0;
        }
    }
}
