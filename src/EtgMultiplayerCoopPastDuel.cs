using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const string CoopPastDuelInput = "etgm-coop-past-duel";
        private const float CoopPastDuelIntroSeconds = 1.5f;
        private const float CoopPastDuelOutroSeconds = 2f;
        private const float CoopPastDuelStateRepeatSeconds = 1f;

        private bool coopPastDuelActive;
        private byte coopPastDuelConnectedMask;
        private readonly bool[] coopPastDuelEliminated = new bool[4];
        private readonly int[] coopPastDuelMatches = new int[4];
        private int coopPastDuelSlotA = -1;
        private int coopPastDuelSlotB = -1;
        private int coopPastDuelWinner = -1;
        private int coopPastDuelFinalWinner = -1;
        private int coopPastDuelLastAttacker = -1;
        private int coopPastDuelLastTarget = -1;
        private ushort coopPastDuelRound;
        private byte coopPastDuelPhase = CoopPastDuelWire.PhaseWaiting;
        private uint coopPastDuelSequence;
        private float coopPastDuelPhaseStarted;
        private float coopPastDuelStateSentAt;
        private bool coopPastDuelFinalPending;
        private bool coopPastDuelSettlementRequested;
        private bool coopPastDuelIntroPresented;
        private bool coopPastDuelOutroPresented;
        private bool coopPastDuelLocalDeath;
        private bool coopPastDuelPendingLocalHit;
        private bool coopPastDuelPastConversationLocked;
        private readonly Dictionary<ulong, Vector2> coopPastDuelShotPositions = new Dictionary<ulong, Vector2>();
        private readonly HashSet<CoopPastDuelHitKey> coopPastDuelAcceptedHits =
            new HashSet<CoopPastDuelHitKey>();
        private bool coopPastDuelHasReceivedStateSequence;
        private uint coopPastDuelReceivedStateSequence;
        private bool coopPastDuelFinished;
        private bool coopPastDuelRoleSaved;
        private bool coopPastDuelSavedPreventDamage;
        private bool coopPastDuelSavedCollisions;
        private int coopPastDuelLocalSlot = -1;
        private long coopPastDuelHitsAuthorized;
        private long coopPastDuelHitsApplied;
        private long coopPastDuelStatesSent;

        private struct CoopPastDuelHitKey : IEquatable<CoopPastDuelHitKey>
        {
            public ushort Round;
            public uint ShotId;
            public byte Attacker;
            public byte Target;

            public bool Equals(CoopPastDuelHitKey other)
            {
                return Round == other.Round && ShotId == other.ShotId
                    && Attacker == other.Attacker && Target == other.Target;
            }

            public override bool Equals(object value)
            {
                return value is CoopPastDuelHitKey && Equals((CoopPastDuelHitKey)value);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = 17;
                    hash = hash * 31 + Round;
                    hash = hash * 31 + (int)ShotId;
                    hash = hash * 31 + Attacker;
                    hash = hash * 31 + Target;
                    return hash;
                }
            }
        }

        private void InstallCoopPastDuelHooks(Harmony harmony)
        {
            MethodInfo start = AccessTools.Method(typeof(CoopPastController), "Start");
            MethodInfo update = AccessTools.Method(typeof(CoopPastController), "Update");
            MethodInfo intro = AccessTools.Method(typeof(CoopPastController), "HandleIntro");
            MethodInfo outro = AccessTools.Method(typeof(CoopPastController), "HandleOutro");
            if (start == null || update == null || intro == null || outro == null)
                throw new MissingMethodException("CoopPastController native lifecycle");
            harmony.Patch(start, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin)
                .GetMethod("CoopPastDuelStartPrefix", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)));
            harmony.Patch(update, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin)
                .GetMethod("CoopPastDuelUpdatePrefix", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)));
            harmony.Patch(intro, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin)
                .GetMethod("CoopPastDuelIntroPrefix", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)));
            harmony.Patch(outro, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin)
                .GetMethod("CoopPastDuelOutroPrefix", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)));
            LogBoth("CoopPast duel native lifecycle hooks applied.");
        }

        public static bool CoopPastDuelStartPrefix(CoopPastController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.CoopPastDuelSuppressNative()) return true;
            if (plugin.hosting) __instance.StartCoroutine(ShareCoopPastArrival());
            return false;
        }

        private static IEnumerator ShareCoopPastArrival()
        {
            yield return null;
            SetSharedBossFlag(GameStatsManager.Instance, GungeonFlags.COOP_PAST_REACHED, true);
            SetSharedBossFlag(GameStatsManager.Instance, GungeonFlags.ITEMSPECIFIC_SUNLIGHT_SPEAR_UNLOCK, true);
        }

        public static bool CoopPastDuelUpdatePrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.CoopPastDuelSuppressNative();
        }

        public static bool CoopPastDuelIntroPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.CoopPastDuelSuppressNative();
        }

        public static bool CoopPastDuelOutroPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.CoopPastDuelSuppressNative();
        }

        private bool CoopPastDuelSuppressNative()
        {
            return sessionStarted && (hosting || IsClient)
                && CoopPastDuelSceneActive();
        }

        private bool CoopPastDuelSceneActive()
        {
            if (!sessionStarted || (!hosting && !IsClient)) return false;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsFoyer || gm.IsLoadingLevel || gm.PrimaryPlayer == null) return false;
            if (currentFloorDescriptor != null
                && string.Equals(currentFloorDescriptor.scene, "fs_coop", StringComparison.Ordinal)) return true;
            return GameManager.IsCoopPast
                && gm.CurrentLevelOverrideState == GameManager.LevelOverrideState.CHARACTER_PAST;
        }

        private void TickCoopPastDuel()
        {
            if (!CoopPastDuelSceneActive())
            {
                if (coopPastDuelActive) ClearCoopPastDuel();
                return;
            }
            GameManager.PVP_ENABLED = false;
            if (IsClient)
            {
                TickCoopPastDuelClient();
                return;
            }
            TickCoopPastDuelHost();
        }

        private void TickCoopPastDuelClient()
        {
            if (!coopPastDuelActive) return;
            CoopPastDuelApplyLocalRole();
        }

        private void TickCoopPastDuelHost()
        {
            float now = Time.unscaledTime;
            if (!coopPastDuelActive)
            {
                if (coopPastDuelFinished) return;
                if (!CoopPastDuelBegin()) return;
            }
            byte connected = CoopPastDuelConnectedMask();
            if (connected != coopPastDuelConnectedMask)
            {
                coopPastDuelConnectedMask = connected;
                CoopPastDuelRefreshAliveMask();
                if (coopPastDuelFinished)
                {
                    CoopPastDuelCompleteFinal();
                    return;
                }
                if (coopPastDuelSlotA < 0 || coopPastDuelSlotB < 0
                    || (connected & (1 << coopPastDuelSlotA)) == 0
                    || (connected & (1 << coopPastDuelSlotB)) == 0)
                    CoopPastDuelWinnerOnDisconnect();
                CoopPastDuelBroadcastState();
            }
            if (coopPastDuelPhase == CoopPastDuelWire.PhaseIntro)
            {
                if (!coopPastDuelIntroPresented)
                {
                    coopPastDuelIntroPresented = true;
                    CoopPastDuelPresentIntro();
                }
                if (now - coopPastDuelPhaseStarted >= CoopPastDuelIntroSeconds)
                {
                    CoopPastDuelUnlockPastConversation();
                    coopPastDuelPhase = CoopPastDuelWire.PhaseFight;
                    coopPastDuelPhaseStarted = now;
                    CoopPastDuelBroadcastState();
                    CoopPastDuelApplyLocalRole();
                }
            }
            else if (coopPastDuelPhase == CoopPastDuelWire.PhaseFight)
            {
                CoopPastDuelApplyLocalRole();
                CoopPastDuelScanHostHits();
                if (coopPastDuelWinner < 0) CoopPastDuelResolveWinner();
            }
            else if (coopPastDuelPhase == CoopPastDuelWire.PhaseOutro)
            {
                if (!coopPastDuelOutroPresented)
                {
                    coopPastDuelOutroPresented = true;
                    CoopPastDuelPresentOutro();
                }
                if (now - coopPastDuelPhaseStarted >= CoopPastDuelOutroSeconds)
                {
                    if (coopPastDuelFinalPending)
                    {
                        CoopPastDuelCompleteFinal();
                    }
                    else CoopPastDuelBeginNextMatch();
                }
            }
            if (now - coopPastDuelStateSentAt >= CoopPastDuelStateRepeatSeconds
                && coopPastDuelPhase != CoopPastDuelWire.PhaseWaiting
                && coopPastDuelPhase != CoopPastDuelWire.PhaseComplete)
                CoopPastDuelBroadcastState();
        }

        private bool CoopPastDuelBegin()
        {
            coopPastDuelConnectedMask = CoopPastDuelConnectedMask();
            if (CoopPastDuelRules.BitCount(coopPastDuelConnectedMask) < 2) return false;
            coopPastDuelActive = true;
            for (int slot = 0; slot < 4; slot++)
            {
                coopPastDuelEliminated[slot] = false;
                coopPastDuelMatches[slot] = 0;
            }
            coopPastDuelRound = 1;
            coopPastDuelWinner = -1;
            coopPastDuelFinalWinner = -1;
            coopPastDuelFinished = false;
            coopPastDuelSlotA = -1;
            coopPastDuelSlotB = -1;
            if (!CoopPastDuelChoosePair()) return false;
            coopPastDuelPhase = CoopPastDuelWire.PhaseIntro;
            coopPastDuelPhaseStarted = Time.unscaledTime;
            coopPastDuelIntroPresented = false;
            coopPastDuelOutroPresented = false;
            coopPastDuelAcceptedHits.Clear();
            coopPastDuelShotPositions.Clear();
            CoopPastDuelBroadcastState();
            CoopPastDuelApplyLocalRole();
            return true;
        }

        private bool CoopPastDuelChoosePair()
        {
            List<int> alive = new List<int>();
            for (int slot = 0; slot < 4; slot++)
                if ((coopPastDuelConnectedMask & (1 << slot)) != 0 && !coopPastDuelEliminated[slot])
                    alive.Add(slot);
            int slotA;
            int slotB;
            if (!CoopPastDuelRules.ChoosePair(alive.ToArray(), coopPastDuelMatches, out slotA, out slotB))
                return false;
            coopPastDuelSlotA = slotA;
            coopPastDuelSlotB = slotB;
            coopPastDuelWinner = -1;
            coopPastDuelLastAttacker = -1;
            coopPastDuelLastTarget = -1;
            return true;
        }

        private void CoopPastDuelBeginNextMatch()
        {
            if (!CoopPastDuelChoosePair())
            {
                coopPastDuelFinalPending = true;
                int winner = CoopPastDuelAliveWinner();
                if (winner < 0)
                {
                    CoopPastDuelCompleteFinal();
                    return;
                }
                CoopPastDuelFinalizeWinner(winner);
                return;
            }
            coopPastDuelRound++;
            coopPastDuelWinner = -1;
            coopPastDuelPhase = CoopPastDuelWire.PhaseIntro;
            coopPastDuelPhaseStarted = Time.unscaledTime;
            coopPastDuelIntroPresented = false;
            coopPastDuelOutroPresented = false;
            coopPastDuelFinalPending = false;
            coopPastDuelAcceptedHits.Clear();
            coopPastDuelShotPositions.Clear();
            CoopPastDuelBroadcastState();
            CoopPastDuelApplyLocalRole();
        }

        private void CoopPastDuelResolveWinner()
        {
            if (coopPastDuelSlotA < 0 || coopPastDuelSlotB < 0) return;
            bool deadA = CoopPastDuelSlotDead(coopPastDuelSlotA);
            bool deadB = CoopPastDuelSlotDead(coopPastDuelSlotB);
            if (!deadA && !deadB) return;
            if (deadA && deadB)
            {
                coopPastDuelMatches[coopPastDuelSlotA]++;
                coopPastDuelMatches[coopPastDuelSlotB]++;
                coopPastDuelEliminated[coopPastDuelSlotA] = true;
                coopPastDuelEliminated[coopPastDuelSlotB] = true;
                coopPastDuelWinner = CoopPastDuelAliveWinner();
                if (coopPastDuelWinner < 0)
                {
                    coopPastDuelFinalPending = true;
                    CoopPastDuelCompleteFinal();
                    LogBoth("CoopPast duel double knockout round=" + coopPastDuelRound);
                    return;
                }
                coopPastDuelFinalPending = CoopPastDuelAliveCount() <= 1;
                if (coopPastDuelFinalPending)
                {
                    coopPastDuelFinalWinner = coopPastDuelWinner;
                }
                else coopPastDuelWinner = -1;
                CoopPastDuelEnterOutro();
                LogBoth("CoopPast duel double knockout advance=" + coopPastDuelWinner
                    + " round=" + coopPastDuelRound + " final=" + coopPastDuelFinalPending);
                return;
            }
            int winner = CoopPastDuelRules.ChooseWinner(coopPastDuelSlotA, coopPastDuelSlotB,
                deadA, deadB, coopPastDuelLastAttacker, coopPastDuelLastTarget);
            if (winner < 0) return;
            coopPastDuelMatches[coopPastDuelSlotA]++;
            coopPastDuelMatches[coopPastDuelSlotB]++;
            int loser = winner == coopPastDuelSlotA ? coopPastDuelSlotB : coopPastDuelSlotA;
            coopPastDuelEliminated[loser] = true;
            if (CoopPastDuelAliveCount() <= 1)
            {
                int aliveWinner = CoopPastDuelAliveWinner();
                CoopPastDuelFinalizeWinner(aliveWinner < 0 ? winner : aliveWinner);
                return;
            }
            coopPastDuelWinner = winner;
            CoopPastDuelEnterOutro();
            LogBoth("CoopPast duel winner=" + coopPastDuelWinner + " round=" + coopPastDuelRound
                + " pair=" + coopPastDuelSlotA + "/" + coopPastDuelSlotB + " final=" + coopPastDuelFinalPending);
        }

        private void CoopPastDuelFinalizeWinner(int winner)
        {
            coopPastDuelFinalWinner = winner;
            coopPastDuelWinner = winner;
            coopPastDuelFinalPending = true;
            CoopPastDuelEnterOutro();
            LogBoth("CoopPast duel winner=" + coopPastDuelWinner + " round=" + coopPastDuelRound
                + " pair=" + coopPastDuelSlotA + "/" + coopPastDuelSlotB + " final=true");
        }

        private void CoopPastDuelEnterOutro()
        {
            coopPastDuelPhase = CoopPastDuelWire.PhaseOutro;
            coopPastDuelPhaseStarted = Time.unscaledTime;
            coopPastDuelOutroPresented = false;
            if (coopPastDuelWinner >= 0)
            {
                byte[] packet = CoopPastDuelWire.BuildWinner(++coopPastDuelSequence, coopPastDuelRound,
                    coopPastDuelSlotA, coopPastDuelSlotB, coopPastDuelConnectedMask, coopPastDuelWinner,
                    WireProtocol.Revision);
                if (packet != null) CoopPastDuelBroadcast(packet);
            }
            else
            {
                CoopPastDuelBroadcastState();
            }
            CoopPastDuelApplyLocalRole();
        }

        private void CoopPastDuelCompleteFinal()
        {
            coopPastDuelPhase = CoopPastDuelWire.PhaseComplete;
            coopPastDuelFinalPending = true;
            coopPastDuelFinished = true;
            coopPastDuelWinner = coopPastDuelFinalWinner;
            coopPastDuelConnectedMask = CoopPastDuelConnectedMask();
            if (coopPastDuelFinalWinner >= 0)
            {
                byte[] finalPacket = CoopPastDuelWire.BuildState(++coopPastDuelSequence, coopPastDuelRound,
                    coopPastDuelSlotA, coopPastDuelSlotB, coopPastDuelConnectedMask,
                    CoopPastDuelWire.PhaseComplete, coopPastDuelFinalWinner, WireProtocol.Revision);
                if (finalPacket != null) CoopPastDuelBroadcast(finalPacket);
                if (!IsClient && hosting && TryAdvanceToNextQueuedPast()) return;
                CoopPastDuelRequestSettlement();
                return;
            }
            byte[] noChampionPacket = CoopPastDuelWire.BuildState(++coopPastDuelSequence, coopPastDuelRound,
                coopPastDuelSlotA, coopPastDuelSlotB, coopPastDuelConnectedMask,
                CoopPastDuelWire.PhaseComplete, CoopPastDuelWire.NoSlot, WireProtocol.Revision);
            if (noChampionPacket != null) CoopPastDuelBroadcast(noChampionPacket);
            if (!IsClient && hosting && TryAdvanceToNextQueuedPast()) return;
            CoopPastDuelRequestSettlement();
        }

        private void CoopPastDuelWinnerOnDisconnect()
        {
            if (coopPastDuelSlotA < 0 || coopPastDuelSlotB < 0) return;
            bool slotAConnected = (coopPastDuelConnectedMask & (1 << coopPastDuelSlotA)) != 0;
            bool slotBConnected = (coopPastDuelConnectedMask & (1 << coopPastDuelSlotB)) != 0;
            int winner = slotAConnected && !slotBConnected ? coopPastDuelSlotA
                : slotBConnected && !slotAConnected ? coopPastDuelSlotB : -1;
            if (winner >= 0)
                coopPastDuelEliminated[winner == coopPastDuelSlotA ? coopPastDuelSlotB : coopPastDuelSlotA] = true;
            coopPastDuelMatches[coopPastDuelSlotA]++;
            coopPastDuelMatches[coopPastDuelSlotB]++;
            coopPastDuelWinner = -1;
            coopPastDuelFinalPending = CoopPastDuelAliveCount() <= 1;
            if (coopPastDuelFinalPending)
            {
                int aliveWinner = CoopPastDuelAliveWinner();
                if (aliveWinner >= 0) CoopPastDuelFinalizeWinner(aliveWinner);
                else CoopPastDuelCompleteFinal();
                return;
            }
            CoopPastDuelBeginNextMatch();
        }

        private void CoopPastDuelRefreshAliveMask()
        {
            for (int slot = 0; slot < 4; slot++)
                if ((coopPastDuelConnectedMask & (1 << slot)) == 0)
                    coopPastDuelEliminated[slot] = true;
        }

        private int CoopPastDuelAliveCount()
        {
            int count = 0;
            for (int slot = 0; slot < 4; slot++)
                if ((coopPastDuelConnectedMask & (1 << slot)) != 0 && !coopPastDuelEliminated[slot])
                    count++;
            return count;
        }

        private int CoopPastDuelAliveWinner()
        {
            for (int slot = 0; slot < 4; slot++)
                if ((coopPastDuelConnectedMask & (1 << slot)) != 0 && !coopPastDuelEliminated[slot])
                    return slot;
            return -1;
        }

        private byte CoopPastDuelConnectedMask()
        {
            byte mask = 0;
            GameManager gm = GameManager.Instance;
            if (gm != null && gm.PrimaryPlayer != null) mask |= 1;
            foreach (Peer peer in peers.Values)
            {
                if (peer.assignedSlot <= 0 || peer.assignedSlot > MaxPeers
                    || peer.lastRx >= PeerTimeout || peer.recoveryRequired) continue;
                mask = (byte)(mask | (1 << peer.assignedSlot));
            }
            return mask;
        }

        private void CoopPastDuelBroadcastState()
        {
            byte winner = coopPastDuelPhase == CoopPastDuelWire.PhaseOutro
                || coopPastDuelPhase == CoopPastDuelWire.PhaseComplete
                ? (byte)coopPastDuelWinner : CoopPastDuelWire.NoSlot;
            byte[] packet = CoopPastDuelWire.BuildState(++coopPastDuelSequence, coopPastDuelRound,
                coopPastDuelSlotA, coopPastDuelSlotB, coopPastDuelConnectedMask, coopPastDuelPhase,
                winner, WireProtocol.Revision);
            if (packet == null) return;
            CoopPastDuelBroadcast(packet);
            coopPastDuelStateSentAt = Time.unscaledTime;
            coopPastDuelStatesSent++;
        }

        private void CoopPastDuelBroadcast(byte[] packet)
        {
            byte[] wrapped = WrapWorldPacket(packet);
            if (wrapped != null) BroadcastPacket(wrapped);
        }

        private void HandleCoopPastDuel(byte[] data)
        {
            CoopPastDuelWire.Packet packet;
            if (!CoopPastDuelWire.TryRead(data, WireProtocol.Revision, out packet)) return;
            if (packet.Kind == CoopPastDuelWire.KindHit)
            {
                if (!IsClient || !coopPastDuelActive || coopPastDuelPhase != CoopPastDuelWire.PhaseFight
                    || packet.Round != coopPastDuelRound || packet.SlotA != coopPastDuelSlotA
                    || packet.SlotB != coopPastDuelSlotB || packet.Target != mySlot) return;
                CoopPastDuelHitKey key = new CoopPastDuelHitKey {
                    Round = packet.Round, ShotId = packet.ShotId,
                    Attacker = packet.Attacker, Target = packet.Target
                };
                if (coopPastDuelAcceptedHits.Contains(key)) return;
                if (CoopPastDuelApplyAuthorizedHit(packet)) coopPastDuelAcceptedHits.Add(key);
                return;
            }
            if (packet.Kind == CoopPastDuelWire.KindClear)
            {
                ClearCoopPastDuel();
                return;
            }
            if (IsClient)
            {
                if (packet.Kind == CoopPastDuelWire.KindState || packet.Kind == CoopPastDuelWire.KindWinner)
                {
                    if (coopPastDuelHasReceivedStateSequence
                        && unchecked((int)(packet.Sequence - coopPastDuelReceivedStateSequence)) <= 0) return;
                    coopPastDuelHasReceivedStateSequence = true;
                    coopPastDuelReceivedStateSequence = packet.Sequence;
                }
                coopPastDuelActive = true;
                coopPastDuelFinished = packet.Phase == CoopPastDuelWire.PhaseComplete;
                coopPastDuelConnectedMask = packet.ConnectedMask;
                coopPastDuelSlotA = packet.SlotA;
                coopPastDuelSlotB = packet.SlotB;
                coopPastDuelRound = packet.Round;
                if (packet.Kind == CoopPastDuelWire.KindState)
                {
                    byte priorPhase = coopPastDuelPhase;
                    coopPastDuelPhase = packet.Phase;
                    coopPastDuelWinner = packet.Winner == CoopPastDuelWire.NoSlot ? -1 : packet.Winner;
                    if (packet.Phase == CoopPastDuelWire.PhaseComplete)
                        coopPastDuelFinalWinner = coopPastDuelWinner;
                    coopPastDuelPhaseStarted = Time.unscaledTime;
                    coopPastDuelIntroPresented = false;
                    coopPastDuelOutroPresented = false;
                    if (packet.Phase == CoopPastDuelWire.PhaseIntro
                        && priorPhase != CoopPastDuelWire.PhaseIntro)
                    {
                        CoopPastDuelUnlockPastConversation();
                        CoopPastDuelPresentIntro();
                    }
                    else if ((packet.Phase == CoopPastDuelWire.PhaseOutro
                        || packet.Phase == CoopPastDuelWire.PhaseComplete)
                        && priorPhase != CoopPastDuelWire.PhaseOutro
                        && priorPhase != CoopPastDuelWire.PhaseComplete)
                    {
                        CoopPastDuelUnlockPastConversation();
                        CoopPastDuelPresentOutro();
                    }
                    else if ((packet.Phase == CoopPastDuelWire.PhaseFight
                        || packet.Phase == CoopPastDuelWire.PhaseComplete)
                        && priorPhase != packet.Phase)
                        CoopPastDuelUnlockPastConversation();
                    CoopPastDuelApplyLocalRole();
                }
                else if (packet.Kind == CoopPastDuelWire.KindWinner)
                {
                    byte priorPhase = coopPastDuelPhase;
                    coopPastDuelPhase = CoopPastDuelWire.PhaseOutro;
                    coopPastDuelWinner = packet.Winner;
                    coopPastDuelFinished = false;
                    coopPastDuelPhaseStarted = Time.unscaledTime;
                    coopPastDuelOutroPresented = false;
                    if (priorPhase != CoopPastDuelWire.PhaseOutro
                        && priorPhase != CoopPastDuelWire.PhaseComplete)
                    {
                        CoopPastDuelUnlockPastConversation();
                        CoopPastDuelPresentOutro();
                    }
                    CoopPastDuelApplyLocalRole();
                }
            }
        }

        private bool CoopPastDuelApplyAuthorizedHit(CoopPastDuelWire.Packet packet)
        {
            if (!coopPastDuelActive || coopPastDuelPhase != CoopPastDuelWire.PhaseFight
                || packet.Target != mySlot || packet.Round != coopPastDuelRound
                || coopPastDuelLocalDeath) return false;
            GameManager gm = GameManager.Instance;
            PlayerController player = gm == null ? null : gm.PrimaryPlayer;
            if (player == null || player.healthHaver == null || player.healthHaver.IsDead) return false;
            CoopPastDuelApplyDamage(player, packet.Damage, packet.DamageTypes,
                new Vector2(packet.DirectionX, packet.DirectionY));
            coopPastDuelHitsApplied++;
            return true;
        }

        private void CoopPastDuelApplyDamage(PlayerController player, float damage, int damageTypes,
            Vector2 direction)
        {
            coopPastDuelPendingLocalHit = true;
            try
            {
                player.healthHaver.ApplyDamage(damage, direction, "etgm-coop-past-duel",
                    (CoreDamageTypes)damageTypes, DamageCategory.Normal, false, null, false);
            }
            finally
            {
                coopPastDuelPendingLocalHit = false;
            }
            if (player.healthHaver.IsDead) coopPastDuelLocalDeath = true;
        }

        internal bool CoopPastDuelClaimsDeath(PlayerController player)
        {
            if (!coopPastDuelPendingLocalHit || !coopPastDuelActive
                || coopPastDuelPhase != CoopPastDuelWire.PhaseFight
                || player == null || GameManager.Instance.PrimaryPlayer != player
                || (mySlot != coopPastDuelSlotA && mySlot != coopPastDuelSlotB)) return false;
            coopPastDuelLocalDeath = true;
            coopPastDuelPendingLocalHit = false;
            return true;
        }

        private bool CoopPastDuelSlotDead(int slot)
        {
            if (slot == (IsClient ? mySlot : 0))
            {
                if (coopPastDuelLocalDeath) return true;
                GameManager gm = GameManager.Instance;
                return gm == null || gm.PrimaryPlayer == null || gm.PrimaryPlayer.healthHaver == null
                    || gm.PrimaryPlayer.healthHaver.IsDead;
            }
            PlayerVitals vitals;
            return playerVitals.TryGetValue(slot, out vitals)
                && ((vitals.flags & 1) != 0 || (vitals.health <= 0f && vitals.armor <= 0f));
        }

        private void CoopPastDuelScanHostHits()
        {
            if (coopPastDuelSlotA < 0 || coopPastDuelSlotB < 0) return;
            foreach (KeyValuePair<Projectile, PlayerShot> entry in localPlayerShots)
            {
                PlayerShot shot = entry.Value;
                if (shot == null || shot.frame == null) continue;
                int attacker = shot.ownerLease != null ? shot.ownerLease.slot : shot.frame.owner;
                CoopPastDuelScanShot(attacker, shot, true);
            }
            foreach (KeyValuePair<ulong, PlayerShot> entry in teammateShots)
            {
                PlayerShot shot = entry.Value;
                if (shot == null || shot.frame == null) continue;
                CoopPastDuelScanShot(shot.frame.owner, shot, false);
            }
        }

        private void CoopPastDuelScanShot(int attacker, PlayerShot shot, bool local)
        {
            if (attacker != coopPastDuelSlotA && attacker != coopPastDuelSlotB) return;
            if (CoopPastDuelSlotDead(attacker)) return;
            int target = attacker == coopPastDuelSlotA ? coopPastDuelSlotB : coopPastDuelSlotA;
            if (target < 0 || target == attacker || CoopPastDuelSlotDead(target)) return;
            Vector2 current = CoopPastDuelShotPosition(shot, local);
            if (!IsFinite(current.x) || !IsFinite(current.y)) return;
            ulong shotKey = ((ulong)(uint)attacker << 32) | shot.frame.id;
            Vector2 previous;
            if (!coopPastDuelShotPositions.TryGetValue(shotKey, out previous)) previous = current;
            coopPastDuelShotPositions[shotKey] = current;
            Vector2 center;
            float halfWidth;
            float halfHeight;
            if (!CoopPastDuelTargetBox(target, out center, out halfWidth, out halfHeight)) return;
            if (!CoopPastDuelRules.SegmentHitsBox(previous.x, previous.y, current.x, current.y,
                center.x, center.y, halfWidth, halfHeight)) return;
            CoopPastDuelHitKey hitKey = new CoopPastDuelHitKey {
                Round = coopPastDuelRound, ShotId = shot.frame.id,
                Attacker = (byte)attacker, Target = (byte)target
            };
            float damage;
            int damageTypes;
            if (!CoopPastDuelShotDamage(shot, local, out damage, out damageTypes) || damage <= 0f) return;
            Vector2 direction = center - current;
            if (direction.sqrMagnitude > 0.000001f) direction.Normalize();
            else direction = Vector2.zero;
            byte[] packet = CoopPastDuelWire.BuildHit(++coopPastDuelSequence, coopPastDuelRound,
                coopPastDuelSlotA, coopPastDuelSlotB, coopPastDuelConnectedMask, attacker, target,
                shot.frame.id, damage, damageTypes, direction.x, direction.y, center.x, center.y,
                WireProtocol.Revision);
            if (packet == null) return;
            if (!coopPastDuelAcceptedHits.Add(hitKey)) return;
            coopPastDuelLastAttacker = attacker;
            coopPastDuelLastTarget = target;
            coopPastDuelHitsAuthorized++;
            if (target == 0)
            {
                GameManager gm = GameManager.Instance;
                PlayerController player = gm == null ? null : gm.PrimaryPlayer;
                if (player != null && player.healthHaver != null && !player.healthHaver.IsDead)
                    CoopPastDuelApplyDamage(player, damage, damageTypes, direction);
            }
            else
            {
                Peer peer = FindPeerBySlot(target);
                if (peer != null) SendWorldPacket(packet, peer.handle);
            }
        }

        private Vector2 CoopPastDuelShotPosition(PlayerShot shot, bool local)
        {
            if (local && shot.frame.projectile != null)
                return shot.frame.projectile.transform.position;
            return shot.frame.position;
        }

        private bool CoopPastDuelShotDamage(PlayerShot shot, bool local, out float damage,
            out int damageTypes)
        {
            damage = 0f;
            damageTypes = 0;
            if (shot.frame.kind == CompatShotShell.Kind) return false; // No contact template for a neutral visual.
            if (local && shot.frame.projectile != null && shot.frame.projectile.baseData != null)
            {
                damage = shot.frame.projectile.baseData.damage;
                damageTypes = (int)shot.frame.projectile.damageTypes;
                return IsFinite(damage) && damage > 0f;
            }
            Projectile prefab = ResolvePlayerShotPrefab(shot.frame);
            if (prefab == null || prefab.baseData == null) return false;
            damage = prefab.baseData.damage;
            damageTypes = (int)prefab.damageTypes;
            return IsFinite(damage) && damage > 0f;
        }

        private bool CoopPastDuelTargetBox(int slot, out Vector2 center, out float halfWidth,
            out float halfHeight)
        {
            center = Vector2.zero;
            halfWidth = 0f;
            halfHeight = 0f;
            if (!TryCoopPosition(slot, out center)) return false;
            if (slot == (IsClient ? mySlot : 0))
            {
                GameManager gm = GameManager.Instance;
                PlayerController player = gm == null ? null : gm.PrimaryPlayer;
                if (player == null || player.specRigidbody == null
                    || player.specRigidbody.HitboxPixelCollider == null) return false;
                Vector2 size = player.specRigidbody.HitboxPixelCollider.UnitDimensions;
                halfWidth = size.x * 0.5f;
                halfHeight = size.y * 0.5f;
                return halfWidth > 0f && halfHeight > 0f;
            }
            PlayerVitals vitals;
            if (!playerVitals.TryGetValue(slot, out vitals)) return false;
            halfWidth = vitals.hitboxSize.x * 0.5f;
            halfHeight = vitals.hitboxSize.y * 0.5f;
            return halfWidth > 0f && halfHeight > 0f;
        }

        private void CoopPastDuelApplyLocalRole()
        {
            if (!coopPastDuelActive) return;
            GameManager gm = GameManager.Instance;
            PlayerController player = gm == null ? null : gm.PrimaryPlayer;
            if (player == null) return;
            int slot = IsClient ? mySlot : 0;
            bool duelist = coopPastDuelPhase == CoopPastDuelWire.PhaseFight
                && (slot == coopPastDuelSlotA || slot == coopPastDuelSlotB);
            bool dead = duelist && CoopPastDuelSlotDead(slot);
            bool spectator = !duelist || dead || coopPastDuelPhase == CoopPastDuelWire.PhaseOutro
                || coopPastDuelPhase == CoopPastDuelWire.PhaseComplete;
            if (spectator)
            {
                if (!coopPastDuelRoleSaved)
                {
                    coopPastDuelRoleSaved = true;
                    coopPastDuelSavedPreventDamage = player.healthHaver != null
                        && player.healthHaver.PreventAllDamage;
                    coopPastDuelSavedCollisions = player.specRigidbody != null
                        && player.specRigidbody.CollideWithOthers;
                }
                player.SetInputOverride(CoopPastDuelInput);
                player.ToggleGunRenderers(false, CoopPastDuelInput);
                player.ToggleHandRenderers(false, CoopPastDuelInput);
                if (player.healthHaver != null) player.healthHaver.PreventAllDamage = true;
                if (player.specRigidbody != null)
                {
                    player.specRigidbody.Velocity = Vector2.zero;
                    player.specRigidbody.CollideWithOthers = false;
                }
            }
            else
            {
                player.ClearInputOverride(CoopPastDuelInput);
                player.ToggleGunRenderers(true, CoopPastDuelInput);
                player.ToggleHandRenderers(true, CoopPastDuelInput);
                if (coopPastDuelRoleSaved)
                {
                    if (player.healthHaver != null)
                        player.healthHaver.PreventAllDamage = coopPastDuelSavedPreventDamage;
                    if (player.specRigidbody != null)
                    {
                        player.specRigidbody.CollideWithOthers = coopPastDuelSavedCollisions;
                        if (coopPastDuelSavedCollisions) OnCoopPastDuelPlayerRestored(player.specRigidbody);
                    }
                    coopPastDuelRoleSaved = false;
                }
            }
            if (slot != coopPastDuelLocalSlot)
            {
                coopPastDuelLocalSlot = slot;
                coopPastDuelLocalDeath = player.healthHaver != null && player.healthHaver.IsDead;
            }
        }

        private void CoopPastDuelPresentIntro()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.PrimaryPlayer == null) return;
            if (Pixelator.Instance != null) Pixelator.Instance.TriggerPastFadeIn();
            Vector2 center;
            if (CoopPastDuelPairCenter(out center))
            {
                PastCameraUtility.LockConversation(center);
                coopPastDuelPastConversationLocked = true;
            }
            if (!IsClient || mySlot == coopPastDuelSlotA || mySlot == coopPastDuelSlotB)
            {
                Vector2 other;
                int otherSlot = mySlot == coopPastDuelSlotA ? coopPastDuelSlotB : coopPastDuelSlotA;
                if (TryCoopPosition(otherSlot, out other))
                {
                    Vector2 direction = other - (Vector2)gm.PrimaryPlayer.transform.position;
                    if (direction.sqrMagnitude > 0.000001f)
                        gm.PrimaryPlayer.ForceIdleFacePoint(direction.normalized);
                }
            }
            if (gm.DungeonMusicController != null && gm.Dungeon != null)
                gm.DungeonMusicController.SwitchToBossMusic("Play_MUS_Boss_Theme_Beholster",
                    gm.Dungeon.gameObject);
        }

        private void CoopPastDuelPresentOutro()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.PrimaryPlayer == null) return;
            gm.PrimaryPlayer.SetInputOverride(CoopPastDuelInput);
            if (Pixelator.Instance != null) Pixelator.Instance.FadeToBlack(1f);
            int slot = IsClient ? mySlot : 0;
            if (slot == coopPastDuelWinner && !gm.PrimaryPlayer.healthHaver.IsDead)
            {
                int other = coopPastDuelWinner == coopPastDuelSlotA ? coopPastDuelSlotB : coopPastDuelSlotA;
                Vector2 otherCenter;
                if (TryCoopPosition(other, out otherCenter))
                {
                    Vector2 direction = otherCenter - (Vector2)gm.PrimaryPlayer.transform.position;
                    if (direction.sqrMagnitude > 0.000001f)
                        gm.PrimaryPlayer.ForceIdleFacePoint(direction.normalized);
                }
            }
        }

        private void CoopPastDuelUnlockPastConversation()
        {
            if (!coopPastDuelPastConversationLocked) return;
            PastCameraUtility.UnlockConversation();
            coopPastDuelPastConversationLocked = false;
        }

        private bool CoopPastDuelPairCenter(out Vector2 center)
        {
            center = Vector2.zero;
            Vector2 positionA;
            Vector2 positionB;
            if (!TryCoopPosition(coopPastDuelSlotA, out positionA)
                || !TryCoopPosition(coopPastDuelSlotB, out positionB))
                return false;
            center = (positionA + positionB) * 0.5f;
            return IsFinite(center.x) && IsFinite(center.y);
        }

        private void CoopPastDuelRequestSettlement()
        {
            if (coopPastDuelSettlementRequested) return;
            coopPastDuelSettlementRequested = true;
            RequestVictorySettlement(3);
            LogBoth("CoopPast duel complete winner=" + coopPastDuelWinner
                + " round=" + coopPastDuelRound + " hits=" + coopPastDuelHitsAuthorized
                + " applied=" + coopPastDuelHitsApplied);
        }

        private void ClearCoopPastDuel()
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm == null ? null : gm.PrimaryPlayer;
            CoopPastDuelUnlockPastConversation();
            if (player != null)
            {
                player.ClearInputOverride(CoopPastDuelInput);
                player.ToggleGunRenderers(true, CoopPastDuelInput);
                player.ToggleHandRenderers(true, CoopPastDuelInput);
                if (coopPastDuelRoleSaved)
                {
                    if (player.healthHaver != null)
                        player.healthHaver.PreventAllDamage = coopPastDuelSavedPreventDamage;
                    if (player.specRigidbody != null)
                    {
                        player.specRigidbody.CollideWithOthers = coopPastDuelSavedCollisions;
                        if (coopPastDuelSavedCollisions) OnCoopPastDuelPlayerRestored(player.specRigidbody);
                    }
                }
            }
            coopPastDuelActive = false;
            coopPastDuelConnectedMask = 0;
            coopPastDuelSlotA = -1;
            coopPastDuelSlotB = -1;
            coopPastDuelWinner = -1;
            coopPastDuelFinalWinner = -1;
            coopPastDuelFinished = false;
            coopPastDuelLastAttacker = -1;
            coopPastDuelLastTarget = -1;
            coopPastDuelRound = 0;
            coopPastDuelPhase = CoopPastDuelWire.PhaseWaiting;
            coopPastDuelPhaseStarted = 0f;
            coopPastDuelStateSentAt = 0f;
            coopPastDuelFinalPending = false;
            coopPastDuelSettlementRequested = false;
            coopPastDuelIntroPresented = false;
            coopPastDuelOutroPresented = false;
            coopPastDuelLocalDeath = false;
            coopPastDuelPendingLocalHit = false;
            coopPastDuelPastConversationLocked = false;
            coopPastDuelHasReceivedStateSequence = false;
            coopPastDuelReceivedStateSequence = 0u;
            coopPastDuelRoleSaved = false;
            coopPastDuelSavedPreventDamage = false;
            coopPastDuelSavedCollisions = false;
            coopPastDuelLocalSlot = -1;
            coopPastDuelShotPositions.Clear();
            coopPastDuelAcceptedHits.Clear();
            for (int slot = 0; slot < 4; slot++)
            {
                coopPastDuelEliminated[slot] = false;
                coopPastDuelMatches[slot] = 0;
            }
        }

        static partial void OnCoopPastDuelPlayerRestored(object playerBody);
    }
}
