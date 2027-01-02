using System;
using System.Collections.Generic;
using System.Net;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using Dungeonator;
using EtgMultiplayerMod;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : IRevivalTraversalHost
    {
        private const byte MsgCoopLife = 0x60;
        private const byte MsgRescuePulse = 0x61;
        // R10.1 (plan 13.2): the record carries the phase machine's own state - a per-slot monotone
        // lifeRevision, the phase, the reason of the last transition, the frozen downing anchor, the
        // episode clock and the presentation profile - so another end presents a downed teammate
        // from the authority's own state instead of inferring it.  The old 36-byte record had no
        // room for any of it; protocol 42 -> 43.
        private const int CoopLifeRecordSize = 60;
        private float RescueDuration
        {
            get { return DifficultyRewardsPolicy.GetRescueDurationSeconds(GetActiveFloorPlayerCount(), GetActiveFloorDifficultyRules()); }
        }
        private const float RescueRadius = 2.5f;
        private const float RescuePulseTimeout = 0.5f;
        // The owner's own end runs the last leg of the machine locally: the commit is the gameplay
        // event, the recovery is the window the presentation and the native controls come back in.
        private const float RecoverySeconds = 0.75f;
        private const string CoopDownInput = "etgm-down";
        private const string CoopResultsInput = "etgm-results";

        // #268 R1（probe run#2，2026-10-21，双端实机）：原生 StartDodgeRoll 在 gun 无
        // dodgeAnimation 时先 ToggleGunRenderers(false,"dodgeroll")，唯一常规清除是
        // AnimationCompleteDelegate 的 dodge 完成回调（并把 m_postDodgeRollGunTimer 置 0.05）；
        // 该回调在本环境从未执行（双端 timer 全程 0、无 postdodgeroll 键），dodgeroll 从第一次
        // 翻滚起永久残留 ⇒ 玩家可见、枪/手 renderer 关闭（A 46.922→297.920s / B 34.854→285.904s）。
        // v1 只清有 ≥300 帧 stranded 证据的 dodgeroll；generic/isVisible 属未知 reason，
        // count==known 时整段跳过，避免误清原生合法窗（postdodgeroll 本 run 0 样本，不纳入）。
        private static readonly string[] CoopStrandedGunHideKeys = { "dodgeroll" };
        private static FieldInfo coopHideGunField;
        private static FieldInfo coopHideHandField;
        private static FieldInfo coopOverrideListField;
        // #413：`CoopResurrectInternal` 复位组里三个没有公开 setter 的字段。
        private static FieldInfo coopDodgeRollStateField;
        private static FieldInfo coopDodgeRollDepthField;
        private static FieldInfo coopLeapInteractablesField;
        private static FieldInfo coopInterruptingPitRespawnField;
        private static bool coopHideFieldMissingLogged;
        private sealed class LifecycleTailState
        {
            internal int coopPitRecoveries;
            internal int coopStrandedHideClears;
            internal float coopStrandedHideLogAt;
            internal bool coopLastDodgeRolling;
            internal int coopDodgeEndRetryUntilFrame = -1;
            internal int coopDodgeEndEdges;
            internal bool coopGunHideGuardErrorLogged;
            internal bool pendingCoopUiRestore;
            internal bool coopLastLocalGhostState;
            internal PlayerController coopLastTrackedUiPlayer;
            // 按状态放行的那一条路走了几次（边沿那条在 `CoopPlayerDeathPrefix` 里）。
            // 分开计数是为了让证据说得出"这一局是靠哪条判据结束的"：进场即全灭那种现场
            // 边沿判据必然为 0，只能是这一条。
            internal long coopWipeStateReleases;
            internal long gameOverRequests, gameOverRequestFailures;
            internal bool settlementVisibleTrace;
        }
        private readonly LifecycleTailState lifecycleTailState = new LifecycleTailState();

        // Alive -> Downed -> Reviving -> (Cancelled | ReviveCommitted) -> Recovering -> Alive.
        // Cancelled is sticky while the player is still down: it means "downed, rescue interrupted",
        // presents exactly like Downed, and carries the reason the channel died.
        private const byte LifePhaseAlive = 0;
        private const byte LifePhaseDowned = 1;
        private const byte LifePhaseReviving = 2;
        private const byte LifePhaseCancelled = 3;
        private const byte LifePhaseReviveCommitted = 4;
        private const byte LifePhaseRecovering = 5;

        private const byte LifeReasonNone = 0;
        private const byte LifeReasonLethal = 1;      // Downed: a lethal native hit
        private const byte LifeReasonProgress = 2;    // Reviving: a rescuer's channel advanced
        private const byte LifeReasonRescuerMoved = 3;
        private const byte LifeReasonRescuerDamaged = 4;
        private const byte LifeReasonRescuerLost = 5; // pulse lost, rescuer downed or out of range
        private const byte LifeReasonCommitted = 6;   // ReviveCommitted: the rescue completed
        private const byte LifeReasonRecovered = 7;   // Alive: the recovery window ended
        private const byte LifeReasonFloorLoad = 8;   // Alive: a floor load carried the player
        private const byte LifeReasonMidRunWait = 9;  // Downed/Revive: host-directed mid-run ghost wait (0 deaths)

        private const byte LifeProfileNone = 0;
        private const byte LifeProfileDowned = 1;      // grey body, hidden gun, downed pose
        private const byte LifeProfileReviving = 2;    // the same, plus the rescue progress bar
        private const byte LifeProfileRecovering = 3;  // body back, controls returning

        private sealed class CoopLife
        {
            public Guid identity;
            public int deaths;
            public int revivedDeaths;
            public int reviveFloor;
            public CoopRevivalKind revival;
            public bool downed;
            public int rescuer = -1;
            public float progress;
            // R10.1: the phase machine's own per-slot state.
            public byte phase = LifePhaseAlive;
            public byte reason = LifeReasonNone;
            public byte profile = LifeProfileNone;
            public uint lifeRevision;
            public Vector2 anchor;
            public int anchorFloor;
            public float ghostSpeed;
            public bool committedPublished;  // the commit went out on the wire at least once
            public float episodeStart;    // unscaled time this downing began (local clock)
            public float episodeTicks;    // seconds since that downing, published as phaseTicks
            public float recoveryStart;
        }

        private sealed class RescueChannel
        {
            public int target;
            public int death;
            public Vector2 anchor;
            public double damageAtStart;
            public float lastPulse;
            public float progress;
        }

        private readonly Dictionary<int, CoopLife> coopLives = new Dictionary<int, CoopLife>();
        private readonly Dictionary<int, RescueChannel> rescueChannels = new Dictionary<int, RescueChannel>();
        private readonly Dictionary<int, uint> rescueSequences = new Dictionary<int, uint>();
        private readonly CoopLifeReplicationCore coopLifeReplication = new CoopLifeReplicationCore();
        private uint receivedCoopLifeRevision;
        private bool hasCoopLifeRevision;
        private uint localRescueSequence { get { return coopLifeReplication.RescueSequence; } }
        private float rescueSendTimer;

        private readonly EtgMultiplayerLocalLifeState localLifeState = new EtgMultiplayerLocalLifeState(LifePhaseAlive);
        private bool localDowned { get { return localLifeState.Downed; } }
        private byte localLifePhase { get { return localLifeState.Phase; } }
        private float localRecoveryStart { get { return localLifeState.RecoveryStart; } }
        private Vector2 localDownAnchor { get { return coopLifeReplication.DownAnchor; } }
        // R10.1: the camera feedback counter is deliberately local: it counts what
        // *this* process applied to its own camera, never what the record asked for.
        private long coopReviveCameraFeedback;
        // 实机反馈（用户 2026-09-20）：ESC 菜单里被救起时的重试计数（有界打点用）。
        private long coopReviveRetries;

        private void TickCoopUiRestore()
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (player != lifecycleTailState.coopLastTrackedUiPlayer)
            {
                lifecycleTailState.coopLastTrackedUiPlayer = player;
                lifecycleTailState.coopLastLocalGhostState = player != null && player.IsGhost;
                lifecycleTailState.pendingCoopUiRestore = false;
                return;
            }
            bool nowGhost = player != null && player.IsGhost;
            if (lifecycleTailState.coopLastLocalGhostState && !nowGhost)
                lifecycleTailState.pendingCoopUiRestore = true;
            lifecycleTailState.coopLastLocalGhostState = nowGhost;
            if (!lifecycleTailState.pendingCoopUiRestore || gm == null || gm.IsLoadingLevel || gm.IsPaused
                || personalPauseActive || GameManager.IsBossIntro)
                return;
            GameUIRoot ui = GameUIRoot.HasInstance ? GameUIRoot.Instance : null;
            if (ui == null || !ui.IsCoreUIVisible()) return;
            lifecycleTailState.pendingCoopUiRestore = false;
            ui.ShowCoreUI("etgm_coop_lifecycle");
        }
        private long coopLifeStaleSlots;
        private readonly CoopProtectionManager coopProtection = new CoopProtectionManager();
        private PlayerController coopProtectedPlayer { get { return coopProtection.Player; } }
        private int coopProtectedPlayerId { get { return coopProtection.PlayerId; } }
        private bool coopSavedPreventDamage { get { return coopProtection.SavedPreventDamage; } }
        private bool coopSavedCollisions { get { return coopProtection.SavedCollisions; } }
        private Color coopSavedColor { get { return coopProtection.SavedColor; } }

        private bool coopInteractionHookInstalled;
        private static readonly MethodInfo NativeCoopFinalizeDeath = AccessTools.Method(typeof(HealthHaver), "FinalizeDeath");

        private void InstallLifecycleHooks(Harmony harmony)
        {
            InstallGhostEquipmentHooks(harmony);
            PatchCoopIterator(harmony, NativeHeroSacrifice, "<HandleDeath_CR>c__IteratorE", "HeroSacrificeTranspiler");
            InstallGunSoulResetHooks(harmony);
            InstallGunSoulRecoveryHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamageDirectional"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostFinalDamageTranspiler"));
            BindingFlags all = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            MethodInfo death = typeof(PlayerController).GetMethod("Die", all, null,
                new Type[] { typeof(Vector2) }, null);
            if (death == null) throw new MissingMethodException("PlayerController.Die(Vector2)");
            harmony.Patch(death, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin)
                .GetMethod("CoopPlayerDeathPrefix")));
            harmony.Patch(AccessTools.Method(typeof(PlayerSpaceshipController), "Die"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CoopPlayerDeathPrefix"));
            harmony.Patch(AccessTools.Method(typeof(HealthHaver), "Die"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostDownSpeedPrefix"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CoopHealthDeathTranspiler"));
            harmony.Patch(typeof(GameManager).GetMethod("DoGameOver", all),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("CoopGameOverPrefix")));
            harmony.Patch(typeof(GameManager).GetMethod("QuickRestart", all),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("CoopQuickRestartPrefix")));
            harmony.Patch(typeof(GameManager).GetMethod("DelayedQuickRestart", all),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("CoopQuickRestartPrefix")));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "HandleCloneItem"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NetworkClonePrefix"));
            PatchCoopIterator(harmony, NativeCloneEffect, "<HandleCloneEffect>c__Iterator6", "NetworkCloneTranspiler");
            MethodInfo victory = AccessTools.Method(typeof(AmmonomiconController), "OpenAmmonomicon",
                new Type[] { typeof(bool), typeof(bool) });
            if (victory == null) throw new MissingMethodException("AmmonomiconController.OpenAmmonomicon(bool,bool)");
            harmony.Patch(victory, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin)
                .GetMethod("CoopVictoryPagePrefix")) { priority = Priority.First });
            MethodInfo bossSanity = AccessTools.Method(typeof(HealthHaver), "BossHealthSanityCheck",
                new Type[] { typeof(float) });
            if (bossSanity == null) throw new MissingMethodException("HealthHaver.BossHealthSanityCheck(float)");
            harmony.Patch(bossSanity, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin)
                .GetMethod("CoopBossHealthSanityPostfix")));
            harmony.Patch(AccessTools.Method(typeof(PlayerStats), "RecalculateStatsInternal"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NumberTwoStatsTranspiler"));
            foreach (string method in new string[] { "DoGhostBlank", "DoConsumableBlank" })
                harmony.Patch(AccessTools.Method(typeof(PlayerController), method),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostBlankPrefix"));
            harmony.Patch(AccessTools.Method(typeof(PlayerItem), "Use"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostActiveItemPrefix"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "UseItem"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostItemActionPrefix"));
            harmony.Patch(AccessTools.Method(typeof(PlayerSpaceshipController), "FireMissileVolley"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostItemActionPrefix"));
            coopInteractionHookInstalled = false;
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "HandlePlayerInput"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostItemInputPrefix"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CoopInteractionInputTranspiler"));
            coopInteractionHookInstalled = true;
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "HandleRoomProcessing"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostRoomProcessingTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(GameActor), "ApplyMovementModifiers"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostMovementPrefix"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "ChangeFlatColorOverride"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostFlatColorPrefix"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "ChangeSpecialShaderFlag"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostSpecialFlagPrefix"));
            harmony.Patch(AccessTools.Method(typeof(GameActor), "ToggleShadowVisiblity"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostShadowPrefix"));
            harmony.Patch(AccessTools.Method(typeof(GameActor), "OnOverrideColorsChanged"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostOverrideColorPrefix"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "GetBaseAnimationName"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostAnimationTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "HandleFlipping"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostAnimationTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "LateUpdate"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostCameraTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(PlayerSpaceshipController), "FireProjectiles"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostShipFirePrefix"));
            PatchCoopIterator(harmony, AccessTools.Method(typeof(PlayerController), "PitRespawn", new[] { typeof(Vector2) }),
                "<PitRespawn>c__Iterator13", "GhostPitRespawnTranspiler");
            LogBoth("Cooperative downing, rescue, victory settlement and native restart hooks applied.");
        }

        private void PatchCoopIterator(Harmony harmony, MethodInfo iterator, string legacyType, string transpiler)
        {
            try
            {
                MethodInfo moveNext = (iterator == null ? null : AccessTools.EnumeratorMoveNext(iterator))
                    ?? AccessTools.Method(AccessTools.Inner(typeof(PlayerController), legacyType), "MoveNext");
                if (moveNext == null) throw new MissingMethodException(legacyType, "MoveNext");
                harmony.Patch(moveNext, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), transpiler));
            }
            catch (Exception error) { LogBoth("Coop iterator hook failed: " + transpiler + " " + error.Message); }
        }

        public static void CoopBossHealthSanityPostfix(HealthHaver __instance, ref bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__result || plugin == null || __instance == null
                || !__instance.IsBoss || __instance.aiActor == null) return;
            Dungeonator.RoomHandler room = __instance.aiActor.GetAbsoluteParentRoom();
            if (plugin.CoopBossHasLivingSurvivor(room)) __result = true;
        }

        private bool CoopBossHasLivingSurvivor(Dungeonator.RoomHandler room)
        {
            EtgMultiplayerPlugin plugin = this;
            if (plugin.IsClient || !plugin.hosting || !plugin.LocalVitalsReady()
                || plugin.settlementPending || plugin.settlementFinalized || !plugin.localDowned
                || !GameManager.Instance.PrimaryPlayer.healthHaver.IsDead || room == null) return false;
            // Native single-player checks cannot see a living LAN teammate after the host goes down.
            foreach (Peer connected in plugin.peers.Values)
            {
                int slot = connected.assignedSlot;
                Peer remote;
                PlayerVitals vitals;
                CoopLife life;
                if (slot <= 0 || slot > MaxPeers || connected.lastRx >= PeerTimeout || connected.recoveryRequired
                    || connected.participantId == Guid.Empty
                    || plugin.ParticipantForSlot(slot) != connected.participantId
                    || !plugin.remotePlayers.TryGetValue(slot, out remote) || remote == null
                    || remote.assignedSlot != slot || remote.participantId != connected.participantId
                    || !plugin.IsRemoteTargetEligible(slot, remote)
                    || !plugin.playerVitals.TryGetValue(slot, out vitals)
                    || !(Time.unscaledTime - vitals.lastPacket >= 0f && Time.unscaledTime - vitals.lastPacket <= 1.5f)
                    || !plugin.coopLives.TryGetValue(slot, out life) || life.identity != connected.participantId
                    || life.downed || LifeIsDown(life.phase) || life.deaths > life.revivedDeaths
                    || plugin.ResolveRemoteRoom(remote) != room) continue;
                return true;
            }
            return false;
        }

        private bool OwnsCoopPlayerDeath(PlayerController player)
        {
            GameManager manager = GameManager.Instance;
            return sessionStarted && manager != null && !manager.IsFoyer
                && player != null && manager.PrimaryPlayer == player
                && player.healthHaver != null && player.specRigidbody != null;
        }

        public static bool CoopHealthDeathContinue(HealthHaver health)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (plugin == null || !plugin.OwnsCoopPlayerDeath(player) || player.healthHaver != health) return true;
            NativeCoopFinalizeDeath.Invoke(health, null);
            return false;
        }

        public static IEnumerable<CodeInstruction> CoopHealthDeathTranspiler(
            IEnumerable<CodeInstruction> original, ILGenerator generator)
        {
            MethodInfo vulnerable = AccessTools.PropertySetter(typeof(HealthHaver), "IsVulnerable");
            foreach (CodeInstruction instruction in original)
            {
                yield return new CodeInstruction(instruction);
                if (!instruction.Calls(vulnerable)) continue;
                Label continuation = generator.DefineLabel();
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Call,
                    AccessTools.Method(typeof(EtgMultiplayerPlugin), "CoopHealthDeathContinue"));
                yield return new CodeInstruction(OpCodes.Brtrue, continuation);
                yield return new CodeInstruction(OpCodes.Ret);
                CodeInstruction resume = new CodeInstruction(OpCodes.Nop);
                resume.labels.Add(continuation);
                yield return resume;
            }
        }

        public static bool CoopPlayerDeathPrefix(PlayerController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.OwnsCoopPlayerDeath(__instance)) return true;
            if (plugin.CoopPastDuelClaimsDeath(__instance)) return false;
            plugin.heroSacrificeFlow.BeginEligibilityCheck();
            foreach (PassiveItem passive in __instance.passiveItems)
            {
                CompanionItem item = passive as CompanionItem;
                if (item == null) continue;
                CompanionController companion = item.ExtantCompanion == null ? null
                    : item.ExtantCompanion.GetComponent<CompanionController>();
                SackKnightController junkan = item.ExtantCompanion == null ? null
                    : item.ExtantCompanion.GetComponent<SackKnightController>();
                if ((companion != null && companion.name.StartsWith("Pig")) || item.DisplayName == "Pig"
                    || (junkan != null && junkan.CurrentForm == SackKnightController.SackKnightPhase.HOLY_KNIGHT))
                    plugin.heroSacrificeFlow.QualifyCompanion();
            }
            int fallingSlot = plugin.IsClient ? plugin.mySlot : 0;
            bool wiped = plugin.LocalVitalsReady() && plugin.CoopTeamWiped(fallingSlot);
            plugin.coopDeathVerdict = "wiped=" + (wiped ? 1 : 0) + " slots=" + plugin.CoopSlotSummary();
            if (wiped)
            {
                plugin.coopWipeReleases++;
                plugin.DownLocalPlayer(__instance);
                plugin.RequestCoopGameOver();
                return false;
            }
            // HealthHaver has already run OnPreDeath and checked extra lives.
            plugin.DownLocalPlayer(__instance);
            plugin.lifecycleTailState.pendingCoopUiRestore = true;
            return false;
        }

        public static bool CoopVictoryPagePrefix(bool isDeath, bool isVictory)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !isDeath || !isVictory) return true;
            if (plugin.IsClient)
            {
                if (plugin.clientVictoryPageOpening) return true;
                if (plugin.guideEndingMoveNextDepth != 0 && plugin.guideEndingReplay != null)
                    plugin.guideEndingReplay.NativeVictoryReached = true;
                if (plugin.convictEndingMoveNextDepth != 0 && plugin.convictEndingReplay != null)
                    plugin.convictEndingReplay.NativeVictoryReached = true;
                return false;
            }
            if (plugin.TryAdvanceToNextQueuedPast()) return false;
            plugin.PublishHostVictoryOutcome();
            plugin.RequestVictorySettlement(2, nativeVictoryPage: false);
            return false;
        }

        public static bool CoopGameOverPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (plugin.CoopPastDuelActive()) return false;
            GameManager gm = GameManager.Instance;
            if (plugin.gameOverRequested) return false;
            if (gm != null && gm.PrimaryPlayer != null && gm.PrimaryPlayer.healthHaver.IsDead)
            {
                plugin.DownLocalPlayer(gm.PrimaryPlayer);
                if (gm.IsPaused) gm.ForceUnpause();
            }
            return false;
        }

        public static bool CoopQuickRestartPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.coordinatedRestart) return true;
            if (!plugin.IsClient)
            {
                plugin.ResetSequentialPastQueue();
                plugin.RestartToFoyer();
            }
            return false;
        }

        private CoopLife GetCoopLife(int slot)
        {
            CoopLife life;
            if (!coopLives.TryGetValue(slot, out life))
            {
                life = new CoopLife();
                coopLives[slot] = life;
            }
            if (!IsClient) life.identity = ParticipantForSlot(slot);
            return life;
        }

        // R10.1: the one writer of every phase transition.  It stamps the per-slot revision, the
        // reason and the presentation profile in the same place, so no caller can move a slot's
        // phase without a revision the receivers can order by, and `downed` can never disagree with
        // the phase it is derived from.
        private static void SetLifePhase(CoopLife life, byte phase, byte reason)
        {
            if (life == null) return;
            life.phase = phase;
            life.reason = reason;
            life.profile = phase == LifePhaseDowned || phase == LifePhaseCancelled ? LifeProfileDowned
                : phase == LifePhaseReviving ? LifeProfileReviving
                : phase == LifePhaseReviveCommitted || phase == LifePhaseRecovering ? LifeProfileRecovering
                : LifeProfileNone;
            life.downed = LifeIsDown(phase);
            life.lifeRevision++;
            if (phase == LifePhaseRecovering) life.recoveryStart = Time.unscaledTime;
            if (phase == LifePhaseAlive) life.episodeStart = 0f;
            if (reason == LifeReasonFloorLoad) life.revival = CoopRevivalKind.Ordinary;
        }

        private static bool LifeIsDown(byte phase)
        {
            return phase == LifePhaseDowned || phase == LifePhaseReviving || phase == LifePhaseCancelled;
        }

        private bool CoopSlotConnected(int slot)
        {
            if (slot == (IsClient ? mySlot : 0))
                return GameManager.Instance != null && GameManager.Instance.PrimaryPlayer != null;
            if (!IsClient)
            {
                foreach (Peer peer in peers.Values)
                    if (peer.assignedSlot == slot && peer.lastRx < PeerTimeout && !peer.recoveryRequired) return true;
                return false;
            }
            Peer remote;
            return remotePlayers.TryGetValue(slot, out remote) && remote.lastRx < PeerTimeout;
        }

        private bool TryCoopPosition(int slot, out Vector2 position)
        {
            position = Vector2.zero;
            if (!CoopSlotConnected(slot)) return false;
            if (slot == (IsClient ? mySlot : 0))
            {
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                if (player.specRigidbody == null) return false;
                position = player.specRigidbody.GetUnitCenter(ColliderType.HitBox);
                return true;
            }
            Peer remote;
            if (!remotePlayers.TryGetValue(slot, out remote) || !remote.hasPos
                || remote.floor != (IsClient ? myFloor : hostFloorCounter)
                || Time.unscaledTime - remote.lastPacketTime > 1.5f) return false;
            position = remote.netPos;
            PlayerVitals vitals;
            if (playerVitals.TryGetValue(slot, out vitals)) position += vitals.hitboxOffset;
            return true;
        }

        private bool IsRecentShopKeyBuyer(int slot, Vector2 requester, BaseShopController shop, Vector2 shelfPosition)
        {
            if (slot <= 0) return false;
            RoomHandler shopRoom = shop == null ? null : (RoomHandler)NpcShopRoom.GetValue(shop);
            if (shopRoom != null && requester.GetAbsoluteRoom() == shopRoom) return true;
            Peer remote;
            if (remotePlayers.TryGetValue(slot, out remote) && remote != null
                && remote.preTeleportFloor == hostFloorCounter
                && Time.unscaledTime - remote.preTeleportAt <= 8f)
            {
                Vector2 previous = remote.preTeleportPos;
                PlayerVitals vitals;
                if (playerVitals.TryGetValue(slot, out vitals)) previous += vitals.hitboxOffset;
                if ((previous - shelfPosition).sqrMagnitude <= 36f
                    || (shopRoom != null && previous.GetAbsoluteRoom() == shopRoom))
                    return true;
            }
            return false;
        }

        private bool TryCoopAnchor(int slot, out Vector2 position)
        {
            position = Vector2.zero;
            CoopLife life;
            if (!CoopSlotConnected(slot) || !coopLives.TryGetValue(slot, out life) || !life.downed
                || life.anchorFloor != (IsClient ? myFloor : hostFloorCounter)) return false;
            if (slot != (IsClient ? mySlot : 0))
            {
                Peer peer;
                if (!remotePlayers.TryGetValue(slot, out peer)
                    || peer.floor != (IsClient ? myFloor : hostFloorCounter)) return false;
            }
            position = life.anchor;
            return true;
        }

        private bool HasLivingRecoveringPeer()
        {
            if (IsClient) return false;
            foreach (Peer peer in peers.Values)
            {
                if (!peer.recoveryRequired || peer.assignedSlot <= 0 || peer.lastRx >= EffectivePeerTimeout(peer))
                    continue;
                CoopLife life;
                if (!coopLives.TryGetValue(peer.assignedSlot, out life) || !life.downed) return true;
            }
            return false;
        }

        // 队伍是不是**全灭**了。判据是"除了正要倒下的这一位，别人都已经倒着"——
        // 也就是**这一位倒下之后**就没人站着。
        //
        // 不能用"所有人都已经倒着"：这个判定发生在 `CoopPlayerDeathPrefix` 里，此刻自己
        // 还没有被标记倒地（`ApplyLocalDowning` 正要执行），拿"包括自己"的条件去判会永远为假
        // ——实测 `20260918-151307-671`：三个客户端都 `down`、主机自己 `alive`，
        // 于是 `wiped=0`，全灭放行这条分支一次都没走到。
        private bool CoopTeamWiped(int fallingSlot)
        {
            if (HasLivingRecoveringPeer()) return false;
            int connected = 0;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (!CoopSlotConnected(slot)) continue;
                connected++;
                if (slot == fallingSlot) continue;   // -1 = 没有例外，所有人都要算
                CoopLife life;
                if (coopLives.TryGetValue(slot, out life) && !life.downed
                    && (life.revival == CoopRevivalKind.Chest || life.revival == CoopRevivalKind.ChestImmediate
                        || life.revival == CoopRevivalKind.Boss)) return false;
                if (!IsCoopDown(slot)) return false;
            }
            return connected > 0;
        }

        private long coopWipeReleases;
        private string coopDeathVerdict = "none";
        // 按状态放行那一刻的四槽位摘要（`CoopSlotSummary` 读的是实时状态，放行之后状态马上会被
        // 改动，留一份当时的样子给证据）。
        private string coopWipeVerdictSnapshot = "none";

        private bool gameOverRequested;
        private sealed class VictorySettlementRequestGateCore
        {
            private bool victorySettlementRequested;

            internal bool Requested { get { return victorySettlementRequested; } }

            internal bool TryRequest(bool settlementStarted = false, bool nativeVictoryPage = false)
            {
                if (victorySettlementRequested || (settlementStarted && !nativeVictoryPage)) return false;
                victorySettlementRequested = true;
                return true;
            }

            internal void ResetForNextSettlement() { victorySettlementRequested = false; }
        }

        private readonly VictorySettlementRequestGateCore victorySettlementGate = new VictorySettlementRequestGateCore();
        private bool victorySettlementRequested { get { return victorySettlementGate.Requested; } }

        partial void OnCustomVictorySettlementCleanup();

        // Start the shared settlement that runs behind the result UI.  All multiplayer
        // victories and defeats now render via our custom brass-plum settlement view.
        private void RequestVictorySettlement(byte reason = 2, bool nativeVictoryPage = false)
        {
            bool clientVictory = IsClient && reason == 2 && !nativeVictoryPage;
            bool settlementStarted = settlementFinalized || (settlementPending && !clientVictory);
            if (!victorySettlementGate.TryRequest(settlementStarted, nativeVictoryPage)) return;
            bool customPage = reason == 3 || !nativeVictoryPage;
            settlementDisplay.SelectResultPage(customPage);
            coopRecoveryInteraction.CloseNetworkPanel();
            deathSummaryOpening.Victory(reason, nativeVictoryPage);
            try
            {
                if (nativeVictoryPage && GameManager.HasInstance && GameManager.Instance.PrimaryPlayer != null)
                    GameManager.Instance.PrimaryPlayer.ClearInputOverride(CoopResultsInput);
                if (customPage)
                {
                    OnCustomVictorySettlementCleanup();
                    CaptureSettlementPortraits();
                    CaptureRuntimeWeaponIcons();
                    FreezeLocalRunControls();
                    GameManager gm = GameManager.Instance;
                    if (gm != null) gm.PauseRaw(true);
                }
                if (settlementStarted) return;
                if (!IsClient) BeginSettlement(reason);
                else
                {
                    settlementDisplay.AwaitHostPacket();
                    LogBoth("Victory page intercepted on client; waiting for host settlement.");
                }
                LogBoth(reason == 3
                    ? "CoopPast duel entered custom multiplayer settlement (reason=3)."
                    : "Normal victory entered custom multiplayer settlement.");
            }
            catch (Exception e)
            {
                LogBoth("Custom victory settlement setup failed: " + e.GetType().Name + " " + e.Message);
            }
        }

        private void OpenClientPastVictoryPage()
        {
            if (!IsClient || victorySettlementRequested) return;
            ClearPastScene();
            ClearBossDeathView();
            RequestVictorySettlement(2, nativeVictoryPage: false);
        }

        private void RequestCoopGameOver()
        {
            if (gameOverRequested) return;
            GameManager gm = GameManager.Instance;
            if (gm == null) return;
            if (IsClient)
            {
                if (!settlementPending && !settlementFinalized) return;
            }
            else
            {
                if (teamCloneSlot != 0 || hostFloorLoading) return;
                if (TryBeginHeroSacrifice()) return;
                if (TryBeginTeamClone()) return;
                if (TryBeginGunSoulReset()) return;
                AbortSequentialPastQueue("team-wipe");
            }
            gameOverRequested = true;
            lifecycleTailState.gameOverRequests++;
            settlementDisplay.SelectResultPage(true);
            coopRecoveryInteraction.CloseNetworkPanel();
            if (personalPauseActive) HandoffPersonalPause();
            deathSummaryOpening.GameOver();
            if (!IsClient) BeginSettlement(1);
            try
            {
                CaptureSettlementPortraits();
                CaptureRuntimeWeaponIcons();
                FreezeLocalRunControls();
                gm.PauseRaw(true);
                UnityEngine.Object.DontDestroyOnLoad(gm.gameObject);
            }
            catch (Exception e)
            {
                lifecycleTailState.gameOverRequestFailures++;
                LogBoth("Multiplayer settlement setup failed: " + e.GetType().Name + " " + e.Message);
            }
            LogBoth("Team wipe entered multiplayer settlement.");
        }

        // 四个槽位各自的"连上了/倒着"状态，一行读完（诊断与证据共用同一份事实）。
        private string CoopSlotSummary()
        {
            System.Text.StringBuilder text = new System.Text.StringBuilder();
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (text.Length > 0) text.Append(',');
                text.Append(slot).Append(':').Append(CoopSlotConnected(slot) ? "up" : "-")
                    .Append(IsCoopDown(slot) ? "down" : "alive");
            }
            return text.ToString();
        }

        private bool IsCoopDown(int slot)
        {
            if (slot == (IsClient ? mySlot : 0) && (localDowned || GameManager.HasInstance
                && GameManager.Instance.PrimaryPlayer != null && GameManager.Instance.PrimaryPlayer.IsGhost)
                && cookieRevivingPlayer == null && heroSacrificePlayer == null
                && bossRevivingPlayer == null) return true;
            CoopLife life;
            if (coopLives.TryGetValue(slot, out life) && (life.deaths > 0 || life.reason == LifeReasonMidRunWait))
                return life.downed;
            PlayerVitals vitals;
            return playerVitals.TryGetValue(slot, out vitals) && (vitals.flags & 1) != 0;
        }

        private void ProtectCoopPlayer(PlayerController player)
        {
            coopProtection.Protect(player, recoveryProtectedPlayer, recoverySavedPreventDamage);
        }

        private void DownLocalPlayer(PlayerController player)
        {
            ApplyLocalDowning(player, true);
        }

        private void ApplyLocalDowning(PlayerController player, bool recordDeath)
        {
            if (localDowned || settlementFinalized || player == null || !player.healthHaver.IsDead) return;
            RecoverCoopPitFall(player);
            if (IsClient) ForceCleanupCheeseWheel(player, null);
            coopLifeReplication.AnchorDownedPlayerAt(player.specRigidbody.GetUnitCenter(ColliderType.HitBox));
            ProtectCoopPlayer(player);
            SetLocalDowned(true);
            if (recordDeath) localVitals.deaths++;
            localVitals.sequence++;
            localRecoveryVitals.RequestImmediateReport();
            if (recordDeath) player.DeathsThisRun++;
            ApplyCoopDowningNative(player, null);
            if (!IsClient)
            {
                localVitals.flags = (byte)(1 | (player.IsFalling ? 2 : 0) | (localHeroEligible ? 8 : 0));
                ObserveCoopVitals(0, localVitals.deaths, true, localDownAnchor, localGhostSpeed);
            }
            SetLocalLifePhase(LifePhaseDowned);
            LogBoth("Player DOWN slot=" + mySlot + " death=" + localVitals.deaths + " phase=Downed"
                + " profile=Downed inventory retained.");
        }

        private static void ValidateCoopNative(Action validate)
        {
            if (validate != null) validate();
        }

        private OverridableBool CoopHideRenderers(PlayerController player, ref FieldInfo cache, string field)
        {
            if (player == null) return null;
            if (cache == null)
            {
                cache = typeof(PlayerController).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic);
                if (cache == null && !coopHideFieldMissingLogged)
                {
                    coopHideFieldMissingLogged = true;
                    LogBoth("coop gun-hide guard disabled: native field not found " + field);
                }
            }
            return cache != null ? cache.GetValue(player) as OverridableBool : null;
        }

        private int CoopOverrideCount(OverridableBool value)
        {
            if (coopOverrideListField == null)
                coopOverrideListField = typeof(OverridableBool).GetField("m_overrides",
                    BindingFlags.Instance | BindingFlags.NonPublic);
            System.Collections.IList list = coopOverrideListField != null
                ? coopOverrideListField.GetValue(value) as System.Collections.IList : null;
            return list != null ? list.Count : -1;
        }

        // 只清一个已知键；gun/hand 同步。返回是否真的清过。
        private bool ClearCoopGunHideKey(PlayerController player, string key)
        {
            OverridableBool hideGun = CoopHideRenderers(player, ref coopHideGunField, "m_hideGunRenderers");
            if (hideGun == null || !hideGun.HasOverride(key)) return false;
            player.ToggleGunRenderers(true, key);
            OverridableBool hideHand = CoopHideRenderers(player, ref coopHideHandField, "m_hideHandRenderers");
            if (hideHand != null && hideHand.HasOverride(key)) player.ToggleHandRenderers(true, key);
            return true;
        }

        // 泄漏守卫：完全空闲 + hideGun 仍为 true + 剩余 override 全部是已知键时，幂等清 dodgeroll。
        // 本进程本地玩家=PrimaryPlayer（与 Lifecycle 其它路径一致）。
        private void TickCoopStrandedGunHide()
        {
            try
            {
                TickCoopStrandedGunHideCore();
            }
            catch (Exception error)
            {
                CoopGunHideGuardError("stranded", error);
            }
        }

        private void CoopGunHideGuardError(string scope, Exception error)
        {
            if (lifecycleTailState.coopGunHideGuardErrorLogged) return;
            lifecycleTailState.coopGunHideGuardErrorLogged = true;
            LogBoth("coop gun-hide guard error scope=" + scope + " " + error.GetType().Name + ": " + error.Message);
        }

        private void TickCoopStrandedGunHideCore()
        {
            if (!GameManager.HasInstance) return;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsFoyer || gm.IsLoadingLevel) return;
            PlayerController player = gm.PrimaryPlayer;
            if (player == null || player.healthHaver == null || player.healthHaver.IsDead) return;
            if (localDowned || settlementPending || settlementFinalized) return;
            if (player.IsFalling) return;
            if (player.IsDodgeRolling || player.CurrentRollState != PlayerController.DodgeRollState.None) return;
            // F1b：不再要求 IsInputOverridden=false / CurrentInputState==AllInput。客户端恢复/接管
            // 窗口可能长期置着输入 override，而 dodgeroll 是明确的过期动画窗 key；守卫已由
            // count==known（未知 reason 整段跳过）和存活/滚动/倒地/结算/foyer/loading 条件保护。
            OverridableBool hideGun = CoopHideRenderers(player, ref coopHideGunField, "m_hideGunRenderers");
            if (hideGun == null || !hideGun.Value) return;
            if (hideGun.HasOverride("postdodgeroll")) return;
            int known = 0;
            for (int i = 0; i < CoopStrandedGunHideKeys.Length; i++)
                if (hideGun.HasOverride(CoopStrandedGunHideKeys[i])) known++;
            if (known == 0 || CoopOverrideCount(hideGun) != known) return;
            bool cleared = false;
            for (int i = 0; i < CoopStrandedGunHideKeys.Length; i++)
                if (ClearCoopGunHideKey(player, CoopStrandedGunHideKeys[i])) cleared = true;
            if (!cleared) return;
            lifecycleTailState.coopStrandedHideClears++;
            if (Time.unscaledTime - lifecycleTailState.coopStrandedHideLogAt >= 5f)
            {
                lifecycleTailState.coopStrandedHideLogAt = Time.unscaledTime;
                LogBoth("coop gun-hide stranded key cleared count=" + lifecycleTailState.coopStrandedHideClears
                    + " frame=" + Time.frameCount);
            }
        }

        // F1b（run#3 发现 client 端从某一 dodge 之后 clear 完全停止）：按 dodge 状态沿主动清键。
        // true->false 沿后的 30 帧内反复清 dodgeroll（跳原生 postdodgeroll 0.05s 合法窗），
        // 不再依赖输入状态；整体 try/catch，异常只记一次、不打断后续 tick。
        private void TickCoopDodgeEndGunHide()
        {
            try
            {
                if (!GameManager.HasInstance) return;
                GameManager gm = GameManager.Instance;
                if (gm == null || gm.IsFoyer || gm.IsLoadingLevel) return;
                PlayerController player = gm.PrimaryPlayer;
                if (player == null || player.healthHaver == null || player.healthHaver.IsDead) return;
                if (localDowned || settlementPending || settlementFinalized) return;
                bool rolling = player.IsDodgeRolling;
                bool edge = lifecycleTailState.coopLastDodgeRolling && !rolling;
                lifecycleTailState.coopLastDodgeRolling = rolling;
                if (edge)
                {
                    lifecycleTailState.coopDodgeEndEdges++;
                    lifecycleTailState.coopDodgeEndRetryUntilFrame = Time.frameCount + 30;
                    if (lifecycleTailState.coopDodgeEndEdges <= 6)
                        LogBoth("coop gun-hide dodge-end edge count=" + lifecycleTailState.coopDodgeEndEdges
                            + " frame=" + Time.frameCount);
                }
                if (rolling || Time.frameCount > lifecycleTailState.coopDodgeEndRetryUntilFrame) return;
                OverridableBool hideGun = CoopHideRenderers(player, ref coopHideGunField, "m_hideGunRenderers");
                if (hideGun == null || !hideGun.Value) return;
                if (hideGun.HasOverride("postdodgeroll")) return;
                if (!hideGun.HasOverride("dodgeroll")) return;
                if (CoopOverrideCount(hideGun) != 1) return;
                if (ClearCoopGunHideKey(player, "dodgeroll"))
                {
                    if (lifecycleTailState.coopDodgeEndEdges <= 6)
                        LogBoth("coop gun-hide dodge-end clear frame=" + Time.frameCount);
                }
            }
            catch (Exception error)
            {
                CoopGunHideGuardError("dodge-end", error);
            }
        }

        private void ApplyCoopDowningNative(PlayerController player, Action validate)
        {
            if (ghostFormPlayer != player)
            {
                ghostFormPlayer = player;
                ghostSavedChargedColor = (Color)GhostChargedColorField.GetValue(player);
                ghostSavedUnchargedColor = (Color)GhostUnchargedColorField.GetValue(player);
                Material material = player.sprite.renderer.material;
                ghostSavedFlatColor = material.GetColor("_FlatColor");
                ghostSavedShaderFlag = material.GetVector("_SpecialFlags").x;
            }
            ghostExplorationAnchor.ApplyDowning(this, player);
            player.ClearInputOverride(CoopDownInput);
            ValidateCoopNative(validate);
            player.ForceStopDodgeRoll();
            ValidateCoopNative(validate);
            if (player.CurrentGun != null) player.CurrentGun.CeaseAttack(false);
            ValidateCoopNative(validate);
            if (player.CurrentSecondaryGun != null) player.CurrentSecondaryGun.CeaseAttack(false);
            ValidateCoopNative(validate);
            player.ToggleGunRenderers(false, CoopDownInput);
            ValidateCoopNative(validate);
            player.ToggleHandRenderers(false, CoopDownInput);
            ValidateCoopNative(validate);
            player.healthHaver.PreventAllDamage = true;
            ValidateCoopNative(validate);
            player.specRigidbody.Velocity = Vector2.zero;
            ValidateCoopNative(validate);
            player.IsGhost = true;
            player.specRigidbody.enabled = true;
            player.specRigidbody.CollideWithTileMap = true;
            player.specRigidbody.CollideWithOthers = true;
            player.specRigidbody.AddCollisionLayerIgnoreOverride(CollisionMask.LayerToMask(CollisionLayer.EnemyHitBox, CollisionLayer.EnemyCollider));
            player.specRigidbody.Reinitialize();
            PhysicsEngine.Instance.RegisterOverlappingGhostCollisionExceptions(player.specRigidbody);
            ValidateCoopNative(validate);
            if (player.knockbackDoer != null) player.knockbackDoer.SetImmobile(false, CoopDownInput);
            player.knockbackComponent = Vector2.zero;
            player.immutableKnockbackComponent = Vector2.zero;
            player.ImpartedVelocity = Vector2.zero;
            ValidateCoopNative(validate);
            GhostChargedColorField.SetValue(player, GhostFormColor);
            GhostUnchargedColorField.SetValue(player, GhostFormColor);
            player.ChangeSpecialShaderFlag(0, 1f);
            player.ChangeFlatColorOverride(GhostFormColor);
            player.ToggleShadowVisiblity(false);
            player.IsVisible = true;
            player.sprite.renderer.enabled = true;
            player.sprite.gameObject.SetLayerRecursively(LayerMask.NameToLayer("FG_Reflection"));
            if (!SpriteOutlineManager.HasOutline(player.sprite))
                SpriteOutlineManager.AddOutlineToSprite(player.sprite, player.outlineColor, 0.1f, 0f,
                    player.characterIdentity == PlayableCharacters.Eevee
                        ? SpriteOutlineManager.OutlineType.EEVEE : SpriteOutlineManager.OutlineType.NORMAL);
            SpriteOutlineManager.ToggleOutlineRenderers(player.sprite, true);
            ValidateCoopNative(validate);
            GhostQueuedAnimationField.SetValue(player, false);
            player.spriteAnimator.Stop();
            player.CurrentInputState = PlayerInputState.AllInput;
            ValidateCoopNative(validate);
        }

        private void ObserveCoopVitals(int slot, int deaths, bool down, Vector2? downAnchor, float ghostSpeed)
        {
            if (IsClient || settlementFinalized || down && !downAnchor.HasValue) return;
            CoopLife life = GetCoopLife(slot);
            if (deaths < life.deaths) return;
            if (deaths > life.deaths)
            {
                life.deaths = deaths;
                life.revival = CoopRevivalKind.Ordinary;
                life.downed = down;
                life.rescuer = -1;
                life.progress = 0f;
                if (!down) life.revivedDeaths = deaths;
                // R10.1: a new death ordinal outranks whatever the previous one left behind - the
                // episode restarts from a fresh anchor and a fresh revision, so an in-flight rescue
                // of the older ordinal cannot ride into the new one (its channel's death no longer
                // matches, which is enforced where the channel is validated).
                if (downAnchor.HasValue) life.anchor = downAnchor.Value;
                life.anchorFloor = hostFloorCounter;
                life.ghostSpeed = ghostSpeed;
                life.episodeStart = Time.unscaledTime;
                SetLifePhase(life, down ? LifePhaseDowned : LifePhaseAlive,
                    down ? LifeReasonLethal : LifeReasonNone);
                if (down) heroSacrificeFlow.RecordDown(slot);
                coopLifeReplication.RequestBroadcast();
            }
            else if (down && deaths > life.revivedDeaths && !life.downed)
            {
                life.downed = true;
                if (downAnchor.HasValue) life.anchor = downAnchor.Value;
                life.anchorFloor = hostFloorCounter;
                life.ghostSpeed = ghostSpeed;
                life.episodeStart = Time.unscaledTime;
                SetLifePhase(life, LifePhaseDowned, LifeReasonLethal);
                heroSacrificeFlow.RecordDown(slot);
                coopLifeReplication.RequestBroadcast();
            }
            else if (!down && life.phase == LifePhaseReviveCommitted && life.committedPublished)
            {
                // The owner's report that it is no longer downed does not close the episode by
                // itself: on a localhost link it can arrive in the same milliseconds as the commit,
                // which would publish Alive without any end ever seeing the recovery window.  The
                // commit and the recovery are therefore each a published phase, and the *next*
                // report closes the episode.
                SetLifePhase(life, LifePhaseRecovering, LifeReasonCommitted);
                coopLifeReplication.RequestBroadcast();
            }
            else if (!down && LifeIsDown(life.phase) && life.reason != LifeReasonMidRunWait)
            {
                // A player that is up again cannot stay in a downed phase: this covers the recovery
                // paths that do not go through a rescue commit (a native revival, a floor load that
                // carried the body).  It cannot steal a rescue's episode, because CommitCoopRevival
                // moves the phase out of the downed set before the owner reports anything.
                SetLifePhase(life, LifePhaseAlive, LifeReasonRecovered);
                coopLifeReplication.RequestBroadcast();
            }
            // The end of the recovery window is *not* driven by another report from the owner: a
            // client's vitals sequence only advances when something changes, so the "no longer
            // downed" report that opened Recovering is the last one there is.  The window is this
            // mod's own duration (the owner runs the same one), so the authority closes it on its
            // own clock - see TickCoopLifecycle.
        }

        private void RelocateDownedAnchorsTo(Vector2 targetPos)
        {
            if (IsClient || !hosting || !sessionStarted || settlementFinalized) return;
            if (!IsFinite(targetPos.x) || !IsFinite(targetPos.y) || targetPos == Vector2.zero) return;
            bool changed = false;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                CoopLife life;
                if (!coopLives.TryGetValue(slot, out life) || !life.downed
                    || life.deaths <= 0 || life.revivedDeaths >= life.deaths
                    || life.reason == LifeReasonMidRunWait) continue;
                if ((life.anchor - targetPos).sqrMagnitude <= 0.01f && life.anchorFloor == hostFloorCounter) continue;
                life.anchor = targetPos;
                life.anchorFloor = hostFloorCounter;
                if (++life.lifeRevision == 0u) life.lifeRevision = 1u;
                if (slot == 0) coopLifeReplication.AnchorDownedPlayerAt(targetPos);
                List<int> staleRescuers = null;
                foreach (KeyValuePair<int, RescueChannel> kv in rescueChannels)
                {
                    if (kv.Value.target != slot) continue;
                    if (staleRescuers == null) staleRescuers = new List<int>();
                    staleRescuers.Add(kv.Key);
                }
                if (staleRescuers != null)
                    for (int i = 0; i < staleRescuers.Count; i++)
                        CancelRescueChannel(staleRescuers[i], LifeReasonRescuerLost);
                changed = true;
            }
            if (changed) coopLifeReplication.RequestBroadcast();
        }

        private readonly RevivalTraversalState revivalTraversal = new RevivalTraversalState();

        private void BeginRevivalTraversalTrace() { revivalTraversal.Begin(); }
        private void ClearRevivalTraversalTrace() { revivalTraversal.Clear(); }
        private void TickRevivalTraversalTrace() { revivalTraversal.Tick(this); }

        bool IRevivalTraversalHost.RevivalTraversalActive { get { return sessionStarted && !localDowned; } }

        void IRevivalTraversalHost.CaptureRevivalTraversal(GameManager gm)
        {
            // Diagnostics must not interrupt recovery, including during scene teardown.
            try
            {
                PlayerController player = gm.PrimaryPlayer;
                RoomHandler room = player != null ? player.CurrentRoom : null;
                System.Text.StringBuilder text = new System.Text.StringBuilder("REVIVE-TRAVERSAL");
                text.Append(" slot=").Append(mySlot).Append(" floor=").Append(myFloor)
                    .Append(" client=").Append(IsClient).Append(" phase=").Append(localLifePhase)
                    .Append(" paused=").Append(gm.IsPaused);
                if (player == null || room == null)
                {
                    LogBoth(text.Append(" missingPlayerOrRoom=true").ToString());
                    return;
                }
                NetworkRoom state;
                bool known = networkRooms.TryGetValue(NetworkRoomKey(room.area.basePosition), out state);
                text.Append(" room=").Append(room.GetRoomName()).Append(" origin=").Append(room.area.basePosition)
                    .Append(" position=").Append(player.transform.position)
                    .Append(" ghost=").Append(player.IsGhost)
                    .Append(" dead=").Append(player.healthHaver == null || player.healthHaver.IsDead)
                    .Append(" input=").Append(player.CurrentInputState)
                    // #413：坑致死复活后「有血不能动」的判据是 `m_isFalling` 没清（`PlayerController.cs:1623`
                    // 的 `if (m_isFalling) return;`）。这三项让下次复现能直接读出来，不必再靠代码路径推断。
                    .Append(" falling=").Append(player.IsFalling)
                    .Append(" collideTileMap=").Append(player.specRigidbody != null
                        ? player.specRigidbody.CollideWithTileMap : false)
                    .Append(" rollState=").Append(player.CurrentRollState)
                    .Append(" roomSealed=").Append(room.IsSealed)
                    .Append(" nativeUnseal=").Append(room.UnsealConditionsMet())
                    .Append(" localEnemies=").Append(room.GetActiveEnemiesCount(RoomHandler.ActiveEnemyType.RoomClear))
                    .Append(" netKnown=").Append(known)
                    .Append(" netFlags=").Append(known ? (int)state.flags : -1)
                    .Append(" netEnemies=").Append(known ? (int)state.enemies : -1)
                    .Append(" assemblyHeld=").Append(BossAssemblyHolding(room));
                if (room.connectedDoors != null)
                {
                    text.Append(" doorCount=").Append(room.connectedDoors.Count);
                    for (int i = 0; i < room.connectedDoors.Count && i < 16; i++)
                    {
                        DungeonDoorController door = room.connectedDoors[i];
                        if (door == null) continue;
                        text.Append(" door[").Append(i).Append("]=").Append(door.transform.position)
                            .Append(",mode:").Append(door.Mode).Append(",sealed:").Append(door.IsSealed)
                            .Append(",locked:").Append(door.isLocked)
                            .Append(",keepBoss:").Append(door.KeepBossDoorSealed)
                            .Append(",subDoor:").Append(door.subsidiaryDoor != null && door.subsidiaryDoor.IsSealed)
                            .Append(",subBlocker:").Append(door.subsidiaryBlocker != null && door.subsidiaryBlocker.isSealed);
                        foreach (BossAssembly gate in bossAssemblies.Values)
                            if (gate.door == door)
                                text.Append(",assemblyPhase:").Append(gate.phase)
                                    .Append(",clientProximityHeld:").Append(IsClient && ClientBossDoorProximityHeld(gate));
                    }
                }
                LogBoth(text.ToString());
            }
            catch (Exception error)
            {
                LogBoth("REVIVE-TRAVERSAL unavailable: " + error.Message);
            }
        }

        private void RestoreCoopPlayer(bool heal, bool fieldRescue = false)
        {
            ClearBossRevival();
            ClearChestRevival();
            heroSacrificeFlow.RevokeEligibility();
            if (heroSacrificeRoutine != null)
            {
                System.Collections.IEnumerator revival = heroSacrificeRoutine;
                StopCoroutine(revival);
                ((IDisposable)revival).Dispose();
            }
            localRecoveryVitals.ClearGunSoulWait();
            ClearCookieRevival();
            PlayerController player = coopProtectedPlayer;
            // 实机反馈（用户 2026-09-20）：倒地时按 ESC 开菜单，再被队友救起 ⇒ 进度条走完却**不复活**、
            // 而且以后再也救不起来。根因是这里一旦 `coopProtectedPlayer` 丢了引用（菜单/场景切换都可能丢），
            // 整个恢复块被跳过、但末尾照样把 `localDowned` 置 false ⇒ 调制解调器以为人活了，
            // 原生却仍是倒地态，且 `revivedDeaths` 已提交 ⇒ 之后再也无法救。
            if (player == null && GameManager.HasInstance) player = GameManager.Instance.PrimaryPlayer;
            if (player != null)
            {
                // A replacement PrimaryPlayer must not inherit another object's snapshot.
                bool ownsSnapshot = player.GetInstanceID() == coopProtectedPlayerId;
                RestoreCoopPlayerNative(player, heal, ownsSnapshot, coopSavedPreventDamage,
                    coopSavedCollisions, coopSavedColor, null, fieldRescue);
            }
            if (player == null) return;   // 没有任何可恢复的对象 ⇒ 保持"仍倒地"，让上层重试而不是假装成功
            coopProtection.ClearIdentity();
            SetLocalDowned(false);
            teamCloneWaitSlot.ClearLocalWait();
            ReleaseGhostCorpse(IsClient ? mySlot : 0);
            localVitals.sequence++;
            localRecoveryVitals.RequestImmediateReport();
        }

        private void RestoreCoopPlayerNative(PlayerController player, bool heal, bool ownsSnapshot,
            bool savedPreventDamage, bool savedCollisions, Color savedColor, Action validate, bool fieldRescue = false)
        {
            bool wasRevivingOrGhost = player.IsGhost || player.IsCurrentlyCoopReviving || heal;
            ClearGhostShots(IsClient ? mySlot : 0);
            ClearGhostExploration(player);
            if (player.IsGhost)
            {
                player.IsGhost = false;
                player.specRigidbody.RemoveCollisionLayerIgnoreOverride(CollisionMask.LayerToMask(CollisionLayer.EnemyHitBox, CollisionLayer.EnemyCollider));
                if (ghostFormPlayer == player)
                {
                    GhostChargedColorField.SetValue(player, ghostSavedChargedColor);
                    GhostUnchargedColorField.SetValue(player, ghostSavedUnchargedColor);
                    player.ChangeSpecialShaderFlag(0, player.FlatColorOverridden ? ghostSavedShaderFlag : 0f);
                    player.ChangeFlatColorOverride(player.FlatColorOverridden ? ghostSavedFlatColor : player.baseFlatColorOverride);
                }
                else
                {
                    player.ChangeSpecialShaderFlag(0, 0f);
                    player.ChangeFlatColorOverride(player.baseFlatColorOverride);
                }
                player.OnOverrideColorsChanged();
                player.ToggleHandRenderers(true, "ghostliness");
                player.ToggleShadowVisiblity(true);
                player.CurrentInputState = PlayerInputState.AllInput;
                ValidateCoopNative(validate);
            }
            if (wasRevivingOrGhost)
            {
                player.ClearInputOverride("revivepause");
                player.IsCurrentlyCoopReviving = false;
                player.CurrentInputState = PlayerInputState.AllInput;
                FieldInfo queuedAnim = AccessTools.Field(typeof(PlayerController), "m_handlingQueuedAnimation");
                if (queuedAnim != null) queuedAnim.SetValue(player, false);
                player.ClearDeadFlags();
            }
            if (player.healthHaver != null) player.healthHaver.IsVulnerable = true;
            ghostFormPlayer = null;
            coopLifeReplication.ClearDownAnchor();
            localRecoveryVitals.ClearGhostSpeed();
            if (heal)
            {
                HealthHaver health = player.healthHaver;
                bool armorOnly = player.ForceZeroHealthState || health.GetMaxHealth() <= 0f;
                if (fieldRescue)
                {
                    float targetHealth, targetArmor;
                    DifficultyRewardsPolicy.GetRescueRecoveryVitals(GetActiveFloorDifficultyRules(),
                        armorOnly || player.characterIdentity == PlayableCharacters.Robot, out targetHealth, out targetArmor);
                    if (targetHealth > 0f) health.ForceSetCurrentHealth(Mathf.Min(targetHealth, health.GetMaxHealth()));
                    health.Armor = targetArmor;
                }
                else if (armorOnly) health.Armor = Mathf.Max(2f, health.Armor);
                else health.ForceSetCurrentHealth(Mathf.Min(1f, health.GetMaxHealth()));
                ValidateCoopNative(validate);
                health.IsVulnerable = true;
                ValidateCoopNative(validate);
            }
            if (ownsSnapshot) player.healthHaver.PreventAllDamage = savedPreventDamage || recoveryProtectedPlayer == player;
            ValidateCoopNative(validate);
            player.ClearInputOverride(CoopDownInput);
            ValidateCoopNative(validate);
            player.ClearInputOverride(CoopResultsInput);
            ValidateCoopNative(validate);
            // Native lethal damage sets NoInput before the downing prefix runs.
            if (heal) player.CurrentInputState = PlayerInputState.AllInput;
            ValidateCoopNative(validate);
            player.ToggleGunRenderers(true, CoopDownInput);
            ValidateCoopNative(validate);
            player.ToggleHandRenderers(true, CoopDownInput);
            ValidateCoopNative(validate);
            // 用户 2026-10-19 实机："开枪后自己视角的手持武器消失"。原生死亡路径
            // `PlayerController.HandleCoopDeath` 调 `ToggleGunRenderers(false, "")`，走的是
            // `OverridableBool` 的 **generic** 键；上面的 `CoopDownInput` 恢复只会删掉自己那个键，
            // generic 仍留着 ⇒ `m_hideGunRenderers.Value` 继续为 true，复活后枪/手一直不画。
            // 这里只清 generic（不动 bullet veil / katana / demon face 等其他 reason）。
            player.ToggleGunRenderers(true, "generic");
            ValidateCoopNative(validate);
            player.ToggleHandRenderers(true, "generic");
            ValidateCoopNative(validate);
            player.ToggleGunRenderers(true, "pitfall");
            ValidateCoopNative(validate);
            player.ToggleHandRenderers(true, "pitfall");
            ValidateCoopNative(validate);
            // #268 R1：翻滚被伤害/倒地打断时原生 ForceStopDodgeRoll 只清 dodge 状态、不恢复
            // renderer，dodgeroll 键会跨过倒地保留；与 generic 一样在恢复路径幂等清除。
            ClearCoopGunHideKey(player, "dodgeroll");
            ValidateCoopNative(validate);
            if (ownsSnapshot) player.specRigidbody.CollideWithOthers = savedCollisions;
            ValidateCoopNative(validate);
            player.specRigidbody.Velocity = Vector2.zero;
            ValidateCoopNative(validate);
            player.specRigidbody.Reinitialize();
            OnTeleportedPlayerReinitialized(player.specRigidbody);
            ValidateCoopNative(validate);
            if (player.knockbackDoer != null) player.knockbackDoer.SetImmobile(false, CoopDownInput);
            ValidateCoopNative(validate);
            if (ownsSnapshot && player.sprite != null) player.sprite.color = savedColor;
            ValidateCoopNative(validate);
            if (player.spriteAnimator != null) player.spriteAnimator.Stop();
            ValidateCoopNative(validate);
            // #413：坑致死复活的两段复位（见下面两个方法）。
            if (heal) RestoreCoopStatusLayer(player);
            RecoverCoopPitFall(player);
            ValidateCoopNative(validate);
            if (heal) player.healthHaver.TriggerInvulnerabilityPeriod(2f);
            ValidateCoopNative(validate);
        }

        // #413 A3：坑致死时 `PitRespawn` 在单机分支（`PlayerController.cs:6130`，判 `IsDead` 就
        // `yield break`）提前退出，把「清 `m_isFalling`、传回安全格、恢复碰撞、恢复输入」整段跳过
        // （`:6193/:6197/:6225-6226/:6246`）。本 mod 把致死改成本地倒地，那一刻 `IsDead` 为真
        // ⇒ 这条分支必定成立 ⇒ 坠落在 UPDATE 的 `if (m_isFalling) return;`（`:1623`）里永久冻结：
        // 复活后血量有、输入字段是 `AllInput`，但人动不了。
        // 复位顺序照 `CoopResurrectInternal`（`:2526-2528`、`:2566-2571`）：**先选址传送再清标志**，
        // 反了会让 `HandlePitChecks` 下一帧原地再 `Fall()` 一次。
        private void RecoverCoopPitFall(PlayerController player)
        {
            if (player == null || !player.IsFalling) return;
            Dungeonator.RoomHandler room = player.CurrentRoom;
            Vector3 at = player.transform.position;
            // 与 `PitRespawn` 同一条选格路径（`:6172-6191`）：优先队友脚下，其次 2x3 地板格。
            PlayerController teammate = null;
            try
            {
                if (GameManager.HasInstance
                    && GameManager.Instance.CurrentGameType == GameManager.GameType.COOP_2_PLAYER)
                    teammate = GameManager.Instance.GetOtherPlayer(player);
            }
            catch (Exception) { }
            if (teammate != null && teammate.healthHaver != null && teammate.healthHaver.IsAlive
                && teammate.CurrentRoom == room)
                at = teammate.transform.position;
            else if (room != null)
            {
                IntVector2? cell = room.GetNearestAvailableCell(at, new IntVector2(2, 3),
                    Dungeonator.CellTypes.FLOOR);
                if (cell.HasValue) at = cell.Value.ToVector2() + new Vector2(0f, 1f);
                else at = room.GetBestRewardLocation(IntVector2.One).ToVector2();
            }
            player.transform.position = new Vector3(at.x, at.y, player.transform.position.z);
            player.RecoverFromFall();
            player.specRigidbody.CollideWithTileMap = true;
            player.specRigidbody.CollideWithOthers = true;
            // `ClearDodgeRollState` 与 `m_interruptingPitRespawn` 都不是公开成员，
            // 复位的正是 `CoopResurrectInternal:2566-2569` 那一组。
            if (coopDodgeRollStateField == null)
            {
                coopDodgeRollStateField = typeof(PlayerController).GetField("m_dodgeRollState",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                coopDodgeRollDepthField = typeof(PlayerController).GetField("m_currentDodgeRollDepth",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                coopLeapInteractablesField = typeof(PlayerController).GetField("m_leapInteractables",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                coopInterruptingPitRespawnField = typeof(PlayerController).GetField("m_interruptingPitRespawn",
                    BindingFlags.Instance | BindingFlags.NonPublic);
            }
            if (coopDodgeRollStateField != null)
                coopDodgeRollStateField.SetValue(player, System.Enum.ToObject(coopDodgeRollStateField.FieldType, 0));
            if (coopDodgeRollDepthField != null) coopDodgeRollDepthField.SetValue(player, 0);
            System.Collections.IList leaps = coopLeapInteractablesField != null
                ? coopLeapInteractablesField.GetValue(player) as System.Collections.IList : null;
            if (leaps != null) leaps.Clear();
            player.previousMineCart = null;
            if (coopInterruptingPitRespawnField != null)
                coopInterruptingPitRespawnField.SetValue(player, false);
            player.specRigidbody.Velocity = Vector2.zero;
            player.specRigidbody.Reinitialize();
            OnTeleportedPlayerReinitialized(player.specRigidbody);
            lifecycleTailState.coopPitRecoveries++;
        }

        // #413 B1：复活时清状态层。原生把这套挂在 `ResetToFactorySettings`/`CoopResurrectInternal` 上，
        // 本 mod 的倒地两条链都没走，所以火烧/中毒/诅咒罐/吸血会带着复活继续结算。
        // 只清**状态**：Curse 属性、被动道具与枪械带来的永久属性、`ownerlessStatModifiers` 整表都不动
        // （票面已定界：整表清会静默丢掉道具加成）。
        private void RestoreCoopStatusLayer(PlayerController player)
        {
            if (player == null) return;
            player.IsOnFire = false;
            player.CurrentFireMeterValue = 0f;
            player.CurrentPoisonMeterValue = 0f;
            player.CurrentCurseMeterValue = 0f;
            player.CurrentDrainMeterValue = 0f;
            player.CurrentStoneGunTimer = 0f;
            player.FreezeAmount = 0f;
            player.IsFrozen = false;
            player.IsEthereal = false;
            player.DidUnstealthyAction();
        }

        private void ApplyLocalCoopRevival()
        {
            // 0x60 installs its receipt even while paused. The first running lifecycle tick consumes it.
            if (gunSoulReset != null || reconnectWait.Slot != 0) return;
            if (!localDowned || settlementFinalized || !LocalVitalsReady()) return;
            CoopLife life;
            if (coopLives.TryGetValue(mySlot, out life) && life.revival == CoopRevivalKind.HeroSacrifice
                && life.identity == participantId && life.deaths == localVitals.deaths
                && life.reviveFloor == (IsClient ? myFloor : hostFloorCounter))
            {
                if (life.downed && heroSacrificeRoutine == null)
                {
                    heroSacrificeFlow.BindAndCreateRoutine(this, GameManager.Instance.PrimaryPlayer);
                    StartCoroutine(heroSacrificeRoutine);
                }
                return;
            }
            // The commit receipt survives phase advancement and packet reordering. Only the
            // locally downed identity's exact death and floor may consume it.
            if (!coopLives.TryGetValue(mySlot, out life) || life.identity != participantId
                || life.downed || (life.phase != LifePhaseReviveCommitted
                    && life.phase != LifePhaseRecovering && life.phase != LifePhaseAlive)
                || localVitals.deaths <= 0 || life.deaths != localVitals.deaths
                || life.revivedDeaths != localVitals.deaths
                || life.reviveFloor != (IsClient ? myFloor : hostFloorCounter)) return;
            if (life.revival == CoopRevivalKind.FriendshipCookie)
            {
                if (cookieRevivingPlayer != null) return;
                cookieRevivalLease.StartRevival(this, GameManager.Instance.PrimaryPlayer);
                return;
            }
            if (life.revival == CoopRevivalKind.Chest || life.revival == CoopRevivalKind.ChestImmediate)
            {
                if (chestRevivingPlayer != null) return;
                chestRevivalContext.BindAndCreateRoutine(this, GameManager.Instance.PrimaryPlayer, life.anchor,
                    life.revival == CoopRevivalKind.Chest);
                StartCoroutine(chestRevival);
                return;
            }
            if (life.revival == CoopRevivalKind.Boss)
            {
                if (bossRevivingPlayer != null) return;
                bossRevivalInvocation.BindAndCreateRoutine(this, GameManager.Instance.PrimaryPlayer);
                StartCoroutine(bossRevival);
                return;
            }
            bool wasDowned = localDowned;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (life.reason != LifeReasonFloorLoad)
            {
                Vector2 displacement = life.anchor - player.specRigidbody.GetUnitCenter(ColliderType.HitBox);
                player.transform.position += (Vector3)displacement;
                player.specRigidbody.Reinitialize();
                RoomHandler corpseRoom = life.anchor.GetAbsoluteRoom();
                AccessTools.Field(typeof(PlayerController), "m_currentRoom").SetValue(player, corpseRoom);
                AccessTools.Field(typeof(PlayerController), "m_roomBeforeExit").SetValue(player, corpseRoom);
                AccessTools.Field(typeof(PlayerController), "m_previousExitLinkedRoom").SetValue(player, null);
                AccessTools.Field(typeof(PlayerController), "m_inExitLastFrame").SetValue(player, false);
                player.InExitCell = false;
                player.CurrentExitCell = null;
            }
            RestoreCoopPlayer(true, life.revival == CoopRevivalKind.Ordinary && life.reason != LifeReasonFloorLoad);
            if (localDowned)
            {
                // Keep the local downed state until native restoration succeeds; a newer
                // authoritative phase must not discard this retry.
                if (coopReviveRetries++ % 30 == 0)
                    LogBoth("Player REVIVE-PENDING slot=" + mySlot + " death=" + localVitals.deaths
                        + " paused=" + GameManager.Instance.IsPaused + " retries=" + coopReviveRetries);
                return;
            }
            SetLocalLifePhase(life.reason == LifeReasonFloorLoad ? LifePhaseAlive : LifePhaseRecovering);
            SetLocalRecoveryStart(life.reason == LifeReasonFloorLoad ? 0f : Time.unscaledTime);
            coopReviveCameraFeedback++;
            BeginRevivalTraversalTrace();
            LogBoth("Player REVIVED slot=" + mySlot + " death=" + localVitals.deaths
                + " phase=Recovering receiptPhase=" + life.phase + " receiptRevision=" + life.lifeRevision
                + " receiptFloor=" + life.reviveFloor + " cameraFeedback=" + coopReviveCameraFeedback
                + (wasDowned ? "" : " (already up)"));
        }

        private void SetLocalDowned(bool downed)
        {
            localLifeState.SetDowned(downed);
        }

        private void SetLocalLifePhase(byte phase)
        {
            localLifeState.SetPhase(phase);
        }

        private void SetLocalRecoveryStart(float startTime)
        {
            localLifeState.SetRecoveryStart(startTime);
        }

        private void BeginLocalRecovery()
        {
            BeginLocalRecoveryAt(Time.unscaledTime);
        }

        private void BeginLocalRecoveryAt(float startTime)
        {
            SetLocalLifePhase(LifePhaseRecovering);
            SetLocalRecoveryStart(startTime);
        }

        private void SetLocalAliveAndClearRecoveryStart()
        {
            SetLocalLifePhase(LifePhaseAlive);
            SetLocalRecoveryStart(0f);
        }

        // R10.1: (visualEnd, invulnerableEnd) - the recovery window closes when this end's own
        // presentation window has elapsed *and* the native invulnerability the native revival path
        // grants has expired.  Both are native quantities of this process; the record does not carry
        // a camera or a clock instruction for it.
        private void UpdateLocalRecovery()
        {
            if (localLifePhase != LifePhaseRecovering) return;
            PlayerController player = GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
            bool visualDone = Time.unscaledTime - localRecoveryStart >= RecoverySeconds;
            bool invulnerableDone = player == null || player.healthHaver == null
                || (player.healthHaver.IsVulnerable
                    && (player.spriteAnimator == null || !player.spriteAnimator.QueryInvulnerabilityFrame()));
            if (!visualDone || !invulnerableDone) return;
            SetLocalLifePhase(LifePhaseAlive);
            LogBoth("Player RECOVERED slot=" + mySlot + " death=" + localVitals.deaths + " phase=Alive");
        }

        private static bool RescueInRange(Vector2 rescuer, Vector2 target, float radius)
        {
            return IsFinite(rescuer.x) && IsFinite(rescuer.y) && IsFinite(target.x) && IsFinite(target.y)
                && IsFinite(radius) && radius > 0f && (rescuer - target).sqrMagnitude <= radius * radius;
        }

        private bool RescueActionHeld(PlayerController player)
        {
            BraveInput input;
            if (!TryGetBraveInput(player, out input)) return false;
            return input.ActiveActions != null && input.ActiveActions.InteractAction.IsPressed;
        }

        private int FindLocalRescueTarget(PlayerController player)
        {
            if (!LocalVitalsReady() || player != GameManager.Instance.PrimaryPlayer
                || localDowned || settlementPending || settlementFinalized || GameManager.Instance.IsPaused
                || panelOpen || settlementVisible || player.CurrentInputState != PlayerInputState.AllInput
                || player.IsInputOverridden || player.IsDodgeRolling || !RescueActionHeld(player)) return -1;
            int target = -1;
            float best = RescueRadius * RescueRadius;
            Vector2 here = player.specRigidbody.GetUnitCenter(ColliderType.HitBox);
            foreach (KeyValuePair<int, CoopLife> pair in coopLives)
            {
                Vector2 there;
                if (pair.Key == mySlot || !pair.Value.downed || pair.Value.reason == LifeReasonMidRunWait
                    || pair.Value.identity == Guid.Empty
                    || pair.Value.identity != ParticipantForSlot(pair.Key)
                    || !TryCoopAnchor(pair.Key, out there) || there.GetAbsoluteRoom() != player.CurrentRoom
                    || !RescueInRange(here, there, RescueRadius)) continue;
                float distance = (there - here).sqrMagnitude;
                if (distance <= best) { best = distance; target = pair.Key; }
            }
            return target;
        }

        public static bool CoopInteractionPressed(InControl.PlayerAction action, PlayerController player)
        {
            // Do not consume the held action: the rescue pulse still needs to read it.
            return action.WasPressed && (Instance == null || Instance.FindLocalRescueTarget(player) < 0);
        }

        public static IEnumerable<CodeInstruction> CoopInteractionInputTranspiler(
            IEnumerable<CodeInstruction> original)
        {
            FieldInfo interact = AccessTools.Field(typeof(GungeonActions), "InteractAction");
            // IL names the declaring type, not the derived action's reflected member.
            MethodInfo pressed = AccessTools.DeclaredPropertyGetter(typeof(InControl.OneAxisInputControl), "WasPressed");
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "CoopInteractionPressed");
            List<CodeInstruction> result = new List<CodeInstruction>();
            CodeInstruction previous = null;
            int changed = 0;
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                if (previous != null && previous.opcode == OpCodes.Ldfld
                    && Equals(previous.operand, interact) && copy.Calls(pressed))
                {
                    CodeInstruction load = new CodeInstruction(OpCodes.Ldarg_0);
                    load.labels.AddRange(copy.labels);
                    copy.labels.Clear();
                    for (int b = copy.blocks.Count - 1; b >= 0; b--)
                        if (copy.blocks[b].blockType != ExceptionBlockType.EndExceptionBlock)
                        {
                            load.blocks.Insert(0, copy.blocks[b]);
                            copy.blocks.RemoveAt(b);
                        }
                    result.Add(load);
                    copy.opcode = OpCodes.Call;
                    copy.operand = replacement;
                    changed++;
                }
                result.Add(copy);
                previous = instruction;
            }
            if (changed != 2) throw new InvalidOperationException("Cooperative interaction input call sites changed");
            return result;
        }

        private void TickLocalRescueInput(float dt)
        {
            rescueSendTimer -= dt;
            if (rescueSendTimer > 0f || !LocalVitalsReady()) return;
            rescueSendTimer = 0.1f;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            int target = FindLocalRescueTarget(player);
            if (!coopRecoveryInteraction.TryBeginRescuePulse(target)) return;
            int death = target >= 0 ? GetCoopLife(target).deaths : 0;
            byte[] pulse = BuildPacket(MsgRescuePulse, mySlot, Vector3.zero);
            LifecycleWord.Write(pulse, 8, coopLifeReplication.NextRescuePulseSequence());
            pulse[12] = target >= 0 ? (byte)target : (byte)255;
            LifecycleWord.Write(pulse, 16, death);
            if (IsClient) SendWorldPacket(pulse, manualPeer);
            else AcceptRescuePulse(0, pulse);
        }

        private void AcceptRescuePulse(int rescuer, byte[] packet)
        {
            if (settlementPending || settlementFinalized || CheckpointLocalBlocked || rescuer < 0 || rescuer > MaxPeers) return;
            uint sequence = BitConverter.ToUInt32(packet, 8);
            uint previous;
            if (sequence == 0 || (rescueSequences.TryGetValue(rescuer, out previous)
                && unchecked((int)(sequence - previous)) <= 0)) return;
            rescueSequences[rescuer] = sequence;
            int target = packet[12];
            int death = BitConverter.ToInt32(packet, 16);
            if (target == 255) { CancelRescueChannel(rescuer, LifeReasonRescuerLost); return; }
            CoopLife life;
            Vector2 here, there;
            if (target > MaxPeers || target == rescuer || IsCoopDown(rescuer)
                || !coopLives.TryGetValue(target, out life) || !life.downed
                || life.reason == LifeReasonMidRunWait || death != life.deaths
                || !TryCoopPosition(rescuer, out here) || !TryCoopAnchor(target, out there)
                || !RescueInRange(here, there, RescueRadius))
            { CancelRescueChannel(rescuer, LifeReasonRescuerLost); return; }
            RescueChannel channel;
            if (!rescueChannels.TryGetValue(rescuer, out channel) || channel.target != target || channel.death != death)
            {
                CancelRescueChannel(rescuer, LifeReasonRescuerLost);
                channel = new RescueChannel();
                channel.target = target;
                channel.death = death;
                channel.anchor = here;
                channel.damageAtStart = GetRunStats(rescuer).damageTaken;
                rescueChannels[rescuer] = channel;
            }
            channel.lastPulse = Time.unscaledTime;
        }

        // R10.1: a channel dies in two places - the host's own validity check and an explicit
        // withdrawal on the pulse path - and both have to publish the *phase*, not just drop the
        // channel, or an interrupted rescue is indistinguishable from one that never started.
        private void CancelRescueChannel(int rescuer, byte reason)
        {
            RescueChannel channel;
            if (!rescueChannels.TryGetValue(rescuer, out channel)) return;
            rescueChannels.Remove(rescuer);
            PublishRescueCancellation(rescuer, channel, reason);
        }

        private struct RescueCancellation
        {
            public int rescuer;
            public RescueChannel channel;
            public byte reason;
        }

        private readonly List<RescueCancellation> rescueCancellations = new List<RescueCancellation>();

        private void PublishRescueCancellation(int rescuer, RescueChannel channel, byte reason)
        {
            CoopLife target = GetCoopLife(channel.target);
            if (channel.progress <= 0f && target.phase != LifePhaseReviving) return;
            if (!target.downed || !LifeIsDown(target.phase) || target.deaths != channel.death) return;
            // A withdrawal can also arrive between ticks. Keep the best surviving channel visible.
            target.progress = 0f;
            target.rescuer = -1;
            foreach (KeyValuePair<int, RescueChannel> pair in rescueChannels)
            {
                RescueChannel other = pair.Value;
                if (other.target != channel.target || other.death != channel.death) continue;
                if (target.rescuer < 0 || other.progress > target.progress
                    || (other.progress == target.progress && pair.Key < target.rescuer))
                {
                    target.progress = other.progress;
                    target.rescuer = pair.Key;
                }
            }
            if (target.rescuer >= 0 || target.phase == LifePhaseCancelled) return;
            SetLifePhase(target, LifePhaseCancelled, reason);
            coopLifeReplication.RequestBroadcast();
            LogBoth("Rescue CANCELLED target=" + channel.target + " death=" + channel.death
                + " rescuer=" + rescuer + " reason=" + reason);
        }

        // **按状态判的全灭放行**（用户 2026-09-18："四人全部倒地时，应该结束游戏"）。
        //
        // `CoopPlayerDeathPrefix` 里那条放行是**边沿**触发：只在"这一位正在倒下的那一刻"判一次，
        // 而那一刻被判的那位自己还没进 `ApplyLocalDowning`（判据要排除它），别人又还没同步到。
        // 四端几乎同一帧倒下时（一次爆炸带走全队就是这种），每个端看到的都是"除我以外都站着"，
        // 于是四端全部 `wiped=0`、一次都不放行，游戏就停在四个倒地的身体上——
        // 实测 `20260918-203156-356`（进场即四端同时死亡）：A 端
        // `FAIL the mod releases the four-player wipe ... (wiped=0 slots=0:upalive,1:upalive,2:upalive,3:upalive releases=0)`，
        // 四端 `seen=0 report=unbound`，原生结算页一次都没出现。
        //
        // 要求状态**连续保持** `WipeHoldSeconds` 才放行：单帧的复制抖动不该把一局结束掉。
        private const float WipeHoldSeconds = 0.5f;
        private float wipeHoldSeconds;

        private void TickTeamWipeRelease(float dt)
        {
            if (!sessionStarted || gameOverRequested || CoopPastDuelActive() || IsSequentialPastTransitionLocked())
            {
                wipeHoldSeconds = 0f;
                return;
            }
            GameManager gm = GameManager.Instance;
            // 前厅与读盘期间不判：这时候的倒地还没进世界，楼层装载自己会把队伍扶起来
            // （`PrepareCoopFloorLoad`）。
            if (gm == null || gm.IsFoyer || gm.IsLoadingLevel
                || IsClient && (mySlot == 0 || ClientRecoveryBlocked))
            {
                wipeHoldSeconds = 0f;
                return;
            }
            if (!CoopTeamWiped(-1))
            {
                wipeHoldSeconds = 0f;
                return;
            }
            wipeHoldSeconds += dt;
            if (wipeHoldSeconds < WipeHoldSeconds) return;
            wipeHoldSeconds = 0f;
            coopWipeReleases++;
            lifecycleTailState.coopWipeStateReleases++;
            coopWipeVerdictSnapshot = CoopSlotSummary();
            LogBoth("Team wipe observed by state for " + WipeHoldSeconds + "s: slots="
                + coopWipeVerdictSnapshot + " -> custom multiplayer settlement (release #"
                + lifecycleTailState.coopWipeStateReleases + ")");
            RequestCoopGameOver();
        }

        private void TickHostRescues(float dt)
        {
            foreach (CoopLife life in coopLives.Values) { life.progress = 0f; life.rescuer = -1; }
            if (rescueChannels.Count == 0) return;
            // Validate the entire tick before publishing any phase. Slot order also breaks ties
            // between cancellation reasons without copying the dictionary on every frame.
            rescueCancellations.Clear();
            for (int rescuer = 0; rescuer <= MaxPeers; rescuer++)
            {
                RescueChannel channel;
                if (!rescueChannels.TryGetValue(rescuer, out channel)) continue;
                CoopLife target = GetCoopLife(channel.target);
                Vector2 here;
                Vector2 there = Vector2.zero;
                bool placed = TryCoopPosition(rescuer, out here) && TryCoopAnchor(channel.target, out there);
                bool valid = !settlementPending && !settlementFinalized && !GameManager.Instance.IsPaused
                    && target.downed && channel.death == target.deaths && !IsCoopDown(rescuer)
                    && Time.unscaledTime - channel.lastPulse <= RescuePulseTimeout
                    && placed && RescueInRange(here, there, RescueRadius)
                    && (here - channel.anchor).sqrMagnitude <= 0.25f * 0.25f
                    && GetRunStats(rescuer).damageTaken == channel.damageAtStart;
                if (valid) continue;
                rescueChannels.Remove(rescuer);
                if (channel.progress <= 0f && target.phase != LifePhaseReviving) continue;
                bool lost = !placed || IsCoopDown(rescuer)
                    || Time.unscaledTime - channel.lastPulse > RescuePulseTimeout;
                byte reason = lost ? LifeReasonRescuerLost
                    : GetRunStats(rescuer).damageTaken != channel.damageAtStart
                        ? LifeReasonRescuerDamaged : LifeReasonRescuerMoved;
                rescueCancellations.Add(new RescueCancellation { rescuer = rescuer, channel = channel, reason = reason });
            }

            // Advance survivors independently. Only the best channel can commit a given death.
            float step = Mathf.Min(Mathf.Max(0f, dt), 0.1f);
            for (int rescuer = 0; rescuer <= MaxPeers; rescuer++)
            {
                RescueChannel channel;
                if (!rescueChannels.TryGetValue(rescuer, out channel)) continue;
                CoopLife target = GetCoopLife(channel.target);
                // A commit broadcasts all targets, including those still awaiting this tick's commit.
                channel.progress = Mathf.Min(RescueDuration, channel.progress + step);
                if (target.rescuer < 0 || channel.progress > target.progress
                    || (channel.progress == target.progress && rescuer < target.rescuer))
                {
                    target.progress = channel.progress;
                    target.rescuer = rescuer;
                }
            }
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                CoopLife target;
                if (!coopLives.TryGetValue(slot, out target) || target.rescuer < 0) continue;
                if (target.progress >= RescueDuration)
                {
                    int death = target.deaths;
                    if (!CommitCoopRevival(slot, death, target.rescuer, hostFloorCounter)) continue;
                    for (int rescuer = 0; rescuer <= MaxPeers; rescuer++)
                    {
                        RescueChannel channel;
                        if (rescueChannels.TryGetValue(rescuer, out channel)
                            && channel.target == slot && channel.death == death) rescueChannels.Remove(rescuer);
                    }
                }
                else if (target.phase != LifePhaseReviving && LifeIsDown(target.phase))
                {
                    SetLifePhase(target, LifePhaseReviving, LifeReasonProgress);
                    coopLifeReplication.RequestBroadcast();
                }
            }

            // A revived target or a death with any surviving channel cannot be cancelled.
            foreach (RescueCancellation cancelled in rescueCancellations)
                PublishRescueCancellation(cancelled.rescuer, cancelled.channel, cancelled.reason);
            rescueCancellations.Clear();
        }

        private bool CommitCoopRevival(int slot, int death, int rescuer, int floor,
            CoopRevivalKind revival = CoopRevivalKind.Ordinary)
        {
            CoopLife life = GetCoopLife(slot);
            if (!life.downed || life.deaths != death || life.revivedDeaths >= death
                || settlementPending || settlementFinalized) return false;
            life.downed = false;
            life.revivedDeaths = death;
            life.reviveFloor = floor;
            life.revival = revival;
            life.progress = 0f;
            life.rescuer = -1;
            SetLifePhase(life, LifePhaseReviveCommitted, LifeReasonCommitted);
            life.committedPublished = false;
            if (rescuer >= 0)
            {
                PlayerRunStats reviveRecord = GetRunStats(rescuer);
                reviveRecord.revives++;
                reviveRecord.revision++;
                combatProgress.RecordRevival();
            }
            if (slot == 0) ApplyLocalCoopRevival();
            BroadcastCoopLife();
            LogBoth("Rescue committed target=" + slot + " death=" + death + " rescuer=" + rescuer);
            return true;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct LifecycleWord
        {
            [FieldOffset(0)] public int Signed;
            [FieldOffset(0)] public uint Unsigned;
            [FieldOffset(0)] public float Single;
            [FieldOffset(0)] public byte B0;
            [FieldOffset(1)] public byte B1;
            [FieldOffset(2)] public byte B2;
            [FieldOffset(3)] public byte B3;

            private void CopyTo(byte[] buffer, int offset)
            {
                if (buffer == null) throw new ArgumentNullException("destinationArray");
                if (offset < 0) throw new ArgumentOutOfRangeException("destinationIndex");
                if (offset > buffer.Length - 4) throw new ArgumentException("Destination array is too short.");
                buffer[offset] = B0;
                buffer[offset + 1] = B1;
                buffer[offset + 2] = B2;
                buffer[offset + 3] = B3;
            }

            public static void Write(byte[] buffer, int offset, int value)
            {
                LifecycleWord word = new LifecycleWord();
                word.Signed = value;
                word.CopyTo(buffer, offset);
            }

            public static void Write(byte[] buffer, int offset, uint value)
            {
                LifecycleWord word = new LifecycleWord();
                word.Unsigned = value;
                word.CopyTo(buffer, offset);
            }

            public static void Write(byte[] buffer, int offset, float value)
            {
                LifecycleWord word = new LifecycleWord();
                word.Single = value;
                word.CopyTo(buffer, offset);
            }
        }

        private byte[] BuildCoopLifePacket()
        {
            UpdateCoopChestMode();
            byte[] packet = new byte[16 + 4 * CoopLifeRecordSize];
            LifecycleWord.Write(packet, 0, Magic);
            packet[4] = MsgCoopLife;
            packet[5] = coopChestMode ? (byte)1 : (byte)0;
            packet[6] = 4;
            packet[7] = settlementFinalized ? (byte)2 : settlementPending ? (byte)1 : (byte)0;
            LifecycleWord.Write(packet, 8, coopLifeReplication.NextPacketRevision());
            LifecycleWord.Write(packet, 12, hostFloorCounter);
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                CoopLife life = GetCoopLife(slot);
                if (life.phase == LifePhaseReviveCommitted)
                {
                    // This packet is the commit going out; the next one may show Recovering.
                    life.committedPublished = true;
                }
                else if (life.phase == LifePhaseRecovering && !life.committedPublished)
                {
                    // A floor load can carry a player before the commit packet was ever sent; do not
                    // invent a Recovering phase the ends never saw the commit of.
                    SetLifePhase(life, LifePhaseReviveCommitted, LifeReasonCommitted);
                }
                life.episodeTicks = life.phase == LifePhaseAlive || life.episodeStart <= 0f
                    ? 0f : Mathf.Max(0f, Time.unscaledTime - life.episodeStart);
                int offset = 16 + slot * CoopLifeRecordSize;
                packet[offset] = (byte)slot;
                packet[offset + 1] = life.phase;
                packet[offset + 2] = life.rescuer < 0 ? (byte)255 : (byte)life.rescuer;
                packet[offset + 3] = life.reason;
                LifecycleWord.Write(packet, offset + 4, life.deaths);
                LifecycleWord.Write(packet, offset + 8, life.revivedDeaths);
                LifecycleWord.Write(packet, offset + 12, life.episodeTicks);
                Array.Copy(life.identity.ToByteArray(), 0, packet, offset + 16, 16);
                LifecycleWord.Write(packet, offset + 32, life.lifeRevision);
                LifecycleWord.Write(packet, offset + 36, life.reviveFloor);
                LifecycleWord.Write(packet, offset + 40, life.anchor.x);
                LifecycleWord.Write(packet, offset + 44, life.anchor.y);
                packet[offset + 48] = life.profile;
                packet[offset + 49] = life.downed ? (byte)1 : (byte)0;
                packet[offset + 50] = life.phase == LifePhaseAlive ? (byte)0 : (byte)1;
                packet[offset + 51] = (byte)life.revival;
                LifecycleWord.Write(packet, offset + 52, life.progress);
                LifecycleWord.Write(packet, offset + 56, life.ghostSpeed);
            }
            return packet;
        }

        private void BroadcastCoopLife()
        {
            if (hosting && !IsClient && sessionStarted)
            {
                BroadcastRunPacket(BuildCoopLifePacket());
                coopLifeReplication.RestartBroadcastInterval();
            }
        }

        private void HandleCoopLife(byte[] packet)
        {
            uint revision = BitConverter.ToUInt32(packet, 8);
            if (hasCoopLifeRevision && unchecked((int)(revision - receivedCoopLifeRevision)) <= 0) return;
            int chestFloor = BitConverter.ToInt32(packet, 12);
            if (packet[7] > 2 || packet[5] > 1 || chestFloor < myFloor || chestFloor > ushort.MaxValue) return;
            Dictionary<int, CoopLife> incoming = new Dictionary<int, CoopLife>();
            for (int i = 0; i < packet[6]; i++)
            {
                int offset = 16 + i * CoopLifeRecordSize;
                int slot = packet[offset];
                CoopLife life = new CoopLife();
                life.phase = packet[offset + 1];
                life.rescuer = packet[offset + 2] == 255 ? -1 : packet[offset + 2];
                life.reason = packet[offset + 3];
                life.deaths = BitConverter.ToInt32(packet, offset + 4);
                life.revivedDeaths = BitConverter.ToInt32(packet, offset + 8);
                life.episodeTicks = BitConverter.ToSingle(packet, offset + 12);
                life.identity = ReadParticipantId(packet, offset + 16);
                life.lifeRevision = BitConverter.ToUInt32(packet, offset + 32);
                life.reviveFloor = BitConverter.ToInt32(packet, offset + 36);
                life.anchor = new Vector2(BitConverter.ToSingle(packet, offset + 40),
                    BitConverter.ToSingle(packet, offset + 44));
                life.anchorFloor = chestFloor;
                life.profile = packet[offset + 48];
                life.downed = packet[offset + 49] == 1;
                life.revival = (CoopRevivalKind)packet[offset + 51];
                life.progress = BitConverter.ToSingle(packet, offset + 52);
                life.ghostSpeed = BitConverter.ToSingle(packet, offset + 56);
                if (slot > MaxPeers || incoming.ContainsKey(slot) || life.phase > LifePhaseRecovering
                    || life.rescuer > MaxPeers || life.deaths < 0 || life.deaths > 1000000
                    || life.revivedDeaths < 0 || life.revivedDeaths > life.deaths
                    || !IsFinite(life.progress) || life.progress < 0f || life.progress > RescueDuration
                    || !IsFinite(life.episodeTicks) || life.episodeTicks < 0f || life.episodeTicks > 86400f
                    || !IsFinite(life.anchor.x) || !IsFinite(life.anchor.y)
                    || life.anchor.sqrMagnitude > 10000000f
                    || !IsFinite(life.ghostSpeed) || life.ghostSpeed < 0f
                    || life.profile > LifeProfileRecovering || life.reason > LifeReasonMidRunWait
                    || packet[offset + 49] > 1 || packet[offset + 50] > 1 || packet[offset + 51] > 5
                    || life.reviveFloor < 0 || life.reviveFloor > ushort.MaxValue
                    || LifeIsDown(life.phase) != life.downed
                    || (life.downed && life.reason != LifeReasonMidRunWait && life.deaths <= life.revivedDeaths)) return;
                // A record that left the host before a newer phase of the same slot cannot undo that
                // newer phase, however the datagrams were reordered on the way here.
                CoopLife current;
                if (coopLives.TryGetValue(slot, out current) && current.lifeRevision != 0u
                    && unchecked((int)(life.lifeRevision - current.lifeRevision)) < 0)
                {
                    coopLifeStaleSlots++;
                    continue;
                }
                life.episodeStart = life.phase == LifePhaseAlive || life.episodeTicks <= 0f
                    ? 0f : Time.unscaledTime - life.episodeTicks;
                incoming[slot] = life;
            }
            receivedCoopLifeRevision = revision;
            hasCoopLifeRevision = true;
            foreach (KeyValuePair<int, CoopLife> pair in incoming) coopLives[pair.Key] = pair.Value;
            CoopLife syncedLocal;
            if (localDowned && coopLives.TryGetValue(mySlot, out syncedLocal) && syncedLocal.downed
                && syncedLocal.anchor != Vector2.zero)
                coopLifeReplication.AnchorDownedPlayerAt(syncedLocal.anchor);
            SetCoopChestMode(packet[5] == 1 && chestFloor == myFloor);
            terminalReplaySettlement.AcceptLifecyclePhase(packet[7]);
            if (terminalSettlementPhase == 1 && !settlementFinalized && !settlementPending
                && !settlementDisplay.HasPacket
                && (!ClientEndingReplayRequired || victorySettlementRequested || RosterAllDead()))
            {
                if (personalPauseActive) { EndPersonalBook(); HandoffPersonalPause(); }
                settlementDisplay.BeginDisplay();
                coopRecoveryInteraction.CloseNetworkPanel();
            }
            ApplyHeroSacrificePause();
            if (localDowned && reconnectWait.Slot != 0) return;
            ApplyHostDirectedGhostWait();
            ApplyLocalCoopRevival();
        }

        // R14 finding C 的诊断：`settlementVisible` 的每一次翻转都留时间线。夹具在结算末段
        // 对它有两句方向相反的断言（"最终结果之后不显示"与"自绘结算可见"），只看某一帧的
        // 采样分不出是谁在翻、往哪翻，所以把翻转本身记下来。
        private void TraceSettlementVisible()
        {
            if (lifecycleTailState.settlementVisibleTrace == settlementVisible) return;
            bool wasVisible = lifecycleTailState.settlementVisibleTrace;
            lifecycleTailState.settlementVisibleTrace = settlementVisible;
            GameManager traced = GameManager.HasInstance ? GameManager.Instance : null;
            LogBoth("settlement visible " + (settlementVisible ? "on" : "off")
                + " paused=" + (traced != null && traced.IsPaused)
                + " finalized=" + settlementFinalized + " pending=" + settlementPending
                + " frame=" + Time.frameCount);
            if (wasVisible && !settlementVisible)
            {
                // 往哪翻已经知道，还差"谁翻的"：关掉这一下必须带调用栈。
                string[] frames = Environment.StackTrace.Split('\n');
                System.Text.StringBuilder stack = new System.Text.StringBuilder();
                for (int i = 0; i < frames.Length && i < 10; i++) stack.Append(frames[i].Trim()).Append(" | ");
                LogBoth("settlement hide stack: " + stack);
            }
        }

        private void TickCoopLifecycle(float dt)
        {
            if (!sessionStarted) return;
            TraceSettlementVisible();
            if (localDowned && coopProtectedPlayer != null && !localHeroFinished)
            {
                coopProtectedPlayer.healthHaver.PreventAllDamage = true;
            }
            if (reconnectWait.Slot != 0)
            {
                // A returning client still needs the host's life snapshot for its recovery handshake.
                if (hosting && !IsClient && coopLifeReplication.TryTakeBroadcastTick(dt))
                    BroadcastCoopLife();
                return; // Rescue progress, wipe hold and revival transitions are gameplay, not keepalives.
            }
            ApplyHostDirectedGhostWait();
            ApplyLocalCoopRevival();
            UpdateLocalRecovery();
            TickCoopStrandedGunHide();
            TickCoopDodgeEndGunHide();
            TickRevivalTraversalTrace();
            TickLocalRescueInput(dt);
            TickTeamWipeRelease(dt);
            GameManager gm = GameManager.Instance;
            if (IsClient || !hosting || gm == null || gm.IsFoyer || gm.IsLoadingLevel) return;
            UpdateCoopChestMode();
            foreach (CoopLife life in coopLives.Values)
            {
                if (life.phase == LifePhaseReviveCommitted && life.committedPublished)
                {
                    byte nextReason = life.reason == LifeReasonMidRunWait ? LifeReasonMidRunWait : LifeReasonCommitted;
                    SetLifePhase(life, LifePhaseRecovering, nextReason);
                    coopLifeReplication.RequestBroadcast();
                }
                else if (life.phase == LifePhaseRecovering
                    && life.revival != CoopRevivalKind.HeroSacrifice
                    && life.revival != CoopRevivalKind.Chest
                    && life.revival != CoopRevivalKind.ChestImmediate
                    && life.revival != CoopRevivalKind.Boss
                    && Time.unscaledTime - life.recoveryStart >= RecoverySeconds)
                {
                    // (visualEnd, invulnerableEnd): the owner's own end runs the same window on the
                    // same constant and reports the native invulnerability state as it runs; the
                    // authority closes the published phase once that window has really elapsed.
                    SetLifePhase(life, LifePhaseAlive, LifeReasonRecovered);
                    coopLifeReplication.RequestBroadcast();
                }
            }
            TickHostRescues(dt);
            if (coopLifeReplication.TryTakeBroadcastTick(dt))
                BroadcastCoopLife();
        }

        // Unity 停止协程、释放场景对象时可能抛异常；日志本身也不能截断后续清理。
        private void RunCleanupStepIsolated(string phase, string domain, Action action)
        {
            try { action(); }
            catch (Exception error)
            {
                try { LogBoth("Cleanup failed phase=" + phase + " domain=" + domain + ": " + error); }
                catch (Exception) { }
            }
        }

        private void ClearTransientRevivals(string phase)
        {
            RunCleanupStepIsolated(phase, "ClearBossRevival", ClearBossRevival);
            RunCleanupStepIsolated(phase, "ClearChestRevival", ClearChestRevival);
            RunCleanupStepIsolated(phase, "ClearCookieRevival", ClearCookieRevival);
            RunCleanupStepIsolated(phase, "SetCoopChestMode", delegate { SetCoopChestMode(false); });
        }

        private void ClearClientLinkEffects(string phase)
        {
            RunCleanupStepIsolated(phase, "ClearPlayerShotState", delegate { ClearPlayerShotState(); });
            RunCleanupStepIsolated(phase, "ClearCoopPastDuel", ClearCoopPastDuel);
            RunCleanupStepIsolated(phase, "ClearSuperhotClock", ClearSuperhotClock);
            RunCleanupStepIsolated(phase, "ClearNetworkChallengeRooms", ClearNetworkChallengeRooms);
            RunCleanupStepIsolated(phase, "ClearRoomChallengePlaceables", ClearRoomChallengePlaceables);
            RunCleanupStepIsolated(phase, "ClearGhostCorpses", ClearGhostCorpses);
            // A real link loss must discard storage-ACKed frames, even when the same handle reconnects.
            RunCleanupStepIsolated(phase, "ClearAuthoredAudioInbox", authoredAudioInbox.Clear);
            RunCleanupStepIsolated(phase, "ClearAuthoredAudioPlayback", ClearAuthoredAudioPlayback);
        }

        // 幽灵等待条件、席位释放和连接计时仍由各入口处理；这里不改身份、楼层或恢复日志。
        private void ClearClientLinkPresentation(string phase)
        {
            RunCleanupStepIsolated(phase, "ResetMapTeleportPending", ResetMapTeleportPending);
            RunCleanupStepIsolated(phase, "EndClientBossIntro", EndClientBossIntro);
            ClearClientDisconnectExtras(phase);
            RunCleanupStepIsolated(phase, "ClearBossDeathView", ClearBossDeathView);
            RunCleanupStepIsolated(phase, "ResetCameraZoomLeases", ResetCameraZoomLeases);
            RunCleanupStepIsolated(phase, "ClearBossMusicState", ClearBossMusicState);
            RunCleanupStepIsolated(phase, "ClearTreadnaughtPresentation", ClearTreadnaughtPresentation);
        }

        // 清层只退本层的复活、幽灵和救援工作，不动局内身份、死亡记录与收发序号。
        // 有目标层才结转生命；清局传 null，不能虚构一次过层复活或推进旧局的 lifeRevision。
        private void PrepareCoopFloorLoad(int? nextFloor)
        {
            string phase = nextFloor.HasValue ? "floor-load" : "session-reset";
            RunCleanupStepIsolated(phase, "CloseCoopChat", CloseCoopChat);
            RunCleanupStepIsolated(phase, "coopSignals", nextFloor.HasValue ? (Action)coopSignals.ClearFloor : (Action)coopSignals.Clear);
            ClearTransientRevivals(phase);
            RunCleanupStepIsolated(phase, "ClearHeroSacrifice", ClearHeroSacrifice);
            RunCleanupStepIsolated(phase, "ClearGunSoulReset", ClearGunSoulReset);
            RunCleanupStepIsolated(phase, "ClearGunSoulRecoveryWorld", ClearGunSoulRecoveryWorld);
            RunCleanupStepIsolated(phase, "ClearGhostShots", delegate { ClearGhostShots(); });
            RunCleanupStepIsolated(phase, "ClearGhostCorpses", ClearGhostCorpses);
            RunCleanupStepIsolated(phase, "ReleaseMinimapMarkers", ReleaseMinimapMarkers);
            RunCleanupStepIsolated(phase, "ClearGhostExploration", delegate { ClearGhostExploration(); });
            RunCleanupStepIsolated(phase, "ghostExploredRooms", ghostExploredRooms.Clear);
            RunCleanupStepIsolated(phase, "ClearRevivalTraversalTrace", ClearRevivalTraversalTrace);
            coopLifeReplication.ClearDownAnchor();
            localRecoveryVitals.ClearGhostSpeed();
            wipeHoldSeconds = 0f;
            coopLifeReplication.RequestBroadcast();
            RunCleanupStepIsolated(phase, "rescueChannels", rescueChannels.Clear);
            coopRecoveryInteraction.ClearRescueTarget();

            if (!nextFloor.HasValue) return;
            int floor = nextFloor.Value;
            foreach (CoopLife life in coopLives.Values)
            {
                life.revival = CoopRevivalKind.Ordinary;
                if (IsClient || life.phase == LifePhaseAlive) continue;
                life.revivedDeaths = life.deaths;
                life.reviveFloor = floor;
                life.anchor = Vector2.zero;
                life.anchorFloor = floor;
                life.ghostSpeed = 0f;
                life.progress = 0f;
                life.rescuer = -1;
                life.episodeTicks = 0f;
                life.recoveryStart = 0f;
                life.committedPublished = false;
                SetLifePhase(life, LifePhaseAlive, LifeReasonFloorLoad);
            }
            // Keep both checks together: if the no-heal restore throws, do not retry it with healing.
            RunCleanupStepIsolated(phase, "RestoreFloorPlayer", delegate
            {
                if (localMidRunGhostWaiting)
                {
                    midRunGhostWait.EndWait();
                    if (localDowned) RestoreCoopPlayer(false);
                }
                if (localDowned) RestoreCoopPlayer(true);
                else if (GameManager.HasInstance && GameManager.Instance.PrimaryPlayer != null
                    && GameManager.Instance.PrimaryPlayer.IsGhost)
                {
                    PlayerController player = GameManager.Instance.PrimaryPlayer;
                    RestoreCoopPlayerNative(player, false, false, false, true, Color.white, null);
                }
            });
            // R10.1: a floor load carries the player; the episode ends in Alive, with the reason the
            // record carries so a receiving end can tell it apart from a completed rescue.
            if (!localDowned) SetLocalLifePhase(LifePhaseAlive);
            SetLocalRecoveryStart(0f);
        }

        private void ResetCoopSession()
        {
            // 清层时停止 Boss 复活协程可能抛异常，先撤销这三项跨层工作。
            ResetBossMetaRewardDedup();
            CancelLocalClone();
            ResetSequentialPastQueue();
            PrepareCoopFloorLoad(nextFloor: null);

            // 清局才归还本地身体并丢弃本局的记录和结算。
            ghostShotReceiveSequence.ResetForNewRun();
            ClearGhostMinimapIcons();
            if (coopProtectedPlayer != null) RestoreCoopPlayer(coopProtectedPlayer.healthHaver.IsDead);
            else if (GameManager.HasInstance && GameManager.Instance.PrimaryPlayer != null
                && GameManager.Instance.PrimaryPlayer.IsGhost)
            {
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                RestoreCoopPlayerNative(player, false, false, false, true, Color.white, null);
            }
            coopProtection.ClearIdentity();
            SetLocalDowned(false);
            SetLocalAliveAndClearRecoveryStart();
            midRunGhostWait.EndWait();
            cloneFloorPreparation.EndPending();
            teamCloneWaitSlot.ClearLocalWait();
            cloneFloorPreparation.ResetRunSelection();
            teamCloneWaitSlot.ReleaseTeamSlot();
            coopLives.Clear();
            gameOverRequested = false;
            victorySettlementGate.ResetForNextSettlement();
            coopLifeReplication.EndSettlementKneel();
            rescueSequences.Clear();
            coopLifeReplication.ResetSessionRescueSequence();
            receivedCoopLifeRevision = 0;
            coopLifeReplication.ResetSessionLifeRevision();
            hasCoopLifeRevision = false;
            rescueSendTimer = 0f;
            ResetSettlement();
        }

        private static void CoopHudRects(Vector2 screen, Rect hudRect, float scale,
            out Rect label, out Rect progress, out Rect hint)
        {
            // Clamp the whole stack once so edge clamping cannot collapse separate rows.
            float width = Mathf.Min(220f * scale, hudRect.width);
            float top = hudRect.y;
            float x = Mathf.Clamp(screen.x - width * .5f, hudRect.x, hudRect.xMax - width);
            float y = Mathf.Clamp(screen.y - 78f * scale, top,
                Mathf.Max(top, hudRect.yMax - 58f * scale));
            label = new Rect(x, y, width, 22f * scale);
            progress = new Rect(x, y + 24f * scale, width, 4f * scale);
            hint = new Rect(x, y + 32f * scale, width, 26f * scale);
        }

        private void DrawCoopLife()
        {
            GameManager gm = GameManager.Instance;
            if (!sessionStarted || gm == null || gm.IsFoyer || gm.IsLoadingLevel || gm.MainCameraController == null) return;
            float scale = HudScale();
            if (gm.PrimaryPlayer != null && gm.PrimaryPlayer.IsGhost)
                UiSkin.DrawTip(new Rect(12f * scale, Screen.height - 44f * scale,
                    Screen.width - 24f * scale, 30f * scale),
                    MenuText("Ghost state: items and Blanks disabled; wait for a teammate to revive you",
                        "幽灵状态：不能使用道具与 Blank，等待队友救援"),
                    Mathf.Max(12, Mathf.RoundToInt(12f * scale)));
            foreach (KeyValuePair<int, CoopLife> pair in coopLives)
            {
                Vector2 position;
                if (!pair.Value.downed || !TryCoopAnchor(pair.Key, out position)) continue;
                Camera camera = gm.MainCameraController.Camera;
                Vector2 screen;
                if (!WorldToHud(camera, position, out screen)) continue;
                Rect hudRect = CameraHudRect(camera);
                if (screen.x < hudRect.x || screen.x > hudRect.xMax
                    || screen.y < hudRect.y || screen.y > hudRect.yMax)
                    continue;
                Rect label, progress, hint;
                CoopHudRects(screen, hudRect, scale, out label, out progress, out hint);
                UiSkin.DrawTip(label, FitHudLabel(DisplayName(pair.Key)) + MenuText(" DOWN", " 倒地"),
                    Mathf.Max(12, Mathf.RoundToInt(12f * scale)));
                Color before = GUI.color;
                GUI.color = new Color(0.12f, 0.12f, 0.12f);
                GUI.DrawTexture(progress, Texture2D.whiteTexture);
                GUI.color = new Color(0.25f, 0.8f, 0.4f);
                progress.width *= Mathf.Clamp01(pair.Value.progress / RescueDuration);
                GUI.DrawTexture(progress, Texture2D.whiteTexture);
                GUI.color = before;
            }
            // R10.1: the recovery feedback is local by construction - it is drawn by the process whose
            // own player is recovering, it has no wire field, and no other end applies it.
            if (localLifePhase == LifePhaseRecovering)
            {
                float left = Mathf.Clamp01(1f - (Time.unscaledTime - localRecoveryStart) / RecoverySeconds);
                Color before = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, 0.25f * left);
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, 6f * scale), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(0f, Screen.height - 6f * scale, Screen.width, 6f * scale), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(0f, 0f, 6f * scale, Screen.height), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(Screen.width - 6f * scale, 0f, 6f * scale, Screen.height), Texture2D.whiteTexture);
                GUI.color = before;
            }
        }

        static partial void OnTeleportedPlayerReinitialized(SpeculativeRigidbody playerBody);

        // Other menu partials retain their private types and call signatures.
        private enum LobbyButtonKind
        {
            Primary = (int)EtgMultiplayer.LobbyChromePresentation.ButtonKind.Primary,
            Secondary = (int)EtgMultiplayer.LobbyChromePresentation.ButtonKind.Secondary,
            Danger = (int)EtgMultiplayer.LobbyChromePresentation.ButtonKind.Danger,
            Quiet = (int)EtgMultiplayer.LobbyChromePresentation.ButtonKind.Quiet,
            Tab = (int)EtgMultiplayer.LobbyChromePresentation.ButtonKind.Tab,
            TabActive = (int)EtgMultiplayer.LobbyChromePresentation.ButtonKind.TabActive,
            Selected = (int)EtgMultiplayer.LobbyChromePresentation.ButtonKind.Selected,
            Row = (int)EtgMultiplayer.LobbyChromePresentation.ButtonKind.Row
        }
        private enum LobbyCheckState
        {
            Unchecked = (int)EtgMultiplayer.LobbyChromePresentation.CheckState.Unchecked,
            Checked = (int)EtgMultiplayer.LobbyChromePresentation.CheckState.Checked,
            Pending = (int)EtgMultiplayer.LobbyChromePresentation.CheckState.Pending
        }
        private sealed class LobbyFrame : EtgMultiplayer.LobbyChromePresentation.Frame
        {
            internal LobbyFrame(dfPanel parent, string name, UnityEngine.Color32 edge, UnityEngine.Color32 fill, bool rivets)
                : base(parent, name, edge, fill, rivets) { }
        }

        private EtgMultiplayer.LobbyChromePresentation lobbyChrome
        {
            get { return browserControls.Chrome(new EtgMultiplayer.EtgMultiplayerPlugin.LobbyChromePort(this)); }
        }
        private dfTextureSprite menuHeaderRule { get { return lobbyChrome.HeaderRule; } }
        private dfTextureSprite menuSearchRing { get { return lobbyChrome.SearchRing; } }
        private LobbyFrame menuListFrame { get { return (LobbyFrame)lobbyChrome.ListFrame; } }
        private LobbyFrame menuDetailFrame { get { return (LobbyFrame)lobbyChrome.DetailFrame; } }
        private dfTextureSprite menuDivider { get { return lobbyChrome.Divider; } }
        private dfTextureSprite menuGate { get { return lobbyChrome.Gate; } }
        private dfLabel menuFieldTitle { get { return lobbyChrome.FieldTitle; } }
        private dfLabel menuVisibilityTitle { get { return lobbyChrome.VisibilityTitle; } }
        private dfLabel menuGateCaption { get { return lobbyChrome.GateCaption; } }
        private static UnityEngine.Color32 LobbyInk { get { return EtgMultiplayer.LobbyChromePresentation.LobbyInk; } }
        private static UnityEngine.Color32 LobbyMuted { get { return EtgMultiplayer.LobbyChromePresentation.LobbyMuted; } }
        private static UnityEngine.Color32 LobbyGreen { get { return EtgMultiplayer.LobbyChromePresentation.LobbyGreen; } }
        private static UnityEngine.Color32 LobbyCoral { get { return EtgMultiplayer.LobbyChromePresentation.LobbyCoral; } }
        private static UnityEngine.Color32 LobbySky { get { return EtgMultiplayer.LobbyChromePresentation.LobbySky; } }

        private static LobbyFrame LobbyMakeFrame(dfPanel parent, string name, UnityEngine.Color32 edge, UnityEngine.Color32 fill, bool rivets)
        { return new LobbyFrame(parent, name, edge, fill, rivets); }
        private static void LobbyPlace(dfControl control, float x, float y, float w, float h, float s)
        { EtgMultiplayer.LobbyChromePresentation.LobbyPlace(control, x, y, w, h, s); }
        private static float LobbyLine(float s)
        { return EtgMultiplayer.LobbyChromePresentation.LobbyLine(s); }
        private static void LobbyPlaceRaw(dfControl control, float x, float y, float w, float h)
        { EtgMultiplayer.LobbyChromePresentation.LobbyPlaceRaw(control, x, y, w, h); }
        private static void LobbyPlaceFrame(LobbyFrame frame, float x, float y, float w, float h, float s)
        { EtgMultiplayer.LobbyChromePresentation.LobbyPlaceFrame(frame, x, y, w, h, s); }
        private static void LobbyShowFrame(LobbyFrame frame, bool visible)
        { EtgMultiplayer.LobbyChromePresentation.LobbyShowFrame(frame, visible); }
        private static void LobbyFrameColors(LobbyFrame frame, UnityEngine.Color32 edge, UnityEngine.Color32 fill)
        { EtgMultiplayer.LobbyChromePresentation.LobbyFrameColors(frame, edge, fill); }
        private static void LobbySyncRing(dfTextureSprite ring, dfControl box, float s)
        { EtgMultiplayer.LobbyChromePresentation.LobbySyncRing(ring, box, s); }
        private static void LobbyLabelMetrics(dfLabel label, float pixels)
        { EtgMultiplayer.LobbyChromePresentation.LobbyLabelMetrics(label, pixels); }
        private static float LobbyPixelsPerUnit(dfControl control)
        { return EtgMultiplayer.LobbyChromePresentation.LobbyPixelsPerUnit(control); }
        private static void LobbyLabelStyle(dfLabel label, float pixels)
        { EtgMultiplayer.LobbyChromePresentation.LobbyLabelStyle(label, pixels); }
        private static void LobbyHeading(dfLabel label, float pixels)
        { EtgMultiplayer.LobbyChromePresentation.LobbyHeading(label, pixels); }
        private static string FitLobbyLabel(dfLabel label, string value)
        { return EtgMultiplayer.LobbyChromePresentation.FitLobbyLabel(label, value); }
        private static void LobbyButtonStyle(dfButton button, dfAtlas atlas, string fill, LobbyButtonKind kind)
        { EtgMultiplayer.LobbyChromePresentation.LobbyButtonStyle(button, atlas, fill, (EtgMultiplayer.LobbyChromePresentation.ButtonKind)kind); }
        private static void LobbyInputStyle(dfTextbox box)
        { EtgMultiplayer.LobbyChromePresentation.LobbyInputStyle(box); }
        private static dfTextureSprite LobbyImage(dfPanel parent, string name, UnityEngine.Texture texture, UnityEngine.Color color)
        { return EtgMultiplayer.LobbyChromePresentation.LobbyImage(parent, name, texture, color); }
        private void SetLobbyCheck(dfButton button, LobbyCheckState state, string caption, bool enabled)
        { lobbyChrome.SetLobbyCheck(button, (EtgMultiplayer.LobbyChromePresentation.CheckState)state, caption, enabled); }
        private void SetLobbySegment(dfButton button, bool active, string caption, bool enabled, bool tab)
        { lobbyChrome.SetLobbySegment(button, active, caption, enabled, tab); }
        private void SetVisibilitySegments(bool enabled)
        { lobbyChrome.SetVisibilitySegments(enabled); }
        private void LobbyActionStyle(dfButton button, LobbyButtonKind kind, string sprite = null, bool browser = false, bool iconOnly = false)
        { lobbyChrome.LobbyActionStyle(button, (EtgMultiplayer.LobbyChromePresentation.ButtonKind)kind, sprite, browser, iconOnly); }
        private void LayoutMenuPresentation()
        { lobbyChrome.LayoutMenuPresentation(); }

        // Read only the widgets and session facts used by the chrome. The menu retains their ownership.
        internal struct LobbyChromePort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal LobbyChromePort(EtgMultiplayerPlugin owner) { this.owner = owner; }

            internal dfPanel Menu { get { return owner.networkMenu; } }
            internal dfLabel Title { get { return owner.networkMenuTitle; } }
            internal dfLabel Status { get { return owner.networkMenuStatus; } }
            internal dfLabel AddressLabel { get { return owner.networkAddressLabel; } }
            internal dfTextbox Address { get { return owner.networkAddressInput; } }
            internal dfTextbox RoomName { get { return owner.networkSteamRoomNameInput; } }
            internal dfLabel SteamStatus { get { return owner.networkSteamStatus; } }
            internal dfButton Public { get { return owner.networkSteamPublicButton; } }
            internal dfButton Friends { get { return owner.networkSteamFriendsButton; } }
            internal dfButton Back { get { return owner.networkBackButton; } }
            internal dfButton BrowserJoin { get { return owner.browserJoin; } }
            internal dfButton Start { get { return owner.networkSteamStartButton; } }
            internal dfButton Create { get { return owner.networkSteamCreateButton; } }
            internal dfButton Host { get { return owner.networkHostButton; } }
            internal dfButton Connect { get { return owner.networkConnectButton; } }
            internal dfButton MidRunJoin { get { return owner.networkMidRunJoinButton; } }
            internal dfButton Join { get { return owner.networkJoinButton; } }
            internal dfButton Reconnect { get { return owner.networkReconnectButton; } }
            internal dfButton ContinueHost { get { return owner.networkContinueHostButton; } }
            internal bool CanContinueHost { get { return owner.availableHostCheckpoint != null; } }
            internal bool CanReconnect { get { return owner.availableClientJournal != null; } }
            internal dfButton SteamHost { get { return owner.networkSteamHostButton; } }
            internal dfButton SteamJoin { get { return owner.networkSteamJoinButton; } }
            internal dfButton Browse { get { return owner.networkSteamBrowseButton; } }

            internal bool IsConnecting { get { return owner.networkMenuView == NetworkMenuView.Connecting; } }
            internal bool IsJoin { get { return owner.networkMenuView == NetworkMenuView.Join; } }
            internal bool IsCreate { get { return owner.networkMenuView == NetworkMenuView.SteamCreate; } }
            internal bool IsChoose { get { return owner.networkMenuView == NetworkMenuView.Choose; } }
            internal bool IsBrowser { get { return owner.networkMenuView == NetworkMenuView.SteamBrowser; } }
            internal bool IsBoard { get { return owner.networkMenuView == NetworkMenuView.Steam && owner.TeamRoomOpen(); } }
            internal string LinkProblem { get { return !owner.HasManualPeer && !owner.hosting && !owner.steamJoining ? owner.linkError : null; } }
            internal bool SteamAvailable { get { return owner.steamLobby != null && owner.steamLobby.SteamEntryAvailable; } }
            internal bool CreatingLobby { get { return owner.steamLobby != null && owner.steamLobby.Phase == SteamLobbyPhase.CreatingLobby; } }
            internal string LobbyCreateError
            {
                get
                {
                    if (owner.steamLobby == null) return null;
                    switch (owner.steamLobby.LastReason)
                    {
                        case "lobby-create-failed":
                            return Text("Steam room creation failed. Please retry.", "Steam 房间创建失败，请重试。");
                        case "leave:operation-timeout":
                        case "leave:publish-failed":
                            return owner.steamError;
                        default:
                            return null;
                    }
                }
            }
            internal bool NeedsRepair { get { return owner.steamAvailabilityReason == SteamGameBridge.InstallFailure; } }
            internal bool IsClient { get { return owner.IsClient; } }
            internal bool HasSteamLobby { get { return owner.SteamHasLobby; } }
            internal bool UsesUdp { get { return owner.UsesUdpTransport; } }
            internal bool FriendDirectory { get { return owner.directoryFriends; } }
            internal bool AllowsMidRunJoin { get { return owner.allowMidRunJoin; } }
            internal bool Sockets { get { return EtgMultiplayer.EtgMultiplayerPlugin.SelectedSteamBackendKind() == SteamBackendKind.Sockets; } }
            internal SteamRoomVisibility Visibility { get { return owner.steamRoomVisibility; } }
            internal float BadgeWidth { get { return owner.versionBadgeTailState.Width; } }
            internal void SetBadgeSlot(UnityEngine.Rect slot) { owner.versionBadgeTailState.LobbySlot = slot; }

            internal EtgMultiplayer.LobbyChromePresentation.Frame RuleCard { get { return owner.ruleCard; } }
            // All menu frame handles that cross back into the private facade come from this factory.
            internal EtgMultiplayer.LobbyChromePresentation.Frame Frame(string name, UnityEngine.Color32 edge, UnityEngine.Color32 fill, bool rivets)
            { return LobbyMakeFrame(Menu, name, edge, fill, rivets); }
            internal dfLabel Label(string name) { return owner.CreateNetworkMenuLabel(name); }
            internal dfButton CreateDirectTab(string name) { return owner.CreateChromeNavigationButton(name, NetworkMenuView.Choose); }
            internal dfButton CreateRoomIdButton(string name) { return owner.CreateChromeNavigationButton(name, NetworkMenuView.Join); }
            internal UnityEngine.Texture2D Sprite(string name, bool browser) { return owner.LobbySprite(name, browser); }
            internal string Text(string english, string chinese) { return MenuText(english, chinese); }
            internal float Scale(UnityEngine.Vector2 screen) { return PanelLayoutScale(screen); }
            internal void LayoutBrowser(LobbyLayout page, float right, UnityEngine.Vector2 screen, float s) { owner.LayoutBrowser(page, right, screen, s); }
            internal void UpdateBrowser() { owner.UpdateBrowser(); }
            internal void LayoutBoard(LobbyLayout page, float right, UnityEngine.Vector2 screen, float s)
            {
                owner.lobbyPanelState.Presentation.ClientHostAddress = UdpConnectTarget.ShareAddress(owner.manualPeer.endpoint);
                owner.LayoutSteamBoard(page, right, screen, s);
            }
            internal void MatchLayer(dfControl menu) { owner.MatchMenuLayer(menu); }
        }
        private dfButton CreateChromeNavigationButton(string name, NetworkMenuView view)
        { return CreateNetworkMenuButton(name, delegate { SetNetworkMenuView(view); }); }
    }
}
