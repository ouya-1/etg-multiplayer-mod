using System;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // #343: the client exiles locally generated actors inside Object.Instantiate (AIActor.OnEnable),
    // but DungeonPlaceableUtility.InstantiateDungeonPlaceable runs IPlaceConfigurable only after
    // Instantiate returns. WallMimicController.ConfigureOnPlacement derives its hideout cells from
    // transform.position and indexes Dungeon.data without a bounds check, so every client wall mimic
    // aborted Dungeon.Regenerate. Native configuration sees the pre-exile position; the actor itself
    // stays disabled, hidden and exiled.
    public partial class EtgMultiplayerPlugin
    {
        private static long quarantinedPlacements;

        private void InstallNativeEnemyPlacementHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(WallMimicController), "ConfigureOnPlacement"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "QuarantinedPlacementPrefix"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "QuarantinedPlacementFinalizer"));
            harmony.Patch(AccessTools.Method(typeof(RoomHandler), "RegisterEnemy"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "QuarantinedEnemyRegisterPrefix"));
            TryInstallStartupHook("AIActor.OnPlayerEntered", () => harmony.Patch(
                AccessTools.Method(typeof(AIActor), "OnPlayerEntered", new Type[] { typeof(PlayerController) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "QuarantinedEnemyPlayerEnteredPrefix")));
            InstallBossLightHooks(harmony);
            InstallHelicopterSnowHooks(harmony);
        }

        public static bool QuarantinedEnemyRegisterPrefix(RoomHandler __instance, AIActor enemy)
        {
            if (enemy == null) return true;
            // #1999: Some prefabs (e.g. Tutorial_Gun_Turret / Tutorial_Gun_Turret_faster) spawn with
            // gameObject.activeInHierarchy == true but AIActor.enabled == false, so Unity never calls
            // AIActor.OnEnable(). Admit them here on host (for 0x10 sync) and quarantine on client.
            if (!enemy.enabled && enemy.gameObject != null && enemy.gameObject.activeInHierarchy
                && enemy.GetComponent<NativeEnemyQuarantine>() == null)
            {
                EtgMultiplayerPlugin inst = Instance;
                if (inst != null && inst.sessionStarted) inst.OnEnemyEnabled(enemy);
            }
            // The client disables native local spawns in OnEnable, but placement registers them later.
            if (enemy.GetComponent<NativeEnemyQuarantine>() == null) return true;
            __instance.EverHadEnemies = true;
            return false;
        }

        public static bool QuarantinedEnemyPlayerEnteredPrefix(AIActor __instance)
        {
            // Placement subscribes even when RegisterEnemy was suppressed. Do not let the
            // room-entry callback initialize physics or move a quarantined body back into play.
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.IsClient || __instance == null
                || __instance.GetComponent<NativeEnemyQuarantine>() == null;
        }

        private static NativeEnemyQuarantine ExiledPlacementOwner(Component placed)
        {
            if (placed == null) return null;
            for (Transform owner = placed.transform; owner != null; owner = owner.parent)
            {
                NativeEnemyQuarantine quarantine = owner.GetComponent<NativeEnemyQuarantine>();
                if (quarantine != null) return quarantine.ExileOffset == Vector3.zero ? null : quarantine;
            }
            return null;
        }

        public static void QuarantinedPlacementPrefix(WallMimicController __instance, ref NativeEnemyQuarantine __state)
        {
            __state = ExiledPlacementOwner(__instance);
            if (__state != null) __state.transform.position -= __state.ExileOffset;
        }

        public static Exception QuarantinedPlacementFinalizer(Exception __exception, NativeEnemyQuarantine __state)
        {
            if (__state == null) return __exception;
            __state.transform.position += __state.ExileOffset;
            quarantinedPlacements++;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null)
                plugin.LogBoth("QUARANTINE-PLACEMENT WallMimicController count=" + quarantinedPlacements
                    + (__exception == null ? " ok" : " error=" + __exception.GetType().Name));
            return __exception;
        }

        private const byte MsgSpectrePhase = SpectrePhaseFlow.MsgSpectrePhase;

        // CacheCensus relies on the declared SpectreState fields and the direct view map.
        private sealed class SpectreState
        {
            internal readonly System.Collections.Generic.Dictionary<int, SpectrePhaseFlow.SpectrePhaseBroadcast> spectrePhaseLedger =
                new System.Collections.Generic.Dictionary<int, SpectrePhaseFlow.SpectrePhaseBroadcast>();
            internal readonly System.Collections.Generic.Dictionary<int, SpectreTeleportBehavior> spectreBehaviors =
                new System.Collections.Generic.Dictionary<int, SpectreTeleportBehavior>();
            internal float spectrePollTimer;
        }

        private readonly SpectreState spectreState = new SpectreState();
        private readonly System.Collections.Generic.Dictionary<int, SpectrePhaseFlow.ClientSpectreView> clientSpectreViews =
            new System.Collections.Generic.Dictionary<int, SpectrePhaseFlow.ClientSpectreView>();
        private long spectrePhasesReceived, spectreHauntPhasesReceived;

        private struct SpectreHostPort : SpectrePhaseFlow.IHost<EnemyState>
        {
            private readonly EtgMultiplayerPlugin owner;
            internal SpectreHostPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            public AIActor Actor(EnemyState enemy) { return enemy.actor; }
            public void Publish(byte[] packet) { owner.BroadcastWorldPacket(packet); }
        }

        private struct SpectreClientPort : SpectrePhaseFlow.IClient<EnemyState>
        {
            private readonly EtgMultiplayerPlugin owner;
            internal SpectreClientPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            public AIActor Actor(EnemyState enemy) { return enemy.actor; }
            public byte ClipIndex(EnemyState enemy) { return enemy.clipIndex; }
            public byte FrameIndex(EnemyState enemy) { return enemy.frameIndex; }
            public bool Flip(EnemyState enemy) { return enemy.flip; }
            public bool IsEnemyTombstoned(int id) { return owner.IsEnemyTombstoned(id); }
            public bool IsPresented(tk2dBaseSprite sprite) { return owner.enemyChildPresentedSprites.Contains(sprite); }
            public void LogBoth(string message) { owner.LogBoth(message); }
        }

        private void TickSpectrePhase(float dt)
        {
            if (!sessionStarted) return;
            if (hosting)
                SpectrePhaseFlow.TickHost(new SpectreHostPort(this), enemyStates, spectreState.spectrePhaseLedger,
                    spectreState.spectreBehaviors, ref spectreState.spectrePollTimer, dt);
            else if (IsClient)
                SpectrePhaseFlow.TickClient(new SpectreClientPort(this), enemyStates, clientSpectreViews);
        }

        private void HandleSpectrePhase(byte[] data)
        {
            if (IsClient)
                SpectrePhaseFlow.Receive(data, clientSpectreViews, ref spectrePhasesReceived, ref spectreHauntPhasesReceived);
        }

        private void ClearSpectreState()
        {
            SpectrePhaseFlow.Clear(spectreState.spectrePhaseLedger, spectreState.spectreBehaviors, clientSpectreViews);
        }

        private void RemoveSpectreView(int id)
        {
            SpectrePhaseFlow.Remove(id, spectreState.spectrePhaseLedger, spectreState.spectreBehaviors, clientSpectreViews);
        }
    }
}
