using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class CoopPastRewardExitWaitCore
        {
            private Coroutine coopPastExitWaitRoutine;

            internal bool DeferIfPending(EtgMultiplayerPlugin owner, bool toFoyer)
            {
                int unconfirmed;
                if (!owner.HasPendingCoopPastRewardAcks(out unconfirmed)) return false;
                if (coopPastExitWaitRoutine == null)
                    coopPastExitWaitRoutine = owner.StartCoroutine(owner.WaitCoopPastRewardsThenExitCR(toFoyer));
                return true;
            }

            internal void FinishWait()
            {
                coopPastExitWaitRoutine = null;
            }

            internal void StopForDuelReset(EtgMultiplayerPlugin owner)
            {
                if (coopPastExitWaitRoutine == null) return;
                owner.StopCoroutine(coopPastExitWaitRoutine);
                FinishWait();
            }
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct BossFlagProgressBytes
        {
            [FieldOffset(0)] public uint Word;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Put32(byte[] packet, int at)
            {
                packet[at] = b0;
                packet[at + 1] = b1;
                packet[at + 2] = b2;
                packet[at + 3] = b3;
            }
        }

        private const byte MsgBossFlagProgress = 0xE9;
        private const byte MsgBossFlagProgressAck = 0xEA;
        // E9/EA byte 6 is zero for ordinary 402 events. A carry explicitly
        // requests the old ID scope and requires its echo; legacy peers reject
        // it rather than applying an unacknowledged stat again in a new run.
        private const byte BossFlagRelayRetry = 1;
        // Only a carried character event appends the original epoch and character.
        private const int CharacterRelaySize = 25;
        private const byte NormalLichParadoxProgress = 11;
        private const byte CoopPastCultistRewardProgress = 12;
        private readonly HashSet<uint> pendingCoopPastRewardEvents = new HashSet<uint>();
        private readonly HashSet<uint> pendingGunslingerProgress = new HashSet<uint>();
        private readonly CoopPastRewardExitWaitCore coopPastRewardExitWait = new CoopPastRewardExitWaitCore();
        private const float BossFlagProgressRetryInterval = 0.35f;
        private static readonly HashSet<GungeonFlags> sharedBossFlags = new HashSet<GungeonFlags> {
            GungeonFlags.TUTORIAL_KILLED_MANFREDS_RIVAL,
            GungeonFlags.BOSSKILLED_BULLET_KING, GungeonFlags.BOSSKILLED_BULLET_BROS,
            GungeonFlags.BOSSKILLED_GATLING_GULL, GungeonFlags.BOSSKILLED_MEDUZI,
            GungeonFlags.BOSSKILLED_BASHELLISK, GungeonFlags.BOSSKILLED_TANK,
            GungeonFlags.BOSSKILLED_POWDERSKULL, GungeonFlags.BOSSKILLED_DOORMIMIC,
            GungeonFlags.BOSSKILLED_STATUES, GungeonFlags.BOSSKILLED_DEMONWALL,
            GungeonFlags.BOSSKILLED_OLDKING, GungeonFlags.BOSSKILLED_BLOBULORD,
            GungeonFlags.BOSSKILLED_BUNKER_BOSS, GungeonFlags.BOSSKILLED_RESOURCEFULRAT,
            GungeonFlags.RESOURCEFUL_RAT_PUNCHOUT_BEATEN,
            GungeonFlags.BOSSKILLED_BEHOLSTER, GungeonFlags.BOSSKILLED_HIGH_PRIEST,
            GungeonFlags.BOSSKILLED_DRAGUN, GungeonFlags.BOSSKILLED_HELICOPTER,
            GungeonFlags.BOSSKILLED_MINEFLAYER, GungeonFlags.BOSSKILLED_MINI_PHANTOM_BLOCKNER,
            GungeonFlags.BOSSKILLED_MINI_FUSELIER, GungeonFlags.BOSSKILLED_HIGHDRAGUN,
            GungeonFlags.BOWLER_RAINBOW_RUN_COMPLETE, GungeonFlags.SHERPA_BOSSRUSH_COMPLETE,
            GungeonFlags.BOSSKILLED_BOSSRUSH, GungeonFlags.DAISUKE_CHALLENGE_COMPLETE,
            GungeonFlags.DAISUKE_CHALLENGE_ITEM_UNLOCK, GungeonFlags.DAISUKE_MEGA_CHALLENGE_COMPLETE,
            GungeonFlags.BOSSKILLED_DRAGUN_TURBO_MODE, GungeonFlags.TONIC_TURBO_MODE_COMPLETE,
            GungeonFlags.ACHIEVEMENT_KILL_JAMMED_BOSS,
            GungeonFlags.SHERPA_SUPERBOSSRUSH_COMPLETE, GungeonFlags.BOSSKILLED_SUPERBOSSRUSH,
            GungeonFlags.BOSSKILLED_ROGUE_PAST, GungeonFlags.BOSSKILLED_CONVICT_PAST,
            GungeonFlags.BOSSKILLED_SOLDIER_PAST, GungeonFlags.BOSSKILLED_GUIDE_PAST,
            GungeonFlags.BOSSKILLED_ROBOT_PAST, GungeonFlags.BOSSKILLED_BULLET_PAST,
            GungeonFlags.COOP_PAST_REACHED, GungeonFlags.ITEMSPECIFIC_SUNLIGHT_SPEAR_UNLOCK,
            GungeonFlags.GUNSLINGER_PAST_KILLED, GungeonFlags.GUNSLINGER_UNLOCKED
        };

        private sealed class BossFlagProgressRecipient
        {
            public uint binding, characterEpoch;
            public byte character;
            public byte[] packet;
            public float nextSend;
        }

        private readonly Dictionary<uint, Dictionary<PeerHandle, BossFlagProgressRecipient>> pendingBossFlagProgress =
            new Dictionary<uint, Dictionary<PeerHandle, BossFlagProgressRecipient>>();
        private HashSet<uint> appliedBossFlagProgress = new HashSet<uint>();
        private readonly HashSet<uint> carriedBossFlagProgress = new HashSet<uint>();
        private sealed class BossFlagProgressState
        {
            public bool bossFlagRelayClient;
            public readonly byte[] bossFlagProgressAck = new byte[12];
            public readonly List<uint> finishedBossFlagProgress = new List<uint>();
            public readonly List<PeerHandle> departedBossFlagRecipients = new List<PeerHandle>();
            public WireSessionKey normalLichParadoxRun;
            public uint relayPreviousEpoch;
            public PlayableCharacters? relayPreviousCharacter;
            public bool relayPreviousTemporaryEevee;
        }

        private readonly BossFlagProgressState bossFlagProgressState = new BossFlagProgressState();
        private WireSessionKey bossFlagProgressRun;
        private uint bossFlagProgressEvent;

        private bool NormalLichParadoxReached
        {
            get { return bossFlagProgressState.normalLichParadoxRun.Equals(new WireSessionKey(wireSessionId, sessionEpoch)); }
        }

        partial void NoteNpcBlocknerReward(GungeonFlags flag);
        static partial void IncludeMasteryAchievement(int payload, ref bool allowed);

        private void RefreshBossFlagProgressRun()
        {
            WireSessionKey current = new WireSessionKey(wireSessionId, sessionEpoch);
            if (bossFlagProgressRun.Equals(current)) return;
            // A restart descriptor alone says nothing about the sender's ID scope:
            // pre-R19 hosts restart numbering at 1, even on the same wire.
            bool relay = current.IsValid && bossFlagProgressRun.IsValid && bossFlagProgressRun.WireSessionId == wireSessionId
                && (IsClient ? currentFloorDescriptor != null && currentFloorDescriptor.epoch == sessionEpoch
                    && currentFloorDescriptor.restart : gunslingerRelayStarting);
            // ApplyRecoveryFloor locks the outgoing player before native replacement. Do not
            // resolve a delayed Lich clear against the incoming run's PrimaryPlayer.
            bossFlagProgressState.relayPreviousCharacter = null;
            bossFlagProgressState.bossFlagRelayClient = relay && IsClient;
            if (bossFlagProgressState.bossFlagRelayClient && networkRestartLockedPlayer != null)
            {
                bossFlagProgressState.relayPreviousEpoch = bossFlagProgressRun.SessionEpoch;
                bossFlagProgressState.relayPreviousCharacter = networkRestartLockedPlayer.characterIdentity;
                bossFlagProgressState.relayPreviousTemporaryEevee = networkRestartLockedPlayer.IsTemporaryEeveeForUnlock;
            }
            pendingGunslingerProgress.Clear();
            if (bossFlagProgressState.bossFlagRelayClient) carriedBossFlagProgress.UnionWith(appliedBossFlagProgress);
            appliedBossFlagProgress.Clear();
            if (!relay)
            {
                pendingBossFlagProgress.Clear();
                pendingCoopPastRewardEvents.Clear();
                carriedBossFlagProgress.Clear();
                bossFlagProgressEvent = 0u;
            }
            else if (!IsClient)
            {
                // Only pre-existing deliveries cross the boundary; new publications
                // remain ordinary 402 packets, including directed Cultist rewards.
                foreach (Dictionary<PeerHandle, BossFlagProgressRecipient> pending in pendingBossFlagProgress.Values)
                    foreach (BossFlagProgressRecipient recipient in pending.Values)
                    {
                        if (recipient.packet[6] == BossFlagRelayRetry) continue;
                        if (recipient.characterEpoch != 0u)
                        {
                            if (recipient.character == byte.MaxValue)
                            {
                                // No admitted identity at publication: keep the unresolved
                                // receipt, never infer a beneficiary from the new roster.
                                recipient.nextSend = float.PositiveInfinity;
                                LogBoth("Retained unconfirmed character progress without original identity.");
                                continue;
                            }
                            byte[] retry = new byte[CharacterRelaySize];
                            Array.Copy(recipient.packet, retry, 20);
                            new BossFlagProgressBytes { Word = recipient.characterEpoch }.Put32(retry, 20);
                            retry[24] = recipient.character;
                            recipient.packet = retry;
                        }
                        recipient.packet[6] = BossFlagRelayRetry;
                    }
            }
            bossFlagProgressRun = current;
        }

        public static IEnumerable<CodeInstruction> BossFlagProgressTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo setFlag = AccessTools.Method(typeof(GameStatsManager), "SetFlag");
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "SetSharedBossFlag");
            foreach (CodeInstruction instruction in original)
            {
                if (instruction.Calls(setFlag))
                {
                    CodeInstruction copy = new CodeInstruction(instruction);
                    copy.opcode = OpCodes.Call;
                    copy.operand = replacement;
                    yield return copy;
                }
                else yield return instruction;
            }
        }

        public static void SetSharedBossFlag(GameStatsManager manager, GungeonFlags flag, bool value)
        {
            manager.SetFlag(flag, value);
            EtgMultiplayerPlugin plugin = Instance;
            if (!value || !sharedBossFlags.Contains(flag) || plugin == null || !plugin.sessionStarted || plugin.IsClient) return;
            plugin.NoteNpcBlocknerReward(flag);
            plugin.PublishBossFlagProgress((int)flag, 0);
        }

        public static IEnumerable<CodeInstruction> PersonalCharacterProgressTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo setFlag = AccessTools.Method(typeof(GameStatsManager), "SetCharacterSpecificFlag",
                new[] { typeof(CharacterSpecificGungeonFlags), typeof(bool) });
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "SetPersonalCharacterProgressFlag");
            foreach (CodeInstruction instruction in original)
            {
                if (instruction.Calls(setFlag))
                {
                    CodeInstruction copy = new CodeInstruction(instruction);
                    copy.opcode = OpCodes.Call;
                    copy.operand = replacement;
                    yield return copy;
                }
                else yield return instruction;
            }
        }

        public static void SetPersonalCharacterProgressFlag(GameStatsManager manager, CharacterSpecificGungeonFlags flag, bool value)
        {
            manager.SetCharacterSpecificFlag(flag, value);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient) return;
            plugin.PublishBossFlagProgress((int)flag, flag == CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL ? (byte)2 : (byte)10);
        }

        public static IEnumerable<CodeInstruction> LichParadoxProgressTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo eligibility = AccessTools.PropertyGetter(typeof(PlayerController), "IsTemporaryEeveeForUnlock");
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ReadLichParadoxEligibility");
            foreach (CodeInstruction instruction in original)
            {
                if (instruction.Calls(eligibility))
                {
                    CodeInstruction copy = new CodeInstruction(instruction);
                    copy.opcode = OpCodes.Call;
                    copy.operand = replacement;
                    yield return copy;
                }
                else yield return instruction;
            }
        }

        public static bool ReadLichParadoxEligibility(PlayerController player)
        {
            bool eligible = player.IsTemporaryEeveeForUnlock;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && !plugin.IsClient)
            {
                plugin.bossFlagProgressState.normalLichParadoxRun = new WireSessionKey(plugin.wireSessionId, plugin.sessionEpoch);
                plugin.PublishBossFlagProgress((int)GungeonFlags.FLAG_EEVEE_UNLOCKED, NormalLichParadoxProgress);
            }
            return eligible;
        }

        private void ApplyNormalLichParadoxProgress()
        {
            if (NormalLichParadoxReached) return;
            bossFlagProgressState.normalLichParadoxRun = new WireSessionKey(wireSessionId, sessionEpoch);
            if (GameManager.Instance.PrimaryPlayer.IsTemporaryEeveeForUnlock)
                GameStatsManager.Instance.SetFlag(GungeonFlags.FLAG_EEVEE_UNLOCKED, true);
        }

        public static IEnumerable<CodeInstruction> SuperRushMetaProgressTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo register = AccessTools.Method(typeof(GameStatsManager), "RegisterStatChange",
                new[] { typeof(TrackedStats), typeof(float) });
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "RegisterSuperRushMeta");
            foreach (CodeInstruction instruction in original)
            {
                if (instruction.Calls(register))
                {
                    CodeInstruction copy = new CodeInstruction(instruction);
                    copy.opcode = OpCodes.Call;
                    copy.operand = replacement;
                    yield return copy;
                }
                else yield return instruction;
            }
        }

        public static void RegisterSuperRushMeta(GameStatsManager manager, TrackedStats stat, float value)
        {
            bool hasSession = manager.IsInSession;
            manager.RegisterStatChange(stat, value);
            EtgMultiplayerPlugin plugin = Instance;
            if (!hasSession || plugin == null || !plugin.sessionStarted || plugin.IsClient) return;
            plugin.PublishBossFlagProgress((int)TrackedStats.META_CURRENCY, 3);
        }

        public static IEnumerable<CodeInstruction> StoryPastProgressTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo setFlag = AccessTools.Method(typeof(GameStatsManager), "SetCharacterSpecificFlag",
                new[] { typeof(PlayableCharacters), typeof(CharacterSpecificGungeonFlags), typeof(bool) });
            MethodInfo register = AccessTools.Method(typeof(GameStatsManager), "RegisterStatChange",
                new[] { typeof(TrackedStats), typeof(float) });
            MethodInfo flagReplacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "SetStoryPastFlag");
            MethodInfo statReplacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "RegisterStoryPastStat");
            foreach (CodeInstruction instruction in original)
            {
                if (instruction.Calls(setFlag) || instruction.Calls(register))
                {
                    CodeInstruction copy = new CodeInstruction(instruction);
                    copy.opcode = OpCodes.Call;
                    copy.operand = instruction.Calls(setFlag) ? flagReplacement : statReplacement;
                    yield return copy;
                }
                else yield return instruction;
            }
        }

        public static void SetStoryPastFlag(GameStatsManager manager, PlayableCharacters character, CharacterSpecificGungeonFlags flag, bool value)
        {
            manager.SetCharacterSpecificFlag(character, flag, value);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient) return;
            plugin.PublishBossFlagProgress((int)flag, character == PlayableCharacters.Pilot ? (byte)4
                : character == PlayableCharacters.Convict ? (byte)6
                : character == PlayableCharacters.Soldier ? (byte)7
                : character == PlayableCharacters.Guide ? (byte)8 : (byte)9);
        }

        public static void RegisterStoryPastStat(GameStatsManager manager, TrackedStats stat, float value)
        {
            bool hasSession = manager.IsInSession;
            manager.RegisterStatChange(stat, value);
            EtgMultiplayerPlugin plugin = Instance;
            if (!hasSession || plugin == null || !plugin.sessionStarted || plugin.IsClient) return;
            plugin.PublishBossFlagProgress((int)TrackedStats.TIMES_KILLED_PAST, 5);
        }

        public static IEnumerable<CodeInstruction> JammedBossAchievementTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo unlock = AccessTools.Method(typeof(PlatformInterface), "AchievementUnlock");
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "UnlockSharedJammedBossAchievement");
            foreach (CodeInstruction instruction in original)
            {
                if (instruction.Calls(unlock))
                {
                    CodeInstruction copy = new CodeInstruction(instruction);
                    copy.opcode = OpCodes.Call;
                    copy.operand = replacement;
                    yield return copy;
                }
                else yield return instruction;
            }
        }

        public static void UnlockSharedJammedBossAchievement(PlatformInterface platform, Achievement achievement, int playerIndex)
        {
            platform.AchievementUnlock(achievement, playerIndex);
            if (achievement == Achievement.BEAT_A_JAMMED_BOSS)
                PublishSharedBossProgress(GungeonFlags.ACHIEVEMENT_KILL_JAMMED_BOSS);
            else if (achievement == Achievement.KILL_BOSS_WITH_GLITTER)
                PublishSharedBossProgress(GungeonFlags.NONE, achievement);
        }

        private static void PublishSharedBossProgress(GungeonFlags flag, Achievement? achievement = null)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if ((!achievement.HasValue && !sharedBossFlags.Contains(flag))
                || plugin == null || !plugin.sessionStarted || plugin.IsClient) return;
            plugin.PublishBossFlagProgress(achievement.HasValue ? (int)achievement.Value : (int)flag,
                achievement.HasValue ? (byte)1 : (byte)0);
        }

        private static bool UsesCurrentBossProgressCharacter(byte kind)
        {
            return kind == 2 || kind == 10 || kind == NormalLichParadoxProgress;
        }

        // kind0 keeps world/mode/Jammed; kind1 carries shared platform achievements.
        // Past kinds2..10 are the original PR707 kinds1..9 shifted by one.
        private void PublishBossFlagProgress(int flag, byte kind)
        {
            RefreshBossFlagProgressRun();
            uint eventId = ++bossFlagProgressEvent;
            Dictionary<PeerHandle, BossFlagProgressRecipient> recipients =
                new Dictionary<PeerHandle, BossFlagProgressRecipient>();
            foreach (KeyValuePair<PeerHandle, Peer> connection in peers)
            {
                Peer peer = connection.Value;
                if (peer.assignedSlot <= 0 || peer.lastRx >= PeerTimeout || !PeerSendable(connection.Key)) continue;
                byte[] packet = new byte[20];
                new BossFlagProgressBytes { Word = unchecked((uint)(Magic)) }.Put32(packet, 0);
                packet[4] = MsgBossFlagProgress;
                packet[5] = kind;
                packet[7] = ProtocolRevision;
                new BossFlagProgressBytes { Word = eventId }.Put32(packet, 8);
                new BossFlagProgressBytes { Word = peer.originBinding }.Put32(packet, 12);
                new BossFlagProgressBytes { Word = unchecked((uint)(flag)) }.Put32(packet, 16);
                bool personal = UsesCurrentBossProgressCharacter(kind);
                Peer player;
                byte character = personal && remotePlayers.TryGetValue(peer.assignedSlot, out player)
                    && RemoteIdentityAdmitted(peer.assignedSlot, peer.originBinding, player)
                    ? player.charIdentity : byte.MaxValue;
                recipients.Add(connection.Key, new BossFlagProgressRecipient {
                    binding = peer.originBinding,
                    characterEpoch = personal ? sessionEpoch : 0u,
                    character = character,
                    packet = packet,
                    nextSend = Time.unscaledTime + BossFlagProgressRetryInterval
                });
                SendWorldPacket(packet, connection.Key);
            }
            if (recipients.Count == 0) return;
            pendingBossFlagProgress.Add(eventId, recipients);
            // Freeze the wait set at QuickRestart. Other rewards and prior relay retries never block it.
            if (!gunslingerRelayPending && (kind == NormalLichParadoxProgress || kind == 2
                || (kind == 0 && (flag == (int)GungeonFlags.BOSSKILLED_LICH
                    || flag == (int)GungeonFlags.GUNSLINGER_PAST_KILLED || flag == (int)GungeonFlags.GUNSLINGER_UNLOCKED))))
                pendingGunslingerProgress.Add(eventId);
        }

        private static bool BossFlagProgressPacketValid(byte[] data)
        {
            return BossFlagProgressPacketValidSlice(new PacketSlice(data));
        }

        // Spec §7.7: Directed Cultist Past completion reward mapped by fixed participantId -> current originBinding.
        private void PublishCoopPastCultistRewardToParticipant(Guid targetParticipantId, bool grantAltCostume)
        {
            if (IsClient || !hosting || targetParticipantId == Guid.Empty) return;
            RefreshBossFlagProgressRun();
            PeerHandle targetHandle = default(PeerHandle);
            Peer targetPeer = null;
            foreach (KeyValuePair<PeerHandle, Peer> connection in peers)
            {
                Peer p = connection.Value;
                if (p != null && p.assignedSlot > 0 && p.participantId == targetParticipantId
                    && p.lastRx < PeerTimeout && PeerSendable(connection.Key))
                {
                    targetHandle = connection.Key;
                    targetPeer = p;
                    break;
                }
            }
            if (targetPeer == null || targetPeer.originBinding == 0u) return;
            uint eventId = ++bossFlagProgressEvent;
            byte[] packet = new byte[20];
            new BossFlagProgressBytes { Word = unchecked((uint)(Magic)) }.Put32(packet, 0);
            packet[4] = MsgBossFlagProgress;
            packet[5] = CoopPastCultistRewardProgress;
            packet[7] = ProtocolRevision;
            new BossFlagProgressBytes { Word = eventId }.Put32(packet, 8);
            new BossFlagProgressBytes { Word = targetPeer.originBinding }.Put32(packet, 12);
            new BossFlagProgressBytes { Word = unchecked((uint)(grantAltCostume ? 1 : 0)) }.Put32(packet, 16);
            Dictionary<PeerHandle, BossFlagProgressRecipient> recipients =
                new Dictionary<PeerHandle, BossFlagProgressRecipient>();
            recipients.Add(targetHandle, new BossFlagProgressRecipient
            {
                binding = targetPeer.originBinding,
                packet = packet,
                nextSend = Time.unscaledTime + BossFlagProgressRetryInterval
            });
            pendingBossFlagProgress.Add(eventId, recipients);
            pendingCoopPastRewardEvents.Add(eventId);
            SendWorldPacket(packet, targetHandle);
        }

        private bool HasPendingCoopPastRewardAcks(out int unconfirmedCount)
        {
            unconfirmedCount = 0;
            if (IsClient || !hosting || pendingCoopPastRewardEvents.Count == 0) return false;
            HashSet<PeerHandle> waiting = new HashSet<PeerHandle>();
            foreach (uint eventId in pendingCoopPastRewardEvents)
            {
                Dictionary<PeerHandle, BossFlagProgressRecipient> recipients;
                if (!pendingBossFlagProgress.TryGetValue(eventId, out recipients)) continue;
                foreach (PeerHandle handle in recipients.Keys) waiting.Add(handle);
            }
            unconfirmedCount = waiting.Count;
            return unconfirmedCount > 0;
        }

        private static bool ApplyLocalCoopPastCultistRewardAndSave(bool grantAltCostume)
        {
            GameStatsManager manager = GameStatsManager.HasInstance ? GameStatsManager.Instance : null;
            if (manager == null) return false;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool altCostume = grantAltCostume
                || (primary != null && primary.characterIdentity == PlayableCharacters.CoopCultist && primary.IsUsingAlternateCostume);
            manager.SetFlag(GungeonFlags.COOP_PAST_REACHED, true);
            manager.SetFlag(GungeonFlags.ITEMSPECIFIC_SUNLIGHT_SPEAR_UNLOCK, true);
            manager.SetCharacterSpecificFlag(PlayableCharacters.CoopCultist, CharacterSpecificGungeonFlags.KILLED_PAST, true);
            if (altCostume)
            {
                manager.SetCharacterSpecificFlag(PlayableCharacters.CoopCultist, CharacterSpecificGungeonFlags.KILLED_PAST_ALTERNATE_COSTUME, true);
                if (primary != null && primary.characterIdentity == PlayableCharacters.CoopCultist && primary.IsUsingAlternateCostume)
                    manager.SetFlag(GungeonFlags.ITEMSPECIFIC_ALTERNATE_GUNS_UNLOCKED, true);
            }
            if (manager.m_characterStats != null)
            {
                GameStats cultistStats;
                if (!manager.m_characterStats.TryGetValue(PlayableCharacters.CoopCultist, out cultistStats) || cultistStats == null)
                {
                    cultistStats = new GameStats();
                    manager.m_characterStats[PlayableCharacters.CoopCultist] = cultistStats;
                }
                cultistStats.SetFlag(CharacterSpecificGungeonFlags.KILLED_PAST, true);
                if (altCostume)
                    cultistStats.SetFlag(CharacterSpecificGungeonFlags.KILLED_PAST_ALTERNATE_COSTUME, true);
            }
            return GameStatsManager.Save();
        }

        private static bool BossFlagProgressPacketValidSlice(PacketSlice data)
        {
            if (data.Length < 12 || data[7] != ProtocolRevision || data[5] > CoopPastCultistRewardProgress
                || data[6] > BossFlagRelayRetry || data.ReadUInt32(8) == 0u) return false;
            if (data[4] == MsgBossFlagProgressAck) return data.Length == 12;
            bool personalRelay = data[6] == BossFlagRelayRetry && UsesCurrentBossProgressCharacter(data[5]);
            if (data[4] != MsgBossFlagProgress || data.Length != (personalRelay ? CharacterRelaySize : 20)) return false;
            if (personalRelay && (data.ReadUInt32(20) == 0u || data[24] == byte.MaxValue)) return false;
            if (data.ReadUInt32(12) == 0u) return false;
            int payload = data.ReadInt32(16);
            if (data[5] == 1)
            {
                bool allowed = payload == (int)Achievement.KILL_BOSS_WITH_GLITTER;
                IncludeMasteryAchievement(payload, ref allowed);
                return allowed;
            }
            return data[5] == 0 ? sharedBossFlags.Contains((GungeonFlags)payload)
                : data[5] == 2 ? payload == (int)CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL
                : data[5] == 3 ? payload == (int)TrackedStats.META_CURRENCY
                : data[5] == 5 ? payload == (int)TrackedStats.TIMES_KILLED_PAST
                : data[5] == NormalLichParadoxProgress ? payload == (int)GungeonFlags.FLAG_EEVEE_UNLOCKED
                : data[5] == CoopPastCultistRewardProgress ? (payload == 0 || payload == 1)
                : payload == (int)CharacterSpecificGungeonFlags.KILLED_PAST;
        }

        private void DispatchBossFlagProgress(byte[] packet)
        {
            // The Forge/Secret Bullet Man Harmony prefix reads the ledger before
            // HandleBossFlagProgress, and can handle kind 0 without calling it.
            RefreshBossFlagProgressRun();
            if (packet[6] == 0) { HandleBossFlagProgress(packet); return; }
            if (!bossFlagProgressState.bossFlagRelayClient) return;
            HashSet<uint> current = appliedBossFlagProgress;
            appliedBossFlagProgress = carriedBossFlagProgress;
            try { HandleBossFlagProgress(packet); }
            finally { appliedBossFlagProgress = current; }
        }

        private void HandleBossFlagProgress(byte[] packet)
        {
            RefreshBossFlagProgressRun();
            if (BitConverter.ToUInt32(packet, 12) != localOriginBinding) return;
            uint eventId = BitConverter.ToUInt32(packet, 8);
            bool carry = packet[6] == BossFlagRelayRetry;
            bool personalRelay = carry && UsesCurrentBossProgressCharacter(packet[5]);
            // A run-scoped retry can arrive after leaving the restart floor.
            if (personalRelay && (!bossFlagProgressState.relayPreviousCharacter.HasValue
                || BitConverter.ToUInt32(packet, 20) != bossFlagProgressState.relayPreviousEpoch
                || packet[24] != (int)bossFlagProgressState.relayPreviousCharacter.Value)) return;
            HashSet<uint> receipts = carry ? carriedBossFlagProgress : appliedBossFlagProgress;
            if (!receipts.Contains(eventId))
            {
                if (personalRelay)
                {
                    if (packet[5] == NormalLichParadoxProgress)
                    {
                        if (bossFlagProgressState.relayPreviousTemporaryEevee)
                            GameStatsManager.Instance.SetFlag(GungeonFlags.FLAG_EEVEE_UNLOCKED, true);
                    }
                    else GameStatsManager.Instance.SetCharacterSpecificFlag(bossFlagProgressState.relayPreviousCharacter.Value,
                        (CharacterSpecificGungeonFlags)BitConverter.ToInt32(packet, 16), true);
                }
                else if (packet[5] == 1)
                    GameManager.Instance.platformInterface.AchievementUnlock((Achievement)BitConverter.ToInt32(packet, 16));
                else if (packet[5] == 2) GameStatsManager.Instance.SetCharacterSpecificFlag(CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL, true);
                else if (packet[5] == 4) GameStatsManager.Instance.SetCharacterSpecificFlag(PlayableCharacters.Pilot, CharacterSpecificGungeonFlags.KILLED_PAST, true);
                else if (packet[5] == 6) GameStatsManager.Instance.SetCharacterSpecificFlag(PlayableCharacters.Convict, CharacterSpecificGungeonFlags.KILLED_PAST, true);
                else if (packet[5] == 7) GameStatsManager.Instance.SetCharacterSpecificFlag(PlayableCharacters.Soldier, CharacterSpecificGungeonFlags.KILLED_PAST, true);
                else if (packet[5] == 8) GameStatsManager.Instance.SetCharacterSpecificFlag(PlayableCharacters.Guide, CharacterSpecificGungeonFlags.KILLED_PAST, true);
                else if (packet[5] == 9) GameStatsManager.Instance.SetCharacterSpecificFlag(PlayableCharacters.Robot, CharacterSpecificGungeonFlags.KILLED_PAST, true);
                else if (packet[5] == 10) GameStatsManager.Instance.SetCharacterSpecificFlag(CharacterSpecificGungeonFlags.KILLED_PAST, true);
                else if (packet[5] == NormalLichParadoxProgress) ApplyNormalLichParadoxProgress();
                else if (packet[5] == CoopPastCultistRewardProgress)
                {
                    // Spec §7.7: Only ACK after permanent character flags + Save() actually succeed (no early EndSession).
                    if (!ApplyLocalCoopPastCultistRewardAndSave(BitConverter.ToInt32(packet, 16) == 1))
                        return;
                }
                else if (packet[5] == 3 || packet[5] == 5)
                {
                    GameStatsManager manager = GameStatsManager.Instance;
                    if (!manager.IsInSession) return;
                    if (packet[5] == 3) manager.RegisterStatChange(TrackedStats.META_CURRENCY, 10f);
                    else manager.RegisterStatChange(TrackedStats.TIMES_KILLED_PAST, 1f);
                }
                else
                {
                    GungeonFlags flag = (GungeonFlags)BitConverter.ToInt32(packet, 16);
                    if (flag == GungeonFlags.ACHIEVEMENT_KILL_JAMMED_BOSS)
                        GameManager.Instance.platformInterface.AchievementUnlock(Achievement.BEAT_A_JAMMED_BOSS);
                    else GameStatsManager.Instance.SetFlag(flag, true);
                    if (flag == GungeonFlags.BOSSKILLED_DRAGUN || flag == GungeonFlags.BOSSKILLED_HIGHDRAGUN)
                    {
                        PlayableCharacters character = GameManager.Instance.PrimaryPlayer.characterIdentity;
                        if (character == PlayableCharacters.Robot)
                            GameStatsManager.Instance.SetFlag(GungeonFlags.BOSSKILLED_DRAGUN_WITH_ROBOT, true);
                        if (character == PlayableCharacters.Bullet)
                            GameStatsManager.Instance.SetFlag(GungeonFlags.BOSSKILLED_DRAGUN_WITH_BULLET, true);
                        if (character == PlayableCharacters.Eevee)
                            GameStatsManager.Instance.SetFlag(GungeonFlags.BOSSKILLED_DRAGUN_PARADOX, true);
                        if (GameManager.Instance.PrimaryPlayer.CharacterUsesRandomGuns)
                            GameStatsManager.Instance.SetFlag(GungeonFlags.SORCERESS_BLESSED_MODE_COMPLETE, true);
                    }
                }
                receipts.Add(eventId);
            }
            // SendWorldPacket copies this event into the outgoing envelope synchronously.
            Array.Copy(packet, 0, bossFlagProgressState.bossFlagProgressAck, 0, 12);
            bossFlagProgressState.bossFlagProgressAck[4] = MsgBossFlagProgressAck;
            SendWorldPacket(bossFlagProgressState.bossFlagProgressAck, manualPeer);
        }

        private void HandleBossFlagProgressAck(byte[] packet, Peer connection)
        {
            RefreshBossFlagProgressRun();
            uint eventId = BitConverter.ToUInt32(packet, 8);
            Dictionary<PeerHandle, BossFlagProgressRecipient> recipients;
            BossFlagProgressRecipient recipient;
            if (!pendingBossFlagProgress.TryGetValue(eventId, out recipients)
                || !recipients.TryGetValue(connection.handle, out recipient)
                || recipient.binding != currentEnvelopeBinding || recipient.binding != connection.originBinding
                || recipient.packet[5] != packet[5] || recipient.packet[6] != packet[6]) return;
            recipients.Remove(connection.handle);
            if (recipients.Count == 0) FinishBossFlagProgress(eventId);
        }

        private void FinishBossFlagProgress(uint eventId)
        {
            pendingBossFlagProgress.Remove(eventId);
            pendingCoopPastRewardEvents.Remove(eventId);
            pendingGunslingerProgress.Remove(eventId);
        }

        private void TickBossFlagProgress()
        {
            RefreshBossFlagProgressRun();
            bossFlagProgressState.finishedBossFlagProgress.Clear();
            foreach (KeyValuePair<uint, Dictionary<PeerHandle, BossFlagProgressRecipient>> pending in pendingBossFlagProgress)
            {
                bossFlagProgressState.departedBossFlagRecipients.Clear();
                foreach (KeyValuePair<PeerHandle, BossFlagProgressRecipient> target in pending.Value)
                {
                    Peer current;
                    if (!peers.TryGetValue(target.Key, out current) || current.originBinding != target.Value.binding)
                    {
                        bossFlagProgressState.departedBossFlagRecipients.Add(target.Key);
                        continue;
                    }
                    if (Time.unscaledTime < target.Value.nextSend) continue;
                    // A verified carry survives floor changes, not a second restart.
                    uint source = target.Value.characterEpoch;
                    if (source != 0u && source != sessionEpoch && source != gunslingerRelayRun.SessionEpoch)
                    {
                        target.Value.nextSend = float.PositiveInfinity;
                        LogBoth("Retained unconfirmed character progress after relay window: event=" + pending.Key);
                        continue;
                    }
                    SendWorldPacket(target.Value.packet, target.Key);
                    target.Value.nextSend = Time.unscaledTime + BossFlagProgressRetryInterval;
                }
                foreach (PeerHandle target in bossFlagProgressState.departedBossFlagRecipients) pending.Value.Remove(target);
                if (pending.Value.Count == 0) bossFlagProgressState.finishedBossFlagProgress.Add(pending.Key);
            }
            foreach (uint eventId in bossFlagProgressState.finishedBossFlagProgress) FinishBossFlagProgress(eventId);
        }
    }
}
