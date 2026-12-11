using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const float CoopPastDuelFloorGatherTimeout = 15.0f;
        private const float CoopPastDuelTerminalWindowSeconds = 0.40f; // 300-500ms bounded hard timeout
        private const float CoopPastDuelDialogueHostFallbackSeconds = 20.0f;
        private const float CoopPastDuelStateRetransmitInterval = 0.25f;
        private const float CoopPastDuelExitAckBudgetSeconds = 3.0f;
        private const float CoopPastDuelBeamStepSeconds = 0.10f;
        private const float CoopPastDuelHitboxHalfWidth = 0.48f;
        private const float CoopPastDuelHitboxHalfHeight = 0.62f;
        private const float CoopPastDuelSpawnMargin = 0.75f;

        private static readonly string[] CoopPastIntroLines = new[]
        {
            "#COOPPAST_COOP_01",
            "#COOPPAST_COOP_02",
            "#COOPPAST_PLAYER_01",
            "#COOPPAST_COOP_03",
            "#COOPPAST_PLAYER_02",
            "#COOPPAST_COOP_04"
        };

        private static readonly bool[] CoopPastIntroLineIsCultist = new[]
        {
            true, true, false, true, false, true
        };

        private static readonly string[] CoopPastCultistWinLines = new[]
        {
            "#COOPPAST_COOP_WIN_01",
            "#COOPPAST_COOP_WIN_02"
        };

        private static readonly string[] CoopPastOtherWinLines = new[]
        {
            "#COOPPAST_PLAYER_WIN_02",
            "#COOPPAST_PLAYER_WIN_01"
        };

        private sealed class DuelTrackedProjectile
        {
            public uint ShotId;
            public Projectile Projectile;
            public Vector2 PreviousPos;
            public bool HasPrevious;
            public int RemainingPierces;
            public int DuelHitsDealt;
            public float BaseDamage;
            public HashSet<int> HitSlots = new HashSet<int>();
        }

        private sealed class DuelRemoteShotState
        {
            public Vector2 PreviousPos;
            public bool HasPrevious;
            public HashSet<int> HitSlots = new HashSet<int>();
        }

        private struct DuelPendingHit
        {
            public int Attacker;
            public int Target;
            public uint ShotId;
            public float Damage;
            public int DamageTypes;
            public Vector2 Direction;
            public Vector2 HitPoint;
            public byte AttackKind;
            public uint HitStep;
        }

        private struct DuelTargetCandidate
        {
            public int Slot;
            public float T;
            public Vector2 Center;
        }

        private struct DuelLockedParticipant
        {
            public int Slot;
            public Guid ParticipantId;
            public bool IsCultist;
        }

        private static readonly FieldInfo DuelBeamBonesField =
            AccessTools.Field(typeof(BasicBeamController), "m_bones");
        private static readonly MethodInfo DuelBeamGetBonePositionMethod =
            AccessTools.Method(typeof(BasicBeamController), "GetBonePosition",
                new Type[] { typeof(BasicBeamController.BeamBone) });
        private static readonly Func<BasicBeamController, BasicBeamController.BeamBone, Vector2> DuelBeamGetBonePositionDelegate =
            CreateDuelBeamGetBonePositionDelegate();
        private static readonly List<Vector2> duelBoneScratch = new List<Vector2>(64);

        private static Func<BasicBeamController, BasicBeamController.BeamBone, Vector2> CreateDuelBeamGetBonePositionDelegate()
        {
            if (DuelBeamGetBonePositionMethod == null) return null;
            try
            {
                return (Func<BasicBeamController, BasicBeamController.BeamBone, Vector2>)Delegate.CreateDelegate(
                    typeof(Func<BasicBeamController, BasicBeamController.BeamBone, Vector2>), DuelBeamGetBonePositionMethod);
            }
            catch (Exception) { return null; }
        }
        private static readonly FieldInfo DuelActiveEffectsField =
            AccessTools.Field(typeof(GameActor), "m_activeEffects");

        private CoopPastController coopPastController;
        private bool coopPastDuelActive;
        private byte coopPastDuelPhase;
        private uint coopPastDuelSequence;
        private ushort coopPastDuelRound;
        private byte coopPastDuelAliveMask;
        private byte coopPastDuelParticipantMask;
        private byte coopPastDuelConnectedMask;
        private byte coopPastDuelSpectatorMask;
        private byte coopPastDuelOvertimeMask;
        private byte coopPastDuelFlags;
        private int coopPastDuelWinner = -1;
        private int coopPastDuelCultistSlot = -1;
        private int coopPastDuelLeadNonCultistSlot = -1;
        private int coopPastDuelSpectateTarget = -1;
        private bool coopPastDuelInputLocked;
        private bool coopPastDuelLocalSpectator;
        private bool coopPastDuelLocalDead;
        private bool coopPastDuelCameraManual;
        private bool coopPastDuelRewardsPublished;
        private bool coopPastDuelCreditsTriggered;
        private float coopPastDuelWaitingSince = -1f;
        private float coopPastDuelStateResendAt;
        private byte coopPastDuelDialogueStep;
        private int coopPastDuelDialogueSpeaker = CoopPastDuelWire.NoSlot;
        private float coopPastDuelDialogueLineStartedAt = -1f;
        private string coopPastDuelActiveDialogueText;
        private float coopPastDuelLastAdvancePressAt = -10f;
        private uint coopPastDuelLocalAttackSeq;
        private uint coopPastDuelLocalSyntheticShotId = 0x80000000u;
        private object duelLastSwordSlashToken;
        private uint duelLastSwordSlashShotId;

        // Terminal-candidate hard window (Spec §7.5: 300-500ms, never extended by new packets).
        private bool coopPastDuelTerminalCandidateActive;
        private float coopPastDuelTerminalDeadline = -1f;
        private byte coopPastDuelTerminalBatchStartAliveMask;
        private float coopPastDuelOvertimeGraceUntil = -1f;

        private readonly Dictionary<Projectile, DuelTrackedProjectile> duelLocalProjectiles =
            new Dictionary<Projectile, DuelTrackedProjectile>();
        private readonly Dictionary<ulong, DuelRemoteShotState> duelRemoteShotStates =
            new Dictionary<ulong, DuelRemoteShotState>();
        private readonly HashSet<ulong> duelConsumedHits = new HashSet<ulong>();
        private readonly HashSet<ulong> duelBlankTerminatedShots = new HashSet<ulong>();
        private readonly List<DuelPendingHit> duelQueuedClientHits = new List<DuelPendingHit>();
        private readonly List<DuelPendingHit> duelBatchHits = new List<DuelPendingHit>();
        private readonly Dictionary<int, float> duelBeamLastStepAt = new Dictionary<int, float>();
        private readonly Dictionary<int, uint> duelBeamStepCounter = new Dictionary<int, uint>();
        private readonly Dictionary<SilencerInstance, int> duelBlankerSlots =
            new Dictionary<SilencerInstance, int>();
        private readonly List<DuelLockedParticipant> duelLockedParticipants =
            new List<DuelLockedParticipant>();
        private readonly Dictionary<int, Vector2> duelAssignedSpawns = new Dictionary<int, Vector2>();

        private Vector2 coopPastDuelArenaCenter;
        private bool coopPastDuelArenaReady;

        static partial void OnCoopPastDuelPlayerRestored(object playerBody);

        partial void CheckNumberTwoDuelSuppression(ref bool suppressed)
        {
            if (CoopPastDuelRules.ShouldSuppressNumberTwoTeamWipe(CoopPastDuelActive()))
                suppressed = true;
        }

        private void InstallCoopPastDuelHooks(Harmony harmony)
        {
            MethodInfo startMethod = AccessTools.Method(typeof(CoopPastController), "Start");
            if (startMethod != null)
            {
                harmony.Patch(startMethod,
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CoopPastDuelStartPrefix"));
            }
            MethodInfo swordArc = AccessTools.Method(typeof(Gun), "DealDamageToEnemiesInArc");
            if (swordArc != null)
            {
                harmony.Patch(swordArc,
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CoopPastDuelSwordArcPostfix"));
            }
            MethodInfo beamFrame = AccessTools.Method(typeof(BasicBeamController), "FrameUpdate");
            if (beamFrame != null)
            {
                harmony.Patch(beamFrame,
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CoopPastDuelBeamFramePostfix"));
            }
        }

        private bool IsCoopPastScene()
        {
            if (GameManager.IsCoopPast) return true;
            if (!GameManager.HasInstance || GameManager.Instance == null) return false;
            Dungeon dungeon = GameManager.Instance.Dungeon;
            if (dungeon != null && !string.IsNullOrEmpty(dungeon.gameObject.scene.name)
                && string.Equals(dungeon.gameObject.scene.name, "fs_coop", StringComparison.OrdinalIgnoreCase))
                return true;
            return coopPastController != null;
        }

        private bool CoopPastDuelActive()
        {
            return sessionStarted && (coopPastDuelActive || IsCoopPastScene());
        }

        private bool CoopPastDuelFighting()
        {
            return coopPastDuelActive && coopPastDuelPhase == CoopPastDuelWire.PhaseFight;
        }

        private bool CoopPastDuelFinalDialogueOrCreditsActive()
        {
            if (!coopPastDuelActive) return false;
            return coopPastDuelPhase == CoopPastDuelWire.PhaseOutro
                || coopPastDuelPhase == CoopPastDuelWire.PhaseComplete
                || coopPastDuelCreditsTriggered;
        }

        private bool CoopPastDuelOwnsCamera()
        {
            return coopPastDuelActive
                && (coopPastDuelPhase == CoopPastDuelWire.PhaseIntro
                    || coopPastDuelPhase == CoopPastDuelWire.PhaseFight
                    || coopPastDuelPhase == CoopPastDuelWire.PhaseOutro);
        }

        private int CoopPastLocalSlot()
        {
            return IsClient ? mySlot : 0;
        }

        // Spec §7.2: Write arrival flags locally + Save() on actual fs_coop entry (no host pre-broadcast).
        private static void WriteLocalCoopPastArrivalFlags()
        {
            GameStatsManager manager = GameStatsManager.HasInstance ? GameStatsManager.Instance : null;
            if (manager == null) return;
            bool changed = false;
            if (!manager.GetFlag(GungeonFlags.COOP_PAST_REACHED))
            {
                manager.SetFlag(GungeonFlags.COOP_PAST_REACHED, true);
                changed = true;
            }
            if (!manager.GetFlag(GungeonFlags.ITEMSPECIFIC_SUNLIGHT_SPEAR_UNLOCK))
            {
                manager.SetFlag(GungeonFlags.ITEMSPECIFIC_SUNLIGHT_SPEAR_UNLOCK, true);
                changed = true;
            }
            if (changed) GameStatsManager.Save();
        }

        public static bool CoopPastDuelStartPrefix(CoopPastController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            plugin.BeginCoopPastDuel(__instance);
            return false;
        }

        private void BeginCoopPastDuel(CoopPastController controller)
        {
            coopPastController = controller;
            coopPastDuelActive = true;
            coopPastDuelPhase = CoopPastDuelWire.PhaseWaiting;
            coopPastDuelRound = 0;
            coopPastDuelAliveMask = 0;
            coopPastDuelParticipantMask = 0;
            coopPastDuelConnectedMask = 0;
            coopPastDuelSpectatorMask = 0;
            coopPastDuelOvertimeMask = 0;
            coopPastDuelFlags = 0;
            coopPastDuelWinner = -1;
            coopPastDuelSpectateTarget = -1;
            coopPastDuelLocalSpectator = false;
            coopPastDuelLocalDead = false;
            coopPastDuelRewardsPublished = false;
            coopPastDuelCreditsTriggered = false;
            coopPastDuelWaitingSince = Time.unscaledTime;
            coopPastDuelStateResendAt = 0f;
            coopPastDuelDialogueStep = 0;
            coopPastDuelDialogueSpeaker = CoopPastDuelWire.NoSlot;
            coopPastDuelDialogueLineStartedAt = -1f;
            coopPastDuelActiveDialogueText = null;
            coopPastDuelTerminalCandidateActive = false;
            coopPastDuelTerminalDeadline = -1f;
            coopPastDuelTerminalBatchStartAliveMask = 0;
            coopPastDuelArenaReady = false;
            duelLocalProjectiles.Clear();
            duelRemoteShotStates.Clear();
            duelConsumedHits.Clear();
            duelBlankTerminatedShots.Clear();
            duelQueuedClientHits.Clear();
            duelBatchHits.Clear();
            duelBeamLastStepAt.Clear();
            duelBeamStepCounter.Clear();
            duelLastSwordSlashToken = null;
            duelLastSwordSlashShotId = 0u;
            duelLockedParticipants.Clear();
            duelAssignedSpawns.Clear();

            WriteLocalCoopPastArrivalFlags();
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm != null && gm.PrimaryPlayer != null)
            {
                ApplyCoopPastLoadoutAndCleanup(gm.PrimaryPlayer);
                SetCoopPastDuelInputLock(gm.PrimaryPlayer, true);
            }
            LogBoth("COOP-PAST-FFA: entered fs_coop (" + (IsClient ? "client s" + mySlot : "host") + ").");
        }

        private void ClearCoopPastDuel()
        {
            if (coopPastExitWaitRoutine != null)
            {
                StopCoroutine(coopPastExitWaitRoutine);
                coopPastExitWaitRoutine = null;
            }
            if (coopPastDuelActive || coopPastDuelInputLocked || coopPastDuelCameraManual)
            {
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                if (gm != null && gm.PrimaryPlayer != null)
                {
                    SetCoopPastDuelInputLock(gm.PrimaryPlayer, false);
                    RestoreLocalDuelPlayerPresentation(gm.PrimaryPlayer);
                }
                ReleaseCoopPastDuelCamera();
                AlignCoopLivesAfterDuelExit();
            }
            coopPastController = null;
            coopPastDuelActive = false;
            coopPastDuelPhase = CoopPastDuelWire.PhaseWaiting;
            coopPastDuelSequence = 0u;
            coopPastDuelOvertimeGraceUntil = -1f;
            coopPastDuelRound = 0;
            coopPastDuelAliveMask = 0;
            coopPastDuelParticipantMask = 0;
            coopPastDuelConnectedMask = 0;
            coopPastDuelSpectatorMask = 0;
            coopPastDuelOvertimeMask = 0;
            coopPastDuelFlags = 0;
            coopPastDuelWinner = -1;
            coopPastDuelCultistSlot = -1;
            coopPastDuelLeadNonCultistSlot = -1;
            coopPastDuelSpectateTarget = -1;
            coopPastDuelLocalSpectator = false;
            coopPastDuelLocalDead = false;
            coopPastDuelRewardsPublished = false;
            coopPastDuelCreditsTriggered = false;
            coopPastDuelWaitingSince = -1f;
            coopPastDuelDialogueStep = 0;
            coopPastDuelDialogueSpeaker = CoopPastDuelWire.NoSlot;
            coopPastDuelDialogueLineStartedAt = -1f;
            coopPastDuelActiveDialogueText = null;
            coopPastDuelTerminalCandidateActive = false;
            coopPastDuelTerminalDeadline = -1f;
            coopPastDuelTerminalBatchStartAliveMask = 0;
            coopPastDuelArenaReady = false;
            duelLocalProjectiles.Clear();
            duelRemoteShotStates.Clear();
            duelConsumedHits.Clear();
            duelBlankTerminatedShots.Clear();
            duelQueuedClientHits.Clear();
            duelBatchHits.Clear();
            duelBeamLastStepAt.Clear();
            duelBeamStepCounter.Clear();
            duelLastSwordSlashToken = null;
            duelLastSwordSlashShotId = 0u;
            duelBlankerSlots.Clear();
            duelLockedParticipants.Clear();
            duelAssignedSpawns.Clear();
        }

        // Spec §7.5: On duel exit align life.deaths and life.revivedDeaths so stale duel deaths never trigger co-op down.
        private void AlignCoopLivesAfterDuelExit()
        {
            foreach (KeyValuePair<int, CoopLife> pair in coopLives)
            {
                CoopLife life = pair.Value;
                if (life == null) continue;
                life.downed = false;
                life.revivedDeaths = life.deaths;
                life.progress = 0f;
                life.rescuer = -1;
            }
        }

        private void SetCoopPastDuelInputLock(PlayerController player, bool locked)
        {
            if (player == null)
            {
                coopPastDuelInputLocked = false;
                return;
            }
            if (locked)
            {
                if (!coopPastDuelInputLocked)
                {
                    player.SetInputOverride("coop_past_duel");
                    coopPastDuelInputLocked = true;
                }
            }
            else if (coopPastDuelInputLocked)
            {
                player.ClearInputOverride("coop_past_duel");
                coopPastDuelInputLocked = false;
            }
        }

        private bool CoopPastDuelClaimsDeath(PlayerController player)
        {
            if (!CoopPastDuelActive() || player == null) return false;
            if (coopPastDuelLocalDead) return true;
            coopPastDuelLocalDead = true;
            // Record DIE_IN_PAST only on real player death in the past.
            if (GameManager.HasInstance && GameManager.Instance != null && GameManager.Instance.platformInterface != null)
                GameManager.Instance.platformInterface.AchievementUnlock(Achievement.DIE_IN_PAST);
            EnterLocalDuelSpectator(player);
            if (!IsClient && coopPastDuelPhase == CoopPastDuelWire.PhaseFight)
            {
                coopPastDuelAliveMask = CoopPastDuelRules.RemoveSlot(coopPastDuelAliveMask, 0);
                coopPastDuelSpectatorMask = CoopPastDuelWire.ComputeSpectatorMask(coopPastDuelAliveMask, coopPastDuelConnectedMask);
            }
            return true;
        }

        private void EnterLocalDuelSpectator(PlayerController player)
        {
            coopPastDuelLocalSpectator = true;
            if (player == null) return;
            player.IsVisible = false;
            if (player.healthHaver != null) player.healthHaver.IsVulnerable = false;
            if (player.specRigidbody != null) player.specRigidbody.CollideWithOthers = false;
            SetCoopPastDuelInputLock(player, true);
            PickNextSpectatorTarget();
        }

        private void RestoreLocalDuelPlayerPresentation(PlayerController player)
        {
            coopPastDuelLocalSpectator = false;
            coopPastDuelLocalDead = false;
            if (player == null) return;
            player.IsVisible = true;
            if (player.healthHaver != null) player.healthHaver.IsVulnerable = true;
            if (player.specRigidbody != null)
            {
                player.specRigidbody.CollideWithOthers = true;
                player.specRigidbody.Reinitialize();
                OnCoopPastDuelPlayerRestored(player.specRigidbody);
            }
        }

        // --- Safe Arena & Spawn Allocation (Spec §7.4) ---

        private bool EnsureCoopPastArenaReady()
        {
            if (coopPastDuelArenaReady) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.IsLoadingLevel || gm.Dungeon == null || gm.Dungeon.data == null
                || gm.PrimaryPlayer == null || gm.PrimaryPlayer.CurrentRoom == null)
                return false;
            RoomHandler room = gm.PrimaryPlayer.CurrentRoom;
            coopPastDuelArenaCenter = room.GetCenterCell().ToCenterVector2();
            if (coopPastController != null
                && (coopPastController.startingP1Position != Vector2.zero || coopPastController.startingP2Position != Vector2.zero))
            {
                Vector2 p1 = coopPastController.startingP1Position;
                Vector2 p2 = coopPastController.startingP2Position;
                coopPastDuelArenaCenter = (p1 + p2) * 0.5f;
            }
            coopPastDuelArenaReady = true;
            return true;
        }

        private static bool IsSafeDuelSpawnPoint(Vector2 candidate)
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return false;
            Dungeon dungeon = gm.Dungeon;
            Vector2[] sampleOffsets = new[]
            {
                Vector2.zero,
                new Vector2(CoopPastDuelSpawnMargin, 0f),
                new Vector2(-CoopPastDuelSpawnMargin, 0f),
                new Vector2(0f, CoopPastDuelSpawnMargin),
                new Vector2(0f, -CoopPastDuelSpawnMargin),
                new Vector2(CoopPastDuelSpawnMargin * 0.7f, CoopPastDuelSpawnMargin * 0.7f),
                new Vector2(-CoopPastDuelSpawnMargin * 0.7f, CoopPastDuelSpawnMargin * 0.7f),
                new Vector2(CoopPastDuelSpawnMargin * 0.7f, -CoopPastDuelSpawnMargin * 0.7f),
                new Vector2(-CoopPastDuelSpawnMargin * 0.7f, -CoopPastDuelSpawnMargin * 0.7f)
            };
            for (int i = 0; i < sampleOffsets.Length; i++)
            {
                Vector2 pt = candidate + sampleOffsets[i];
                IntVector2 cellPos = pt.ToIntVector2(VectorConversions.Floor);
                if (!dungeon.data.CheckInBoundsAndValid(cellPos)) return false;
                CellData cell = dungeon.data[cellPos];
                if (cell == null || cell.type != CellType.FLOOR || cell.IsTrapZone || cell.isOccupied)
                    return false;
                if (dungeon.ShouldReallyFall(pt)) return false;
            }
            if (DebrisObject.SRB_Pits != null)
            {
                for (int i = 0; i < DebrisObject.SRB_Pits.Count; i++)
                {
                    SpeculativeRigidbody pit = DebrisObject.SRB_Pits[i];
                    if (pit == null || !pit.enabled) continue;
                    PixelCollider col = pit.PrimaryPixelCollider;
                    if (col == null) continue;
                    Vector2 min = col.UnitBottomLeft - new Vector2(CoopPastDuelSpawnMargin, CoopPastDuelSpawnMargin);
                    Vector2 max = col.UnitTopRight + new Vector2(CoopPastDuelSpawnMargin, CoopPastDuelSpawnMargin);
                    if (candidate.x >= min.x && candidate.x <= max.x && candidate.y >= min.y && candidate.y <= max.y)
                        return false;
                }
            }
            return true;
        }

        private Vector2 ComputeSafeDuelSpawnForSlot(int slot, byte participantMask)
        {
            Vector2 cached;
            if (duelAssignedSpawns.TryGetValue(slot, out cached)) return cached;
            int[] slots = CoopPastDuelRules.ConnectedSlots(participantMask);
            int index = 0;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i] == slot) { index = i; break; }
            int count = Math.Max(2, slots.Length);
            float baseAngle = (index * (360f / count)) * Mathf.Deg2Rad;
            float[] radii = new[] { 4.0f, 3.2f, 4.8f, 2.5f, 5.5f, 1.8f };
            for (int r = 0; r < radii.Length; r++)
            {
                for (int a = 0; a < 12; a++)
                {
                    float angle = baseAngle + (a * 30f * Mathf.Deg2Rad);
                    Vector2 candidate = coopPastDuelArenaCenter
                        + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radii[r];
                    if (IsSafeDuelSpawnPoint(candidate))
                    {
                        duelAssignedSpawns[slot] = candidate;
                        return candidate;
                    }
                }
            }
            duelAssignedSpawns[slot] = coopPastDuelArenaCenter;
            return coopPastDuelArenaCenter;
        }

        private void PlaceLocalPlayerAtSafeDuelSpawn(byte participantMask)
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.PrimaryPlayer == null) return;
            PlayerController player = gm.PrimaryPlayer;
            if (!EnsureCoopPastArenaReady()) return;
            Vector2 spawn = ComputeSafeDuelSpawnForSlot(CoopPastLocalSlot(), participantMask);
            player.transform.position = new Vector3(spawn.x, spawn.y, player.transform.position.z);
            if (player.specRigidbody != null)
            {
                player.specRigidbody.Reinitialize();
                OnCoopPastDuelPlayerRestored(player.specRigidbody);
            }
        }

        // --- Connected Roster & FloorReady Gathering (Spec §7.2) ---

        private byte CurrentDuelConnectedMask()
        {
            byte mask = 1; // Host slot 0
            for (int slot = 1; slot <= MaxPeers; slot++)
                if (CoopSlotConnected(slot)) mask |= (byte)(1 << slot);
            return mask;
        }

        private bool AllConnectedPeersFloorReadyForDuel()
        {
            if (!EnsureCoopPastArenaReady()) return false;
            if (!NativeFloorReady(currentFloorDescriptor)) return false;
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                Peer peer;
                if (!remotePlayers.TryGetValue(slot, out peer) || peer == null) continue;
                if (peer.lastRx >= PeerTimeout) continue;
                // Spec §7.2: recoveryRequired peers are NOT immediately forfeited; wait for FloorReady.
                if (peer.recoveryRequired || peer.loadedFloor != hostFloorCounter) return false;
            }
            return true;
        }

        private void ResolveDuelRoleSlots(byte participantMask)
        {
            coopPastDuelCultistSlot = -1;
            coopPastDuelLeadNonCultistSlot = -1;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (!CoopPastDuelRules.IsSlotInMask(participantMask, slot)) continue;
                PlayableCharacters identity = PlayableCharacters.Pilot;
                if (slot == 0)
                {
                    if (gm != null && gm.PrimaryPlayer != null) identity = gm.PrimaryPlayer.characterIdentity;
                }
                else
                {
                    Peer peer;
                    if (remotePlayers.TryGetValue(slot, out peer) && peer != null && peer.charIdentity != byte.MaxValue)
                        identity = (PlayableCharacters)peer.charIdentity;
                }
                if (identity == PlayableCharacters.CoopCultist && coopPastDuelCultistSlot < 0)
                    coopPastDuelCultistSlot = slot;
                else if (identity != PlayableCharacters.CoopCultist && coopPastDuelLeadNonCultistSlot < 0)
                    coopPastDuelLeadNonCultistSlot = slot;
            }
            if (coopPastDuelCultistSlot < 0) coopPastDuelCultistSlot = CoopPastDuelRules.LowestSlot(participantMask);
            if (coopPastDuelLeadNonCultistSlot < 0)
            {
                for (int slot = 0; slot <= MaxPeers; slot++)
                    if (CoopPastDuelRules.IsSlotInMask(participantMask, slot) && slot != coopPastDuelCultistSlot)
                    { coopPastDuelLeadNonCultistSlot = slot; break; }
            }
            if (coopPastDuelLeadNonCultistSlot < 0) coopPastDuelLeadNonCultistSlot = coopPastDuelCultistSlot;
        }

        // --- Main Tick ---

        private void TickCoopPastDuel()
        {
            if (!sessionStarted) return;
            if (!coopPastDuelActive)
            {
                if (IsCoopPastScene())
                {
                    CoopPastController found = UnityEngine.Object.FindObjectOfType<CoopPastController>();
                    if (found != null) BeginCoopPastDuel(found);
                }
                return;
            }
            if (!IsCoopPastScene())
            {
                ClearCoopPastDuel();
                return;
            }

            if (IsClient)
            {
                TickClientCoopPastDuel();
                return;
            }
            TickHostCoopPastDuel();
        }

        private void TickHostCoopPastDuel()
        {
            float now = Time.unscaledTime;
            coopPastDuelConnectedMask = CurrentDuelConnectedMask();

            if (coopPastDuelPhase == CoopPastDuelWire.PhaseWaiting)
            {
                bool ready = AllConnectedPeersFloorReadyForDuel();
                bool timedOut = coopPastDuelWaitingSince >= 0f && now - coopPastDuelWaitingSince >= CoopPastDuelFloorGatherTimeout;
                if (!ready && !timedOut) return;

                byte participants = coopPastDuelConnectedMask;
                if (CoopPastDuelRules.BitCount(participants) < 2)
                {
                    LogBoth("COOP-PAST-FFA: fewer than 2 connected players at fs_coop start; ending cleanly.");
                    coopPastDuelPhase = CoopPastDuelWire.PhaseComplete;
                    coopPastDuelWinner = CoopPastDuelRules.LowestSlot(participants);
                    TriggerCoopPastFinalSettlement();
                    return;
                }
                coopPastDuelRound = 1;
                coopPastDuelParticipantMask = participants;
                coopPastDuelAliveMask = participants;
                coopPastDuelSpectatorMask = 0;
                coopPastDuelOvertimeMask = 0;
                coopPastDuelWinner = -1;
                ResolveDuelRoleSlots(participants);
                PlaceLocalPlayerAtSafeDuelSpawn(participants);
                EnterDuelPhaseIntro();
                return;
            }

            // Periodic LAN UDP reliable state retransmission.
            if (now >= coopPastDuelStateResendAt)
            {
                BroadcastHostCoopPastDuelState(false);
                coopPastDuelStateResendAt = now + CoopPastDuelStateRetransmitInterval;
            }

            if (coopPastDuelPhase == CoopPastDuelWire.PhaseIntro)
            {
                UpdateDuelDialogueInput(true);
                UpdateDuelCamera();
                return;
            }

            if (coopPastDuelPhase == CoopPastDuelWire.PhaseFight)
            {
                TickHostCoopPastFight(now);
                UpdateDuelCamera();
                return;
            }

            if (coopPastDuelPhase == CoopPastDuelWire.PhaseOutro)
            {
                UpdateDuelDialogueInput(false);
                UpdateDuelCamera();
                return;
            }
        }

        private void TickClientCoopPastDuel()
        {
            if (coopPastDuelPhase == CoopPastDuelWire.PhaseIntro || coopPastDuelPhase == CoopPastDuelWire.PhaseOutro)
            {
                UpdateDuelDialogueInput(coopPastDuelPhase == CoopPastDuelWire.PhaseIntro);
                UpdateDuelCamera();
                return;
            }
            if (coopPastDuelPhase == CoopPastDuelWire.PhaseFight)
            {
                if (!coopPastDuelLocalSpectator)
                    ScanIncomingDuelTeammateShots(true);
                UpdateDuelCamera();
            }
        }

        // --- Intro & Outro Dialogue (Spec §7.6) ---

        private int ResolveIntroSpeaker(byte step)
        {
            bool isCultistLine = step < CoopPastIntroLineIsCultist.Length && CoopPastIntroLineIsCultist[step];
            return isCultistLine ? coopPastDuelCultistSlot : coopPastDuelLeadNonCultistSlot;
        }

        private int ResolveOutroSpeaker(byte step)
        {
            bool winnerIsCultist = coopPastDuelWinner == coopPastDuelCultistSlot;
            if (winnerIsCultist) return coopPastDuelCultistSlot;
            // Non-Cultist wins: line 0 = Cultist speaks (#COOPPAST_PLAYER_WIN_02), line 1 = winner speaks (#COOPPAST_PLAYER_WIN_01).
            return step == 0 ? coopPastDuelCultistSlot : coopPastDuelWinner;
        }

        private string ResolveDialogueKey(bool isIntro, byte step)
        {
            if (isIntro)
                return step < CoopPastIntroLines.Length ? CoopPastIntroLines[step] : null;
            bool winnerIsCultist = coopPastDuelWinner == coopPastDuelCultistSlot;
            string[] lines = winnerIsCultist ? CoopPastCultistWinLines : CoopPastOtherWinLines;
            return step < lines.Length ? lines[step] : null;
        }

        private void EnterDuelPhaseIntro()
        {
            coopPastDuelPhase = CoopPastDuelWire.PhaseIntro;
            coopPastDuelDialogueStep = 0;
            coopPastDuelDialogueSpeaker = ResolveIntroSpeaker(0);
            coopPastDuelDialogueLineStartedAt = Time.unscaledTime;
            ShowDuelDialogueLine(true, 0, coopPastDuelDialogueSpeaker);
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm != null && gm.PrimaryPlayer != null) SetCoopPastDuelInputLock(gm.PrimaryPlayer, true);
            BroadcastHostCoopPastDuelState(true);
        }

        private void EnterDuelPhaseFight(bool isOvertimeReset, byte overtimeMask)
        {
            ClearDuelDialogueBox();
            coopPastDuelPhase = CoopPastDuelWire.PhaseFight;
            coopPastDuelOvertimeMask = isOvertimeReset ? overtimeMask : (byte)0;
            coopPastDuelFlags = isOvertimeReset ? CoopPastDuelWire.FlagOvertimeReset : (byte)0;
            coopPastDuelTerminalCandidateActive = false;
            coopPastDuelTerminalDeadline = -1f;
            duelLocalProjectiles.Clear();
            duelRemoteShotStates.Clear();
            duelConsumedHits.Clear();
            duelBlankTerminatedShots.Clear();
            duelQueuedClientHits.Clear();
            duelBatchHits.Clear();
            duelBeamLastStepAt.Clear();
            duelBeamStepCounter.Clear();
            duelLastSwordSlashToken = null;
            duelLastSwordSlashShotId = 0u;

            int localSlot = CoopPastLocalSlot();
            bool localAlive = CoopPastDuelRules.IsSlotInMask(coopPastDuelAliveMask, localSlot);
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (isOvertimeReset && CoopPastDuelRules.IsSlotInMask(overtimeMask, localSlot))
            {
                ResetLocalPlayerForOvertime(player);
            }
            if (localAlive)
            {
                RestoreLocalDuelPlayerPresentation(player);
                SetCoopPastDuelInputLock(player, false);
                ReleaseCoopPastDuelCamera();
            }
            else
            {
                EnterLocalDuelSpectator(player);
            }
            if (!IsClient) BroadcastHostCoopPastDuelState(true);
        }

        private void EnterDuelPhaseOutro(int winnerSlot)
        {
            coopPastDuelWinner = winnerSlot;
            coopPastDuelPhase = CoopPastDuelWire.PhaseOutro;
            coopPastDuelFlags = CoopPastDuelWire.FlagFinalDialogueHostDeadExempt;
            coopPastDuelDialogueStep = 0;
            coopPastDuelDialogueSpeaker = ResolveOutroSpeaker(0);
            coopPastDuelDialogueLineStartedAt = Time.unscaledTime;
            LockEligibleParticipantsOnChampion();
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm != null && gm.PrimaryPlayer != null) SetCoopPastDuelInputLock(gm.PrimaryPlayer, true);
            ShowDuelDialogueLine(false, 0, coopPastDuelDialogueSpeaker);
            if (!IsClient)
            {
                byte[] pkt = CoopPastDuelWire.BuildWinner(
                    ++coopPastDuelSequence, coopPastDuelRound, coopPastDuelAliveMask,
                    coopPastDuelParticipantMask, coopPastDuelConnectedMask, coopPastDuelWinner,
                    coopPastDuelFlags, coopPastDuelDialogueStep, coopPastDuelDialogueSpeaker, ProtocolRevision);
                if (pkt != null) BroadcastWorldPacket(pkt);
            }
        }

        private Transform ResolveDuelDialogueAnchor()
        {
            if (coopPastController != null) return coopPastController.transform;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm != null && gm.PrimaryPlayer != null) return gm.PrimaryPlayer.transform;
            return null;
        }

        private void ShowDuelDialogueLine(bool isIntro, byte step, int speakerSlot)
        {
            string key = ResolveDialogueKey(isIntro, step);
            if (string.IsNullOrEmpty(key))
            {
                ClearDuelDialogueBox();
                return;
            }
            string text = key;
            try
            {
                string resolved = StringTableManager.GetString(key);
                if (!string.IsNullOrEmpty(resolved)) text = resolved;
            }
            catch
            {
                text = key;
            }
            coopPastDuelActiveDialogueText = text;
            Vector2 speakerPos = coopPastDuelArenaCenter;
            Vector2 resolvedPos;
            if (TryGetDuelSlotPosition(speakerSlot, out resolvedPos)) speakerPos = resolvedPos;
            Transform anchor = ResolveDuelDialogueAnchor();
            if (anchor != null)
            {
                TextBoxManager.ClearTextBox(anchor);
                TextBoxManager.ShowTextBox(speakerPos + new Vector2(0f, 1.8f), anchor, -1f, text, string.Empty, false);
            }
        }

        private void ClearDuelDialogueBox()
        {
            coopPastDuelActiveDialogueText = null;
            Transform anchor = ResolveDuelDialogueAnchor();
            if (anchor != null)
            {
                TextBoxManager.ClearTextBox(anchor);
            }
        }

        private bool LocalPressedDialogueAdvance()
        {
            if (Time.unscaledTime - coopPastDuelLastAdvancePressAt < 0.25f) return false;
            bool pressed = Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return)
                || Input.GetKeyDown(KeyCode.E) || Input.GetMouseButtonDown(0);
            if (pressed) coopPastDuelLastAdvancePressAt = Time.unscaledTime;
            return pressed;
        }

        private void UpdateDuelDialogueInput(bool isIntro)
        {
            if (!LocalPressedDialogueAdvance()) return;
            int localSlot = CoopPastLocalSlot();
            if (IsClient)
            {
                byte[] req = CoopPastDuelWire.BuildDialogueAdvance(
                    ++coopPastDuelLocalAttackSeq, coopPastDuelRound, coopPastDuelPhase,
                    coopPastDuelDialogueStep, localSlot, ProtocolRevision);
                if (req != null && HasManualPeer) SendWorldPacket(req, manualPeer);
                return;
            }
            TryHostAdvanceDialogue(0, coopPastDuelPhase, coopPastDuelDialogueStep);
        }

        private void TryHostAdvanceDialogue(int senderSlot, byte phase, byte step)
        {
            if (IsClient || !coopPastDuelActive || phase != coopPastDuelPhase || step != coopPastDuelDialogueStep)
                return;
            bool speakerConnected = CoopPastDuelRules.IsSlotInMask(coopPastDuelConnectedMask, coopPastDuelDialogueSpeaker);
            float elapsed = coopPastDuelDialogueLineStartedAt >= 0f
                ? Time.unscaledTime - coopPastDuelDialogueLineStartedAt : 0f;
            if (!CoopPastDuelRules.CanAdvanceDialogue(
                    senderSlot, coopPastDuelDialogueSpeaker, speakerConnected,
                    elapsed, CoopPastDuelDialogueHostFallbackSeconds))
                return;

            bool isIntro = phase == CoopPastDuelWire.PhaseIntro;
            byte nextStep = (byte)(coopPastDuelDialogueStep + 1);
            int maxLines = isIntro ? CoopPastIntroLines.Length : 2;
            if (nextStep < maxLines)
            {
                coopPastDuelDialogueStep = nextStep;
                coopPastDuelDialogueSpeaker = isIntro ? ResolveIntroSpeaker(nextStep) : ResolveOutroSpeaker(nextStep);
                coopPastDuelDialogueLineStartedAt = Time.unscaledTime;
                ShowDuelDialogueLine(isIntro, nextStep, coopPastDuelDialogueSpeaker);
                BroadcastHostCoopPastDuelState(true);
                return;
            }

            if (isIntro)
            {
                EnterDuelPhaseFight(false, 0);
            }
            else
            {
                ClearDuelDialogueBox();
                PublishLockedCoopPastRewards();
                TriggerCoopPastFinalSettlement();
            }
        }

        // --- Host Same-Batch Combat Adjudication, Terminal Window & Overtime (Spec §7.5) ---

        private void TickHostCoopPastFight(float now)
        {
            // 1. Freeze batch-start alive set.
            byte batchStartAliveMask = coopPastDuelAliveMask;

            // 2. Remove disconnected slots immediately.
            byte departedMask = (byte)(coopPastDuelAliveMask & ~coopPastDuelConnectedMask);
            bool anyDeparted = departedMask != 0;
            if (anyDeparted)
            {
                coopPastDuelAliveMask = (byte)(coopPastDuelAliveMask & coopPastDuelConnectedMask);
                coopPastDuelSpectatorMask = CoopPastDuelWire.ComputeSpectatorMask(coopPastDuelAliveMask, coopPastDuelConnectedMask);
            }

            // 3. Collect all hits in this batch (victim-authoritative incoming shots for host + queued client victim/beam/sword hits).
            duelBatchHits.Clear();
            if (!coopPastDuelLocalSpectator)
                ScanIncomingDuelTeammateShots(false);
            for (int i = 0; i < duelQueuedClientHits.Count; i++)
                duelBatchHits.Add(duelQueuedClientHits[i]);
            duelQueuedClientHits.Clear();

            // 4. Apply all hits against batch-start alive combatants.
            for (int i = 0; i < duelBatchHits.Count; i++)
            {
                DuelPendingHit hit = duelBatchHits[i];
                if (!CoopPastDuelRules.IsSlotInMask(batchStartAliveMask, hit.Attacker)
                    || !CoopPastDuelRules.IsSlotInMask(batchStartAliveMask, hit.Target)
                    || hit.Attacker == hit.Target)
                    continue;
                if (duelBlankTerminatedShots.Contains(PlayerShotKey(hit.Attacker, hit.ShotId)))
                    continue;
                ulong hitKey = DuelHitDedupeKey(hit.Attacker, hit.Target, hit.ShotId, hit.HitStep);
                if (!duelConsumedHits.Add(hitKey)) continue;
                ApplyAuthoritativeDuelHit(hit);
            }

            // 5. Refresh alive mask from vitals/local health.
            RefreshHostAliveMaskFromVitals();

            // 6. Terminal-candidate window (300-500ms hard deadline, never extended by new packets).
            int aliveCount = CoopPastDuelRules.BitCount(coopPastDuelAliveMask);
            if (aliveCount <= 1)
            {
                if (!coopPastDuelTerminalCandidateActive)
                {
                    coopPastDuelTerminalCandidateActive = true;
                    coopPastDuelTerminalDeadline = now + CoopPastDuelTerminalWindowSeconds;
                    coopPastDuelTerminalBatchStartAliveMask = batchStartAliveMask;
                    BroadcastHostCoopPastDuelState(true);
                }
                bool allRemainingDeparted = aliveCount == 0 && (coopPastDuelConnectedMask & coopPastDuelTerminalBatchStartAliveMask) == 0;
                if (allRemainingDeparted || CoopPastDuelRules.TerminalCandidateExpired(now, coopPastDuelTerminalDeadline))
                {
                    coopPastDuelTerminalCandidateActive = false;
                    int winnerSlot;
                    byte overtimeMask;
                    CoopPastDuelRules.DuelBatchDecision decision = CoopPastDuelRules.EvaluateDuelBatchOutcome(
                        coopPastDuelTerminalBatchStartAliveMask, coopPastDuelAliveMask, allRemainingDeparted,
                        out winnerSlot, out overtimeMask);
                    if (decision == CoopPastDuelRules.DuelBatchDecision.DeclareWinner)
                    {
                        EnterDuelPhaseOutro(winnerSlot);
                    }
                    else if (decision == CoopPastDuelRules.DuelBatchDecision.StartOvertime)
                    {
                        StartOvertimeRound(overtimeMask);
                    }
                    else if (decision == CoopPastDuelRules.DuelBatchDecision.AbortNoParticipants)
                    {
                        coopPastDuelPhase = CoopPastDuelWire.PhaseComplete;
                        coopPastDuelWinner = -1;
                        TriggerCoopPastFinalSettlement();
                    }
                }
            }
            else if (coopPastDuelTerminalCandidateActive)
            {
                coopPastDuelTerminalCandidateActive = false;
                coopPastDuelTerminalDeadline = -1f;
            }
        }

        private void RefreshHostAliveMaskFromVitals()
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (CoopPastDuelRules.IsSlotInMask(coopPastDuelAliveMask, 0))
            {
                PlayerController primary = gm != null ? gm.PrimaryPlayer : null;
                if (coopPastDuelLocalDead || (primary != null && primary.healthHaver != null && primary.healthHaver.IsDead))
                    coopPastDuelAliveMask = CoopPastDuelRules.RemoveSlot(coopPastDuelAliveMask, 0);
            }
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                if (!CoopPastDuelRules.IsSlotInMask(coopPastDuelAliveMask, slot)) continue;
                if (!CoopSlotConnected(slot))
                {
                    coopPastDuelAliveMask = CoopPastDuelRules.RemoveSlot(coopPastDuelAliveMask, slot);
                    continue;
                }
                if (coopPastDuelOvertimeGraceUntil > 0f && Time.realtimeSinceStartup < coopPastDuelOvertimeGraceUntil
                    && CoopPastDuelRules.IsSlotInMask(coopPastDuelOvertimeMask, slot))
                    continue;
                PlayerVitals v;
                if (playerVitals.TryGetValue(slot, out v) && v != null)
                {
                    bool dead = (v.flags & 1) != 0 || (v.health <= 0f && v.armor <= 0f);
                    if (dead) coopPastDuelAliveMask = CoopPastDuelRules.RemoveSlot(coopPastDuelAliveMask, slot);
                }
            }
            coopPastDuelSpectatorMask = CoopPastDuelWire.ComputeSpectatorMask(coopPastDuelAliveMask, coopPastDuelConnectedMask);
        }

        private void ApplyAuthoritativeDuelHit(DuelPendingHit hit)
        {
            byte[] pkt = CoopPastDuelWire.BuildHit(
                ++coopPastDuelSequence, coopPastDuelRound, coopPastDuelAliveMask,
                coopPastDuelParticipantMask, coopPastDuelConnectedMask,
                hit.Attacker, hit.Target, hit.ShotId, hit.Damage, hit.DamageTypes,
                hit.Direction.x, hit.Direction.y, hit.HitPoint.x, hit.HitPoint.y,
                hit.AttackKind, hit.HitStep, ProtocolRevision);
            if (pkt != null) BroadcastWorldPacket(pkt);
            if (hit.Target == 0)
                ApplyLocalDuelDamage(hit.Damage, hit.Direction, (CoreDamageTypes)hit.DamageTypes);
            else
                TriggerRemoteHurtPresentation(hit.Target);
        }

        private void ApplyLocalDuelDamage(float damage, Vector2 direction, CoreDamageTypes damageTypes)
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (player == null || player.healthHaver == null || coopPastDuelLocalDead) return;
            // Standard PvP hit deals half a heart (0.5f) per hit when player damage is scaled in Cultist past.
            float applied = Mathf.Min(damage, 0.5f);
            player.healthHaver.ApplyDamage(applied, direction, "CoopPastDuel", damageTypes, DamageCategory.Normal, false, null, false);
        }

        // Spec §7.5: Overtime resets ONLY the last-alive batch players; prior dead spectators stay spectating.
        private void StartOvertimeRound(byte overtimeResetMask)
        {
            byte resetMask = (byte)(overtimeResetMask & coopPastDuelConnectedMask);
            if (CoopPastDuelRules.BitCount(resetMask) < 2)
            {
                if (CoopPastDuelRules.BitCount(resetMask) == 1)
                    EnterDuelPhaseOutro(CoopPastDuelRules.LowestSlot(resetMask));
                else
                {
                    coopPastDuelPhase = CoopPastDuelWire.PhaseComplete;
                    coopPastDuelWinner = -1;
                    TriggerCoopPastFinalSettlement();
                }
                return;
            }
            coopPastDuelRound++;
            coopPastDuelAliveMask = resetMask;
            coopPastDuelSpectatorMask = CoopPastDuelWire.ComputeSpectatorMask(coopPastDuelAliveMask, coopPastDuelConnectedMask);
            coopPastDuelOvertimeGraceUntil = Time.realtimeSinceStartup + 1.0f;
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                if (!CoopPastDuelRules.IsSlotInMask(resetMask, slot)) continue;
                PlayerVitals staleVitals;
                if (playerVitals.TryGetValue(slot, out staleVitals) && staleVitals != null)
                {
                    staleVitals.flags = (byte)(staleVitals.flags & ~1);
                    if (staleVitals.health <= 0f && staleVitals.armor <= 0f) staleVitals.health = 1f;
                }
            }
            LogBoth("COOP-PAST-FFA: all-dead tie -> overtime round " + coopPastDuelRound + " resetMask=0x" + resetMask.ToString("X"));
            EnterDuelPhaseFight(true, resetMask);
        }

        private void ResetLocalPlayerForOvertime(PlayerController player)
        {
            if (player == null) return;
            // Stop continuous active items before clearing cooldowns.
            if (player.activeItems != null)
            {
                for (int i = 0; i < player.activeItems.Count; i++)
                {
                    PlayerItem item = player.activeItems[i];
                    if (item == null) continue;
                    if (item.IsCurrentlyActive)
                    {
                        try { item.ForceAsExtant = false; } catch { }
                    }
                    item.ClearCooldowns();
                }
            }
            // Clear status effects, pit fall, projectiles & goop.
            player.CurrentFireMeterValue = 0f;
            player.CurrentPoisonMeterValue = 0f;
            List<GameActorEffect> activeEffects = DuelActiveEffectsField != null
                ? DuelActiveEffectsField.GetValue(player) as List<GameActorEffect> : null;
            if (activeEffects != null)
            {
                for (int i = activeEffects.Count - 1; i >= 0; i--)
                    if (activeEffects[i] != null) player.RemoveEffect(activeEffects[i]);
            }
            RecoverCoopPitFall(player);
            if (DeadlyDeadlyGoopManager.allGoopPositionMap != null)
                DeadlyDeadlyGoopManager.ClearPerLevelData();
            ClearAllDuelProjectilesLocally();

            // Revive player if downed/ghost before restoring overtime HP.
            if (localDowned) RestoreCoopPlayer(true);
            else if (player.IsGhost) RestoreCoopPlayerNative(player, true, false, false, false, Color.white, null);

            // Restore standard HP / Robot 6 armor, ammo, blanks.
            if (player.healthHaver != null)
            {
                player.healthHaver.CursedMaximum = float.MaxValue;
                if (player.characterIdentity == PlayableCharacters.Robot)
                    player.healthHaver.Armor = 6f;
                else
                    player.healthHaver.FullHeal();
            }
            if (player.inventory != null && player.inventory.AllGuns != null)
            {
                for (int i = 0; i < player.inventory.AllGuns.Count; i++)
                {
                    Gun g = player.inventory.AllGuns[i];
                    if (g != null && !g.InfiniteAmmo) g.GainAmmo(g.AdjustedMaxAmmo);
                }
            }
            player.Blanks = Mathf.Max(player.Blanks, 2);
            PlaceLocalPlayerAtSafeDuelSpawn(coopPastDuelParticipantMask);
        }

        private static void ClearAllDuelProjectilesLocally()
        {
            if (StaticReferenceManager.AllProjectiles == null) return;
            for (int i = StaticReferenceManager.AllProjectiles.Count - 1; i >= 0; i--)
            {
                Projectile p = StaticReferenceManager.AllProjectiles[i];
                if (p != null) p.DieInAir(true, false, false, true);
            }
        }

        // --- Full Weapon PvP: Shadow Projectiles, Multi-Target Segment Ordering, Melee, Beams (Spec §7.4) ---

        private void TrackCoopPastDuelShadowProjectile(Projectile projectile)
        {
            if (!CoopPastDuelFighting() || projectile == null || duelLocalProjectiles.ContainsKey(projectile)) return;
            if (projectile.GetComponent<BeamController>() != null) return;
            AddLocalDuelProjectile(projectile, ++coopPastDuelLocalSyntheticShotId);
        }

        private void AddLocalDuelProjectile(Projectile projectile, uint shotId)
        {
            PierceProjModifier pierce = projectile.GetComponent<PierceProjModifier>();
            int remaining = (projectile.BulletScriptSettings.surviveRigidbodyCollisions
                || (pierce != null && !pierce.preventPenetrationOfActors
                    && pierce.BeastModeLevel == PierceProjModifier.BeastModeStatus.BEAST_MODE_LEVEL_ONE))
                ? int.MaxValue
                : (pierce != null && !pierce.preventPenetrationOfActors ? pierce.penetration : 0);
            Vector2 pos = projectile.sprite != null ? projectile.sprite.WorldCenter : projectile.transform.position.XY();
            duelLocalProjectiles[projectile] = new DuelTrackedProjectile
            {
                ShotId = shotId,
                Projectile = projectile,
                PreviousPos = pos,
                HasPrevious = true,
                RemainingPierces = remaining,
                DuelHitsDealt = 0,
                BaseDamage = projectile.ModifiedDamage
            };
        }

        private void ScanLocalDuelProjectilesAndReport(bool sendToHost)
        {
            int localSlot = CoopPastLocalSlot();
            if (!CoopPastDuelRules.IsSlotInMask(coopPastDuelAliveMask, localSlot)) return;

            // Ensure any newly captured non-shadow localPlayerShots are also tracked.
            foreach (KeyValuePair<Projectile, PlayerShot> pair in localPlayerShots)
            {
                if (pair.Key != null && pair.Value != null && !duelLocalProjectiles.ContainsKey(pair.Key))
                    AddLocalDuelProjectile(pair.Key, pair.Value.frame.id);
            }

            List<Projectile> dead = null;
            List<DuelTargetCandidate> candidates = new List<DuelTargetCandidate>(4);
            foreach (KeyValuePair<Projectile, DuelTrackedProjectile> pair in duelLocalProjectiles)
            {
                Projectile proj = pair.Key;
                DuelTrackedProjectile tracked = pair.Value;
                if (proj == null || !proj.gameObject.activeInHierarchy)
                {
                    if (dead == null) dead = new List<Projectile>();
                    dead.Add(proj);
                    continue;
                }
                // Update (previous, current) ONCE per projectile per frame, shared across all alive targets.
                Vector2 currentPos = proj.sprite != null ? proj.sprite.WorldCenter : proj.transform.position.XY();
                Vector2 prevPos = tracked.HasPrevious ? tracked.PreviousPos : currentPos;
                tracked.PreviousPos = currentPos;
                tracked.HasPrevious = true;

                candidates.Clear();
                for (int slot = 0; slot <= MaxPeers; slot++)
                {
                    if (slot == localSlot || !CoopPastDuelRules.IsSlotInMask(coopPastDuelAliveMask, slot)) continue;
                    if (tracked.HitSlots.Contains(slot)) continue;
                    Vector2 targetCenter;
                    if (!TryGetDuelSlotPosition(slot, out targetCenter)) continue;
                    float hitT;
                    if (CoopPastDuelRules.SegmentHitsBoxT(prevPos.x, prevPos.y, currentPos.x, currentPos.y,
                            targetCenter.x, targetCenter.y, CoopPastDuelHitboxHalfWidth, CoopPastDuelHitboxHalfHeight, out hitT))
                    {
                        candidates.Add(new DuelTargetCandidate { Slot = slot, T = hitT, Center = targetCenter });
                    }
                }
                if (candidates.Count == 0) continue;
                candidates.Sort((a, b) => a.T.CompareTo(b.T));

                bool stopped = false;
                for (int c = 0; c < candidates.Count; c++)
                {
                    DuelTargetCandidate target = candidates[c];
                    tracked.HitSlots.Add(target.Slot);
                    float dmg = ChallengeFriendlyFireRules.PlayerHitDamage(
                        tracked.BaseDamage, tracked.DuelHitsDealt > 0, tracked.DuelHitsDealt,
                        GameManager.HasInstance && GameManager.Instance != null ? GameManager.Instance.PierceDamageScaling : new[] { 1f });
                    if (dmg <= 0f) dmg = 0.5f;
                    tracked.DuelHitsDealt++;
                    Vector2 dir = (currentPos - prevPos);
                    if (dir.sqrMagnitude < 0.0001f) dir = proj.Direction;
                    if (dir.sqrMagnitude < 0.0001f) dir = Vector2.right;
                    dir.Normalize();

                    DuelPendingHit hit = new DuelPendingHit
                    {
                        Attacker = localSlot,
                        Target = target.Slot,
                        ShotId = tracked.ShotId,
                        Damage = dmg,
                        DamageTypes = (int)proj.damageTypes,
                        Direction = dir,
                        HitPoint = target.Center,
                        AttackKind = CoopPastDuelWire.AttackProjectile,
                        HitStep = 0u
                    };
                    if (sendToHost) SendClientDuelAttackUplink(hit);
                    else duelBatchHits.Add(hit);

                    if (tracked.RemainingPierces == 0)
                    {
                        stopped = true;
                        break;
                    }
                    if (tracked.RemainingPierces != int.MaxValue) tracked.RemainingPierces--;
                }
                if (stopped)
                {
                    proj.DieInAir(false, true, true, false);
                    if (dead == null) dead = new List<Projectile>();
                    dead.Add(proj);
                }
            }
            if (dead != null)
                for (int i = 0; i < dead.Count; i++) duelLocalProjectiles.Remove(dead[i]);
        }

        // Victim-authoritative projectile hit detection: each peer checks incoming remote teammate
        // shots ONLY against its own live PrimaryPlayer hitbox (respecting local dodge-roll and
        // invulnerability), eliminating phantom hits caused by ghost-position network latency.
        private void ScanIncomingDuelTeammateShots(bool sendToHost)
        {
            int localSlot = CoopPastLocalSlot();
            if (coopPastDuelLocalDead || coopPastDuelLocalSpectator
                || !CoopPastDuelRules.IsSlotInMask(coopPastDuelAliveMask, localSlot))
                return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController localPlayer = gm != null ? gm.PrimaryPlayer : null;
            if (localPlayer == null || localPlayer.healthHaver == null) return;
            Vector2 localCenter;
            if (!TryGetDuelSlotPosition(localSlot, out localCenter)) return;
            bool localVulnerable = !localPlayer.IsDodgeRolling && localPlayer.healthHaver.IsVulnerable;

            foreach (KeyValuePair<ulong, PlayerShot> pair in teammateShots)
            {
                PlayerShot shot = pair.Value;
                if (shot == null || shot.visual == null) continue;
                int ownerSlot = (int)(pair.Key >> 32);
                if (ownerSlot == localSlot) continue;
                uint shotId = (uint)(pair.Key & 0xFFFFFFFFu);
                if (!CoopPastDuelRules.IsSlotInMask(coopPastDuelAliveMask, ownerSlot)) continue;
                if (duelBlankTerminatedShots.Contains(pair.Key)) continue;

                DuelRemoteShotState state;
                if (!duelRemoteShotStates.TryGetValue(pair.Key, out state))
                {
                    state = new DuelRemoteShotState();
                    duelRemoteShotStates[pair.Key] = state;
                }
                Vector2 currentPos = shot.visual.WorldCenter;
                Vector2 prevPos = state.HasPrevious ? state.PreviousPos : currentPos;
                state.PreviousPos = currentPos;
                state.HasPrevious = true;

                if (!localVulnerable || state.HitSlots.Contains(localSlot)) continue;
                float hitT;
                if (!CoopPastDuelRules.SegmentHitsBoxT(prevPos.x, prevPos.y, currentPos.x, currentPos.y,
                        localCenter.x, localCenter.y, CoopPastDuelHitboxHalfWidth, CoopPastDuelHitboxHalfHeight, out hitT))
                    continue;

                state.HitSlots.Add(localSlot);
                Vector2 dir = (currentPos - prevPos).sqrMagnitude > 0.0001f ? (currentPos - prevPos).normalized : Vector2.right;
                DuelPendingHit hit = new DuelPendingHit
                {
                    Attacker = ownerSlot,
                    Target = localSlot,
                    ShotId = shotId,
                    Damage = 0.5f,
                    DamageTypes = 0,
                    Direction = dir,
                    HitPoint = localCenter,
                    AttackKind = CoopPastDuelWire.AttackProjectile,
                    HitStep = 0u
                };
                if (sendToHost) SendClientDuelAttackUplink(hit);
                else duelBatchHits.Add(hit);
            }
        }

        // Sword melee PvP (Blasphemy / Casey) via Gun.DealDamageToEnemiesInArc postfix.
        public static void CoopPastDuelSwordArcPostfix(Gun __instance, Vector2 arcOrigin, float arcAngle,
            float arcRadius, float overrideDamage, List<SpeculativeRigidbody> alreadyHit)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.CoopPastDuelFighting() || __instance == null) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.PrimaryPlayer == null || __instance.CurrentOwner != gm.PrimaryPlayer) return;
            int localSlot = plugin.CoopPastLocalSlot();
            if (!CoopPastDuelRules.IsSlotInMask(plugin.coopPastDuelAliveMask, localSlot)) return;

            uint slashShotId;
            if (alreadyHit != null && object.ReferenceEquals(alreadyHit, plugin.duelLastSwordSlashToken)
                && plugin.duelLastSwordSlashShotId != 0u)
            {
                slashShotId = plugin.duelLastSwordSlashShotId;
            }
            else
            {
                slashShotId = ++plugin.coopPastDuelLocalSyntheticShotId;
                plugin.duelLastSwordSlashToken = alreadyHit;
                plugin.duelLastSwordSlashShotId = slashShotId;
            }
            float dmg = overrideDamage > 0f ? overrideDamage : 0.5f;
            float radiusSq = (arcRadius + CoopPastDuelHitboxHalfWidth) * (arcRadius + CoopPastDuelHitboxHalfWidth);
            float halfAngle = Mathf.Max(arcAngle, 65f);
            float aimAngle = __instance.CurrentAngle;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (slot == localSlot || !CoopPastDuelRules.IsSlotInMask(plugin.coopPastDuelAliveMask, slot)) continue;
                Vector2 targetPos;
                if (!plugin.TryGetDuelSlotPosition(slot, out targetPos)) continue;
                Vector2 delta = targetPos - arcOrigin;
                if (delta.sqrMagnitude > radiusSq) continue;
                float angleToTarget = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
                if (Mathf.Abs(Mathf.DeltaAngle(aimAngle, angleToTarget)) > halfAngle) continue;

                DuelPendingHit hit = new DuelPendingHit
                {
                    Attacker = localSlot,
                    Target = slot,
                    ShotId = slashShotId,
                    Damage = dmg,
                    DamageTypes = 0,
                    Direction = delta.sqrMagnitude > 0.0001f ? delta.normalized : Vector2.right,
                    HitPoint = targetPos,
                    AttackKind = CoopPastDuelWire.AttackMelee,
                    HitStep = 0u
                };
                if (plugin.IsClient) plugin.SendClientDuelAttackUplink(hit);
                else plugin.duelQueuedClientHits.Add(hit);
            }
        }

        // Continuous beam PvP with stepped hit identity via BasicBeamController.FrameUpdate postfix.
        public static void CoopPastDuelBeamFramePostfix(BasicBeamController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.CoopPastDuelFighting() || __instance == null) return;
            if (__instance.State != BasicBeamController.BeamState.Firing) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.PrimaryPlayer == null || __instance.Owner != gm.PrimaryPlayer) return;
            int localSlot = plugin.CoopPastLocalSlot();
            if (!CoopPastDuelRules.IsSlotInMask(plugin.coopPastDuelAliveMask, localSlot)) return;

            int beamId = __instance.GetInstanceID();
            float now = Time.unscaledTime;
            float lastAt;
            if (plugin.duelBeamLastStepAt.TryGetValue(beamId, out lastAt) && now - lastAt < CoopPastDuelBeamStepSeconds)
                return;
            plugin.duelBeamLastStepAt[beamId] = now;
            uint step;
            plugin.duelBeamStepCounter.TryGetValue(beamId, out step);
            step++;
            plugin.duelBeamStepCounter[beamId] = step;

            if (DuelBeamBonesField == null || DuelBeamGetBonePositionDelegate == null) return;
            LinkedList<BasicBeamController.BeamBone> bones =
                DuelBeamBonesField.GetValue(__instance) as LinkedList<BasicBeamController.BeamBone>;
            if (bones == null || bones.Count < 2) return;
            uint shotId = (uint)(beamId & 0x7FFFFFFF) | 0x40000000u;

            duelBoneScratch.Clear();
            LinkedListNode<BasicBeamController.BeamBone> node = bones.First;
            while (node != null)
            {
                duelBoneScratch.Add(DuelBeamGetBonePositionDelegate(__instance, node.Value));
                node = node.Next;
            }
            int boneCount = duelBoneScratch.Count;
            if (boneCount < 2) return;

            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (slot == localSlot || !CoopPastDuelRules.IsSlotInMask(plugin.coopPastDuelAliveMask, slot)) continue;
                Vector2 targetPos;
                if (!plugin.TryGetDuelSlotPosition(slot, out targetPos)) continue;
                bool hitBeam = false;
                Vector2 prev = duelBoneScratch[0];
                for (int b = 1; b < boneCount; b++)
                {
                    Vector2 curr = duelBoneScratch[b];
                    if (CoopPastDuelRules.SegmentHitsBox(prev.x, prev.y, curr.x, curr.y,
                            targetPos.x, targetPos.y, CoopPastDuelHitboxHalfWidth, CoopPastDuelHitboxHalfHeight))
                    {
                        hitBeam = true;
                        break;
                    }
                    prev = curr;
                }
                if (!hitBeam) continue;
                Vector2 dir = __instance.Direction.sqrMagnitude > 0.0001f ? __instance.Direction.normalized : Vector2.right;
                DuelPendingHit hit = new DuelPendingHit
                {
                    Attacker = localSlot,
                    Target = slot,
                    ShotId = shotId,
                    Damage = 0.5f,
                    DamageTypes = __instance.projectile != null ? (int)__instance.projectile.damageTypes : 0,
                    Direction = dir,
                    HitPoint = targetPos,
                    AttackKind = CoopPastDuelWire.AttackBeam,
                    HitStep = step
                };
                if (plugin.IsClient) plugin.SendClientDuelAttackUplink(hit);
                else plugin.duelQueuedClientHits.Add(hit);
            }
        }

        private void SendClientDuelAttackUplink(DuelPendingHit hit)
        {
            if (!IsClient || !HasManualPeer) return;
            byte[] pkt = CoopPastDuelWire.BuildAttack(
                ++coopPastDuelLocalAttackSeq, coopPastDuelRound, hit.Attacker, hit.Target,
                hit.ShotId, hit.Damage, hit.DamageTypes, hit.Direction.x, hit.Direction.y,
                hit.HitPoint.x, hit.HitPoint.y, hit.AttackKind, hit.HitStep, ProtocolRevision);
            if (pkt != null) SendWorldPacket(pkt, manualPeer);
        }

        // --- Blanks: Propagate Blanker Slot Across Expansion & Hold, Never Clear Own Shots (Spec §7.4) ---

        private void RegisterCoopPastDuelBlanker(SilencerInstance silencer, int blankerSlot)
        {
            if (silencer == null || blankerSlot < 0 || blankerSlot > MaxPeers) return;
            duelBlankerSlots[silencer] = blankerSlot;
        }

        public static void CoopPastDuelBlankRangePostfix(Vector2 centerPoint,
            float radius, PlayerController user)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.CoopPastDuelFighting()) return;
            SilencerInstance active = activeHandleSilenceInstance;
            int blankerSlot = -1;
            if (active != null && plugin.duelBlankerSlots.TryGetValue(active, out blankerSlot))
            {
                // Registered from remote replay ExecuteBlankEffect(user=null) or local blank.
            }
            else if (user != null && GameManager.HasInstance && GameManager.Instance != null
                && user == GameManager.Instance.PrimaryPlayer)
            {
                blankerSlot = plugin.CoopPastLocalSlot();
                if (active != null) plugin.duelBlankerSlots[active] = blankerSlot;
            }
            if (blankerSlot < 0) return;
            plugin.ClearCoopPastDuelProjectilesInBlank(blankerSlot, centerPoint, radius);
        }

        private void ClearCoopPastDuelProjectilesInBlank(int blankerSlot, Vector2 centerPoint, float radius)
        {
            float radiusSq = radius * radius;
            int localSlot = CoopPastLocalSlot();

            // 1. If another player blanked, clear OUR clearable local/shadow projectiles in range.
            if (localSlot != blankerSlot)
            {
                List<Projectile> toRemove = null;
                foreach (KeyValuePair<Projectile, DuelTrackedProjectile> pair in duelLocalProjectiles)
                {
                    Projectile proj = pair.Key;
                    if (proj == null || !proj.gameObject.activeInHierarchy) continue;
                    if (proj.ImmuneToBlanks) continue;
                    Vector2 pos = proj.sprite != null ? proj.sprite.WorldCenter : proj.transform.position.XY();
                    if ((pos - centerPoint).sqrMagnitude > radiusSq) continue;
                    if (!IsClient) duelBlankTerminatedShots.Add(PlayerShotKey(localSlot, pair.Value.ShotId));
                    proj.DieInAir(true, false, false, true);
                    if (toRemove == null) toRemove = new List<Projectile>();
                    toRemove.Add(proj);
                }
                if (toRemove != null)
                    for (int i = 0; i < toRemove.Count; i++) duelLocalProjectiles.Remove(toRemove[i]);
            }

            // 2. Clear remote teammate shot visuals belonging to ownerSlot != blankerSlot (and terminate authoritative attacks on host).
            List<ulong> clearedRemote = null;
            foreach (KeyValuePair<ulong, PlayerShot> pair in teammateShots)
            {
                int ownerSlot = (int)(pair.Key >> 32);
                if (ownerSlot == blankerSlot) continue;
                PlayerShot shot = pair.Value;
                if (shot == null || shot.visual == null) continue;
                if ((shot.visual.WorldCenter - centerPoint).sqrMagnitude > radiusSq) continue;
                if (!IsClient) duelBlankTerminatedShots.Add(pair.Key);
                if (shot.visual.gameObject != null) UnityEngine.Object.Destroy(shot.visual.gameObject);
                if (clearedRemote == null) clearedRemote = new List<ulong>();
                clearedRemote.Add(pair.Key);
            }
            if (clearedRemote != null)
                for (int i = 0; i < clearedRemote.Count; i++)
                {
                    teammateShots.Remove(clearedRemote[i]);
                    duelRemoteShotStates.Remove(clearedRemote[i]);
                }
        }

        // --- Camera Handoff (Spec §7.6) ---

        private void UpdateDuelCamera()
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            CameraController cam = gm != null ? gm.MainCameraController : null;
            if (cam == null) return;

            if (coopPastDuelPhase == CoopPastDuelWire.PhaseIntro || coopPastDuelPhase == CoopPastDuelWire.PhaseOutro)
            {
                Vector2 focus = coopPastDuelArenaCenter;
                Vector2 speakerPos;
                if (TryGetDuelSlotPosition(coopPastDuelDialogueSpeaker, out speakerPos)) focus = speakerPos;
                cam.SetManualControl(true, true);
                cam.OverridePosition = new Vector3(focus.x, focus.y, cam.transform.position.z);
                coopPastDuelCameraManual = true;
                return;
            }

            if (coopPastDuelPhase == CoopPastDuelWire.PhaseFight)
            {
                if (!coopPastDuelLocalSpectator)
                {
                    ReleaseCoopPastDuelCamera();
                    return;
                }
                // Spectator camera: follow an alive combatant, switchable via Tab or right-click.
                if (Input.GetKeyDown(KeyCode.Tab) || Input.GetMouseButtonDown(1)
                    || !CoopPastDuelRules.IsSlotInMask(coopPastDuelAliveMask, coopPastDuelSpectateTarget))
                {
                    PickNextSpectatorTarget();
                }
                Vector2 targetPos;
                if (TryGetDuelSlotPosition(coopPastDuelSpectateTarget, out targetPos))
                {
                    cam.SetManualControl(true, true);
                    cam.OverridePosition = new Vector3(targetPos.x, targetPos.y, cam.transform.position.z);
                    coopPastDuelCameraManual = true;
                }
            }
        }

        private void PickNextSpectatorTarget()
        {
            int[] alive = CoopPastDuelRules.ConnectedSlots(coopPastDuelAliveMask);
            if (alive.Length == 0) { coopPastDuelSpectateTarget = -1; return; }
            for (int i = 0; i < alive.Length; i++)
            {
                if (alive[i] > coopPastDuelSpectateTarget)
                {
                    coopPastDuelSpectateTarget = alive[i];
                    return;
                }
            }
            coopPastDuelSpectateTarget = alive[0];
        }

        private void ReleaseCoopPastDuelCamera()
        {
            if (!coopPastDuelCameraManual) return;
            coopPastDuelCameraManual = false;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            CameraController cam = gm != null ? gm.MainCameraController : null;
            if (cam != null) cam.SetManualControl(false, true);
        }

        // --- Rewards, Credits & 3-Second Exit Budget (Spec §7.7) ---

        private void LockEligibleParticipantsOnChampion()
        {
            if (IsClient || duelLockedParticipants.Count > 0) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (!CoopPastDuelRules.IsSlotInMask(coopPastDuelParticipantMask, slot)) continue;
                if (!CoopSlotConnected(slot)) continue;
                if (slot == 0)
                {
                    bool isCultist = gm != null && gm.PrimaryPlayer != null
                        && gm.PrimaryPlayer.characterIdentity == PlayableCharacters.CoopCultist;
                    duelLockedParticipants.Add(new DuelLockedParticipant
                    {
                        Slot = 0,
                        ParticipantId = participantId,
                        IsCultist = isCultist
                    });
                }
                else
                {
                    Peer peer;
                    if (remotePlayers.TryGetValue(slot, out peer) && peer != null && peer.participantId != Guid.Empty)
                    {
                        duelLockedParticipants.Add(new DuelLockedParticipant
                        {
                            Slot = slot,
                            ParticipantId = peer.participantId,
                            IsCultist = peer.charIdentity == (byte)PlayableCharacters.CoopCultist
                        });
                    }
                }
            }
        }

        private void PublishLockedCoopPastRewards()
        {
            if (IsClient || coopPastDuelRewardsPublished) return;
            coopPastDuelRewardsPublished = true;
            for (int i = 0; i < duelLockedParticipants.Count; i++)
            {
                DuelLockedParticipant entry = duelLockedParticipants[i];
                bool grantAlt = CoopPastDuelRules.ShouldGrantCultistAltCostume(
                    entry.Slot == coopPastDuelWinner, entry.IsCultist);
                if (entry.Slot == 0)
                    ApplyLocalCoopPastCultistRewardAndSave(grantAlt);
                else
                    PublishCoopPastCultistRewardToParticipant(entry.ParticipantId, grantAlt);
            }
        }

        private void TriggerCoopPastFinalSettlement()
        {
            if (IsClient || coopPastDuelCreditsTriggered) return;
            coopPastDuelCreditsTriggered = true;
            coopPastDuelPhase = CoopPastDuelWire.PhaseComplete;
            coopPastDuelFlags = (byte)(CoopPastDuelWire.FlagFinalDialogueHostDeadExempt | CoopPastDuelWire.FlagCreditsStarted);
            BroadcastHostCoopPastDuelState(true);
            ReleaseCoopPastDuelCamera();
            AlignCoopLivesAfterDuelExit();
            RequestVictorySettlement(3, nativeVictoryPage: false);
        }

        private IEnumerator WaitCoopPastRewardsThenExitCR(bool toFoyer)
        {
            uint startEpoch = sessionEpoch;
            float deadline = Time.unscaledTime + CoopPastDuelExitAckBudgetSeconds;
            int unconfirmed = 0;
            while (HasPendingCoopPastRewardAcks(out unconfirmed) && Time.unscaledTime < deadline)
            {
                if (!sessionStarted || sessionEpoch != startEpoch)
                {
                    coopPastExitWaitRoutine = null;
                    yield break;
                }
                yield return null;
            }
            coopPastExitWaitRoutine = null;
            if (!sessionStarted || sessionEpoch != startEpoch) yield break;
            if (unconfirmed > 0 && GameUIRoot.HasInstance && GameUIRoot.Instance != null
                && GameUIRoot.Instance.notificationController != null)
            {
                GameUIRoot.Instance.notificationController.DoCustomNotification(
                    MenuText("Save Confirmation Incomplete", "部分队友存档未确认"),
                    MenuText(unconfirmed + " player(s) have not confirmed save write.", unconfirmed + " 位队友尚未确认存档落盘。"),
                    null, -1);
            }
            if (toFoyer) RestartToFoyerInternal(true);
            else LeaveMultiplayerToMainMenuInternal(true);
        }

        // --- Wire Broadcast & Packet Handling ---

        private void BroadcastHostCoopPastDuelState(bool advanceSequence)
        {
            if (IsClient || !coopPastDuelActive || coopPastDuelRound == 0) return;
            if (advanceSequence || coopPastDuelSequence == 0u) coopPastDuelSequence++;
            byte[] pkt = CoopPastDuelWire.BuildState(
                coopPastDuelSequence, coopPastDuelRound, coopPastDuelAliveMask,
                coopPastDuelParticipantMask, coopPastDuelConnectedMask, coopPastDuelPhase,
                coopPastDuelPhase == CoopPastDuelWire.PhaseOutro || coopPastDuelPhase == CoopPastDuelWire.PhaseComplete
                    ? coopPastDuelWinner : CoopPastDuelWire.NoSlot,
                coopPastDuelFlags, coopPastDuelDialogueStep, coopPastDuelDialogueSpeaker,
                coopPastDuelOvertimeMask, ProtocolRevision);
            if (pkt != null) BroadcastWorldPacket(pkt);
        }

        private void HandleCoopPastDuelUplink(byte[] data, Peer connection)
        {
            if (IsClient || !hosting || !coopPastDuelActive || connection == null) return;
            CoopPastDuelWire.Packet pkt;
            if (!CoopPastDuelWire.TryRead(data, ProtocolRevision, out pkt)) return;
            if (pkt.Round != coopPastDuelRound) return;
            int senderSlot = connection.assignedSlot;
            if (pkt.Kind == CoopPastDuelWire.KindDialogueAdvance)
            {
                if (pkt.Attacker != senderSlot) return;
                TryHostAdvanceDialogue(senderSlot, pkt.Phase, pkt.DialogueStep);
                return;
            }
            if (pkt.Kind == CoopPastDuelWire.KindAttack)
            {
                bool validReporter = pkt.AttackKind == CoopPastDuelWire.AttackProjectile
                    ? (pkt.Target == senderSlot && pkt.Attacker != senderSlot && pkt.Attacker >= 0 && pkt.Attacker <= MaxPeers)
                    : (pkt.Attacker == senderSlot);
                if (coopPastDuelPhase != CoopPastDuelWire.PhaseFight || !validReporter) return;
                duelQueuedClientHits.Add(new DuelPendingHit
                {
                    Attacker = pkt.Attacker,
                    Target = pkt.Target,
                    ShotId = pkt.ShotId,
                    Damage = pkt.Damage,
                    DamageTypes = pkt.DamageTypes,
                    Direction = new Vector2(pkt.DirectionX, pkt.DirectionY),
                    HitPoint = new Vector2(pkt.HitX, pkt.HitY),
                    AttackKind = pkt.AttackKind,
                    HitStep = pkt.HitStep
                });
            }
        }

        private void HandleCoopPastDuel(byte[] data)
        {
            if (!IsClient) return;
            CoopPastDuelWire.Packet pkt;
            if (!CoopPastDuelWire.TryRead(data, ProtocolRevision, out pkt)) return;
            if (pkt.Kind == CoopPastDuelWire.KindClear)
            {
                ClearCoopPastDuel();
                return;
            }
            if (!IsCoopPastScene()) return;
            if (pkt.Kind == CoopPastDuelWire.KindHit)
            {
                if (!coopPastDuelActive || pkt.Round != coopPastDuelRound
                    || coopPastDuelPhase != CoopPastDuelWire.PhaseFight)
                    return;
                ulong hitKey = DuelHitDedupeKey(pkt.Attacker, pkt.Target, pkt.ShotId, pkt.HitStep);
                if (!duelConsumedHits.Add(hitKey)) return;
                if (pkt.Sequence > coopPastDuelSequence)
                {
                    coopPastDuelSequence = pkt.Sequence;
                    coopPastDuelAliveMask = pkt.AliveMask;
                    coopPastDuelParticipantMask = pkt.ParticipantMask;
                    coopPastDuelConnectedMask = pkt.ConnectedMask;
                    coopPastDuelSpectatorMask = pkt.SpectatorMask;
                }
                if (pkt.Target == mySlot)
                    ApplyLocalDuelDamage(pkt.Damage, new Vector2(pkt.DirectionX, pkt.DirectionY), (CoreDamageTypes)pkt.DamageTypes);
                else
                    TriggerRemoteHurtPresentation(pkt.Target);
                return;
            }
            if (pkt.Sequence <= coopPastDuelSequence) return;
            coopPastDuelSequence = pkt.Sequence;

            if (!coopPastDuelActive)
                BeginCoopPastDuel(UnityEngine.Object.FindObjectOfType<CoopPastController>());

            bool phaseChanged = pkt.Phase != coopPastDuelPhase;
            bool roundChanged = pkt.Round != coopPastDuelRound;
            bool dialogueChanged = pkt.DialogueStep != coopPastDuelDialogueStep || pkt.DialogueSpeaker != coopPastDuelDialogueSpeaker;

            coopPastDuelRound = pkt.Round;
            coopPastDuelAliveMask = pkt.AliveMask;
            coopPastDuelParticipantMask = pkt.ParticipantMask;
            coopPastDuelConnectedMask = pkt.ConnectedMask;
            coopPastDuelSpectatorMask = pkt.SpectatorMask;
            coopPastDuelFlags = pkt.Flags;
            coopPastDuelOvertimeMask = pkt.OvertimeMask;
            if (pkt.Winner != CoopPastDuelWire.NoSlot) coopPastDuelWinner = pkt.Winner;
            coopPastDuelDialogueStep = pkt.DialogueStep;
            coopPastDuelDialogueSpeaker = pkt.DialogueSpeaker;

            if (roundChanged && pkt.Round == 1)
                PlaceLocalPlayerAtSafeDuelSpawn(pkt.ParticipantMask);

            if (pkt.Phase == CoopPastDuelWire.PhaseIntro)
            {
                coopPastDuelPhase = CoopPastDuelWire.PhaseIntro;
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                if (gm != null && gm.PrimaryPlayer != null) SetCoopPastDuelInputLock(gm.PrimaryPlayer, true);
                if (phaseChanged || dialogueChanged)
                    ShowDuelDialogueLine(true, pkt.DialogueStep, pkt.DialogueSpeaker);
            }
            else if (pkt.Phase == CoopPastDuelWire.PhaseFight)
            {
                if (phaseChanged || roundChanged)
                {
                    bool isOvertime = (pkt.Flags & CoopPastDuelWire.FlagOvertimeReset) != 0;
                    EnterDuelPhaseFight(isOvertime, pkt.OvertimeMask);
                }
            }
            else if (pkt.Phase == CoopPastDuelWire.PhaseOutro)
            {
                coopPastDuelPhase = CoopPastDuelWire.PhaseOutro;
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                if (gm != null && gm.PrimaryPlayer != null) SetCoopPastDuelInputLock(gm.PrimaryPlayer, true);
                if (phaseChanged || dialogueChanged)
                    ShowDuelDialogueLine(false, pkt.DialogueStep, pkt.DialogueSpeaker);
            }
            else if (pkt.Phase == CoopPastDuelWire.PhaseComplete)
            {
                ClearDuelDialogueBox();
                coopPastDuelPhase = CoopPastDuelWire.PhaseComplete;
                coopPastDuelCreditsTriggered = true;
                ReleaseCoopPastDuelCamera();
                AlignCoopLivesAfterDuelExit();
            }
        }

        // --- Utility Helpers ---

        private bool TryGetDuelSlotPosition(int slot, out Vector2 position)
        {
            position = coopPastDuelArenaCenter;
            if (slot < 0 || slot > MaxPeers) return false;
            int localSlot = CoopPastLocalSlot();
            if (slot == localSlot)
            {
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                if (gm == null || gm.PrimaryPlayer == null) return false;
                position = gm.PrimaryPlayer.CenterPosition;
                return true;
            }
            return TryCoopPosition(slot, out position);
        }

        private static ulong DuelHitDedupeKey(int attacker, int target, uint shotId, uint hitStep)
        {
            ulong hi = ((ulong)(attacker & 0x3) << 62) | ((ulong)(target & 0x3) << 60) | ((ulong)(hitStep & 0xFFFFFFFu) << 32);
            return hi | shotId;
        }
    }
}
